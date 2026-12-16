using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LOR_XML;

namespace LorTextOverrideTest
{
    internal static class ExtendedTranslations
    {
        private static readonly DictionaryOverlay<LorId, PassiveDesc> Passives = new DictionaryOverlay<LorId, PassiveDesc>();
        private static readonly DictionaryOverlay<string, GiftText> Gifts = new DictionaryOverlay<string, GiftText>();
        private static readonly DictionaryOverlay<string, BattleEffectText> Effects = new DictionaryOverlay<string, BattleEffectText>();
        private static readonly DictionaryOverlay<string, AbnormalityCard> Cards = new DictionaryOverlay<string, AbnormalityCard>();
        private static readonly DictionaryOverlay<string, AbnormalityAbilityText> Abilities = new DictionaryOverlay<string, AbnormalityAbilityText>();

        private static readonly DictionaryOverlay<int, string> Names = new DictionaryOverlay<int, string>();
        private static readonly DictionaryOverlay<int, string> Librarians = new DictionaryOverlay<int, string>();
        private static readonly DictionaryOverlay<int, string> Stages = new DictionaryOverlay<int, string>();
        private static readonly BattleDialogOverlay Dialogs = new BattleDialogOverlay();

        internal static void Discard()
        {
            Names.Discard(); Librarians.Discard(); Stages.Discard(); Dialogs.Discard();
            Passives.Discard(); Gifts.Discard(); Effects.Discard(); Cards.Discard(); Abilities.Discard();
        }

        internal static void RestoreText()
        {
            Names.Restore(LocalizationLayers.Table<int, string>(Singleton<CharactersNameXmlList>.Instance, "_dictionary"));
            Librarians.Restore(LocalizationLayers.Table<int, string>(Singleton<LibrariansNameXmlList>.Instance, "_dictionary"));
            Stages.Restore(LocalizationLayers.Table<int, string>(Singleton<StageNameXmlList>.Instance, "_dictionary"));
            Dialogs.Restore(LocalizationLayers.Table<string, BattleDialogRoot>(Singleton<BattleDialogXmlList>.Instance, "_dictionary"));
        }

        internal static void RestoreSkills()
        {
            Passives.Restore(LocalizationLayers.Table<LorId, PassiveDesc>(Singleton<PassiveDescXmlList>.Instance, "_dictionary"));
            Gifts.Restore(LocalizationLayers.Table<string, GiftText>(Singleton<GiftDescXmlList>.Instance, "_dictionary"));
            Effects.Restore(LocalizationLayers.Table<string, BattleEffectText>(Singleton<BattleEffectTextsXmlList>.Instance, "_dictionary"));
            Cards.Restore(LocalizationLayers.Table<string, AbnormalityCard>(Singleton<AbnormalityCardDescXmlList>.Instance, "_dictionary"));
            Abilities.Restore(LocalizationLayers.Table<string, AbnormalityAbilityText>(Singleton<AbnormalityAbilityTextXmlList>.Instance, "_dictionary"));
        }

        private static void Merge<TKey, TValue>(object owner, IEnumerable<TValue> rows,
            Func<TValue, TKey> key, DictionaryOverlay<TKey, TValue> overlay) where TValue : class
        {
            // Validate the entire file before altering the live table.
            var values = rows.ToDictionary(key);
            var target = LocalizationLayers.Table<TKey, TValue>(owner, "_dictionary");
            overlay.Merge(target, values);
        }

        internal static void Apply(string category, string path, string rootName)
        {
            switch (category)
            {
                case "CharactersName":
                case "CreatureName":
                case "LibrariansName":
                case "StageName":
                    var names = TranslationFiles.Deserialize<CharactersNameRoot>(path, rootName);
                    var values = names.nameList.ToDictionary(row => row.ID, row => row.name);
                    object nameOwner = category == "LibrariansName"
                        ? (object)Singleton<LibrariansNameXmlList>.Instance
                        : category == "StageName" ? (object)Singleton<StageNameXmlList>.Instance
                        : Singleton<CharactersNameXmlList>.Instance;
                    var nameTable = LocalizationLayers.Table<int, string>(nameOwner, "_dictionary");
                    var namesOverlay = category == "LibrariansName" ? Librarians : category == "StageName" ? Stages : Names;
                    namesOverlay.Merge(nameTable, values);
                    break;
                case "BattleDialogues":
                    var dialogs = TranslationFiles.Deserialize<BattleDialogRoot>(path, rootName);
                    if (string.IsNullOrEmpty(dialogs.groupName) || dialogs.characterList == null)
                        throw new InvalidDataException("Missing battle-dialogue group.");
                    Dialogs.Merge(LocalizationLayers.Table<string, BattleDialogRoot>(
                        Singleton<BattleDialogXmlList>.Instance, "_dictionary"), dialogs);
                    break;
                case "PassiveDesc":
                    Merge(Singleton<PassiveDescXmlList>.Instance,
                        TranslationFiles.Deserialize<PassiveDescRoot>(path, rootName).descList, row => row.ID, Passives);
                    break;
                case "GiftTexts":
                    Merge(Singleton<GiftDescXmlList>.Instance,
                        TranslationFiles.Deserialize<GiftTextRoot>(path, rootName).giftList, row => row.id, Gifts);
                    break;
                case "BattleEffects":
                    Merge(Singleton<BattleEffectTextsXmlList>.Instance,
                        TranslationFiles.Deserialize<BattleEffectTextRoot>(path, rootName).effectTextList, row => row.ID, Effects);
                    break;
                case "AbnormalityCards":
                    Merge(Singleton<AbnormalityCardDescXmlList>.Instance,
                        TranslationFiles.Deserialize<AbnormalityCardsRoot>(path, rootName).sephirahList
                            .SelectMany(floor => floor.list), row => row.id, Cards);
                    break;
                case "AbnormalityAbilities":
                    Merge(Singleton<AbnormalityAbilityTextXmlList>.Instance,
                        TranslationFiles.Deserialize<AbnormalityAbilityRoot>(path, rootName).abnormalityList, row => row.id, Abilities);
                    break;
                default: throw new InvalidDataException("Unknown translation category: " + category);
            }
        }
    }

    // Merges battle dialogues per character inside each group so third-party
    // characters appended to shared groups (such as "Workshop") or any vanilla
    // group are preserved across startup order and live Mod-translation toggles.
    internal sealed class BattleDialogOverlay
    {
        private sealed class Entry
        {
            internal string GroupName;
            internal bool Existed;
            internal BattleDialogCharacter Original;
            internal BattleDialogCharacter Applied;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<string, BattleDialogRoot> _createdGroups =
            new Dictionary<string, BattleDialogRoot>(StringComparer.Ordinal);

        internal void Discard()
        {
            _entries.Clear();
            _createdGroups.Clear();
        }

        internal void Restore(IDictionary<string, BattleDialogRoot> target)
        {
            if (target == null) { Discard(); return; }
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var entry = _entries[i];
                BattleDialogRoot root;
                if (!target.TryGetValue(entry.GroupName, out root) || root == null || root.characterList == null)
                    continue;
                int index = IndexOfReference(root.characterList, entry.Applied);
                if (index < 0) continue; // Another mod replaced this character; preserve it.
                if (entry.Existed) root.characterList[index] = entry.Original;
                else root.characterList.RemoveAt(index);
            }
            foreach (var pair in _createdGroups)
            {
                BattleDialogRoot live;
                if (target.TryGetValue(pair.Key, out live) && ReferenceEquals(live, pair.Value) &&
                    (live.characterList == null || live.characterList.Count == 0))
                {
                    target.Remove(pair.Key);
                }
            }
            Discard();
        }

        internal void Merge(IDictionary<string, BattleDialogRoot> target, BattleDialogRoot incoming)
        {
            if (target == null || incoming == null || string.IsNullOrEmpty(incoming.groupName) || incoming.characterList == null)
                return;
            BattleDialogRoot live;
            if (!target.TryGetValue(incoming.groupName, out live) || live == null)
            {
                live = new BattleDialogRoot
                {
                    groupName = incoming.groupName,
                    characterList = new List<BattleDialogCharacter>()
                };
                target[incoming.groupName] = live;
                _createdGroups[incoming.groupName] = live;
            }
            else if (live.characterList == null)
            {
                live.characterList = new List<BattleDialogCharacter>();
            }

            foreach (var character in incoming.characterList)
            {
                if (character == null) continue;
                int index = FindMatchingIndex(live.characterList, character);
                if (index >= 0)
                {
                    var existing = live.characterList[index];
                    var owned = FindOwnedEntry(incoming.groupName, existing);
                    if (owned != null) owned.Applied = character;
                    else _entries.Add(new Entry
                    {
                        GroupName = incoming.groupName,
                        Existed = true,
                        Original = existing,
                        Applied = character
                    });
                    live.characterList[index] = character;
                }
                else
                {
                    _entries.Add(new Entry
                    {
                        GroupName = incoming.groupName,
                        Existed = false,
                        Original = null,
                        Applied = character
                    });
                    live.characterList.Add(character);
                }
            }
        }

        private Entry FindOwnedEntry(string groupName, BattleDialogCharacter current)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].GroupName, groupName, StringComparison.Ordinal) &&
                    ReferenceEquals(_entries[i].Applied, current))
                    return _entries[i];
            return null;
        }

        private static int IndexOfReference(List<BattleDialogCharacter> list, BattleDialogCharacter target)
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], target)) return i;
            return -1;
        }

        private static int FindMatchingIndex(List<BattleDialogCharacter> list, BattleDialogCharacter incoming)
        {
            bool incomingIsMod = !string.IsNullOrEmpty(incoming.workshopId);
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item == null) continue;
                if (incomingIsMod)
                {
                    if (string.Equals(item.workshopId, incoming.workshopId, StringComparison.Ordinal) &&
                        item.bookId == incoming.bookId)
                        return i;
                }
                else if (string.IsNullOrEmpty(item.workshopId) &&
                    string.Equals(item.characterID, incoming.characterID, StringComparison.Ordinal))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
