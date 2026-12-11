using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LorTextOverrideTest
{
    internal static class CardSpriteCache
    {
        private static readonly Dictionary<string, Sprite> Cache =
            new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private static int _hits;
        private static int _misses;

        internal static void Install(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(AssetBundleManagerRemake),
                "LoadCardSprite",
                new[] { typeof(string) });
            MethodInfo prefix = AccessTools.Method(typeof(CardSpriteCache), "Prefix");
            MethodInfo postfix = AccessTools.Method(typeof(CardSpriteCache), "Postfix");
            if (target == null || prefix == null || postfix == null)
            {
                Debug.LogError("[LoRPerf] Card sprite cache target was not found.");
                return;
            }
            harmony.Patch(
                target,
                prefix: new HarmonyMethod(prefix),
                postfix: new HarmonyMethod(postfix));
            Debug.Log("[LoRPerf] Card sprite cache installed.");
        }

        private static bool Prefix(string __0, ref Sprite __result)
        {
            if (string.IsNullOrEmpty(__0)) return true;
            Sprite cached;
            if (!Cache.TryGetValue(__0, out cached) || cached == null)
            {
                _misses++;
                return true;
            }
            _hits++;
            __result = cached;
            return false;
        }

        private static void Postfix(string __0, Sprite __result)
        {
            if (!string.IsNullOrEmpty(__0) && __result != null)
                Cache[__0] = __result;
        }

        internal static string GetStats()
        {
            return "entries=" + Cache.Count + ", hits=" + _hits + ", misses=" + _misses;
        }
    }
}
