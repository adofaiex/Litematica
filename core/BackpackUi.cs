using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ADOFAI;

namespace Litematica
{
    internal static class BackpackUi
    {
        private const float ChargeRingSize = 64f;
        private const float RowHeight = 48f;
        private const float ThumbSize = 36f;

        private sealed class ItemLink
        {
            public BackpackBlueprint Blueprint = null!;
            public RectTransform Root = null!;
            public Image SelectionBg = null!;
            public RawImage Thumbnail = null!;
            public TMP_Text NameText = null!;
            public TMP_Text MetaText = null!;
        }

        private static bool _attached;
        private static scnEditor? _editor;
        private static InspectorPanel? _settingsPanel;
        private static RectTransform? _listContent;
        private static readonly List<ItemLink> _items = new();
        private static string? _selectedBlueprintId;
        private static bool _panelVisible;

        private static string? _pendingDeleteId;
        private static Texture2D? _ringTexture;
        private static TMP_FontAsset? _font;
        private static TMP_Text? _emptyHint;
        private static Sprite? _iconSprite;
        private static Sprite? _placeholderThumb;

        public static string? SelectedBlueprintId => _selectedBlueprintId;
        public static bool IsPanelVisible => _panelVisible;

        public static void Attach(scnEditor editor)
        {
            if (_attached && _editor == editor) return;
            _editor = editor;
            _settingsPanel = editor?.settingsPanel;
            _attached = true;
        }

        public static void Detach(scnEditor? editor)
        {
            _attached = false;
            _editor = null;
            _settingsPanel = null;
            _listContent = null;
            _items.Clear();
            _selectedBlueprintId = null;
            _panelVisible = false;
        }

        public static void Refresh(scnEditor editor)
        {
            if (!_attached || _editor != editor)
            {
                Attach(editor);
                if (!_attached) return;
            }
            RefreshCards();
        }

        public static void Select(scnEditor editor, string? blueprintId)
        {
            _selectedBlueprintId = blueprintId;
            foreach (var item in _items)
            {
                var sel = item.Blueprint.Id == blueprintId;
                item.SelectionBg.gameObject.SetActive(sel);
                item.NameText.color = sel ? Color.black : Color.white;
                item.MetaText.color = sel ? new Color(0.2f, 0.2f, 0.2f) : new Color(0.7f, 0.75f, 0.82f);
            }
        }

        public static void DrawOverlay() { }

        public static void DestroyRuntimeAssets() { }

        public static void UpdateStatus(scnEditor editor) { }

        public static void RefreshCards()
        {
            if (_listContent == null) return;
            foreach (var child in _items)
                if (child.Root != null)
                    UnityEngine.Object.Destroy(child.Root.gameObject);
            _items.Clear();

            var blueprints = BackpackStore.Blueprints;
            if (_emptyHint != null)
                _emptyHint.gameObject.SetActive(blueprints.Count == 0);

            foreach (var bp in blueprints)
                CreateItem(bp);
        }

        public static void BuildCardsInPanel(InspectorPanel panel)
        {
            PropertiesPanel? targetPanel = null;
            foreach (var p in panel.panelsList)
            {
                if (p.levelEventType == (LevelEventType)Patches.BackpackType)
                {
                    targetPanel = p;
                    break;
                }
            }
            if (targetPanel == null) return;

            var existing = targetPanel.transform.Find("LmBackpackContent");
            if (existing != null) UnityEngine.Object.Destroy(existing.gameObject);

            var contentGo = new GameObject("LmBackpackContent", typeof(RectTransform));
            contentGo.transform.SetParent(targetPanel.transform, false);
            var contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;

            // --- empty hint ---
            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            emptyGo.transform.SetParent(contentGo.transform, false);
            var emptyRect = emptyGo.GetComponent<RectTransform>();
            emptyRect.anchorMin = new Vector2(0, 0.5f);
            emptyRect.anchorMax = new Vector2(1, 0.5f);
            emptyRect.sizeDelta = new Vector2(0, 40);
            var emptyText = emptyGo.GetComponent<TextMeshProUGUI>();
            emptyText.font = GetFont();
            emptyText.fontSize = 18;
            emptyText.alignment = TextAlignmentOptions.Center;
            emptyText.color = new Color(0.6f, 0.65f, 0.7f);
            emptyText.text = LmI18n.Get("backpack.emptyHint");
            _emptyHint = emptyText;

            // --- scroll rect ---
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(ScrollRect));
            scrollGo.transform.SetParent(contentGo.transform, false);
            var scrollRect = scrollGo.GetComponent<RectTransform>();
            scrollRect.anchorMin = Vector2.zero;
            scrollRect.anchorMax = Vector2.one;
            scrollRect.sizeDelta = Vector2.zero;
            scrollRect.anchoredPosition = Vector2.zero;
            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            // --- viewport ---
            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRect = viewportGo.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.sizeDelta = Vector2.zero;
            viewportRect.anchoredPosition = Vector2.zero;
            var viewportImg = viewportGo.GetComponent<Image>();
            viewportImg.color = new Color(0, 0, 0, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;
            scroll.viewport = viewportRect;

            // --- scrollbar ---
            var scrollbarGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
            scrollbarGo.transform.SetParent(scrollGo.transform, false);
            var scrollbarRect = scrollbarGo.GetComponent<RectTransform>();
            scrollbarRect.anchorMin = new Vector2(1, 0);
            scrollbarRect.anchorMax = new Vector2(1, 1);
            scrollbarRect.pivot = new Vector2(1, 0.5f);
            scrollbarRect.sizeDelta = new Vector2(8, 0);
            scrollbarRect.anchoredPosition = Vector2.zero;
            var scrollbarImg = scrollbarGo.GetComponent<Image>();
            scrollbarImg.color = new Color(0.12f, 0.13f, 0.16f, 0.6f);
            var scrollbar = scrollbarGo.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            var slidingAreaGo = new GameObject("Sliding Area", typeof(RectTransform));
            slidingAreaGo.transform.SetParent(scrollbarGo.transform, false);
            var slidingAreaRect = slidingAreaGo.GetComponent<RectTransform>();
            slidingAreaRect.anchorMin = Vector2.zero;
            slidingAreaRect.anchorMax = Vector2.one;
            slidingAreaRect.sizeDelta = Vector2.zero;
            slidingAreaRect.anchoredPosition = Vector2.zero;

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            handleGo.transform.SetParent(slidingAreaGo.transform, false);
            var handleRect = handleGo.GetComponent<RectTransform>();
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = new Vector2(1, 0.3f);
            handleRect.sizeDelta = Vector2.zero;
            handleRect.anchoredPosition = Vector2.zero;
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = new Color(0.35f, 0.40f, 0.50f, 0.8f);
            scrollbar.handleRect = handleRect;
            scrollbar.targetGraphic = handleImg;
            scrollbar.numberOfSteps = 0;

            // --- adjust viewport to make room for scrollbar ---
            viewportRect.anchorMax = new Vector2(1, 1);
            viewportRect.offsetMax = new Vector2(-10, 0);

            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scroll.verticalScrollbarSpacing = 0;

            // --- list content ---
            var listGo = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            listGo.transform.SetParent(viewportGo.transform, false);
            _listContent = listGo.GetComponent<RectTransform>();
            _listContent.anchorMin = new Vector2(0, 1);
            _listContent.anchorMax = new Vector2(1, 1);
            _listContent.pivot = new Vector2(0.5f, 1);
            _listContent.sizeDelta = Vector2.zero;
            var vlg = listGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 2;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.padding = new RectOffset(2, 2, 2, 2);
            var fitter = listGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = _listContent;
            scroll.viewport = viewportRect;

            RefreshCards();
        }

        public static void ShowBackpackPanel(InspectorPanel panel)
        {
            _panelVisible = true;
        }

        public static void HideBackpackPanel()
        {
            _panelVisible = false;
        }

        // ---------- list items ----------

        private static readonly Color NormalBg = new(0.12f, 0.13f, 0.18f, 0.0f);
        private static readonly Color SelectionBgColor = InspectorPanel.selectionColor;

        private static void CreateItem(BackpackBlueprint bp)
        {
            if (_listContent == null || GetFont() == null) return;

            var font = GetFont()!;
            var selected = bp.Id == _selectedBlueprintId;

            // --- row root (clicking the card selects/arms the projection) ---
            var rowGo = new GameObject("Item_" + bp.Id,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement), typeof(Button));
            rowGo.transform.SetParent(_listContent, false);
            var rowRect = rowGo.GetComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, RowHeight);
            var rowBg = rowGo.GetComponent<Image>();
            rowBg.color = NormalBg;
            var rowLe = rowGo.GetComponent<LayoutElement>();
            rowLe.minHeight = RowHeight;
            rowLe.preferredHeight = RowHeight;
            var rowButton = rowGo.GetComponent<Button>();
            var rowColors = rowButton.colors;
            rowColors.highlightedColor = new Color(0.5f, 0.55f, 0.65f, 0.15f);
            rowColors.pressedColor = new Color(0.4f, 0.45f, 0.55f, 0.25f);
            rowButton.colors = rowColors;
            rowButton.onClick.AddListener(() =>
            {
                ReleaseUiFocus();
                if (_editor == null) return;
                if (_selectedBlueprintId == bp.Id && BackpackController.ArmedBlueprint?.Id == bp.Id)
                {
                    // clicking the selected card again disarms it
                    BackpackController.CancelArmedBlueprint(_editor);
                }
                else
                {
                    Select(_editor, bp.Id);
                    BackpackController.Arm(_editor, bp.Id);
                }
            });

            // --- selection background ---
            var selGo = new GameObject("SelectionBg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            selGo.transform.SetParent(rowGo.transform, false);
            var selRect = selGo.GetComponent<RectTransform>();
            selRect.anchorMin = Vector2.zero;
            selRect.anchorMax = Vector2.one;
            selRect.sizeDelta = Vector2.zero;
            var selImg = selGo.GetComponent<Image>();
            selImg.color = SelectionBgColor;
            selGo.SetActive(selected);

            // --- thumbnail ---
            var thumbGo = new GameObject("Thumb", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            thumbGo.transform.SetParent(rowGo.transform, false);
            var thumbRect = thumbGo.GetComponent<RectTransform>();
            thumbRect.anchorMin = new Vector2(0, 0.5f);
            thumbRect.anchorMax = new Vector2(0, 0.5f);
            thumbRect.pivot = new Vector2(0, 0.5f);
            thumbRect.sizeDelta = new Vector2(ThumbSize, ThumbSize);
            thumbRect.anchoredPosition = new Vector2(6, 0);
            var thumbImg = thumbGo.GetComponent<RawImage>();
            thumbImg.texture = LoadThumbnailTexture(bp);
            thumbImg.uvRect = new Rect(0, 0, 1, 1);
            thumbImg.raycastTarget = false;

            // --- name text ---
            var nameGo = new GameObject("Name", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            nameGo.transform.SetParent(rowGo.transform, false);
            var nameRect = nameGo.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0, 0.5f);
            nameRect.anchorMax = new Vector2(1, 1);
            nameRect.pivot = new Vector2(0, 1);
            nameRect.offsetMin = new Vector2(ThumbSize + 14, 1);
            nameRect.offsetMax = new Vector2(-80, 0);
            var nameText = nameGo.GetComponent<TextMeshProUGUI>();
            nameText.font = font;
            nameText.fontSize = 16;
            nameText.color = selected ? Color.black : Color.white;
            nameText.alignment = TextAlignmentOptions.MidlineLeft;
            nameText.text = bp.Name;
            nameText.enableWordWrapping = false;
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            nameText.richText = false;

            // --- meta text ---
            var metaGo = new GameObject("Meta", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            metaGo.transform.SetParent(rowGo.transform, false);
            var metaRect = metaGo.GetComponent<RectTransform>();
            metaRect.anchorMin = new Vector2(0, 0);
            metaRect.anchorMax = new Vector2(1, 0.5f);
            metaRect.pivot = new Vector2(0, 0);
            metaRect.offsetMin = new Vector2(ThumbSize + 14, 2);
            metaRect.offsetMax = new Vector2(-80, 0);
            var metaText = metaGo.GetComponent<TextMeshProUGUI>();
            metaText.font = font;
            metaText.fontSize = 12;
            metaText.color = selected ? new Color(0.2f, 0.2f, 0.2f) : new Color(0.7f, 0.75f, 0.82f);
            metaText.alignment = TextAlignmentOptions.MidlineLeft;
            metaText.enableWordWrapping = false;
            metaText.overflowMode = TextOverflowModes.Ellipsis;
            var floorCount = bp.Floors.Count;
            var eventCount = bp.Floors.Sum(f => f.Events.Count);
            metaText.text = LmI18n.GetF("backpack.cardMeta", floorCount, eventCount, 0);

            // --- paste button (insert immediately at the current selection) ---
            CreateRowButton(rowGo.transform, "Paste",
                LmI18n.Get("backpack.paste"), new Vector2(-48, 0),
                new Vector2(40, 22), 12, () =>
                {
                    if (_editor == null) return;
                    BackpackController.PasteNow(_editor, bp.Id);
                });

            // --- delete button ---
            CreateRowButton(rowGo.transform, "Delete",
                "\u00D7", new Vector2(-10, 0),
                new Vector2(22, 22), 14, () =>
                {
                    if (_editor == null) return;
                    _pendingDeleteId = bp.Id;
                });

            _items.Add(new ItemLink
            {
                Blueprint = bp,
                Root = rowRect,
                SelectionBg = selImg,
                Thumbnail = thumbImg,
                NameText = nameText,
                MetaText = metaText
            });
        }

        /// <summary>
        /// uGUI keeps focus on the clicked button; a later Enter/Space would
        /// re-trigger it (e.g. disarming the projection instead of pasting).
        /// </summary>
        private static void ReleaseUiFocus()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem != null)
                eventSystem.SetSelectedGameObject(null);
        }

        private static void CreateRowButton(Transform parent, string name, string label,
            Vector2 anchoredPos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var font = GetFont();
            if (font == null) return;

            var btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var btnRect = btnGo.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(1, 0.5f);
            btnRect.anchorMax = new Vector2(1, 0.5f);
            btnRect.pivot = new Vector2(1, 0.5f);
            btnRect.sizeDelta = size;
            btnRect.anchoredPosition = anchoredPos;
            var btnImg = btnGo.GetComponent<Image>();
            btnImg.color = new Color(0.22f, 0.24f, 0.30f, 0.85f);
            var btn = btnGo.GetComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.35f, 0.40f, 0.50f, 1f);
            btn.colors = colors;

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(btnGo.transform, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = Vector2.zero;
            var text = textGo.GetComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = fontSize;
            text.color = new Color(0.75f, 0.80f, 0.88f);
            text.alignment = TextAlignmentOptions.Center;
            text.text = label;

            btn.onClick.AddListener(onClick);
        }

        // ---------- thumbnails ----------

        private static Texture2D? LoadThumbnailTexture(BackpackBlueprint bp)
        {
            var path = BackpackStore.GetThumbnailPath(bp);
            if (path == null || !File.Exists(path))
                return GetPlaceholderThumbTexture();

            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(File.ReadAllBytes(path)))
                    return tex;
            }
            catch { }
            return GetPlaceholderThumbTexture();
        }

        private static Texture2D GetPlaceholderThumbTexture()
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            var color = new Color(0.2f, 0.35f, 0.55f, 1f);
            var pixels = new Color[16 * 16];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = color;
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        // ---------- font ----------

        private static TMP_FontAsset? GetFont()
        {
            if (_font != null) return _font;
            try
            {
                var fd = RDString.fontData;
                if (fd.fontTMP != null)
                {
                    _font = fd.fontTMP;
                    return _font;
                }
            }
            catch { }
            if (RDConstants.data?.latinFontTMPro != null)
            {
                _font = RDConstants.data.latinFontTMPro;
                return _font;
            }
            var tmp = UnityEngine.Object.FindObjectOfType<TextMeshProUGUI>();
            if (tmp?.font != null)
            {
                _font = tmp.font;
                return _font;
            }
            return null;
        }

        // ---------- icons ----------

        internal static Sprite GetIconSprite()
        {
            if (_iconSprite != null) return _iconSprite;
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(typeof(BackpackUi).Assembly.Location) ?? "",
                    "Resources", "images", "Litematica.png");
                if (!File.Exists(path))
                    return Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(path)))
                    return Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
                _iconSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                return _iconSprite;
            }
            catch
            {
                return Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            }
        }

        // ---------- ring texture ----------

        public static void DrawChargeRing(float progress)
        {
            if (_ringTexture == null) _ringTexture = CreateRingTexture();
            FillRingTexture(_ringTexture, progress);
            var mouse = Input.mousePosition;
            var y = Screen.height - mouse.y;
            var rect = new Rect(mouse.x - ChargeRingSize * 0.5f, y - ChargeRingSize * 0.5f, ChargeRingSize, ChargeRingSize);
            GUI.color = new Color(0.45f, 1f, 0.78f, 0.95f);
            GUI.DrawTexture(rect, _ringTexture, ScaleMode.ScaleToFit, true);
            GUI.color = Color.white;
        }

        private static Texture2D CreateRingTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var center = size / 2f;
            var outerR = size / 2f - 1;
            var innerR = outerR - 6;
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dx = x - center;
                    var dy = y - center;
                    var dist = Mathf.Sqrt(dx * dx + dy * dy);
                    tex.SetPixel(x, y, dist <= outerR && dist >= innerR
                        ? new Color(0.45f, 1f, 0.78f, 0.9f) : Color.clear);
                }
            tex.Apply();
            return tex;
        }

        private static void FillRingTexture(Texture2D tex, float progress)
        {
            const int size = 128;
            var center = size / 2f;
            var outerR = size / 2f - 1;
            var innerR = outerR - 6;
            var endAngle = Mathf.Lerp(0, Mathf.PI * 2, progress);
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dx = x - center;
                    var dy = y - center;
                    var dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist > outerR || dist < innerR) { tex.SetPixel(x, y, Color.clear); continue; }
                    var angle = Mathf.Atan2(dy, dx) + Mathf.PI;
                    tex.SetPixel(x, y, angle <= endAngle
                        ? new Color(0.45f, 1f, 0.78f, 0.9f)
                        : new Color(0.25f, 0.25f, 0.30f, 0.4f));
                }
            tex.Apply();
        }
    }
}
