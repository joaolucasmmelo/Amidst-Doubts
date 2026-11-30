using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Survival horror style condition screen shown inside the inventory: a heart monitor whose color, rhythm and
// label follow the player's lives (green "Fine" when full, yellow "Caution" in between, red "Danger" on the last one).
// Everything is generated at runtime (trace mesh, grid and scanline textures), so there are no sprites to maintain.
public class HealthMonitor : MonoBehaviour
{
    enum Condition { Fine, Caution, Danger }

    [Header("References")]
    [SerializeField] ECGTrace trace;
    [SerializeField] TextMeshProUGUI statusText;
    [SerializeField] TextMeshProUGUI labelText;
    [SerializeField] RawImage grid;
    [SerializeField] RawImage scanlines;
    // Hidden in the puzzle layout, which has no room for it, and while any of these screens is open (item inspection)
    [SerializeField] CanvasGroup group;
    [SerializeField] GameObject[] hideWhileActive;

    [Header("Colors")]
    [SerializeField] Color fineColor = new Color(0.35f, 1f, 0.45f, 1f);
    [SerializeField] Color cautionColor = new Color(1f, 0.8f, 0.2f, 1f);
    [SerializeField] Color dangerColor = new Color(1f, 0.22f, 0.15f, 1f);

    [Header("Rhythm (beats per minute)")]
    [SerializeField] float fineBpm = 62f;
    [SerializeField] float cautionBpm = 90f;
    [SerializeField] float dangerBpm = 120f;
    [Tooltip("Seconds the head takes to cross the screen")]
    [SerializeField] float sweepTime = 2.6f;
    [SerializeField] float gridCellSize = 24f;

    PlayerHealth player;
    InventoryUI inventoryUI;
    Texture2D gridTexture;
    Texture2D scanlineTexture;
    Condition condition;
    float beatPhase;
    float beatLength = 1f;
    float beatAmplitude = 1f;
    float sampleTimer;

    void Awake()
    {
        gridTexture = CreateGridTexture();
        scanlineTexture = CreateScanlineTexture();
        if (grid != null)
        {
            grid.texture = gridTexture;
            grid.raycastTarget = false;
        }
        if (scanlines != null)
        {
            scanlines.texture = scanlineTexture;
            scanlines.raycastTarget = false;
        }
    }

    void OnDestroy()
    {
        Destroy(gridTexture);
        Destroy(scanlineTexture);
    }

    // The inventory panel is shown when the inventory opens, so this runs every time it opens
    void OnEnable()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<PlayerHealth>();
        }
        if (inventoryUI == null)
        {
            inventoryUI = GetComponentInParent<InventoryUI>(true);
            if (inventoryUI == null)
            {
                inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
            }
        }
        RefreshCondition();
        // Fills a whole sweep at once so the monitor never opens empty
        for (int i = 0; i < trace.Samples; i++)
        {
            trace.Push(NextSample(sweepTime / trace.Samples));
        }
    }

    void Update()
    {
        if (group != null)
        {
            group.alpha = IsCovered() ? 0f : 1f;
        }
        RefreshCondition();

        // The inventory freezes time, so the monitor runs on real time
        float step = sweepTime / trace.Samples;
        sampleTimer += Time.unscaledDeltaTime;
        int guard = trace.Samples;
        while (sampleTimer >= step && guard-- > 0)
        {
            sampleTimer -= step;
            trace.Push(NextSample(step));
        }

        if (grid != null)
        {
            Rect r = grid.rectTransform.rect;
            grid.uvRect = new Rect(0f, 0f, r.width / gridCellSize, r.height / gridCellSize);
        }
        if (scanlines != null)
        {
            Rect r = scanlines.rectTransform.rect;
            // Slow roll of the scanlines, like an old CRT
            scanlines.uvRect = new Rect(0f, -Time.unscaledTime * 0.6f, 1f, r.height / 4f);
        }
    }

    bool IsCovered()
    {
        if (inventoryUI != null && inventoryUI.InPuzzleMode)
        {
            return true;
        }
        if (hideWhileActive != null)
        {
            foreach (GameObject screen in hideWhileActive)
            {
                if (screen != null && screen.activeInHierarchy)
                {
                    return true;
                }
            }
        }
        return false;
    }

    void RefreshCondition()
    {
        Condition next = Condition.Fine;
        if (player != null)
        {
            if (player.Lives <= 1)
            {
                next = Condition.Danger;
            }
            else if (player.Lives < player.MaxLives)
            {
                next = Condition.Caution;
            }
        }
        condition = next;

        Color color = ConditionColor();
        trace.color = color;
        if (statusText != null)
        {
            statusText.text = condition.ToString();
            statusText.color = color;
        }
        if (labelText != null)
        {
            labelText.color = new Color(color.r, color.g, color.b, 0.55f);
        }
        if (grid != null)
        {
            grid.color = new Color(color.r, color.g, color.b, 0.12f);
        }
    }

    Color ConditionColor()
    {
        switch (condition)
        {
            case Condition.Danger: return dangerColor;
            case Condition.Caution: return cautionColor;
            default: return fineColor;
        }
    }

    float Bpm()
    {
        switch (condition)
        {
            case Condition.Danger: return dangerBpm;
            case Condition.Caution: return cautionBpm;
            default: return fineBpm;
        }
    }

    // Advances the heartbeat by dt seconds and returns the line height at that moment
    float NextSample(float dt)
    {
        beatPhase += dt / beatLength;
        if (beatPhase >= 1f)
        {
            beatPhase -= 1f;
            // Each beat gets its own length/strength; the worse the condition, the more irregular
            float irregularity = condition == Condition.Danger ? 0.25f : condition == Condition.Caution ? 0.1f : 0.03f;
            beatLength = 60f / Bpm() * (1f + Random.Range(-irregularity, irregularity));
            beatAmplitude = 1f + Random.Range(-irregularity, irregularity) * 1.5f;
        }
        float noise = condition == Condition.Danger ? 0.04f : 0.015f;
        return Wave(beatPhase) * beatAmplitude + Random.Range(-noise, noise);
    }

    // One P-QRS-T complex over a beat (phase 0-1)
    static float Wave(float t)
    {
        return Bump(t, 0.12f, 0.025f, 0.12f)    // P
             + Bump(t, 0.215f, 0.008f, -0.12f)  // Q
             + Bump(t, 0.235f, 0.009f, 1f)      // R
             + Bump(t, 0.255f, 0.009f, -0.3f)   // S
             + Bump(t, 0.42f, 0.04f, 0.22f);    // T
    }

    static float Bump(float t, float center, float width, float height)
    {
        float x = (t - center) / width;
        return height * Mathf.Exp(-0.5f * x * x);
    }

    // One cell: transparent with a bright line on the left and bottom edges (tinted by the RawImage color)
    static Texture2D CreateGridTexture()
    {
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "MonitorGrid",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
        };
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool line = x == 0 || y == 0;
                bool dot = (x % 8 == 0) && (y % 8 == 0);
                byte a = line ? (byte)255 : dot ? (byte)110 : (byte)0;
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    // Alternating dark rows for the CRT look
    static Texture2D CreateScanlineTexture()
    {
        Texture2D tex = new Texture2D(1, 4, TextureFormat.RGBA32, false)
        {
            name = "MonitorScanlines",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Point,
        };
        tex.SetPixels32(new[]
        {
            new Color32(0, 0, 0, 90), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 40),
        });
        tex.Apply();
        return tex;
    }
}
