using System;
using LoROptionLocalization;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    // A normal Unity button, with a Cancel handler only on the buttons inside our modal.
    public sealed class ModOptionModalButton : Button, ICancelHandler
    {
        internal ModOptionUiBehaviour Owner;
        internal Image Artwork;
        internal TMP_Text Caption;
        private bool _pointer, _navigationFocus;

        internal void RefreshTint()
        {
            bool bright = IsInteractable() && (_pointer || _navigationFocus);
            var manager = UI.UIColorManager.Manager;
            Color color = manager == null
                ? (bright ? new Color(.1333333f, 1f, .8941177f) : new Color(.9372549f, .7607843f, .5058824f))
                : manager.GetUIColor((UI.UIColor)(bright ? 1 : 0));
            if (Artwork != null) Artwork.color = color;
            if (Caption != null) Caption.color = color;
        }

        public override void OnPointerEnter(PointerEventData data)
        {
            base.OnPointerEnter(data);
            _pointer = true;
            RefreshTint();
        }

        public override void OnPointerExit(PointerEventData data)
        {
            base.OnPointerExit(data);
            _pointer = false;
            RefreshTint();
        }

        public override void OnSelect(BaseEventData data)
        {
            base.OnSelect(data);
            _navigationFocus = UI.UIControlManager.isControllerInput || data is AxisEventData;
            RefreshTint();
        }

        public override void OnDeselect(BaseEventData data)
        {
            base.OnDeselect(data);
            _navigationFocus = false;
            RefreshTint();
        }

        internal void ClearHover()
        {
            _pointer = false;
            _navigationFocus = false;
            RefreshTint();
        }

        protected override void OnDisable()
        {
            ClearHover();
            base.OnDisable();
        }

        public void OnCancel(BaseEventData data)
        {
            if (Owner == null || ModOptionUiBehaviour.OpenModal != Owner) return;
            data.Use();
            Owner.RequestCancel();
        }
    }

    public sealed class ModOptionUiBehaviour : MonoBehaviour
    {
        private const string ApplyName = "[Button]Apply";
        private const float FooterGap = 54f;
        private const float EntryWidth = 220f;
        private const float ButtonPaddingX = 22f;
        private static readonly Color Gold = new Color(.92f, .78f, .55f, 1f);
        private static readonly Color Pale = new Color(.98f, .92f, .81f, 1f);

        internal static ModOptionUiBehaviour OpenModal;
        internal static int LastCloseFrame = -1;

        private TMP_Dropdown _language;
        private Selectable _apply, _reset, _texture;
        private ModOptionModalButton _entry, _close;
        private InlineModOptionUiBehaviour _popupRows;
        private bool _wasExpanded;

        private TMP_Text _fontSource, _headingFont, _labelFont, _resetCaption;
        private Image _buttonArt, _panelBackground, _panelFrame, _lineArt, _headingIcon;
        private TextMeshProUGUI _entryText, _title, _hint, _closeText;
        private RectTransform _overlay, _panel;
        private Vector2 _lastOverlaySize = new Vector2(-1f, -1f);
        private OptionUiStrings _strings;
        private int _languageValue = -1;
        private bool _battleLocked;
        private bool _building;
        private Selectable _navOwner, _oldNeighbour;
        private bool _navLeft;

        internal static ModOptionUiBehaviour Ensure(UI.UIOptionWindow window)
        {
            var ui = window.GetComponent<ModOptionUiBehaviour>();
            if (ui == null) ui = window.gameObject.AddComponent<ModOptionUiBehaviour>();
            ui._language = ModOptionUiPatches.GetLanguageDropdown(window);
            ui._texture = ModOptionUiPatches.GetTexQualityDropdown(window);
            ui.EnsureView();
            return ui;
        }

        private void EnsureView()
        {
            if (_entry != null || _building || _language == null) return;
            RectTransform applyRect = null;
            foreach (var rect in GetComponentsInChildren<RectTransform>(true))
            {
                if (rect.name != ApplyName || rect.parent == null || rect.parent.name != "OptionRootPanel") continue;
                applyRect = rect;
                break;
            }
            if (applyRect == null) return; // Unknown prefab: never put new controls over another mod.
            _building = true;
            try
            {
                _apply = applyRect.GetComponent<Selectable>();
                ReadNativeSkin(applyRect);
                foreach (var item in applyRect.parent.GetComponentsInChildren<Selectable>(true))
                    if (item.name == "ResetButton") { _reset = item; break; }
                var resetLabel = _reset == null ? null : _reset.transform.Find("Text (TMP)");
                _resetCaption = resetLabel == null ? null : resetLabel.GetComponent<TMP_Text>();

                _entry = MakeButton(applyRect.parent, "LoRSettingsEntry", OpenPanel, out _entryText);
                PlaceEntry((RectTransform)_entry.transform, applyRect);
                _entry.gameObject.SetActive(false);

                _overlay = MakeRect(transform, "LoRSettingsOverlay");
                _overlay.gameObject.SetActive(false);
                _overlay.anchorMin = Vector2.zero;
                _overlay.anchorMax = Vector2.one;
                _overlay.offsetMin = _overlay.offsetMax = Vector2.zero;
                AddImage(_overlay, new Color(0f, 0f, 0f, .68f), true);

                _panel = MakeRect(_overlay, "LoRSettingsPanel");
                Place(_panel, 0f, 0f, 660f, 420f);
                AddImage(_panel, Color.clear, true);
                var background = MakeRect(_panel, "NativeSettingsBackdrop");
                Place(background, 0f, 0f, 660f, 420f);
                CopyImage(background, _panelBackground, new Color(.055f, .045f, .04f, .97f));
                var frame = MakeRect(_panel, "NativeSettingsFrame");
                Place(frame, 0f, 0f, 660f, 420f);
                CopyImage(frame, _panelFrame, Color.clear);
                var icon = MakeRect(_panel, "NativeSettingsIcon");
                Place(icon, -231f, 147f, 52f, 52f);
                CopyImage(icon, _headingIcon, Color.clear);
                _title = MakeText(_panel, "Title", 31f, TextAlignmentOptions.MidlineLeft);
                Place(_title.rectTransform, 10f, 147f, 410f, 54f);
                AddRule(_panel, "HeaderLine", 106f, 527f);

                _hint = MakeText(_panel, "StoryF6Hint", 18f, TextAlignmentOptions.Center);
                Place(_hint.rectTransform, 0f, -109f, 550f, 34f);
                _close = MakeButton(_panel, "Back", ClosePanel, out _closeText);
                _close.Owner = this;
                Place((RectTransform)_close.transform, 0f, -161f, 175f, 44f);

                _entry.gameObject.SetActive(true);
                Debug.Log("[LoROptions] Settings entry attached below Game Settings.");
            }
            finally { _building = false; }
        }

        private void ReadNativeSkin(RectTransform applyRect)
        {
            Transform root = applyRect.parent;
            var left = _language.transform.parent;
            _fontSource = applyRect.GetComponentInChildren<TextMeshProUGUI>(true);
            if (_fontSource == null) _fontSource = _language.captionText;
            _labelFont = InlineModOptionUiBehaviour.FindFixedLabelTemplate(_language);
            var title = left.Find("[Rect]Left_Title/[Text]Title_TextMesh");
            _headingFont = title == null ? null : title.GetComponent<TMP_Text>();
            _buttonArt = GetArt(applyRect, "[Image]buttonImage");
            _panelBackground = GetArt(root, "BackgroundImage");
            _panelFrame = GetArt(left, "[Image]LeftFrame");
            _headingIcon = GetArt(left, "[Rect]Left_Title/[Image]Title_Icon");
            _lineArt = GetArt(root, "[Layout]PanelLayout/CenterPanel/[Image]LineFrame");
        }

        private static Image GetArt(Transform root, string path)
        {
            if (root == null) return null;
            var node = root.Find(path);
            return node == null ? null : node.GetComponent<Image>();
        }

        private void PlaceEntry(RectTransform entry, RectTransform apply)
        {
            var leftPanel = _language.transform.parent;
            var frame = GetArt(leftPanel, "[Image]LeftFrame");
            var region = frame == null ? leftPanel as RectTransform : frame.rectTransform;
            var parent = apply.parent as RectTransform;
            if (region != null && parent != null && region.rect.width > 280f)
            {
                // Match the centerline and bottom of the game-settings panel (p1),
                // irrespective of screen scale or where the Apply button is anchored.
                var corners = new Vector3[4];
                region.GetWorldCorners(corners);
                var centerBottom = parent.InverseTransformPoint((corners[0] + corners[3]) * .5f);
                apply.GetWorldCorners(corners);
                var applyCenter = parent.InverseTransformPoint((corners[0] + corners[2]) * .5f);
                var center = parent.rect.center;
                Place(entry, centerBottom.x - center.x, applyCenter.y - center.y, EntryWidth, 44f);
                return;
            }
            entry.anchorMin = apply.anchorMin;
            entry.anchorMax = apply.anchorMax;
            entry.pivot = new Vector2(.5f, .5f);
            entry.sizeDelta = new Vector2(EntryWidth, 44f);
            entry.anchoredPosition = apply.anchoredPosition -
                new Vector2(ApplyLeftExtent(apply) + entry.sizeDelta.x * .5f + FooterGap, 0f);
        }

        private float ApplyLeftExtent(RectTransform apply)
        {
            float left = apply.rect.xMin;
            var outline = _buttonArt == null ? null : _buttonArt.rectTransform;
            if (outline != null)
            {
                var corners = new Vector3[4];
                outline.GetWorldCorners(corners);
                foreach (var corner in corners)
                    left = Mathf.Min(left, apply.InverseTransformPoint(corner).x);
            }
            return Mathf.Max(0f, -left);
        }

        private static Image CopyImage(RectTransform destination, Image source, Color fallback)
        {
            var result = AddImage(destination, fallback, false);
            if (source == null || source.sprite == null) return result;
            result.sprite = source.sprite;
            result.type = source.type;
            result.fillCenter = source.fillCenter;
            result.preserveAspect = source.preserveAspect;
            result.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            result.color = source.color;
            return result;
        }

        private void AddRule(Transform parent, string name, float y, float width)
        {
            var rule = MakeRect(parent, name);
            Place(rule, 0f, y, width, _lineArt == null ? 1f : 4f);
            var graphic = CopyImage(rule, _lineArt, Gold);
            if (name != "HeaderLine") { var color = graphic.color; color.a *= .46f; graphic.color = color; }
        }

        private static RectTransform MakeRect(Transform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static Image AddImage(RectTransform rect, Color color, bool raycast)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private TextMeshProUGUI MakeText(Transform parent, string name, float size, TextAlignmentOptions alignment)
        {
            var text = MakeRect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            text.raycastTarget = false;
            text.richText = false;
            text.color = Pale;
            text.fontSize = size;
            text.enableWordWrapping = false;
            text.alignment = alignment;
            if (_fontSource != null) text.font = _fontSource.font;
            return text;
        }

        private ModOptionModalButton MakeButton(
            Transform parent, string name, UnityAction action, out TextMeshProUGUI label)
        {
            RectTransform rect = MakeRect(parent, name);
            // The native artwork is drawn larger than its hitbox. Keep decorative
            // images raycast-free and give this button its own precise target.
            AddImage(rect, Color.clear, true);
            var art = MakeRect(rect, "NativeButtonArt");
            art.anchorMin = Vector2.zero; art.anchorMax = Vector2.one;
            art.offsetMin = new Vector2(0f, -4f);
            art.offsetMax = new Vector2(0f, 4f);
            var image = CopyImage(art, _buttonArt, new Color(.26f, .19f, .13f, 1f));
            var button = rect.gameObject.AddComponent<ModOptionModalButton>();
            button.targetGraphic = image;
            // Native Apply uses its TMP prefab typography and a gold/cyan tint,
            // not a second outline sprite after a mouse click.
            button.transition = Selectable.Transition.None;
            button.Artwork = image;
            button.onClick.AddListener(action);
            var nativeLabel = _fontSource as TextMeshProUGUI;
            if (nativeLabel != null)
            {
                label = Instantiate(nativeLabel.gameObject, rect, false).GetComponent<TextMeshProUGUI>();
                label.gameObject.name = "Text";
                OptionUiStrings.OwnLabel(label);
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
                label.richText = false;
                label.enableWordWrapping = false;
            }
            else label = MakeText(rect, "Text", 23f, TextAlignmentOptions.Center);
            button.Caption = label;
            button.RefreshTint();
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(ButtonPaddingX, 0f);
            label.rectTransform.offsetMax = new Vector2(-ButtonPaddingX, 0f);
            return button;
        }

        private void OnDisable()
        {
            if (_overlay != null) _overlay.gameObject.SetActive(false);
            if (OpenModal == this) OpenModal = null;
            _wasExpanded = false;
            RestoreNativeEdge();
        }

        private void Update()
        {
            if (_entry == null) { EnsureView(); if (_entry == null) return; Refresh(); }
            if (_navOwner != null && !CanNavigate(_navOwner)) ConnectFooter();
            if (_languageValue != _language.value || _battleLocked != LocalizationLayers.IsBattleActive ||
                _strings != OptionUiStrings.Current) Refresh();
            if (OpenModal != this) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { RequestCancel(); return; }
            _wasExpanded = _popupRows != null && _popupRows.HasExpandedDropdown;
            FitPanel();
            var es = EventSystem.current;
            if (es != null && (es.currentSelectedGameObject == null ||
                !es.currentSelectedGameObject.transform.IsChildOf(_overlay)))
                Focus(FirstAvailable());
        }

        internal void Refresh()
        {
            var strings = OptionUiStrings.Current;
            strings.LocalizeLanguageList(_language);
            if (_entry == null || _close == null || _language == null) return;
            _languageValue = _language.value;
            _battleLocked = LocalizationLayers.IsBattleActive;
            _strings = strings;

            UpdateButtonText(_entry, _entryText, strings.SettingsEntry);
            UpdateText(_title, strings.SettingsTitle, _headingFont);
            ModOptionShortcutStyle.Refresh(_hint, strings.Shortcut, _labelFont ?? _fontSource);
            UpdateButtonText(_close, _closeText, strings.Back);
            if (_popupRows != null && _popupRows.isActiveAndEnabled) _popupRows.Refresh();
            ConnectFooter();
        }

        private void UpdateButtonText(ModOptionModalButton button, TextMeshProUGUI text, string value)
        {
            if (_fontSource != null && _fontSource.font != null && text.font != _fontSource.font)
            {
                text.font = _fontSource.font;
                if (_fontSource.fontSharedMaterial != null) text.fontSharedMaterial = _fontSource.fontSharedMaterial;
            }
            // Apply has a different label size and is scaled by its parent button.
            // Use the actual Reset Volume point size; only auto-shrink when a longer
            // non-Chinese caption (e.g. English) would overflow the button's text box.
            if (_resetCaption != null && _resetCaption.fontSize > 0f)
            {
                float targetSize = _resetCaption.fontSize;
                text.enableAutoSizing = false;
                text.fontSize = targetSize;
                float available = text.rectTransform.rect.width;
                if (available <= 0f) available = ((RectTransform)button.transform).sizeDelta.x - ButtonPaddingX * 2f;
                if (available > 0f && text.GetPreferredValues(value).x > available)
                {
                    text.enableAutoSizing = true;
                    text.fontSizeMax = targetSize;
                    text.fontSizeMin = 14f;
                }
            }
            if (text.text != value) text.text = value;
            button.RefreshTint();
        }

        private void UpdateText(TextMeshProUGUI text, string value, TMP_Text native = null)
        {
            native = native != null ? native : _fontSource;
            if (native != null)
            {
                if (native.font != null && text.font != native.font) text.font = native.font;
                if (native.fontSharedMaterial != null && text.fontSharedMaterial != native.fontSharedMaterial)
                    text.fontSharedMaterial = native.fontSharedMaterial;
                text.fontStyle = native.fontStyle;
                text.color = native.color;
            }
            if (text.text != value) text.text = value;
        }

        private void ConnectFooter()
        {
            // In the stock prefab Reset wraps to the sound slider, while Texture
            // Quality has a free Down edge. Avoid taking an edge added by another mod.
            if (_navOwner != null && !CanNavigate(_navOwner)) RestoreNativeEdge();
            if (_navOwner != null)
            {
                var prior = _navOwner.navigation;
                if ((_navLeft ? prior.selectOnLeft : prior.selectOnDown) != _entry)
                { _navOwner = null; _oldNeighbour = null; }
            }
            if (_navOwner == null && !AddNativeEdge(_language, false, null) &&
                !AddNativeEdge(_texture, false, null) && !AddNativeEdge(_reset, false, _apply))
                AddNativeEdge(_apply, true, null);
            var nav = Grid();
            nav.selectOnRight = CanNavigate(_apply) ? _apply : null;
            nav.selectOnUp = _navOwner != null && _navOwner != _apply
                ? _navOwner : CanNavigate(_reset) ? _reset : null;
            _entry.navigation = nav;
        }

        private static bool CanNavigate(Selectable selectable)
        {
            return selectable != null && selectable.isActiveAndEnabled && selectable.IsInteractable();
        }

        private bool AddNativeEdge(Selectable from, bool left, Selectable allow)
        {
            if (!CanNavigate(from)) return false;
            var nav = from.navigation;
            if (nav.mode != Navigation.Mode.Explicit) return false;
            Selectable previous = left ? nav.selectOnLeft : nav.selectOnDown;
            if (previous != null && previous != allow) return false;
            if (left) nav.selectOnLeft = _entry;
            else nav.selectOnDown = _entry;
            from.navigation = nav;
            _navOwner = from;
            _navLeft = left;
            _oldNeighbour = previous;
            return true;
        }

        private void RestoreNativeEdge()
        {
            if (_navOwner == null) return;
            var nav = _navOwner.navigation;
            if (_navLeft && nav.selectOnLeft == _entry) { nav.selectOnLeft = _oldNeighbour; _navOwner.navigation = nav; }
            if (!_navLeft && nav.selectOnDown == _entry) { nav.selectOnDown = _oldNeighbour; _navOwner.navigation = nav; }
            _navOwner = null;
            _oldNeighbour = null;
        }

        private static Navigation Grid() { return new Navigation { mode = Navigation.Mode.Explicit }; }

        private void OpenPanel()
        {
            if (_overlay == null || OpenModal == this) return;
            _entry.ClearHover();
            _overlay.SetAsLastSibling();
            _overlay.gameObject.SetActive(true);
            OpenModal = this;
            _lastOverlaySize = new Vector2(-1f, -1f);
            try
            {
                // UIOptionDropdown.Awake assigns the TMP_Dropdown it needs for
                // highlighting. Do not clone or bind it under an inactive panel.
                if (_popupRows == null)
                    _popupRows = InlineModOptionUiBehaviour.EnsureForPopup(GetComponent<UI.UIOptionWindow>(), _panel, _close);
            }
            catch (Exception error)
            {
                Debug.LogError("[LoROptions] Could not initialize visible dropdowns: " + error);
                ClosePanel();
                return;
            }
            FitPanel();
            Refresh();
            Focus(FirstAvailable());
        }

        internal bool OwnsPopupDropdown(TMP_Dropdown dropdown)
        {
            return _popupRows != null && dropdown != null &&
                dropdown.transform.parent == _popupRows.transform;
        }

        internal void RequestCancel()
        {
            if (OpenModal != this || LastCloseFrame == Time.frameCount) return;
            // TMP handles its own Cancel; do not close the parent from a second Escape
            // dispatch in the same frame when the native list just dismissed itself.
            if (_popupRows != null && (_popupRows.DismissExpandedDropdown() || _wasExpanded))
            {
                LastCloseFrame = Time.frameCount;
                _wasExpanded = false;
                return;
            }
            ClosePanel();
        }

        internal void ClosePanel()
        {
            if (OpenModal != this) return;
            OpenModal = null;
            _wasExpanded = false;
            LastCloseFrame = Time.frameCount;
            if (_popupRows != null && _popupRows.isActiveAndEnabled) _popupRows.DismissExpandedDropdown();
            _overlay.gameObject.SetActive(false);
            NativeOptionTextRefresh.Apply(GetComponent<UI.UIOptionWindow>());
            if (_entry != null && _entry.isActiveAndEnabled)
            {
                _entry.ClearHover();
                Focus(_entry);
            }
        }

        private Selectable FirstAvailable()
        {
            return _popupRows == null ? _close : _popupRows.FirstPopupControl();
        }

        private static void Focus(Selectable control)
        {
            if (control != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(control.gameObject);
        }

        private void FitPanel()
        {
            Rect available = _overlay.rect;
            if (available.size == _lastOverlaySize) return;
            _lastOverlaySize = available.size;
            float scale = Mathf.Clamp(Mathf.Min((available.width - 32f) / _panel.rect.width,
                (available.height - 32f) / _panel.rect.height), .1f, 1f);
            _panel.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
