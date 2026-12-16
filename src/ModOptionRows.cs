using System;
using System.Collections.Generic;
using System.Linq;
using LoROptionLocalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    public sealed class InlineModOptionUiBehaviour : MonoBehaviour
    {
        private UI.UIOptionWindow _window;
        private TMP_Dropdown _language;
        private TMP_Dropdown _modTranslation;
        private TMP_Dropdown _skillTranslation;
        private TMP_Dropdown _cardEnlargement;
        private TextMeshProUGUI _modLabel;
        private TextMeshProUGUI _skillLabel;
        private TextMeshProUGUI _cardLabel, _shortcut, _shortcutTypography;
        private bool _refreshing;
        private Selectable _afterLanguage, _popupBack;
        private int _lastLanguageValue = -1;
        private bool _lastBattleLocked;
        private bool _selectedChinese;
        private OptionUiStrings _lastStrings;

        internal static InlineModOptionUiBehaviour Ensure(UI.UIOptionWindow window)
        {
            var behaviour = window.GetComponent<InlineModOptionUiBehaviour>();
            if (behaviour != null) return behaviour;
            behaviour = window.gameObject.AddComponent<InlineModOptionUiBehaviour>();
            behaviour.Build(window);
            return behaviour;
        }

        internal static InlineModOptionUiBehaviour EnsureForPopup(
            UI.UIOptionWindow window, RectTransform panel, Selectable back)
        {
            var ui = panel.GetComponent<InlineModOptionUiBehaviour>();
            if (ui != null) return ui;
            ui = panel.gameObject.AddComponent<InlineModOptionUiBehaviour>();
            ui._popupBack = back;
            ui.Build(window);
            return ui;
        }

        private static void PlacePopupRow(
            TMP_Dropdown dropdown, TextMeshProUGUI label, float y, TMP_Dropdown template)
        {
            var rect = dropdown.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = template.GetComponent<RectTransform>().rect.size;
            rect.anchoredPosition = new Vector2(130f, y);
            if (label == null) return;
            var labelRect = label.rectTransform;
            labelRect.anchorMin = labelRect.anchorMax = labelRect.pivot = new Vector2(.5f, .5f);
            labelRect.sizeDelta = new Vector2(205f, 38f);
            labelRect.anchoredPosition = new Vector2(-118f, y);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = false;
        }

        internal Selectable FirstPopupControl()
        {
            if (Available(_modTranslation)) return _modTranslation;
            if (Available(_skillTranslation)) return _skillTranslation;
            if (Available(_cardEnlargement)) return _cardEnlargement;
            return _popupBack;
        }

        private TMP_Dropdown ExpandedPopupControl()
        {
            if (_modTranslation != null && _modTranslation.IsExpanded) return _modTranslation;
            if (_skillTranslation != null && _skillTranslation.IsExpanded) return _skillTranslation;
            if (_cardEnlargement != null && _cardEnlargement.IsExpanded) return _cardEnlargement;
            return null;
        }

        internal bool HasExpandedDropdown { get { return ExpandedPopupControl() != null; } }

        internal bool DismissExpandedDropdown()
        {
            var expanded = ExpandedPopupControl();
            if (expanded == null) return false;
            ResetDropdownHighlight(expanded);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(expanded.gameObject);
            return true;
        }

        private static bool Available(Selectable row) { return row != null && row.interactable; }

        private void UpdatePopupNavigation()
        {
            var order = new List<Selectable>(4);
            if (Available(_modTranslation)) order.Add(_modTranslation);
            if (Available(_skillTranslation)) order.Add(_skillTranslation);
            if (Available(_cardEnlargement)) order.Add(_cardEnlargement);
            order.Add(_popupBack);
            for (int i = 0; i < order.Count; i++)
            {
                order[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = order[(i + order.Count - 1) % order.Count],
                    selectOnDown = order[(i + 1) % order.Count]
                };
            }
            if (EventSystem.current == null || !gameObject.activeInHierarchy) return;
            var selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) return;
            var current = selected.GetComponent<TMP_Dropdown>();
            if (current != null && current.transform.IsChildOf(transform) && !current.interactable)
                EventSystem.current.SetSelectedGameObject(FirstPopupControl().gameObject);
        }

        private void Build(UI.UIOptionWindow window)
        {
            _window = window;
            _language = ModOptionUiPatches.GetLanguageDropdown(window);
            TMP_Dropdown template = _language;
            if (template == null)
            {
                Debug.LogError("[LoROptions] Language dropdown template not found.");
                return;
            }

            _afterLanguage = _language.navigation.selectOnDown;
            TextMeshProUGUI labelTemplate = FindFixedLabelTemplate(template);
            if (_popupBack != null)
            {
                // Same template, event triggers, and highlight/material rebinding as inline.
                _modTranslation = CreateDropdown(template, "LoRModTranslation", Vector2.zero, transform);
                _skillTranslation = CreateDropdown(template, "LoRSkillTranslation", Vector2.zero, transform);
                _cardEnlargement = CreateDropdown(template, "LoRCardEnlargement", Vector2.zero, transform);
                _modLabel = CreateFixedLabel(labelTemplate, "LoRModTranslationLabel", OptionUiStrings.Current.Mod, Vector2.zero, transform);
                _skillLabel = CreateFixedLabel(labelTemplate, "LoRSkillTranslationLabel", OptionUiStrings.Current.Skills, Vector2.zero, transform);
                _cardLabel = CreateFixedLabel(labelTemplate, "LoRCardEnlargementLabel", OptionUiStrings.Current.Cards, Vector2.zero, transform);
                PlacePopupRow(_modTranslation, _modLabel, 67f, template);
                PlacePopupRow(_skillTranslation, _skillLabel, 5f, template);
                PlacePopupRow(_cardEnlargement, _cardLabel, -57f, template);
            }
            else
            {
                _modTranslation = CreateDropdown(template, "LoRModTranslation", new Vector2(0f, SettingsOverlap.RowOffsets[0]));
                _skillTranslation = CreateDropdown(template, "LoRSkillTranslation", new Vector2(0f, SettingsOverlap.RowOffsets[1]));
                _cardEnlargement = CreateDropdown(template, "LoRCardEnlargement", new Vector2(0f, SettingsOverlap.RowOffsets[2]));
                _modLabel = CreateFixedLabel(labelTemplate, "LoRModTranslationLabel", OptionUiStrings.Current.Mod, new Vector2(0f, SettingsOverlap.RowOffsets[0]));
                _skillLabel = CreateFixedLabel(labelTemplate, "LoRSkillTranslationLabel", OptionUiStrings.Current.Skills, new Vector2(0f, SettingsOverlap.RowOffsets[1]));
                _cardLabel = CreateFixedLabel(labelTemplate, "LoRCardEnlargementLabel", OptionUiStrings.Current.Cards, new Vector2(0f, SettingsOverlap.RowOffsets[2]));
                _shortcutTypography = labelTemplate;
                _shortcut = CreateShortcutLabel(labelTemplate);
            }
            BindExternalHighlight(_modTranslation, _modLabel);
            BindExternalHighlight(_skillTranslation, _skillLabel);
            BindExternalHighlight(_cardEnlargement, _cardLabel);
            _modTranslation.onValueChanged.AddListener(OnModTranslationChanged);
            _skillTranslation.onValueChanged.AddListener(OnSkillTranslationChanged);
            _cardEnlargement.onValueChanged.AddListener(OnCardEnlargementChanged);
            Refresh();
        }

        private static void BindExternalHighlight(TMP_Dropdown dropdown, TextMeshProUGUI label)
        {
            if (dropdown == null || label == null) return;
            UIOptionDropdown effect = dropdown.GetComponent<UIOptionDropdown>();
            if (effect == null) return;
            // Both references point outside the cloned dropdown. Unity cannot remap
            // them to the separately cloned label; its underlay needs rebinding too.
            effect.colorTargetsExtern = new List<Graphic> { label };
            effect.tmpSetter = label.GetComponent<TextMeshProMaterialSetter>();
            SetDropdownInteractable(dropdown, dropdown.interactable, true);
        }

        private static void SetDropdownInteractable(
            TMP_Dropdown dropdown, bool interactable, bool initialize = false)
        {
            dropdown.interactable = interactable;
            UIOptionDropdown effect = dropdown.GetComponent<UIOptionDropdown>();
            if (effect == null || (!initialize && effect.isDisabled == !interactable)) return;
            // Clear a hovered/expanded state before disabling it. The native setter
            // changes vertex colors only, so synchronize this label's underlay too.
            ResetDropdownHighlight(dropdown);
            effect.SetDisabled(!interactable);
            if (effect.tmpSetter != null)
            {
                effect.tmpSetter.underlayColor = interactable
                    ? effect.colorNormal : effect.colorDisalbed;
                effect.tmpSetter.InitMaterialProperty();
            }
        }

        private static void ResetDropdownHighlight(TMP_Dropdown dropdown)
        {
            if (dropdown == null) return;
            dropdown.Hide();
            UIOptionDropdown effect = dropdown.GetComponent<UIOptionDropdown>();
            if (effect != null && effect.isActiveAndEnabled) effect.OnPointerExit();
        }

        private void OnDisable()
        {
            ResetDropdownHighlight(_modTranslation);
            ResetDropdownHighlight(_skillTranslation);
            ResetDropdownHighlight(_cardEnlargement);
        }

        internal static TextMeshProUGUI FindFixedLabelTemplate(TMP_Dropdown dropdown)
        {
            RectTransform dropdownRect = dropdown.GetComponent<RectTransform>();
            TextMeshProUGUI[] candidates = dropdown.transform.parent
                .GetComponentsInChildren<TextMeshProUGUI>(true)
                .Where(text => !text.transform.IsChildOf(dropdown.transform))
                .ToArray();
            TextMeshProUGUI native = candidates.FirstOrDefault(text => text.name == "[Text]Left_langText");
            if (native != null) return native;
            TextMeshProUGUI languageLabel = candidates.FirstOrDefault(text =>
            {
                string value = text.text ?? string.Empty;
                return value.IndexOf("语言", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("語言", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("Language", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("言語", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("언어", StringComparison.OrdinalIgnoreCase) >= 0;
            });
            if (languageLabel != null) return languageLabel;
            return candidates
                .OrderBy(text =>
                {
                    RectTransform rect = text.rectTransform;
                    float y = Math.Abs(rect.anchoredPosition.y - dropdownRect.anchoredPosition.y);
                    float leftPenalty = rect.anchoredPosition.x < dropdownRect.anchoredPosition.x ? 0f : 10000f;
                    return y + leftPenalty;
                })
                .FirstOrDefault();
        }

        private static TextMeshProUGUI CreateShortcutLabel(TextMeshProUGUI template)
        {
            if (template == null) return null;
            // A static caption, without the template's loader or material effect.
            var go = new GameObject("LoRStoryCompareShortcutLabel", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            var original = template.rectTransform;
            rect.SetParent(original.parent, false);
            rect.anchorMin = original.anchorMin;
            rect.anchorMax = original.anchorMax;
            rect.pivot = original.pivot;
            rect.localRotation = original.localRotation;
            rect.localScale = original.localScale;
            rect.anchoredPosition3D = original.anchoredPosition3D + new Vector3(0f, -253f, 0f);
            rect.sizeDelta = new Vector2(Mathf.Max(original.sizeDelta.x, 720f), original.sizeDelta.y);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.fontSize = template.fontSize;
            label.characterSpacing = template.characterSpacing;
            label.margin = template.margin;
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        private static TextMeshProUGUI CreateFixedLabel(
            TextMeshProUGUI template, string name, string text, Vector2 offset, Transform parent = null)
        {
            if (template == null) return null;
            GameObject clone = Instantiate(template.gameObject, parent != null ? parent : template.transform.parent, false);
            clone.name = name;
            TextMeshProUGUI label = clone.GetComponent<TextMeshProUGUI>();
            OptionUiStrings.OwnLabel(label);
            label.rectTransform.anchoredPosition = template.rectTransform.anchoredPosition + offset;
            label.text = text;
            return label;
        }

        private static TMP_Dropdown CreateDropdown(
            TMP_Dropdown template, string name, Vector2 offset, Transform parent = null)
        {
            GameObject clone = Instantiate(template.gameObject, parent != null ? parent : template.transform.parent, false);
            clone.name = name;
            RectTransform rect = clone.GetComponent<RectTransform>();
            RectTransform templateRect = template.GetComponent<RectTransform>();
            rect.anchoredPosition = templateRect.anchoredPosition + offset;
            TMP_Dropdown dropdown = clone.GetComponent<TMP_Dropdown>();
            dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
            dropdown.ClearOptions();
            dropdown.AddOptions(new List<TMP_Dropdown.OptionData>
            {
                new TMP_Dropdown.OptionData(OptionUiStrings.Current.On),
                new TMP_Dropdown.OptionData(OptionUiStrings.Current.Off)
            });
            return dropdown;
        }

        private void Update()
        {
            bool battleLocked = LocalizationLayers.IsBattleActive;
            if ((_language != null && _lastLanguageValue != _language.value) ||
                battleLocked != _lastBattleLocked || _lastStrings != OptionUiStrings.Current)
            {
                Refresh();
            }
        }

        private void LateUpdate()
        {
            if (_modTranslation == null || !_modTranslation.gameObject.activeInHierarchy) return;
            // Keep locked/non-Chinese captions pinned if TMP_Dropdown.RefreshShownValue resets them.
            if (!_selectedChinese)
            {
                SetCaption(_modTranslation, false);
                SetCaption(_skillTranslation, false, _lastBattleLocked);
                SetCaption(_cardEnlargement, false);
            }
            else if (_lastBattleLocked)
            {
                SetCaption(_skillTranslation, true, true);
            }
        }

        internal void Refresh()
        {
            if (_modTranslation == null || _skillTranslation == null || _cardEnlargement == null) return;
            _refreshing = true;
            OptionUiStrings strings = OptionUiStrings.Current;
            if (_lastStrings != null && _lastStrings != strings)
            {
                _modTranslation.Hide();
                _skillTranslation.Hide();
                _cardEnlargement.Hide();
            }
            _lastStrings = strings;
            strings.LocalizeLanguageList(_language);
            SetOptionStrings(_modTranslation, strings);
            SetOptionStrings(_skillTranslation, strings);
            SetOptionStrings(_cardEnlargement, strings);
            if (_modLabel != null) _modLabel.text = strings.Mod;
            if (_skillLabel != null) _skillLabel.text = strings.Skills;
            if (_cardLabel != null) _cardLabel.text = strings.Cards;
            ModOptionShortcutStyle.Refresh(_shortcut, strings.Shortcut, _shortcutTypography);
            if (_language != null) _lastLanguageValue = _language.value;
            _selectedChinese = IsSelectedLanguageChinese();
            _lastBattleLocked = LocalizationLayers.IsBattleActive;
            SetDropdownInteractable(_modTranslation, _selectedChinese);
            SetDropdownInteractable(_skillTranslation, _selectedChinese && !_lastBattleLocked &&
                ModSettings.Data.ModTranslationEnabled);
            SetDropdownInteractable(_cardEnlargement, _selectedChinese);
            _modTranslation.value = ModSettings.Data.ModTranslationEnabled ? 0 : 1;
            _skillTranslation.value = ModSettings.Data.SkillTranslationEnabled ? 0 : 1;
            _cardEnlargement.value = ModSettings.Data.CardEnlargementEnabled ? 0 : 1;
            _modTranslation.RefreshShownValue();
            _skillTranslation.RefreshShownValue();
            _cardEnlargement.RefreshShownValue();
            SetCaption(_modTranslation, _selectedChinese);
            SetCaption(_skillTranslation, _selectedChinese, _lastBattleLocked);
            SetCaption(_cardEnlargement, _selectedChinese);
            _refreshing = false;
            UpdateNavigation();
        }

        private void OnModTranslationChanged(int value)
        {
            if (_refreshing || !IsSelectedLanguageChinese()) return;
            ModSettings.SetModTranslation(value == 0);
            LocalizationLayers.ReloadAllTextLayers();
            NativeOptionTextRefresh.Apply(_window, true);
            Refresh();
        }

        private void OnSkillTranslationChanged(int value)
        {
            if (_refreshing || !IsSelectedLanguageChinese() || LocalizationLayers.IsBattleActive) return;
            ModSettings.SetSkillTranslation(value == 0);
            LocalizationLayers.ReloadSkillLayer();
            Refresh();
        }

        private void OnCardEnlargementChanged(int value)
        {
            if (_refreshing || !IsSelectedLanguageChinese()) return;
            ModSettings.SetCardEnlargement(value == 0);
            // Existing card bindings pick up the preference on their next update;
            // changing display scale does not reload any text or gameplay tables.
            Refresh();
        }

        private void UpdateNavigation()
        {
            if (_popupBack != null) { UpdatePopupNavigation(); return; }
            if (_language == null) return;
            var nav = _language.navigation;
            nav.selectOnDown = _modTranslation.interactable ? _modTranslation :
                _cardEnlargement.interactable ? _cardEnlargement : _afterLanguage;
            _language.navigation = nav;
            var modNav = _modTranslation.navigation;
            modNav.mode = Navigation.Mode.Explicit;
            modNav.selectOnUp = _language.interactable ? _language : _language.navigation.selectOnUp;
            modNav.selectOnDown = _skillTranslation.interactable ? _skillTranslation :
                _cardEnlargement.interactable ? _cardEnlargement : _afterLanguage;
            _modTranslation.navigation = modNav;
            var skillNav = _skillTranslation.navigation;
            skillNav.mode = Navigation.Mode.Explicit;
            skillNav.selectOnUp = _modTranslation;
            skillNav.selectOnDown = _cardEnlargement.interactable ? _cardEnlargement : _afterLanguage;
            _skillTranslation.navigation = skillNav;
            var cardNav = _cardEnlargement.navigation;
            cardNav.mode = Navigation.Mode.Explicit;
            cardNav.selectOnUp = _skillTranslation.interactable ? _skillTranslation :
                _modTranslation.interactable ? _modTranslation : _language;
            cardNav.selectOnDown = _afterLanguage;
            _cardEnlargement.navigation = cardNav;
            if (_afterLanguage != null && _afterLanguage != _language)
            {
                var afterNav = _afterLanguage.navigation;
                afterNav.selectOnUp = _cardEnlargement.interactable ? _cardEnlargement :
                    _skillTranslation.interactable ? _skillTranslation :
                    _modTranslation.interactable ? _modTranslation : _language;
                _afterLanguage.navigation = afterNav;
            }
            // The game redirects sound controls away from the disabled language
            // dropdown during battle. Keep the still-available Mod control reachable.
            var sounds = ModOptionUiPatches.GetSoundbars(_window);
            if (sounds != null)
            {
                var leftTarget = _language.interactable ? _language :
                    _modTranslation.interactable ? _modTranslation :
                    _cardEnlargement.interactable ? _cardEnlargement :
                    (Selectable)ModOptionUiPatches.GetResolutionDropdown(_window);
                foreach (var sound in sounds)
                {
                    if (sound == null) continue;
                    var soundNav = sound.navigation;
                    soundNav.selectOnLeft = leftTarget;
                    sound.navigation = soundNav;
                }
            }
        }

        private bool IsSelectedLanguageChinese()
        {
            if (_language == null || _language.options == null ||
                _language.value < 0 || _language.value >= _language.options.Count)
            {
                return ModSettings.IsChinese;
            }
            if (OptionUiStrings.IsNativeLanguageList(_language))
                return _language.value == 3 || _language.value == 4;
            string label = _language.options[_language.value].text ?? string.Empty;
            return label.IndexOf("中文", StringComparison.OrdinalIgnoreCase) >= 0 ||
                label.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0 ||
                label.IndexOf("简体", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void SetOptionStrings(TMP_Dropdown dropdown, OptionUiStrings strings)
        {
            if (dropdown.options.Count != 2) return;
            dropdown.options[0].text = strings.On;
            dropdown.options[1].text = strings.Off;
        }

        private static void SetCaption(
            TMP_Dropdown dropdown, bool enabledForLanguage, bool battleLocked = false)
        {
            if (dropdown.captionText == null) return;
            string caption = OptionUiStrings.Current.Caption(dropdown.value == 0, enabledForLanguage, battleLocked);
            if (dropdown.captionText.text != caption) dropdown.captionText.text = caption;
        }
    }
}
