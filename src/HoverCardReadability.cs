using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class HoverCardReadability
    {
        private static bool warned;
        internal static void Install(Harmony harmony)
        {
            foreach (Type type in new[] { typeof(UI.UIInvenCardListScroll), typeof(UI.UIEquipCardList), typeof(UI.UIEquipDeckCardList) })
                harmony.Patch(AccessTools.Method(type, "RevealDetailSlot"),
                    prefix: new HarmonyMethod(typeof(HoverCardReadability), "BeforeReveal"),
                    postfix: new HarmonyMethod(typeof(HoverCardReadability), "AfterReveal"),
                    finalizer: new HarmonyMethod(typeof(HoverCardReadability), "AfterReveal"));
        }
        private static void Warn(Exception exception)
        {
            if (warned) return;
            warned = true;
            Debug.LogWarning("[LoRTextOverride] Hover readability skipped: " + exception);
        }
        internal static float Requested() { return RequestedForViewport(Screen.width, Screen.height); }
        internal static float RequestedForViewport(int width, int height)
        {
            if (!ModSettings.IsChinese || !ModSettings.Data.CardEnlargementEnabled) return 1;
            return Mathf.Clamp(Mathf.Min(1920f / Mathf.Max(1, width), 1080f / Mathf.Max(1, height)), 1.2f, 1.5f);
        }
        private static void BeforeReveal(MonoBehaviour __instance, out RevealState __state)
        {
            __state = null;
            try
            {
                FieldInfo field = AccessTools.Field(__instance.GetType(), "slotDetailOriginScale");
                var detail = AccessTools.Field(__instance.GetType(), "detailSlot").GetValue(__instance) as UI.UIDetailCardSlot;
                if (detail == null || field == null) return;
                var binding = detail.GetComponent<HoverCardReadabilityBinding>();
                if (binding == null) binding = detail.gameObject.AddComponent<HoverCardReadabilityBinding>();
                Vector3 original = (Vector3)field.GetValue(__instance);
                float factor = binding.Prepare(__instance, original);
                __state = new RevealState { Field = field, Original = original, Written = original * factor };
                // Native animation reads this once into startScale / EndScale.
                // Restore this source field immediately afterwards: no repeated multiplication.
                field.SetValue(__instance, __state.Written);
            }
            catch (Exception e) { Warn(e); }
        }
        private static void AfterReveal(MonoBehaviour __instance, RevealState __state)
        {
            if (__state == null) return;
            if ((Vector3)__state.Field.GetValue(__instance) == __state.Written)
                __state.Field.SetValue(__instance, __state.Original);
        }
        private sealed class RevealState
        {
            internal FieldInfo Field;
            internal Vector3 Original, Written;
        }
    }

    public sealed class HoverCardReadabilityBinding : MonoBehaviour
    {
        private MonoBehaviour owner;
        private FieldInfo start, end;
        private Graphic[] graphics;
        private Canvas canvas;
        private RectTransform root;
        private Vector3 originScale;
        [SerializeField] private Vector3 anchorPosition, writtenPosition;
        [SerializeField] private bool moved;
        [SerializeField] private float factor = 1;
        private float nextMeasure;
        private readonly Vector3[] corners = new Vector3[4];
        private Rect localBounds;
        private bool hasBounds;

        // A cloned live detail must not inherit our scale/position as its native
        // baseline. Only geometry is restored here, never the source owner's fields.
        private void Awake()
        {
            if (factor > 0 && !Mathf.Approximately(factor, 1)) transform.localScale /= factor;
            factor = 1;
            RestorePosition();
        }
        private void OnTransformParentChanged()
        {
            canvas = GetComponentInParent<Canvas>();
            moved = false;
            anchorPosition = transform.localPosition;
            nextMeasure = 0;
        }
        internal float Prepare(MonoBehaviour list, Vector3 nativeScale)
        {
            owner = list;
            root = transform as RectTransform;
            start = AccessTools.Field(owner.GetType(), "startScale");
            end = AccessTools.Field(owner.GetType(), "EndScale");
            originScale = nativeScale;
            RestorePosition();
            anchorPosition = transform.localPosition;
            canvas = GetComponentInParent<Canvas>();
            graphics = GetComponentsInChildren<Graphic>(true);
            Measure();
            factor = Fit(HoverCardReadability.Requested());
            return factor;
        }
        private Camera CameraForCanvas()
        {
            if (canvas == null) return null;
            var c = canvas.rootCanvas;
            return c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        }
        private bool ValidCanvas()
        {
            return root != null && canvas != null &&
                (canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay || canvas.rootCanvas.worldCamera != null);
        }
        // This matrix excludes the animated root itself, so a zero-scale reveal
        // frame cannot produce singular inverse matrices or lost bounds.
        private Matrix4x4 Relative(Transform child)
        {
            Matrix4x4 m = Matrix4x4.identity;
            while (child != null && child != transform)
            {
                m = Matrix4x4.TRS(child.localPosition, child.localRotation, child.localScale) * m;
                child = child.parent;
            }
            return m;
        }
        private Rect RelativeRect(RectTransform rt)
        {
            Rect rect = rt.rect;
            Matrix4x4 m = Relative(rt);
            corners[0] = m.MultiplyPoint3x4(new Vector3(rect.xMin, rect.yMin));
            corners[1] = m.MultiplyPoint3x4(new Vector3(rect.xMin, rect.yMax));
            corners[2] = m.MultiplyPoint3x4(new Vector3(rect.xMax, rect.yMax));
            corners[3] = m.MultiplyPoint3x4(new Vector3(rect.xMax, rect.yMin));
            float x0 = corners[0].x, x1 = x0, y0 = corners[0].y, y1 = y0;
            for (int i = 1; i < 4; i++)
            { x0 = Mathf.Min(x0, corners[i].x); x1 = Mathf.Max(x1, corners[i].x); y0 = Mathf.Min(y0, corners[i].y); y1 = Mathf.Max(y1, corners[i].y); }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }
        private void Measure()
        {
            hasBounds = false;
            if (graphics == null) return;
            foreach (Graphic g in graphics)
            {
                if (g == null || !g.isActiveAndEnabled || !g.transform.IsChildOf(transform) || g.color.a < .01f || g is TMPro.TMP_SubMeshUI) continue;
                Rect r = RelativeRect(g.rectTransform);
                if (r.width <= 0 || r.height <= 0) continue;
                // Linked ability text can extend beyond its scroll viewport;
                // only the visible clipped area belongs in the screen budget.
                Transform p = g.transform.parent;
                while (p != null && p != transform)
                {
                    var mask = p.GetComponent<RectMask2D>();
                    var stencil = p.GetComponent<Mask>();
                    if ((mask != null && mask.isActiveAndEnabled) || (stencil != null && stencil.isActiveAndEnabled))
                    {
                        var rt = p as RectTransform;
                        if (rt != null)
                        {
                            Rect clip = RelativeRect(rt);
                            r = Rect.MinMaxRect(Mathf.Max(r.xMin, clip.xMin), Mathf.Max(r.yMin, clip.yMin),
                                Mathf.Min(r.xMax, clip.xMax), Mathf.Min(r.yMax, clip.yMax));
                        }
                    }
                    p = p.parent;
                }
                if (r.width <= 0 || r.height <= 0) continue;
                if (!hasBounds) { localBounds = r; hasBounds = true; }
                else localBounds = Rect.MinMaxRect(Mathf.Min(localBounds.xMin, r.xMin), Mathf.Min(localBounds.yMin, r.yMin),
                    Mathf.Max(localBounds.xMax, r.xMax), Mathf.Max(localBounds.yMax, r.yMax));
            }
        }
        private Vector2 Project(float x, float y, float scale, Vector3 position)
        {
            Vector3 local = position + transform.localRotation * Vector3.Scale(originScale * scale, new Vector3(x, y, 0));
            Vector3 world = transform.parent == null ? local : transform.parent.TransformPoint(local);
            return RectTransformUtility.WorldToScreenPoint(CameraForCanvas(), world);
        }
        internal Rect ScreenBounds(float scale, Vector3 position)
        {
            Vector2 a = Project(localBounds.xMin, localBounds.yMin, scale, position);
            Vector2 b = Project(localBounds.xMin, localBounds.yMax, scale, position);
            Vector2 c = Project(localBounds.xMax, localBounds.yMax, scale, position);
            Vector2 d = Project(localBounds.xMax, localBounds.yMin, scale, position);
            return Rect.MinMaxRect(Mathf.Min(Mathf.Min(a.x,b.x),Mathf.Min(c.x,d.x)), Mathf.Min(Mathf.Min(a.y,b.y),Mathf.Min(c.y,d.y)),
                Mathf.Max(Mathf.Max(a.x,b.x),Mathf.Max(c.x,d.x)), Mathf.Max(Mathf.Max(a.y,b.y),Mathf.Max(c.y,d.y)));
        }
        private float Fit(float requested)
        {
            if (!hasBounds || !ValidCanvas()) return 1;
            Rect r = ScreenBounds(1, anchorPosition);
            if (r.width < 1 || r.height < 1) return 1;
            return Mathf.Max(1, Mathf.Min(requested, (Screen.width - 20f) / r.width, (Screen.height - 20f) / r.height));
        }
        private void ChangeFactor(float value)
        {
            if (Mathf.Approximately(value, factor)) return;
            float ratio = value / factor;
            if (owner != null && start != null && end != null)
            {
                start.SetValue(owner, (Vector3)start.GetValue(owner) * ratio);
                end.SetValue(owner, (Vector3)end.GetValue(owner) * ratio);
            }
            transform.localScale *= ratio;
            factor = value;
        }
        private void RestorePosition()
        {
            if (moved && transform.localPosition == writtenPosition) transform.localPosition = anchorPosition;
            moved = false;
        }
        private void KeepOnScreen()
        {
            var parent = transform.parent as RectTransform;
            if (parent == null) return;
            if (moved && transform.localPosition != writtenPosition) { moved = false; anchorPosition = transform.localPosition; }
            if (!moved) anchorPosition = transform.localPosition;
            Rect b = ScreenBounds(factor, anchorPosition);
            Vector2 delta = new Vector2(AxisOffset(b.xMin,b.xMax,10,Screen.width-10), AxisOffset(b.yMin,b.yMax,10,Screen.height-10));
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(CameraForCanvas(), parent.TransformPoint(anchorPosition));
            Vector3 world;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screen+delta, CameraForCanvas(), out world))
            {
                Vector3 target = parent.InverseTransformPoint(world);
                target.z = anchorPosition.z;
                writtenPosition = target;
                if (transform.localPosition != target) transform.localPosition = target;
                moved = true;
            }
        }
        internal static float AxisOffset(float min, float max, float low, float high)
        {
            if (max-min > high-low) return (low+high-min-max)*.5f;
            if (min < low) return low-min;
            if (max > high) return high-max;
            return 0;
        }
        private void LateUpdate()
        {
            if (owner == null || !ValidCanvas()) return;
            if (Time.unscaledTime >= nextMeasure) { Measure(); nextMeasure = Time.unscaledTime + .2f; }
            ChangeFactor(Fit(HoverCardReadability.Requested()));
            if (factor > 1.001f && hasBounds) KeepOnScreen();
            else RestorePosition();
        }
        private void OnDisable() { ChangeFactor(1); RestorePosition(); }
        private void OnDestroy() { ChangeFactor(1); RestorePosition(); }
    }
}
