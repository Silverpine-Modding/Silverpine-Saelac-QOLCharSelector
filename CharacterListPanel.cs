#nullable enable

using Silverpine.ModdingTools;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SilverpineMods.QOLCharSelector;

internal sealed partial class CharacterSelectionListController
{
    private const float PanelWidth = 284f;
    private const float MinimumWidth = 242f;
    private const float PanelGap = 20f;
    private const float HeaderHeight = 48f;
    private const float SearchHeight = 42f;
    private const float SearchGap = 6f;
    private const float RowHeight = 62f;
    private const float RowSpacing = 5f;
    private const float ScrollbarWidth = 14f;
    private const float Padding = 4f;
    private const float Stride = RowHeight + RowSpacing;

    private static readonly Color PanelColor =
        new(0.055f, 0.045f, 0.035f, 0.96f);
    private static readonly Color ViewportColor =
        new(0f, 0f, 0f, 0.16f);
    private static readonly Color SelectedColor =
        new(1f, 0.79f, 0.38f, 1f);
    private static readonly Color UnselectedBarColor =
        new(1f, 1f, 1f, 0f);

    private RectTransform panel = null!;
    private RectTransform viewport = null!;
    private RectTransform content = null!;
    private ScrollRect scrollRect = null!;
    private TextMeshProUGUI title = null!;
    private TMP_InputField searchInput = null!;
    private bool layoutDirty = true;

    private void OnRectTransformDimensionsChange() => layoutDirty = true;

    private void FitPanel()
    {
        var creation = (RectTransform)panel.parent;
        var selectorRect = (RectTransform)selector.transform;
        var canvas = (RectTransform)creation.GetComponentInParent<Canvas>().rootCanvas.transform;
        // The screen edge and the character creation window can have
        // different local scales under the game's CanvasScaler.
        Vector3 edge = canvas.TransformPoint(new Vector3(canvas.rect.xMin, 0f));
        float space = creation.rect.xMin - creation.InverseTransformPoint(edge).x - 8f;
        float gap = Mathf.Clamp(space - PanelWidth, 6f, PanelGap);
        float width = Mathf.Clamp(space - gap, MinimumWidth, PanelWidth);
        float scale = Mathf.Clamp((space - gap) / width, 0.5f, 1f);
        panel.sizeDelta = new Vector2(width, Mathf.Clamp(selectorRect.rect.height, 360f, 520f));
        panel.localScale = new Vector3(scale, scale, 1f);
        panel.anchoredPosition = new Vector2(-gap, selectorRect.anchoredPosition.y);
        layoutDirty = false;
    }

    private void CreatePanel()
    {
        RectTransform characterCreation =
            (RectTransform)selector.transform.parent;
        RectTransform selectorRect = (RectTransform)selector.transform;

        GameObject panelObject = new(
            "Character Selection List",
            typeof(RectTransform),
            typeof(Image));
        panel = panelObject.GetComponent<RectTransform>();
        // TMP's first OnEnable creates the caret and registers text callbacks.
        // Enable only after its viewport and text components have been assigned.
        panelObject.SetActive(false);
        panel.SetParent(characterCreation, worldPositionStays: false);
        panel.SetSiblingIndex(0);
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 0.5f);
        panel.pivot = new Vector2(1f, 0.5f);

        Image panelBackground = panelObject.GetComponent<Image>();
        Image? nativeBackground = selectorRect.childCount == 0 ? null :
            selectorRect.GetChild(0).Find("Background")?.GetComponent<Image>();
        if (nativeBackground != null && nativeBackground.sprite != null)
        {
            panelBackground.sprite = nativeBackground.sprite;
            panelBackground.type = nativeBackground.type;
        }
        panelBackground.color = PanelColor;
        panelBackground.raycastTarget = true;

        CreateTitle();
        CreateSearchField();
        CreateScrollArea();
    }

    private void CreateTitle()
    {
        title = ModUi.CloneTitle(
            buttonTemplate,
            panel,
            "Characters",
            HeaderHeight);
        title.name = "Character List Title";
        title.text = "Characters";
        title.alignment = TextAlignmentOptions.Center;
        title.enableWordWrapping = false;
        title.overflowMode = TextOverflowModes.Ellipsis;
        title.enableAutoSizing = true;
        title.fontSizeMin = 19f;
        title.fontSizeMax = 30f;
        title.raycastTarget = false;

        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = Vector2.one;
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = Vector2.zero;
        titleRect.sizeDelta = new Vector2(0f, HeaderHeight);
    }

    private void CreateSearchField()
    {
        GameObject inputObject = new(
            "Character Search",
            typeof(RectTransform),
            typeof(Image));
        RectTransform inputRect =
            inputObject.GetComponent<RectTransform>();
        inputRect.SetParent(panel, worldPositionStays: false);
        inputRect.anchorMin = new Vector2(0f, 1f);
        inputRect.anchorMax = Vector2.one;
        inputRect.pivot = new Vector2(0.5f, 1f);
        inputRect.anchoredPosition = new Vector2(0f, -HeaderHeight);
        inputRect.sizeDelta = new Vector2(-16f, SearchHeight);

        // Use the game's serialized reference even if our own input is first
        // in the hierarchy or another mod added a search field.
        TMP_InputField nativeInput = nameInput;
        Image background = inputObject.GetComponent<Image>();
        if (nativeInput?.targetGraphic is Image nativeImage)
        {
            background.sprite = nativeImage.sprite;
            background.type = nativeImage.type;
            background.color = nativeImage.color;
        }
        else if (buttonTemplate.targetGraphic is Image buttonImage)
        {
            background.sprite = buttonImage.sprite;
            background.type = buttonImage.type;
            background.color = buttonImage.color;
        }
        else
        {
            background.color = new Color(0.18f, 0.14f, 0.10f, 1f);
        }

        GameObject textAreaObject = new(
            "Text Area",
            typeof(RectTransform),
            typeof(RectMask2D));
        RectTransform textArea =
            textAreaObject.GetComponent<RectTransform>();
        textArea.SetParent(inputRect, worldPositionStays: false);
        textArea.anchorMin = Vector2.zero;
        textArea.anchorMax = Vector2.one;
        textArea.offsetMin = new Vector2(12f, 5f);
        textArea.offsetMax = new Vector2(-12f, -5f);

        TextMeshProUGUI textSource =
            nativeInput?.textComponent as TextMeshProUGUI
            ?? buttonTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
        TextMeshProUGUI inputText = Instantiate(
            textSource,
            textArea,
            worldPositionStays: false);
        ConfigureInputText(inputText, "");
        inputText.name = "Text";

        TextMeshProUGUI placeholder = Instantiate(
            textSource,
            textArea,
            worldPositionStays: false);
        ConfigureInputText(placeholder, "Search characters...");
        placeholder.name = "Placeholder";
        placeholder.fontStyle = FontStyles.Italic;
        Color placeholderColor = placeholder.color;
        placeholderColor.a = 0.55f;
        placeholder.color = placeholderColor;

        searchInput = inputObject.AddComponent<TMP_InputField>();
        searchInput.targetGraphic = background;
        searchInput.textViewport = textArea;
        searchInput.textComponent = inputText;
        searchInput.placeholder = placeholder;
        searchInput.lineType = TMP_InputField.LineType.SingleLine;
        searchInput.contentType = TMP_InputField.ContentType.Standard;
        searchInput.characterLimit = 80;
        searchInput.onFocusSelectAll = false;
        searchInput.colors = nativeInput?.colors ?? buttonTemplate.colors;
        searchInput.richText = false;
        searchInput.navigation = new Navigation { mode = Navigation.Mode.None };
        searchInput.SetTextWithoutNotify(filter);
        searchInput.onValueChanged.AddListener(OnSearchChanged);
    }

    private static void ConfigureInputText(
        TextMeshProUGUI text,
        string value)
    {
        text.text = value;
        text.richText = false;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enableAutoSizing = false;
        text.fontSize = 21f;
        text.raycastTarget = false;

        RectTransform rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
    }

    private void CreateScrollArea()
    {
        GameObject scrollObject = new(
            "Character List Scroll View",
            typeof(RectTransform));
        RectTransform scrollHost =
            scrollObject.GetComponent<RectTransform>();
        scrollHost.SetParent(panel, worldPositionStays: false);
        scrollHost.anchorMin = Vector2.zero;
        scrollHost.anchorMax = Vector2.one;
        scrollHost.offsetMin = new Vector2(8f, 8f);
        scrollHost.offsetMax = new Vector2(
            -8f,
            -(HeaderHeight + SearchHeight + SearchGap));

        GameObject viewportObject = new(
            "Viewport",
            typeof(RectTransform),
            typeof(Image),
            typeof(RectMask2D));
        viewport = viewportObject.GetComponent<RectTransform>();
        viewport.SetParent(scrollHost, worldPositionStays: false);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = new Vector2(
            -(ScrollbarWidth + 6f),
            0f);
        Image viewportImage = viewportObject.GetComponent<Image>();
        viewportImage.color = ViewportColor;
        viewportImage.raycastTarget = true;

        GameObject contentObject = new(
            "Characters",
            typeof(RectTransform));
        content = contentObject.GetComponent<RectTransform>();
        content.SetParent(viewport, worldPositionStays: false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;

        Scrollbar scrollbar = CreateScrollbar(scrollHost);
        scrollRect = scrollObject.AddComponent<ScrollRect>();
        scrollRect.viewport = viewport;
        scrollRect.content = content;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.inertia = true;
        scrollRect.decelerationRate = 0.135f;
        scrollRect.scrollSensitivity = 42f;
        scrollRect.verticalScrollbar = scrollbar;
        scrollRect.verticalScrollbarVisibility =
            ScrollRect.ScrollbarVisibility.AutoHide;
        scrollRect.verticalScrollbarSpacing = 6f;
        scrollRect.onValueChanged.AddListener(OnScroll);
    }

    private static Scrollbar CreateScrollbar(RectTransform parent)
    {
        GameObject scrollbarObject = new(
            "Scrollbar",
            typeof(RectTransform),
            typeof(Image),
            typeof(Scrollbar));
        RectTransform scrollbarRect =
            scrollbarObject.GetComponent<RectTransform>();
        scrollbarRect.SetParent(parent, worldPositionStays: false);
        scrollbarRect.anchorMin = new Vector2(1f, 0f);
        scrollbarRect.anchorMax = Vector2.one;
        scrollbarRect.pivot = new Vector2(1f, 0.5f);
        scrollbarRect.offsetMin = new Vector2(-ScrollbarWidth, 0f);
        scrollbarRect.offsetMax = Vector2.zero;

        Image background = scrollbarObject.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.34f);

        GameObject slidingObject = new(
            "Sliding Area",
            typeof(RectTransform));
        RectTransform sliding =
            slidingObject.GetComponent<RectTransform>();
        sliding.SetParent(scrollbarRect, worldPositionStays: false);
        sliding.anchorMin = Vector2.zero;
        sliding.anchorMax = Vector2.one;
        sliding.offsetMin = new Vector2(3f, 3f);
        sliding.offsetMax = new Vector2(-3f, -3f);

        GameObject handleObject = new(
            "Handle",
            typeof(RectTransform),
            typeof(Image));
        RectTransform handle = handleObject.GetComponent<RectTransform>();
        handle.SetParent(sliding, worldPositionStays: false);
        handle.anchorMin = Vector2.zero;
        handle.anchorMax = Vector2.one;
        handle.offsetMin = Vector2.zero;
        handle.offsetMax = Vector2.zero;
        Image handleImage = handleObject.GetComponent<Image>();
        handleImage.color = new Color(0.78f, 0.68f, 0.50f, 0.95f);

        Scrollbar scrollbar = scrollbarObject.GetComponent<Scrollbar>();
        scrollbar.handleRect = handle;
        scrollbar.targetGraphic = handleImage;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
        return scrollbar;
    }
}
