using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Opening of a new game: the detective's thoughts, one line at a time on a black screen, each fading in and out,
// then the black fades away and the game starts. Only after New Game (not on a retry or a loaded save).
// Confirm skips to the next line. The game is frozen meanwhile
public class IntroCutscene : MonoBehaviour
{
    static readonly string[] Lines =
    {
        "Eu sabia desde o início para onde esse caso ia me levar...",
        "Mas não tinha ideia da calamidade deste lugar.",
        "PRECISO dar um jeito de sair daqui se quiser descobrir quem, ou o quê, está criando esses monstros...",
    };

    const float FadeIn = 1.4f;
    const float FadeOut = 1.1f;
    const float Gap = 0.5f;
    const float FinalFade = 2f;

    static bool playOnNextLoad;

    public static bool IsPlaying { get; private set; }

    // Set by New Game: the next scene to load opens with the intro
    public static void PlayOnNextLoad()
    {
        playOnNextLoad = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        playOnNextLoad = false;
        IsPlaying = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!playOnNextLoad || FindFirstObjectByType<PlayerController>() == null)
        {
            return;
        }
        playOnNextLoad = false;
        new GameObject("IntroCutscene").AddComponent<IntroCutscene>();
    }

    CanvasGroup black;
    TextMeshProUGUI line;
    PlayerCamera look;
    InputAction confirm;
    float previousTimeScale = 1f;
    bool skip;

    void Awake()
    {
        IsPlaying = true;
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        // No looking around behind the black screen
        look = FindFirstObjectByType<PlayerCamera>();
        if (look != null) look.enabled = false;
        confirm = InputSystem.actions?.FindAction("Inventory/Confirm");
        confirm?.Enable();
        Build();
    }

    void Start()
    {
        StartCoroutine(Play());
    }

    void Update()
    {
        // Scripts starting up in the scene set the time back to normal (the inventory closing itself, the
        // fade-in): it stays frozen until the last line is gone
        if (IsPlaying)
        {
            Time.timeScale = 0f;
        }
        if (confirm != null && confirm.WasPressedThisFrame())
        {
            skip = true;
        }
    }

    IEnumerator Play()
    {
        // A moment of darkness before the first line
        yield return Wait(0.8f, false);
        foreach (string text in Lines)
        {
            line.text = Loc.T(text);
            skip = false;
            yield return FadeText(0f, 1f, FadeIn);
            // Longer lines stay a little longer
            yield return Wait(2.2f + text.Length * 0.025f, true);
            skip = false;
            yield return FadeText(1f, 0f, FadeOut);
            yield return Wait(Gap, false);
        }

        // The game appears out of the dark
        Time.timeScale = previousTimeScale;
        if (look != null) look.enabled = true;
        IsPlaying = false;
        for (float t = 0f; t < FinalFade; t += Time.unscaledDeltaTime)
        {
            black.alpha = 1f - t / FinalFade;
            yield return null;
        }
        Destroy(gameObject);
    }

    IEnumerator FadeText(float from, float to, float duration)
    {
        for (float t = 0f; t < duration && !skip; t += Time.unscaledDeltaTime)
        {
            line.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
            yield return null;
        }
        line.alpha = to;
    }

    IEnumerator Wait(float seconds, bool skippable)
    {
        for (float t = 0f; t < seconds && !(skippable && skip); t += Time.unscaledDeltaTime)
        {
            yield return null;
        }
    }

    void OnDestroy()
    {
        if (IsPlaying)
        {
            IsPlaying = false;
            Time.timeScale = previousTimeScale;
            if (look != null) look.enabled = true;
        }
    }

    void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Above every other screen
        canvas.sortingOrder = 500;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        black = gameObject.AddComponent<CanvasGroup>();
        black.blocksRaycasts = false;

        Image background = new GameObject("Black").AddComponent<Image>();
        background.transform.SetParent(transform, false);
        background.color = Color.black;
        background.raycastTarget = false;
        background.rectTransform.anchorMin = Vector2.zero;
        background.rectTransform.anchorMax = Vector2.one;
        background.rectTransform.sizeDelta = Vector2.zero;

        line = new GameObject("Line").AddComponent<TextMeshProUGUI>();
        line.transform.SetParent(transform, false);
        GameFont.Apply(line);
        line.fontSize = 46f;
        line.alignment = TextAlignmentOptions.Center;
        line.textWrappingMode = TextWrappingModes.Normal;
        line.color = new Color(0.88f, 0.85f, 0.8f);
        line.alpha = 0f;
        line.raycastTarget = false;
        line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        line.rectTransform.sizeDelta = new Vector2(1300f, 300f);
    }
}
