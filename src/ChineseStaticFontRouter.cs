using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using LoRTextSupport;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace LorTextOverrideTest
{
    internal static class ChineseStaticFontRouter
    {
        private const string SansBundleRelativePath = "Assets/lor_cn_font";
        private const string SerifBundleRelativePath = "Assets/lor_cn_serif";
        private static readonly FieldInfo LoaderFontType = AccessTools.Field(typeof(UI.UITextDataLoader), "fontType");
        private static readonly List<AssetBundle> Bundles = new List<AssetBundle>();
        private static TMP_FontAsset _chineseFont;
        private static TMP_FontAsset _serifFont;
        private static bool _loadAttempted;

        internal static void Install(Harmony harmony)
        {
            LoadFontBundle();
            RoutedMaterialStyle.Install(harmony);
            MethodInfo target = AccessTools.Method(typeof(TextMeshProUGUI), "OnPreRenderCanvas");
            MethodInfo prefix = AccessTools.Method(typeof(ChineseStaticFontRouter), "Prefix");
            if (target == null || prefix == null)
            {
                Debug.LogError("[LoRFont] TextMeshProUGUI render hook was not found.");
                return;
            }

            harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            // UITextDataLoader.Awake can receive a clone whose font was already routed.
            harmony.Patch(AccessTools.Method(typeof(LocalizedFontSetter), "GetDefaultFontType"),
                postfix: new HarmonyMethod(typeof(ChineseStaticFontRouter), "RestoreDefaultFontType"));
            // TMP 2.0.1 otherwise clones a new instance after each preset assignment.
            harmony.Patch(AccessTools.Method(typeof(TextMeshProUGUI), "GetMaterial"),
                prefix: new HarmonyMethod(typeof(ChineseStaticFontRouter), "BeforeGetMaterial"));
            Debug.Log("[LoRFont] Static Chinese font router installed.");
        }

        private static void Prefix(TextMeshProUGUI __instance)
        {
            if (__instance == null)
                return;

            var state = __instance.GetComponent<ChineseStaticFontRouteState>();
            if (!IsChinese())
            {
                if (state != null) state.Restore(__instance, true);
                return;
            }
            if (__instance.font == null || LoadFontBundle() == null) return;

            var range = __instance.GetComponent<NativeDiceRangeText>();
            TMP_FontAsset font = null;
            if (range != null && range.isActiveAndEnabled)
            {
                range.Refresh();
                font = range.SelectFont(state);
            }
            if (font == null)
            {
                var source = state == null ? __instance.font : state.SourceFont(__instance);
                font = SelectChineseFont(__instance, source);
            }
            if (font == null)
            {
                if (state != null) state.Restore(__instance);
                return;
            }

            if (state == null)
                state = __instance.gameObject.AddComponent<ChineseStaticFontRouteState>();
            if (state.IsRouted && state.TargetFont != font) state.Restore(__instance);
            if (!state.IsRouted)
                state.Route(__instance, font);
            else
                state.Synchronize(__instance, font);
        }

        private static bool IsChinese()
        {
            return ChineseLocale.IsCurrent;
        }

        private static TMP_FontAsset SelectChineseFont(TextMeshProUGUI text, TMP_FontAsset source)
        {
            // InputField layout and IME both need the same face even before typing.
            // Match only the editable text of search filters, not labels or placeholders.
            var input = text.GetComponentInParent<TMP_InputField>();
            if (input != null && input.textComponent == text)
            {
                for (var node = input.transform; node != null; node = node.parent)
                {
                    if (node.name.EndsWith("SearchFilter", StringComparison.Ordinal) ||
                        node.name.EndsWith("SearchFilter(Clone)", StringComparison.Ordinal))
                        return _chineseFont;
                }
            }
            FontType? role = ChineseFontRoles.GetLocalizedRole(source);
            var loader = text.GetComponent<UI.UITextDataLoader>();
            bool localized = loader != null && loader.isActiveAndEnabled;
            string sourceName = source.name ?? string.Empty;
            if (!localized && (sourceName.StartsWith("Arita-buriM ", StringComparison.Ordinal) ||
                sourceName.StartsWith("SeoulNamsanLong_B ", StringComparison.Ordinal)) &&
                !ContainsEastAsian(text.text)) return null;
            if (!role.HasValue && localized && LoaderFontType != null)
                role = (FontType)LoaderFontType.GetValue(loader);
            if (role.HasValue)
                return role == FontType.FONT_BODY ? _serifFont ?? _chineseFont : _chineseFont;

            // Dedicated Latin/numeric and other custom faces retain their own glyphs.
            // A newly translated label can use the static Chinese face when its source
            // cannot render the requested characters.
            string value = text.text;
            if (string.IsNullOrEmpty(value)) return null;
            for (int i = 0; i < value.Length; i++)
            {
                uint codepoint = value[i];
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    codepoint = (uint)char.ConvertToUtf32(value[i], value[i + 1]);
                    i++;
                }
                if (codepoint >= 0x2E80 && codepoint != 0xFEFF &&
                    !source.characterLookupTable.ContainsKey(codepoint))
                    return _chineseFont;
            }
            return null;
        }

        private static bool ContainsEastAsian(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < value.Length; i++)
            {
                uint cp = value[i];
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                    cp = (uint)char.ConvertToUtf32(value[i], value[++i]);
                if ((cp >= 0x2E80 && cp <= 0xD7FF) || (cp >= 0xF900 && cp <= 0xFAFF) ||
                    (cp >= 0xFE30 && cp <= 0xFFEF) || (cp >= 0x20000 && cp <= 0x323AF)) return true;
            }
            return false;
        }

        private static void RestoreDefaultFontType(TMP_FontAsset __0, ref FontType __result)
        {
            if (ChineseFontRoles.IsStable(__0))
                __result = ChineseFontRoles.GetLocalizedRole(__0).Value;
        }

        private static TMP_FontAsset LoadFontBundle()
        {
            if (_loadAttempted) return _chineseFont;
            _loadAttempted = true;
            _chineseFont = LoadPrimary(SansBundleRelativePath, ChineseFontRoles.SansName);
            if (_chineseFont == null)
            {
                Debug.LogError("[LoRFont] Stable Chinese primary bundle unavailable; keeping game fonts.");
                return null;
            }
            _serifFont = LoadPrimary(SerifBundleRelativePath, ChineseFontRoles.SerifName);
            if (_serifFont == null)
                Debug.LogWarning("[LoRFont] Stable Chinese serif bundle unavailable; using the static primary for both roles.");
            return _chineseFont;
        }

        private static TMP_FontAsset LoadPrimary(string path, string name)
        {
            TMP_FontAsset[] fonts = TryLoadBundle(path, name);
            if (fonts == null) return null;
            TMP_FontAsset primary = fonts.First(font => font.name == name);
            primary.fallbackFontAssetTable = fonts.Where(font => font != primary).Distinct().ToList();
            Debug.Log("[LoRFont] Primary=" + name + ", fallback fonts=" +
                primary.fallbackFontAssetTable.Count + ", maxTextureSize=" + SystemInfo.maxTextureSize);
            return primary;
        }

        private static TMP_FontAsset[] TryLoadBundle(string relativePath, string requiredFont)
        {
            AssetBundle bundle = null;
            try
            {
                string path = Path.Combine(ModPaths.Root, relativePath);
                if (!File.Exists(path)) return null;
                bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null) return null;
                var fonts = bundle.LoadAllAssets<TMP_FontAsset>().Where(font => font != null).ToArray();
                if (fonts.Length == 0 || (requiredFont != null &&
                    !fonts.Any(font => font.name == requiredFont)))
                    throw new InvalidDataException("Required font missing: " + requiredFont);
                foreach (TMP_FontAsset font in fonts)
                {
                    if (font.material == null || font.atlasTextures == null ||
                        font.atlasTextures.Length == 0 || font.atlasTextures.Any(atlas =>
                            atlas == null || atlas.width > SystemInfo.maxTextureSize ||
                            atlas.height > SystemInfo.maxTextureSize))
                        throw new InvalidDataException("Unsupported or missing atlas: " + font.name);
                    font.ReadFontAssetDefinition();
                }
                foreach (TMP_FontAsset font in fonts) KeepFontAlive(font);
                Bundles.Add(bundle);
                Debug.Log("[LoRFont] Loaded " + relativePath);
                return fonts;
            }
            catch (Exception ex)
            {
                if (bundle != null) bundle.Unload(true);
                Debug.LogWarning("[LoRFont] Skipped " + relativePath + ": " + ex.Message);
                return null;
            }
        }

        private static void KeepFontAlive(TMP_FontAsset font)
        {
            font.ReadFontAssetDefinition();
            Object.DontDestroyOnLoad(font);
            if (font.material != null)
                Object.DontDestroyOnLoad(font.material);
            foreach (Texture2D atlas in font.atlasTextures)
                if (atlas != null)
                    Object.DontDestroyOnLoad(atlas);
        }

        private static void BeforeGetMaterial(TextMeshProUGUI __instance, ref Material mat)
        {
            if (!IsChinese() || __instance == null || _chineseFont == null) return;
            var state = __instance.GetComponent<ChineseStaticFontRouteState>();
            if (state == null || !state.IsRouted || __instance.font != state.TargetFont) return;
            state.Synchronize(__instance, state.TargetFont);
            mat = __instance.fontSharedMaterial;
        }

    }

    public sealed class ChineseStaticFontRouteState : MonoBehaviour
    {
        private static readonly FieldInfo InstanceMaterialField =
            AccessTools.Field(typeof(TMP_Text), "m_fontMaterial");
        // A populated Unity clone inherits its logical source, but owns a new material.
        [SerializeField] private TMP_FontAsset _originalFont;
        [SerializeField] private TMP_FontAsset _targetFont;
        [SerializeField] private Material _originalMaterial;
        private Material _originalInstance;
        private Material _routedMaterial;
        internal bool IsRouted { get; private set; }
        internal TMP_FontAsset TargetFont { get { return _targetFont; } }
        internal TMP_FontAsset SourceFont(TextMeshProUGUI text)
        { return text.font == _targetFont && _originalFont != null ? _originalFont : text.font; }

        internal void Route(TextMeshProUGUI text, TMP_FontAsset font)
        {
            if (IsRouted || text == null || font == null || font.material == null)
                return;

            Material preset = text.fontSharedMaterial;
            if (_targetFont == null || text.font != _targetFont || _originalFont == null)
            {
                _originalFont = text.font;
                _originalMaterial = preset;
                _originalInstance = InstanceMaterialField.GetValue(text) as Material;
            }
            _targetFont = font;
            _routedMaterial = new Material(font.material);
            _routedMaterial.hideFlags = HideFlags.HideAndDontSave;
            RoutedMaterialStyle.CopyPreset(preset != null ? preset : _originalMaterial, _routedMaterial);
            _routedMaterial.name = "LoR CN Material " + text.GetInstanceID();

            IsRouted = true;
            text.font = font;
            BindMaterial(text);
            text.havePropertiesChanged = true;
            text.SetMaterialDirty();
            text.SetVerticesDirty();
        }

        internal void Synchronize(TextMeshProUGUI text, TMP_FontAsset font)
        {
            if (!IsRouted || text == null || font == null || _routedMaterial == null) return;
            Material current = text.fontSharedMaterial;
            if (text.font != font)
            {
                _originalFont = text.font;
                _originalMaterial = current;
                Material instance = InstanceMaterialField.GetValue(text) as Material;
                if (instance != _routedMaterial) _originalInstance = instance;
            }
            if (current != null && current != _routedMaterial)
            {
                // A reused page has a new preset. Copy BOTH enabled and disabled effects;
                // retaining the previous page's underlay/glow here causes stale colors.
                RoutedMaterialStyle.CopyPreset(current, _routedMaterial);
                if (current.mainTexture != font.material.mainTexture) _originalMaterial = current;
            }
            if (text.font != font) text.font = font;
            if (current != _routedMaterial) BindMaterial(text);
        }

        private void BindMaterial(TextMeshProUGUI text)
        {
            // Share ownership with TMP's instance slot, so fontMaterial getters reuse it.
            // The route state alone destroys this material on restore/destruction.
            InstanceMaterialField.SetValue(text, _routedMaterial);
            text.fontSharedMaterial = _routedMaterial;
            text.UpdateMeshPadding();
            text.havePropertiesChanged = true;
            text.SetMaterialDirty();
            text.SetVerticesDirty();
        }

        internal void Restore(TextMeshProUGUI text, bool leavingChinese = false)
        {
            if (_targetFont == null || text == null)
                return;

            // A language loader may already have assigned the new language's font.
            if (text.font == _targetFont)
            {
                if (_originalFont != null) text.font = _originalFont;
                Material original = _originalMaterial != null ? _originalMaterial :
                    (_originalFont != null ? _originalFont.material : null);
                if (original != null) text.fontSharedMaterial = original;

                // Only fonts selected by the game's Chinese localization need its
                // non-Chinese counterpart. Dedicated or authored faces keep their source.
                if (leavingChinese && (ChineseFontRoles.IsGameChinese(_originalFont) ||
                    ChineseFontRoles.IsStable(_originalFont)))
                {
                    LocalizedFontSetter setter = LocalizedFontSetter.Instance;
                    FontType? role = ChineseFontRoles.GetLocalizedRole(_originalFont);
                    if (setter != null && role.HasValue)
                        setter.SetLocalizedFont(text, role.Value);
                }
            }
            if (_routedMaterial != null && InstanceMaterialField.GetValue(text) as Material == _routedMaterial)
                InstanceMaterialField.SetValue(text, _originalInstance);
            text.havePropertiesChanged = true;
            text.SetMaterialDirty();
            text.SetVerticesDirty();

            IsRouted = false;
            if (_routedMaterial != null)
                Object.Destroy(_routedMaterial);
            _routedMaterial = null;
            _originalFont = null;
            _targetFont = null;
            _originalInstance = null;
            _originalMaterial = null;
        }

        private void OnDestroy()
        {
            if (_routedMaterial != null)
                Object.Destroy(_routedMaterial);
        }
    }
}
