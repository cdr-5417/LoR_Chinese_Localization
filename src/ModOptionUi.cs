using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LoROptionLocalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class ModOptionUiPatches
    {
        internal static void Install(Harmony harmony)
        {
            Type type = typeof(UI.UIOptionWindow);
            harmony.Patch(
                AccessTools.Method(type, "Init"),
                postfix: new HarmonyMethod(typeof(ModOptionUiPatches), "InitPostfix"));
            harmony.Patch(
                AccessTools.Method(type, "Open"),
                postfix: new HarmonyMethod(typeof(ModOptionUiPatches), "OpenPostfix"));
            harmony.Patch(AccessTools.Method(type, "SetInteractableLanguage"),
                postfix: new HarmonyMethod(typeof(ModOptionUiPatches), "NavigationPostfix"));
        }

        private static void InitPostfix(UI.UIOptionWindow __instance)
        {
            ModOptionUiBehaviour.Ensure(__instance).Refresh();
        }

        private static void OpenPostfix(UI.UIOptionWindow __instance)
        {
            ModOptionUiBehaviour.Ensure(__instance).Refresh();
        }

        private static void NavigationPostfix(UI.UIOptionWindow __instance)
        {
            var ui = __instance.GetComponent<ModOptionUiBehaviour>();
            if (ui != null) ui.Refresh();
        }

        internal static TMP_Dropdown GetDropdown(UI.UIOptionWindow window, string name)
        {
            FieldInfo field = AccessTools.Field(typeof(UI.UIOptionWindow), name);
            return field == null ? null : field.GetValue(window) as TMP_Dropdown;
        }
    }

    public sealed class ModOptionUiBehaviour : MonoBehaviour
    {
        private UI.UIOptionWindow _window;
        private TMP_Dropdown _language;
        private TMP_Dropdown _modTranslation;
        private TMP_Dropdown _skillTranslation;
        private TMP_Dropdown _cardEnlargement;
        private TextMeshProUGUI _modLabel;
        private TextMeshProUGUI _skillLabel;
        private TextMeshProUGUI _cardLabel;
        private bool _refreshing;
        private Selectable _afterLanguage;
        private int _lastLanguageValue = -1;
        private bool _lastBattleLocked;
        private OptionUiStrings _lastStrings;

        internal static ModOptionUiBehaviour Ensure(UI.UIOptionWindow window)
        {
            ModOptionUiBehaviour behaviour = window.GetComponent<ModOptionUiBehaviour>();
            if (behaviour != null) return behaviour;
            behaviour = window.gameObject.AddComponent<ModOptionUiBehaviour>();
            behaviour.Build(window);
            return behaviour;
        }

        private void Build(UI.UIOptionWindow window)
        {
            _window = window;
            _language = ModOptionUiPatches.GetDropdown(window, "languageDropdown");
            TMP_Dropdown template = _language;
            if (template == null)
            {
                Debug.LogError("[LoROptions] Texture quality dropdown template not found.");
                return;
            }

            _afterLanguage = _language.navigation.selectOnDown;
            TextMeshProUGUI labelTemplate = FindFixedLabelTemplate(template);
            _modTranslation = CreateDropdown(template, "LoRModTranslation", new Vector2(0f, -58f));
            _skillTranslation = CreateDropdown(template, "LoRSkillTranslation", new Vector2(0f, -123f));
            _cardEnlargement = CreateDropdown(template, "LoRCardEnlargement", new Vector2(0f, -188f));
            _modLabel = CreateFixedLabel(labelTemplate, "LoRModTranslationLabel", OptionUiStrings.Current.Mod, new Vector2(0f, -58f));
            _skillLabel = CreateFixedLabel(labelTemplate, "LoRSkillTranslationLabel", OptionUiStrings.Current.Skills, new Vector2(0f, -123f));
            _cardLabel = CreateFixedLabel(labelTemplate, "LoRCardEnlargementLabel", OptionUiStrings.Current.Cards, new Vector2(0f, -188f));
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
            if (effect != null) effect.OnPointerExit();
        }

        private void OnDisable()
        {
            ResetDropdownHighlight(_modTranslation);
            ResetDropdownHighlight(_skillTranslation);
            ResetDropdownHighlight(_cardEnlargement);
        }

        private static TextMeshProUGUI FindFixedLabelTemplate(TMP_Dropdown dropdown)
        {
            RectTransform dropdownRect = dropdown.GetComponent<RectTransform>();
            TextMeshProUGUI[] candidates = dropdown.transform.parent
                .GetComponentsInChildren<TextMeshProUGUI>(true)
                .Where(text => !text.transform.IsChildOf(dropdown.transform))
                .ToArray();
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

        private static TextMeshProUGUI CreateFixedLabel(
            TextMeshProUGUI template,
            string name,
            string text,
            Vector2 offset)
        {
            if (template == null) return null;
            GameObject clone = Instantiate(template.gameObject, template.transform.parent, false);
            clone.name = name;
            TextMeshProUGUI label = clone.GetComponent<TextMeshProUGUI>();
            OptionUiStrings.OwnLabel(label);
            label.rectTransform.anchoredPosition = template.rectTransform.anchoredPosition + offset;
            label.text = text;
            return label;
        }

        private static TMP_Dropdown CreateDropdown(TMP_Dropdown template, string name, Vector2 offset)
        {
            GameObject clone = Instantiate(template.gameObject, template.transform.parent, false);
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
            SetCaption(_modTranslation, IsSelectedLanguageChinese());
            SetCaption(_skillTranslation, IsSelectedLanguageChinese(), _lastBattleLocked);
            SetCaption(_cardEnlargement, IsSelectedLanguageChinese());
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
            if (_language != null) _lastLanguageValue = _language.value;
            bool chinese = IsSelectedLanguageChinese();
            _lastBattleLocked = LocalizationLayers.IsBattleActive;
            SetDropdownInteractable(_modTranslation, chinese);
            SetDropdownInteractable(_skillTranslation, chinese && !_lastBattleLocked &&
                ModSettings.Data.ModTranslationEnabled);
            SetDropdownInteractable(_cardEnlargement, chinese);
            _modTranslation.value = ModSettings.Data.ModTranslationEnabled ? 0 : 1;
            _skillTranslation.value = ModSettings.Data.SkillTranslationEnabled ? 0 : 1;
            _cardEnlargement.value = ModSettings.Data.CardEnlargementEnabled ? 0 : 1;
            _modTranslation.RefreshShownValue();
            _skillTranslation.RefreshShownValue();
            _cardEnlargement.RefreshShownValue();
            SetCaption(_modTranslation, chinese);
            SetCaption(_skillTranslation, chinese, _lastBattleLocked);
            SetCaption(_cardEnlargement, chinese);
            _refreshing = false;
            UpdateNavigation();
        }

        private void OnModTranslationChanged(int value)
        {
            if (_refreshing || !IsSelectedLanguageChinese()) return;
            ModSettings.SetModTranslation(value == 0);
            LocalizationLayers.ReloadAllTextLayers();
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
            var field = AccessTools.Field(typeof(UI.UIOptionWindow), "selectables_soundbar");
            var sounds = field == null ? null : field.GetValue(_window) as Selectable[];
            if (sounds != null)
                foreach (var sound in sounds)
                {
                    if (sound == null) continue;
                    var soundNav = sound.navigation;
                    soundNav.selectOnLeft = _language.interactable ? _language :
                        _modTranslation.interactable ? _modTranslation :
                        _cardEnlargement.interactable ? _cardEnlargement :
                        ModOptionUiPatches.GetDropdown(_window, "resolutionDropdown");
                    sound.navigation = soundNav;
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
            TMP_Dropdown dropdown,
            bool enabledForLanguage,
            bool battleLocked = false)
        {
            if (dropdown.captionText == null) return;
            string caption = OptionUiStrings.Current.Caption(dropdown.value == 0, enabledForLanguage, battleLocked);
            if (dropdown.captionText.text != caption) dropdown.captionText.text = caption;
        }
    }
}
