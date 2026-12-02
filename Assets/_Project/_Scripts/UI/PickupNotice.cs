using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// "You got ..." screen shown when an item is picked up (RE4 style): the world darkens, the item is shown in the
// middle (posed for each kind of item, turning slowly on itself) and a plate below names it. The item is already in the inventory; this only shows it.
// Confirm or Cancel (Q) closes it. The game is paused meanwhile. Builds itself the first time
public class PickupNotice : MonoBehaviour
{
    const float FadeTime = 0.15f;

    static PickupNotice instance;
    static int closedFrame = -1;

    public static bool IsOpen { get; private set; }
    // Also on the frame it closed, so the closing press isn't read by the game too
    public static bool BlocksInput => IsOpen || Time.frameCount == closedFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        closedFrame = -1;
    }

    InventoryUI inventoryUI;
    ItemInspector inspector;
    ItemData shown;
    CanvasGroup group;
    RawImage model;
    Image icon;
    TextMeshProUGUI title;
    TextMeshProUGUI hints;
    InputAction confirm;
    InputAction cancel;
    const float SpinSpeed = 35f;
    float timeScaleBefore = 1f;
    int openedFrame;
    float openedAt;

    public static void Show(InventoryUI inventoryUI, ItemData item, int amount)
    {
        if (item == null)
        {
            return;
        }
        if (instance == null)
        {
            instance = new GameObject("PickupNotice").AddComponent<PickupNotice>();
            instance.Build();
        }
        instance.Open(inventoryUI, item, amount);
    }

    void Open(InventoryUI owner, ItemData item, int amount)
    {
        inventoryUI = owner;
        shown = item;
        IsOpen = true;
        openedFrame = Time.frameCount;
        openedAt = Time.unscaledTime;
        timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;

        string name = amount > 1 ? $"{item.ItemName} x{amount}" : item.ItemName;
        title.text = Loc.F("You got {0}.", $"<color=#E8C77A>{name}</color>");
        string key = cancel != null ? InventoryUI.GetKeyLabel(cancel) : "Q";
        hints.text = $"<color=#BF1F1A>[{key}]</color> {Loc.T("Continue")}";

        // The same turning model as the inventory's inspect view, or the icon if the item has no model
        ItemInspectPanel panel = owner != null ? owner.InspectPanel : null;
        inspector = panel != null ? panel.Inspector : null;
        bool has3D = inspector != null && panel.ModelTexture != null && inspector.Show(item);
        model.texture = has3D ? panel.ModelTexture : null;
        model.gameObject.SetActive(has3D);
        icon.sprite = item.Icon;
        icon.gameObject.SetActive(!has3D && item.Icon != null);

        group.alpha = 0f;
        gameObject.SetActive(true);
    }

    void Update()
    {
        if (!IsOpen)
        {
            return;
        }
        float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / FadeTime);
        group.alpha = t;
        // Turntable, RE4 style
        if (inspector != null && model.gameObject.activeSelf)
        {
            inspector.Spin(-SpinSpeed * Time.unscaledDeltaTime);
        }
        // The press that picked the item up doesn't close it
        if (Time.frameCount == openedFrame)
        {
            return;
        }
        if ((confirm != null && confirm.WasPressedThisFrame()) || (cancel != null && cancel.WasPressedThisFrame()))
        {
            Close();
        }
    }

    void Close()
    {
        IsOpen = false;
        closedFrame = Time.frameCount;
        if (inspector != null)
        {
            inspector.Hide();
        }
        Time.timeScale = timeScaleBefore;
        gameObject.SetActive(false);
        InventoryUI.RaisePickupClosed(shown);
        shown = null;
    }

    void Build()
    {
        DontDestroyOnLoad(gameObject);
        confirm = InputSystem.actions?.FindAction("Inventory/Confirm");
        cancel = InputSystem.actions?.FindAction("Inventory/Cancel");

        confirm?.Enable();
        cancel?.Enable();

        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Above the HUD, below the pause menu
        canvas.sortingOrder = 95;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        Image dark = Box("Darken", transform, new Color(0f, 0f, 0f, 0.82f));
        Stretch(dark.rectTransform);

        model = new GameObject("Model").AddComponent<RawImage>();
        model.transform.SetParent(transform, false);
        model.raycastTarget = false;
        Place(model.rectTransform, new Vector2(0.5f, 0.58f), new Vector2(620f, 620f));

        icon = new GameObject("Icon").AddComponent<Image>();
        icon.transform.SetParent(transform, false);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        Place(icon.rectTransform, new Vector2(0.5f, 0.58f), new Vector2(320f, 320f));

        // Plate across the lower part of the screen, with thin lines above and below
        Image plate = Box("Plate", transform, new Color(0.08f, 0.07f, 0.07f, 0.92f));
        Place(plate.rectTransform, new Vector2(0.5f, 0.18f), new Vector2(1920f, 170f));
        Image top = Box("LineTop", plate.transform, new Color(0.55f, 0.5f, 0.45f, 0.5f));
        Place(top.rectTransform, new Vector2(0.5f, 1f), new Vector2(1920f, 2f));
        Image bottom = Box("LineBottom", plate.transform, new Color(0.55f, 0.5f, 0.45f, 0.5f));
        Place(bottom.rectTransform, new Vector2(0.5f, 0f), new Vector2(1920f, 2f));

        title = Text("Title", plate.transform, 52f);
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(1600f, 120f));

        hints = Text("Hints", transform, 30f);
        Place(hints.rectTransform, new Vector2(0.5f, 0.05f), new Vector2(1200f, 50f));

        gameObject.SetActive(false);
    }

    static Image Box(string name, Transform parent, Color color)
    {
        Image image = new GameObject(name).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    TextMeshProUGUI Text(string name, Transform parent, float size)
    {
        TextMeshProUGUI text = new GameObject(name).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        GameFont.Apply(text);
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.9f, 0.87f, 0.82f);
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
