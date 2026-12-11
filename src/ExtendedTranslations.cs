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
        private static readonly DictionaryOverlay<string, BattleDialogRoot> Dialogs = new DictionaryOverlay<string, BattleDialogRoot>();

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
                        Singleton<BattleDialogXmlList>.Instance, "_dictionary"),
                        new Dictionary<string, BattleDialogRoot> { { dialogs.groupName, dialogs } });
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
}
