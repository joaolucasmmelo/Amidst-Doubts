using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Shows "magazine / reserve" of the player's weapon in the bottom right corner of the screen.
// If no text is assigned, it builds its own canvas and text
public class AmmoHUD : MonoBehaviour
{
    [Header("References (optional)")]
    [Tooltip("Found in the scene if left empty")]
    [SerializeField] PlayerShooting shooting;
    [Tooltip("Built automatically if left empty")]
    [SerializeField] TextMeshProUGUI ammoText;

    [Header("Look")]
    [SerializeField] float fontSize = 40f;
    [Tooltip("Size of the magazine number relative to the reserve")]
    [SerializeField] float magazineScale = 1.4f;
    [Tooltip("Distance from the bottom right corner of the screen")]
    [SerializeField] Vector2 margin = new Vector2(60f, 50f);
    [SerializeField] Color textColor = Color.white;
    [Tooltip("Magazine number color when it is empty")]
    [SerializeField] Color emptyColor = new Color(1f, 0.35f, 0.35f, 1f);

    int shownMagazine = -1;
    int shownReserve = -1;

    void Awake()
    {
        if (ammoText == null)
        {
            ammoText = BuildDefault();
        }
    }

    void Start()
    {
        if (shooting == null)
        {
            shooting = FindFirstObjectByType<PlayerShooting>();
        }
        ApplyGameFont();
    }

    // Same font as the inventory: the text is replaced by a copy of the inventory's control hints, which
    // already render correctly with it (font, material, shadow), keeping this text's place and size
    void ApplyGameFont()
    {
        InventoryUI inventory = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        TextMeshProUGUI source = inventory != null ? inventory.ControlHintsText : null;
        if (source == null || ammoText == null)
        {
            return;
        }
        RectTransform oldRect = ammoText.rectTransform;
        TextMeshProUGUI copy = Instantiate(source, oldRect.parent);
        copy.name = "AmmoText";
        RectTransform rect = copy.rectTransform;
        rect.anchorMin = oldRect.anchorMin;
        rect.anchorMax = oldRect.anchorMax;
        rect.pivot = oldRect.pivot;
        rect.anchoredPosition = oldRect.anchoredPosition;
        rect.sizeDelta = oldRect.sizeDelta;
        rect.localScale = Vector3.one;
        copy.fontSize = fontSize;
        copy.enableAutoSizing = false;
        copy.alignment = TextAlignmentOptions.BottomRight;
        copy.textWrappingMode = TextWrappingModes.NoWrap;
        copy.color = textColor;
        copy.raycastTarget = false;
        copy.gameObject.SetActive(true);

        // SDF text needs these extra vertex channels on its canvas
        Canvas canvas = copy.canvas;
        if (canvas != null)
        {
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
        }

        Destroy(ammoText.gameObject);
        ammoText = copy;
        shownMagazine = shownReserve = -1;
    }

    void LateUpdate()
    {
        // Hidden without a weapon and while a menu freezes the game (inventory, pause, puzzle)
        bool visible = shooting != null && shooting.isActiveAndEnabled && Time.timeScale > 0f;
        if (ammoText.gameObject.activeSelf != visible)
        {
            ammoText.gameObject.SetActive(visible);
        }
        if (!visible)
        {
            return;
        }

        // Rebuilds the text only when a number changes
        int magazine = shooting.CurrentAmmo;
        int reserve = shooting.ReserveAmmo;
        if (magazine == shownMagazine && reserve == shownReserve)
        {
            return;
        }
        shownMagazine = magazine;
        shownReserve = reserve;

        Color magazineColor = magazine > 0 ? textColor : emptyColor;
        ammoText.text = $"<size={magazineScale * 100f}%><color=#{ColorUtility.ToHtmlStringRGBA(magazineColor)}>{magazine}</color></size> / {reserve}";
    }

    TextMeshProUGUI BuildDefault()
    {
        GameObject canvasObject = new GameObject("AmmoHUDCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Below the interaction prompt (50) and the menus
        canvas.sortingOrder = 10;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject textObject = new GameObject("AmmoText", typeof(RectTransform));
        textObject.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = (RectTransform)textObject.transform;
        rect.SetParent(canvasObject.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-margin.x, margin.y);
        rect.sizeDelta = new Vector2(400f, 100f);

        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.color = textColor;
        text.alignment = TextAlignmentOptions.BottomRight;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 200);
        return text;
    }
}
