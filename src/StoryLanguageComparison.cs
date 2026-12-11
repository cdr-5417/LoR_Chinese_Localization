using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml.Serialization;
using HarmonyLib;
using LoROptionLocalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LorStoryLanguageComparison
{
    public sealed class Initializer : ModInitializer
    {
        public override void OnInitializeMod()
        {
            Harmony harmony = new Harmony("LorTextOverride.StoryLanguageComparison");
            MethodInfo display = AccessTools.Method(
                typeof(StoryScene.StoryManager), "DisplayDialog",
                new[] { typeof(WorkParser.Dialog) });
            if (display != null)
                harmony.Patch(display, prefix: new HarmonyMethod(
                    typeof(StoryComparisonController), "CaptureDialog")
                    { priority = Priority.Last });

            MethodInfo showLog = AccessTools.Method(typeof(DialogLogManager), "Show");
            if (showLog != null)
                harmony.Patch(showLog, postfix: new HarmonyMethod(
                    typeof(StoryComparisonController), "OnDialogLogShown")
                    { priority = Priority.Last });

            Type optionType = typeof(UI.UIOptionWindow);
            MethodInfo init = AccessTools.Method(optionType, "Init");
            MethodInfo open = AccessTools.Method(optionType, "Open");
            if (init != null)
                harmony.Patch(init, postfix: new HarmonyMethod(
                    typeof(ShortcutOptionLine), "EnsurePostfix"));
            if (open != null)
                harmony.Patch(open, postfix: new HarmonyMethod(
                    typeof(ShortcutOptionLine), "EnsurePostfix"));

            StoryComparisonController.Ensure();
            Debug.Log("[LoRStoryCompare] F6 story-language comparison installed.");
        }
    }

    internal enum ComparisonMode
    {
        Off,
        Korean,
        OfficialChinese,
        Japanese,
        English
    }

    public sealed class StoryComparisonController : MonoBehaviour
    {
        private static StoryComparisonController _instance;
        private static readonly Dictionary<string, Dictionary<string, WorkParser.Dialog>> Caches =
            new Dictionary<string, Dictionary<string, WorkParser.Dialog>>(
                StringComparer.OrdinalIgnoreCase);
        private static readonly MethodInfo GetKeyMethod = FindGetKeyMethod();
        private static readonly FieldInfo RectTextdialogField = AccessTools.Field(typeof(StoryScene.StoryManager), "rect_Textdialog");

        private static readonly FieldInfo DialogLogManagerField = AccessTools.Field(
            typeof(StoryScene.StoryManager), "dialogLogManager");

        private ComparisonMode _mode;
        private StoryScene.StoryManager _manager;
        private WorkParser.Dialog _currentDialog;
        private string _currentKey;
        private GameObject _panel;
        private Text _languageLabel;
        private Text _name;
        private Text _title;
        private Text _content;
        private RectTransform _viewport;
        private ScrollRect _scroll;
        private Image _scrollTarget;
        private bool _dirty;
        private readonly Vector3[] _corners = new Vector3[4];
        private Rect _lastDialogBounds;
        private Rect _lastCanvasBounds;
        private bool _layoutValid;

        internal static void Ensure()
        {
            if (_instance != null) return;
            GameObject host = new GameObject("LoRTextOverride.StoryLanguageComparison");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<StoryComparisonController>();
        }

        // Runs after the main translation prefix, so dialog is already the
        // version selected by the Mod-translation switch.
        private static void CaptureDialog(
            StoryScene.StoryManager __instance, WorkParser.Dialog __0)
        {
            Ensure();
            _instance._manager = __instance;
            _instance._currentDialog = __0;
            _instance._currentKey = FindKnownKey(__0) ?? FindStructuralKey(__0);
            _instance._dirty = true;
        }

        private DialogLogManager CurrentDialogLog()
        {
            return _manager == null || DialogLogManagerField == null ? null :
                DialogLogManagerField.GetValue(_manager) as DialogLogManager;
        }

        private bool IsDialogLogOpen()
        {
            DialogLogManager log = CurrentDialogLog();
            return log != null && log.IsLogOpened;
        }

        private static void OnDialogLogShown(DialogLogManager __instance)
        {
            // Show can run after our LateUpdate. Hide immediately so the comparison
            // never renders over the log for that frame; unrelated story logs are ignored.
            if (_instance != null && __instance != null &&
                _instance.CurrentDialogLog() == __instance && __instance.IsLogOpened)
                _instance.SuspendOverlay();
        }

        private void SuspendOverlay()
        {
            SetPanelActive(false);
            // Keep the selected language and cached UI, but refresh on resume even if
            // the same dialog object is still current. Hide may trigger native AutoSkip,
            // so restoration belongs in LateUpdate, after checking VisibleDialog.
            _dirty = true;
            _layoutValid = false;
        }

        private void Update()
        {
            if (_manager == null || !_manager.isActiveAndEnabled || IsDialogLogOpen())
            {
                SuspendOverlay();
                return;
            }
            if (_panel != null && _panel.activeSelf)
            {
                if (_manager == null || !_manager.isActiveAndEnabled)
                    SuspendOverlay();
            }
            if (!Input.GetKeyDown(KeyCode.F6)) return;
            _mode = (ComparisonMode)(((int)_mode + 1) % 5);
            _dirty = true;
        }

        private void LateUpdate()
        {
            if (_manager == null || !_manager.isActiveAndEnabled || IsDialogLogOpen())
            {
                SuspendOverlay();
                if (_manager == null) { _currentDialog = null; _currentKey = null; }
                return;
            }
            if (_mode == ComparisonMode.Off)
            {
                SuspendOverlay();
                return;
            }
            if (VisibleDialogMethod != null) {
                var shown=VisibleDialogMethod.Invoke(null,new object[]{_manager}) as WorkParser.Dialog;
                if (!ReferenceEquals(shown,_currentDialog)) {
                    _currentDialog=shown; _currentKey=FindKnownKey(shown) ?? FindStructuralKey(shown); _dirty=true;
                }
            }
            if (_dirty) { _dirty = false; RefreshOverlay(); _layoutValid = false; }
            if (_panel == null || !_panel.activeSelf) return;
            UpdateLayout();
            if (_scroll != null && _scrollTarget.raycastTarget)
            {
                float direction = (Input.GetKey(KeyCode.PageUp) ? 1f : 0f) -
                    (Input.GetKey(KeyCode.PageDown) ? 1f : 0f);
                if (direction != 0f) _scroll.verticalNormalizedPosition =
                    Mathf.Clamp01(_scroll.verticalNormalizedPosition + direction * Time.unscaledDeltaTime);
            }
        }

        private void RefreshOverlay()
        {
            if (_manager == null || !_manager.isActiveAndEnabled || IsDialogLogOpen())
            {
                SuspendOverlay();
                return;
            }
            if (_mode == ComparisonMode.Off || _manager == null ||
                _currentDialog == null || string.IsNullOrEmpty(_currentKey))
            {
                SetPanelActive(false);
                return;
            }

            EnsurePanel();
            if (_panel == null) return;

            string locale = GetLocale(_mode);
            WorkParser.Dialog translated;
            Dictionary<string, WorkParser.Dialog> cache = GetCache(locale);

            bool monologue = _currentDialog != null && (
                string.Equals(_currentDialog.Teller, "NONE", StringComparison.Ordinal) ||
                string.Equals(_currentDialog.Teller, "Monologue", StringComparison.Ordinal));

            if (!cache.TryGetValue(_currentKey, out translated) || translated == null)
            {
                ApplyFont("cn"); // Missing-line message uses the complete Chinese story font.
                string missing = LoRTextSupport.ChineseLocale.IsTraditional(TextDataModel.CurrentLanguage)
                    ? "未找到對應句" : "未找到对应句";
                _languageLabel.text = GetModeLabel(_mode);
                _name.text = string.Empty;
                _title.text = string.Empty;
                if(SetDisplayTextMethod!=null)SetDisplayTextMethod.Invoke(null,new object[]{_content,missing});
                else _content.text = missing;
                _content.alignment = monologue ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
                SetPanelActive(true);
                return;
            }

            ApplyFont(locale);
            _languageLabel.text = GetModeLabel(_mode);

            bool transMonologue = string.Equals(translated.Teller, "NONE",
                    StringComparison.Ordinal) ||
                string.Equals(translated.Teller, "Monologue",
                    StringComparison.Ordinal);

            _name.text = transMonologue ? string.Empty : (translated.Teller ?? string.Empty);
            _title.text = transMonologue ? string.Empty : (translated.Title ?? string.Empty);
            if(SetDisplayTextMethod!=null)SetDisplayTextMethod.Invoke(null,new object[]{_content,translated.Content??string.Empty});
            else _content.text = translated.Content ?? string.Empty;
            _content.alignment = transMonologue ? TextAnchor.UpperCenter : TextAnchor.UpperLeft;
            _content.lineSpacing = string.Equals(locale, "jp",
                StringComparison.OrdinalIgnoreCase) ? 1.25f : 1.35f;
            SetPanelActive(true);
        }

        private void UpdateLayout()
        {
            RectTransform dialog = RectTextdialogField == null ? null :
                RectTextdialogField.GetValue(_manager) as RectTransform;
            RectTransform panel = _panel.GetComponent<RectTransform>();
            RectTransform canvas = panel.parent as RectTransform;
            if (dialog == null || canvas == null) return;
            dialog.GetWorldCorners(_corners);
            Vector2 min = canvas.InverseTransformPoint(_corners[0]);
            Vector2 max = min;
            for (int i = 1; i < 4; i++)
            {
                Vector2 point = canvas.InverseTransformPoint(_corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            Rect bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            Rect screen = canvas.rect;
            if (_layoutValid && bounds == _lastDialogBounds && screen == _lastCanvasBounds) return;
            _lastDialogBounds = bounds;
            _lastCanvasBounds = screen;
            _layoutValid = true;

            float width = Mathf.Max(1f, Mathf.Min(bounds.width * 0.80f, screen.width - 32f));
            float textWidth = Mathf.Max(1f, width * 0.81f);
            _content.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,textWidth);
            // Force this panel's plan before measuring height; its width differs from the story body.
            if(SetDisplayTextMethod!=null && _currentDialog!=null) {
                WorkParser.Dialog layoutDialog;
                if(GetCache(GetLocale(_mode)).TryGetValue(_currentKey,out layoutDialog))
                    SetDisplayTextMethod.Invoke(null,new object[]{_content,layoutDialog.Content??string.Empty});
            }
            var settings = _content.GetGenerationSettings(new Vector2(textWidth, 0f));
            float textHeight = Mathf.Ceil(_content.cachedTextGeneratorForLayout
                .GetPreferredHeight(_content.text, settings) / _content.pixelsPerUnit);
            float desiredHeight = Mathf.Max(180f, textHeight + 100f);
            float above = screen.yMax - 16f - (bounds.yMax + 16f);
            float below = bounds.yMin - 16f - (screen.yMin + 16f);
            bool placeAbove = above >= Mathf.Min(desiredHeight, 180f) || above >= below;
            float available = Mathf.Max(1f, placeAbove ? above : below);
            float height = Mathf.Min(desiredHeight, available);
            float bottom = placeAbove ? bounds.yMax + 16f : bounds.yMin - 16f - height;
            bottom = Mathf.Clamp(bottom, screen.yMin + 16f,
                Mathf.Max(screen.yMin + 16f, screen.yMax - 16f - height));
            float x = Mathf.Clamp(bounds.center.x, screen.xMin + 16f + width * 0.5f,
                screen.xMax - 16f - width * 0.5f);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0f);
            panel.sizeDelta = new Vector2(width, height);
            panel.localPosition = new Vector3(x, bottom, 0f);

            TopRect(_title.rectTransform, width * 0.04f, 6f, width * 0.72f, 24f);
            TopRect(_name.rectTransform, width * 0.04f, 30f, width * 0.72f, 36f);
            float viewportHeight = Mathf.Max(1f, height - 100f);
            TopRect(_viewport, width * 0.09f, 70f, textWidth, viewportHeight);
            TopRect(_content.rectTransform, 0f, 0f, textWidth, Mathf.Max(textHeight, viewportHeight));
            TopRect(_languageLabel.rectTransform, width * 0.45f, height - 26f, width * 0.51f, 22f);
            bool overflow = textHeight > viewportHeight + 1f;
            _scrollTarget.raycastTarget = overflow;
            _scroll.enabled = overflow;
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = 1f;
            _languageLabel.text = GetModeLabel(_mode) + (overflow ? "  PgUp/PgDn" : "");
        }

        private static void TopRect(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        private void EnsurePanel()
        {
            if (_manager == null || _manager.txtCurDialog == null || _manager.txtCurName == null || _manager.txtCurDesc == null) return;
            Canvas canvas = _manager.txtCurDialog.canvas;
            if (canvas == null) return;
            if (_panel != null && _panel.transform.IsChildOf(canvas.transform))
            {
                _panel.transform.SetAsLastSibling();
                return;
            }
            if (_panel != null) Destroy(_panel);

            // Build only clean, script-free UI objects. Cloning the original
            // dialogue hierarchy also cloned live scripts and decorative
            // children, which could keep invalid references after reparenting.
            _panel = new GameObject("LoR Story Language Comparison", typeof(RectTransform));
            RectTransform panelRect = _panel.GetComponent<RectTransform>();
            panelRect.SetParent(canvas.transform, false);

            GameObject band = new GameObject(
                "LoR Compare Subtitle Band", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(HorizontalFadeBand));
            RectTransform bandRect = band.GetComponent<RectTransform>();
            bandRect.SetParent(panelRect, false);
            bandRect.anchorMin = Vector2.zero;
            bandRect.anchorMax = Vector2.one;
            bandRect.offsetMin = Vector2.zero;
            bandRect.offsetMax = Vector2.zero;
            bandRect.localScale = Vector3.one;
            HorizontalFadeBand fade = band.GetComponent<HorizontalFadeBand>();
            fade.color = new Color(0.008f, 0.010f, 0.014f, 0.58f);
            fade.raycastTarget = false;

            // Preserve the existing height, three-line layout, and font sizes.
            // The language tag is status text rather than an ornament.
            _languageLabel = CreateText(
                _manager.txtCurName, "Language", new Vector2(0.80f, 0.05f),
                new Vector2(0.96f, 0.25f), 15, TextAnchor.LowerRight,
                new Color32(166, 170, 178, 155));
            _languageLabel.fontStyle = FontStyle.Normal;

            _name = CreateText(
                _manager.txtCurName, "Name", new Vector2(0.04f, 0.78f),
                new Vector2(0.45f, 0.94f), 28, TextAnchor.MiddleLeft,
                new Color32(239, 194, 129, 255));
            _name.fontStyle = FontStyle.Normal;

            _title = CreateText(
                _manager.txtCurDesc, "Title", new Vector2(0.04f, 0.96f),
                new Vector2(0.45f, 1.14f), 16, TextAnchor.MiddleLeft,
                new Color32(205, 205, 205, 255));
            AddTitleLegibility(_title);

            _content = CreateText(
                _manager.txtCurDialog, "Content", new Vector2(0.09f, 0.25f),
                new Vector2(0.90f, 0.76f), 24, TextAnchor.UpperLeft,
                Color.white);
            _content.fontStyle = FontStyle.Normal;

            GameObject viewport = new GameObject("LoR Compare Viewport",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
            _viewport = viewport.GetComponent<RectTransform>();
            _viewport.SetParent(panelRect, false);
            _scrollTarget = viewport.GetComponent<Image>();
            _scrollTarget.color = Color.clear;
            _scrollTarget.raycastTarget = false;
            _content.rectTransform.SetParent(_viewport, false);
            _scroll = viewport.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content.rectTransform;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.inertia = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
            _layoutValid = false;

            _panel.transform.SetAsLastSibling();
        }

        private static void AddTitleLegibility(Text title)
        {
            if (title == null) return;
            Shadow shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.52f);
            shadow.effectDistance = new Vector2(1.4f, -1.4f);
            shadow.useGraphicAlpha = true;
            Outline outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.88f);
            outline.effectDistance = new Vector2(0.75f, -0.75f);
            outline.useGraphicAlpha = true;
        }

        private Text CreateText(
            Text template, string name, Vector2 anchorMin, Vector2 anchorMax,
            int fontSize, TextAnchor alignment, Color color)
        {
            GameObject clone = new GameObject(
                "LoR Compare " + name,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            clone.transform.SetParent(_panel.transform, false);
            Text text = clone.GetComponent<Text>();
            RectTransform rect = text.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity; // Reset rotation!
            rect.localEulerAngles = Vector3.zero; // Reset rotation!
            rect.anchoredPosition = Vector2.zero; // Reset position!
            rect.anchoredPosition3D = Vector3.zero; // Reset position!

            // Set pivot based on alignment to prevent offsets
            if (alignment == TextAnchor.MiddleLeft || alignment == TextAnchor.UpperLeft || alignment == TextAnchor.LowerLeft)
            {
                rect.pivot = new Vector2(0f, 0.5f);
            }
            else if (alignment == TextAnchor.MiddleRight || alignment == TextAnchor.UpperRight || alignment == TextAnchor.LowerRight)
            {
                rect.pivot = new Vector2(1f, 0.5f);
            }
            else
            {
                rect.pivot = new Vector2(0.5f, 0.5f);
            }

            text.text = string.Empty;
            text.font = template.font;
            text.fontSize = fontSize;
            text.fontStyle = template.fontStyle;
            text.supportRichText = template.supportRichText;
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = template.lineSpacing;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private void ApplyFont(string locale)
        {
            if (_manager == null || _manager.fontList == null) return;
            Font font = null;
            foreach (StoryScene.StoryManager.LocalizedFont item in _manager.fontList)
            {
                if (item != null && string.Equals(item.lang, locale,
                    StringComparison.OrdinalIgnoreCase))
                {
                    font = item.font;
                    break;
                }
            }
            if (font == null && _manager.txtCurDialog != null)
                font = _manager.txtCurDialog.font;
            if (font == null) return;
            _languageLabel.font = font;
            _name.font = font;
            _title.font = font;
            _content.font = font;
        }

        private void SetPanelActive(bool active)
        {
            if (_panel != null) _panel.SetActive(active);
        }

        private static readonly MethodInfo VisibleDialogMethod = FindPresentationMethod("VisibleDialog");
        private static readonly MethodInfo SetDisplayTextMethod = FindPresentationMethod("SetDisplayText");
        private static MethodInfo FindPresentationMethod(string name) {
            Type type=LoRTextSupport.LoadedTypeLookup.Find("LorTextOverrideTest.StoryTextPresentation");
            return type==null?null:AccessTools.Method(type,name);
        }
        private static Dictionary<string, WorkParser.Dialog> GetCache(string locale)
        {
            Dictionary<string, WorkParser.Dialog> cache;
            if (Caches.TryGetValue(locale, out cache)) return cache;
            cache = new Dictionary<string, WorkParser.Dialog>(StringComparer.Ordinal);
            try
            {
                TextAsset[] assets = Resources.LoadAll<TextAsset>("Xml/Story/" + locale);
                XmlSerializer serializer = new XmlSerializer(typeof(WorkParser.ScenarioRoot));
                foreach (TextAsset asset in assets)
                {
                    if (asset == null || string.IsNullOrEmpty(asset.text)) continue;
                    try
                    {
                        using (StringReader reader = new StringReader(asset.text))
                            IndexRoot(cache, serializer.Deserialize(reader) as WorkParser.ScenarioRoot);
                    }
                    catch (Exception ex)
                    { Debug.LogWarning("[LoRStoryCompare] Skipped " + asset.name + ": " + ex.Message); }
                }
                Debug.Log("[LoRStoryCompare] Indexed " + cache.Count +
                    " dialogs for " + locale + ".");
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRStoryCompare] Failed to index " + locale + ": " + ex);
            }
            Caches[locale] = cache;
            return cache;
        }

        private static void IndexRoot(
            Dictionary<string, WorkParser.Dialog> cache,
            WorkParser.ScenarioRoot root)
        {
            if (root == null || root.chapter == null || root.groups == null) return;
            int chapterId = root.chapter.ID;
            for (int groupIndex = 0; groupIndex < root.groups.Count; groupIndex++)
            {
                WorkParser.Group group = root.groups[groupIndex];
                if (group == null || group.episodes == null) continue;
                for (int episodeIndex = 0; episodeIndex < group.episodes.Count; episodeIndex++)
                {
                    WorkParser.Episode episode = group.episodes[episodeIndex];
                    if (episode == null || episode.places == null) continue;
                    for (int placeIndex = 0; placeIndex < episode.places.Count; placeIndex++)
                    {
                        WorkParser.Place place = episode.places[placeIndex];
                        if (place == null || place.dialogs == null) continue;
                        for (int dialogIndex = 0; dialogIndex < place.dialogs.Count; dialogIndex++)
                        {
                            WorkParser.Dialog dialog = place.dialogs[dialogIndex];
                            if (dialog == null) continue;
                            string key = MakeKey(chapterId, groupIndex, episodeIndex,
                                placeIndex, dialogIndex, dialog.ID);
                            cache[key] = dialog;
                        }
                    }
                }
            }
        }

        private static string FindKnownKey(WorkParser.Dialog dialog)
        {
            try
            {
                return GetKeyMethod == null ? null :
                    GetKeyMethod.Invoke(null, new object[] { dialog }) as string;
            }
            catch { return null; }
        }

        private static string FindStructuralKey(WorkParser.Dialog target)
        {
            if (target == null || StorySerializer.chapters == null) return null;
            foreach (KeyValuePair<int, WorkParser.ScenarioRoot> pair in StorySerializer.chapters)
            {
                WorkParser.ScenarioRoot root = pair.Value;
                if (root == null || root.groups == null) continue;
                for (int g = 0; g < root.groups.Count; g++)
                {
                    WorkParser.Group group = root.groups[g];
                    if (group == null || group.episodes == null) continue;
                    for (int e = 0; e < group.episodes.Count; e++)
                    {
                        WorkParser.Episode episode = group.episodes[e];
                        if (episode == null || episode.places == null) continue;
                        for (int p = 0; p < episode.places.Count; p++)
                        {
                            WorkParser.Place place = episode.places[p];
                            if (place == null || place.dialogs == null) continue;
                            for (int d = 0; d < place.dialogs.Count; d++)
                                if (ReferenceEquals(place.dialogs[d], target))
                                    return MakeKey(pair.Key, g, e, p, d, target.ID);
                        }
                    }
                }
            }
            return null;
        }

        private static string MakeKey(
            int chapter, int group, int episode, int place, int dialog, int id)
        {
            return LorTextOverrideTest.StoryIdentity.Key(chapter, group, episode, place, dialog, id);
        }

        private static MethodInfo FindGetKeyMethod()
        {
            Type type = LoRTextSupport.LoadedTypeLookup.Find("LorTextOverrideTest.StoryVersionMap");
            return type == null ? null : AccessTools.Method(type, "GetKey", new[] { typeof(WorkParser.Dialog) });
        }

        private static string GetLocale(ComparisonMode mode)
        {
            switch (mode)
            {
                case ComparisonMode.Korean: return "kr";
                case ComparisonMode.OfficialChinese: return "cn";
                case ComparisonMode.Japanese: return "jp";
                case ComparisonMode.English: return "en";
                default: return "cn";
            }
        }

        private static string GetModeLabel(ComparisonMode mode)
        {
            switch (mode)
            {
                case ComparisonMode.Korean: return "KR";
                case ComparisonMode.OfficialChinese: return LoRTextSupport.ChineseLocale.IsTraditional(TextDataModel.CurrentLanguage) ? "官方簡中" : "官方简中";
                case ComparisonMode.Japanese: return "JP";
                case ComparisonMode.English: return "EN";
                default: return string.Empty;
            }
        }
    }

    // A plain subtitle band with a mild horizontal fade. It uses the default
    // UI material and creates no textures, shaders, borders, or ornaments.
    public sealed class HorizontalFadeBand : MaskableGraphic
    {
        private static readonly float[] Stops =
            { 0f, 0.07f, 0.16f, 0.84f, 0.93f, 1f };
        private static readonly float[] Alpha =
            { 0f, 0.48f, 1f, 1f, 0.48f, 0f };

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            Rect rect = GetPixelAdjustedRect();
            for (int index = 0; index < Stops.Length; index++)
            {
                Color32 vertexColor = color;
                vertexColor.a = (byte)Mathf.RoundToInt(
                    color.a * Alpha[index] * 255f);
                float x = Mathf.Lerp(rect.xMin, rect.xMax, Stops[index]);
                UIVertex bottom = UIVertex.simpleVert;
                bottom.position = new Vector3(x, rect.yMin);
                bottom.color = vertexColor;
                UIVertex top = UIVertex.simpleVert;
                top.position = new Vector3(x, rect.yMax);
                top.color = vertexColor;
                vertexHelper.AddVert(bottom);
                vertexHelper.AddVert(top);
            }
            for (int index = 0; index < Stops.Length - 1; index++)
            {
                int first = index * 2;
                vertexHelper.AddTriangle(first, first + 1, first + 3);
                vertexHelper.AddTriangle(first, first + 3, first + 2);
            }
        }
    }

    internal static class ShortcutOptionLine
    {
        private const string ObjectName = "LoRStoryCompareShortcutLabel";

        private static void EnsurePostfix(UI.UIOptionWindow __instance)
        {
            if (__instance == null || HasExistingLabel(__instance.transform)) return;
            TMP_Dropdown language = GetLanguageDropdown(__instance);
            if (language == null || language.transform.parent == null) return;
            TextMeshProUGUI template = FindLanguageLabel(language);
            if (template == null) return;

            GameObject clone = UnityEngine.Object.Instantiate(
                template.gameObject, template.transform.parent, false);
            clone.name = ObjectName;
            TextMeshProUGUI label = clone.GetComponent<TextMeshProUGUI>();
            OptionUiStrings.OwnLabel(label);
            string shortcutText = OptionUiStrings.Current.Shortcut;
            label.text = shortcutText;
            
            // Match the exact style and properties of the native option labels
            label.font = template.font;
            label.fontSize = template.fontSize;
            label.color = template.color;
            label.fontStyle = template.fontStyle;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;

            label.rectTransform.anchoredPosition =
                template.rectTransform.anchoredPosition + new Vector2(0f, -253f);
            Vector2 size = label.rectTransform.sizeDelta;
            size.x = Mathf.Max(size.x, 720f);
            label.rectTransform.sizeDelta = size;
            ShortcutLabelKeeper keeper = clone.AddComponent<ShortcutLabelKeeper>();
            keeper.Label = label;
        }

        private static bool HasExistingLabel(Transform root)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform transform in transforms)
                if (transform != null && string.Equals(
                    transform.gameObject.name, ObjectName,
                    StringComparison.Ordinal))
                    return true;
            return false;
        }

        private static TMP_Dropdown GetLanguageDropdown(UI.UIOptionWindow window)
        {
            FieldInfo field = AccessTools.Field(
                typeof(UI.UIOptionWindow), "languageDropdown");
            return field == null ? null : field.GetValue(window) as TMP_Dropdown;
        }

        private static TextMeshProUGUI FindLanguageLabel(TMP_Dropdown dropdown)
        {
            TextMeshProUGUI[] texts = dropdown.transform.parent
                .GetComponentsInChildren<TextMeshProUGUI>(true);
            foreach (TextMeshProUGUI text in texts)
            {
                if (text == null || text.transform.IsChildOf(dropdown.transform)) continue;
                string value = text.text ?? string.Empty;
                if (value.IndexOf("语言", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("語言", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("Language", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("言語", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("언어", StringComparison.OrdinalIgnoreCase) >= 0)
                    return text;
            }
            return null;
        }
    }

    public sealed class ShortcutLabelKeeper : MonoBehaviour
    {
        internal TextMeshProUGUI Label;

        private OptionUiStrings lastStrings;
        private void OnEnable() { lastStrings = null; Update(); }
        private void Update()
        {
            var strings = OptionUiStrings.Current;
            if (Label != null && strings != lastStrings)
            { Label.text = strings.Shortcut; lastStrings = strings; }
        }
    }
}
