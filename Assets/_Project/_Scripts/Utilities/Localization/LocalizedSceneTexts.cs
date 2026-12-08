using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Translates the fixed texts placed in scenes and prefabs (menu titles, option labels, "Condition", "You Died"):
// every text on screen that is a line of the table is set to the current language when a scene loads and
// whenever the language changes. Texts built by scripts translate themselves (Loc.T / Loc.F)
public static class LocalizedSceneTexts
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Loc.Changed -= Refresh;
        Loc.Changed += Refresh;
        Refresh();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Refresh();
    }

    public static void Refresh()
    {
        foreach (TMP_Text text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // Either language in, current language out
            if (Loc.Has(text.text))
            {
                text.text = Loc.T(text.text);
            }
        }
    }
}
