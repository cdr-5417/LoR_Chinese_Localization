using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class ChineseDiceText
    {
        // Battle rows use 18..72; inventory/detail rows use 2..7.3.
        // Each prefab gets a ceiling in its own units to keep ordinary
        // short/medium descriptions the same size, with the native lower bound
        // retained for exceptional long text instead of clipping it.
        internal const float StandardSize = 53f;
        internal const float DetailSize = 5.3f;
        internal const float SelfStandardSize = 56f;
        internal const float SelfDetailSize = 5.6f;
        private static readonly System.Reflection.FieldInfo Ability =
            AccessTools.Field(typeof(BattleDiceCard_BehaviourDescUI), "txt_ability");
        private static readonly System.Reflection.FieldInfo Range =
            AccessTools.Field(typeof(BattleDiceCard_BehaviourDescUI), "txt_range");
        private static readonly System.Reflection.FieldInfo DetailRange =
            AccessTools.Field(typeof(UI.UIDetailCardDescSlot), "txt_range");
        private static readonly System.Reflection.FieldInfo DetailAbility =
            AccessTools.Field(typeof(UI.UIDetailCardDescSlot), "txt_ability");

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BattleDiceCardUI), "SetCard"),
                prefix: new HarmonyMethod(typeof(ChineseDiceText), "BeforeBattleCard"),
                postfix: new HarmonyMethod(typeof(ChineseDiceText), "AfterBattleCard"));
            harmony.Patch(AccessTools.Method(typeof(UI.UIDetailCardSlot), "SetData"),
                prefix: new HarmonyMethod(typeof(ChineseDiceText), "BeforeDetailCard"),
                postfix: new HarmonyMethod(typeof(ChineseDiceText), "AfterDetailCard"));
            harmony.Patch(AccessTools.Method(typeof(KeywordUI), "Init"),
                prefix: new HarmonyMethod(typeof(ChineseDiceText), "BeforeKeyword"));
            harmony.Patch(AccessTools.Method(typeof(KeywordListUI), "Init"),
                postfix: new HarmonyMethod(typeof(ChineseDiceText), "AfterKeywords"));
            harmony.Patch(AccessTools.Method(typeof(BattleDiceCard_BehaviourDescUI), "SetBehaviourInfo"),
                prefix: new HarmonyMethod(typeof(ChineseDiceText), "BeforeText"));
            harmony.Patch(AccessTools.Method(typeof(UI.UIDetailCardDescSlot), "SetBehaviourInfo"),
                prefix: new HarmonyMethod(typeof(ChineseDiceText), "BeforeDetailText"));
        }
        private static void BeforeBattleCard(BattleDiceCardUI __instance)
        { Bind(AccessTools.Field(typeof(BattleDiceCardUI),"txt_selfAbility").GetValue(__instance) as TextMeshProUGUI,SelfStandardSize); }
        private static void BeforeDetailCard(UI.UIDetailCardSlot __instance)
        { Bind(AccessTools.Field(typeof(UI.UIDetailCardSlot),"txt_selfAbility").GetValue(__instance) as TextMeshProUGUI,SelfDetailSize); }
        private static void AfterBattleCard(BattleDiceCardUI __instance)
        { ChineseSelfAbilityLayout.Bind(AccessTools.Field(typeof(BattleDiceCardUI),"txt_selfAbility").GetValue(__instance) as TextMeshProUGUI); }
        private static void AfterDetailCard(UI.UIDetailCardSlot __instance)
        { ChineseSelfAbilityLayout.Bind(AccessTools.Field(typeof(UI.UIDetailCardSlot),"txt_selfAbility").GetValue(__instance) as TextMeshProUGUI); }
        private static void BeforeKeyword(KeywordUI __instance)
        {
            Bind(AccessTools.Field(typeof(KeywordUI),"KeywordDescText").GetValue(__instance) as TextMeshProUGUI,StandardSize);
            Bind(AccessTools.Field(typeof(KeywordUI),"KeywordNameText").GetValue(__instance) as TextMeshProUGUI,70f);
        }
        private static void AfterKeywords(KeywordListUI __instance)
        {
            var b=__instance.GetComponent<ChineseKeywordLayout>();
            if(b==null)b=__instance.gameObject.AddComponent<ChineseKeywordLayout>();
            b.Refresh();
        }
        private static void BeforeText(BattleDiceCard_BehaviourDescUI __instance)
        {
            NativeDiceRangeText.Bind(Range.GetValue(__instance) as TextMeshProUGUI);
            Bind(Ability.GetValue(__instance) as TextMeshProUGUI, StandardSize);
        }
        private static void BeforeDetailText(UI.UIDetailCardDescSlot __instance)
        {
            // Inventory/detail cards use a separate prefab at one tenth the units.
            NativeDiceRangeText.Bind(DetailRange.GetValue(__instance) as TextMeshProUGUI);
            Bind(DetailAbility.GetValue(__instance) as TextMeshProUGUI, DetailSize);
        }
        internal static void Bind(TextMeshProUGUI text, float sizeLimit)
        {
            if (text == null) return;
            var binding = text.GetComponent<ChineseDiceTextBinding>();
            if (binding == null)
            {
                binding = text.gameObject.AddComponent<ChineseDiceTextBinding>();
            }
            binding.Text = text;
            binding.SizeLimit = sizeLimit;
            binding.Refresh();
        }
    }
    public sealed class ChineseDiceTextBinding : MonoBehaviour
    {
        // Unity clones populated card views as well as untouched templates.
        // Preserve ownership/baselines and let Instantiate remap Text to the clone.
        [SerializeField] internal TextMeshProUGUI Text;
        [SerializeField] internal float SizeLimit = ChineseDiceText.StandardSize;
        [SerializeField] private bool applied;
        [SerializeField] private float nativeMax, nativeMin, writtenMax, writtenMin;

        internal void Refresh()
        {
            if (Text == null) return;
            // Respect an explicitly fixed size supplied by another mod.
            if (ModSettings.IsChinese && Text.enableAutoSizing)
            {
                if (!applied || !Mathf.Approximately(Text.fontSizeMax, writtenMax)) nativeMax = Text.fontSizeMax;
                if (!applied || !Mathf.Approximately(Text.fontSizeMin, writtenMin)) nativeMin = Text.fontSizeMin;
                writtenMax = Mathf.Min(nativeMax, SizeLimit);
                writtenMin = Mathf.Min(nativeMin, writtenMax);
                if (!Mathf.Approximately(Text.fontSizeMax, writtenMax)) Text.fontSizeMax = writtenMax;
                if (!Mathf.Approximately(Text.fontSizeMin, writtenMin)) Text.fontSizeMin = writtenMin;
                applied = true;
            }
            else if (applied)
            {
                if (Mathf.Approximately(Text.fontSizeMax, writtenMax)) Text.fontSizeMax = nativeMax;
                if (Mathf.Approximately(Text.fontSizeMin, writtenMin)) Text.fontSizeMin = nativeMin;
                applied = false;
            }
        }
        private void OnEnable() { Refresh(); }
        private void LateUpdate()
        {
            if (Text == null) return;
            bool enabled = ModSettings.IsChinese && Text.enableAutoSizing;
            if (enabled != applied || (applied &&
                (!Mathf.Approximately(Text.fontSizeMax, writtenMax) || !Mathf.Approximately(Text.fontSizeMin, writtenMin)))) Refresh();
        }
        private void OnDestroy()
        {
            if (!applied || Text == null) return;
            if (Mathf.Approximately(Text.fontSizeMax, writtenMax)) Text.fontSizeMax = nativeMax;
            if (Mathf.Approximately(Text.fontSizeMin, writtenMin)) Text.fontSizeMin = nativeMin;
        }
    }
}
