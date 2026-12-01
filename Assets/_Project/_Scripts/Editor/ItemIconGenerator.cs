using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Renders an inventory icon for every ItemData from its 3D model (Inspect Model, or World Prefab), so icons
// always match the low poly objects in the world. Each icon has the item's grid proportions (a 2x1 item gets
// a 2:1 picture), a transparent background and moody key/rim lighting.
//   Tools > Amidst Doubts > Items > Generate Missing Item Icons   (only items without a real icon)
//   Tools > Amidst Doubts > Items > Regenerate All Item Icons
//   Right click an ItemData > Amidst Doubts > Generate Item Icon
public static class ItemIconGenerator
{
    const string IconsFolder = "Assets/_Project/Textures/ItemIcons";
    const int PixelsPerCell = 256;
    const float Pitch = 28f;
    const float Padding = 1.12f;

    static readonly Color KeyColor = new Color(1f, 0.92f, 0.82f);
    static readonly Color RimColor = new Color(0.55f, 0.65f, 0.85f);
    static readonly Color Ambient = new Color(0.22f, 0.21f, 0.23f);

    [MenuItem("Tools/Amidst Doubts/Items/Generate Missing Item Icons")]
    static void GenerateMissing() => Generate(AllItems(), overwrite: false);

    [MenuItem("Tools/Amidst Doubts/Items/Regenerate All Item Icons")]
    static void GenerateAll() => Generate(AllItems(), overwrite: true);

    [MenuItem("Assets/Amidst Doubts/Generate Item Icon")]
    static void GenerateSelected() => Generate(Selection.objects.OfType<ItemData>(), overwrite: true);

    [MenuItem("Assets/Amidst Doubts/Generate Item Icon", true)]
    static bool GenerateSelectedValidate() => Selection.objects.OfType<ItemData>().Any();

    // Used by other tools after they change an item's model
    public static void GenerateIcons(params ItemData[] items) => Generate(items.Where(item => item != null), overwrite: true);

    // Fixed camera yaw (degrees) per item, for items whose best side must face the camera (e.g. a label)
    static readonly Dictionary<ItemData, float> fixedYaw = new Dictionary<ItemData, float>();

    public static void SetFixedYaw(ItemData item, float yaw)
    {
        if (item != null) fixedYaw[item] = yaw;
    }

    // Extra zoom per item (1 = fit the whole model), for models whose edges are mostly empty
    static readonly Dictionary<ItemData, float> zoom = new Dictionary<ItemData, float>();

    public static void SetZoom(ItemData item, float factor)
    {
        if (item != null) zoom[item] = Mathf.Max(0.1f, factor);
    }

    static IEnumerable<ItemData> AllItems()
    {
        return AssetDatabase.FindAssets("t:ItemData")
            .Select(guid => AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(item => item != null);
    }

    // No icon, a tiny placeholder (e.g. a white 1x1) or one made by this tool: safe to replace
    static bool NeedsIcon(ItemData item)
    {
        Sprite icon = item.Icon;
        if (icon == null || icon.texture == null)
        {
            return true;
        }
        return icon.texture.width <= 8 && icon.texture.height <= 8;
    }

    static void Generate(IEnumerable<ItemData> items, bool overwrite)
    {
        Directory.CreateDirectory(IconsFolder);
        int made = 0;
        foreach (ItemData item in items.ToList())
        {
            if (!overwrite && !NeedsIcon(item))
            {
                continue;
            }
            GameObject model = item.InspectModel != null ? item.InspectModel : item.WorldPrefab;
            if (model == null)
            {
                Debug.LogWarning($"[Icons] {item.name}: no Inspect Model or World Prefab to render, skipped.", item);
                continue;
            }

            Texture2D picture = Render(model, item.Width, item.Height, fixedYaw.TryGetValue(item, out float yaw) ? yaw : (float?)null,
                zoom.TryGetValue(item, out float factor) ? factor : 1f);
            if (picture == null)
            {
                Debug.LogWarning($"[Icons] {item.name}: the model has no renderers, skipped.", item);
                continue;
            }
            string path = $"{IconsFolder}/Icon_{item.name}.png";
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.DestroyImmediate(picture);

            Sprite sprite = ImportSprite(path);
            SerializedObject so = new SerializedObject(item);
            so.FindProperty("icon").objectReferenceValue = sprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(item);
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Icons] {made} item icon(s) generated in {IconsFolder}.");
    }

    static Texture2D Render(GameObject prefab, int cellsX, int cellsY, float? fixedYawDegrees = null, float zoomFactor = 1f)
    {
        int width = PixelsPerCell * Mathf.Max(1, cellsX);
        int height = PixelsPerCell * Mathf.Max(1, cellsY);
        PreviewRenderUtility preview = new PreviewRenderUtility();
        try
        {
            GameObject instance = preview.InstantiatePrefabInScene(prefab);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0)
            {
                return null;
            }
            Vector3[] points = renderers.SelectMany(Corners).ToArray();
            Vector3 center = renderers.Aggregate(renderers[0].bounds, (b, r) => { b.Encapsulate(r.bounds); return b; }).center;

            // Picks the yaw that fills the icon best (long items end up lying along the long side),
            // with a small preference for 3/4 views
            float aspect = width / (float)height;
            Quaternion best = Quaternion.Euler(Pitch, -35f, 0f);
            float bestScore = float.MinValue;
            Vector2 bestSize = Vector2.one;
            Vector2 bestOffset = Vector2.zero;
            for (int yaw = 0; yaw < 360; yaw += 15)
            {
                if (fixedYawDegrees.HasValue && yaw > 0)
                {
                    break;
                }
                Quaternion rotation = Quaternion.Euler(Pitch, fixedYawDegrees ?? yaw, 0f);
                Project(points, center, rotation, out Vector2 size, out Vector2 offset);
                float fill = Mathf.Min(aspect / Mathf.Max(size.x, 0.0001f), 1f / Mathf.Max(size.y, 0.0001f));
                float score = fill * (1f + 0.15f * Mathf.Abs(Mathf.Sin(2f * yaw * Mathf.Deg2Rad)));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = rotation;
                    bestSize = size;
                    bestOffset = offset;
                }
            }

            Camera camera = preview.camera;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(bestSize.y * 0.5f, bestSize.x * 0.5f / aspect) * Padding / zoomFactor;
            float depth = points.Max(p => (p - center).magnitude) * 2f + 1f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = depth * 2f;
            camera.transform.rotation = best;
            camera.transform.position = center + best * new Vector3(bestOffset.x, bestOffset.y, -depth);
            camera.clearFlags = CameraClearFlags.SolidColor;

            // Warm key light from the upper left, cold rim from behind
            preview.lights[0].intensity = 1.3f;
            preview.lights[0].color = KeyColor;
            preview.lights[0].transform.rotation = best * Quaternion.Euler(30f, -40f, 0f);
            preview.lights[1].intensity = 0.9f;
            preview.lights[1].color = RimColor;
            preview.lights[1].transform.rotation = best * Quaternion.Euler(-20f, 160f, 0f);
            preview.ambientColor = Ambient;

            // Rendered over black and over white: the difference gives the alpha, whatever the pipeline does with it
            Texture2D onBlack = Shot(preview, width, height, Color.black);
            Texture2D onWhite = Shot(preview, width, height, Color.white);
            Texture2D result = Matte(onBlack, onWhite);
            Object.DestroyImmediate(onBlack);
            Object.DestroyImmediate(onWhite);
            return result;
        }
        finally
        {
            preview.Cleanup();
        }
    }

    static Texture2D Shot(PreviewRenderUtility preview, int width, int height, Color background)
    {
        preview.BeginStaticPreview(new Rect(0, 0, width, height));
        preview.camera.backgroundColor = background;
        preview.Render(true);
        Texture2D texture = preview.EndStaticPreview();
        // Copies into a readable RGBA texture of the expected size
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(texture, rt);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        Texture2D copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        copy.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(texture);
        return copy;
    }

    static Texture2D Matte(Texture2D onBlack, Texture2D onWhite)
    {
        Color[] black = onBlack.GetPixels();
        Color[] white = onWhite.GetPixels();
        Color[] result = new Color[black.Length];
        for (int i = 0; i < black.Length; i++)
        {
            Color b = black[i];
            Color w = white[i];
            float alpha = Mathf.Clamp01(1f - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3f);
            result[i] = alpha > 0.001f
                ? new Color(Mathf.Clamp01(b.r / alpha), Mathf.Clamp01(b.g / alpha), Mathf.Clamp01(b.b / alpha), alpha)
                : Color.clear;
        }
        Texture2D texture = new Texture2D(onBlack.width, onBlack.height, TextureFormat.RGBA32, false);
        texture.SetPixels(result);
        texture.Apply();
        return texture;
    }

    // Size and center (in the view plane) of the points seen from this rotation
    static void Project(Vector3[] points, Vector3 center, Quaternion rotation, out Vector2 size, out Vector2 offset)
    {
        Quaternion inverse = Quaternion.Inverse(rotation);
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 point in points)
        {
            Vector3 local = inverse * (point - center);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
        size = max - min;
        offset = (min + max) * 0.5f;
    }

    // Corners of the renderer's local bounds in world space (tighter than the world AABB for rotated parts)
    // Points used to frame the model: its actual vertices (a sparse plant fills its icon instead of its
    // bounding box), or the box corners for renderers without a readable mesh
    static IEnumerable<Vector3> Corners(Renderer renderer)
    {
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0)
        {
            Transform owner = renderer.transform;
            return filter.sharedMesh.vertices.Select(v => owner.TransformPoint(v));
        }
        return BoxCorners(renderer);
    }

    static IEnumerable<Vector3> BoxCorners(Renderer renderer)
    {
        Bounds b = renderer.localBounds;
        Transform t = renderer.transform;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? b.min.x : b.max.x,
                (i & 2) == 0 ? b.min.y : b.max.y,
                (i & 4) == 0 ? b.min.z : b.max.z);
            yield return t.TransformPoint(corner);
        }
    }

    static Sprite ImportSprite(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
