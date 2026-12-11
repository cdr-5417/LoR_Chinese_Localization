using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace LorTextOverrideTest
{
    internal static class UiOperationProfiler
    {
        private sealed class Stats
        {
            internal int Count;
            internal double TotalMs;
            internal double MaxMs;
            internal int Over50;
            internal int Over100;
            internal int Over250;
        }

        private static readonly Dictionary<string, Stats> Values =
            new Dictionary<string, Stats>(StringComparer.Ordinal);
        private static bool _installed;

        internal static void Install(Harmony harmony)
        {
            if (_installed) return;
            _installed = true;
            MethodInfo prefix = AccessTools.Method(typeof(UiOperationProfiler), "Prefix");
            MethodInfo postfix = AccessTools.Method(typeof(UiOperationProfiler), "Postfix");
            Type[] types =
            {
                typeof(UI.UIInvenCardListScroll),
                typeof(UI.UIOriginCardList),
                typeof(UI.UIEquipPageScrollList),
                typeof(UI.UIEquipPagePreviewPanel),
                typeof(UI.UIEquipPageInventoryPanel)
            };
            string[][] methods =
            {
                new[] { "SetCardsData", "OnChangeFilter", "RefreshCardSlotsByInven", "ApplyFilterAll" },
                new[] { "SetCardsData", "UpdateCardViewList" },
                new[] { "SetData", "UpdateSlotList", "OnChangeBookSort" },
                new[] { "SetData", "SetPassiveBookInfoPanel" },
                new[] { "UpdateRightPanel", "UpdateLeftPanel", "UpdateCenterPanel", "UpdatePreviewPanel" }
            };

            int patched = 0;
            for (int typeIndex = 0; typeIndex < types.Length; typeIndex++)
            {
                foreach (string methodName in methods[typeIndex])
                {
                    MethodInfo target = AccessTools.Method(types[typeIndex], methodName);
                    if (target == null) continue;
                    harmony.Patch(
                        target,
                        prefix: new HarmonyMethod(prefix),
                        postfix: new HarmonyMethod(postfix));
                    patched++;
                }
            }

            if (Object.FindObjectOfType<UiOperationProfilerBehaviour>() == null)
            {
                GameObject host = new GameObject("LoRTextOverride.UiOperationProfiler");
                Object.DontDestroyOnLoad(host);
                host.AddComponent<UiOperationProfilerBehaviour>();
            }
            Debug.Log("[LoRPerf] UI operation profiler installed: methods=" + patched);
        }

        private static void Prefix(ref long __state)
        {
            __state = Stopwatch.GetTimestamp();
        }

        private static void Postfix(MethodBase __originalMethod, long __state)
        {
            if (__originalMethod == null || __state == 0) return;
            double elapsedMs = (Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency;
            string owner = __originalMethod.DeclaringType == null
                ? "<unknown>"
                : __originalMethod.DeclaringType.Name;
            string key = owner + "." + __originalMethod.Name;
            Stats stats;
            if (!Values.TryGetValue(key, out stats))
            {
                stats = new Stats();
                Values[key] = stats;
            }
            stats.Count++;
            stats.TotalMs += elapsedMs;
            if (elapsedMs > stats.MaxMs) stats.MaxMs = elapsedMs;
            if (elapsedMs >= 50d) stats.Over50++;
            if (elapsedMs >= 100d) stats.Over100++;
            if (elapsedMs >= 250d) stats.Over250++;
        }

        internal static string Drain(string sessionId, float elapsed, string scene)
        {
            if (Values.Count == 0) return string.Empty;
            StringBuilder output = new StringBuilder();
            foreach (KeyValuePair<string, Stats> pair in Values)
            {
                Stats stats = pair.Value;
                output.Append(sessionId).Append(',')
                    .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
                    .Append(elapsed.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                    .Append(Csv(scene)).Append(',').Append(Csv(pair.Key)).Append(',')
                    .Append(stats.Count).Append(',')
                    .Append(stats.TotalMs.ToString("0.000", CultureInfo.InvariantCulture)).Append(',')
                    .Append(stats.MaxMs.ToString("0.000", CultureInfo.InvariantCulture)).Append(',')
                    .Append(stats.Over50).Append(',').Append(stats.Over100).Append(',').Append(stats.Over250)
                    .AppendLine();
            }
            Values.Clear();
            return output.ToString();
        }

        private static string Csv(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
        }
    }

    public sealed class UiOperationProfilerBehaviour : MonoBehaviour
    {
        private readonly string _sessionId = Guid.NewGuid().ToString("N");
        private float _startedAt;
        private float _nextFlushAt;
        private string _path;

        private void Awake()
        {
            _startedAt = Time.realtimeSinceStartup;
            _nextFlushAt = _startedAt + 60f;
            string directory = Path.Combine(
                Application.persistentDataPath,
                "ModConfigs",
                "LoRTextOverride");
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "ui_operations_v1.csv");
            if (!File.Exists(_path))
            {
                File.AppendAllText(
                    _path,
                    "session_id,timestamp,elapsed_seconds,scene,operation,count,total_ms,max_ms,over_50ms,over_100ms,over_250ms" + Environment.NewLine,
                    Encoding.UTF8);
            }
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextFlushAt) return;
            _nextFlushAt = now + 60f;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string rows = UiOperationProfiler.Drain(_sessionId, now - _startedAt, scene);
            if (rows.Length > 0) File.AppendAllText(_path, rows, Encoding.UTF8);
        }
    }
}
