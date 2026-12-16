using System;
using TMPro;

// Compiled into both the options and F6 modules; no cross-assembly initialization order.
namespace LoROptionLocalization
{
    internal sealed class OptionUiStrings
    {
        internal readonly string Mod, Skills, Cards, On, Off, ChineseOnly, AfterBattle, Shortcut;
        internal readonly string[] Languages;
        internal string SettingsTitle
        {
            get
            {
                if (this == Chinese) return "重译设置";
                if (this == Traditional) return "重譯設定";
                if (this == Japanese) return "再翻訳設定";
                if (this == Korean) return "번역 설정";
                return "Translation settings";
            }
        }
        internal string SettingsEntry
        {
            get { return (this == English ? "Mod settings" : SettingsTitle) + "\u2026"; }
        }

        internal string Back
        {
            get
            {
                if (this == Chinese) return "返回";
                if (this == Traditional) return "返回";
                if (this == Japanese) return "戻る";
                if (this == Korean) return "뒤로";
                return "Back";
            }
        }

        private OptionUiStrings(string mod, string skills, string cards, string on, string off,
            string chineseOnly, string afterBattle, string shortcut, params string[] languages)
        {
            Mod = mod; Skills = skills; Cards = cards; On = on; Off = off;
            ChineseOnly = chineseOnly; AfterBattle = afterBattle; Shortcut = shortcut;
            Languages = languages;
        }

        private static readonly OptionUiStrings Chinese = new OptionUiStrings(
            "Mod汉化", "技能翻译", "卡牌放大", "开启", "关闭", "仅中文", "战后应用",
            "剧情中按 F6 切换原文对照", "韩语", "英语", "日语", "简体中文", "繁体中文");
        private static readonly OptionUiStrings Traditional = new OptionUiStrings(
            "Mod漢化", "技能翻譯", "卡牌放大", "開啟", "關閉", "僅中文", "戰後套用",
            "劇情中按 F6 切換原文對照", "韓語", "英語", "日語", "簡體中文", "繁體中文");
        private static readonly OptionUiStrings English = new OptionUiStrings(
            "Mod text", "Skill text", "Card zoom", "On", "Off", "Chinese only", "After battle",
            "F6 in story: compare languages", "Korean", "English", "Japanese", "Chinese (Simp.)", "Chinese (Trad.)");
        private static readonly OptionUiStrings Japanese = new OptionUiStrings(
            "Mod翻訳", "能力翻訳", "カード拡大", "オン", "オフ", "中国語のみ", "戦闘後に適用",
            "物語中に F6：原文比較を切替", "韓国語", "英語", "日本語", "中国語（簡体）", "中国語（繁体）");
        private static readonly OptionUiStrings Korean = new OptionUiStrings(
            "Mod 번역", "능력 번역", "카드 확대", "켜기", "끄기", "중국어 전용", "전투 후 적용",
            "스토리에서 F6: 원문 비교 전환", "한국어", "영어", "일본어", "중국어(간체)", "중국어(번체)");
        private static readonly OptionUiStrings[] All = { Korean, English, Japanese, Chinese, Traditional };
        private static readonly string[] NativeLanguages = { "한국어", "English", "日本語", "简体中文", "繁體中文" };

        // Follow the APPLIED language, like the native labels/font. Selecting a pending
        // language must not display Korean/Japanese through the still-active English font.
        internal static void OwnLabel(TextMeshProUGUI label)
        {
            if (label == null) return;
            var loader = label.GetComponent<UI.UITextDataLoader>();
            if (loader != null) LabelKey.SetValue(loader, string.Empty);
        }
        private static readonly System.Reflection.FieldInfo LabelKey =
            typeof(UI.UITextDataLoader).GetField("key", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

        internal static OptionUiStrings Current { get { return ForLanguage(TextDataModel.CurrentLanguage); } }

        internal static OptionUiStrings ForLanguage(string language)
        {
            if (string.Equals(language, "cn", StringComparison.OrdinalIgnoreCase)) return Chinese;
            if (string.Equals(language, "jp", StringComparison.OrdinalIgnoreCase)) return Japanese;
            if (string.Equals(language, "kr", StringComparison.OrdinalIgnoreCase)) return Korean;
            if (string.Equals(language, "trcn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(language, "tcn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(language, "tc", StringComparison.OrdinalIgnoreCase)) return Traditional;
            return English;
        }

        // The native InitLanguageDropdown / UpdateOptionData map these five indices
        // directly to kr/en/jp/cn/trcn, independently of the visible labels. Leave an
        // unknown or externally modified list alone instead of rewriting its choices.
        internal static bool IsNativeLanguageList(TMP_Dropdown dropdown)
        {
            if (dropdown == null || dropdown.options == null || dropdown.options.Count != 5) return false;
            for (int i = 0; i < 5; i++)
            {
                if (dropdown.options[i] == null) return false;
                string text = dropdown.options[i].text;
                bool known = text == NativeLanguages[i];
                for (int j = 0; !known && j < All.Length; j++) known = text == All[j].Languages[i];
                if (!known) return false;
            }
            return true;
        }

        internal void LocalizeLanguageList(TMP_Dropdown dropdown)
        {
            if (!IsNativeLanguageList(dropdown)) return;
            bool changed = false;
            for (int i = 0; i < Languages.Length; i++)
            {
                if (dropdown.options[i].text == Languages[i]) continue;
                dropdown.options[i].text = Languages[i];
                changed = true;
            }
            if (changed) dropdown.RefreshShownValue();
        }

        internal string Caption(bool on, bool enabledForLanguage, bool battleLocked)
        {
            return !enabledForLanguage ? ChineseOnly : battleLocked ? AfterBattle : on ? On : Off;
        }
    }
}
