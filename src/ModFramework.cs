using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Serialization;
using System.Xml;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using TMPro;

namespace LorTextOverrideTest
{
    [Serializable]
    public sealed class ModSettingsData
    {
        public bool ModTranslationEnabled = true;
        public bool SkillTranslationEnabled = true;
        public bool SavedCnModTranslationEnabled = true;
        public bool SavedCnSkillTranslationEnabled = true;
        public bool CardEnlargementEnabled = true;
        public bool DiagnosticsEnabled = false;
    }

    internal static class ModSettings
    {
        private static ModSettingsData _data = new ModSettingsData();
        private static string _path;
        private static bool _saveBlocked;

        internal static ModSettingsData Data { get { return _data; } }

        internal static bool IsChinese
        {
            get
            {
                return LoRTextSupport.ChineseLocale.IsCurrent;
            }
        }

        internal static bool EffectiveModTranslation
        {
            get { return IsChinese && _data.ModTranslationEnabled; }
        }

        internal static bool EffectiveSkillTranslation
        {
            get { return EffectiveModTranslation && _data.SkillTranslationEnabled; }
        }

        internal static void Load()
        {
            string directory = Path.Combine(
                Application.persistentDataPath,
                "ModConfigs",
                "LoRTextOverride");
            _path = Path.Combine(directory, "settings.xml");
            _saveBlocked = false;

            try
            {
                Directory.CreateDirectory(directory);
                if (File.Exists(_path))
                {
                    var serializer = new XmlSerializer(typeof(ModSettingsData));
                    using (var reader = new StreamReader(_path, Encoding.UTF8, true))
                    {
                        _data = (ModSettingsData)serializer.Deserialize(reader);
                        if (_data == null) throw new InvalidOperationException("Empty settings.");
                    }
                }
                else
                {
                    Save();
                }
                // The master switch gates the effective value, not the saved child preference.
                _data.SkillTranslationEnabled = _data.ModTranslationEnabled && _data.SavedCnSkillTranslationEnabled;
            }
            catch (Exception ex)
            {
                _data = new ModSettingsData();
                // Never overwrite a file we could not read. Only malformed XML is recoverable here.
                _saveBlocked = true;
                Debug.LogError("[LoRSettings] Failed to load settings; using defaults: " + ex);
                if (!(ex is InvalidOperationException) || ex.InnerException is IOException ||
                    ex.InnerException is UnauthorizedAccessException) return;
                try
                {
                    string backup = _path + ".corrupt-" + Guid.NewGuid().ToString("N") + ".bak";
                    File.Copy(_path, backup, false);
                    Debug.LogWarning("[LoRSettings] Preserved damaged settings at " + backup);
                    _saveBlocked = false;
                    Save();
                }
                catch (Exception backupError)
                {
                    Debug.LogError("[LoRSettings] Backup failed; saving disabled: " + backupError);
                }
            }
        }

        internal static void SetModTranslation(bool enabled)
        {
            _data.ModTranslationEnabled = enabled;
            _data.SkillTranslationEnabled = enabled && _data.SavedCnSkillTranslationEnabled;
            // These controls always edit the Chinese preference, including
            // when Chinese has been selected but not applied yet.
            _data.SavedCnModTranslationEnabled = enabled;
            Save();
        }

        internal static void SetSkillTranslation(bool enabled)
        {
            if (!_data.ModTranslationEnabled) return;
            _data.SkillTranslationEnabled = enabled;
            _data.SavedCnSkillTranslationEnabled = enabled;
            Save();
        }

        internal static void SetCardEnlargement(bool enabled)
        {
            _data.CardEnlargementEnabled = enabled;
            Save();
        }

        internal static void OnLanguageChanged()
        {
            if (IsChinese)
            {
                _data.ModTranslationEnabled = _data.SavedCnModTranslationEnabled;
                _data.SkillTranslationEnabled = _data.ModTranslationEnabled && _data.SavedCnSkillTranslationEnabled;
            }
            Save();
        }

        private static void Save()
        {
            if (_saveBlocked || string.IsNullOrEmpty(_path)) return;
            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var serializer = new XmlSerializer(typeof(ModSettingsData));
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    serializer.Serialize(writer, _data);
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRSettings] Failed to save settings: " + ex);
                try { File.Delete(temp); }
                catch (Exception cleanup) { Debug.LogWarning("[LoRSettings] " + cleanup.Message); }
            }
        }
    }

    internal static class LocalizationLayers
    {
        private static bool _reloading;

        internal static bool IsBattleActive
        {
            get
            {
                try
                {
                    StageController controller = Singleton<StageController>.Instance;
                    BattleManagerUI ui = SingletonBehavior<BattleManagerUI>.Instance;
                    return controller != null && controller.State == StageController.StageState.Battle &&
                        ui != null && ui.isActiveAndEnabled && ui.gameObject.activeInHierarchy;
                }
                catch
                {
                    return false;
                }
            }
        }

        internal static void Install(Harmony harmony)
        {
            SettingTextTemplateCache.InstallReadback(harmony);
            harmony.Patch(AccessTools.Method(typeof(TextDataModel), "InitTextData",
                new[] { typeof(string) }), prefix: new HarmonyMethod(
                    typeof(LocalizationLayers), "BeforeLanguageLoad") { priority = Priority.First },
                postfix: new HarmonyMethod(
                    typeof(LocalizationLayers), "LanguageLoaded") { priority = Priority.Last });
        }

        private static readonly DictionaryOverlay<string, string> UiOverlay = new DictionaryOverlay<string, string>();
        private static readonly DictionaryOverlay<int, LOR_XML.BookDesc> BookOverlay = new DictionaryOverlay<int, LOR_XML.BookDesc>();
        private static readonly DictionaryOverlay<int, string> BirdOverlay = new DictionaryOverlay<int, string>();
        private static readonly DictionaryOverlay<int, string> NightOverlay = new DictionaryOverlay<int, string>();
        private static readonly DictionaryOverlay<int, string> OpeningOverlay = new DictionaryOverlay<int, string>();
        private static readonly DictionaryOverlay<int, string> EndingOverlay = new DictionaryOverlay<int, string>();

        // Actual language changes rebuild native tables. Restore our own overlays first
        // so the pre-reload snapshot preserves third-party mod entries cleanly without
        // leaking our previous-language overrides across language switches.
        private static void BeforeLanguageLoad()
        {
            RestoreOverlaysBeforeLanguageLoad();
            LanguageSwitchModPreservation.Capture();
            SettingTextTemplateCache.Reset();
            DeferredLayerRefresh.ClearPendingBattle();
            UiOverlay.Discard(); BookOverlay.Discard();
            BirdOverlay.Discard(); NightOverlay.Discard(); OpeningOverlay.Discard(); EndingOverlay.Discard();
            CardOverlay.Discard(); AbilityOverlay.Discard();
            ExtendedTranslations.Discard();
        }

        private static void RestoreOverlaysBeforeLanguageLoad()
        {
            TryRestore(() => { if (TextDataModel.textDic != null) UiOverlay.Restore(TextDataModel.textDic); });
            TryRestore(() => BookOverlay.Restore(Table<int, LOR_XML.BookDesc>(Singleton<BookDescXmlList>.Instance, "_dictionaryOrigin")));
            TryRestore(() => BirdOverlay.Restore(Table<int, string>(Singleton<BossBirdTextXmlList>.Instance, "_dictionary")));
            TryRestore(() => NightOverlay.Restore(Table<int, string>(Singleton<WhiteNightTextXmlList>.Instance, "_dictionary")));
            TryRestore(() => OpeningOverlay.Restore(Table<int, string>(Singleton<Opening.OpeningLyricsXmlList>.Instance, "_dictionary")));
            TryRestore(() => EndingOverlay.Restore(Table<int, string>(Singleton<Ending.EndingLyricsXmlList>.Instance, "_dictionary")));
            TryRestore(() => CardOverlay.Restore(Table<LorId, LOR_XML.BattleCardDesc>(Singleton<BattleCardDescXmlList>.Instance, "_dictionary")));
            TryRestore(() => AbilityOverlay.Restore(Table<string, LOR_XML.BattleCardAbilityDesc>(Singleton<BattleCardAbilityDescXmlList>.Instance, "_dictionary")));
            TryRestore(ExtendedTranslations.RestoreText);
            TryRestore(ExtendedTranslations.RestoreSkills);
        }

        private static void TryRestore(Action restore)
        {
            try { restore(); }
            catch (Exception) { }
        }

        private static void LanguageLoaded()
        {
            if (_reloading) return;
            LanguageSwitchModPreservation.RestoreMissing();
            ModSettings.OnLanguageChanged();
            ApplyInitialLayers();
            DeferredLayerRefresh.Schedule();
        }

        internal static void ReloadAllTextLayers()
        {
            if (_reloading || !ModSettings.IsChinese) return;
            _reloading = true;
            try
            {
                StoryVersionMap.IndexCurrent();
                // Toggle only our overlays: native reinitialization drops third-party
                // text registered at startup. Leave every skill table untouched in battle.
                bool battle = IsBattleActive;
                ApplyCoreLayer(true);
                ApplyExtendedLayer();
                ApplySpecialLayer();
                if (!battle) ApplySkillLayer();
                else DeferredLayerRefresh.AfterBattle();
                StoryOverrideLoader.ApplyAll();
                StoryVersionMap.IndexCurrent();
                DeferredLayerRefresh.Schedule();
                Debug.Log("[LoRLayers] All text layers reloaded: mod=" +
                    ModSettings.EffectiveModTranslation + ", skills=" +
                    ModSettings.EffectiveSkillTranslation);
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRLayers] Failed to reload all text layers: " + ex);
            }
            finally
            {
                _reloading = false;
            }
        }

        internal static void RefreshVisibleUiTexts()
        {
            UnityEngine.Object[] objects = Resources.FindObjectsOfTypeAll(typeof(UI.UITextDataLoader));
            int refreshed = 0;
            foreach (UnityEngine.Object item in objects)
            {
                UI.UITextDataLoader loader = item as UI.UITextDataLoader;
                if (loader != null && loader.gameObject.scene.IsValid() && loader.gameObject.activeInHierarchy)
                {
                    try
                    {
                        loader.SetText();
                        refreshed++;
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError("[LoRLayers] UI text refresh failed for " + loader.name + ": " + ex.Message);
                    }
                }
            }
            Debug.Log("[LoRLayers] Refreshed scene UI text components: " + refreshed);
            LocalizedViewRefresh.Refresh();
        }

        internal static void RefreshVisibleCards()
        {
            if (IsBattleActive) return;
            CompactPassiveText.RefreshVisible();
            int listsRefreshed = 0;
            foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(typeof(UI.UIInvenCardListScroll)))
            {
                UI.UIInvenCardListScroll list = item as UI.UIInvenCardListScroll;
                if (list == null || !list.gameObject.scene.IsValid() || !list.gameObject.activeInHierarchy)
                    continue;
                try
                {
                    list.RefreshCardSlotsByInven();
                    listsRefreshed++;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[LoRLayers] Inventory card list refresh failed: " + ex.Message);
                }
            }
            foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(typeof(UI.UIOriginCardList)))
            {
                UI.UIOriginCardList list = item as UI.UIOriginCardList;
                if (list == null || !list.gameObject.scene.IsValid() || !list.gameObject.activeInHierarchy)
                    continue;
                try
                {
                    MethodInfo update = AccessTools.Method(typeof(UI.UIOriginCardList), "UpdateCardViewList");
                    if (update != null) update.Invoke(list, null);
                    listsRefreshed++;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[LoRLayers] Origin card list refresh failed: " + ex.Message);
                }
            }
            UnityEngine.Object[] objects = Resources.FindObjectsOfTypeAll(typeof(BattleDiceCardUI));
            int refreshed = 0;
            foreach (UnityEngine.Object item in objects)
            {
                BattleDiceCardUI card = item as BattleDiceCardUI;
                if (card == null || !card.gameObject.scene.IsValid() || !card.gameObject.activeInHierarchy || card.CardModel == null) continue;
                try
                {
                    card.SetCard(card.CardModel, new BattleDiceCardUI.Option[0]);
                    refreshed++;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[LoRLayers] Card UI refresh failed: " + ex.Message);
                }
            }
            Debug.Log("[LoRLayers] Refreshed card lists=" + listsRefreshed +
                ", visible cards=" + refreshed);
            Canvas.ForceUpdateCanvases();
        }

        internal static void ReloadStoryLayer()
        {
            try
            {
                StoryVersionMap.IndexCurrent();
                StoryOverrideLoader.ApplyAll();
                StoryVersionMap.IndexCurrent();
                Debug.Log("[LoRLayers] Story layer reloaded; enabled=" +
                    ModSettings.EffectiveModTranslation);
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRLayers] Failed to reload story layer: " + ex);
            }
        }

        internal static void ApplyInitialLayers()
        {
            ApplyCoreLayer(false);
            ApplyExtendedLayer();
            ApplySpecialLayer();
            ApplySkillLayer();
        }

        private static readonly DictionaryOverlay<LorId, LOR_XML.BattleCardDesc> CardOverlay =
            new DictionaryOverlay<LorId, LOR_XML.BattleCardDesc>();
        private static readonly DictionaryOverlay<string, LOR_XML.BattleCardAbilityDesc> AbilityOverlay =
            new DictionaryOverlay<string, LOR_XML.BattleCardAbilityDesc>();

        internal static Dictionary<TKey, TValue> Table<TKey, TValue>(object owner, string field)
        {
            FieldInfo info = AccessTools.Field(owner.GetType(), field);
            var value = info == null ? null : info.GetValue(owner) as Dictionary<TKey, TValue>;
            if (value == null) throw new MissingFieldException(owner.GetType().FullName, field);
            return value;
        }

        internal static void ReloadSkillLayer()
        {
            if (_reloading || !ModSettings.IsChinese || IsBattleActive) return;
            _reloading = true;
            try
            {
                ApplySkillLayer();
                DeferredLayerRefresh.ScheduleCards();
            }
            finally { _reloading = false; }
        }

        private static void ApplySkillLayer()
        {
            try
            {
                string locale = NormalizeTranslationLocale(TextDataModel.CurrentLanguage);
                ApplySkillTables(ModPaths.Root, locale, ModSettings.EffectiveSkillTranslation,
                    message => Debug.LogWarning("[LoRLayers] " + message));
            }
            catch (Exception ex) { Debug.LogError("[LoRLayers] Skill layer failed: " + ex); }
        }

        internal static void ApplySkillTables(string modRoot, string locale, bool enabled, Action<string> report)
        {
            var cards = Table<LorId, LOR_XML.BattleCardDesc>(
                Singleton<BattleCardDescXmlList>.Instance, "_dictionary");
            var abilities = Table<string, LOR_XML.BattleCardAbilityDesc>(
                Singleton<BattleCardAbilityDescXmlList>.Instance, "_dictionary");
            CardOverlay.Restore(cards);
            AbilityOverlay.Restore(abilities);
            ExtendedTranslations.RestoreSkills();
            ModCompatibility.ClearDescriptionCaches();
            Table<string, List<string>>(Singleton<BattleCardAbilityDescXmlList>.Instance,
                "_dictionaryKeywordCache").Clear();
            if (!enabled) return;
            string prefix = locale == "cn" ? "CN_" : "TRCN_";
            string directory = Path.Combine(modRoot, "Translations", "Skills", locale);
            var translatedCards = new Dictionary<LorId, LOR_XML.BattleCardDesc>();
            foreach (string path in TranslationFiles.Enumerate(Path.Combine(directory, "BattleCards"), prefix))
            {
                try
                {
                    var root = TranslationFiles.Deserialize<LOR_XML.BattleCardDescRoot>(path, "BattleCardDescRoot");
                    var rows = root.cardDescList.ToDictionary(row => new LorId(row.cardID));
                    foreach (var pair in rows)
                    {
                        if (translatedCards.ContainsKey(pair.Key))
                        {
                            report("Duplicate card ID: " + pair.Key + " in " + path);
                            continue;
                        }
                        translatedCards.Add(pair.Key, pair.Value);
                    }
                }
                catch (Exception ex) { report("Skipped " + path + ": " + ex.Message); }
            }
            var translatedAbilities = TranslationFiles.LoadAbilities(
                Path.Combine(directory, "BattleCardAbilities"), prefix, report);
            CardOverlay.Apply(cards, translatedCards);
            AbilityOverlay.Apply(abilities, translatedAbilities);
            string extended = Path.Combine(modRoot, "Translations", "Extended", locale);
            foreach (ExtendedLayerSpec spec in SkillExtendedLayerSpecs)
                foreach (string path in TranslationFiles.Enumerate(Path.Combine(extended, spec.DirectoryName), prefix))
                {
                    try { ExtendedTranslations.Apply(spec.DirectoryName, path, spec.RootName); }
                    catch (Exception ex) { report("Skipped " + path + ": " + ex.Message); }
                }
        }

        private sealed class ExtendedLayerSpec
        {
            internal readonly string DirectoryName;
            internal readonly string RootName;
            internal ExtendedLayerSpec(string directory, string root)
            { DirectoryName = directory; RootName = root; }
        }

        private static readonly ExtendedLayerSpec[] ExtendedLayerSpecs = {
            new ExtendedLayerSpec("BattleDialogues", "BattleDialogRoot"),
            new ExtendedLayerSpec("CharactersName", "CharactersNameRoot"),
            new ExtendedLayerSpec("CreatureName", "CharactersNameRoot"),
            new ExtendedLayerSpec("LibrariansName", "CharactersNameRoot"),
            new ExtendedLayerSpec("StageName", "StageNameRoot")
        };

        private static readonly ExtendedLayerSpec[] SkillExtendedLayerSpecs = {
            new ExtendedLayerSpec("PassiveDesc", "PassiveDescRoot"),
            new ExtendedLayerSpec("GiftTexts", "GiftTextRoot"),
            new ExtendedLayerSpec("BattleEffects", "BattleEffectTextRoot"),
            new ExtendedLayerSpec("AbnormalityCards", "AbnormalityCardsRoot"),
            new ExtendedLayerSpec("AbnormalityAbilities", "AbnormalityAbilityRoot")
        };

        private static void ApplyExtendedLayer()
        {
            ExtendedTranslations.RestoreText();
            if (!ModSettings.EffectiveModTranslation) return;
            string locale = NormalizeTranslationLocale(TextDataModel.CurrentLanguage);
            string prefix = locale == "cn" ? "CN_" : "TRCN_";
            string directory = Path.Combine(ModPaths.Root, "Translations", "Extended", locale);
            foreach (ExtendedLayerSpec spec in ExtendedLayerSpecs)
                foreach (string path in TranslationFiles.Enumerate(Path.Combine(directory, spec.DirectoryName), prefix))
                {
                    try { ExtendedTranslations.Apply(spec.DirectoryName, path, spec.RootName); }
                    catch (Exception ex) { Debug.LogWarning("[LoRLayers] Skipped " + path + ": " + ex.Message); }
                }
        }

        private static void ApplySpecialLayer()
        {
            BirdOverlay.Restore(Table<int, string>(Singleton<BossBirdTextXmlList>.Instance, "_dictionary"));
            NightOverlay.Restore(Table<int, string>(Singleton<WhiteNightTextXmlList>.Instance, "_dictionary"));
            OpeningOverlay.Restore(Table<int, string>(Singleton<Opening.OpeningLyricsXmlList>.Instance, "_dictionary"));
            EndingOverlay.Restore(Table<int, string>(Singleton<Ending.EndingLyricsXmlList>.Instance, "_dictionary"));
            if (!ModSettings.EffectiveModTranslation) return;
            string locale = NormalizeTranslationLocale(TextDataModel.CurrentLanguage);
            string prefix = locale == "cn" ? "CN_" : "TRCN_";
            string directory = Path.Combine(ModPaths.Root, "Translations", "Extended", locale, "Special");
            if (!Directory.Exists(directory)) return;
            int loaded = 0;
            loaded += LoadSpecialFile<LOR_XML.BossBirdTextRoot>(directory, prefix + "Bossbird.txt",
                root => BirdOverlay.Merge(Table<int, string>(Singleton<BossBirdTextXmlList>.Instance, "_dictionary"), root.textList.ToDictionary(x => x.index, x => x.text)));
            loaded += LoadSpecialFile<LOR_XML.WhiteNightTextRoot>(directory, prefix + "WhiteNight.txt",
                root => NightOverlay.Merge(Table<int, string>(Singleton<WhiteNightTextXmlList>.Instance, "_dictionary"), root.textList.ToDictionary(x => x.index, x => x.text)));
            loaded += LoadSpecialFile<LOR_XML.OpeningLyricsRoot>(directory, prefix + "OpeningLyrics.txt",
                root => OpeningOverlay.Merge(Table<int, string>(Singleton<Opening.OpeningLyricsXmlList>.Instance, "_dictionary"), root.lyricsList.ToDictionary(x => x.ID, x => x.lyrics)));
            loaded += LoadSpecialFile<LOR_XML.OpeningLyricsRoot>(directory, prefix + "EndingLyrics.txt",
                root => EndingOverlay.Merge(Table<int, string>(Singleton<Ending.EndingLyricsXmlList>.Instance, "_dictionary"), root.lyricsList.ToDictionary(x => x.ID, x => x.lyrics)));
            Debug.Log("[LoRLayers] Special text layer loaded: files=" + loaded + ", locale=" + locale);
        }

        private static int LoadSpecialFile<T>(string directory, string fileName, Action<T> apply)
        {
            string path = Path.Combine(directory, fileName);
            if (!File.Exists(path)) return 0;
            try
            {
                if (!TranslationFiles.IsActive(fileName, fileName.StartsWith("CN_") ? "CN_" : "TRCN_"))
                    return 0;
                T root = TranslationFiles.Deserialize<T>(path, typeof(T).Name);
                apply(root);
                return 1;
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRLayers] Failed special text file " + fileName + ": " + ex);
                return 0;
            }
        }

        private static void ApplyCoreLayer(bool trackReadback)
        {
            var textDic = TextDataModel.textDic;
            if (textDic == null)
            {
                SettingTextTemplateCache.Reset();
                Debug.LogWarning("[LoRLayers] Core text table not ready; waiting for language initialization.");
                return;
            }
            var affected = new HashSet<string>(StringComparer.Ordinal);
            UiOverlay.CollectOwnedKeys(affected);
            var before = trackReadback
                ? new Dictionary<string, string>(textDic, StringComparer.Ordinal)
                : NativeOptionTextRefresh.CaptureSettings(textDic);
            try { ApplyCoreLayerContents(); }
            finally
            {
                UiOverlay.CollectOwnedKeys(affected);
                SettingTextTemplateCache.InvalidateLoaded(TextDataModel.CurrentLanguage, affected);
                if (trackReadback)
                    SettingTextTemplateCache.TrackChanges(TextDataModel.CurrentLanguage, affected,
                        before, TextDataModel.textDic);
                else
                    SettingTextTemplateCache.ProbeInitial(TextDataModel.CurrentLanguage, affected,
                        before, TextDataModel.textDic);
            }
        }

        private static void ApplyCoreLayerContents()
        {
            UiOverlay.Restore(TextDataModel.textDic);
            BookOverlay.Restore(Table<int, LOR_XML.BookDesc>(Singleton<BookDescXmlList>.Instance, "_dictionaryOrigin"));
            if (!ModSettings.EffectiveModTranslation) return;
            string locale = NormalizeTranslationLocale(TextDataModel.CurrentLanguage);
            string prefix = locale == "cn" ? "CN_" : "TRCN_";
            string directory = Path.Combine(ModPaths.Root, "Translations", "Core", locale);
            foreach (string path in TranslationFiles.Enumerate(directory, prefix))
            {
                try
                {
                    XmlDocument document = TranslationFiles.Read(path, null);
                    if (document.DocumentElement.Name == "localize")
                    {
                        var values = new Dictionary<string, string>();
                        foreach (XmlNode node in document.SelectNodes("/localize/text"))
                        {
                            XmlAttribute id = node.Attributes == null ? null : node.Attributes["id"];
                            if (id == null || string.IsNullOrEmpty(id.Value))
                                throw new InvalidDataException("Missing text ID.");
                            values.Add(id.Value, node.InnerText);
                        }
                        UiOverlay.Merge(TextDataModel.textDic, values);
                    }
                    else if (document.DocumentElement.Name == "BookDescRoot")
                    {
                        var root = TranslationFiles.Deserialize<LOR_XML.BookDescRoot>(path, "BookDescRoot");
                        var values = root.bookDescList.ToDictionary(book => book.bookID);
                        var target = Table<int, LOR_XML.BookDesc>(Singleton<BookDescXmlList>.Instance, "_dictionaryOrigin");
                        BookOverlay.Merge(target, values);
                    }
                    else throw new InvalidDataException("Unsupported Core XML root: " + document.DocumentElement.Name);
                }
                catch (Exception ex) { Debug.LogWarning("[LoRLayers] Skipped " + path + ": " + ex.Message); }
            }
        }

        internal static string NormalizeTranslationLocale(string language)
        {
            return string.Equals(language, "cn", StringComparison.OrdinalIgnoreCase)
                ? "cn"
                : "trcn";
        }

    }

    internal static class StoryVersionMap
    {
        private sealed class DialogKey
        {
            internal readonly string Value;
            internal DialogKey(string value) { Value = value; }
        }
        private static readonly ConditionalWeakTable<WorkParser.Dialog, DialogKey> KnownKeys =
            new ConditionalWeakTable<WorkParser.Dialog, DialogKey>();

        internal static string GetKey(WorkParser.Dialog dialog)
        {
            DialogKey key;
            return dialog != null && KnownKeys.TryGetValue(dialog, out key) ? key.Value : null;
        }
        private static readonly System.Collections.Generic.Dictionary<string, WorkParser.Dialog> CurrentByKey =
            new System.Collections.Generic.Dictionary<string, WorkParser.Dialog>(StringComparer.Ordinal);

        internal static void IndexCurrent()
        {
            CurrentByKey.Clear();
            if (StorySerializer.chapters == null) return;
            foreach (var chapterPair in StorySerializer.chapters)
            {
                WorkParser.ScenarioRoot root = chapterPair.Value;
                if (root == null || root.groups == null) continue;
                for (int groupIndex = 0; groupIndex < root.groups.Count; groupIndex++)
                {
                    WorkParser.Group group = root.groups[groupIndex];
                    if (group == null || group.episodes == null) continue;
                    for (int episodeIndex = 0; episodeIndex < group.episodes.Count; episodeIndex++)
                    {
                        WorkParser.Episode episode = group.episodes[episodeIndex];
                        if (episode == null || episode.places == null) continue;
                        for (int placeIndex = 0; placeIndex < episode.places.Count; placeIndex++)
                        {
                            WorkParser.Place place = episode.places[placeIndex];
                            if (place == null || place.dialogs == null) continue;
                            for (int dialogIndex = 0; dialogIndex < place.dialogs.Count; dialogIndex++)
                            {
                                WorkParser.Dialog dialog = place.dialogs[dialogIndex];
                                if (dialog == null) continue;
                                string key = StoryIdentity.Key(chapterPair.Key, groupIndex, episodeIndex, placeIndex, dialogIndex, dialog.ID);
                                DialogKey previous;
                                if (!KnownKeys.TryGetValue(dialog, out previous))
                                    KnownKeys.Add(dialog, new DialogKey(key));
                                CurrentByKey[key] = dialog;
                            }
                        }
                    }
                }
            }
        }

        internal static WorkParser.Dialog Resolve(WorkParser.Dialog source)
        {
            if (source == null) return null;
            string key = GetKey(source);
            WorkParser.Dialog current;
            return key != null && CurrentByKey.TryGetValue(key, out current)
                ? current
                : source;
        }
    }

    internal static class DeferredLayerRefresh
    {
        private static DeferredLayerRefreshBehaviour _behaviour;

        internal static void Schedule()
        {
            Ensure().Schedule(true);
        }

        internal static void AfterBattle() { Ensure().PendingBattle = true; }

        internal static void ClearPendingBattle()
        {
            if (_behaviour != null) _behaviour.PendingBattle = false;
        }

        internal static void ScheduleCards()
        {
            Ensure().Schedule(false);
        }

        private static DeferredLayerRefreshBehaviour Ensure()
        {
            if (_behaviour == null)
            {
                var host = new GameObject("LoRTextOverride.DeferredLayerRefresh");
                UnityEngine.Object.DontDestroyOnLoad(host);
                _behaviour = host.AddComponent<DeferredLayerRefreshBehaviour>();
            }
            return _behaviour;
        }
    }

    public sealed class DeferredLayerRefreshBehaviour : MonoBehaviour
    {
        private int _framesRemaining;

        internal bool PendingBattle;
        private bool _refreshUi;
        internal void Schedule(bool refreshUi)
        {
            _refreshUi |= refreshUi;
            _framesRemaining = 1;
        }

        private void LateUpdate()
        {
            if (PendingBattle && !LocalizationLayers.IsBattleActive)
            {
                PendingBattle = false;
                LocalizationLayers.ReloadAllTextLayers();
            }
            if (_framesRemaining <= 0) return;
            _framesRemaining--;
            if (_framesRemaining > 0) return;
            if (_refreshUi) LocalizationLayers.RefreshVisibleUiTexts();
            _refreshUi = false;
            LocalizationLayers.RefreshVisibleCards();
        }
    }

    internal static class ModPaths
    {
        internal static string Root
        {
            get
            {
                string assemblyPath = Assembly.GetExecutingAssembly().Location;
                DirectoryInfo assembliesDirectory = string.IsNullOrEmpty(assemblyPath)
                    ? null
                    : Directory.GetParent(assemblyPath);
                if (assembliesDirectory == null || assembliesDirectory.Parent == null)
                {
                    throw new DirectoryNotFoundException("Unable to locate LoR text override mod root.");
                }
                return assembliesDirectory.Parent.FullName;
            }
        }
    }
}
