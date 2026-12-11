using System;
using HarmonyLib;

namespace LorTextOverrideTest
{
    internal static class PassiveCostCompatibility
    {
        internal static void Install(Harmony harmony)
        {
            Type type = LoRTextSupport.LoadedTypeLookup.Find("RuinaFix.RuinaFixPatches");
            if (type == null) return;
            var clear = AccessTools.Method(type, "ClearCostText");
            if (clear != null)
                harmony.Patch(clear, prefix: new HarmonyMethod(typeof(PassiveCostCompatibility), "BeforeClear"));
            var equip = AccessTools.Method(type, "UILibrarianEquipInfoSlot_SetData_Post");
            if (equip != null)
                harmony.Patch(equip, prefix: new HarmonyMethod(typeof(PassiveCostCompatibility), "BeforeEquipClear"));
        }

        // Guard the actual clearing callbacks: IsNoCost is small enough to be
        // inlined into already compiled callers, so patching only it is insufficient.
        private static bool BeforeClear(PassiveModel __2)
        {
            return __2 == null || __2.originData == null || __2.originData.currentpassive == null ||
                __2.originData.currentpassive.cost != 1;
        }
        private static bool BeforeEquipClear(BookPassiveInfo __1)
        {
            return __1 == null || __1.passive == null || __1.passive.cost != 1;
        }
    }
}
