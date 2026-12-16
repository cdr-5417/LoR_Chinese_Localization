using System;
using System.Collections.Generic;
using LOR_XML;
using UnityEngine;

namespace LorTextOverrideTest
{
    // Vanilla TextDataModel.InitTextData clears and reloads localization tables without
    // re-running third-party ModContent loaders. Capture non-vanilla entries right before
    // a language reload (after restoring our own overlays) and put back any missing entries
    // right after vanilla tables finish loading.
    internal static class LanguageSwitchModPreservation
    {
        private sealed class Snapshot
        {
            internal Dictionary<string, string> TextDic;
            internal Dictionary<int, string> CharactersName;
            internal Dictionary<int, string> LibrariansName;
            internal Dictionary<int, string> StageName;
            internal Dictionary<LorId, PassiveDesc> PassiveDesc;
            internal Dictionary<string, GiftText> GiftDesc;
            internal Dictionary<LorId, BattleCardDesc> BattleCardDesc;
            internal Dictionary<string, BattleCardAbilityDesc> BattleCardAbilityDesc;
            internal Dictionary<string, BattleEffectText> BattleEffectTexts;
            internal Dictionary<string, AbnormalityCard> AbnormalityCardDesc;
            internal Dictionary<string, AbnormalityAbilityText> AbnormalityAbilityText;
            internal Dictionary<int, BookDesc> BookDescOrigin;
            internal Dictionary<string, List<BookDesc>> BookDescWorkshop;
            internal Dictionary<string, List<BattleDialogCharacter>> BattleDialogs;
            internal List<BattleDialogRelationWithBookID> BattleDialogRelations;
        }

        private static Snapshot _snapshot;

        internal static void Capture()
        {
            try
            {
                var snap = new Snapshot
                {
                    TextDic = CopyDict(TextDataModel.textDic, StringComparer.Ordinal),
                    CharactersName = CopyTable<int, string>(Singleton<CharactersNameXmlList>.Instance, "_dictionary"),
                    LibrariansName = CopyTable<int, string>(Singleton<LibrariansNameXmlList>.Instance, "_dictionary"),
                    StageName = CopyTable<int, string>(Singleton<StageNameXmlList>.Instance, "_dictionary"),
                    PassiveDesc = CopyTable<LorId, PassiveDesc>(Singleton<PassiveDescXmlList>.Instance, "_dictionary"),
                    GiftDesc = CopyTable<string, GiftText>(Singleton<GiftDescXmlList>.Instance, "_dictionary"),
                    BattleCardDesc = CopyTable<LorId, BattleCardDesc>(Singleton<BattleCardDescXmlList>.Instance, "_dictionary"),
                    BattleCardAbilityDesc = CopyTable<string, BattleCardAbilityDesc>(Singleton<BattleCardAbilityDescXmlList>.Instance, "_dictionary"),
                    BattleEffectTexts = CopyTable<string, BattleEffectText>(Singleton<BattleEffectTextsXmlList>.Instance, "_dictionary"),
                    AbnormalityCardDesc = CopyTable<string, AbnormalityCard>(Singleton<AbnormalityCardDescXmlList>.Instance, "_dictionary"),
                    AbnormalityAbilityText = CopyTable<string, AbnormalityAbilityText>(Singleton<AbnormalityAbilityTextXmlList>.Instance, "_dictionary"),
                    BookDescOrigin = CopyTable<int, BookDesc>(Singleton<BookDescXmlList>.Instance, "_dictionaryOrigin"),
                    BookDescWorkshop = CopyNestedLists(TryTable<string, List<BookDesc>>(Singleton<BookDescXmlList>.Instance, "_dictionaryWorkshop")),
                    BattleDialogs = CopyDialogGroups(TryTable<string, BattleDialogRoot>(Singleton<BattleDialogXmlList>.Instance, "_dictionary")),
                    BattleDialogRelations = CopyList(TryField<List<BattleDialogRelationWithBookID>>(Singleton<BattleDialogXmlList>.Instance, "_relationList"))
                };
                _snapshot = snap;
            }
            catch (Exception ex)
            {
                _snapshot = null;
                Debug.LogWarning("[LoRLayers] Language-switch snapshot skipped: " + ex.Message);
            }
        }

        internal static void RestoreMissing()
        {
            var snap = _snapshot;
            _snapshot = null;
            if (snap == null) return;
            try
            {
                int restored = 0;
                restored += MergeMissing(snap.TextDic, TextDataModel.textDic);
                restored += MergeMissing(snap.CharactersName, TryTable<int, string>(Singleton<CharactersNameXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.LibrariansName, TryTable<int, string>(Singleton<LibrariansNameXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.StageName, TryTable<int, string>(Singleton<StageNameXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.PassiveDesc, TryTable<LorId, PassiveDesc>(Singleton<PassiveDescXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.GiftDesc, TryTable<string, GiftText>(Singleton<GiftDescXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.BattleCardDesc, TryTable<LorId, BattleCardDesc>(Singleton<BattleCardDescXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.BattleCardAbilityDesc, TryTable<string, BattleCardAbilityDesc>(Singleton<BattleCardAbilityDescXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.BattleEffectTexts, TryTable<string, BattleEffectText>(Singleton<BattleEffectTextsXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.AbnormalityCardDesc, TryTable<string, AbnormalityCard>(Singleton<AbnormalityCardDescXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.AbnormalityAbilityText, TryTable<string, AbnormalityAbilityText>(Singleton<AbnormalityAbilityTextXmlList>.Instance, "_dictionary"));
                restored += MergeMissing(snap.BookDescOrigin, TryTable<int, BookDesc>(Singleton<BookDescXmlList>.Instance, "_dictionaryOrigin"));
                restored += MergeMissingWorkshopBooks(snap.BookDescWorkshop,
                    TryTable<string, List<BookDesc>>(Singleton<BookDescXmlList>.Instance, "_dictionaryWorkshop"));
                restored += MergeMissingDialogs(snap.BattleDialogs,
                    TryTable<string, BattleDialogRoot>(Singleton<BattleDialogXmlList>.Instance, "_dictionary"));
                restored += MergeMissingRelations(snap.BattleDialogRelations,
                    TryField<List<BattleDialogRelationWithBookID>>(Singleton<BattleDialogXmlList>.Instance, "_relationList"));
                if (restored > 0)
                    Debug.Log("[LoRLayers] Preserved " + restored + " third-party localization entries across language switch.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[LoRLayers] Language-switch preservation restore warning: " + ex.Message);
            }
        }

        internal static int MergeMissing<TKey, TValue>(
            IDictionary<TKey, TValue> saved, IDictionary<TKey, TValue> target)
        {
            if (saved == null || target == null) return 0;
            int added = 0;
            foreach (var pair in saved)
            {
                if (target.ContainsKey(pair.Key)) continue;
                target[pair.Key] = pair.Value;
                added++;
            }
            return added;
        }

        internal static int MergeMissingWorkshopBooks(
            IDictionary<string, List<BookDesc>> saved, IDictionary<string, List<BookDesc>> target)
        {
            if (saved == null || target == null) return 0;
            int added = 0;
            foreach (var pair in saved)
            {
                if (pair.Value == null) continue;
                List<BookDesc> existing;
                if (!target.TryGetValue(pair.Key, out existing) || existing == null)
                {
                    target[pair.Key] = new List<BookDesc>(pair.Value);
                    added += pair.Value.Count;
                    continue;
                }
                var ids = new HashSet<int>();
                foreach (var item in existing)
                    if (item != null) ids.Add(item.bookID);
                foreach (var item in pair.Value)
                {
                    if (item == null || !ids.Add(item.bookID)) continue;
                    existing.Add(item);
                    added++;
                }
            }
            return added;
        }

        internal static int MergeMissingDialogs(
            IDictionary<string, List<BattleDialogCharacter>> saved, IDictionary<string, BattleDialogRoot> target)
        {
            if (saved == null || target == null) return 0;
            int added = 0;
            foreach (var pair in saved)
            {
                if (pair.Value == null) continue;
                BattleDialogRoot live;
                if (!target.TryGetValue(pair.Key, out live) || live == null)
                {
                    target[pair.Key] = new BattleDialogRoot
                    {
                        groupName = pair.Key,
                        characterList = new List<BattleDialogCharacter>(pair.Value)
                    };
                    added += pair.Value.Count;
                    continue;
                }
                if (live.characterList == null) live.characterList = new List<BattleDialogCharacter>();
                bool isWorkshop = string.Equals(pair.Key, "Workshop", StringComparison.Ordinal);
                var existingModKeys = new HashSet<string>(StringComparer.Ordinal);
                var existingCharIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in live.characterList)
                {
                    if (item == null) continue;
                    if (!string.IsNullOrEmpty(item.workshopId))
                        existingModKeys.Add(item.workshopId + "|" + item.bookId);
                    else if (item.characterID != null)
                        existingCharIds.Add(item.characterID);
                }
                foreach (var item in pair.Value)
                {
                    if (item == null) continue;
                    if (!string.IsNullOrEmpty(item.workshopId))
                    {
                        if (!existingModKeys.Add(item.workshopId + "|" + item.bookId)) continue;
                    }
                    else if (!isWorkshop || item.characterID != null)
                    {
                        if (item.characterID != null && !existingCharIds.Add(item.characterID)) continue;
                    }
                    live.characterList.Add(item);
                    added++;
                }
            }
            return added;
        }

        internal static int MergeMissingRelations(
            List<BattleDialogRelationWithBookID> saved, List<BattleDialogRelationWithBookID> target)
        {
            if (saved == null || target == null) return 0;
            var existing = new HashSet<int>();
            foreach (var item in target)
                if (item != null) existing.Add(item.bookID);
            int added = 0;
            foreach (var item in saved)
            {
                if (item == null || !existing.Add(item.bookID)) continue;
                target.Add(item);
                added++;
            }
            return added;
        }

        private static Dictionary<TKey, TValue> CopyDict<TKey, TValue>(
            Dictionary<TKey, TValue> source, IEqualityComparer<TKey> comparer = null)
        {
            if (source == null || source.Count == 0) return null;
            return comparer == null
                ? new Dictionary<TKey, TValue>(source)
                : new Dictionary<TKey, TValue>(source, comparer);
        }

        private static Dictionary<TKey, TValue> CopyTable<TKey, TValue>(object owner, string field)
        {
            return CopyDict(TryTable<TKey, TValue>(owner, field));
        }

        private static Dictionary<string, List<BookDesc>> CopyNestedLists(
            Dictionary<string, List<BookDesc>> source)
        {
            if (source == null || source.Count == 0) return null;
            var copy = new Dictionary<string, List<BookDesc>>(source.Count, StringComparer.Ordinal);
            foreach (var pair in source)
                if (pair.Value != null) copy[pair.Key] = new List<BookDesc>(pair.Value);
            return copy;
        }

        private static Dictionary<string, List<BattleDialogCharacter>> CopyDialogGroups(
            Dictionary<string, BattleDialogRoot> source)
        {
            if (source == null || source.Count == 0) return null;
            var copy = new Dictionary<string, List<BattleDialogCharacter>>(source.Count, StringComparer.Ordinal);
            foreach (var pair in source)
                if (pair.Value != null && pair.Value.characterList != null)
                    copy[pair.Key] = new List<BattleDialogCharacter>(pair.Value.characterList);
            return copy;
        }

        private static List<T> CopyList<T>(List<T> source)
        {
            return source == null || source.Count == 0 ? null : new List<T>(source);
        }

        private static Dictionary<TKey, TValue> TryTable<TKey, TValue>(object owner, string field)
        {
            return TryField<Dictionary<TKey, TValue>>(owner, field);
        }

        private static T TryField<T>(object owner, string field) where T : class
        {
            if (owner == null) return null;
            var info = HarmonyLib.AccessTools.Field(owner.GetType(), field);
            return info == null ? null : info.GetValue(owner) as T;
        }
    }
}
