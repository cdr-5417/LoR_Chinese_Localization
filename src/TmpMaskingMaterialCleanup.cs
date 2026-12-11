using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class TmpMaskingMaterialCleanup
    {
        private static FieldInfo _materialListField;
        private static FieldInfo _baseMaterialField;
        private static FieldInfo _stencilMaterialField;
        private static FieldInfo _countField;

        internal static void Install(Harmony harmony)
        {
            Type manager = typeof(TMP_Text).Assembly.GetType("TMPro.TMP_MaterialManager", false);
            if (manager == null) return;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance |
                BindingFlags.Public | BindingFlags.NonPublic;
            _materialListField = manager.GetField("m_materialList", flags);
            Type entryType = manager.GetNestedType("MaskingMaterial", flags);
            if (_materialListField == null || entryType == null) return;
            _baseMaterialField = entryType.GetField("baseMaterial", flags);
            _stencilMaterialField = entryType.GetField("stencilMaterial", flags);
            _countField = entryType.GetField("count", flags);
            MethodInfo cleanup = manager.GetMethod("CleanupFallbackMaterials", flags);
            if (cleanup == null) return;
            harmony.Patch(
                cleanup,
                postfix: new HarmonyMethod(typeof(TmpMaskingMaterialCleanup), "CleanupPostfix"));
            Debug.Log("[LoRTMP] Stale masking-material cleanup installed.");
        }

        private static void CleanupPostfix()
        {
            try
            {
                IList materials = _materialListField == null
                    ? null
                    : _materialListField.GetValue(null) as IList;
                if (materials == null) return;
                for (int index = materials.Count - 1; index >= 0; index--)
                {
                    object entry = materials[index];
                    if (entry == null)
                    {
                        materials.RemoveAt(index);
                        continue;
                    }
                    Material baseMaterial = _baseMaterialField == null
                        ? null
                        : _baseMaterialField.GetValue(entry) as Material;
                    Material stencilMaterial = _stencilMaterialField == null
                        ? null
                        : _stencilMaterialField.GetValue(entry) as Material;
                    int count = _countField == null ? 1 : (int)_countField.GetValue(entry);

                    // A fallback base material is destroyed only after TMP's own
                    // reference count reaches zero. Its masking entry can then no
                    // longer be used, even if MaskableGraphic forgot to release it.
                    if (baseMaterial != null && stencilMaterial != null && count > 0)
                        continue;
                    if (stencilMaterial != null)
                        UnityEngine.Object.DestroyImmediate(stencilMaterial);
                    materials.RemoveAt(index);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRTMP] Masking-material cleanup failed: " + ex.Message);
            }
        }
    }
}
