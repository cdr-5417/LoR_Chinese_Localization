using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class AggroUiCompatibility
    {
        private static FieldInfo nodesField, nodeRectField, dieRectField;

        internal static void Install(Harmony harmony)
        {
            Type ui = LoRTextSupport.LoadedTypeLookup.Find("HMSZ.AggroDiceUI");
            Type node = LoRTextSupport.LoadedTypeLookup.Find("HMSZ.AggroDiceNode");
            if (ui == null || node == null) return;
            nodesField = AccessTools.Field(ui, "_nodes");
            nodeRectField = AccessTools.Field(node, "rect");
            dieRectField = AccessTools.Field(typeof(LOR_BattleUnit_UI.SpeedDiceUI), "rect");
            if (nodesField == null || nodeRectField == null || dieRectField == null) return;
            harmony.Patch(AccessTools.Method(ui, "Refresh"),
                prefix: new HarmonyMethod(typeof(AggroUiCompatibility), "BeforeRefresh"));
            harmony.Patch(AccessTools.Method(ui, "EnsureNode"),
                postfix: new HarmonyMethod(typeof(AggroUiCompatibility), "AfterEnsure"));
            try {
                harmony.Patch(AccessTools.Method(ui, "Refresh"),
                    transpiler: new HarmonyMethod(typeof(AggroUiCompatibility), "RemoveUnusedDiagnostic"));
            } catch (Exception ex) {
                Debug.LogWarning("[LoRCompatibility] Aggro diagnostic optimization skipped; node repair remains installed: " + ex.Message);
            }
            Debug.Log("[LoRCompatibility] Aggro UI node repair and release installed.");
        }

        private static bool BeforeRefresh(LOR_BattleUnit_UI.SpeedDiceUI __0)
        {
            if (__0 == null) return false;
            var nodes = nodesField.GetValue(null) as IDictionary;
            if (nodes == null) return false;
            var dieRect = dieRectField.GetValue(__0) as RectTransform;
            if (dieRect == null) return false;
            if (!nodes.Contains(__0)) return true;
            var node = nodes[__0] as Component;
            if (node != null && nodeRectField.GetValue(node) as RectTransform != null) return true;

            // The display hierarchy may be rebuilt while the SpeedDiceUI is reused.
            // Remove the stale entry so EnsureNode can recreate its owned display.
            nodes.Remove(__0);
            if (node != null) UnityEngine.Object.Destroy(node.gameObject);
            return true;
        }

        private static void AfterEnsure(LOR_BattleUnit_UI.SpeedDiceUI __0)
        {
            if (__0 == null) return;
            var nodes = nodesField.GetValue(null) as IDictionary;
            if (nodes == null || !nodes.Contains(__0)) return;
            var node = nodes[__0] as Component;
            if (node == null) return;
            var lifetime = __0.GetComponent<AggroNodeLifetime>();
            if (lifetime == null) lifetime = __0.gameObject.AddComponent<AggroNodeLifetime>();
            lifetime.Bind(nodes, __0, node);
        }

        internal static IEnumerable<CodeInstruction> RemoveUnusedDiagnostic(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            int marker = code.FindIndex(c => c.opcode == OpCodes.Ldstr && Equals(c.operand, "刷新 die="));
            int end = marker < 0 ? -1 : code.FindIndex(marker, c => {
                var method = c.operand as MethodInfo;
                return method != null && method.DeclaringType.FullName == "HMSZ.AggroDiceUI" && method.Name == "Diag";
            });
            int start = marker;
            while (start > 0 && code[start].opcode != OpCodes.Newarr) start--;
            if (marker < 0 || end < marker || start == 0 || !Equals(code[start].operand, typeof(string)) ||
                !code[start - 1].LoadsConstant(20))
            {
                Debug.LogWarning("[LoRCompatibility] Unknown Aggro diagnostic IL; leaving diagnostic code unchanged.");
                return code;
            }
            start--;
            // Preserve every branch label and exception boundary in the method.
            // The removed expression only builds the disabled verbose message.
            for (int i = start; i <= end; i++)
            {
                code[i].opcode = OpCodes.Nop;
                code[i].operand = null;
            }
            return code;
        }
    }

    public sealed class AggroNodeLifetime : MonoBehaviour
    {
        private IDictionary nodes;
        private object die, node;

        internal void Bind(IDictionary cache, object key, object value)
        {
            nodes = cache;
            die = key;
            node = value;
        }

        private void OnDestroy()
        {
            if (nodes != null && die != null && nodes.Contains(die) && ReferenceEquals(nodes[die], node))
                nodes.Remove(die);
            nodes = null;
            die = null;
            node = null;
        }
    }
}
