using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ADOFAI;

namespace Litematica
{
    internal static class BackpackUi
    {
        private const float ChargeRingSize = 64f;

        private sealed class CardLink
        {
            public BackpackBlueprint Blueprint = null!;
            public RectTransform Root = null!;
            public Image Background = null!;
            public RawImage Thumbnail = null!;
            public TMP_InputField NameInput = null!;
            public TMP_Text MetaText = null!;
        }

        private static bool _attached;
        private static scnEditor? _editor;
        private static InspectorPanel? _settingsPanel;
        private static RectTransform? _cardContent;
        private static readonly List<CardLink> _cards = new();
        private static string? _selectedBlueprintId;
        private static bool _panelVisible;

        private static string? _pendingDeleteId;
        private static Texture2D? _ringTexture;
        private static TMP_FontAsset? _font;
        private static TMP_Text? _emptyHint;
        private static Sprite? _iconSprite;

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
            _cardContent = null;
            _cards.Clear();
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
            foreach (var card in _cards)
                card.Background.color = card.Blueprint.Id == blueprintId ? SelectionColor : CardColor;
        }

        public static void DrawOverlay() { }

        public static void DestroyRuntimeAssets() { }

        public static void UpdateStatus(scnEditor editor) { }

        public static void RefreshCards()
        {
            if (_cardContent == null) return;
            foreach (var child in _cards)
                if (child.Root != null)
                    UnityEngine.Object.Destroy(child.Root.gameObject);
            _cards.Clear();

            var blueprints = BackpackStore.Blueprints;
            if (_emptyHint != null)
                _emptyHint.gameObject.SetActive(blueprints.Count == 0);

            foreach (var bp in blueprints)
                CreateCard(bp);
        }

        // --- 在原生 PropertiesPanel 里构建投影管理器 ---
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

            // --- 提示文本 ---
            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            emptyGo.transform.SetParent(contentGo.transform, false);
            var emptyRect = emptyGo.GetComponent<RectTransform>();
            emptyRect.anchorMin = new Vector2(0, 0.5f);
            emptyRect.anchorMax = new Vector2(1, 0.5f);
            emptyRect.sizeDelta = new Vector2(0, 40);
            var emptyText = emptyGo.GetComponent<TextMeshProUGUI>();
            emptyText.fontSize = 14;
            emptyText.alignment = TextAlignmentOptions.Center;
            emptyText.color = new Color(0.6f, 0.65f, 0.7f);
            emptyText.text = LmI18n.Get("backpack.emptyHint");
            _emptyHint = emptyText;

            // --- 滚动列表 ---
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

            var listGo = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            listGo.transform.SetParent(viewportGo.transform, false);
            _cardContent = listGo.GetComponent<RectTransform>();
            _cardContent.anchorMin = new Vector2(0, 1);
            _cardContent.anchorMax = new Vector2(1, 1);
            _cardContent.pivot = new Vector2(0.5f, 1);
            _cardContent.sizeDelta = Vector2.zero;
            var vlg = listGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            var fitter = listGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = _cardContent;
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

        // ---------- cards ----------

        private static readonly Color CardColor = new(0.14f, 0.15f, 0.20f, 0.9f);
        private static readonly Color SelectionColor = new(0.18f, 0.35f, 0.55f, 1f);
        private const float CardHeight = 72f;

        private static void CreateCard(BackpackBlueprint bp)
        {
            if (_cardContent == null || GetFont() == null) return;

            var cardGo = new GameObject("Card_" + bp.Id, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            cardGo.transform.SetParent(_cardContent, false);
            var cardRect = cardGo.GetComponent<RectTransform>();
            cardRect.sizeDelta = new Vector2(0, CardHeight);
            var cardBg = cardGo.GetComponent<Image>();
            cardBg.color = bp.Id == _selectedBlueprintId ? SelectionColor : CardColor;
            var le = cardGo.GetComponent<LayoutElement>();
            le.minHeight = CardHeight;
            le.preferredHeight = CardHeight;

            var thumbGo = new GameObject("Thumb", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            thumbGo.transform.SetParent(cardGo.transform, false);
            var thumbRect = thumbGo.GetComponent<RectTransform>();
            thumbRect.anchorMin = new Vector2(0, 0);
            thumbRect.anchorMax = new Vector2(0, 1);
            thumbRect.pivot = new Vector2(0, 0.5f);
            thumbRect.sizeDelta = new Vector2(56, 0);
            thumbRect.anchoredPosition = new Vector2(6, 0);
            var thumb = thumbGo.GetComponent<RawImage>();
            thumb.texture = GeneratePlaceholderThumbnail();
            thumb.uvRect = new Rect(0, 0, 1, 1);

            var nameInputGo = new GameObject("Name", typeof(RectTransform), typeof(CanvasRenderer), typeof(TMP_InputField));
            nameInputGo.transform.SetParent(cardGo.transform, false);
            var nameInputRect = nameInputGo.GetComponent<RectTransform>();
            nameInputRect.anchorMin = new Vector2(0, 0.5f);
            nameInputRect.anchorMax = new Vector2(1, 1);
            nameInputRect.pivot = new Vector2(0, 1);
            nameInputRect.offsetMin = new Vector2(70, 2);
            nameInputRect.offsetMax = new Vector2(-8, -2);

            var nameTextGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            nameTextGo.transform.SetParent(nameInputGo.transform, false);
            var nameTextRect = nameTextGo.GetComponent<RectTransform>();
            nameTextRect.anchorMin = Vector2.zero;
            nameTextRect.anchorMax = Vector2.one;
            nameTextRect.sizeDelta = Vector2.zero;
            var nameText = nameTextGo.GetComponent<TextMeshProUGUI>();
            nameText.font = GetFont();
            nameText.fontSize = 14;
            nameText.color = Color.white;
            nameText.alignment = TextAlignmentOptions.MidlineLeft;
            nameText.text = bp.Name;
            nameText.enableWordWrapping = false;

            var namePlaceholderGo = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            namePlaceholderGo.transform.SetParent(nameInputGo.transform, false);
            var phRect = namePlaceholderGo.GetComponent<RectTransform>();
            phRect.anchorMin = Vector2.zero;
            phRect.anchorMax = Vector2.one;
            phRect.sizeDelta = Vector2.zero;
            var ph = namePlaceholderGo.GetComponent<TextMeshProUGUI>();
            ph.font = GetFont();
            ph.fontSize = 14;
            ph.fontStyle = FontStyles.Italic;
            ph.color = new Color(1, 1, 1, 0.35f);
            ph.text = LmI18n.Get("backpack.namePlaceholder");

            var nameInput = nameInputGo.GetComponent<TMP_InputField>();
            nameInput.textViewport = nameTextRect;
            nameInput.textComponent = nameText;
            nameInput.placeholder = ph;
            nameInput.characterLimit = 40;
            nameInput.lineLimit = 1;
            nameInput.onEndEdit.AddListener((string text) =>
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    nameText.text = bp.Name;
                    return;
                }
                bp.Name = text.Trim();
                BackpackStore.Save();
            });
            nameInput.interactable = false;

            var metaGo = new GameObject("Meta", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            metaGo.transform.SetParent(cardGo.transform, false);
            var metaRect = metaGo.GetComponent<RectTransform>();
            metaRect.anchorMin = new Vector2(0, 0);
            metaRect.anchorMax = new Vector2(1, 0.5f);
            metaRect.pivot = new Vector2(0, 0);
            metaRect.offsetMin = new Vector2(70, 4);
            metaRect.offsetMax = new Vector2(-8, -2);
            var meta = metaGo.GetComponent<TextMeshProUGUI>();
            meta.font = GetFont();
            meta.fontSize = 11;
            meta.color = new Color(0.7f, 0.75f, 0.82f);
            meta.alignment = TextAlignmentOptions.MidlineLeft;
            meta.enableWordWrapping = false;
            var floorCount = bp.Floors.Count;
            var eventCount = bp.Floors.Sum(f => f.Events.Count);
            meta.text = $"<mspace=0.55em>{floorCount}</mspace> tiles  <mspace=0.55em>{eventCount}</mspace> events";

            _cards.Add(new CardLink
            {
                Blueprint = bp,
                Root = cardRect,
                Background = cardBg,
                Thumbnail = thumb,
                NameInput = nameInput,
                MetaText = meta
            });

            CreateSmallButton(cardGo.transform, "Select",
                LmI18n.Get("backpack.paste"), new Vector2(-36, 0), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(56, 24), 10, () =>
                {
                    if (_editor == null) return;
                    BackpackController.Arm(_editor, bp.Id);
                });

            CreateSmallButton(cardGo.transform, "Delete",
                LmI18n.Get("backpack.delete"), new Vector2(-8, 0), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(24, 24), 10, () =>
                {
                    if (_editor == null) return;
                    _pendingDeleteId = bp.Id;
                });
        }

        private static void CreateSmallButton(Transform parent, string name, string label,
            Vector2 anchoredPos, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 sizeDelta, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var btnRect = btnGo.GetComponent<RectTransform>();
            btnRect.anchorMin = anchorMin;
            btnRect.anchorMax = anchorMax;
            btnRect.pivot = anchorMax;
            btnRect.sizeDelta = sizeDelta;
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
            text.font = GetFont();
            text.fontSize = fontSize;
            text.color = new Color(0.75f, 0.80f, 0.88f);
            text.alignment = TextAlignmentOptions.Center;
            text.text = label;

            btn.onClick.AddListener(onClick);
        }

        // ---------- font ----------

        private static TMP_FontAsset? GetFont()
        {
            if (_font != null) return _font;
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

        private static Texture2D GeneratePlaceholderThumbnail()
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var color = new Color(0.2f, 0.35f, 0.55f, 1f);
            var pixels = new Color[64 * 64];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = color;
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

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
    }
}
