using System;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class ManualResistanceLayout
    {
        private static readonly FieldInfo Key = AccessTools.Field(typeof(UI.UITextDataLoader), "key");
        private static readonly FieldInfo Picture = AccessTools.Field(typeof(UI.UIManualScreenPage), "img_screenShot");
        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(UI.UITextDataLoader), "SetText"),
                postfix: new HarmonyMethod(typeof(ManualResistanceLayout), "Bind"));
            harmony.Patch(AccessTools.Method(typeof(TextMeshProUGUI), "GenerateTextMesh"),
                postfix: new HarmonyMethod(typeof(ManualResistanceLayout), "AfterMesh"));
        }
        private static void Bind(UI.UITextDataLoader __instance)
        {
            object key = Key.GetValue(__instance);
            if (Equals(key, "ui_manuals_subsubtitle_2_2_1_3"))
            {
                var attackPage = __instance.GetComponentInParent<UI.UIManualScreenPage>();
                if (attackPage != null)
                    ManualAttackIconLayout.Bind(attackPage.transform, __instance.GetComponent<TextMeshProUGUI>());
                return;
            }
            if (!Equals(key, "ui_manuals_subsubtitle_2_3_10_3")) return;
            var page = __instance.GetComponentInParent<UI.UIManualScreenPage>();
            var text = __instance.GetComponent<TextMeshProUGUI>();
            if (page == null || text == null) return;
            var picture = Picture.GetValue(page) as Image;
            if (picture == null) return;
            var binding = text.GetComponent<ManualResistanceTextBinding>();
            if (binding == null) binding = text.gameObject.AddComponent<ManualResistanceTextBinding>();
            binding.Text = text;
            binding.Picture = picture;
            text.SetVerticesDirty();
        }
        private static void AfterMesh(TextMeshProUGUI __instance)
        {
            var binding = __instance.GetComponent<ManualResistanceTextBinding>();
            if (binding != null && binding.isActiveAndEnabled) binding.AlignRows();
        }
    }

    internal static class ManualTextRows
    {
        internal static bool Capture(TMP_TextInfo info, int expected, int[] starts, int[] ends, bool blankOnly)
        {
            if (info == null || info.characterInfo == null || info.characterCount == 0) return false;
            if (Capture(info, expected, starts, ends, 2)) return true;
            return !blankOnly && Capture(info, expected, starts, ends, 1);
        }
        private static bool Capture(TMP_TextInfo info, int expected, int[] starts, int[] ends, int separator)
        {
            int row = -1, breaks = 0;
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i];
                if (c.character == '\n') { breaks++; continue; }
                if (char.IsWhiteSpace(c.character)) continue;
                if (row < 0 || breaks >= separator)
                {
                    if (++row >= expected) return false;
                    starts[row] = i;
                }
                breaks = 0; ends[row] = i;
            }
            return row == expected - 1;
        }
    }

    // Only this manual's baked icon list needs separate row centres. Move the
    // generated glyphs, not the text data, font metrics, material or TMP children.
    public sealed class ManualResistanceTextBinding : MonoBehaviour
    {
        [SerializeField] internal TextMeshProUGUI Text;
        [SerializeField] internal Image Picture;
        private readonly int[] starts = new int[5], ends = new int[5];
        private string lastRejectedText;
        private readonly float[] shifts = new float[5];
        private float lastFirst, lastStep;
        private bool wasEligible;
        private bool Eligible
        {
            get { return ModSettings.IsChinese && Text != null && Picture != null &&
                Picture.type == Image.Type.Simple && Picture.sprite != null &&
                Picture.overrideSprite == Picture.sprite && Picture.sprite.name == "2310" &&
                Text.fontStyle == FontStyles.Normal; }
        }
        internal float TargetY(int row)
        {
            Rect r = Picture.GetPixelAdjustedRect();
            Vector2 size = Picture.sprite.rect.size;
            if (Picture.preserveAspect && size.x > 0 && size.y > 0)
            {
                float ratio = size.x / size.y;
                if (ratio > r.width / r.height)
                {
                    float h = r.width / ratio;
                    r.y += (r.height - h) * Picture.rectTransform.pivot.y;
                    r.height = h;
                }
                else
                {
                    float w = r.height * ratio;
                    r.x += (r.width - w) * Picture.rectTransform.pivot.x;
                    r.width = w;
                }
            }
            // Original 1662x960 sprite: icon centres spaced 76.5 pixels apart.
            Vector3 point = new Vector3(r.x + r.width * (604f / 1662f),
                r.y + r.height * ((733.5f - 76.5f * row) / 960f), 0);
            return Text.rectTransform.InverseTransformPoint(Picture.rectTransform.TransformPoint(point)).y;
        }
        internal void AlignRows()
        {
            if (!Eligible) return;
            TMP_TextInfo info = Text.textInfo;
            if (info == null || info.lineInfo == null || info.characterInfo == null) return;
            // Count logical entries, not TMP's rendered lines. An entry may wrap.
            if (!ManualTextRows.Capture(info, 5, starts, ends, false))
            { WarnLayout(); return; }
            float pitch = Mathf.Abs(TargetY(1) - TargetY(0));
            for (int row = 0; row < 5; row++)
            {
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                for (int i = starts[row]; i <= ends[row]; i++)
                {
                    TMP_CharacterInfo c = info.characterInfo[i];
                    if (!c.isVisible) continue;
                    if (c.elementType != TMP_TextElementType.Character ||
                        (c.style & (FontStyles.Underline | FontStyles.Strikethrough | FontStyles.Highlight)) != 0) return;
                    min = Mathf.Min(min, c.bottomLeft.y); max = Mathf.Max(max, c.topRight.y);
                }
                if (float.IsInfinity(min) || max - min > pitch * .8f) { WarnLayout(); return; }
                shifts[row] = TargetY(row) - (min + max) * .5f;
            }
            bool changed = false;
            for (int row = 0; row < 5; row++)
            {
                float dy = shifts[row];
                if (Mathf.Abs(dy) < .001f) continue;
                changed = true;
                for (int i = starts[row]; i <= ends[row]; i++)
                {
                    TMP_CharacterInfo c = info.characterInfo[i];
                    if (c.isVisible)
                    {
                        Vector3[] vertices = info.meshInfo[c.materialReferenceIndex].vertices;
                        for (int v = c.vertexIndex; v < c.vertexIndex + 4; v++) vertices[v].y += dy;
                    }
                    c.bottomLeft.y += dy; c.topLeft.y += dy; c.topRight.y += dy; c.bottomRight.y += dy;
                    c.baseLine += dy; c.ascender += dy; c.descender += dy;
                    info.characterInfo[i] = c;
                }
                int firstLine = info.characterInfo[starts[row]].lineNumber;
                int lastLine = info.characterInfo[ends[row]].lineNumber;
                for (int lineIndex = firstLine; lineIndex <= lastLine; lineIndex++)
                {
                    TMP_LineInfo line = info.lineInfo[lineIndex];
                    line.baseline += dy; line.ascender += dy; line.descender += dy;
                    line.lineExtents.min.y += dy; line.lineExtents.max.y += dy;
                    info.lineInfo[lineIndex] = line;
                }
            }
            // TMP's own uploader visits materialCount, preserving legitimate fallback.
            if (changed) Text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
        }
        private void WarnLayout()
        {
            if (lastRejectedText == Text.text) return;
            lastRejectedText = Text.text;
            Debug.LogWarning("[LoRManual] Resistance entries do not fit the five icon rows; check ui_manuals_subsubtitle_2_3_10_3.");
        }
        private void LateUpdate()
        {
            bool eligible = Eligible;
            float first = eligible ? TargetY(0) : 0, step = eligible ? TargetY(1) - first : 0;
            if (Text != null && (eligible != wasEligible || (eligible &&
                (!Mathf.Approximately(first, lastFirst) || !Mathf.Approximately(step, lastStep)))))
                Text.SetVerticesDirty();
            wasEligible = eligible; lastFirst = first; lastStep = step;
        }
        private void OnDisable() { if (Text != null) Text.SetVerticesDirty(); wasEligible = false; }
    }
}
