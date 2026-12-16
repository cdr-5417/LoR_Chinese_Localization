using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LOR_XML;
using UnityEngine;

namespace LorTextOverrideTest
{
    // Fixes three stock battle-dialogue trigger bugs where written lines fail to play:
    // 1. Gebura vs Blue Reverberation wrote _bMeetMyo_ep1 instead of _bMeetArgalia.
    // 2. Six Roland realization phase passives omit START_BATTLE dialogue on creation.
    // 3. BattleDialogueModel.GetBattleDlg(DialogType, string id) skips _specialDialogs.
    internal static class BattleDialogueTriggerFixes
    {
        private const string ExternalFixHarmonyId = "Cyaminthe.AssortedFixes.Integrated.Localization";

        private static readonly Type[] RolandRealizationPassives = {
            typeof(PassiveAbility_605211),
            typeof(PassiveAbility_605511),
            typeof(PassiveAbility_705311),
            typeof(PassiveAbility_705510),
            typeof(PassiveAbility_805311),
            typeof(PassiveAbility_805511)
        };

        internal static void Install(Harmony harmony)
        {
            var blueReverb = AccessTools.Method(typeof(BattleDialogueModel_6), "GetBattleDlg_BlueReverberation",
                new[] { typeof(DialogType) });
            if (blueReverb != null)
            {
                harmony.Patch(blueReverb, transpiler: new HarmonyMethod(
                    typeof(BattleDialogueTriggerFixes), "FixBlueReverberationFlag"));
            }

            var specialLookup = AccessTools.Method(typeof(BattleDialogueModel), "GetBattleDlg",
                new[] { typeof(DialogType), typeof(string) });
            if (specialLookup != null)
            {
                harmony.Patch(specialLookup, postfix: new HarmonyMethod(
                    typeof(BattleDialogueTriggerFixes), "FallbackSpecialDialog"));
            }

            int passiveCount = 0;
            var onCreatedPostfix = new HarmonyMethod(
                typeof(BattleDialogueTriggerFixes), "TriggerRealizationStartDialog");
            foreach (Type passiveType in RolandRealizationPassives)
            {
                var onCreated = AccessTools.Method(passiveType, "OnCreated");
                if (onCreated == null) continue;
                harmony.Patch(onCreated, postfix: onCreatedPostfix);
                passiveCount++;
            }

            Debug.Log("[LoRDialogFixes] Installed battle dialogue trigger fixes: blueReverb=" +
                (blueReverb != null) + ", specialLookup=" + (specialLookup != null) +
                ", realizationPassives=" + passiveCount);
        }

        private static IEnumerable<CodeInstruction> FixBlueReverberationFlag(
            IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo wrongFlag = AccessTools.Field(typeof(BattleDialogueModel_6), "_bMeetMyo_ep1");
            FieldInfo rightFlag = AccessTools.Field(typeof(BattleDialogueModel_6), "_bMeetArgalia");
            foreach (var code in instructions)
            {
                if (wrongFlag != null && rightFlag != null &&
                    code.opcode == OpCodes.Stfld && Equals(code.operand, wrongFlag))
                {
                    code.operand = rightFlag;
                }
                yield return code;
            }
        }

        private static void TriggerRealizationStartDialog()
        {
            // Yield to AssortedFixes / CoreLocalizer if installed so START_BATTLE never fires twice.
            if (Harmony.HasAnyPatches(ExternalFixHarmonyId)) return;
            var manager = BattleObjectManager.instance;
            if (manager == null) return;
            var enemies = manager.GetAliveList(Faction.Enemy);
            var players = manager.GetAliveList(Faction.Player);
            if (players == null) return;
            foreach (var unit in players)
            {
                if (unit != null && unit.view != null)
                    unit.view.DisplayDlg(DialogType.START_BATTLE, enemies);
            }
        }

        private static void FallbackSpecialDialog(
            BattleDialogueModel __instance, DialogType __0, string __1, ref string __result)
        {
            if (!string.IsNullOrEmpty(__result) || __instance == null || string.IsNullOrEmpty(__1)) return;
            FieldInfo field = AccessTools.Field(__instance.GetType(), "_specialDialogs");
            if (field == null || field.FieldType != typeof(SpecialBattleDialog)) return;
            __instance.GetBattleDlg(__0);
            var special = field.GetValue(__instance) as SpecialBattleDialog;
            if (special == null) return;
            var dict = special.GetDialogDictionary();
            List<BattleDialog> list;
            if (dict == null || !dict.TryGetValue(__0, out list) || list == null) return;
            var found = list.Find(d => d != null && string.Equals(d.dialogID, __1, StringComparison.Ordinal));
            if (found != null) __result = found.dialogContent;
        }
    }
}
