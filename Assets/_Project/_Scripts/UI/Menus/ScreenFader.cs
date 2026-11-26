using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Full screen black image used to fade in when a scene opens and to fade out before loading another one
[RequireComponent(typeof(Image))]
public class ScreenFader : MonoBehaviour
{
    [SerializeField] float fadeInDuration = 1.2f;
    [SerializeField] float fadeOutDuration = 0.8f;
    [SerializeField] bool fadeInOnStart = true;

    Image image;
    bool fadingOut;

    public bool IsFading { get; private set; }

    void Awake()
    {
        image = GetComponent<Image>();
        image.raycastTarget = false;
        SetAlpha(fadeInOnStart ? 1f : 0f);
    }

    void Start()
    {
        if (fadeInOnStart)
        {
            StartCoroutine(Fade(1f, 0f, fadeInDuration, null));
        }
    }

    // Fades to black, then loads the scene. Works with the game paused (unscaled time)
    public void FadeOutAndLoad(string sceneName)
    {
        FadeOut(() => SceneManager.LoadScene(sceneName));
    }

    public void FadeOutAndLoad(int buildIndex)
    {
        FadeOut(() => SceneManager.LoadScene(buildIndex));
    }

    public void FadeOut(Action onComplete)
    {
        // A fade out can interrupt the opening fade in, but never another fade out
        if (fadingOut)
        {
            return;
        }
        fadingOut = true;
        StopAllCoroutines();
        StartCoroutine(Fade(image.color.a, 1f, fadeOutDuration, onComplete));
    }

    IEnumerator Fade(float from, float to, float duration, Action onComplete)
    {
        IsFading = true;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            SetAlpha(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration)));
            yield return null;
        }
        SetAlpha(to);
        IsFading = false;
        onComplete?.Invoke();
    }

    void SetAlpha(float alpha)
    {
        Color c = image.color;
        c.a = alpha;
        image.color = c;
    }
}
