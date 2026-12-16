using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using LoROptionLocalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace LorTextOverrideTest
{
    internal enum SettingsPlacement { Pending, Inline, Popup }

    public sealed class FirstOpenOptionPlacement : MonoBehaviour
    {
        internal static SettingsPlacement Placement { get; private set; }
        private bool _queued;

        internal static void OnOpen(UI.UIOptionWindow window)
        {
            if (window == null || !window.isActiveAndEnabled) return;
            if (Placement != SettingsPlacement.Pending) { Refresh(window); return; }
            var watcher = window.GetComponent<FirstOpenOptionPlacement>();
            if (watcher == null) watcher = window.gameObject.AddComponent<FirstOpenOptionPlacement>();
            if (!watcher._queued)
            {
                watcher._queued = true;
                watcher.StartCoroutine(watcher.ResolveAfterLayout(window));
            }
        }

        private IEnumerator ResolveAfterLayout(UI.UIOptionWindow window)
        {
            // Let the Open postfixes and the first normal Canvas layout finish. No forced canvas rebuild.
            yield return null;
            _queued = false;
            if (window == null || !window.isActiveAndEnabled) yield break;
            if (Placement != SettingsPlacement.Pending) { Refresh(window); yield break; }

            var timer = Stopwatch.StartNew();
            Component occupant = null;
            try
            {
                var language = ModOptionUiPatches.GetLanguageDropdown(window);
                var label = language == null ? null : InlineModOptionUiBehaviour.FindFixedLabelTemplate(language);
                if (language == null || label == null) Placement = SettingsPlacement.Popup;
                else
                {
                    occupant = SettingsOverlap.FindOccupant(window, language, label);
                    Placement = occupant == null ? SettingsPlacement.Inline : SettingsPlacement.Popup;
                }
            }
            catch (Exception error)
            {
                Placement = SettingsPlacement.Popup;
                Debug.LogWarning("[LoROptions] First layout check failed; using popup: " + error.Message);
            }
            double scan = timer.Elapsed.TotalMilliseconds;
            Refresh(window);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[LoROptions] First settings layout: mode={0}; overlap={1}; scan={2:F2} ms; with controls={3:F2} ms",
                Placement, occupant == null ? "none" : occupant.name, scan, timer.Elapsed.TotalMilliseconds));
        }

        private void OnDisable()
        {
            if (_queued) StopAllCoroutines();
            _queued = false;
        }

        internal static void Refresh(UI.UIOptionWindow window)
        {
            if (window == null || !window.isActiveAndEnabled) return;
            if (Placement == SettingsPlacement.Inline) InlineModOptionUiBehaviour.Ensure(window).Refresh();
            if (Placement == SettingsPlacement.Popup) ModOptionUiBehaviour.Ensure(window).Refresh();
        }
    }

    internal static class SettingsOverlap
    {
        // Same offsets as the stock-style layout. Keep label and dropdown in the same region.
        internal static readonly float[] RowOffsets = { -58f, -123f, -188f };

        internal static Component FindOccupant(UI.UIOptionWindow window, TMP_Dropdown language, TextMeshProUGUI label)
        {
            Transform reference = window.transform;
            var corners = new Vector3[4];
            var drop = (RectTransform)language.transform;
            var labelRect = label.rectTransform;
            var planned = new Rect[2 * RowOffsets.Length + 1];
            for (int i = 0; i < RowOffsets.Length; i++)
            {
                planned[i * 2] = Bounds(drop, reference, corners, RowOffsets[i]);
                planned[i * 2 + 1] = Bounds(labelRect, reference, corners, RowOffsets[i]);
            }
            // The shortcut is text only. Count the space it uses, not the former 720-wide label box.
            Rect hint = Bounds(labelRect, reference, corners, -253f);
            float preferred = label.GetPreferredValues(OptionUiStrings.Current.Shortcut).x;
            var right = reference.InverseTransformVector(labelRect.TransformVector(new Vector3(preferred, 0f))).x;
            hint.width = Mathf.Clamp(Mathf.Abs(right), hint.width, 470f);
            planned[planned.Length - 1] = hint;

            // Check scroll viewports before individual controls. Their content may extend far
            // outside what is visible, so children of a scroll viewport don't count separately.
            foreach (var scroll in window.GetComponentsInChildren<ScrollRect>(false))
            {
                if (!scroll.isActiveAndEnabled || scroll.transform.IsChildOf(language.transform)) continue;
                var rect = scroll.viewport != null && scroll.viewport.gameObject.activeInHierarchy
                    ? scroll.viewport : scroll.transform as RectTransform;
                if (rect != null && OccupiesAny(Bounds(rect, reference, corners, 0f), planned)) return scroll;
            }
            foreach (var control in window.GetComponentsInChildren<Selectable>(false))
            {
                if (!control.isActiveAndEnabled || control == language ||
                    control.transform.IsChildOf(language.transform)) continue;
                // Stock UIOptionWindow's full-window controller navigation
                // wrapper is a Selectable, but draws no settings row.
                if (control.transform.parent == window.transform &&
                    control.name == "[Xbox]SelectablePanel") continue;
                var scroll = control.GetComponentInParent<ScrollRect>();
                if (scroll != null && scroll.isActiveAndEnabled) continue;
                var rect = control.transform as RectTransform;
                if (rect != null && OccupiesAny(Bounds(rect, reference, corners, 0f), planned)) return control;
            }
            return null;
        }

        private static Rect Bounds(RectTransform rect, Transform reference, Vector3[] corners, float y)
        {
            rect.GetWorldCorners(corners);
            Vector3 offset = rect.parent == null ? Vector3.zero : rect.parent.TransformVector(new Vector3(0f, y));
            var pt = reference.InverseTransformPoint(corners[0] + offset);
            float xMin = pt.x, yMin = pt.y, xMax = pt.x, yMax = pt.y;
            for (int i = 1; i < corners.Length; i++)
            {
                pt = reference.InverseTransformPoint(corners[i] + offset);
                xMin = Mathf.Min(xMin, pt.x); xMax = Mathf.Max(xMax, pt.x);
                yMin = Mathf.Min(yMin, pt.y); yMax = Mathf.Max(yMax, pt.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private static bool OccupiesAny(Rect box, Rect[] planned)
        {
            foreach (var row in planned)
            {
                float overlapX = Mathf.Min(row.xMax, box.xMax) - Mathf.Max(row.xMin, box.xMin);
                float overlapY = Mathf.Min(row.yMax, box.yMax) - Mathf.Max(row.yMin, box.yMin);
                if (overlapX >= 8f && overlapY >= 6f) return true;
            }
            return false;
        }
    }
}
