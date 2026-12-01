using TMPro;

// Keeps an item's name and description inside their boxes, whatever their length:
// the name stays on one line and shrinks to fit (a wrapped second line would run into the description),
// the description shrinks a little when it would spill out of its box
public static class ItemTextFit
{
    const float NameMinScale = 0.55f;
    const float DescriptionMinScale = 0.7f;

    public static void Apply(TextMeshProUGUI nameText, TextMeshProUGUI descriptionText)
    {
        if (nameText != null)
        {
            Fit(nameText, NameMinScale);
            nameText.textWrappingMode = TextWrappingModes.NoWrap;
            nameText.overflowMode = TextOverflowModes.Ellipsis;
        }
        if (descriptionText != null)
        {
            Fit(descriptionText, DescriptionMinScale);
            descriptionText.overflowMode = TextOverflowModes.Ellipsis;
        }
    }

    // Auto size between the designed size and a fraction of it. The designed size is remembered the first
    // time, so calling this again doesn't keep lowering it
    static void Fit(TextMeshProUGUI text, float minScale)
    {
        if (!text.enableAutoSizing)
        {
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = text.fontSize * minScale;
            text.enableAutoSizing = true;
        }
    }
}
