using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class CombatUi
{
    internal static readonly Color Panel = new Color(.025f, .055f, .09f, .87f);
    internal static readonly Color Track = new Color(.18f, .24f, .29f);
    internal static readonly Color Mint = new Color(.23f, .97f, .79f);
    internal static readonly Color Amber = new Color(1f, .72f, .24f);
    internal static readonly Color Red = new Color(1f, .28f, .24f);
    internal static readonly Color Ice = new Color(.73f, .83f, .91f);

    internal static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    internal static Image Box(Transform parent, string name, float x, float y, float w, float h, Color tint)
    {
        var image = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.color = tint;
        return image;
    }

    internal static TMP_Text Label(Transform parent, string name, float x, float y, float w, float h,
        float size, Color tint, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        var label = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        label.fontStyle = FontStyles.Bold;
        label.alignment = alignment;
        label.color = tint;
        label.fontSize = label.fontSizeMax = size;
        label.fontSizeMin = size * .6f;
        label.enableAutoSizing = true;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        return label;
    }
}
