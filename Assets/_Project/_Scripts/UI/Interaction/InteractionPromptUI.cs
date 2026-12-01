using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Screen-space prompt that follows the aimed object:
//
//      [E]  Item name        (doors and puzzles: just [E])
//       v
//    (object)
//
// If its references are empty, it builds this default layout by itself
public class InteractionPromptUI : MonoBehaviour
{
    [Header("References (optional, built automatically if empty)")]
    [SerializeField] RectTransform root;
    [SerializeField] TextMeshProUGUI keyText;
    [SerializeField] TextMeshProUGUI labelText;

    [Header("Distance (meters, from the camera)")]
    [Tooltip("The key button and the arrowhead only show when the object is at most this far")]
    [SerializeField, Min(0f)] float keyDistance = 4f;
    [Tooltip("The item name only shows when the object is at most this far")]
    [SerializeField, Min(0f)] float labelDistance = 2.5f;

    [Header("Look")]
    [SerializeField] float keySize = 44f;
    [SerializeField] float arrowWidth = 18f;
    [SerializeField] float arrowHeight = 12f;
    [Tooltip("Space between the arrowhead and the key button")]
    [SerializeField] float arrowGap = 4f;
    [Tooltip("Space between the key button and the item name")]
    [SerializeField] float labelGap = 12f;
    [SerializeField] Color keyBackground = new Color(0f, 0f, 0f, 0.6f);
    [SerializeField] Color keyBorder = Color.white;
    [SerializeField] Color textColor = Color.white;

    Canvas canvas;
    RectTransform canvasRect;
    IInteractionPrompt target;
    Component targetComponent;

    void Awake()
    {
        if (root == null)
        {
            BuildDefault();
        }
        canvas = root.GetComponentInParent<Canvas>();
        canvasRect = (RectTransform)canvas.transform;
        root.gameObject.SetActive(false);
    }

    // Shows the prompt for the given target with the given key, or hides it when target is null
    public void Show(IInteractionPrompt newTarget, string keyLabel)
    {
        target = newTarget;
        targetComponent = newTarget as Component;
        if (target == null)
        {
            root.gameObject.SetActive(false);
            return;
        }
        keyText.text = keyLabel;
        labelText.text = target.PromptLabel;
        Follow();
    }

    void LateUpdate()
    {
        if (target == null)
        {
            return;
        }
        // The target was destroyed (e.g. picked up), a menu froze the game, or interacting would do nothing now
        if (targetComponent == null || Time.timeScale == 0f || !target.PromptVisible)
        {
            root.gameObject.SetActive(false);
            if (targetComponent == null)
            {
                target = null;
            }
            return;
        }
        labelText.text = target.PromptLabel;
        Follow();
    }

    // Shows the parts allowed by the distance and puts the tip of the arrowhead on the target's anchor point
    void Follow()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }
        Vector3 anchor = target.PromptAnchor;
        Vector3 screen = cam.WorldToScreenPoint(anchor);
        float distance = Vector3.Distance(cam.transform.position, anchor);

        // Hidden when behind the camera or farther than the key distance
        bool visible = screen.z > 0f && distance <= keyDistance;
        if (root.gameObject.activeSelf != visible)
        {
            root.gameObject.SetActive(visible);
        }
        if (!visible)
        {
            return;
        }
        // The name needs to be closer than the key. Targets without a name (doors, puzzles) show only the key
        bool showLabel = distance <= labelDistance && !string.IsNullOrEmpty(labelText.text);
        if (labelText.gameObject.activeSelf != showLabel)
        {
            labelText.gameObject.SetActive(showLabel);
        }
        Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, uiCamera, out Vector2 local))
        {
            root.anchoredPosition = local;
        }
    }

    // ---------- Default layout ----------

    void BuildDefault()
    {
        // Own overlay canvas, above the HUD but below the menus (pause menu uses 100)
        GameObject canvasObject = new GameObject("InteractionPromptCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        Canvas promptCanvas = canvasObject.GetComponent<Canvas>();
        promptCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        promptCanvas.sortingOrder = 50;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // Root = the tip of the arrowhead; everything else is placed above it
        root = CreateRect("Prompt", canvasObject.transform);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0f);
        root.sizeDelta = Vector2.zero;

        // Arrowhead pointing down, its tip at the root
        RectTransform arrow = CreateRect("Arrowhead", root);
        arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0f);
        arrow.pivot = new Vector2(0.5f, 0f);
        arrow.sizeDelta = new Vector2(arrowWidth, arrowHeight);
        Image arrowImage = arrow.gameObject.AddComponent<Image>();
        arrowImage.sprite = CreateDownTriangleSprite();
        arrowImage.color = keyBorder;
        arrowImage.raycastTarget = false;

        // Key button above the arrowhead: dark square with a light border
        float keyBottom = arrowHeight + arrowGap;
        RectTransform key = CreateRect("KeyButton", root);
        key.anchorMin = key.anchorMax = new Vector2(0.5f, 0f);
        key.pivot = new Vector2(0.5f, 0f);
        key.anchoredPosition = new Vector2(0f, keyBottom);
        key.sizeDelta = new Vector2(keySize, keySize);
        Image keyImage = key.gameObject.AddComponent<Image>();
        keyImage.color = keyBackground;
        keyImage.raycastTarget = false;
        Outline border = key.gameObject.AddComponent<Outline>();
        border.effectColor = keyBorder;
        border.effectDistance = new Vector2(2f, -2f);

        keyText = CreateText("Key", key, 26f, TextAlignmentOptions.Center);
        RectTransform keyTextRect = keyText.rectTransform;
        keyTextRect.anchorMin = Vector2.zero;
        keyTextRect.anchorMax = Vector2.one;
        keyTextRect.offsetMin = keyTextRect.offsetMax = Vector2.zero;
        keyText.fontStyle = FontStyles.Bold;

        // Item name to the right of the key button, vertically centered on it
        labelText = CreateText("Label", root, 28f, TextAlignmentOptions.Left);
        RectTransform labelRect = labelText.rectTransform;
        labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 0f);
        labelRect.pivot = new Vector2(0f, 0.5f);
        labelRect.anchoredPosition = new Vector2(keySize * 0.5f + labelGap, keyBottom + keySize * 0.5f);
        labelRect.sizeDelta = new Vector2(600f, keySize);
    }

    static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    TextMeshProUGUI CreateText(string name, Transform parent, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.alignment = alignment;
        text.color = textColor;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        // Shadow-like outline keeps the text readable over bright scenes
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 200);
        return text;
    }

    // Small white triangle with its tip at the bottom, generated so no sprite asset is needed
    static Sprite CreateDownTriangleSprite()
    {
        const int size = 32;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            // Row y = 0 is the bottom (the tip); the triangle widens towards the top
            float halfWidth = (y + 0.5f) / size * (size * 0.5f);
            for (int x = 0; x < size; x++)
            {
                float distance = Mathf.Abs(x + 0.5f - size * 0.5f);
                // One pixel of soft edge for anti-aliasing
                byte alpha = (byte)(Mathf.Clamp01(halfWidth - distance + 0.5f) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0f), 100f);
    }
}
