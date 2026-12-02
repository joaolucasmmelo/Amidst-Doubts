using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// End of the map: fades to black and shows "Você escapou" with the play time. Confirm goes back to the main menu.
// Show() is called by the exit's puzzle (onSolved)
public class EscapeScreen : MonoBehaviour
{
    [SerializeField] string mainMenuSceneName = "MainMenu";
    [SerializeField] float fadeTime = 1.5f;

    public static bool IsShowing { get; private set; }

    InputAction confirmAction;
    CanvasGroup group;
    bool ready;

    public void Show()
    {
        if (IsShowing)
        {
            return;
        }
        IsShowing = true;
        StartCoroutine(FadeIn());
    }

    IEnumerator FadeIn()
    {
        // Called from inside the inventory's puzzle mode, which closes itself (and gives time back) right after:
        // wait for that, then close it if it's still open and freeze the game
        yield return null;
        InventoryUI inventory = FindFirstObjectByType<InventoryUI>();
        if (inventory != null && inventory.IsOpen)
        {
            inventory.SetOpen(false);
        }
        Time.timeScale = 0f;

        confirmAction = InputSystem.actions?.FindAction("Inventory/Confirm");
        confirmAction?.Enable();
        Build();

        for (float t = 0f; t < fadeTime; t += Time.unscaledDeltaTime)
        {
            group.alpha = t / fadeTime;
            yield return null;
        }
        group.alpha = 1f;
        ready = true;
    }

    void Update()
    {
        if (ready && confirmAction != null && confirmAction.WasPressedThisFrame())
        {
            ready = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }

    void OnDestroy()
    {
        IsShowing = false;
    }

    void Build()
    {
        GameObject root = new GameObject("EscapeScreen");
        root.transform.SetParent(transform, false);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = root.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        Image black = new GameObject("Black").AddComponent<Image>();
        black.transform.SetParent(root.transform, false);
        black.color = Color.black;
        black.rectTransform.anchorMin = Vector2.zero;
        black.rectTransform.anchorMax = Vector2.one;
        black.rectTransform.sizeDelta = Vector2.zero;

        int seconds = Mathf.FloorToInt(GameSession.PlayTime);
        Label(root.transform, Loc.T("You escaped."), 90f, 60f);
        Label(root.transform, Loc.F("Time  {0}", $"{seconds / 60:00}:{seconds % 60:00}"), 40f, -40f);
        string key = confirmAction != null ? InventoryUI.GetKeyLabel(confirmAction) : "Enter";
        Label(root.transform, Loc.F("{0}  Main menu", key), 30f, -300f).color = new Color(0.75f, 0.75f, 0.75f);
    }

    static TextMeshProUGUI Label(Transform parent, string content, float size, float y)
    {
        TextMeshProUGUI text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        GameFont.Apply(text);
        text.text = content;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.rectTransform.anchoredPosition = new Vector2(0f, y);
        text.rectTransform.sizeDelta = new Vector2(1600f, 150f);
        return text;
    }
}
