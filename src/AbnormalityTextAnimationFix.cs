using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    // TMP retains spare mesh slots after fallback text is replaced. The game's
    // jitter coroutine must not upload those hidden, stale meshes again.
    internal static class AbnormalityTextAnimationFix
    {
        internal static void Install(Harmony harmony)
        {
            PatchIterator(harmony, typeof(AbnormalityFlavorTextEffect), "AnimateVertexColors");
            PatchIterator(harmony, typeof(AbnormalityDlgEffect), "AnimateVertex");
            PatchMethod(harmony, AccessTools.Method(typeof(AbnormalityDlgEffect), "SetEffect"));
            PatchIterator(harmony, typeof(CreatureDlgEffectUI), "AnimateVertexColors");
            PatchIterator(harmony, typeof(AbnormalityFlavorTextEffect).Assembly.GetType(
                "TMPro.Examples.TmproVertexJitter"), "AnimateVertexColors");
        }

        private static void PatchIterator(Harmony harmony, Type type, string name)
        {
            MethodInfo target = null;
            if (type != null)
                foreach (Type nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!nested.Name.StartsWith("<" + name + ">", StringComparison.Ordinal) ||
                        !typeof(IEnumerator).IsAssignableFrom(nested)) continue;
                    if (target != null) throw new InvalidOperationException("Ambiguous text coroutine: " + type);
                    target = AccessTools.Method(nested, "MoveNext");
                }
            PatchMethod(harmony, target);
        }
        private static void PatchMethod(Harmony harmony, MethodInfo target)
        {
            try
            {
                if (target == null) throw new MissingMethodException("Native text effect was not found.");
                harmony.Patch(target, transpiler: new HarmonyMethod(
                    typeof(AbnormalityTextAnimationFix), "UseActiveMaterialCount"));
                Debug.Log("[LoRAbnormalityText] Active mesh bound: " + target.DeclaringType + "." + target.Name);
            }
            catch (Exception ex)
            {
                // A changed/previously patched effect must not stop the other fixes.
                Debug.LogWarning("[LoRAbnormalityText] Skipped " + target + ": " + ex.Message);
            }
        }

        private static IEnumerable<CodeInstruction> UseActiveMaterialCount(
            IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            FieldInfo meshInfo = AccessTools.Field(typeof(TMP_TextInfo), "meshInfo");
            FieldInfo materialCount = AccessTools.Field(typeof(TMP_TextInfo), "materialCount");
            int match = -1;
            for (int i = 0; i + 3 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldfld || !Equals(code[i].operand, meshInfo) ||
                    code[i + 1].opcode != OpCodes.Ldlen || code[i + 2].opcode != OpCodes.Conv_I4 ||
                    (code[i + 3].opcode != OpCodes.Blt && code[i + 3].opcode != OpCodes.Blt_S)) continue;
                if (match >= 0) throw new InvalidOperationException("Ambiguous abnormality mesh upload loop.");
                match = i;
            }
            // Fail without changing the method if the game or another patch has
            // changed the expected loop. Never shorten or destroy TMP's arrays.
            if (match < 0 || materialCount == null)
                throw new InvalidOperationException("Abnormality mesh upload loop was not recognized.");
            if (code[match + 1].labels.Count != 0 || code[match + 2].labels.Count != 0 ||
                code[match + 1].blocks.Count != 0 || code[match + 2].blocks.Count != 0)
                throw new InvalidOperationException("Unexpected branch into abnormality mesh loop bound.");
            code[match].operand = materialCount;
            code[match + 1].opcode = OpCodes.Nop;
            code[match + 1].operand = null;
            code[match + 2].opcode = OpCodes.Nop;
            code[match + 2].operand = null;
            return code;
        }
    }
}
