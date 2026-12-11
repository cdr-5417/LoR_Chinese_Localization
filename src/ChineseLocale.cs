using System;

// Shared source compiled into independent modules; no cross-assembly dependency.
namespace LoRTextSupport
{
    internal static class ChineseLocale
    {
        internal static bool IsTraditional(string language)
        {
            return string.Equals(language, "trcn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(language, "tcn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(language, "tc", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool IsChinese(string language)
        {
            return string.Equals(language, "cn", StringComparison.OrdinalIgnoreCase) || IsTraditional(language);
        }
        internal static bool IsCurrent { get { return IsChinese(TextDataModel.CurrentLanguage); } }
    }
}
