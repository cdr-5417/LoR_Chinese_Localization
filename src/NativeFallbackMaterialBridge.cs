using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorNativeFallbackMaterialBridge
{
    public sealed class Initializer : ModInitializer
    {
        private static readonly Dictionary<int, Color> BattleAbnormalityGlowColors =
            new Dictionary<int, Color>();
        private static readonly Type NativeRangeType =
            LoRTextSupport.LoadedTypeLookup.Find("LorTextOverrideTest.NativeDiceRangeText");
        private static bool IsNativeRange(TextMeshProUGUI text)
        { return NativeRangeType != null && text.GetComponent(NativeRangeType) != null; }
        private static readonly Type RouteStateType =
            LoRTextSupport.LoadedTypeLookup.Find("LorTextOverrideTest.ChineseStaticFontRouteState");
        private static readonly FieldInfo RoutedMaterialField = RouteStateType == null
            ? null
            : AccessTools.Field(RouteStateType, "_routedMaterial");
        private static readonly FieldInfo BattleAbnormalityTextField =
            AccessTools.Field(typeof(BattleDialogUI), "_txtAbnormalityDlg");

        public override void OnInitializeMod()
        {
            MethodInfo target = AccessTools.Method(typeof(TextMeshProUGUI), "OnPreRenderCanvas");
            MethodInfo apply = AccessTools.Method(typeof(Initializer), "ApplyBeforeRender");
            if (target == null || apply == null)
            {
                Debug.LogError("[LoRNativeFallback] TMP render hook was not found.");
                return;
            }

            Harmony harmony = new Harmony("LorTextOverride.NativeFallbackMaterialBridge");
            harmony.Patch(
                target,
                prefix: new HarmonyMethod(apply) { priority = Priority.Last });
            MethodInfo showAbnormality = AccessTools.Method(
                typeof(BattleDialogUI), "TurnOnAbnormalityDlg");
            MethodInfo hideAbnormality = AccessTools.Method(
                typeof(BattleDialogUI), "TurnOffAbnormalityDlg");
            if (showAbnormality != null)
                harmony.Patch(showAbnormality, postfix: new HarmonyMethod(
                    typeof(Initializer), "CaptureBattleAbnormalityGlow"));
            if (hideAbnormality != null)
                harmony.Patch(hideAbnormality, postfix: new HarmonyMethod(
                    typeof(Initializer), "ClearBattleAbnormalityGlow"));
            Debug.Log("[LoRNativeFallback] UI material accents installed; material ownership is in the font router.");
        }

        private static void CaptureBattleAbnormalityGlow(
            BattleDialogUI __instance, EmotionCardXmlInfo __0)
        {
            if (__instance == null || __0 == null ||
                !LoRTextSupport.ChineseLocale.IsCurrent)
                return;
            TextMeshProUGUI text = BattleAbnormalityTextField == null
                ? null : BattleAbnormalityTextField.GetValue(__instance) as TextMeshProUGUI;
            BattleManagerUI battleUi = SingletonBehavior<BattleManagerUI>.Instance;
            if (text == null || battleUi == null) return;
            Track(text);
            BattleAbnormalityGlowColors[text.GetInstanceID()] =
                (int)__0.State == 0
                    ? battleUi.positiveCoinColor
                    : battleUi.negativeCoinColor;
            text.havePropertiesChanged = true;
            text.SetMaterialDirty();
        }

        private static void ClearBattleAbnormalityGlow(BattleDialogUI __instance)
        {
            TextMeshProUGUI text = __instance == null ||
                BattleAbnormalityTextField == null
                    ? null
                    : BattleAbnormalityTextField.GetValue(__instance) as TextMeshProUGUI;
            if (text != null)
                BattleAbnormalityGlowColors.Remove(text.GetInstanceID());
        }

        private static void ApplyBeforeRender(TextMeshProUGUI __instance)
        {
            if (__instance == null || IsNativeRange(__instance))
                return;
            if (!LoRTextSupport.ChineseLocale.IsCurrent)
                return;

            Material material = GetNativeMaterial(__instance);
            if (material == null)
                return;

            ApplyTargetedColorCorrections(__instance, material);
            if (__instance.fontSharedMaterial == material)
                return;

            __instance.fontSharedMaterial = material;
            __instance.havePropertiesChanged = true;
            __instance.SetMaterialDirty();
            __instance.SetVerticesDirty();
        }

        private static void ApplyTargetedColorCorrections(
            TextMeshProUGUI text, Material material)
        {
            if (text == null || material == null)
                return;

            string objectName = text.gameObject.name ?? string.Empty;

            Color battleGlow;
            if (BattleAbnormalityGlowColors.TryGetValue(
                    text.GetInstanceID(), out battleGlow))
            {
                if (material.HasProperty("_GlowColor"))
                    material.SetColor("_GlowColor", battleGlow);
                material.EnableKeyword("GLOW_ON");
                return;
            }

            // Abnormality page titles are red/green in the vertex color, while
            // the reused material preset can retain the opposite page's color.
            if (string.Equals(objectName, "Title_TextMesh",
                    StringComparison.OrdinalIgnoreCase) &&
                HasAncestor(text.transform, "AbnormalityCardPreviewSlot"))
            {
                TextMeshProMaterialSetter setter =
                    text.GetComponent<TextMeshProMaterialSetter>();
                SetUnderlayColor(
                    material,
                    setter == null ? text.color : setter.underlayColor,
                    true);
                return;
            }

            // The English Sephirah heading sits beside Chinese entries whose
            // material still carries the correct floor-specific glow. Reuse
            // that local color instead of the stale black fallback preset.
            if (string.Equals(objectName, "[Text]Sephirah",
                    StringComparison.OrdinalIgnoreCase) &&
                HasAncestor(text.transform, "StoryArchives_Panel(Clone)"))
            {
                Color floorColor;
                if (!TryFindFloorColor(text, out floorColor)) floorColor = text.color;
                SetUnderlayColor(material, floorColor, true);
                return;
            }

        }

        private static void SetUnderlayColor(
            Material material, Color color, bool enable)
        {
            if (material == null)
                return;
            if (material.HasProperty("_UnderlayColor"))
                material.SetColor("_UnderlayColor", color);
            if (!enable)
                return;
            material.DisableKeyword("UNDERLAY_INNER");
            material.EnableKeyword("UNDERLAY_ON");
        }

        private static bool TryFindFloorColor(
            TextMeshProUGUI heading, out Color color)
        {
            color = Color.clear;
            Component slot = heading.GetComponentInParent<UI.UIReviewStorySephirahSlot>();
            if (slot == null) slot = heading.GetComponentInParent<UI.UICreatureRebattleSephirahSlot>();
            if (slot == null || UI.UIColorManager.Manager == null) return false;
            FieldInfo field = AccessTools.Field(slot.GetType(), "sephirah");
            if (field == null) return false;
            color = UI.UIColorManager.Manager.GetSephirahGlowColor((SephirahType)field.GetValue(slot));
            return true;
        }

        private static bool HasAncestor(Transform transform, string name)
        {
            for (Transform current = transform;
                current != null; current = current.parent)
            {
                string currentName = current.gameObject.name ?? string.Empty;
                if (currentName.IndexOf(name,
                    StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static Material GetNativeMaterial(TextMeshProUGUI text)
        {
            if (text == null || text.font == null ||
                !LoRTextSupport.ChineseLocale.IsCurrent ||
                !LoRTextSupport.ChineseFontRoles.IsStable(text.font) ||
                text.font.material == null)
                return null;

            // The router owns the sole instance; this module only applies UI accents.
            return GetRoutedMaterial(text);
        }

        private static void Track(TextMeshProUGUI text)
        {
            var owner = text.GetComponent<NativeMaterialLifetime>();
            if (owner == null) owner = text.gameObject.AddComponent<NativeMaterialLifetime>();
            owner.TextId = text.GetInstanceID();
        }

        internal static void Release(int id)
        {
            BattleAbnormalityGlowColors.Remove(id);
        }

        private static Material GetRoutedMaterial(TextMeshProUGUI text)
        {
            if (text == null || RouteStateType == null || RoutedMaterialField == null)
                return null;
            Component state = text.GetComponent(RouteStateType);
            return state == null ? null : RoutedMaterialField.GetValue(state) as Material;
        }

    }
    public sealed class NativeMaterialLifetime : MonoBehaviour
    {
        internal int TextId;
        private void OnDestroy() { Initializer.Release(TextId); }
    }

}
