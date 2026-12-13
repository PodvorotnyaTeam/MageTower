using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class WorkshopPanel : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    private static readonly Color Ink = new(0.20f, 0.13f, 0.10f);
    private static readonly Color Paper = new(0.91f, 0.83f, 0.67f);
    private static readonly Color Card = new(0.96f, 0.90f, 0.77f);
    private static readonly Color Copper = new(0.40f, 0.24f, 0.17f);

    private Transform body;
    private Transform footer;
    private float previousTimeScale;
    private bool ownsPause;

    public static WorkshopPanel Open(string heading, string subtitle)
    {
        if (IsOpen)
            return null;

        var root = new GameObject("Workshop panel", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        var panel = root.AddComponent<WorkshopPanel>();
        panel.previousTimeScale = Time.timeScale;
        panel.ownsPause = IsOpen = true;
        Time.timeScale = 0f;
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        root.GetComponent<Canvas>().sortingOrder = 140;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 1f;
        MageTower.Shop.OrderBookUI.EnsureEventSystem();
        panel.Build(heading, subtitle);
        return panel;
    }

    private void Build(string heading, string subtitle)
    {
        Image scrim = ImageAt("Backdrop", transform, new Color(.08f, .05f, .04f, .68f));
        Stretch(scrim.rectTransform, Vector2.zero, Vector2.one);

        Image frame = ImageAt("Frame", scrim.transform, Copper);
        Stretch(frame.rectTransform, new Vector2(.16f, .11f), new Vector2(.84f, .89f));
        var paper = ImageAt("Paper", frame.transform, Paper);
        Stretch(paper.rectTransform, Vector2.zero, Vector2.one);
        paper.rectTransform.offsetMin = new Vector2(4, 4);
        paper.rectTransform.offsetMax = new Vector2(-4, -4);
        var layout = paper.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(26, 26, 18, 18);
        layout.spacing = 8;
        layout.childForceExpandHeight = false;

        AddLine(paper.transform, heading, 36, 48, Ink, FontStyles.Bold);
        AddLine(paper.transform, subtitle, 20, 32, Copper);
        body = new GameObject("Rows", typeof(RectTransform), typeof(LayoutElement), typeof(VerticalLayoutGroup)).transform;
        body.SetParent(paper.transform, false);
        body.GetComponent<LayoutElement>().flexibleHeight = 1;
        var rows = body.GetComponent<VerticalLayoutGroup>();
        rows.spacing = 8;
        rows.childForceExpandHeight = false;

        footer = new GameObject("Actions", typeof(RectTransform), typeof(LayoutElement), typeof(HorizontalLayoutGroup)).transform;
        footer.SetParent(paper.transform, false);
        var footerSize = footer.GetComponent<LayoutElement>();
        footerSize.preferredHeight = 44;
        footerSize.flexibleHeight = 0;
        var buttons = footer.GetComponent<HorizontalLayoutGroup>();
        buttons.spacing = 12;
        buttons.childAlignment = TextAnchor.MiddleRight;
        buttons.childForceExpandWidth = false;
        buttons.childForceExpandHeight = false;
        AddButton(footer, "Закрыть", Close, 150);
    }

    public void AddRow(string title, string details, string button = null, Action action = null)
    {
        Image row = ImageAt(title, body, Card);
        var rowSize = row.gameObject.AddComponent<LayoutElement>();
        rowSize.preferredHeight = 79;
        rowSize.flexibleHeight = 0;
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 5, 5);
        layout.spacing = 10;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        var labels = new GameObject("Labels", typeof(RectTransform), typeof(LayoutElement), typeof(VerticalLayoutGroup)).transform;
        labels.SetParent(row.transform, false);
        labels.GetComponent<LayoutElement>().flexibleWidth = 1;
        labels.GetComponent<VerticalLayoutGroup>().childForceExpandHeight = false;
        AddLine(labels, title, 23, 30, Ink, FontStyles.Bold);
        AddLine(labels, details, 18, 36, Copper);
        if (button != null && action != null)
            AddButton(row.transform, button, action, 160);
    }

    public void AddAction(string label, Action action) => AddButton(footer, label, action, 220);

    private static TMP_Text AddLine(Transform parent, string value, float size, float height, Color color,
        FontStyles style = FontStyles.Normal)
    {
        var text = CreateText(parent, value, size, color, style);
        text.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        return text;
    }

    public static TMP_Text CreateText(Transform parent, string value, float size, Color color,
        FontStyles style = FontStyles.Normal)
    {
        var label = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        label.transform.SetParent(parent, false);
        var text = label.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMax = size;
        text.fontSizeMin = size * .72f;
        text.fontStyle = style;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static void AddButton(Transform parent, string label, Action action, float width)
    {
        var image = ImageAt(label, parent, Copper);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => action());
        var element = image.gameObject.AddComponent<LayoutElement>();
        element.preferredWidth = width;
        element.preferredHeight = 44;
        var text = CreateText(image.transform, label, 20, Card, FontStyles.Bold);
        Stretch(text.rectTransform, Vector2.zero, Vector2.one);
        text.alignment = TextAlignmentOptions.Center;
    }

    private static Image ImageAt(string name, Transform parent, Color color)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        var image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            Close();
    }

    public void Close()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (!ownsPause)
            return;
        ownsPause = IsOpen = false;
        Time.timeScale = previousTimeScale;
    }
}
