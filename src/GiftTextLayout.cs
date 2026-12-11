using System;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class GiftTextLayout
    {
        private static readonly FieldInfo Description = AccessTools.Field(typeof(UI.UIGiftInvenSlot), "txt_desc");
        private static readonly FieldInfo Condition = AccessTools.Field(typeof(UI.UIGiftInvenSlot), "txt_getcondition");

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(UI.UIGiftInvenSlot), "SetData"),
                postfix: new HarmonyMethod(typeof(GiftTextLayout), "AfterData"));
        }

        private static void AfterData(UI.UIGiftInvenSlot __instance)
        {
            var description = Description.GetValue(__instance) as TextMeshProUGUI;
            var condition = Condition.GetValue(__instance) as TextMeshProUGUI;
            TextMeshProUGUI label = null;
            foreach (var text in __instance.GetComponentsInChildren<TextMeshProUGUI>(true))
                if (text.name == "[Text]AcquisitionCondition") { label = text; break; }
            if (description == null || condition == null || label == null) return;
            var binding = __instance.GetComponent<GiftTextLayoutBinding>();
            if (binding == null) binding = __instance.gameObject.AddComponent<GiftTextLayoutBinding>();
            binding.Bind(description, label, condition);
        }
    }

    public sealed class GiftTextLayoutBinding : MonoBehaviour
    {
        [Serializable]
        private sealed class TextState
        {
            [SerializeField] internal TextMeshProUGUI Text;
            [SerializeField] internal Vector2 Position, Size;
            [SerializeField] internal float FontSize, Minimum, Maximum;
            [SerializeField] internal bool Auto;
            [SerializeField] internal TextAlignmentOptions Alignment;
            [NonSerialized] internal string LastText;
            [NonSerialized] internal float LastWidth;
            [NonSerialized] internal TMP_FontAsset LastFont;
            [NonSerialized] internal bool LastActive;

            internal TextState(TextMeshProUGUI text)
            {
                Text = text;
                Position = text.rectTransform.anchoredPosition;
                Size = text.rectTransform.sizeDelta;
                FontSize = text.fontSize;
                Minimum = text.enableAutoSizing ? text.fontSizeMin : text.fontSize;
                Maximum = text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
                Auto = text.enableAutoSizing;
                Alignment = text.alignment;
            }

            internal void Restore()
            {
                if (Text == null) return;
                Text.rectTransform.anchoredPosition = Position;
                Text.rectTransform.sizeDelta = Size;
                Text.enableAutoSizing = Auto;
                Text.fontSize = FontSize;
                Text.alignment = Alignment;
            }

            internal void Remember()
            {
                LastText = Text.text;
                LastWidth = Text.rectTransform.rect.width;
                LastFont = Text.font;
                LastActive = Text.gameObject.activeInHierarchy;
            }

            internal bool Changed()
            {
                return Text != null && (LastText != Text.text || LastFont != Text.font ||
                    LastActive != Text.gameObject.activeInHierarchy ||
                    !Mathf.Approximately(LastWidth, Text.rectTransform.rect.width));
            }
        }

        [SerializeField] private TextState[] rows;
        [SerializeField] private bool applied;
        private string lastLanguage;
        private readonly Vector3[] corners = new Vector3[4];
        private readonly float[] heights = new float[3];
        private readonly float[] scales = new float[3];
        private bool dirty;

        internal void Bind(TextMeshProUGUI description, TextMeshProUGUI label, TextMeshProUGUI condition)
        {
            if (rows == null)
                rows = new[] { new TextState(description), new TextState(label), new TextState(condition) };
            dirty = true;
            Reflow();
        }

        private void LateUpdate()
        {
            if (rows == null) return;
            if (dirty || lastLanguage != TextDataModel.CurrentLanguage ||
                rows[0].Changed() || rows[1].Changed() || rows[2].Changed()) Reflow();
        }

        private void Reflow()
        {
            dirty = false;
            Restore();
            lastLanguage = TextDataModel.CurrentLanguage;
            if (ModSettings.IsChinese && rows != null && rows[0].Text != null &&
                rows[1].Text != null && rows[2].Text != null) Arrange();
            if (rows != null)
                foreach (var row in rows) if (row.Text != null) row.Remember();
        }

        private void Arrange()
        {
            float top = float.MinValue, bottom = float.MaxValue;
            int visible = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                RectTransform rect = rows[i].Text.rectTransform;
                rect.GetWorldCorners(corners);
                top = Mathf.Max(top, transform.InverseTransformPoint(corners[1]).y);
                bottom = Mathf.Min(bottom, transform.InverseTransformPoint(corners[0]).y);
                scales[i] = Mathf.Abs(transform.InverseTransformVector(rect.TransformVector(Vector3.up)).y);
                if (scales[i] < 0.0001f) return;
                if (rows[i].Text.gameObject.activeInHierarchy && !string.IsNullOrEmpty(rows[i].Text.text)) visible++;
            }
            if (visible == 0 || top <= bottom) return;
            float gap = 6f * scales[0];
            float available = top - bottom - gap * (visible - 1);
            if (Measure(1f) > available)
            {
                foreach (var row in rows) row.Restore();
                return;
            }
            float shrink = 0f;
            if (Measure(0f) > available)
            {
                float low = 0f, high = 1f;
                for (int pass = 0; pass < 8; pass++)
                {
                    float middle = (low + high) * 0.5f;
                    if (Measure(middle) <= available) high = middle;
                    else low = middle;
                }
                shrink = high;
            }
            Measure(shrink);
            float cursor = top;
            for (int i = 0; i < rows.Length; i++)
            {
                var text = rows[i].Text;
                if (!text.gameObject.activeInHierarchy || string.IsNullOrEmpty(text.text)) continue;
                text.alignment = TextAlignmentOptions.TopLeft;
                RectTransform rect = text.rectTransform;
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, heights[i]);
                rect.GetWorldCorners(corners);
                float currentTop = transform.InverseTransformPoint(corners[1]).y;
                rect.position += transform.TransformVector(Vector3.up * (cursor - currentTop));
                cursor -= heights[i] * scales[i] + gap;
            }
            applied = true;
        }

        private float Measure(float shrink)
        {
            float total = 0f;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                row.Text.enableAutoSizing = false;
                row.Text.fontSize = Mathf.Lerp(row.Maximum, row.Minimum, shrink);
                heights[i] = 0f;
                if (!row.Text.gameObject.activeInHierarchy || string.IsNullOrEmpty(row.Text.text)) continue;
                heights[i] = row.Text.GetPreferredValues(row.Text.text,
                    row.Text.rectTransform.rect.width, Mathf.Infinity).y + row.Text.fontSize * 0.05f;
                total += heights[i] * scales[i];
            }
            return total;
        }

        private void Restore()
        {
            if (!applied || rows == null) return;
            foreach (var row in rows) row.Restore();
            applied = false;
        }

        private void OnEnable() { dirty = true; }
        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); }
    }
}
