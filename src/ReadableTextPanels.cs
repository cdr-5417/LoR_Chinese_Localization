using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class ReadableTextPanels
    {
        private static readonly FieldInfo DialogText = AccessTools.Field(typeof(CharacterDialogLog), "DialogText");
        private static readonly FieldInfo ExtraText = AccessTools.Field(typeof(CharacterDialogLog), "extraText");
        private static readonly FieldInfo ModText = AccessTools.Field(typeof(UI.UIModPopup), "_infoText");
        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(CharacterDialogLog), "Init", new[] { typeof(WorkParser.Dialog), typeof(Font) }),
                postfix: new HarmonyMethod(typeof(ReadableTextPanels), "AfterDialog"));
            harmony.Patch(AccessTools.Method(typeof(CharacterDialogLog), "Init", new[] { typeof(string), typeof(bool), typeof(Font) }),
                postfix: new HarmonyMethod(typeof(ReadableTextPanels), "AfterExtra"));
            harmony.Patch(AccessTools.Method(typeof(UI.UIModPopup), "SetInfo"),
                postfix: new HarmonyMethod(typeof(ReadableTextPanels), "AfterMod"));
        }
        private static void AfterDialog(CharacterDialogLog __instance) { Bind(DialogText.GetValue(__instance) as Text, true, 28); }
        private static void AfterExtra(CharacterDialogLog __instance) { Bind(ExtraText.GetValue(__instance) as Text, true, 30); }
        private static void AfterMod(UI.UIModPopup __instance) { Bind(ModText.GetValue(__instance) as Text, false, 14); }
        internal static ReadableTextPanel Bind(Text text, bool dialogue, int size)
        {
            if (text == null) return null;
            var panel = text.GetComponent<ReadableTextPanel>();
            if (panel == null) panel = text.gameObject.AddComponent<ReadableTextPanel>();
            panel.Source = text; panel.Dialogue = dialogue; panel.Size = size;
            panel.Refresh(true); return panel;
        }
    }

    // The original Text and its rectangle remain native data/input targets. Only
    // its rendering is replaced, inside the same rectangle; no reparenting of
    // native controls, per-frame scene scans, or font/material instances.
    public sealed class ReadableTextPanel : MonoBehaviour
    {
        [SerializeField] internal Text Source;
        [SerializeField] internal bool Dialogue;
        [SerializeField] internal int Size;
        [SerializeField] private RectTransform view, content;
        [SerializeField] private Text display;
        [SerializeField] private ReadableTextScroll scroll;
        [SerializeField] private Scrollbar bar;
        [SerializeField] private bool hidingSource, sourceWasEnabled;
        private LatinWordWrap plan;
        private bool measured;
        private string previous;
        private TextGenerationSettings previousSettings;
        private int previousSize;
        private bool previousDialogue;
        internal Text Display { get { return display; } }
        internal ReadableTextScroll Scroll { get { return scroll; } }

        private void OnEnable() { measured = false; }
        private void LateUpdate() { Refresh(false); }
        internal void Refresh(bool reset)
        {
            if (!isActiveAndEnabled || Source == null) return;
            if ((Dialogue && !ModSettings.IsChinese) || Source.font == null ||
                (!hidingSource && !Source.enabled)) { Restore(); return; }
            Vector2 extent = Source.rectTransform.rect.size;
            if (extent.x < 2 || extent.y < 2) { Restore(); return; }
            EnsureView();
            if (!hidingSource) { sourceWasEnabled = Source.enabled; hidingSource = true; }
            Source.enabled = false;
            if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
            display.color = Source.color;
            display.material = Source.material;
            var settings = Source.GetGenerationSettings(extent); settings.color = Color.white;
            string value = Source.text ?? string.Empty;
            bool contentChanged = previous != value;
            if (!reset && measured && !contentChanged && settings.Equals(previousSettings) &&
                Size == previousSize && Dialogue == previousDialogue) return;
            float oldRange = Mathf.Max(0, content.rect.height - view.rect.height);
            float progress = oldRange > .01f ? Mathf.Clamp01(content.anchoredPosition.y / oldRange) : 0;
            display.font = Source.font; display.fontStyle = Source.fontStyle;
            display.supportRichText = Source.supportRichText;
            display.fontSize = Mathf.Max(1, Size); display.resizeTextForBestFit = false;
            display.lineSpacing = Source.lineSpacing; display.alignment = Source.alignment;
            display.alignByGeometry = Source.alignByGeometry;
            display.horizontalOverflow = HorizontalWrapMode.Wrap;
            display.verticalOverflow = VerticalWrapMode.Overflow;
            float height = Layout(value, 0, extent.y);
            bool overflow = height > extent.y + .5f;
            float barWidth = Mathf.Clamp(Size * .4f, 6, 12);
            if (overflow) height = Layout(value, barWidth + 6, extent.y);
            content.sizeDelta = new Vector2(content.sizeDelta.x, Mathf.Max(height, extent.y));
            scroll.vertical = overflow; scroll.scrollSensitivity = Mathf.Max(24, Size * 3);
            scroll.ForwardRoot = Dialogue ? Source.transform : null;
            bar.gameObject.SetActive(overflow);
            var br = (RectTransform)bar.transform;
            br.sizeDelta = new Vector2(barWidth, -4);
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, reset || contentChanged ? 0 : progress * Mathf.Max(0, height - extent.y));
            // Synchronize the handle without feeding its old value back into
            // the new content (including the editor's prelayout callback).
            bar.size = Mathf.Clamp01(extent.y / Mathf.Max(height, extent.y));
            bar.SetValueWithoutNotify(reset || contentChanged ? 1 : 1 - progress);
            previous = value; previousSettings = settings; previousSize = Size; previousDialogue = Dialogue; measured = true;
        }
        private float Layout(string value, float reserve, float viewportHeight)
        {
            content.sizeDelta = new Vector2(-reserve, viewportHeight);
            if (Dialogue)
            {
                if (plan == null) plan = new LatinWordWrap();
                plan.Prepare(display, value); display.text = plan.Prefix(value.Length);
            }
            else display.text = value;
            return Mathf.Ceil(display.preferredHeight) + 2;
        }
        private void EnsureView()
        {
            if (view != null) return;
            var root = new GameObject("LoR Readable Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
            view = (RectTransform)root.transform; view.SetParent(transform, false);
            view.anchorMin = Vector2.zero; view.anchorMax = Vector2.one;
            view.offsetMin = view.offsetMax = Vector2.zero;
            var hit = root.GetComponent<Image>(); hit.color = Color.clear; hit.raycastTarget = true;
            scroll = root.AddComponent<ReadableTextScroll>(); scroll.horizontal = false; scroll.inertia = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.viewport = view;
            var textObject = new GameObject("Content", typeof(RectTransform), typeof(CanvasRenderer));
            content = (RectTransform)textObject.transform; content.SetParent(view, false);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0, 1);
            content.anchoredPosition = Vector2.zero;
            display = textObject.AddComponent<Text>(); display.raycastTarget = false;
            scroll.content = content;
            var track = new GameObject("Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var tr = (RectTransform)track.transform; tr.SetParent(view, false);
            tr.anchorMin = new Vector2(1, 0); tr.anchorMax = Vector2.one; tr.pivot = new Vector2(1, .5f); tr.anchoredPosition = new Vector2(-2, 0);
            track.GetComponent<Image>().color = new Color(.8f, .7f, .5f, .16f);
            var handleObject = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var handle = (RectTransform)handleObject.transform; handle.SetParent(tr, false);
            handle.anchorMin = Vector2.zero; handle.anchorMax = Vector2.one; handle.offsetMin = handle.offsetMax = Vector2.zero;
            handleObject.GetComponent<Image>().color = new Color(.9f, .8f, .6f, .75f);
            bar = track.AddComponent<Scrollbar>(); bar.handleRect = handle; bar.targetGraphic = handleObject.GetComponent<Image>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            var navigation = new Navigation(); navigation.mode = Navigation.Mode.None; bar.navigation = navigation;
            scroll.verticalScrollbar = bar;
        }
        internal void Restore()
        {
            if (hidingSource && Source != null) Source.enabled = sourceWasEnabled;
            hidingSource = false; measured = false;
            if (view != null) view.gameObject.SetActive(false);
        }
        private void OnDisable() { Restore(); }
        private void OnDestroy()
        {
            Restore();
            if (plan != null) { plan.Dispose(); plan = null; }
            if (view != null)
            {
                if (Application.isPlaying) Destroy(view.gameObject);
                else DestroyImmediate(view.gameObject);
            }
        }
    }

    // Wheel events over short log entries still reach the native history list.
    // A long entry consumes them only while it can scroll in that direction.
    public sealed class ReadableTextScroll : ScrollRect
    {
        [SerializeField] internal Transform ForwardRoot;
        public override void OnScroll(PointerEventData eventData)
        {
            if (eventData == null) return;
            float range = content == null || viewport == null ? 0 : content.rect.height - viewport.rect.height;
            float delta = Mathf.Abs(eventData.scrollDelta.y) >= Mathf.Abs(eventData.scrollDelta.x) ? eventData.scrollDelta.y : eventData.scrollDelta.x;
            float y = content == null ? 0 : content.anchoredPosition.y;
            bool canScroll = vertical && range > .5f && ((delta < 0 && y < range - .5f) || (delta > 0 && y > .5f));
            if (canScroll) base.OnScroll(eventData);
            else if (ForwardRoot != null) ExecuteEvents.ExecuteHierarchy(ForwardRoot.gameObject, eventData, ExecuteEvents.scrollHandler);
        }
    }
}
