using System;
using TMPro;

namespace LoRTextSupport
{
    // Shared source for the independently loaded router and material/fallback bridges.
    internal static class ChineseFontRoles
    {
        internal const string SansName = "NotoSansSC-Variable SDF";
        internal const string SerifName = "LoR CJK Serif SDF";

        internal static bool IsStable(TMP_FontAsset font)
        {
            return font != null && (font.name == SansName || font.name == SerifName);
        }

        internal static bool IsGameChinese(TMP_FontAsset font)
        {
            if (font == null) return false;
            string name = font.name ?? string.Empty;
            return name.EndsWith("NotoSansCJKsc-Regular SDF", StringComparison.Ordinal) ||
                name.EndsWith("NotoSerifCJKsc-Regular SDF", StringComparison.Ordinal);
        }

        internal static FontType? GetLocalizedRole(TMP_FontAsset font)
        {
            if (font == null) return null;
            string name = font.name ?? string.Empty;
            if (name == SansName || name.StartsWith("Arita-buriM ", StringComparison.Ordinal) ||
                name.EndsWith("NotoSansCJKsc-Regular SDF", StringComparison.Ordinal) ||
                name.EndsWith("07LogoTypeGothic7_TTF SDF", StringComparison.Ordinal))
                return FontType.FONT_HEAD;
            if (name == SerifName || name.StartsWith("SeoulNamsanLong_B ", StringComparison.Ordinal) ||
                name.EndsWith("NotoSerifCJKsc-Regular SDF", StringComparison.Ordinal) ||
                name.EndsWith("ShipporiMincho-TTF-Regular SDF", StringComparison.Ordinal))
                return FontType.FONT_BODY;
            return null;
        }
    }
}