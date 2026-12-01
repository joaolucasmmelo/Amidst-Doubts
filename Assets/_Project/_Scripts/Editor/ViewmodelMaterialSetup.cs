using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Viewmodel Materials":
// sets the texture import types, builds URP Lit materials for the gloved arms and the pistol
// and makes both FBX use them instead of their embedded materials. Safe to run again.
public static class ViewmodelMaterialSetup
{
    const string TextureFolder = "Assets/_Project/Textures/Player/";
    const string MaterialFolder = "Assets/_Project/Materials/Player";
    const string ArmsFbx = "Assets/_Project/Models/SK_FP_Arms_Pistol.fbx";
    const string PistolFbx = "Assets/_Project/Models/SK_Pistol.fbx";

    [MenuItem("Tools/Amidst Doubts/Setup Viewmodel Materials")]
    static void Setup()
    {
        SetNormalMap("FP_Gloves_Normal");
        SetNormalMap("FP_Sleeves_Normal");
        SetNormalMap("Pistol_Normal");
        SetLinear("Pistol_MetallicSmoothness");
        SetLinear("Pistol_AO");

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project/Materials", "Player");
        }

        Material gloves = BuildMaterial("M_FP_Gloves", "FP_Gloves_Albedo", "FP_Gloves_Normal", smoothness: 0.3f);
        Material sleeves = BuildMaterial("M_FP_Sleeves", "FP_Sleeves_Albedo", "FP_Sleeves_Normal", smoothness: 0.15f);
        Material pistol = BuildMaterial("M_Pistol", "Pistol_Albedo", "Pistol_Normal", smoothness: 1f,
            metallicSmoothness: "Pistol_MetallicSmoothness", occlusion: "Pistol_AO");

        Remap(ArmsFbx, new Dictionary<string, Material> { { "FP_Gloves", gloves }, { "FP_Sleeves", sleeves } });
        Remap(PistolFbx, new Dictionary<string, Material> { { "Pistol", pistol } });

        AssetDatabase.SaveAssets();
        Debug.Log("Viewmodel materials set up");
    }

    // ========================================================
    // TEXTURES
    // ========================================================

    static TextureImporter Importer(string name)
    {
        var importer = AssetImporter.GetAtPath(TextureFolder + name + ".png") as TextureImporter;
        if (importer == null)
        {
            Debug.LogError($"Texture not found: {TextureFolder}{name}.png");
        }
        return importer;
    }

    static void SetNormalMap(string name)
    {
        TextureImporter importer = Importer(name);
        if (importer == null || importer.textureType == TextureImporterType.NormalMap) return;
        importer.textureType = TextureImporterType.NormalMap;
        importer.SaveAndReimport();
    }

    // Data maps (metallic, smoothness, AO) are not colors
    static void SetLinear(string name)
    {
        TextureImporter importer = Importer(name);
        if (importer == null || !importer.sRGBTexture) return;
        importer.sRGBTexture = false;
        importer.SaveAndReimport();
    }

    static Texture2D Texture(string name)
    {
        return name == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + name + ".png");
    }

    // ========================================================
    // MATERIALS
    // ========================================================

    // smoothness: plain value, or the multiplier of the map's alpha when a metallic map is used
    static Material BuildMaterial(string name, string albedo, string normal, float smoothness,
        string metallicSmoothness = null, string occlusion = null)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetTexture("_BaseMap", Texture(albedo));
        material.SetColor("_BaseColor", Color.white);

        material.SetTexture("_BumpMap", Texture(normal));
        material.SetFloat("_BumpScale", 1f);
        material.EnableKeyword("_NORMALMAP");

        Texture2D metal = Texture(metallicSmoothness);
        material.SetTexture("_MetallicGlossMap", metal);
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_SmoothnessTextureChannel", 0f);
        SetKeyword(material, "_METALLICSPECGLOSSMAP", metal != null);

        Texture2D ao = Texture(occlusion);
        material.SetTexture("_OcclusionMap", ao);
        material.SetFloat("_OcclusionStrength", 1f);
        SetKeyword(material, "_OCCLUSIONMAP", ao != null);

        EditorUtility.SetDirty(material);
        return material;
    }

    static void SetKeyword(Material material, string keyword, bool on)
    {
        if (on) material.EnableKeyword(keyword);
        else material.DisableKeyword(keyword);
    }

    // ========================================================
    // FBX
    // ========================================================

    // Points the FBX's embedded materials (by their Blender names) to the project materials
    static void Remap(string fbxPath, Dictionary<string, Material> materials)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError($"FBX not found: {fbxPath}");
            return;
        }

        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (KeyValuePair<string, Material> pair in materials)
        {
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
        }
        importer.SaveAndReimport();

        string[] embedded = AssetDatabase.LoadAllAssetRepresentationsAtPath(fbxPath)
            .OfType<Material>().Select(m => m.name).ToArray();
        string[] unknown = embedded.Where(n => !materials.ContainsKey(n)).ToArray();
        if (unknown.Length > 0)
        {
            Debug.LogWarning($"{Path.GetFileName(fbxPath)} has materials with no remap: {string.Join(", ", unknown)}");
        }
    }
}
