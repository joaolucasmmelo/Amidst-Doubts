using TMPro;
using UnityEngine;

// Short line of text at the bottom of the screen for things the player tries in the world
// ("It's locked.", "Used the Brass Key."). Creates its own overlay canvas the first time it's used
public class WorldMessage : MonoBehaviour
{
    const float FadeTime = 0.4f;
    const float FontSize = 34f;
    const float BottomOffset = 140f;

    static WorldMessage instance;

    TextMeshProUGUI text;
    float hideAt;

    public static void Show(string message, float duration = 2.5f)
    {
        if (instance == null)
        {
            instance = Create();
        }
        instance.text.text = Loc.T(message, false);
        instance.hideAt = Time.unscaledTime + duration;
        instance.text.alpha = 1f;
    }

    static WorldMessage Create()
    {
        GameObject root = new GameObject("WorldMessage");
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        UnityEngine.UI.CanvasScaler scaler = root.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject textObject = new GameObject("Text");
        textObject.transform.SetParent(root.transform, false);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        GameFont.Apply(text);
        text.fontSize = FontSize;
        text.alignment = TextAlignmentOptions.Bottom;
        text.color = Color.white;
        text.raycastTarget = false;
        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0.1f, 0f);
        rect.anchorMax = new Vector2(0.9f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, BottomOffset);
        rect.sizeDelta = new Vector2(0f, 100f);

        WorldMessage message = root.AddComponent<WorldMessage>();
        message.text = text;
        return message;
    }

    void Update()
    {
        // Unscaled: still fades while the game is paused
        float left = hideAt - Time.unscaledTime;
        text.alpha = Mathf.Clamp01(left / FadeTime);
    }

    void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }
}
