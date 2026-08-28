using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ADOFAI;
using ADOFAI.LevelEditor.Controls;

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
            public Image RowBg = null!;
            public RawImage Thumbnail = null!;
            public TMP_Text NameText = null!;
            public TMP_Text MetaText = null!;
            public TMP_Text? PasteLabel;
            public TMP_Text? ExportLabel;
        }

        private static bool _attached;
        private static scnEditor? _editor;
        private static InspectorPanel? _settingsPanel;
        private static RectTransform? _listContent;
        private static readonly List<ItemLink> _items = new();
        private static string? _selectedBlueprintId;
        private static bool _panelVisible;

        private static Texture2D? _ringTexture;
        private static TMP_FontAsset? _font;
        private static TMP_Text? _emptyHint;
        private static TMP_Text? _importLabel;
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
            _selectionSprite = null;
            _deleteSprite = null;
            _emptyHint = null;
            _importLabel = null;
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
                if (item.RowBg != null) item.RowBg.color = sel ? Color.white : NormalBg;
                if (item.NameText != null) item.NameText.color = sel ? Color.black : Color.white;
                if (item.MetaText != null)
                    item.MetaText.color = sel ? new Color(0.15f, 0.16f, 0.18f) : new Color(0.75f, 0.78f, 0.84f);
                if (item.PasteLabel != null) item.PasteLabel.color = sel ? Color.black : Color.white;
                if (item.ExportLabel != null) item.ExportLabel.color = sel ? Color.black : Color.white;
            }
        }

        public static void DrawOverlay() { }

        public static void DestroyRuntimeAssets() { }

        public static void UpdateStatus(scnEditor editor) { }

        public static void RefreshCards()
        {
            if (_listContent == null) return;
            // Static labels are baked into uGUI once; keep them in sync with the
            // current language (cards are rebuilt below anyway).
            if (_importLabel != null)
                _importLabel.text = LmI18n.Get("backpack.import");
            if (_emptyHint != null)
                _emptyHint.text = LmI18n.Get("backpack.emptyHint");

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

            // --- scroll rect (leaves room for the import button at the bottom) ---
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(ScrollRect));
            scrollGo.transform.SetParent(contentGo.transform, false);
            var scrollRect = scrollGo.GetComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0, 0);
            scrollRect.anchorMax = new Vector2(1, 1);
            scrollRect.offsetMin = new Vector2(0, 44);
            scrollRect.offsetMax = Vector2.zero;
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

            // --- import button pinned to the tab bottom (official style) ---
            var importGo = new GameObject("ImportButton",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            importGo.transform.SetParent(contentGo.transform, false);
            var importRect = importGo.GetComponent<RectTransform>();
            importRect.anchorMin = new Vector2(0, 0);
            importRect.anchorMax = new Vector2(1, 0);
            importRect.offsetMin = new Vector2(6, 6);
            importRect.offsetMax = new Vector2(-6, 42);
            var importImg = importGo.GetComponent<Image>();
            importImg.sprite = GetSelectionSprite();
            importImg.type = Image.Type.Sliced;
            importImg.color = Color.white;
            var importBtn = importGo.GetComponent<Button>();
            var importColors = importBtn.colors;
            importColors.highlightedColor = new Color(0.82f, 0.84f, 0.88f);
            importColors.pressedColor = new Color(0.65f, 0.68f, 0.74f);
            importColors.selectedColor = Color.white;
            importBtn.colors = importColors;
            importBtn.onClick.AddListener(() =>
            {
                ReleaseUiFocus();
                if (_editor != null)
                    BackpackController.ImportProjection(_editor);
            });
            if (GetFont() != null)
            {
                var importLabelGo = new GameObject("Label",
                    typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                importLabelGo.transform.SetParent(importGo.transform, false);
                var importLabelRect = importLabelGo.GetComponent<RectTransform>();
                importLabelRect.anchorMin = Vector2.zero;
                importLabelRect.anchorMax = Vector2.one;
                importLabelRect.sizeDelta = Vector2.zero;
                var importLabel = importLabelGo.GetComponent<TextMeshProUGUI>();
                importLabel.font = GetFont();
                importLabel.fontSize = 15;
                importLabel.color = Color.black;
                importLabel.alignment = TextAlignmentOptions.Center;
                importLabel.text = LmI18n.Get("backpack.import");
                _importLabel = importLabel;
            }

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

        private static readonly Color NormalBg = new(0f, 0f, 0f, 0f);

        private static void CreateItem(BackpackBlueprint bp)
        {
            if (_listContent == null || GetFont() == null) return;

            var font = GetFont()!;
            var selected = bp.Id == _selectedBlueprintId;

            // --- row root (clicking the card selects/arms the projection).
            //     The background reuses the official selection sprite so the
            //     rows read exactly like the game's own list items. ---
            var rowGo = new GameObject("Item_" + bp.Id,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement), typeof(Button));
            rowGo.transform.SetParent(_listContent, false);
            var rowRect = rowGo.GetComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, RowHeight);
            var rowBg = rowGo.GetComponent<Image>();
            rowBg.sprite = GetSelectionSprite();
            rowBg.type = Image.Type.Sliced;
            rowBg.color = selected ? Color.white : NormalBg;
            var rowLe = rowGo.GetComponent<LayoutElement>();
            rowLe.minHeight = RowHeight;
            rowLe.preferredHeight = RowHeight;
            var rowButton = rowGo.GetComponent<Button>();
            var rowColors = rowButton.colors;
            rowColors.highlightedColor = new Color(0.78f, 0.81f, 0.88f);
            rowColors.pressedColor = new Color(0.62f, 0.65f, 0.72f);
            rowColors.selectedColor = Color.white;
            rowButton.colors = rowColors;
            var rowEvents = rowGo.AddComponent<BackpackRowEvents>();
            rowEvents.OnSingleClick = () =>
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
            };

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
            nameRect.offsetMax = new Vector2(-124, 0);
            var nameText = nameGo.GetComponent<TextMeshProUGUI>();
            nameText.font = font;
            nameText.fontSize = 16;
            nameText.color = selected ? Color.black : Color.white;
            nameText.alignment = TextAlignmentOptions.MidlineLeft;
            nameText.text = bp.Name;
            nameText.enableWordWrapping = false;
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            nameText.richText = false;
            rowEvents.OnDoubleClick = () =>
            {
                ReleaseUiFocus();
                BeginInlineRename(bp, nameText);
            };

            // --- meta text ---
            var metaGo = new GameObject("Meta", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            metaGo.transform.SetParent(rowGo.transform, false);
            var metaRect = metaGo.GetComponent<RectTransform>();
            metaRect.anchorMin = new Vector2(0, 0);
            metaRect.anchorMax = new Vector2(1, 0.5f);
            metaRect.pivot = new Vector2(0, 0);
            metaRect.offsetMin = new Vector2(ThumbSize + 14, 2);
            metaRect.offsetMax = new Vector2(-124, 0);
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
            var pasteLabel = CreateRowButton(rowGo.transform, "Paste",
                LmI18n.Get("backpack.paste"), new Vector2(-78, 0),
                new Vector2(42, 22), 12, () =>
                {
                    if (_editor == null) return;
                    BackpackController.PasteNow(_editor, bp.Id);
                });

            // --- export button (.lmproj) ---
            var exportLabel = CreateRowButton(rowGo.transform, "Export",
                LmI18n.Get("backpack.export"), new Vector2(-30, 0),
                new Vector2(42, 22), 12, () =>
                {
                    if (_editor == null) return;
                    BackpackController.ExportProjection(_editor, bp.Id);
                });

            // --- delete button (official remove icon, native confirm popup) ---
            CreateRowIconButton(rowGo.transform, "Delete",
                new Vector2(-8, 0), new Vector2(22, 22), () =>
                {
                    if (_editor == null) return;
                    var editor = _editor;
                    editor.ConfirmPopup(LmI18n.GetF("backpack.deleteTitle", bp.Name), () =>
                    {
                        BackpackController.Delete(editor, bp.Id);
                    });
                });

            _items.Add(new ItemLink
            {
                Blueprint = bp,
                Root = rowRect,
                RowBg = rowBg,
                Thumbnail = thumbImg,
                NameText = nameText,
                MetaText = metaText,
                PasteLabel = pasteLabel,
                ExportLabel = exportLabel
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

        private static TMP_Text? CreateRowButton(Transform parent, string name, string label,
            Vector2 anchoredPos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var font = GetFont();
            if (font == null) return null;

            var btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var btnRect = btnGo.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(1, 0.5f);
            btnRect.anchorMax = new Vector2(1, 0.5f);
            btnRect.pivot = new Vector2(1, 0.5f);
            btnRect.sizeDelta = size;
            btnRect.anchoredPosition = anchoredPos;
            var btnImg = btnGo.GetComponent<Image>();
            btnImg.color = new Color(0f, 0f, 0f, 0f);
            var btn = btnGo.GetComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.78f, 0.81f, 0.88f);
            colors.pressedColor = new Color(0.62f, 0.65f, 0.72f);
            colors.selectedColor = Color.white;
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
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.text = label;

            btn.onClick.AddListener(() =>
            {
                ReleaseUiFocus();
                onClick();
            });
            return text;
        }

        private static Image? CreateRowIconButton(Transform parent, string name,
            Vector2 anchoredPos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var sprite = GetDeleteSprite();
            if (sprite == null) return null;

            var btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var btnRect = btnGo.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(1, 0.5f);
            btnRect.anchorMax = new Vector2(1, 0.5f);
            btnRect.pivot = new Vector2(1, 0.5f);
            btnRect.sizeDelta = size;
            btnRect.anchoredPosition = anchoredPos;
            var img = btnGo.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.color = Color.white;
            var btn = btnGo.GetComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.78f, 0.81f, 0.88f);
            colors.pressedColor = new Color(0.62f, 0.65f, 0.72f);
            colors.selectedColor = Color.white;
            btn.colors = colors;

            btn.onClick.AddListener(() =>
            {
                ReleaseUiFocus();
                onClick();
            });
            return img;
        }

        // ---------- native widgets (cloned from the editor's own controls) ----------

        private static Sprite? _selectionSprite;
        private static Sprite? _deleteSprite;

        /// <summary>The official list-item selection background, used for row and
        /// button visuals so the tab matches the native inspector style.</summary>
        private static Sprite? GetSelectionSprite()
        {
            if (_selectionSprite != null) return _selectionSprite;
            try
            {
                var pool = _editor?.propertyControlDecorationsList?.listItemPool;
                var item = pool != null && pool.itemPrefab != null
                    ? pool.itemPrefab.GetComponent<ListItem>()
                    : null;
                var img = item?.selectionBackground?.GetComponent<Image>();
                if (img != null && img.sprite != null)
                    _selectionSprite = img.sprite;
            }
            catch { }
            return _selectionSprite;
        }

        private static Sprite? GetDeleteSprite()
        {
            if (_deleteSprite != null) return _deleteSprite;
            try
            {
                var source = _editor?.propertyControlDecorationsList?.removeButton;
                if (source != null)
                {
                    foreach (var image in source.GetComponentsInChildren<Image>(true))
                    {
                        if (image != null && image != source.image && image.sprite != null)
                        {
                            _deleteSprite = image.sprite;
                            break;
                        }
                    }
                    if (_deleteSprite == null && source.image != null)
                        _deleteSprite = source.image.sprite;
                }
            }
            catch { }
            return _deleteSprite;
        }

        // ---------- inline rename (double-click a card) ----------

        /// <summary>
        /// Swaps the card's name label for a cloned native input field and
        /// commits through <see cref="BackpackController.Rename"/> on submit.
        /// </summary>
        private static void BeginInlineRename(BackpackBlueprint bp, TMP_Text label)
        {
            if (_editor == null || label == null) return;

            var rename = CloneNativeInput(label.transform.parent, "LmRename");
            if (rename == null) return;

            var labelRect = label.rectTransform;
            var renameRect = rename.GetComponent<RectTransform>();
            renameRect.anchorMin = labelRect.anchorMin;
            renameRect.anchorMax = labelRect.anchorMax;
            renameRect.pivot = labelRect.pivot;
            renameRect.offsetMin = labelRect.offsetMin;
            renameRect.offsetMax = labelRect.offsetMax;

            rename.SetTextWithoutNotify(bp.Name);
            label.gameObject.SetActive(false);
            rename.onEndEdit.AddListener(value =>
            {
                var editor = _editor;
                if (rename != null)
                    UnityEngine.Object.Destroy(rename.gameObject);
                // Always bring the label back: Rename may early-return (empty
                // input) without rebuilding the cards.
                if (label != null)
                    label.gameObject.SetActive(true);
                if (editor != null && !string.IsNullOrWhiteSpace(value))
                    BackpackController.Rename(editor, bp.Id, value);
            });
            rename.ActivateInputField();
            rename.Select();
        }

        /// <summary>Instantiates the game's own text property control and
        /// extracts its TMP_InputField (CheryTools' ClonePropertyInput).</summary>
        private static TMP_InputField? CloneNativeInput(Transform parent, string name)
        {
            try
            {
                var prefab = ADOBase.gc.prefab_controlText;
                if (prefab == null) return null;

                var controlObject = UnityEngine.Object.Instantiate(prefab, parent, false);
                var control = controlObject.GetComponent<PropertyControl>();
                var sourceInput = control is PropertyControl_Text textControl
                    ? textControl.inputField
                    : controlObject.GetComponentInChildren<TMP_InputField>(true);
                if (sourceInput == null)
                {
                    UnityEngine.Object.Destroy(controlObject);
                    return null;
                }

                var inputIsRoot = sourceInput.gameObject == controlObject;
                if (!inputIsRoot)
                    sourceInput.transform.SetParent(parent, false);
                sourceInput.gameObject.name = name;
                sourceInput.onValueChanged = new TMP_InputField.OnChangeEvent();
                sourceInput.onEndEdit = new TMP_InputField.SubmitEvent();
                sourceInput.SetTextWithoutNotify(string.Empty);
                sourceInput.interactable = true;
                if (inputIsRoot)
                    UnityEngine.Object.Destroy(control);
                else
                    UnityEngine.Object.Destroy(controlObject);
                return sourceInput;
            }
            catch (Exception error)
            {
                Main.Handler?.Warning($"{BuildInfo.LogPrefix}[Backpack] inline rename unavailable: {error.Message}");
                return null;
            }
        }

        // ---------- thumbnails ----------

        private static Texture2D? LoadThumbnailTexture(BackpackBlueprint bp)
        {
            if (string.IsNullOrEmpty(bp.ThumbnailData))
                return GetPlaceholderThumbTexture();

            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(Convert.FromBase64String(bp.ThumbnailData)))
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

    /// <summary>
    /// Routes clicks on a projection card. A single click (select/arm) is
    /// deferred briefly so a fast second click is recognized as a double click
    /// (inline rename) and never triggers the selection.
    /// </summary>
    internal sealed class BackpackRowEvents : MonoBehaviour, IPointerClickHandler
    {
        private const float DoubleClickWindow = 0.3f;

        internal Action? OnSingleClick;
        internal Action? OnDoubleClick;

        private float _lastClickTime = -10f;
        private float _ignoreUntil = -10f;
        private bool _waitingForSecondClick;
        private Coroutine? _pendingSingleClick;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            var now = Time.unscaledTime;
            if (now < _ignoreUntil)
                return;

            if (_waitingForSecondClick && now - _lastClickTime <= DoubleClickWindow)
            {
                _waitingForSecondClick = false;
                if (_pendingSingleClick != null)
                {
                    StopCoroutine(_pendingSingleClick);
                    _pendingSingleClick = null;
                }
                _ignoreUntil = now + DoubleClickWindow;
                OnDoubleClick?.Invoke();
                return;
            }

            _lastClickTime = now;
            _waitingForSecondClick = true;
            if (_pendingSingleClick != null)
                StopCoroutine(_pendingSingleClick);
            _pendingSingleClick = StartCoroutine(RunSingleClick());
        }

        private IEnumerator RunSingleClick()
        {
            yield return new WaitForSecondsRealtime(DoubleClickWindow);
            _pendingSingleClick = null;
            _waitingForSecondClick = false;
            OnSingleClick?.Invoke();
        }
    }
}
