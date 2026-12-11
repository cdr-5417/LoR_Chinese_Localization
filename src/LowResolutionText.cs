using System;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace LorTextOverrideTest
{
    internal static class LowResolutionText
    {
        private static readonly FieldInfo CardName = AccessTools.Field(typeof(UI.UIOriginCardSlot), "txt_cardName");
        private static readonly FieldInfo WorkshopToggle = AccessTools.Field(typeof(UI.UIInvitationRightMainPanel), "_workshopInvitationToggle");
        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(UI.UIOriginCardSlot), "SetData", new[] { typeof(DiceCardItemModel) }),
                postfix: new HarmonyMethod(typeof(LowResolutionText), "AfterCard"));
            foreach (string name in new[] { "Initialized", "OpenInit" })
                harmony.Patch(AccessTools.Method(typeof(UI.UIInvitationRightMainPanel), name),
                    postfix: new HarmonyMethod(typeof(LowResolutionText), "AfterInvitation"));
        }
        private static void AfterCard(UI.UIOriginCardSlot __instance)
        {
            // Hover/detail panels must retain the full title. They inherit the
            // same base SetData method as the thumbnail slots.
            if (__instance is UI.UIDetailCardSlot || __instance is UI.UIDetailEgoCardSlot) return;
            Bind(CardName.GetValue(__instance) as TextMeshProUGUI, false);
        }
        private static void AfterInvitation(UI.UIInvitationRightMainPanel __instance)
        {
            var toggle = WorkshopToggle.GetValue(__instance) as Toggle;
            var label = toggle == null ? null : toggle.transform.Find("Label");
            if (label != null) Bind(label.GetComponent<TextMeshProUGUI>(), true);
        }
        internal static void Bind(TextMeshProUGUI text, bool button)
        {
            if (text == null) return;
            var state = text.GetComponent<LowResolutionTextBinding>();
            if (state == null) state = text.gameObject.AddComponent<LowResolutionTextBinding>();
            state.Text = text; state.Button = button; state.Refresh();
        }
    }
    // Stored on the owned Text so Unity cloning preserves the original values.
    // No global object/material cache and no scan of unrelated UI controls.
    public sealed class LowResolutionTextBinding : MonoBehaviour
    {
        [SerializeField] internal TextMeshProUGUI Text;
        [SerializeField] internal bool Button;
        [SerializeField] private bool applied, originalAuto, originalWrap;
        [SerializeField] private float originalSize, originalMin, originalMax, writtenMin, writtenMax;
        [SerializeField] private Vector2 originalRect, writtenRect;
        [SerializeField] private TextOverflowModes originalOverflow;
        private float lastScale = -1;
        private int lastWidth, lastHeight;
        private TMP_FontAsset lastFont;
        private bool lastChinese;
        private Canvas canvas;
        private void OnEnable() { lastScale = -1; }
        private void OnTransformParentChanged() { canvas = null; lastScale = -1; }
        internal void Refresh() { RefreshForViewport(Screen.width, Screen.height); }
        internal void RefreshForViewport(int viewportWidth, int viewportHeight)
        {
            if (Text == null) return;
            bool chinese = ModSettings.IsChinese;
            float screenScale = Mathf.Min(viewportWidth / 1920f, viewportHeight / 1080f);
            if (!chinese || (!Button && !ModSettings.Data.CardEnlargementEnabled) ||
                (Button && screenScale >= .95f) || screenScale < .1f || Text.font == null)
            { Restore(); Remember(0, chinese, viewportWidth, viewportHeight); return; }
            if (canvas == null) canvas = Text.GetComponentInParent<Canvas>();
            if (canvas == null) return;
            Canvas root = canvas.rootCanvas;
            // Parent rotation and miniature-card scale both contribute. Measure a
            // local vertical unit in screen pixels, including camera-space canvases.
            Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            if (root.renderMode != RenderMode.ScreenSpaceOverlay && camera == null) return;
            Vector3 p = Text.transform.position;
            float pixelScale = Vector2.Distance(RectTransformUtility.WorldToScreenPoint(camera, p),
                RectTransformUtility.WorldToScreenPoint(camera, Text.transform.TransformPoint(Vector3.up)));
            if (pixelScale < .05f) return;
            if (applied && Mathf.Abs(pixelScale - lastScale) < .002f && lastWidth == viewportWidth && lastHeight == viewportHeight &&
                lastFont == Text.font && lastChinese == chinese && Text.enableAutoSizing && !Text.enableWordWrapping &&
                Text.overflowMode == TextOverflowModes.Ellipsis && Mathf.Approximately(Text.fontSizeMin, writtenMin) &&
                Mathf.Approximately(Text.fontSizeMax, writtenMax) && Text.rectTransform.sizeDelta == writtenRect) return;
            // An explicitly fixed-size replacement belongs to the other writer.
            if (!Text.enableAutoSizing) { Restore(); Remember(pixelScale, chinese, viewportWidth, viewportHeight); return; }
            if (!applied)
            {
                originalAuto = Text.enableAutoSizing; originalWrap = Text.enableWordWrapping;
                originalOverflow = Text.overflowMode; originalSize = Text.fontSize;
                originalMin = Text.fontSizeMin; originalMax = Text.fontSizeMax; originalRect = Text.rectTransform.sizeDelta;
            }
            else
            {
                if (!Mathf.Approximately(Text.fontSizeMin, writtenMin)) originalMin = Text.fontSizeMin;
                if (!Mathf.Approximately(Text.fontSizeMax, writtenMax)) originalMax = Text.fontSizeMax;
                if (Text.rectTransform.sizeDelta != writtenRect) originalRect = Text.rectTransform.sizeDelta;
                if (Text.enableWordWrapping) originalWrap = true;
                if (Text.overflowMode != TextOverflowModes.Ellipsis) originalOverflow = Text.overflowMode;
            }
            // The native title band has room for taller glyphs than its Text box.
            // Cap the local size to stay inside that band even for tiny thumbnails.
            float ceiling = Button ? 19f : 13f;
            writtenMax = Mathf.Min(originalMax, ceiling, Mathf.Max(Button ? 16f : 10f, 12f / pixelScale));
            writtenMin = Mathf.Min(writtenMax, Mathf.Max(originalMin, 10f / pixelScale));
            // TMP 2.0.1 rounds autosizing to 0.05. An arbitrary fractional
            // minimum can round back above itself and exhaust its recursion guard,
            // leaving the previous mesh visible. Keep both limits on that grid.
            writtenMax = Mathf.Floor(writtenMax * 20f) / 20f;
            writtenMin = Mathf.Min(writtenMax, Mathf.Ceil(writtenMin * 20f) / 20f);
            float lineRatio = Text.font.faceInfo.pointSize > 0 ?
                (Text.font.faceInfo.ascentLine - Text.font.faceInfo.descentLine) / Text.font.faceInfo.pointSize : 1.45f;
            float height = Mathf.Min(Button ? 30f : 20f, writtenMax * lineRatio + .5f);
            writtenRect = originalRect;
            // Exact native templates only; a third-party replacement with a very
            // different box retains its geometry and its original sizing policy.
            if (originalRect.x < 50 || originalRect.x > 90 || originalRect.y < 8 || originalRect.y > 32)
            { Restore(); Remember(pixelScale, chinese, viewportWidth, viewportHeight); return; }
            writtenRect.y = Mathf.Max(originalRect.y, height);
            if (Button) writtenRect.x = Mathf.Max(originalRect.x, 78f);
            Text.rectTransform.sizeDelta = writtenRect;
            Text.enableAutoSizing = true; Text.enableWordWrapping = false;
            Text.overflowMode = TextOverflowModes.Ellipsis;
            Text.fontSizeMin = writtenMin; Text.fontSizeMax = writtenMax;
            applied = true; Remember(pixelScale, chinese, viewportWidth, viewportHeight);
        }
        private void Remember(float scale, bool chinese, int width, int height)
        { lastScale = scale; lastWidth = width; lastHeight = height; lastFont = Text == null ? null : Text.font; lastChinese = chinese; }
        internal void Restore()
        {
            if (!applied || Text == null) return;
            if (Text.rectTransform.sizeDelta == writtenRect) Text.rectTransform.sizeDelta = originalRect;
            if (Mathf.Approximately(Text.fontSizeMin, writtenMin)) Text.fontSizeMin = originalMin;
            if (Mathf.Approximately(Text.fontSizeMax, writtenMax)) Text.fontSizeMax = originalMax;
            if (!Text.enableWordWrapping) Text.enableWordWrapping = originalWrap;
            if (Text.overflowMode == TextOverflowModes.Ellipsis) Text.overflowMode = originalOverflow;
            // Autosizing chooses the restored size at the next ordinary rebuild.
            // Do not overwrite a fixed size supplied by a different owner.
            if (Text.enableAutoSizing && originalAuto) Text.fontSize = originalSize;
            applied = false; lastScale = -1;
        }
        private void LateUpdate() { Refresh(); }
        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); }
    }
}
