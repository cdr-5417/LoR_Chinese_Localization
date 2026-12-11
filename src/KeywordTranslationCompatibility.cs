using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LOR_XML;

namespace LorTextOverrideTest
{
    internal static class KeywordTranslationCompatibility
    {
        private sealed class Alias
        {
            internal string EffectId, Name;
            internal object[] Keywords;
        }

        private static FieldInfo keywordText, keywordOrigin, keywordTags;
        private static FieldInfo originKeywords, currentPackage, displayLanguage, supportedLanguages;
        private static MethodInfo loadKeywords;
        private static Assembly displayAssembly;
        private static readonly MethodInfo Clone = typeof(object).GetMethod("MemberwiseClone",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static ConditionalWeakTable<object, Alias> aliases = new ConditionalWeakTable<object, Alias>();
        private const string SpritePrefix = "<sprite name=\"LOR.Origin.";
        private static readonly string[] QuoteOpen = { "“", "‘", "「", "『" };
        private static readonly string[] QuoteClose = { "”", "’", "」", "』" };

        internal static void Install(Harmony harmony)
        {
            Type list = LoRTextSupport.LoadedTypeLookup.Find("LS_DisplayUtil.DisplayInfoList");
            Type keyword = LoRTextSupport.LoadedTypeLookup.Find("LS_DisplayUtil.CustomKeyword");
            if (list == null || keyword == null) return;
            keywordText = AccessTools.Field(keyword, "text");
            keywordOrigin = AccessTools.Field(keyword, "origin");
            keywordTags = AccessTools.Field(keyword, "tag");
            if (keywordText == null || keywordOrigin == null || keywordTags == null) return;
            harmony.Patch(AccessTools.Method(list, "GetKeywords"),
                postfix: new HarmonyMethod(typeof(KeywordTranslationCompatibility), "AddTranslatedNames"));

            // This version has no trcn resource and skips all origin keywords in trcn.
            // Seed only that missing table, using its own parser and sprite definitions.
            // Do not change the game language, third-party keywords, or activation mode.
            Type initializer = list.Assembly.GetType("LS_DisplayUtil.DisplayInitializer");
            Type loader = list.Assembly.GetType("LS_DisplayUtil.LoadTools");
            if (initializer == null || loader == null) return;
            originKeywords = AccessTools.Field(list, "Keyword");
            currentPackage = AccessTools.Field(initializer, "currentID");
            displayLanguage = AccessTools.Field(initializer, "language");
            supportedLanguages = AccessTools.Field(initializer, "SupportLanguage");
            loadKeywords = AccessTools.Method(loader, "LoadCustomKeyword", new[] { typeof(TextReader) });
            MethodInfo loadOrigin = AccessTools.Method(initializer, "LoadOriginKeywords");
            if (originKeywords == null || currentPackage == null || displayLanguage == null ||
                supportedLanguages == null || loadKeywords == null || loadOrigin == null) return;
            displayAssembly = list.Assembly;
            harmony.Patch(loadOrigin,
                postfix: new HarmonyMethod(typeof(KeywordTranslationCompatibility), "EnsureTraditionalKeywords"));
            EnsureTraditionalKeywords(); // Also cover installation after its initializer ran.
        }

        private static void EnsureTraditionalKeywords()
        {
            string language = displayLanguage.GetValue(null) as string;
            if (language != "trcn" && language != "tcn" && language != "tc") return;
            var supported = supportedLanguages.GetValue(null) as ICollection<string>;
            var table = originKeywords.GetValue(null) as IDictionary;
            if (table == null || (supported != null && supported.Contains(language)) || table.Contains("LOR.Origin")) return;
            object previous = currentPackage.GetValue(null);
            try
            {
                using (Stream stream = displayAssembly.GetManifestResourceStream("LS_DisplayUtil.Resources.cn_KeywordInfo.xml"))
                {
                    if (stream == null) return;
                    using (var reader = new StreamReader(stream))
                    {
                        currentPackage.SetValue(null, "LOR.Origin");
                        loadKeywords.Invoke(null, new object[] { reader });
                    }
                }
            }
            catch (Exception error)
            {
                // The parser creates the entry before deserializing: discard a partial load.
                table.Remove("LOR.Origin");
                UnityEngine.Debug.LogWarning("[LoRCompatibility] Traditional keyword fallback skipped: " + error.GetBaseException().Message);
            }
            finally { currentPackage.SetValue(null, previous); }
        }

        internal static void Clear()
        {
            aliases = new ConditionalWeakTable<object, Alias>();
        }

        private static string MassAttackEffect(string text)
        {
            // FarArea is shared by three concepts; the icon alone cannot distinguish them.
            switch (text)
            {
                case "清算": case "合算": case "Summation": case "합산":
                    return "AreaDiceAll_Keyword";
                case "交锋": case "交鋒": case "个别": case "個別": case "Individual": case "개별":
                    return "AreaDiceEach_Keyword";
                case "群体攻击书页": case "群體攻擊書頁": case "范围杀伤书页": case "範圍殺傷書頁":
                case "Mass Attack": case "広域攻撃ページ": case "광역 공격 책장":
                    return "AreaCard_Keyword";
                default: return null;
            }
        }

        private static Alias Identify(object keyword)
        {
            var alias = new Alias();
            var tags = keywordTags.GetValue(keyword) as IDictionary;
            if (tags == null) return alias;
            foreach (DictionaryEntry tag in tags)
            {
                if (tag.Value == null) continue;
                FieldInfo first = tag.Value.GetType().GetField("Item1");
                string start = first == null ? null : first.GetValue(tag.Value) as string;
                if (start == null) continue;
                int index = start.IndexOf(SpritePrefix, StringComparison.Ordinal);
                if (index < 0) continue;
                index += SpritePrefix.Length;
                int end = start.IndexOf('"', index);
                if (end < 0) continue;
                alias.EffectId = start.Substring(index, end - index);
                if (alias.EffectId == "Seal") alias.EffectId = "Butterfly_Seal";
                if (alias.EffectId == "Vibrate") alias.EffectId = "Vibrate_Re";
                if (alias.EffectId == "FarArea")
                    alias.EffectId = MassAttackEffect(keywordText.GetValue(keyword) as string);
                break;
            }
            return alias;
        }

        private static void AddTranslatedNames(object __result)
        {
            if (!ModSettings.IsChinese) return;
            var keywords = __result as IList;
            if (keywords == null || keywords.Count == 0) return;
            var effects = LocalizationLayers.Table<string, BattleEffectText>(
                Singleton<BattleEffectTextsXmlList>.Instance, "_dictionary");
            int originalCount = keywords.Count;
            for (int i = 0; i < originalCount; i++)
            {
                object source = keywords[i];
                Alias alias = aliases.GetValue(source, Identify);
                if (string.IsNullOrEmpty(alias.EffectId)) continue;
                BattleEffectText effect;
                if (!effects.TryGetValue(alias.EffectId, out effect) &&
                    !effects.TryGetValue(alias.EffectId + "_Keyword", out effect)) continue;
                string name = effect.Name;
                if (string.IsNullOrEmpty(name)) continue;
                if (name.EndsWith(" X", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 2);
                if (alias.Keywords == null || alias.Name != name)
                {
                    alias.Name = name;
                    // Furioso retains the shorter [威力无效] label in the finalized export.
                    // Its traditional spelling needs the same bounded compatibility alias.
                    string shortName = alias.EffectId == "NullifyPower" ?
                        (name == "威力無效化" ? "威力無效" : name == "威力无效化" ? "威力无效" : null) : null;
                    string[] names = shortName == null ? new[] { name } : new[] { name, shortName };
                    alias.Keywords = new object[QuoteOpen.Length * names.Length];
                    for (int q = 0; q < alias.Keywords.Length; q++)
                    {
                        string aliasName = names[q / QuoteOpen.Length];
                        int quote = q % QuoteOpen.Length;
                        object translated = Clone.Invoke(source, null);
                        keywordText.SetValue(translated, aliasName);
                        // Delimited aliases only: preserve prose, tags and per-scene opt-ins.
                        keywordOrigin.SetValue(translated, QuoteOpen[quote] + aliasName + QuoteClose[quote]);
                        alias.Keywords[q] = translated;
                        aliases.Add(translated, new Alias()); // Never recursively alias our clones.
                    }
                }
                foreach (object translated in alias.Keywords)
                    if (!keywords.Contains(translated)) keywords.Add(translated);
            }
        }
    }
}
