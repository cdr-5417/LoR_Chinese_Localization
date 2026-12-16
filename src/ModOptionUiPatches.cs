using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class ModOptionUiPatches
    {
        private static readonly FieldInfo LanguageDropdownField =
            AccessTools.Field(typeof(UI.UIOptionWindow), "languageDropdown");
        private static readonly FieldInfo TexQualityDropdownField =
            AccessTools.Field(typeof(UI.UIOptionWindow), "texQualityDropdown");
        private static readonly FieldInfo DisplayDropdownField =
            AccessTools.Field(typeof(UI.UIOptionWindow), "displayDropdown");
        private static readonly FieldInfo ResolutionDropdownField =
            AccessTools.Field(typeof(UI.UIOptionWindow), "resolutionDropdown");
        private static readonly FieldInfo SoundbarsField =
            AccessTools.Field(typeof(UI.UIOptionWindow), "selectables_soundbar");

        internal static void Install(Harmony harmony)
        {
            Type window = typeof(UI.UIOptionWindow);
            Patch(harmony, window, "Open", false, "OnOpenPostfix");
            Patch(harmony, window, "SetInteractableLanguage", false, "RefreshPostfix");
            Patch(harmony, window, "Update", true, "OptionUpdatePrefix");
            Patch(harmony, typeof(UI.UIPopupWindowManager), "OnESC", true, "EscapePrefix");
            Patch(harmony, typeof(TMP_Dropdown), "OnCancel", true, "DropdownCancelPrefix");
        }

        private static void Patch(Harmony harmony, Type type, string method, bool prefix, string handler)
        {
            var target = AccessTools.Method(type, method);
            if (target == null) return;
            var patch = new HarmonyMethod(typeof(ModOptionUiPatches), handler);
            if (prefix) { patch.priority = Priority.First; harmony.Patch(target, prefix: patch); }
            else harmony.Patch(target, postfix: patch);
        }

        private static void OnOpenPostfix(UI.UIOptionWindow __instance)
        {
            NativeOptionHeadingSize.Apply(__instance);
            FirstOpenOptionPlacement.OnOpen(__instance);
        }

        private static void RefreshPostfix(UI.UIOptionWindow __instance)
        {
            NativeOptionHeadingSize.Apply(__instance);
            FirstOpenOptionPlacement.Refresh(__instance);
        }

        private static bool OptionUpdatePrefix(UI.UIOptionWindow __instance)
        {
            var ui = ModOptionUiBehaviour.OpenModal;
            if (ui == null || ui.gameObject != __instance.gameObject)
                return ModOptionUiBehaviour.LastCloseFrame != Time.frameCount;
            // Stock Y applies & closes the entire options window. Within our modal it only goes back.
            if (Input.GetButtonDown("Button_Y")) ui.RequestCancel();
            return false;
        }

        private static bool DropdownCancelPrefix(TMP_Dropdown __instance)
        {
            var ui = ModOptionUiBehaviour.OpenModal;
            if (ui == null || !ui.OwnsPopupDropdown(__instance)) return true;
            ui.RequestCancel();
            return false;
        }

        private static bool EscapePrefix()
        {
            var ui = ModOptionUiBehaviour.OpenModal;
            if (ui != null) { ui.RequestCancel(); return false; }
            // Cancel can arrive through the EventSystem and OnESC in the same frame.
            return ModOptionUiBehaviour.LastCloseFrame != Time.frameCount;
        }

        internal static TMP_Dropdown GetLanguageDropdown(UI.UIOptionWindow window)
        {
            return ReadDropdown(window, LanguageDropdownField);
        }

        internal static TMP_Dropdown GetTexQualityDropdown(UI.UIOptionWindow window)
        {
            return ReadDropdown(window, TexQualityDropdownField);
        }

        internal static TMP_Dropdown GetDisplayDropdown(UI.UIOptionWindow window)
        {
            return ReadDropdown(window, DisplayDropdownField);
        }

        internal static TMP_Dropdown GetResolutionDropdown(UI.UIOptionWindow window)
        {
            return ReadDropdown(window, ResolutionDropdownField);
        }

        internal static Selectable[] GetSoundbars(UI.UIOptionWindow window)
        {
            return window == null || SoundbarsField == null ? null : SoundbarsField.GetValue(window) as Selectable[];
        }

        private static TMP_Dropdown ReadDropdown(UI.UIOptionWindow window, FieldInfo field)
        {
            return window == null || field == null ? null : field.GetValue(window) as TMP_Dropdown;
        }
    }

    internal sealed class NativeOptionHeadingSize : MonoBehaviour
    {
        private TextMeshProUGUI _label;
        private bool _originalAuto;
        private float _originalSize;

        internal static void Apply(UI.UIOptionWindow window)
        {
            if (window == null) return;
            var binding = window.GetComponent<NativeOptionHeadingSize>();
            if (!ModSettings.IsChinese)
            {
                if (binding != null) binding.Restore();
                return;
            }
            const string panels = "OptionRootPanel/[Layout]PanelLayout/";
            var left = window.transform.Find(panels + "LeftPanel/[Rect]Left_Title/[Text]Title_TextMesh");
            var center = window.transform.Find(panels + "CenterPanel/[Rect]Center_Title/[Text]Title_TextMesh");
            var actual = left == null ? null : left.GetComponent<TextMeshProUGUI>();
            var reference = center == null ? null : center.GetComponent<TextMeshProUGUI>();
            if (actual == null || reference == null || reference.enableAutoSizing || reference.fontSize <= 0f) return;
            if (binding == null) binding = window.gameObject.AddComponent<NativeOptionHeadingSize>();
            if (binding._label != actual)
            {
                binding.Restore();
                binding._label = actual;
                binding._originalAuto = actual.enableAutoSizing;
                binding._originalSize = actual.fontSize;
            }
            // The stock left title alone auto-shrinks. Pin the Chinese heading
            // to the stock center title's size; leave the other languages alone.
            actual.enableAutoSizing = false;
            actual.fontSize = reference.fontSize;
        }

        private void Restore()
        {
            if (_label != null)
            {
                _label.fontSize = _originalSize;
                _label.enableAutoSizing = _originalAuto;
            }
            _label = null;
        }
    }

    internal static class NativeOptionTextRefresh
    {
        private static readonly HashSet<string> LabelKeys = new HashSet<string>(StringComparer.Ordinal) {
            "ui_option_title", "ui_option_gameplay", "ui_option_language", "ui_option_audio",
            "ui_option_sound_all", "ui_option_sound_bgm", "ui_option_sound_effect", "ui_option_sound_voice",
            "ui_option_video", "ui_option_resolution", "ui_option_display", "ui_option_texture",
            "ui_option_Initializestoreddata", "ui_option_resetSound", "ui_option_apply"
        };
        private static readonly string[] DisplayKeys = { "ui_option_fullscreenmode", "ui_option_windowmode" };
        private static readonly string[] TextureKeys = { "ui_option_high_texture", "ui_option_low_texture" };

        // Use the same set we refresh in the native options window. These labels
        // take no arguments, so checking them cannot format arbitrary game text.
        internal static Dictionary<string, string> CaptureSettings(IDictionary<string, string> table)
        {
            var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
            CaptureKeys(LabelKeys, table, snapshot);
            CaptureKeys(DisplayKeys, table, snapshot);
            CaptureKeys(TextureKeys, table, snapshot);
            return snapshot;
        }

        private static void CaptureKeys(IEnumerable<string> keys, IDictionary<string, string> table,
            IDictionary<string, string> snapshot)
        {
            foreach (var key in keys)
            {
                string value;
                if (table.TryGetValue(key, out value) && value != null) snapshot[key] = value;
            }
        }

        internal static void Apply(UI.UIOptionWindow window, bool report = false)
        {
            if (window == null || !window.isActiveAndEnabled) return;
            var root = window.transform.Find("OptionRootPanel");
            if (root == null) return;
            int changed = 0;
            foreach (var loader in root.GetComponentsInChildren<UI.UITextDataLoader>(true))
            {
                if (string.IsNullOrEmpty(loader.key) || !LabelKeys.Contains(loader.key)) continue;
                var value = TextDataModel.GetText(loader.key);
                if (string.IsNullOrEmpty(value)) continue;
                // Change only the stock caption. Neither rerun OnEnable/font effects
                // nor restore the whole option model (which would lose pending choices).
                var tmp = loader.GetComponent<TextMeshProUGUI>();
                if (tmp != null && tmp.text != value) { tmp.text = value; changed++; }
                var legacy = loader.GetComponent<Text>();
                if (legacy != null && legacy.text != value) { legacy.text = value; changed++; }
            }
            RefreshChoices(ModOptionUiPatches.GetDisplayDropdown(window), DisplayKeys);
            RefreshChoices(ModOptionUiPatches.GetTexQualityDropdown(window), TextureKeys);
            if (report) Debug.Log("[LoROptions] Stock settings text refreshed: changed=" + changed +
                "; audio=" + TextDataModel.GetText("ui_option_audio") +
                "; display=" + TextDataModel.GetText("ui_option_video"));
        }

        private static void RefreshChoices(TMP_Dropdown dropdown, string[] keys)
        {
            // Leave foreign option lists and their selections alone.
            if (dropdown == null || dropdown.options.Count != keys.Length) return;
            bool changed = false;
            for (int i = 0; i < keys.Length; ++i)
            {
                var text = TextDataModel.GetText(keys[i]);
                var option = dropdown.options[i];
                if (option == null || string.IsNullOrEmpty(text) || option.text == text) continue;
                option.text = text;
                changed = true;
            }
            if (changed) dropdown.RefreshShownValue();
        }
    }

    internal sealed class ModOptionShortcutStyle : MonoBehaviour
    {
        private Material _preset, _owned;

        internal static void Refresh(TextMeshProUGUI hint, string value, TMP_Text typography)
        {
            if (hint == null) return;
            if (typography != null)
            {
                if (typography.font != null && hint.font != typography.font) hint.font = typography.font;
                hint.fontStyle = typography.fontStyle;
            }
            var colors = UI.UIColorManager.Manager;
            var gold = colors == null
                ? new Color(.9372549f, .7607843f, .5058824f)
                : colors.GetUIColor((UI.UIColor)0);
            hint.color = gold;
            var style = hint.GetComponent<ModOptionShortcutStyle>();
            if (style == null) style = hint.gameObject.AddComponent<ModOptionShortcutStyle>();
            style.ApplyUnderlay(hint, typography, gold);
            if (hint.text != value) hint.text = value;
        }

        private void ApplyUnderlay(TextMeshProUGUI hint, TMP_Text typography, Color gold)
        {
            var fontMaterial = hint.font != null ? hint.font.material : null;
            if (fontMaterial == null) return;
            var native = typography != null ? typography.fontSharedMaterial : null;
            // Reuse the original shader/preset when it addresses this font atlas.
            // Prefer the same-font preset's shader if stock material is a font fallback.
            var preset = native != null && native.HasProperty("_UnderlayColor") &&
                native.mainTexture == fontMaterial.mainTexture ? native : fontMaterial;
            bool rebuilt = false;
            if (_owned == null || _preset != preset)
            {
                var previous = _owned;
                _preset = preset;
                _owned = new Material(preset) { name = "LoR F6 hint (independent)" };
                if (_owned.HasProperty("_FaceColor")) _owned.SetColor("_FaceColor", Color.white);
                if (_owned.HasProperty("_UnderlayColor"))
                {
                    // The native language label's visible "glow" is actually its
                    // normal TMP underlay: centered, dilate .2, softness .8.
                    _owned.DisableKeyword("UNDERLAY_INNER");
                    _owned.EnableKeyword("UNDERLAY_ON");
                    _owned.SetFloat("_UnderlayOffsetX", 0f);
                    _owned.SetFloat("_UnderlayOffsetY", 0f);
                    _owned.SetFloat("_UnderlayDilate", .2f);
                    _owned.SetFloat("_UnderlaySoftness", .8f);
                    _owned.SetColor("_UnderlayColor", gold);
                }
                if (previous != null) Destroy(previous);
                rebuilt = true;
            }
            var current = hint.fontSharedMaterial;
            // Avoid ping-ponging with ChineseStaticFontRouter when it already holds
            // a synchronized copy of the unchanged preset on the same atlas.
            if (!rebuilt && current != null && current != _owned &&
                current.mainTexture == _owned.mainTexture &&
                current.name != null && current.name.StartsWith("LoR CN Material ", StringComparison.Ordinal))
                return;
            if (current != _owned) hint.fontSharedMaterial = _owned;
        }

        private void OnDestroy()
        {
            if (_owned != null) Destroy(_owned);
        }
    }
}
