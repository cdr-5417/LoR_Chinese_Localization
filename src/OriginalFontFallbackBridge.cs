using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorOriginalFontFallbackBridge
{
    public sealed class Initializer : ModInitializer
    {
        private sealed class Lease
        {
            internal TMP_FontAsset Primary;
            internal TMP_FontAsset Fallback;
            internal int Users;
        }
        private static readonly List<Lease> Leases = new List<Lease>();
        private static readonly FieldInfo[] LocalizedFonts = typeof(LocalizedFontSetter).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly Type RouteState =
            LoRTextSupport.LoadedTypeLookup.Find("LorTextOverrideTest.ChineseStaticFontRouteState");
        private static readonly FieldInfo SourceFont = RouteState == null ? null :
            AccessTools.Field(RouteState, "_originalFont");
        private static readonly HashSet<uint> LoggedMissing = new HashSet<uint>();
        private delegate bool AddSingleCharacter(TMP_FontAsset font, uint unicode, out TMP_Character character);
        private static readonly AddSingleCharacter AddCharacter = (AddSingleCharacter)Delegate.CreateDelegate(
            typeof(AddSingleCharacter), typeof(TMP_FontAsset).GetMethod("TryAddCharacterInternal",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
        private static readonly FieldInfo AtlasIndex = typeof(TMP_FontAsset).GetField(
            "m_AtlasTextureIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private sealed class DynamicFailure { internal int RetryFrame; internal bool Reported; }
        private static readonly ConditionalWeakTable<TMP_FontAsset, DynamicFailure> DynamicFailures =
            new ConditionalWeakTable<TMP_FontAsset, DynamicFailure>();


        public override void OnInitializeMod()
        {
            MethodInfo target = AccessTools.Method(typeof(TextMeshProUGUI), "OnPreRenderCanvas");
            var harmony = new Harmony("LorTextOverride.OriginalFontFallbackBridge");
            // Add required fallbacks BEFORE layout, including the first frame of a new name.
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(Initializer), "BridgeFallbacks") { priority = Priority.Last });
            Debug.Log("[LoRFontFallback] On-demand original-font fallback bridge installed.");
        }

        private static bool IsChinese()
        {
            return LoRTextSupport.ChineseLocale.IsCurrent;
        }

        private static void BridgeFallbacks(TextMeshProUGUI __instance)
        {
            if (__instance == null) return;
            var owner = __instance.GetComponent<OriginalFontLifetime>();
            TMP_FontAsset primary = __instance.font;
            if (!IsChinese() || !LoRTextSupport.ChineseFontRoles.IsStable(primary))
            {
                if (owner != null) Release(owner);
                return;
            }
            if (owner == null) owner = __instance.gameObject.AddComponent<OriginalFontLifetime>();
            string value = __instance.text ?? string.Empty;
            TMP_FontAsset sourceNow = null;
            bool sourceRead = owner.Borrowed.Count != 0 || owner.Unresolved;
            if (sourceRead) sourceNow = ReadSource(__instance);
            if (owner.Primary == primary && owner.ExaminedText == value &&
                (!sourceRead || sourceNow == owner.ExaminedSource) &&
                (!owner.Unresolved || Time.frameCount < owner.RetryFrame)) return;
            Release(owner);
            owner.Primary = primary;
            owner.ExaminedText = value;
            owner.Unresolved = false;
            owner.RetryFrame = Time.frameCount + 120;
            HashSet<TMP_FontAsset> required = null;
            TMP_FontAsset original = sourceNow;
            bool readOriginal = sourceRead;
            for (int i = 0; i < value.Length; i++)
            {
                uint cp = value[i];
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    cp = (uint)char.ConvertToUtf32(value[i], value[i + 1]);
                    i++;
                }
                if ((cp >= 0xD800 && cp <= 0xDFFF) || cp <= 32 || cp == 0x200B || cp == 0xFEFF || primary.characterLookupTable.ContainsKey(cp)) continue;
                // The revision corpus never takes this path. Keep unknown names/mod text usable.
                if (!readOriginal)
                {
                    original = ReadSource(__instance);
                    readOriginal = true;
                }
                TMP_FontAsset fallback = FindGlyph(original, cp, primary, new HashSet<int>());
                if (fallback == null && LocalizedFontSetter.Instance != null)
                    foreach (var field in LocalizedFonts)
                    {
                        if (field.FieldType != typeof(TMP_FontAsset)) continue;
                        fallback = FindGlyph(field.GetValue(LocalizedFontSetter.Instance) as TMP_FontAsset, cp, primary, new HashSet<int>());
                        if (fallback != null) break;
                    }
                if (fallback != null)
                {
                    if (required == null) required = new HashSet<TMP_FontAsset>();
                    required.Add(fallback);
                }
                else owner.Unresolved = true;
                if (LoggedMissing.Count < 128 && LoggedMissing.Add(cp))
                    Debug.Log("[LoRFontFallback] Outside static atlas U+" + cp.ToString("X4") +
                        " -> " + (fallback == null ? "no original glyph" : fallback.name));
            }
            owner.ExaminedSource = original;
            if (required == null) return;
            foreach (TMP_FontAsset fallback in required)
            {
                if (Reaches(fallback, primary, new HashSet<int>())) continue;
                var lease = Leases.Find(l => l.Primary == primary && l.Fallback == fallback);
                if (lease == null)
                {
                    if (primary.fallbackFontAssetTable == null) primary.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    // Do not take ownership of a fallback supplied by another mod/the bundle.
                    if (primary.fallbackFontAssetTable.Contains(fallback)) continue;
                    lease = new Lease { Primary = primary, Fallback = fallback };
                    Leases.Add(lease);
                    primary.fallbackFontAssetTable.Add(fallback);
                }
                lease.Users++;
                owner.Borrowed.Add(fallback);
            }
        }

        private static TMP_FontAsset ReadSource(TextMeshProUGUI text)
        {
            Component route = RouteState == null ? null : text.GetComponent(RouteState);
            return route == null || SourceFont == null ? null : SourceFont.GetValue(route) as TMP_FontAsset;
        }

        private static TMP_FontAsset FindGlyph(TMP_FontAsset font, uint cp, TMP_FontAsset primary, HashSet<int> visited)
        {
            if (font == null || font == primary || LoRTextSupport.ChineseFontRoles.IsStable(font) || !visited.Add(font.GetInstanceID())) return null;
            if (font.characterLookupTable.ContainsKey(cp)) return font;
            if (font.atlasPopulationMode == AtlasPopulationMode.Dynamic && TryAddSingle(font, cp)) return font;
            if (font.fallbackFontAssetTable != null)
                foreach (var child in font.fallbackFontAssetTable)
                {
                    var match = FindGlyph(child, cp, primary, visited);
                    if (match != null) return match;
                }
            return null;
        }

        // TMP 2.0.1's bulk API reads past FontEngine's null terminator.
        // Use the same single-codepoint path as TMP's own text generator.
        private static bool TryAddSingle(TMP_FontAsset font, uint unicode)
        {
            if (font.sourceFontFile == null || AtlasIndex == null) return false;
            var textures = font.atlasTextures;
            int index = (int)AtlasIndex.GetValue(font);
            if (textures == null || index < 0 || index >= textures.Length || textures[index] == null) return false;
            DynamicFailure failure;
            if (DynamicFailures.TryGetValue(font, out failure) && Time.frameCount < failure.RetryFrame) return false;
            try
            {
                TMP_Character character;
                return AddCharacter(font, unicode, out character) && character != null;
            }
            catch (Exception ex)
            {
                failure = DynamicFailures.GetValue(font, delegate { return new DynamicFailure(); });
                failure.RetryFrame = Time.frameCount + 120;
                if (!failure.Reported)
                {
                    failure.Reported = true;
                    Debug.LogWarning("[LoRFontFallback] Dynamic font unavailable: " + font.name + " / " + ex.Message);
                }
                return false;
            }
        }

        private static bool Reaches(TMP_FontAsset font, TMP_FontAsset target, HashSet<int> visited)
        {
            if (font == target) return true;
            if (font == null || !visited.Add(font.GetInstanceID()) || font.fallbackFontAssetTable == null) return false;
            foreach (var child in font.fallbackFontAssetTable)
                if (Reaches(child, target, visited)) return true;
            return false;
        }

        internal static void Release(OriginalFontLifetime owner)
        {
            foreach (var fallback in owner.Borrowed)
            {
                var lease = Leases.Find(l => l.Primary == owner.Primary && l.Fallback == fallback);
                if (lease == null || --lease.Users > 0) continue;
                if (lease.Primary != null && lease.Primary.fallbackFontAssetTable != null)
                    lease.Primary.fallbackFontAssetTable.Remove(lease.Fallback);
                Leases.Remove(lease);
            }
            owner.Borrowed.Clear();
            owner.Primary = null;
            owner.ExaminedText = null;
            owner.ExaminedSource = null;
        }
    }

    public sealed class OriginalFontLifetime : MonoBehaviour
    {
        internal TMP_FontAsset Primary;
        internal string ExaminedText;
        internal TMP_FontAsset ExaminedSource;
        internal bool Unresolved;
        internal int RetryFrame;
        internal readonly List<TMP_FontAsset> Borrowed = new List<TMP_FontAsset>();
        private void OnDestroy() { Initializer.Release(this); }
    }
}
