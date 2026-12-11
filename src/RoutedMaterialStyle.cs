using System;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    // TMP 2.0.1 caches fallback/stencil materials by identity, not by style revision.
    // Refresh ONLY this router's cached materials and preserve stencil/atlas state.
    internal static class RoutedMaterialStyle
    {
        private static readonly FieldInfo SubTextObjects = AccessTools.Field(typeof(TextMeshProUGUI), "m_subTextObjects");
        private static readonly string[] Colors = { "_FaceColor", "_OutlineColor", "_UnderlayColor", "_GlowColor" };
        private static readonly string[] Floats = {
            "_FaceDilate", "_OutlineWidth", "_OutlineSoftness", "_UnderlayOffsetX", "_UnderlayOffsetY",
            "_UnderlayDilate", "_UnderlaySoftness", "_GlowOffset", "_GlowInner", "_GlowOuter", "_GlowPower",
            "_ScaleRatioA", "_ScaleRatioB", "_ScaleRatioC"
        };
        private static readonly string[] Keywords = { "UNDERLAY_ON", "UNDERLAY_INNER", "OUTLINE_ON", "GLOW_ON", "BEVEL_ON" };

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TMP_MaterialManager), "GetFallbackMaterial"),
                postfix: new HarmonyMethod(typeof(RoutedMaterialStyle), "FallbackPostfix"));
            harmony.Patch(AccessTools.Method(typeof(TextMeshProUGUI), "OnPreRenderCanvas"),
                prefix: new HarmonyMethod(typeof(RoutedMaterialStyle), "BeforeMesh") { priority = Priority.Last,
                    after = new[] { "LorTextOverride.NativeFallbackMaterialBridge", "LorTextOverride.OriginalFontFallbackBridge" } },
                postfix: new HarmonyMethod(typeof(RoutedMaterialStyle), "AfterMesh") { priority = Priority.Last });
            foreach (Type type in new[] { typeof(TextMeshProUGUI), typeof(TMP_SubMeshUI) })
                harmony.Patch(AccessTools.Method(type, "GetModifiedMaterial"),
                    postfix: new HarmonyMethod(typeof(RoutedMaterialStyle), "MaskPostfix"));
        }

        private static void BeforeMesh(TextMeshProUGUI __instance)
        {
            RefreshUsedFallbacks(__instance, true);
        }

        private static void AfterMesh(TextMeshProUGUI __instance)
        {
            RefreshUsedFallbacks(__instance, false);
        }

        private static void RefreshUsedFallbacks(TextMeshProUGUI text, bool updatePadding)
        {
            if (text == null || !IsOwned(text.fontSharedMaterial) || text.textInfo == null ||
                text.textInfo.materialCount <= 1 || SubTextObjects == null) return;
            var children = SubTextObjects.GetValue(text) as TMP_SubMeshUI[];
            if (children == null) return;
            bool changed = false;
            // Read only the currently used submeshes. Never destroy, disable, clear,
            // replace, or reparent them: TMP retains ownership of their lifetimes.
            for (int i = 1; i < text.textInfo.materialCount && i < children.Length; i++)
            {
                var child = children[i];
                if (child == null || child.fallbackMaterial == null || !IsOwned(child.fallbackSourceMaterial)) continue;
                var fallback = child.fallbackMaterial;
                CopyPreset(child.fallbackSourceMaterial, fallback);
                // Existing stencil materials also retain their identity across style-only changes.
                CopyStyle(fallback, child.materialForRendering);
                changed = true;
            }
            if (changed && updatePadding) text.UpdateMeshPadding();
        }

        private static bool IsOwned(Material material)
        {
            return material != null && material.name.StartsWith("LoR CN Material ", StringComparison.Ordinal);
        }

        private static void FallbackPostfix(Material sourceMaterial, Material __result)
        {
            if (IsOwned(sourceMaterial) && __result != null && __result != sourceMaterial)
                CopyPreset(sourceMaterial, __result);
        }

        private static void MaskPostfix(Material baseMaterial, Material __result)
        {
            if (IsOwned(baseMaterial)) CopyStyle(baseMaterial, __result);
        }

        // Changing properties does not change Unity's shader. Preserve the target's
        // atlas and clipping state when a reused slot crosses between SDF variants.
        private static readonly string[] PreservedFloats = {
            "_GradientScale", "_TextureWidth", "_TextureHeight", "_WeightNormal", "_WeightBold",
            "_Stencil", "_StencilComp", "_StencilOp", "_StencilReadMask", "_StencilWriteMask",
            "_ColorMask", "_MaskSoftnessX", "_MaskSoftnessY"
        };
        private static void SynchronizeShader(Material source, Material target)
        {
            if (source.shader == target.shader || !source.HasProperty("_GradientScale") ||
                !target.HasProperty("_GradientScale")) return;
            // Allocate only on an actual shader transition, never on ordinary renders.
            var values = new float[PreservedFloats.Length];
            var exists = new bool[PreservedFloats.Length];
            for (int i = 0; i < values.Length; i++)
                if (exists[i] = target.HasProperty(PreservedFloats[i])) values[i] = target.GetFloat(PreservedFloats[i]);
            var texture = target.mainTexture;
            bool hasClip = target.HasProperty("_ClipRect");
            var clip = hasClip ? target.GetVector("_ClipRect") : Vector4.zero;
            var keywords = target.shaderKeywords;
            int queue = target.renderQueue;
            target.shader = source.shader;
            target.mainTexture = texture;
            for (int i = 0; i < values.Length; i++)
                if (exists[i] && target.HasProperty(PreservedFloats[i])) target.SetFloat(PreservedFloats[i], values[i]);
            if (hasClip && target.HasProperty("_ClipRect")) target.SetVector("_ClipRect", clip);
            target.shaderKeywords = keywords;
            target.renderQueue = queue;
        }

        internal static void CopyPreset(Material source, Material target)
        {
            if (source == null || target == null || source == target) return;
            SynchronizeShader(source, target);
            TMP_MaterialManager.CopyMaterialPresetProperties(source, target);
        }

        internal static void CopyStyle(Material source, Material target)
        {
            if (source == null || target == null || source == target) return;
            SynchronizeShader(source, target);
            foreach (string p in Colors)
                if (source.HasProperty(p) && target.HasProperty(p)) target.SetColor(p, source.GetColor(p));
            foreach (string p in Floats)
                if (source.HasProperty(p) && target.HasProperty(p)) target.SetFloat(p, source.GetFloat(p));
            foreach (string keyword in Keywords)
                if (source.IsKeywordEnabled(keyword)) target.EnableKeyword(keyword);
                else target.DisableKeyword(keyword);
            // Never overwrite _Stencil*, _ColorMask, _ClipRect, mask keywords or target atlas values.
        }
    }
}
