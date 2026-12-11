using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    // BCEV normally lets continuation lines start beneath the numeric column.
    // Chinese descriptions retain one continuous column at the same font size.
    internal static class EnhancedCardTextColumns
    {
        // A finite entry per loaded provider type, not per UI instance.
        private sealed class LayoutAccess
        {
            internal FieldInfo baseline, fixedText, flexText, flexCheck, flexInternal, spacing;
        }
        private static readonly Dictionary<Type, LayoutAccess> Providers = new Dictionary<Type, LayoutAccess>();

        internal static void Install(Harmony harmony)
        {
            foreach (Type type in EnhancedCardProviders.FindTypes("BattleCardEnhancedView.AbilityDescSizeController"))
            {
                if (Providers.ContainsKey(type)) continue;
                var access = new LayoutAccess {
                    baseline = AccessTools.Field(type, "baselineText"),
                    fixedText = AccessTools.Field(type, "abilityTextFixed"),
                    flexText = AccessTools.Field(type, "abilityTextFlex"),
                    flexCheck = AccessTools.Field(type, "flexCheck"),
                    flexInternal = AccessTools.Field(type, "flexCheckInternal"),
                    spacing = AccessTools.Field(type, "fixedAbilityTextHSpacing")
                };
                MethodInfo target = AccessTools.Method(type, "CalculateLayoutInputVertical");
                if (!FieldIs(access.baseline, typeof(TextMeshProUGUI)) || !FieldIs(access.fixedText, typeof(TextMeshProUGUI)) ||
                    !FieldIs(access.flexText, typeof(TextMeshProUGUI)) || !FieldIs(access.flexCheck, typeof(Vector2)) ||
                    !FieldIs(access.flexInternal, typeof(Vector2)) || !FieldIs(access.spacing, typeof(float)) || target == null) continue;
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(EnhancedCardTextColumns), "BeforeLayout"));
                Providers.Add(type, access);
            }
        }

        private static bool FieldIs(FieldInfo field, Type type) { return field != null && field.FieldType == type; }
        private static LayoutAccess For(Component owner)
        {
            if (owner == null) return null;
            for (Type type = owner.GetType(); type != null; type = type.BaseType)
            {
                LayoutAccess access;
                if (Providers.TryGetValue(type, out access)) return access;
            }
            return null;
        }

        private static void BeforeLayout(Component __instance)
        {
            LayoutAccess access = For(__instance);
            if (access == null) return;
            var source = access.fixedText.GetValue(__instance) as TextMeshProUGUI;
            var target = access.flexText.GetValue(__instance) as TextMeshProUGUI;
            var number = access.baseline.GetValue(__instance) as TextMeshProUGUI;
            if (source == null || target == null || number == null || source.linkedTextComponent != target ||
                target.name != "[Text]Behaviour_Ability_Overflow") return;
            if (__instance.GetComponent<UI.UIDetailCardDescSlot>() == null &&
                __instance.GetComponent<BattleDiceCard_BehaviourDescUI>() == null) return;
            var state = __instance.GetComponent<ChineseCardColumnState>();
            if (!ModSettings.IsChinese)
            {
                if (state != null) Restore(state);
                return;
            }
            if (state == null) state = __instance.gameObject.AddComponent<ChineseCardColumnState>();
            state.Owner = __instance;
            Vector2 check = (Vector2)access.flexCheck.GetValue(__instance);
            if (!state.Applied || !Mathf.Approximately(check.x, state.Written)) state.Original = check;
            // The original layout measures this same number when it is dirty.
            // Measuring here lets the first continuation mesh use its final width.
            if (number.havePropertiesChanged) number.ForceMeshUpdate();
            float width = Mathf.Max(0, number.renderedWidth + number.margin.x + number.margin.z) + (float)access.spacing.GetValue(__instance);
            if (float.IsNaN(width) || float.IsInfinity(width)) return;
            check.x = state.Written = width;
            state.Applied = true;
            access.flexCheck.SetValue(__instance, check);
            Vector2 currentInternal = (Vector2)access.flexInternal.GetValue(__instance);
            if (currentInternal != Vector2.zero)
            {
                currentInternal.x = width;
                access.flexInternal.SetValue(__instance, currentInternal);
            }
            Vector2 min = target.rectTransform.offsetMin;
            if (!Mathf.Approximately(min.x, width))
            {
                min.x = width;
                target.rectTransform.offsetMin = min;
            }
        }
        internal static void Restore(ChineseCardColumnState state)
        {
            if (!state.Applied || state.Owner == null) return;
            LayoutAccess access = For(state.Owner);
            if (access == null) return;
            Vector2 check = (Vector2)access.flexCheck.GetValue(state.Owner);
            if (Mathf.Approximately(check.x, state.Written))
            {
                check.x = state.Original.x;
                access.flexCheck.SetValue(state.Owner, check);
                var target = access.flexText.GetValue(state.Owner) as TextMeshProUGUI;
                if (target != null)
                {
                    Vector2 offset = target.rectTransform.offsetMin;
                    if (Mathf.Approximately(offset.x, state.Written))
                    {
                        offset.x = state.Original.x;
                        target.rectTransform.offsetMin = offset;
                    }
                }
                access.flexInternal.SetValue(state.Owner, Vector2.zero);
            }
            state.Applied = false;
        }
    }

    public sealed class ChineseCardColumnState : MonoBehaviour
    {
        [SerializeField] internal Component Owner;
        [SerializeField] internal Vector2 Original;
        [SerializeField] internal float Written;
        [SerializeField] internal bool Applied;
        private void OnDisable() { EnhancedCardTextColumns.Restore(this); }
        private void OnDestroy() { EnhancedCardTextColumns.Restore(this); }
    }
}
