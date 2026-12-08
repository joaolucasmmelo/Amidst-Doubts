using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Shown when the player loses the last life (there is no death animation yet): the world slows to a stop,
// the screen bleeds to dark red and the title appears, then Try Again / Main Menu / Quit Game.
public class GameOverScreen : MonoBehaviour
{
    public const string RetryId = "retry";
    public const string MainMenuId = "main_menu";
    public const string QuitId = "quit";

    [Header("References")]
    [SerializeField] GameObject panel;
    [SerializeField] CanvasGroup background;
    [SerializeField] CanvasGroup titleGroup;
    [SerializeField] CanvasGroup optionsGroup;
    [SerializeField] TextMenu menu;
    [SerializeField] TextMeshProUGUI controlHintsText;
    [SerializeField] ScreenFader fader;

    [Header("Input")]
    [SerializeField] InputActionReference confirmAction;

    [Header("Scenes")]
    [SerializeField] string mainMenuSceneName = "MainMenu";

    [Header("Timing (real seconds)")]
    [Tooltip("The game slows from normal speed to a full stop over this time")]
    [SerializeField] float slowDownTime = 1.2f;
    [SerializeField] float backgroundFadeTime = 1.5f;
    [SerializeField] float titleDelay = 0.6f;
    [SerializeField] float titleFadeTime = 1.2f;
    [SerializeField] float optionsDelay = 0.8f;
    [SerializeField] float optionsFadeTime = 0.6f;

    [Header("Control hints")]
    [SerializeField] Color hintKeyColor = new Color(0.75f, 0.12f, 0.1f, 1f);

    bool leaving;

    void Awake()
    {
        panel.SetActive(false);
    }

    void OnEnable()
    {
        PlayerHealth.PlayerDied += OnPlayerDied;
        menu.Confirmed += OnConfirmed;
    }

    void OnDisable()
    {
        PlayerHealth.PlayerDied -= OnPlayerDied;
        menu.Confirmed -= OnConfirmed;
    }

    void OnPlayerDied(PlayerHealth player)
    {
        StartCoroutine(Sequence());
    }

    IEnumerator Sequence()
    {
        background.alpha = 0f;
        titleGroup.alpha = 0f;
        optionsGroup.alpha = 0f;
        menu.Interactable = false;
        menu.enabled = false;
        panel.SetActive(true);

        // World slows down while the screen bleeds out
        float start = Time.timeScale;
        for (float t = 0f; t < Mathf.Max(slowDownTime, backgroundFadeTime); t += Time.unscaledDeltaTime)
        {
            Time.timeScale = Mathf.Lerp(start, 0f, Mathf.Clamp01(t / slowDownTime));
            background.alpha = Mathf.SmoothStep(0f, 1f, t / backgroundFadeTime);
            yield return null;
        }
        Time.timeScale = 0f;
        background.alpha = 1f;

        yield return new WaitForSecondsRealtime(titleDelay);
        yield return Fade(titleGroup, titleFadeTime);
        yield return new WaitForSecondsRealtime(optionsDelay);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshControlHints();
        menu.enabled = true;
        yield return Fade(optionsGroup, optionsFadeTime);
        menu.Interactable = true;
    }

    static IEnumerator Fade(CanvasGroup group, float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.SmoothStep(0f, 1f, t / duration);
            yield return null;
        }
        group.alpha = 1f;
    }

    void OnConfirmed(string id)
    {
        if (leaving)
        {
            return;
        }
        leaving = true;
        menu.Interactable = false;
        // Dead players start over: no inventory or lives carried from this attempt
        GameSession.ClearOnNextLoad();

        switch (id)
        {
            case RetryId:
                fader.FadeOut(Retry);
                break;
            case MainMenuId:
                fader.FadeOut(() => Load(mainMenuSceneName));
                break;
            case QuitId:
                fader.FadeOut(Quit);
                break;
        }
    }

    // Back to how things were: the last save of this game (made or loaded), or the start of the scene if there's
    // none. Everything goes back with it: items, keys, enemies (the Act 4 Hollows asleep again), puzzles.
    // Reloading the scene alone kept what the session remembered from the run that just ended
    static void Retry()
    {
        Time.timeScale = 1f;
        if (SaveSystem.LastSlot >= 0 && SaveSystem.Load(SaveSystem.LastSlot, out string error))
        {
            return;
        }
        GameSession.ClearOnNextLoad();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    static void Load(int buildIndex)
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(buildIndex);
    }

    static void Load(string sceneName)
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void RefreshControlHints()
    {
        controlHintsText.text = string.Join("<space=60>",
            Hint("W/S", "Select"),
            Hint(InventoryUI.GetKeyLabel(confirmAction.action), "Confirm"));
    }

    string Hint(string key, string description)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(hintKeyColor)}>[{key}]</color> {Loc.T(description)}";
    }
}
