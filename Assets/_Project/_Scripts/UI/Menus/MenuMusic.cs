using UnityEngine;
using UnityEngine.SceneManagement;

// Soundtrack of the main menu (Resources/Music/Soundtrack): loops while a scene with the main menu is open
// (its Options and Controls pages included) and stops as soon as any other scene (the game) loads
public static class MenuMusic
{
    const string ClipPath = "Music/Soundtrack";
    const float Volume = 0.6f;

    static AudioSource source;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Refresh();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Refresh();
    }

    static void Refresh()
    {
        bool inMenu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include) != null;
        if (!inMenu)
        {
            if (source != null) source.Stop();
            return;
        }
        if (source == null)
        {
            AudioClip clip = Resources.Load<AudioClip>(ClipPath);
            if (clip == null)
            {
                return;
            }
            GameObject holder = new GameObject("MenuMusic");
            Object.DontDestroyOnLoad(holder);
            source = holder.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = Volume;
            source.ignoreListenerPause = true;
        }
        if (!source.isPlaying)
        {
            source.Play();
        }
    }
}
