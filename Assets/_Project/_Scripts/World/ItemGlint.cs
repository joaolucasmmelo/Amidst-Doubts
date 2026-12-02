using UnityEngine;
using UnityEngine.SceneManagement;

// Sparkle that flashes on items lying in the world so they stand out from the scenery (RE style): every few
// seconds a small star grows, turns and fades above the item, always facing the camera. Walls hide it.
// Added by itself to every item in a scene when it loads; picked up items take it with them
public class ItemGlint : MonoBehaviour
{
    const int TextureSize = 64;

    [Tooltip("Size of the star at its brightest, in meters")]
    [SerializeField] float size = 0.28f;
    [Tooltip("Seconds between flashes (a random value in this range each time)")]
    [SerializeField] Vector2 interval = new Vector2(2.2f, 3.6f);
    [Tooltip("Seconds a flash lasts")]
    [SerializeField] float duration = 0.55f;
    [SerializeField] Color color = new Color(1f, 0.95f, 0.8f, 1f);

    static Sprite starSprite;

    SpriteRenderer star;
    Renderer[] itemRenderers;
    float nextFlash;
    float flashStart = -1f;

    // ========================================================
    // SETUP (every item in every loaded scene)
    // ========================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AddToItems();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        AddToItems();
    }

    // Includes inactive items (keys hidden in a drawer shine once they show up)
    static void AddToItems()
    {
        foreach (TestItem item in FindObjectsByType<TestItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (item.GetComponent<ItemGlint>() == null)
            {
                item.gameObject.AddComponent<ItemGlint>();
            }
        }
    }

    // ========================================================
    // FLASH
    // ========================================================

    void Start()
    {
        itemRenderers = GetComponentsInChildren<Renderer>();
        GameObject glint = new GameObject($"{name} Glint");
        star = glint.AddComponent<SpriteRenderer>();
        star.sprite = StarSprite();
        star.color = color;
        star.enabled = false;
        // Out of sync with the other items
        nextFlash = Time.time + Random.Range(0f, interval.y);
    }

    void LateUpdate()
    {
        if (star == null)
        {
            return;
        }
        if (flashStart < 0f && Time.time >= nextFlash)
        {
            flashStart = Time.time;
        }
        if (flashStart < 0f)
        {
            return;
        }

        float t = (Time.time - flashStart) / duration;
        if (t >= 1f)
        {
            flashStart = -1f;
            nextFlash = Time.time + Random.Range(interval.x, interval.y);
            star.enabled = false;
            return;
        }

        Camera view = Camera.main;
        if (view == null)
        {
            return;
        }
        // Grows and fades in a single swell, turning a little
        float swell = Mathf.Sin(t * Mathf.PI);
        star.enabled = true;
        star.transform.position = TopOfItem(view);
        star.transform.rotation = view.transform.rotation * Quaternion.Euler(0f, 0f, t * 60f);
        star.transform.localScale = Vector3.one * size * swell;
        Color c = color;
        c.a = color.a * swell;
        star.color = c;
    }

    // Just above the item's visible top, pulled a little toward the camera so it isn't hidden inside the model
    Vector3 TopOfItem(Camera view)
    {
        Vector3 point = transform.position;
        bool found = false;
        Bounds bounds = default;
        foreach (Renderer itemRenderer in itemRenderers)
        {
            if (itemRenderer == null || itemRenderer == star)
            {
                continue;
            }
            if (!found)
            {
                bounds = itemRenderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(itemRenderer.bounds);
            }
        }
        if (found)
        {
            point = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }
        return point + (view.transform.position - point).normalized * 0.08f;
    }

    void OnDisable()
    {
        if (star != null)
        {
            star.enabled = false;
        }
        flashStart = -1f;
    }

    void OnDestroy()
    {
        if (star != null)
        {
            Destroy(star.gameObject);
        }
    }

    // ========================================================
    // STAR TEXTURE (drawn once by code)
    // ========================================================

    // Four thin rays and a soft core, white with alpha
    static Sprite StarSprite()
    {
        if (starSprite != null)
        {
            return starSprite;
        }
        Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        float half = (TextureSize - 1) / 2f;
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float dx = Mathf.Abs(x - half) / half;
                float dy = Mathf.Abs(y - half) / half;
                float rays = Mathf.Max(Ray(dx, dy), Ray(dy, dx));
                float core = Mathf.Exp(-(dx * dx + dy * dy) * 18f);
                float alpha = Mathf.Clamp01(rays + core);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        texture.Apply();
        starSprite = Sprite.Create(texture, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), TextureSize);
        return starSprite;
    }

    // A ray along one axis: bright and thin at the center, fading toward the tip
    static float Ray(float along, float across)
    {
        return Mathf.Exp(-across * across * 900f) * (1f - along) * (1f - along);
    }
}
