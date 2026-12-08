using UnityEngine;
using UnityEngine.UI;

// Crosshair: four strokes in a cross with an open center. The gap is the real spread of the next shot on screen
// (PlayerShooting.CurrentSpread through the camera's field of view): it opens from the hip, walking and after
// shooting, and closes when aiming. Its center drifts with the shaking aim (PlayerShooting.AimOffset), so it shows
// where the shot will go. Built in code on its own overlay canvas (PlayerShooting adds this)
[RequireComponent(typeof(PlayerShooting))]
public class Crosshair : MonoBehaviour
{
    [Tooltip("Pixels long each stroke is")]
    [SerializeField] float length = 10f;
    [Tooltip("Pixels thick")]
    [SerializeField] float thickness = 2f;
    [Tooltip("Smallest gap in pixels, so the center always stays open")]
    [SerializeField] float minGap = 3f;
    [SerializeField] Color color = new Color(1f, 1f, 1f, 0.85f);
    [Tooltip("How fast the gap follows the spread (higher = snappier)")]
    [SerializeField] float follow = 18f;

    PlayerShooting shooting;
    PlayerGrab grab;
    Canvas canvas;
    readonly RectTransform[] strokes = new RectTransform[4];
    float gap;

    void Awake()
    {
        shooting = GetComponent<PlayerShooting>();
        Build();
    }

    void OnEnable()
    {
        if (canvas != null)
        {
            canvas.gameObject.SetActive(true);
        }
    }

    void OnDisable()
    {
        if (canvas != null)
        {
            canvas.gameObject.SetActive(false);
        }
    }

    void Build()
    {
        var canvasObject = new GameObject("Crosshair Canvas");
        canvasObject.transform.SetParent(transform, false);
        canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        for (int i = 0; i < 4; i++)
        {
            var stroke = new GameObject($"Stroke {i}");
            stroke.transform.SetParent(canvasObject.transform, false);
            Image image = stroke.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            // 0 up, 1 down: vertical strokes; 2 left, 3 right: horizontal
            rect.sizeDelta = i < 2 ? new Vector2(thickness, length) : new Vector2(length, thickness);
            strokes[i] = rect;
        }
    }

    void LateUpdate()
    {
        if (grab == null)
        {
            grab = GetComponentInParent<PlayerGrab>();
        }
        // Hidden in menus and while held by an enemy
        bool visible = Time.timeScale > 0f && (grab == null || !grab.IsGrabbed);
        canvas.enabled = visible;
        if (!visible)
        {
            return;
        }

        float goal = Mathf.Max(minGap, SpreadInPixels());
        gap = Mathf.Lerp(gap, goal, 1f - Mathf.Exp(-follow * Time.deltaTime));
        float offset = gap + length * 0.5f;
        Vector2 center = new Vector2(AngleInPixels(shooting.AimOffset.x), AngleInPixels(shooting.AimOffset.y));
        strokes[0].anchoredPosition = center + new Vector2(0f, offset);
        strokes[1].anchoredPosition = center + new Vector2(0f, -offset);
        strokes[2].anchoredPosition = center + new Vector2(-offset, 0f);
        strokes[3].anchoredPosition = center + new Vector2(offset, 0f);
    }

    // An angle off the view's center, in canvas pixels through the camera's current (zoomed) field of view
    float AngleInPixels(float degrees)
    {
        Camera view = shooting.ViewCamera;
        if (view == null)
        {
            return 0f;
        }
        float halfView = Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        return Mathf.Tan(degrees * Mathf.Deg2Rad) / halfView * (Screen.height * 0.5f) / scale;
    }

    // The spread cone's radius on screen: the same angle seen through the camera's current (zoomed) field of view
    float SpreadInPixels()
    {
        Camera view = shooting.ViewCamera;
        if (view == null)
        {
            return minGap;
        }
        float halfView = Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float spread = Mathf.Tan(shooting.CurrentSpread * Mathf.Deg2Rad);
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        return spread / halfView * (Screen.height * 0.5f) / scale;
    }
}
