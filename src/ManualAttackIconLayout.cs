using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class ManualAttackIconLayout
    {
        internal static void Bind(Transform page, TextMeshProUGUI text)
        {
            if (page == null || text == null ||
                page.Find("[Rect]RemarkTexts/[Text]Text (2)") != text.transform) return;
            Transform group = page.Find("[Rect]Arrows");
            if (group == null) return;
            Image slash = FindImage(group, "Image");
            Image pierce = FindImage(group, "Image (1)");
            Image blunt = FindImage(group, "Image (2)");
            if (slash == null || pierce == null || blunt == null) return;
            var binding = page.GetComponent<ManualAttackIconBinding>();
            if (binding == null) binding = page.gameObject.AddComponent<ManualAttackIconBinding>();
            binding.Configure(text, slash.rectTransform, pierce.rectTransform, blunt.rectTransform);
        }

        private static Image FindImage(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            return child == null ? null : child.GetComponent<Image>();
        }
    }

    // These icons are independent Images, unlike the baked resistance diagram.
    // The page owns this state so cloning a Text alone cannot move another page's icons.
    public sealed class ManualAttackIconBinding : MonoBehaviour
    {
        [SerializeField] internal TextMeshProUGUI Text;
        [SerializeField] private RectTransform[] icons = new RectTransform[3];
        [SerializeField] private float[] originalY = new float[3];
        [SerializeField] private float[] writtenY = new float[3];
        [SerializeField] private bool[] applied = new bool[3];
        private readonly float[] minimum = new float[3];
        private readonly float[] maximum = new float[3];
        private bool hasRows;
        private string measuredText;
        private string lastRejectedText;

        internal void Configure(TextMeshProUGUI text, RectTransform slash,
            RectTransform pierce, RectTransform blunt)
        {
            Restore();
            Text = text;
            icons[0] = slash; icons[1] = pierce; icons[2] = blunt;
            hasRows = false;
            Text.SetVerticesDirty();
        }

        private void OnEnable()
        {
            // Serialized baselines belong to the clone too. Restore inherited offsets
            // before measuring its own mesh; never treat our written positions as native.
            Restore(); hasRows = false;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            if (Text != null) Text.SetVerticesDirty();
        }

        private void OnTextChanged(Object changed)
        {
            if (changed != Text || !isActiveAndEnabled) return;
            hasRows = CaptureRows();
            if (!hasRows && ModSettings.IsChinese && Text != null && !string.IsNullOrEmpty(Text.text) &&
                lastRejectedText != Text.text)
            {
                lastRejectedText = Text.text;
                Debug.LogWarning("[LoRManual] Attack icons need introduction plus three descriptions; check ui_manuals_subsubtitle_2_2_1_3.");
            }
            measuredText = Text == null ? null : Text.text;
            AlignIcons();
        }

        private bool CaptureRows()
        {
            if (Text == null || !Text.transform.IsChildOf(transform) || Text.isTextTruncated) return false;
            TMP_TextInfo info = Text.textInfo;
            if (info == null || info.characterInfo == null || info.characterCount == 0) return false;
            for (int i = 0; i < 3; i++)
            { minimum[i] = float.PositiveInfinity; maximum[i] = float.NegativeInfinity; }
            int paragraph = -1, newlines = 0;
            // Four paragraphs: introduction, Slash, Pierce, Blunt. Soft wrapping
            // adds no newline character, so all lines of one description stay together.
            for (int i = 0; i < info.characterCount; i++)
            {
                TMP_CharacterInfo c = info.characterInfo[i];
                if (c.character == '\n') { newlines++; continue; }
                if (char.IsWhiteSpace(c.character)) continue;
                if (paragraph < 0 || newlines >= 2) paragraph++;
                newlines = 0;
                if (paragraph > 3) return false;
                if (paragraph == 0 || !c.isVisible) continue;
                int row = paragraph - 1;
                minimum[row] = Mathf.Min(minimum[row], c.bottomLeft.y);
                maximum[row] = Mathf.Max(maximum[row], c.topRight.y);
            }
            if (paragraph != 3) return false;
            for (int i = 0; i < 3; i++)
                if (float.IsInfinity(minimum[i]) || float.IsNaN(minimum[i]) ||
                    float.IsNaN(maximum[i]) || maximum[i] <= minimum[i]) return false;
            return true;
        }

        internal void AlignIcons()
        {
            if (!ModSettings.IsChinese || !hasRows || Text == null || !Text.isActiveAndEnabled ||
                !Text.transform.IsChildOf(transform) || Text.text != measuredText)
            { Restore(); return; }
            // The ordinary TMP rebuild will publish fresh measurements. Do not force
            // a rebuild or reposition from stale metrics while text is changing.
            if (Text.havePropertiesChanged) return;
            for (int i = 0; i < 3; i++)
                if (icons[i] == null || !icons[i].IsChildOf(transform) || icons[i].parent == null ||
                    Mathf.Abs(icons[i].parent.lossyScale.y) < .0001f ||
                    Mathf.Abs(Text.transform.lossyScale.y) < .0001f)
                { Restore(); return; }
            for (int i = 0; i < 3; i++)
            {
                RectTransform icon = icons[i];
                Vector2 position = icon.anchoredPosition;
                if (!applied[i] || !Mathf.Approximately(position.y, writtenY[i]))
                    originalY[i] = position.y;
                Vector3 target = Text.rectTransform.TransformPoint(
                    new Vector3(0, (minimum[i] + maximum[i]) * .5f, 0));
                float targetY = icon.parent.InverseTransformPoint(target).y;
                float centerY = icon.parent.InverseTransformPoint(icon.TransformPoint(icon.rect.center)).y;
                writtenY[i] = position.y + targetY - centerY;
                if (Mathf.Abs(position.y - writtenY[i]) > .001f)
                { position.y = writtenY[i]; icon.anchoredPosition = position; }
                applied[i] = true;
            }
        }

        private void Restore()
        {
            for (int i = 0; i < 3; i++)
            {
                RectTransform icon = icons[i];
                if (applied[i] && icon != null && icon.IsChildOf(transform))
                {
                    Vector2 position = icon.anchoredPosition;
                    if (Mathf.Approximately(position.y, writtenY[i]))
                    { position.y = originalY[i]; icon.anchoredPosition = position; }
                }
                applied[i] = false;
            }
        }

        // Only three cached paragraph bounds on this page; no per-frame text scan,
        // allocation, material changes or global object cache.
        private void LateUpdate() { AlignIcons(); }
        private void OnDisable()
        { TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged); Restore(); hasRows = false; }
        private void OnDestroy()
        { TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged); Restore(); }
    }
}
