using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class SettingTextTemplateCache
    {
        // Keep only the most recent transition for the active language.
        private sealed class Transition
        {
            internal string Before, After;
        }
        private static readonly Dictionary<string, Transition> Changed =
            new Dictionary<string, Transition>(StringComparer.Ordinal);
        private static string _language;
        private static readonly object[] EmptyArgs = new object[0];

        internal static void Reset()
        {
            _language = null;
            Changed.Clear();
        }

        internal static void InstallReadback(Harmony harmony)
        {
            var source = AccessTools.Method(typeof(TextDataModel), "GetText",
                new[] { typeof(string), typeof(object[]) });
            if (source != null) harmony.Patch(source, postfix: new HarmonyMethod(
                typeof(SettingTextTemplateCache), "ReadbackPostfix") { priority = Priority.Last });
        }

        internal static void ProbeInitial(string language, ISet<string> affected,
            IDictionary<string, string> before, IDictionary<string, string> after)
        {
            Reset();
            if (string.IsNullOrEmpty(language) || before == null || after == null) return;
            var stale = new List<string>();
            foreach (var pair in before)
            {
                string live;
                if (!affected.Contains(pair.Key) || !after.TryGetValue(pair.Key, out live) ||
                    live == null || live == pair.Value) continue;
                try
                {
                    var result = TextDataModel.GetText(pair.Key);
                    if (result == FormatNative(pair.Value, EmptyArgs) && result != FormatNative(live, EmptyArgs))
                        stale.Add(pair.Key);
                }
                catch (Exception error)
                {
                    Debug.LogWarning("[LoRLayers] Settings lookup failed for " + pair.Key + ": " + error.Message);
                }
            }
            if (stale.Count == 0) return;
            TrackChanges(language, stale, before, after);
            Debug.Log("[LoRLayers] Stale settings on initialization: " + language + ", count=" + stale.Count);
        }

        internal static void TrackChanges(string language, ICollection<string> affected,
            IDictionary<string, string> before, IDictionary<string, string> after)
        {
            if (_language != language || before == null || after == null) Reset();
            if (string.IsNullOrEmpty(language) || before == null || after == null) return;
            // A deferred post-battle refresh may reapply identical values.
            // Retain only unresolved transitions whose source and target still match.
            foreach (var existing in new List<string>(Changed.Keys))
            {
                string previous, current;
                if (!before.TryGetValue(existing, out previous) || !after.TryGetValue(existing, out current)
                    || previous != current || current != Changed[existing].After) Changed.Remove(existing);
            }
            foreach (var key in affected)
            {
                string oldText, newText;
                if (before.TryGetValue(key, out oldText) && after.TryGetValue(key, out newText)
                    && oldText != null && newText != null && oldText != newText)
                    Changed[key] = new Transition { Before = oldText, After = newText };
            }
            _language = Changed.Count == 0 ? null : language;
        }

        private static void ReadbackPostfix(string __0, object[] __1, ref string __result)
        {
            if (_language == null || __0 == null || TextDataModel.CurrentLanguage != _language) return;
            Transition entry;
            string live;
            if (!Changed.TryGetValue(__0, out entry) || TextDataModel.textDic == null ||
                !TextDataModel.textDic.TryGetValue(__0, out live) || live != entry.After) return;
            // Leave decorated, translated or otherwise foreign results intact.
            string expected = FormatNative(live, __1);
            if (__result == expected)
            {
                // An equal formatted value can hide different templates for these arguments.
                if (__1 == null || __1.Length == 0 || FormatNative(entry.Before, __1) != expected)
                    Changed.Remove(__0);
                if (Changed.Count == 0) _language = null;
            }
            else if (__result == FormatNative(entry.Before, __1)) __result = expected;
        }

        private static string FormatNative(string raw, object[] args)
        {
            var text = raw.Replace("\\n", "\n");
            if (text.Contains("[[") && text.Contains("]]"))
                text = text.Replace("[[", "<sprite=").Replace("]]", ">");
            if (text.IndexOf('{') < 0 && text.IndexOf('}') < 0) return text;
            try { return string.Format(text, args ?? EmptyArgs); }
            catch (FormatException) { return text; }
        }

        internal static int Invalidate(IDictionary<string, string> cache, string language, IEnumerable<string> keys)
        {
            if (cache == null || string.IsNullOrEmpty(language)) return 0;
            string prefix = language + "|";
            int removed = 0;
            foreach (string key in keys)
                if (cache.Remove(prefix + key)) removed++;
            return removed;
        }

        internal static void InvalidateLoaded(string language, ICollection<string> keys)
        {
            if (keys.Count == 0 || string.IsNullOrEmpty(language)) return;
            try
            {
                int count = 0;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(assembly.GetName().Name, "Y_LimbusBuff", StringComparison.Ordinal)) continue;
                    count += InvalidateField(assembly, "Y_LimbusBuff.Method.ChineseLanguageLagPatch", "TextTemplateCache", language, keys);
                    count += InvalidateField(assembly, "Y_LimbusBuff.Method.ChineseLanguageLagOptimizationPatch", "TemplateCache", language, keys);
                }
                if (count != 0) Debug.Log("[LoRLayers] Invalidated " + count + " stale Y_LimbusBuff UI text templates.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[LoRLayers] Optional Y_LimbusBuff text cache: " + ex.Message);
            }
        }

        private static int InvalidateField(Assembly assembly, string typeName, string fieldName,
            string language, IEnumerable<string> keys)
        {
            var type = assembly.GetType(typeName, false);
            var field = type == null ? null : type.GetField(fieldName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var cache = field == null ? null : field.GetValue(null) as IDictionary<string, string>;
            return Invalidate(cache, language, keys);
        }
    }
}
