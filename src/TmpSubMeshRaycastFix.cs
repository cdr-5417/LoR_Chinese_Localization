using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class TmpSubMeshRaycastFix
    {
        internal static void Install(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(typeof(TMP_SubMeshUI), "AddSubTextObject");
            MethodInfo postfix = AccessTools.Method(typeof(TmpSubMeshRaycastFix), "Postfix");
            if (target != null && postfix != null)
                harmony.Patch(target, postfix: new HarmonyMethod(postfix));

            foreach (Object item in Resources.FindObjectsOfTypeAll(typeof(TMP_SubMeshUI)))
            {
                TMP_SubMeshUI subMesh = item as TMP_SubMeshUI;
                if (subMesh != null) subMesh.raycastTarget = false;
            }
            Debug.Log("[LoRInput] TMP fallback submeshes excluded from UI raycasts.");
        }

        private static void Postfix(TMP_SubMeshUI __result)
        {
            if (__result != null) __result.raycastTarget = false;
        }
    }
}
