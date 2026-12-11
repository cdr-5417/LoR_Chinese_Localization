using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace LorTextOverrideTest
{
    internal static class PassiveViewportMargins
    {
        internal static bool Apply(TextMeshProUGUI text, bool chinese)
        {
            if (text == null) return false;
            var state = text.GetComponent<PassiveViewportMarginState>();
            if (state == null)
            {
                if (!chinese) return false;
                state = text.gameObject.AddComponent<PassiveViewportMarginState>();
            }
            state.Text = text;
            if (state.Parent != text.transform.parent)
            {
                Restore(state);
                state.Original = text.margin;
                state.Parent = text.transform.parent;
                state.Mask = null;
                state.RectMask = null;
                for (Transform parent = state.Parent; parent != null; parent = parent.parent)
                {
                    state.Mask = parent.GetComponent<Mask>();
                    state.RectMask = parent.GetComponent<RectMask2D>();
                    if (state.Mask != null || state.RectMask != null) break;
                }
            }
            if (!state.Applied || text.margin != state.Written) state.Original = text.margin;
            RectTransform viewport = state.Mask != null && state.Mask.isActiveAndEnabled ? state.Mask.rectTransform :
                state.RectMask != null && state.RectMask.isActiveAndEnabled ? state.RectMask.rectTransform : null;
            if (!chinese || viewport == null) return Restore(state);
            viewport.GetWorldCorners(state.Corners);
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                float x = text.rectTransform.InverseTransformPoint(state.Corners[i]).x;
                left = Mathf.Min(left, x); right = Mathf.Max(right, x);
            }
            Rect rect = text.rectTransform.rect;
            Vector4 margin = state.Original;
            margin.x = Mathf.Max(margin.x, left - rect.xMin + 1f);
            margin.z = Mathf.Max(margin.z, rect.xMax - right + 1f);
            if (rect.width - margin.x - margin.z < text.fontSize * 2f) return Restore(state);
            state.Written = margin;
            state.Applied = true;
            if ((text.margin - margin).sqrMagnitude < .0001f) return false;
            text.margin = margin;
            return true;
        }

        private static bool Restore(PassiveViewportMarginState state)
        {
            var text = state.Text;
            bool changed = text != null && state.Applied && text.margin == state.Written && text.margin != state.Original;
            if (changed) text.margin = state.Original;
            state.Applied = false;
            return changed;
        }
        internal static void Release(TextMeshProUGUI text)
        {
            if (text == null) return;
            var state = text.GetComponent<PassiveViewportMarginState>();
            if (state != null) Release(state);
        }
        internal static void Release(PassiveViewportMarginState state)
        {
            Restore(state);
            state.Parent = null; state.Mask = null; state.RectMask = null;
        }
    }

    // Unity clones these baseline fields with the text. No static object cache.
    public sealed class PassiveViewportMarginState : MonoBehaviour
    {
        [SerializeField] internal TextMeshProUGUI Text;
        [SerializeField] internal Vector4 Original, Written;
        [SerializeField] internal bool Applied;
        internal Transform Parent;
        internal Mask Mask;
        internal RectMask2D RectMask;
        internal readonly Vector3[] Corners = new Vector3[4];
        private void OnDisable() { PassiveViewportMargins.Release(this); }
        private void OnDestroy() { PassiveViewportMargins.Release(this); }
    }
}
