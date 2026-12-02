using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// URP Lit materials of the house, made from the textures in Textures/House (see its CREDITS.md). Created on demand
// in Materials/House and reused. Each texture covers a known size in meters, so with the ProBuilder UVs
// (1 UV per meter) every surface shows it at real scale
public static class HouseMaterials
{
    const string TexturesFolder = "Assets/_Project/Textures/House";
    const string MaterialsFolder = "Assets/_Project/Materials/House";

    // Material name: base color ("Folder/Prefix" → Folder/Prefix_BaseColor.jpg), meters covered by the texture
    // (width, height), and where its normal and smoothness come from ("Folder/Prefix" → _Normal / _MetallicSmoothness;
    // null = same as the base color)
    static readonly Dictionary<string, (string color, Vector2 meters, string maps)> Sets = new()
    {
        { "WoodFloorWorn", ("WoodFloor041/WoodFloor041", new Vector2(2f, 2f), null) },
        { "WoodParquet", ("WoodFloor070/WoodFloor070", new Vector2(1.5f, 1.5f), null) },
        { "MarbleChecker", ("Tiles074/Tiles074", new Vector2(1.2f, 1.2f), null) },
        { "KitchenChecker", ("Tiles012/Tiles012", new Vector2(1.6f, 1.6f), null) },
        { "BathTiles", ("Tiles016/Tiles016", new Vector2(1f, 1f), null) },
        { "PlasterPeeling", ("PaintedPlaster016/PaintedPlaster016", new Vector2(2f, 2f), null) },
        { "PlasterStained", ("PaintedPlaster017/PaintedPlaster017", new Vector2(2f, 1f), null) },
        { "BrickPlaster", ("red_brick_plaster_patch_02/red_brick_plaster_patch_02", new Vector2(1.2f, 1.2f), null) },
        // Wallpapers: ShareTextures "Wallpaper 6" (aged damask) in 6 ground colors, sharing its relief and sheen
        { "VictorianTeal", ("Victorian/VictorianTeal", new Vector2(0.6f, 0.6f), "Victorian/Victorian") },
        { "VictorianGreen", ("Victorian/VictorianGreen", new Vector2(0.6f, 0.6f), "Victorian/Victorian") },
        { "VictorianWine", ("Victorian/VictorianWine", new Vector2(0.6f, 0.6f), "Victorian/Victorian") },
        { "VictorianMustard", ("Victorian/VictorianMustard", new Vector2(0.6f, 0.6f), "Victorian/Victorian") },
        { "VictorianDusty", ("Victorian/VictorianDusty", new Vector2(0.6f, 0.6f), "Victorian/Victorian") },
        { "VictorianRose", ("Victorian/VictorianRose", new Vector2(0.6f, 0.6f), "Victorian/Victorian") },
        // William Morris style pattern (one repeat cut from a photo, 1.52 : 1), plain paper relief
        { "Morris", ("Morris/Morris", new Vector2(0.76f, 0.5f), "Wallpaper001A/Wallpaper001A") },
        // Baseboards and door casings
        { "Trim", ("PaintedWood008C/PaintedWood008C", new Vector2(1f, 1f), null) },
        { "Wainscot", ("dark_paneled_wood/dark_paneled_wood", new Vector2(1.5f, 1.5f), null) },
        // Door leaves: the whole texture (2 x 5 panels) on one leaf. Prefab leaves are cubes with 0-1 UVs per face;
        // the house's own ProBuilder leaves have UVs in meters, so their size goes here
        { "DoorLeaf", ("wooden_panels/wooden_panels", new Vector2(1f, 1f), null) },
        { "DoorLeafBlock", ("wooden_panels/wooden_panels", new Vector2(1.2f, 2.2f), null) },
    };

    static readonly Dictionary<string, Material> cache = new();

    public static Material Get(string name)
    {
        if (cache.TryGetValue(name, out Material cached) && cached != null)
        {
            return cached;
        }
        if (!Sets.TryGetValue(name, out var entry))
        {
            Debug.LogError($"HouseMaterials: no material named '{name}'");
            return null;
        }

        string path = $"{MaterialsFolder}/M_House_{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            EnsureFolder();
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        Setup(material, entry.color, entry.meters, entry.maps ?? entry.color);
        cache[name] = material;
        return material;
    }

    // Plain metal without textures (placeholder until real models): M_House_Metal_<name>
    public static Material GetMetal(string name, Color color, float smoothness)
    {
        string key = "Metal_" + name;
        if (cache.TryGetValue(key, out Material cached) && cached != null)
        {
            return cached;
        }
        string path = $"{MaterialsFolder}/M_House_{key}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            EnsureFolder();
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", 1f);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        cache[key] = material;
        return material;
    }

    // Glowing material for lamp bulbs and shades (the light itself is a separate Light): M_House_Glow_<name>
    public static Material GetGlow(string name, Color color, float intensity)
    {
        string key = "Glow_" + name;
        if (cache.TryGetValue(key, out Material cached) && cached != null)
        {
            return cached;
        }
        string path = $"{MaterialsFolder}/M_House_{key}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            EnsureFolder();
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.SetColor("_EmissionColor", color * intensity);
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(material);
        cache[key] = material;
        return material;
    }

    // Called by the House builder before building, so materials pick up texture changes
    public static void ClearCache()
    {
        cache.Clear();
    }

    static void Setup(Material material, string color, Vector2 meters, string maps)
    {
        SetupLit(material, $"{TexturesFolder}/{color}", $"{TexturesFolder}/{maps}", new Vector2(1f / meters.x, 1f / meters.y));
    }

    // URP Lit from a texture set on disk: <colorPrefix>_BaseColor.jpg (or .png with alpha: cut out where the alpha
    // is low, or see-through when transparent), <mapsPrefix>_Normal.jpg and <mapsPrefix>_MetallicSmoothness.png
    // (metal in R, smoothness in A). Missing maps are skipped
    public static void SetupLit(Material material, string colorPrefix, string mapsPrefix, Vector2 tiling, bool transparent = false)
    {
        string basePath = $"{colorPrefix}_BaseColor.jpg";
        bool hasAlpha = false;
        if (AssetImporter.GetAtPath(basePath) == null && AssetImporter.GetAtPath($"{colorPrefix}_BaseColor.png") != null)
        {
            basePath = $"{colorPrefix}_BaseColor.png";
            hasAlpha = true;
        }
        Texture2D baseMap = LoadTexture(basePath, TextureImporterType.Default, true);
        if (hasAlpha)
        {
            if (transparent)
            {
                MakeTransparent(material);
            }
            else
            {
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", 0.5f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
        }
        Texture2D normal = LoadTexture($"{mapsPrefix}_Normal.jpg", TextureImporterType.NormalMap, false);
        Texture2D smoothness = LoadTexture($"{mapsPrefix}_MetallicSmoothness.png", TextureImporterType.Default, false);

        material.SetTexture("_BaseMap", baseMap);
        material.SetColor("_BaseColor", Color.white);
        if (normal != null)
        {
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
        }
        if (smoothness != null)
        {
            material.SetTexture("_MetallicGlossMap", smoothness);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.SetFloat("_Smoothness", 1f);
            material.SetFloat("_Metallic", 0f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        // House surfaces: one texture repeat every "meters" (their UVs are in meters). Models: tiling 1
        material.SetTextureScale("_BaseMap", tiling);
        material.mainTextureScale = tiling;
        EditorUtility.SetDirty(material);
    }

    // URP Lit see-through (glass): alpha-blended, no depth writes
    public static void MakeTransparent(Material material)
    {
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    static Texture2D LoadTexture(string path, TextureImporterType type, bool sRGB)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning($"HouseMaterials: texture not found at {path}");
            return null;
        }
        if (importer.textureType != type || importer.sRGBTexture != sRGB || importer.maxTextureSize != 1024)
        {
            importer.textureType = type;
            importer.sRGBTexture = sRGB;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Materials"))
        {
            AssetDatabase.CreateFolder("Assets/_Project", "Materials");
        }
        if (!AssetDatabase.IsValidFolder(MaterialsFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project/Materials", "House");
        }
    }
}
