using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Backing plate of the inventory message: follows the text's visibility and fade (InventoryUI only
// toggles and fades the text) and stretches to the text's width
[RequireComponent(typeof(Image))]
public class MessagePlaque : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI text;
    [SerializeField] float horizontalPadding = 48f;
    [SerializeField] float minWidth = 320f;

    Image image;
    float baseAlpha;

    void Awake()
    {
        image = GetComponent<Image>();
        baseAlpha = image.color.a;
    }

    void LateUpdate()
    {
        bool visible = text != null && text.gameObject.activeInHierarchy && !string.IsNullOrEmpty(text.text);
        image.enabled = visible;
        if (!visible)
        {
            return;
        }
        Color c = image.color;
        c.a = baseAlpha * text.alpha;
        image.color = c;

        RectTransform rect = (RectTransform)transform;
        float width = Mathf.Max(minWidth, text.preferredWidth + horizontalPadding * 2f);
        rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
    }
}
