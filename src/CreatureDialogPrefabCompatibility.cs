using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorCreatureDialogPrefabCompatibility
{
    public sealed class Initializer : ModInitializer
    {
        private const string Placeholder = "환상체 전투 대사";
        private static readonly FieldInfo PrefabField =
            AccessTools.Field(typeof(CreatureDlgManagerUI), "prefab");
        private static readonly FieldInfo TextField =
            AccessTools.Field(typeof(CreatureDlgEffectUI), "m_TextComponent");

        public override void OnInitializeMod()
        {
            Harmony harmony = new Harmony(
                "LorTextOverride.CreatureDialogPrefabCompatibility");
            int patched = 0;
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(
                typeof(CreatureDlgManagerUI)))
            {
                if (!string.Equals(method.Name, "SetDlg",
                    StringComparison.Ordinal))
                    continue;
                harmony.Patch(method, prefix: new HarmonyMethod(
                    typeof(Initializer), "ClearPrefabPlaceholder"));
                patched++;
            }
            Debug.Log("[LoRCreatureDialogPrefab] patched SetDlg overloads=" +
                patched);
        }

        private static void ClearPrefabPlaceholder(
            CreatureDlgManagerUI __instance)
        {
            CreatureDlgEffectUI prefab = __instance == null ||
                PrefabField == null
                    ? null
                    : PrefabField.GetValue(__instance) as CreatureDlgEffectUI;
            TextMeshProUGUI text = prefab == null || TextField == null
                ? null
                : TextField.GetValue(prefab) as TextMeshProUGUI;
            if (text == null || !string.Equals(
                    (text.text ?? string.Empty).Trim(), Placeholder,
                    StringComparison.Ordinal))
                return;
            text.text = string.Empty;
        }
    }
}
