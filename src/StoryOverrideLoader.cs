using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Serialization;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace LorTextOverrideTest
{
    public sealed class Initializer : ModInitializer
    {
        private const string HarmonyId = "codex.lor_text_override_test.story";

        public override void OnInitializeMod()
        {
            Run("settings", ModSettings.Load);
            // Full-package audits run in release validation. Runtime loaders still
            // validate each file before applying it; avoid parsing every file twice.
            if (ModSettings.Data.DiagnosticsEnabled)
                Run("translation inventory", TranslationInventoryValidator.Validate);
            Harmony harmony = new Harmony(HarmonyId);
            Run("language lifecycle", () => LocalizationLayers.Install(harmony));
            Run("option UI", () => ModOptionUiPatches.Install(harmony));
            Run("localized view bindings", () => LocalizedViewRefresh.Install(harmony));
            Run("mod compatibility", ModCompatibility.Install);
            Run("gift description spacing", () => GiftTextLayout.Install(harmony));
            Run("compact Chinese passive text", () => CompactPassiveText.Install(harmony));
            Run("Chinese dice description size", () => ChineseDiceText.Install(harmony));
            Run("readable card titles", () => LowResolutionText.Install(harmony));
            Run("hover card readability", () => HoverCardReadability.Install(harmony));
            Run("manual icon and text rows", () => ManualResistanceLayout.Install(harmony));
            Run("card sprite cache", () => CardSpriteCache.Install(harmony));
            Run("TMP input fix", () => TmpSubMeshRaycastFix.Install(harmony));
            Run("customization arrow hit areas", () => CustomizeArrowHitArea.Install(harmony));
            Run("TMP material cleanup", () => TmpMaskingMaterialCleanup.Install(harmony));
            Run("abnormality text animation", () => AbnormalityTextAnimationFix.Install(harmony));
            Run("Chinese font router", () => ChineseStaticFontRouter.Install(harmony));
            Run("story loader", () => harmony.Patch(
                AccessTools.Method(typeof(StorySerializer), "LoadStory", new[] { typeof(bool) }),
                prefix: new HarmonyMethod(typeof(StoryLoadPatch), "Prefix"),
                postfix: new HarmonyMethod(typeof(StoryLoadPatch), "Postfix")));
            Run("story text presentation", () => StoryTextPresentation.Install(harmony));
            Run("readable dialogue logs and mod descriptions", () => ReadableTextPanels.Install(harmony));
            Run("story layout", () => harmony.Patch(
                AccessTools.Method(typeof(StoryScene.StoryManager), "DisplayDialog", new[] { typeof(WorkParser.Dialog) }),
                prefix: new HarmonyMethod(typeof(DialogueLayoutPatch), "Prefix")));
            Run("voice timing", () => harmony.Patch(
                AccessTools.Method(typeof(StoryScene.StoryManager), "AudioClipOver", new[] { typeof(float) }),
                prefix: new HarmonyMethod(typeof(StoryTimingPatch), "AudioClipOverPrefix")));
            if (ModSettings.Data.DiagnosticsEnabled)
            {
                Run("UI profiler", () => UiOperationProfiler.Install(harmony));
                Run("TMP diagnostics", TmpMaterialCacheDiagnostics.Start);
                Run("memory diagnostics", MemoryDiagnostics.Start);
            }
            Run("text layers", LocalizationLayers.ApplyInitialLayers);
            Run("story layer", () => {
                if (StorySerializer.chapters != null && StorySerializer.chapters.Count > 0)
                {
                    StoryOverrideLoader.ApplyAll();
                    StoryVersionMap.IndexCurrent();
                }
            });
            Debug.Log("[LoRTextOverride] Presentation revision 2026.11.30-r14 initialized; diagnostics=" +
                ModSettings.Data.DiagnosticsEnabled);
        }

        private static void Run(string feature, Action install)
        {
            try { install(); }
            catch (Exception ex) { Debug.LogError("[LoRTextOverride] Failed " + feature + ": " + ex); }
        }
    }

    internal static class MemoryDiagnostics
    {
        internal static void Start()
        {
            if (Object.FindObjectOfType<MemoryDiagnosticsBehaviour>() != null)
            {
                return;
            }

            GameObject host = new GameObject("LoRTextOverride.MemoryDiagnostics");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<MemoryDiagnosticsBehaviour>();
        }
    }

    public sealed class MemoryDiagnosticsBehaviour : MonoBehaviour
    {
        private const float SampleIntervalSeconds = 60f;
        private const bool EnableDeepResourceSnapshots = false;
        private const bool EnableUiFallbackProbe = false;
        private const bool EnableFontAudit = false;
        private const int DeepSampleEvery = 5;
        private const int ComponentGrowthThreshold = 500;
        private const int GrowthRowsPerSnapshot = 30;
        private const float UiProbeIntervalSeconds = 15f;
        private readonly string _sessionId = Guid.NewGuid().ToString("N");
        private float _startedAt;
        private float _nextSampleAt;
        private int _sampleNumber;
        private int _frameCount;
        private int _framesOver50Ms;
        private int _framesOver100Ms;
        private int _framesOver250Ms;
        private int _lastGc0;
        private int _lastGc1;
        private int _lastGc2;
        private float _frameTimeTotal;
        private float _worstFrameSeconds;
        private string _outputPath;
        private string _growthPath;
        private string _uiProbePath;
        private string _uiSummaryPath;
        private string _fontAuditPath;
        private float _fontAuditAt;
        private bool _fontAuditWritten;
        private float _nextFontFixAt;
        private float _nextUiProbeAt;
        private Dictionary<string, int> _previousFallbackParents;
        private Dictionary<string, int> _previousObjectNames;
        private Dictionary<string, int> _previousComponentTypes;

        private void Awake()
        {
            _startedAt = Time.realtimeSinceStartup;
            _nextSampleAt = _startedAt;
            _nextUiProbeAt = _startedAt + UiProbeIntervalSeconds;
            _fontAuditAt = _startedAt + 45f;
            _nextFontFixAt = _startedAt + 5f;
            _lastGc0 = GC.CollectionCount(0);
            _lastGc1 = GC.CollectionCount(1);
            _lastGc2 = GC.CollectionCount(2);

            string outputDirectory = Path.Combine(
                Application.persistentDataPath,
                "ModConfigs",
                "LoRTextOverride");
            Directory.CreateDirectory(outputDirectory);
            _outputPath = Path.Combine(outputDirectory, "performance_v4.csv");
            _growthPath = Path.Combine(outputDirectory, "object_growth.csv");
            _uiProbePath = Path.Combine(outputDirectory, "ui_fallback_growth.csv");
            _uiSummaryPath = Path.Combine(outputDirectory, "ui_fallback_summary.csv");
            _fontAuditPath = Path.Combine(outputDirectory, "font_audit.csv");

            EnsureHeader(
                _outputPath,
                "session_id,timestamp,elapsed_seconds,scene,avg_fps,worst_frame_ms," +
                "frames_over_50ms,frames_over_100ms,frames_over_250ms," +
                "gc0_collections,gc1_collections,gc2_collections," +
                "working_set_mb,private_mb,gc_managed_mb,unity_allocated_mb," +
                "unity_reserved_mb,unity_unused_mb,mono_used_mb,mono_heap_mb," +
                "graphics_driver_mb,texture_count,texture_mb,render_texture_count," +
                "render_texture_mb,audio_count,audio_mb,gameobject_count");
            EnsureHeader(
                _growthPath,
                "session_id,timestamp,elapsed_seconds,scene,kind,name,previous,current,delta");
            EnsureHeader(
                _uiProbePath,
                "session_id,timestamp,elapsed_seconds,scene,total,active,inactive,parent_path,previous,current,delta");
            EnsureHeader(
                _uiSummaryPath,
                "session_id,timestamp,elapsed_seconds,scene,total,active,inactive," +
                "unique_text_parents,max_same_material_per_parent,parents_with_duplicate_material");
            EnsureHeader(
                _fontAuditPath,
                "session_id,timestamp,scene,kind,object_path,font_name,character_count,atlas_mode,fallbacks");

            Debug.Log("[LoRMemory] Diagnostics v2 started: " + _outputPath);
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            _frameCount++;
            _frameTimeTotal += delta;
            if (delta > _worstFrameSeconds)
            {
                _worstFrameSeconds = delta;
            }
            if (delta >= 0.05f) _framesOver50Ms++;
            if (delta >= 0.10f) _framesOver100Ms++;
            if (delta >= 0.25f) _framesOver250Ms++;

            float now = Time.realtimeSinceStartup;
            if (EnableFontAudit && !_fontAuditWritten && now >= _fontAuditAt)
            {
                _fontAuditWritten = true;
                WriteFontAudit();
            }
            if (EnableUiFallbackProbe && now >= _nextUiProbeAt)
            {
                _nextUiProbeAt = now + UiProbeIntervalSeconds;
                WriteFallbackUiProbe(now);
            }
            if (now < _nextSampleAt)
            {
                return;
            }

            _nextSampleAt = now + SampleIntervalSeconds;
            bool deepSample = EnableDeepResourceSnapshots &&
                _sampleNumber % DeepSampleEvery == 0;
            _sampleNumber++;
            WriteSample(now, deepSample);
            _frameCount = 0;
            _frameTimeTotal = 0f;
            _worstFrameSeconds = 0f;
            _framesOver50Ms = 0;
            _framesOver100Ms = 0;
            _framesOver250Ms = 0;
        }

        private void WriteFontAudit()
        {
            try
            {
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                StringBuilder output = new StringBuilder();
                Object[] fonts = Resources.FindObjectsOfTypeAll(typeof(TMP_FontAsset));
                foreach (Object item in fonts)
                {
                    TMP_FontAsset font = item as TMP_FontAsset;
                    if (font == null) continue;
                    AppendFontAuditRow(output, scene, "FontAsset", font.name, font);
                }

                Object[] inputs = Resources.FindObjectsOfTypeAll(typeof(TMP_InputField));
                foreach (Object item in inputs)
                {
                    TMP_InputField input = item as TMP_InputField;
                    if (input == null) continue;
                    TMP_FontAsset font = input.textComponent == null ? null : input.textComponent.font;
                    AppendFontAuditRow(
                        output,
                        scene,
                        "TMP_InputField",
                        GetComponentPath(input.transform),
                        font);
                }

                IList<TMP_FontAsset> globalFallbacks = TMP_Settings.fallbackFontAssets;
                output.Append(_sessionId).Append(',')
                    .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
                    .Append(Csv(scene)).Append(',').Append("GlobalFallbacks,,,,,")
                    .Append(Csv(JoinFontNames(globalFallbacks))).AppendLine();
                File.AppendAllText(_fontAuditPath, output.ToString(), Encoding.UTF8);
                Debug.Log("[LoRFont] Font audit written: fonts=" + fonts.Length + ", inputs=" + inputs.Length);
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRFont] Font audit failed: " + ex);
            }
        }

        private void AppendFontAuditRow(
            StringBuilder output,
            string scene,
            string kind,
            string path,
            TMP_FontAsset font)
        {
            string atlasMode = string.Empty;
            try
            {
                PropertyInfo property = typeof(TMP_FontAsset).GetProperty("atlasPopulationMode");
                if (property != null) atlasMode = Convert.ToString(property.GetValue(font, null));
            }
            catch { }

            int characterCount = font == null || font.characterTable == null
                ? 0
                : font.characterTable.Count;
            output.Append(_sessionId).Append(',')
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
                .Append(Csv(scene)).Append(',').Append(Csv(kind)).Append(',')
                .Append(Csv(path)).Append(',')
                .Append(Csv(font == null ? "<none>" : font.name)).Append(',')
                .Append(characterCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Csv(atlasMode)).Append(',')
                .Append(Csv(font == null ? string.Empty : JoinFontNames(font.fallbackFontAssetTable)))
                .AppendLine();
        }

        private static string JoinFontNames(IList<TMP_FontAsset> fonts)
        {
            if (fonts == null) return string.Empty;
            return string.Join("|", fonts.Where(font => font != null).Select(font => font.name).ToArray());
        }

        private static string GetComponentPath(Transform transform)
        {
            var names = new List<string>();
            Transform current = transform;
            for (int depth = 0; current != null && depth < 10; depth++, current = current.parent)
            {
                names.Add(current.name);
            }
            names.Reverse();
            return string.Join("/", names.ToArray());
        }

        private void WriteFallbackUiProbe(float now)
        {
            try
            {
                Object[] gameObjects = Resources.FindObjectsOfTypeAll(typeof(GameObject));
                var currentParents = new Dictionary<string, int>(StringComparer.Ordinal);
                var materialPerTextParent = new Dictionary<string, int>(StringComparer.Ordinal);
                var uniqueTextParents = new HashSet<int>();
                int total = 0;
                int active = 0;

                foreach (Object item in gameObjects)
                {
                    GameObject gameObject = item as GameObject;
                    if (gameObject == null ||
                        gameObject.name.IndexOf("TMP UI SubObject [[Fallback_1]", StringComparison.Ordinal) < 0)
                    {
                        continue;
                    }

                    total++;
                    if (gameObject.activeInHierarchy)
                    {
                        active++;
                    }
                    AddCount(currentParents, GetParentPath(gameObject.transform));
                    Transform textParent = gameObject.transform.parent;
                    int parentId = textParent == null ? 0 : textParent.gameObject.GetInstanceID();
                    uniqueTextParents.Add(parentId);
                    AddCount(
                        materialPerTextParent,
                        parentId.ToString(CultureInfo.InvariantCulture) + "|" + gameObject.name);
                }

                float elapsed = now - _startedAt;
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                StringBuilder output = new StringBuilder();
                foreach (KeyValuePair<string, int> pair in currentParents
                    .OrderByDescending(value => value.Value))
                {
                    int previous = 0;
                    if (_previousFallbackParents != null)
                    {
                        _previousFallbackParents.TryGetValue(pair.Key, out previous);
                    }
                    int delta = pair.Value - previous;
                    if (_previousFallbackParents != null && delta == 0)
                    {
                        continue;
                    }

                    output.Append(_sessionId).Append(',')
                        .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
                        .Append(elapsed.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                        .Append(Csv(scene)).Append(',')
                        .Append(total).Append(',').Append(active).Append(',').Append(total - active).Append(',')
                        .Append(Csv(pair.Key)).Append(',').Append(previous).Append(',')
                        .Append(pair.Value).Append(',').Append(delta).AppendLine();
                }

                if (output.Length > 0)
                {
                    File.AppendAllText(_uiProbePath, output.ToString(), Encoding.UTF8);
                }
                int maxSameMaterial = materialPerTextParent.Count == 0
                    ? 0
                    : materialPerTextParent.Values.Max();
                int duplicateParents = materialPerTextParent
                    .Where(pair => pair.Value > 1)
                    .Select(pair => pair.Key.Split('|')[0])
                    .Distinct()
                    .Count();
                string summary = string.Join(",", new[]
                {
                    _sessionId,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    elapsed.ToString("0.0", CultureInfo.InvariantCulture),
                    Csv(scene),
                    total.ToString(CultureInfo.InvariantCulture),
                    active.ToString(CultureInfo.InvariantCulture),
                    (total - active).ToString(CultureInfo.InvariantCulture),
                    uniqueTextParents.Count.ToString(CultureInfo.InvariantCulture),
                    maxSameMaterial.ToString(CultureInfo.InvariantCulture),
                    duplicateParents.ToString(CultureInfo.InvariantCulture)
                });
                File.AppendAllText(_uiSummaryPath, summary + Environment.NewLine, Encoding.UTF8);
                _previousFallbackParents = currentParents;
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRMemory] Fallback UI probe failed: " + ex);
            }
        }

        private static string GetParentPath(Transform transform)
        {
            var names = new List<string>();
            Transform current = transform == null ? null : transform.parent;
            for (int depth = 0; current != null && depth < 7; depth++, current = current.parent)
            {
                names.Add(current.name);
            }
            names.Reverse();
            return names.Count == 0 ? "<no-parent>" : string.Join("/", names.ToArray());
        }

        private void WriteSample(float now, bool deepSample)
        {
            try
            {
                float elapsed = now - _startedAt;
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                NativeProcessMemory processMemory = ReadNativeProcessMemory();
                ResourceSnapshot resources = deepSample
                    ? CaptureResources(elapsed, scene)
                    : ResourceSnapshot.Empty;
                float averageFps = _frameTimeTotal > 0f
                    ? _frameCount / _frameTimeTotal
                    : 0f;
                int currentGc0 = GC.CollectionCount(0);
                int currentGc1 = GC.CollectionCount(1);
                int currentGc2 = GC.CollectionCount(2);

                string line = string.Join(",", new[]
                {
                    _sessionId,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    elapsed.ToString("0.0", CultureInfo.InvariantCulture),
                    Csv(scene),
                    averageFps.ToString("0.00", CultureInfo.InvariantCulture),
                    (_worstFrameSeconds * 1000f).ToString("0.00", CultureInfo.InvariantCulture),
                    _framesOver50Ms.ToString(CultureInfo.InvariantCulture),
                    _framesOver100Ms.ToString(CultureInfo.InvariantCulture),
                    _framesOver250Ms.ToString(CultureInfo.InvariantCulture),
                    (currentGc0 - _lastGc0).ToString(CultureInfo.InvariantCulture),
                    (currentGc1 - _lastGc1).ToString(CultureInfo.InvariantCulture),
                    (currentGc2 - _lastGc2).ToString(CultureInfo.InvariantCulture),
                    Mb(processMemory.WorkingSetBytes),
                    Mb(processMemory.PrivateBytes),
                    Mb(GC.GetTotalMemory(false)),
                    Mb(UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()),
                    Mb(UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong()),
                    Mb(UnityEngine.Profiling.Profiler.GetTotalUnusedReservedMemoryLong()),
                    Mb(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()),
                    Mb(UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong()),
                    Mb(UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()),
                    resources.TextureCount,
                    resources.TextureMb,
                    resources.RenderTextureCount,
                    resources.RenderTextureMb,
                    resources.AudioCount,
                    resources.AudioMb,
                    resources.GameObjectCount
                });

                File.AppendAllText(_outputPath, line + Environment.NewLine, Encoding.UTF8);
                _lastGc0 = currentGc0;
                _lastGc1 = currentGc1;
                _lastGc2 = currentGc2;
                Debug.Log(
                    "[LoRMemory] t=" + elapsed.ToString("0", CultureInfo.InvariantCulture) +
                    "s fps=" + averageFps.ToString("0.0", CultureInfo.InvariantCulture) +
                    " worst=" + (_worstFrameSeconds * 1000f).ToString("0", CultureInfo.InvariantCulture) +
                    "ms working=" + Mb(processMemory.WorkingSetBytes) +
                    "MB unity=" + Mb(UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()) +
                    "MB deep=" + deepSample);
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRMemory] Sample failed: " + ex);
            }
        }

        private ResourceSnapshot CaptureResources(float elapsed, string scene)
        {
            Object[] textures = Resources.FindObjectsOfTypeAll(typeof(Texture2D));
            Object[] renderTextures = Resources.FindObjectsOfTypeAll(typeof(RenderTexture));
            Object[] audioClips = Resources.FindObjectsOfTypeAll(typeof(AudioClip));
            Object[] gameObjects = Resources.FindObjectsOfTypeAll(typeof(GameObject));
            Dictionary<string, int> currentObjectNames = CountNames(gameObjects);

            if (_previousObjectNames != null)
            {
                WriteGrowthRows(
                    "GameObject",
                    _previousObjectNames,
                    currentObjectNames,
                    elapsed,
                    scene);

                int previousTotal = _previousObjectNames.Values.Sum();
                int currentTotal = currentObjectNames.Values.Sum();
                if (currentTotal - previousTotal >= ComponentGrowthThreshold)
                {
                    Dictionary<string, int> currentComponents = CountComponentTypes();
                    if (_previousComponentTypes != null)
                    {
                        WriteGrowthRows(
                            "Component",
                            _previousComponentTypes,
                            currentComponents,
                            elapsed,
                            scene);
                    }
                    _previousComponentTypes = currentComponents;
                }
            }
            else
            {
                _previousComponentTypes = CountComponentTypes();
            }

            _previousObjectNames = currentObjectNames;

            return new ResourceSnapshot(
                textures.Length,
                SumRuntimeMemory(textures),
                renderTextures.Length,
                SumRuntimeMemory(renderTextures),
                audioClips.Length,
                SumRuntimeMemory(audioClips),
                gameObjects.Length);
        }

        private static Dictionary<string, int> CountNames(Object[] gameObjects)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Object item in gameObjects)
            {
                try
                {
                    AddCount(result, item == null ? "<null>" : item.name);
                }
                catch (MissingReferenceException)
                {
                    AddCount(result, "<destroyed>");
                }
            }
            return result;
        }

        private static Dictionary<string, int> CountComponentTypes()
        {
            Object[] components = Resources.FindObjectsOfTypeAll(typeof(Component));
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Object item in components)
            {
                if (item != null)
                {
                    AddCount(result, item.GetType().FullName);
                }
            }
            return result;
        }

        private void WriteGrowthRows(
            string kind,
            Dictionary<string, int> previous,
            Dictionary<string, int> current,
            float elapsed,
            string scene)
        {
            var growth = new List<GrowthItem>();
            foreach (KeyValuePair<string, int> pair in current)
            {
                int previousValue;
                previous.TryGetValue(pair.Key, out previousValue);
                int delta = pair.Value - previousValue;
                if (delta > 0)
                {
                    growth.Add(new GrowthItem(pair.Key, previousValue, pair.Value, delta));
                }
            }

            StringBuilder output = new StringBuilder();
            foreach (GrowthItem item in growth
                .OrderByDescending(value => value.Delta)
                .Take(GrowthRowsPerSnapshot))
            {
                output.Append(_sessionId).Append(',')
                    .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
                    .Append(elapsed.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                    .Append(Csv(scene)).Append(',')
                    .Append(kind).Append(',')
                    .Append(Csv(item.Name)).Append(',')
                    .Append(item.Previous.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(item.Current.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(item.Delta.ToString(CultureInfo.InvariantCulture))
                    .AppendLine();
            }

            if (output.Length > 0)
            {
                File.AppendAllText(_growthPath, output.ToString(), Encoding.UTF8);
            }
        }

        private static void AddCount(Dictionary<string, int> values, string key)
        {
            int count;
            values.TryGetValue(key ?? "<unnamed>", out count);
            values[key ?? "<unnamed>"] = count + 1;
        }

        private static long SumRuntimeMemory(Object[] objects)
        {
            long total = 0;
            foreach (Object item in objects)
            {
                if (item != null)
                {
                    total += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(item);
                }
            }
            return total;
        }

        private static void EnsureHeader(string path, string header)
        {
            if (!File.Exists(path))
            {
                File.AppendAllText(path, header + Environment.NewLine, Encoding.UTF8);
            }
        }

        private static NativeProcessMemory ReadNativeProcessMemory()
        {
            try
            {
                Process process = Process.GetCurrentProcess();
                var counters = new ProcessMemoryCountersEx();
                counters.Size = (uint)Marshal.SizeOf(typeof(ProcessMemoryCountersEx));
                if (GetProcessMemoryInfo(process.Handle, out counters, counters.Size))
                {
                    return new NativeProcessMemory(
                        counters.WorkingSetSize.ToUInt64(),
                        counters.PrivateUsage.ToUInt64());
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRMemory] Native process memory query failed: " + ex.Message);
            }
            return new NativeProcessMemory(0, 0);
        }

        private static string Mb(ulong bytes)
        {
            return (bytes / 1048576d).ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string Mb(long bytes)
        {
            return Mb(bytes < 0 ? 0UL : (ulong)bytes);
        }

        private static string Csv(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
        }

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetProcessMemoryInfo(
            IntPtr process,
            out ProcessMemoryCountersEx counters,
            uint size);

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessMemoryCountersEx
        {
            internal uint Size;
            internal uint PageFaultCount;
            internal UIntPtr PeakWorkingSetSize;
            internal UIntPtr WorkingSetSize;
            internal UIntPtr QuotaPeakPagedPoolUsage;
            internal UIntPtr QuotaPagedPoolUsage;
            internal UIntPtr QuotaPeakNonPagedPoolUsage;
            internal UIntPtr QuotaNonPagedPoolUsage;
            internal UIntPtr PagefileUsage;
            internal UIntPtr PeakPagefileUsage;
            internal UIntPtr PrivateUsage;
        }

        private struct NativeProcessMemory
        {
            internal readonly ulong WorkingSetBytes;
            internal readonly ulong PrivateBytes;

            internal NativeProcessMemory(ulong workingSetBytes, ulong privateBytes)
            {
                WorkingSetBytes = workingSetBytes;
                PrivateBytes = privateBytes;
            }
        }

        private sealed class GrowthItem
        {
            internal readonly string Name;
            internal readonly int Previous;
            internal readonly int Current;
            internal readonly int Delta;

            internal GrowthItem(string name, int previous, int current, int delta)
            {
                Name = name;
                Previous = previous;
                Current = current;
                Delta = delta;
            }
        }

        private sealed class ResourceSnapshot
        {
            internal static readonly ResourceSnapshot Empty = new ResourceSnapshot();
            internal readonly string TextureCount;
            internal readonly string TextureMb;
            internal readonly string RenderTextureCount;
            internal readonly string RenderTextureMb;
            internal readonly string AudioCount;
            internal readonly string AudioMb;
            internal readonly string GameObjectCount;

            private ResourceSnapshot()
            {
                TextureCount = string.Empty;
                TextureMb = string.Empty;
                RenderTextureCount = string.Empty;
                RenderTextureMb = string.Empty;
                AudioCount = string.Empty;
                AudioMb = string.Empty;
                GameObjectCount = string.Empty;
            }

            internal ResourceSnapshot(
                int textureCount,
                long textureBytes,
                int renderTextureCount,
                long renderTextureBytes,
                int audioCount,
                long audioBytes,
                int gameObjectCount)
            {
                TextureCount = textureCount.ToString(CultureInfo.InvariantCulture);
                TextureMb = Mb(textureBytes);
                RenderTextureCount = renderTextureCount.ToString(CultureInfo.InvariantCulture);
                RenderTextureMb = Mb(renderTextureBytes);
                AudioCount = audioCount.ToString(CultureInfo.InvariantCulture);
                AudioMb = Mb(audioBytes);
                GameObjectCount = gameObjectCount.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    internal static class FontCompatibility
    {
        private const string FullChineseFontName = "NotoSansCJKsc-Regular SDF";
        private static TMP_FontAsset _fullChineseFont;
        private static bool _logged;

        internal static bool TryApplyGlobalChineseFallback()
        {
            if (!string.Equals(
                TextDataModel.CurrentLanguage,
                "cn",
                StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (_fullChineseFont == null)
            {
                Object[] fonts = Resources.FindObjectsOfTypeAll(typeof(TMP_FontAsset));
                _fullChineseFont = fonts
                    .OfType<TMP_FontAsset>()
                    .Where(font => string.Equals(font.name, FullChineseFontName, StringComparison.Ordinal))
                    .OrderByDescending(font => font.characterTable == null ? 0 : font.characterTable.Count)
                    .FirstOrDefault();
            }

            if (_fullChineseFont == null)
            {
                return false;
            }

            IList<TMP_FontAsset> fallbacks = TMP_Settings.fallbackFontAssets;
            if (fallbacks == null)
            {
                return false;
            }
            if (!fallbacks.Contains(_fullChineseFont))
            {
                fallbacks.Add(_fullChineseFont);
            }

            if (!_logged)
            {
                _logged = true;
                Debug.Log(
                    "[LoRFont] Added global CN fallback: " + _fullChineseFont.name +
                    " chars=" + (_fullChineseFont.characterTable == null
                        ? 0
                        : _fullChineseFont.characterTable.Count));
            }
            return true;
        }

    }

    internal static class StoryTimingPatch
    {
        private const float ExtraVoiceDelay = 0.4f;
        // The original coroutine already adds 0.5 seconds. Adding 0.4 to its
        // argument reproduces the old modified total of audio length + 0.9.
        private static void AudioClipOverPrefix(ref float __0)
        {
            __0 += ExtraVoiceDelay;
        }
    }

    internal static class DialogueLayoutPatch
    {
        private static void Prefix(StoryScene.StoryManager __instance, ref WorkParser.Dialog __0)
        {
            __0=StoryVersionMap.Resolve(__0);
            var binding=StoryTextPresentation.Bind(__instance.txtCurDialog);
            if(binding!=null)binding.Begin(__0);
        }
    }

    internal static class StoryLoadPatch
    {
        private static void Prefix(bool __0)
        {
            StoryVersionMap.IndexCurrent();
            if (__0) StoryOverrideLoader.Discard(); // LoadStory(false) is a native no-op.
        }
        private static void Postfix(bool __0)
        {
            if (__0)
            {
                StoryOverrideLoader.ApplyAll();
                StoryVersionMap.IndexCurrent();
            }
        }
    }

    internal static class StoryOverrideLoader
    {
        private const string PackageId = "codex.lor_text_override_test@origin";
        private static readonly DictionaryOverlay<int, WorkParser.ScenarioRoot> Chapters =
            new DictionaryOverlay<int, WorkParser.ScenarioRoot>();
        internal static void Discard() { Chapters.Discard(); }

        internal static void ApplyAll()
        {
            if (StorySerializer.chapters == null) return;
            Chapters.Restore(StorySerializer.chapters);
            // References live only for this operation, shared by official/translated
            // repairs; no additional permanent chapter cache.
            var references = new StoryPresentationMetadata.ReferenceChapters();
            StoryPresentationMetadata.NormalizeCurrent(references);
            if (!ModSettings.EffectiveModTranslation)
            {
                Debug.Log("[LoRTextOverride] Mod translation story layer disabled.");
                return;
            }
            string locale = TextDataModel.CurrentLanguage;
            string translationLocale = LocalizationLayers.NormalizeTranslationLocale(locale);
            string localeDirectory = Path.Combine(
                ModPaths.Root,
                "Translations",
                "Story",
                translationLocale);

            if (!Directory.Exists(localeDirectory))
            {
                Debug.Log("[LoRTextOverride] No story directory for locale: " + localeDirectory);
                return;
            }

            int loadedCount = 0;
            string chapterPrefix = translationLocale == "cn" ? "CN_Chapter" : "TRCN_Chapter";
            var loadedChapters = new HashSet<int>();
            foreach (string path in TranslationFiles.Enumerate(localeDirectory, chapterPrefix))
            {
                try
                {
                    WorkParser.ScenarioRoot scenario =
                        TranslationFiles.Deserialize<WorkParser.ScenarioRoot>(path, "ScenarioRoot");

                    if (scenario == null || scenario.chapter == null)
                    {
                        throw new InvalidDataException("Scenario or Chapter is missing.");
                    }

                    if (!loadedChapters.Add(scenario.chapter.ID))
                        throw new InvalidDataException("Duplicate chapter ID " + scenario.chapter.ID);
                    StoryPresentationMetadata.Normalize(scenario, true, references);
                    Chapters.Merge(StorySerializer.chapters, new Dictionary<int, WorkParser.ScenarioRoot> { { scenario.chapter.ID, scenario } });
                    loadedCount++;
                    Debug.Log(
                        "[LoRTextOverride] Replaced story chapter " +
                        scenario.chapter.ID + " from " + path);
                }
                catch (Exception ex)
                {
                    Debug.LogError(
                        "[LoRTextOverride] Failed to load story file " + path + ": " + ex);
                }
            }

            Debug.Log("[LoRTextOverride] Story replacement files loaded: " + loadedCount);
        }

    }
}
