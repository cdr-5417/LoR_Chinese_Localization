using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
namespace LorTextOverrideTest
{
    // One complete-line plan is reused by every typewriter prefix. Display-only
    // newlines never enter Dialog.Content or the translation files.
    internal sealed class LatinWordWrap : IDisposable
    {
        private static readonly Regex Words = new Regex(@"[A-Za-z]+(?:[.'-][A-Za-z]+)*|[+\-]?\d+(?:[.,]\d+)*(?:[%‰°℃℉])?");
        private const string Opening = "（［｛〔〈《「『【〖〘〚‘“([{";
        private const string Closing = "，。、；：？！）］｝〕〉》」』】〗〙〛’”,.;:!?)]}%‰°℃℉";
        private readonly TextGenerator generator = new TextGenerator();
        private string source;
        private TextGenerationSettings last;
        private readonly List<int> insertions = new List<int>();
        internal bool Prepare(Text text, string full)
        {
            full = full ?? string.Empty;
            var settings = text.GetGenerationSettings(text.rectTransform.rect.size);
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            settings.color = Color.white;
            if (source == full && settings.Equals(last)) return false;
            source = full; last = settings; insertions.Clear();
            if (text.font == null || settings.generationExtents.x <= 1 || full.Length == 0) return true;
            // Legacy TextGenerator reports visible rather than raw markup indices.
            // Leave tagged dialogue intact until a tag-aware mapping is available.
            if (text.supportRichText && Regex.IsMatch(full, @"</?(?:b|i|size|color|material)(?:=|>)", RegexOptions.IgnoreCase)) return true;
            var protectedBreaks = new bool[full.Length + 1];
            using (var token = new TextGenerator())
            {
                foreach (Match word in Words.Matches(full))
                {
                    // An unavoidably wider-than-line token keeps native wrapping.
                    int start = word.Index, end = word.Index + word.Length;
                    while (start > 0 && Opening.IndexOf(full[start - 1]) >= 0) start--;
                    int tail = end;
                    while (tail < full.Length && full[tail] == ' ') tail++;
                    if (tail < full.Length && Closing.IndexOf(full[tail]) >= 0) end = tail;
                    while (end < full.Length && Closing.IndexOf(full[end]) >= 0) end++;
                    if (!token.Populate(full.Substring(start, end - start), settings) || token.lineCount > 1) continue;
                    for (int i = word.Index + 1; i < word.Index + word.Length; i++) protectedBreaks[i] = true;
                }
            }
            string measured = full;
            // Each pass fixes a different native break. Bound pathological external
            // strings as well as the ordinary short dialogue lines.
            using (var fit = new TextGenerator())
            for (int attempt = 0; attempt < Math.Min(full.Length, 256); attempt++)
            {
                if (!generator.Populate(measured, settings)) break;
                int insert = -1, previousStart = 0;
                foreach (var line in generator.lines)
                {
                    int raw = RawIndex(line.startCharIdx);
                    if (raw > 0 && raw < full.Length && full[raw - 1] != '\n' && full[raw - 1] != '\r' &&
                        !Allowed(full, raw, protectedBreaks))
                    {
                        int runStart = raw, runEnd = raw;
                        while (runStart > 0 && Closing.IndexOf(full[runStart - 1]) >= 0) runStart--;
                        while (runEnd < full.Length && Closing.IndexOf(full[runEnd]) >= 0) runEnd++;
                        // Expressive runs such as eight exclamation marks may be
                        // wider than a whole line. Keep native wrapping for that
                        // run instead of creating successively shorter lines.
                        if (runStart < raw && runEnd > raw && fit.Populate(full.Substring(runStart, runEnd - runStart), settings) && fit.lineCount > 1)
                        { previousStart = raw; continue; }
                        // Legacy UI.Text can prefer an earlier space even when
                        // the closing mark fits. A break AFTER that mark prevents
                        // it from being carried to the next line with later text.
                        int after = raw;
                        while (after < full.Length && Closing.IndexOf(full[after]) >= 0) after++;
                        if (after > raw && after < full.Length && Allowed(full, after, protectedBreaks) &&
                            !insertions.Contains(after) && fit.Populate(full.Substring(previousStart, after - previousStart), settings) && fit.lineCount == 1)
                        { insert = after; break; }
                        for (int p = raw - 1; p > previousStart; p--)
                        {
                            if (full[p - 1] == '\n' || full[p - 1] == '\r') break;
                            if (!char.IsWhiteSpace(full[p]) && Allowed(full, p, protectedBreaks) && !insertions.Contains(p))
                            { insert = p; break; }
                        }
                    }
                    if (insert >= 0) break;
                    previousStart = raw;
                }
                if (insert < 0) break;
                insertions.Add(insert); insertions.Sort(); measured = Prefix(full.Length);
            }
            return true;
        }
        private int RawIndex(int displayed)
        {
            int raw = displayed;
            for (int i = 0; i < insertions.Count; i++) if (insertions[i] + i < displayed) raw--;
            return raw;
        }
        private static bool Allowed(string value, int at, bool[] protectedBreaks)
        {
            if (at <= 0 || at >= value.Length) return true;
            char left = value[at - 1], right = value[at];
            if (protectedBreaks[at] || Opening.IndexOf(left) >= 0 || Closing.IndexOf(right) >= 0) return false;
            if (char.IsHighSurrogate(left) && char.IsLowSurrogate(right)) return false;
            UnicodeCategory category = char.GetUnicodeCategory(right);
            if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark || category == UnicodeCategory.EnclosingMark) return false;
            // Keep each two-character ellipsis/dash together, without treating an
            // arbitrarily long expressive run as one unbreakable word.
            if (left == right && (right == '…' || right == '—'))
            {
                int first = at - 1;
                while (first > 0 && value[first - 1] == right) first--;
                if ((at - first) % 2 != 0) return false;
            }
            return true;
        }
        internal string Prefix(int rawLength)
        {
            if (source == null) return string.Empty;
            int n = Mathf.Clamp(rawLength, 0, source.Length);
            if (insertions.Count == 0) return source.Substring(0, n);
            var value = new StringBuilder(n + insertions.Count); int from = 0;
            foreach (int pos in insertions)
            {
                if (pos >= n) break;
                value.Append(source, from, pos - from); value.Append('\n'); from = pos;
            }
            value.Append(source, from, n - from); return value.ToString();
        }
        public void Dispose() { ((IDisposable)generator).Dispose(); }
    }
}
