using UnityEngine;
using UnityEngine.UI;

// Heart monitor line drawn as a UI mesh (no sprites). Works like a real sweep monitor: the newest sample is
// written at a head that moves left to right and wraps, older samples fade, and a short gap is kept
// ahead of the head where the old line is "erased".
[RequireComponent(typeof(CanvasRenderer))]
public class ECGTrace : MaskableGraphic
{
    [SerializeField, Min(8)] int samples = 200;
    [SerializeField] float thickness = 3f;
    [SerializeField] float glowThickness = 12f;
    [SerializeField, Range(0f, 1f)] float glowAlpha = 0.18f;
    [Tooltip("Part of the width left blank ahead of the head")]
    [SerializeField, Range(0f, 0.5f)] float gap = 0.06f;
    [Tooltip("How much the oldest visible samples fade (0 = no fade)")]
    [SerializeField, Range(0f, 1f)] float fade = 0.85f;
    [Tooltip("Sample values mapped to the bottom and top of the rect")]
    [SerializeField] Vector2 valueRange = new Vector2(-0.45f, 1.15f);

    float[] values;
    int head;

    public int Samples => samples;

    protected override void Awake()
    {
        base.Awake();
        // The monitor may already have pushed samples (its OnEnable can run before this Awake)
        if (values == null || values.Length != samples)
        {
            values = new float[samples];
        }
    }

    // Writes the next sample at the head and moves the head forward
    public void Push(float value)
    {
        if (values == null || values.Length != samples)
        {
            values = new float[samples];
            head = 0;
        }
        values[head] = value;
        head = (head + 1) % samples;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (values == null || values.Length < 2)
        {
            return;
        }
        Rect rect = rectTransform.rect;
        DrawPass(vh, rect, glowThickness, glowAlpha);
        DrawPass(vh, rect, thickness, 1f);

        // Bright dot on the newest sample
        int newest = (head - 1 + samples) % samples;
        Vector2 p = Point(rect, newest);
        float r = thickness * 1.6f;
        AddQuad(vh, p + new Vector2(-r, -r), p + new Vector2(-r, r), p + new Vector2(r, r), p + new Vector2(r, -r), Tint(1f));
    }

    void DrawPass(VertexHelper vh, Rect rect, float width, float alpha)
    {
        int visible = Mathf.FloorToInt(samples * (1f - gap));
        for (int i = 0; i < samples - 1; i++)
        {
            // The jump from the newest sample back to the oldest one is not a real segment
            if (i + 1 == head)
            {
                continue;
            }
            // Age 0 = newest; the oldest part is the gap in front of the head
            int age = (head - 1 - i + samples) % samples;
            if (age >= visible)
            {
                continue;
            }
            float a = alpha * (1f - fade * age / (float)visible);
            Vector2 p0 = Point(rect, i);
            Vector2 p1 = Point(rect, i + 1);
            Vector2 dir = p1 - p0;
            if (dir.sqrMagnitude < 0.0001f)
            {
                continue;
            }
            Vector2 n = new Vector2(-dir.y, dir.x).normalized * (width * 0.5f);
            // Slight overlap along the segment hides cracks at sharp corners
            Vector2 t = dir.normalized * (width * 0.25f);
            AddQuad(vh, p0 - n - t, p0 + n - t, p1 + n + t, p1 - n + t, Tint(a));
        }
    }

    Vector2 Point(Rect rect, int index)
    {
        float x = rect.xMin + rect.width * index / (samples - 1f);
        float y = rect.yMin + rect.height * Mathf.InverseLerp(valueRange.x, valueRange.y, values[index]);
        return new Vector2(x, y);
    }

    Color32 Tint(float alpha)
    {
        Color c = color;
        c.a *= alpha;
        return c;
    }

    static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
    {
        int start = vh.currentVertCount;
        vh.AddVert(a, color, Vector2.zero);
        vh.AddVert(b, color, Vector2.zero);
        vh.AddVert(c, color, Vector2.zero);
        vh.AddVert(d, color, Vector2.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start + 2, start + 3, start);
    }
}
