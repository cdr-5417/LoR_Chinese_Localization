using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using Debug = UnityEngine.Debug;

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
            Run("battle dialogue trigger fixes", () => BattleDialogueTriggerFixes.Install(harmony));
            Run("voice timing", () => harmony.Patch(
                AccessTools.Method(typeof(StoryScene.StoryManager), "AudioClipOver", new[] { typeof(float) }),
                prefix: new HarmonyMethod(typeof(StoryTimingPatch), "AudioClipOverPrefix")));
            if (ModSettings.Data.DiagnosticsEnabled)
            {
                Run("UI profiler", () => UiOperationProfiler.Install(harmony));
                Run("TMP diagnostics", TmpMaterialCacheDiagnostics.Start);
            }
            Run("text layers", LocalizationLayers.ApplyInitialLayers);
            Run("story layer", () =>
            {
                if (StorySerializer.chapters != null && StorySerializer.chapters.Count > 0)
                {
                    StoryOverrideLoader.ApplyAll();
                    StoryVersionMap.IndexCurrent();
                }
            });
            Debug.Log("[LoRTextOverride] Initialized " + ReadPackageIdentity() +
                "; build=" + typeof(Initializer).Module.ModuleVersionId.ToString("N").Substring(0, 12) +
                "; diagnostics=" + ModSettings.Data.DiagnosticsEnabled);
        }

        private static string ReadPackageIdentity()
        {
            try
            {
                var manifest = TranslationFiles.Read(Path.Combine(ModPaths.Root, "StageModInfo.xml"), "NormalInvitation");
                var version = manifest.SelectSingleNode("/NormalInvitation/Version");
                var id = manifest.SelectSingleNode("/NormalInvitation/Workshop/ID");
                return (id == null ? "mod ID unknown" : id.InnerText) + " v" +
                    (version == null ? "unknown" : version.InnerText);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[LoRTextOverride] Package version unavailable: " + ex.Message);
                return "unversioned package";
            }
        }

        private static void Run(string feature, Action install)
        {
            try { install(); }
            catch (Exception ex) { Debug.LogError("[LoRTextOverride] Failed " + feature + ": " + ex); }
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
            __0 = StoryVersionMap.Resolve(__0);
            var binding = StoryTextPresentation.Bind(__instance.txtCurDialog);
            if (binding != null) binding.Begin(__0);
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
                        throw new InvalidDataException("Scenario or Chapter is missing.");

                    if (!loadedChapters.Add(scenario.chapter.ID))
                        throw new InvalidDataException("Duplicate chapter ID " + scenario.chapter.ID);
                    StoryPresentationMetadata.Normalize(scenario, true, references);
                    Chapters.Merge(StorySerializer.chapters,
                        new Dictionary<int, WorkParser.ScenarioRoot> { { scenario.chapter.ID, scenario } });
                    loadedCount++;
                    Debug.Log("[LoRTextOverride] Replaced story chapter " +
                        scenario.chapter.ID + " from " + path);
                }
                catch (Exception ex)
                {
                    Debug.LogError("[LoRTextOverride] Failed to load story file " + path + ": " + ex);
                }
            }

            Debug.Log("[LoRTextOverride] Story replacement files loaded: " + loadedCount);
        }
    }
}
