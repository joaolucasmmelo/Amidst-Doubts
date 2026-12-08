using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Turns the downloaded models (Models/Props) into game objects:
//   - URP materials for every prop (Materials/Props), textures capped at 1024
//   - SavePoint prefab: table + open diary, pen and inkpot + candles with a flickering light; saving spends 1 Ink
//   - ItemBox prefab: wooden chest whose lid opens while the item box screen is up
//   - Ink item (new ItemData) and the 9mm box as the Pistol Ammo model, both with world pickups and icons
//   - Healing: Green Herb (1 life), Mixed Herbs G+G (3) and G+G+G (all), Serum (all, drunk with an animation)
// The SavePoint and ItemBox prefabs are rebuilt in place, so every scene that uses them gets the new look.
//   Tools > Amidst Doubts > Props > Build Save Room Props
public static class PropsBuilder
{
    const string ModelsFolder = "Assets/_Project/Models/Props";
    const string MaterialsFolder = "Assets/_Project/Materials/Props";
    const string VisualsFolder = "Assets/_Project/Prefabs/Items/Visuals";
    const string WorldItemsFolder = "Assets/_Project/Prefabs/Items/World";
    const string SavePointPath = "Assets/_Project/Prefabs/Level/Props/SavePoint.prefab";
    const string ItemBoxPath = "Assets/_Project/Prefabs/Level/Props/ItemBox.prefab";
    const string PropsFolder = "Assets/_Project/Prefabs/Level/Props";
    const string InkItemPath = "Assets/_Project/_Scripts/ScriptableObjects/Save/Ink.asset";
    const string PistolAmmoPath = "Assets/_Project/_Scripts/ScriptableObjects/Ammo/PistolAmmo.asset";
    const string HealingFolder = "Assets/_Project/_Scripts/ScriptableObjects/Healing";

    const string TableModel = ModelsFolder + "/SaveDesk/Table/Table.fbx";
    const string DiaryModel = ModelsFolder + "/SaveDesk/Diary/DiaryInkPen.fbx";
    const string CandlesModel = ModelsFolder + "/SaveDesk/Candles/Candles.fbx";
    const string ChestModel = ModelsFolder + "/Chest/Chest.obj";
    const string AmmoModel = ModelsFolder + "/Ammo9mm/Ammo9mm.obj";
    const string HerbPotModel = ModelsFolder + "/Healing/Herbs/HerbPot.fbx";
    const string HerbMixModel = ModelsFolder + "/Healing/Herbs/HerbMix.fbx";
    const string SerumModel = ModelsFolder + "/Healing/Serum/FirstAidKit.fbx";

    // Real world sizes (largest side, meters)
    const float TableLength = 1.5f;
    const float DiaryLength = 0.44f;
    const float CandlesHeight = 0.13f;
    const float ChestLength = 0.85f;
    const float AmmoLength = 0.2f;
    // Where the "INK" label is on the inkpot texture (u, v, width, height)
    static readonly Rect InkLabelUV = new Rect(0.66f, 0.30f, 0.20f, 0.20f);
    // Front label of the serum bottle on its atlas (where Serum_Albedo draws "ANALGESIC")
    static readonly Rect SerumLabelUV = new Rect(0.395f, 0.832f, 0.04f, 0.056f);
    // Inkpot turn around the vertical, in degrees (the model faces sideways)
    const float InkpotTurn = -45f;
    const float HerbPotHeight = 0.24f;
    const float HerbMixLength = 0.13f;
    const float SerumHeight = 0.17f;
    // Candle light: soft, it only has to warm the desk
    const float CandleIntensity = 0.45f;
    const float CandleRange = 2.6f;

    // Half heights of the old placeholder cubes: their pivot was in the middle, and the scenes placed them
    // with that in mind, so the new models stand on the same floor
    const float SavePointFloor = -0.4f;
    const float ItemBoxFloor = -0.3f;

    [MenuItem("Tools/Amidst Doubts/Props/Build Save Room Props")]
    public static void BuildAll()
    {
        ConfigureTextures();
        Dictionary<string, Material> m = BuildMaterials();
        AssetDatabase.SaveAssets();

        GameObject inkpot = BuildInkpotVisual(m);
        GameObject ammo = BuildAmmoVisual(m);

        ItemData ink = CreateInkItem();
        GameObject inkPickup = BuildPickup("Item_Ink", inkpot, ink, 1);
        GameObject ammoPickup = BuildPickup("Item_PistolAmmo", ammo, AssetDatabase.LoadAssetAtPath<ItemData>(PistolAmmoPath), 15);

        SetItemModels(ink, inkpot, inkPickup);
        ItemData pistolAmmo = AssetDatabase.LoadAssetAtPath<ItemData>(PistolAmmoPath);
        SetItemModels(pistolAmmo, ammo, ammoPickup);

        BuildSavePoint(m, ink, inkPickup);
        BuildItemBox(m);
        ItemData[] healing = BuildHealing(m);
        ItemData[] keys = BuildKeys(m);

        AssetDatabase.SaveAssets();
        ItemDatabaseBuilder.Refresh();
        // The inkpot's icon shows its "INK" label
        float? labelYaw = LabelYaw(inkpot, InkLabelUV);
        if (labelYaw.HasValue) ItemIconGenerator.SetFixedYaw(ink, labelYaw.Value);
        // The serum's icon shows its front label
        ItemData serumItem = healing.FirstOrDefault(item => item.name == "Serum");
        float? serumYaw = serumItem != null ? LabelYaw(serumItem.InspectModel, SerumLabelUV) : null;
        if (serumYaw.HasValue) ItemIconGenerator.SetFixedYaw(serumItem, serumYaw.Value);
        // The herb's leaves are sparse: a little closer so the plant reads at icon size
        ItemIconGenerator.SetZoom(healing.FirstOrDefault(item => item.name == "GreenHerb"), 1.15f);
        ItemIconGenerator.GenerateIcons(new[] { ink, pistolAmmo }.Concat(healing).Concat(keys).ToArray());
        Debug.Log("[Props] Built: SavePoint (desk + ink to pick up), ItemBox (chest), Ink, Pistol Ammo model, herbs and serum.");
    }

    // ---------------------------------------------------------------- textures and materials

    static void ConfigureTextures()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ModelsFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                continue;
            }
            string file = Path.GetFileNameWithoutExtension(path);
            bool normal = file.Contains("Nrm") || file.Contains("Normal");
            bool linear = file.Contains("MetallicSmoothness") || file.Contains("AO") || file.Contains("Occlu") || file.Contains("Spec");
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal && !linear;
            // The serum shares a 4K atlas with a whole first aid kit, so the bottle needs more pixels
            // (its labels are only ~150 px wide even at 4K)
            importer.maxTextureSize = file.StartsWith("Serum_Albedo") || file.StartsWith("Serum_Metallic") ? 4096
                : file.Contains("Serum") ? 2048 : 1024;
            importer.alphaIsTransparency = file.Contains("HerbPot");
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }
    }

    static Texture2D Tex(string relative)
    {
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ModelsFolder}/{relative}");
        if (texture == null)
        {
            Debug.LogWarning($"[Props] Missing texture {ModelsFolder}/{relative}");
        }
        return texture;
    }

    static Dictionary<string, Material> BuildMaterials()
    {
        EnsureFolder(MaterialsFolder);
        var m = new Dictionary<string, Material>
        {
            ["Table"] = Lit("M_Table", Tex("SaveDesk/Table/Table_BaseColor.png"), Color.white, Tex("SaveDesk/Table/Table_Normal.png"), Tex("SaveDesk/Table/Table_MetallicSmoothness.png"), null, 0f, 0.25f),
            ["Diary"] = Lit("M_Diary", Tex("SaveDesk/Diary/DiaryDiff.png"), Color.white, Tex("SaveDesk/Diary/DiaryNrm.png"), null, Tex("SaveDesk/Diary/DiaryOcclu.png"), 0f, 0.2f),
            ["Inkpot"] = Lit("M_Inkpot", Tex("SaveDesk/Diary/InkpotDiff.png"), Color.white, Tex("SaveDesk/Diary/InkpotNrm.png"), null, Tex("SaveDesk/Diary/InkpotOcclu.png"), 0f, 0.65f),
            ["Pen"] = Lit("M_Pen", Tex("SaveDesk/Diary/PenDiff.png"), Color.white, Tex("SaveDesk/Diary/PenNrm.png"), null, Tex("SaveDesk/Diary/PenOcclu.png"), 0f, 0.4f),
            ["Candles"] = Lit("M_Candles", Tex("SaveDesk/Candles/Candles_Albedo.png"), Color.white, null, null, Tex("SaveDesk/Candles/Candles_AO.png"), 0f, 0.3f,
                Tex("SaveDesk/Candles/Candles_Emissive.png"), new Color(1f, 0.55f, 0.2f) * 1.3f),
            ["Chest"] = Lit("M_Chest", Tex("Chest/Chest_Albedo.png"), Color.white, Tex("Chest/Chest_Normal.png"), Tex("Chest/Chest_MetallicSmoothness.png"), Tex("Chest/Chest_AO.png"), 0f, 0.3f),
            ["AmmoBox"] = Lit("M_AmmoBox", Tex("Ammo9mm/Ammo9mm_tex0.jpg"), Color.white, null, null, null, 0f, 0.3f),
            ["AmmoTray"] = Lit("M_AmmoTray", null, new Color(0.8f, 0.8f, 0.8f), null, null, null, 0f, 0.35f),
            ["AmmoBlack"] = Lit("M_AmmoBlack", null, new Color(0.03f, 0.03f, 0.03f), null, null, null, 0f, 0.3f),
            ["Brass"] = Lit("M_Brass", null, new Color(0.8f, 0.54f, 0.05f), null, null, null, 1f, 0.75f),
            ["Copper"] = Lit("M_Copper", null, new Color(0.8f, 0.3f, 0.15f), null, null, null, 1f, 0.7f),
            // The leaves' texture is olive: a green tint and no shine keep them from looking grey
            ["HerbPot"] = CullBack(Lit("M_HerbPot", Tex("Healing/Herbs/HerbPot_Green.png"), new Color(0.85f, 1f, 0.7f), null, null, null, 0f, 0.08f), 0.325f),
            ["HerbMix"] = Lit("M_HerbMix", Tex("Healing/Herbs/HerbMix_Green.png"), Color.white, null, null, null, 0f, 0.35f),
            // Three herbs: same bowl, a deeper green
            ["HerbMixStrong"] = Lit("M_HerbMixStrong", Tex("Healing/Herbs/HerbMix_Green.png"), new Color(0.6f, 0.85f, 0.55f), null, null, null, 0f, 0.4f),
            // The kit came without its color map: Serum_Albedo is ours (amber glass, labels in the two recesses)
            ["Serum"] = Lit("M_Serum", Tex("Healing/Serum/Serum_Albedo.png"), Color.white, Tex("Healing/Serum/Serum_Normal.png"),
                Tex("Healing/Serum/Serum_MetallicSmoothness.png"), Tex("Healing/Serum/Serum_AO.png"), 0f, 1f),
            // Keys are only partly metallic: fully metallic surfaces show nothing but reflections, and the inspect
            // view has none to show (they came out black). The color comes from the albedo, warmed for brass
            ["BrassKey"] = Lit("M_BrassKey", Tex("Keys/BrassKey/BrassKey_Albedo.png"), new Color(1f, 0.88f, 0.55f), Tex("Keys/BrassKey/BrassKey_Normal.png"),
                null, Tex("Keys/BrassKey/BrassKey_AO.png"), 0.35f, 0.55f),
            // A photo-scanned key with just a color map
            ["IronKey"] = Lit("M_IronKey", Tex("Keys/IronKey/IronKey_Albedo.png"), new Color(0.8f, 0.78f, 0.76f), null, null, null, 0.3f, 0.35f),
            // Its texture cuts the holes of the bow out with transparency
            ["PadlockKey"] = Cutout(Lit("M_PadlockKey", Tex("Keys/PadlockKey/PadlockKey_Albedo.png"), Color.white, Tex("Keys/PadlockKey/PadlockKey_Normal.png"),
                null, Tex("Keys/PadlockKey/PadlockKey_AO.png"), 0.35f, 0.5f), 0.5f),
        };
        return m;
    }

    static Material Lit(string name, Texture2D baseMap, Color color, Texture2D normal, Texture2D metallicSmoothness,
        Texture2D occlusion, float metallic, float smoothness, Texture2D emission = null, Color emissionColor = default)
    {
        string path = $"{MaterialsFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", baseMap);
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);

        material.SetTexture("_BumpMap", normal);
        SetKeyword(material, "_NORMALMAP", normal != null);
        material.SetTexture("_MetallicGlossMap", metallicSmoothness);
        SetKeyword(material, "_METALLICSPECGLOSSMAP", metallicSmoothness != null);
        material.SetTexture("_OcclusionMap", occlusion);
        SetKeyword(material, "_OCCLUSIONMAP", occlusion != null);

        bool emits = emission != null;
        material.SetTexture("_EmissionMap", emission);
        material.SetColor("_EmissionColor", emits ? emissionColor : Color.black);
        SetKeyword(material, "_EMISSION", emits);
        material.globalIlluminationFlags = emits ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        EditorUtility.SetDirty(material);
        return material;
    }

    // Cut out like Cutout, but only front faces drawn: for meshes made double sided (MakeDoubleSided)
    static Material CullBack(Material material, float cutoff)
    {
        Cutout(material, cutoff);
        material.SetFloat("_Cull", 2f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Leaves cut out of the texture's alpha, visible from both sides
    static Material Cutout(Material material, float cutoff)
    {
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", cutoff);
        material.EnableKeyword("_ALPHATEST_ON");
        material.SetFloat("_Cull", 0f);
        material.SetFloat("_DoubleSidedGI", 1f);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        EditorUtility.SetDirty(material);
        return material;
    }

    // Creates the folder (and its parents) in the AssetDatabase if needed
    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
        {
            return;
        }
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    static void SetKeyword(Material material, string keyword, bool on)
    {
        if (on) material.EnableKeyword(keyword);
        else material.DisableKeyword(keyword);
    }

    // Picks the material for a renderer slot from the renderer's name and the imported slot name
    static Material Pick(Dictionary<string, Material> m, string model, string renderer, string slot)
    {
        string r = renderer.ToLowerInvariant();
        string s = (slot ?? string.Empty).ToLowerInvariant();
        switch (model)
        {
            case "table": return m["Table"];
            case "candles": return m["Candles"];
            case "chest": return m["Chest"];
            case "herbpot": return m["HerbPot"];
            case "herbmix": return m["HerbMix"];
            case "herbmixstrong": return m["HerbMixStrong"];
            case "serum": return m["Serum"];
            case "brasskey": return m["BrassKey"];
            case "ironkey": return m["IronKey"];
            case "padlockkey": return m["PadlockKey"];
            case "diary":
                if (r.Contains("ink")) return m["Inkpot"];
                if (r.Contains("pen")) return m["Pen"];
                return m["Diary"];
            case "ammo":
                // Slot names come from the .mtl ("Material.005"); the importer may change the dot
                if (s.EndsWith("005")) return m["Brass"];
                if (s.EndsWith("006")) return m["Copper"];
                if (s.EndsWith("007")) return m["AmmoBlack"];
                if (s.EndsWith("001")) return m["AmmoTray"];
                return m["AmmoBox"];
        }
        return null;
    }

    static void AssignMaterials(GameObject root, Dictionary<string, Material> m, string model)
    {
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = Pick(m, model, renderer.name, slots[i] != null ? slots[i].name : null) ?? slots[i];
            }
            renderer.sharedMaterials = slots;
        }
    }

    // ---------------------------------------------------------------- model helpers

    // A plain copy of the model (not linked to the model asset), so parts can be removed or regrouped
    static GameObject SpawnModel(string path, Transform parent, string name)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null)
        {
            throw new FileNotFoundException($"[Props] Model not found: {path}");
        }
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        instance.name = name;
        if (parent != null)
        {
            instance.transform.SetParent(parent, false);
        }
        return instance;
    }

    // Removes the mesh of every part whose (lowercase) name matches. Only the mesh components go, so a part
    // that is the parent of a kept one doesn't take it along
    static void StripParts(GameObject model, System.Func<string, bool> remove)
    {
        foreach (Renderer part in model.GetComponentsInChildren<Renderer>(true).ToArray())
        {
            if (!remove(part.name.ToLowerInvariant()))
            {
                continue;
            }
            GameObject go = part.gameObject;
            Object.DestroyImmediate(part);
            MeshFilter filter = go.GetComponent<MeshFilter>();
            if (filter != null) Object.DestroyImmediate(filter);
            if (go.transform.childCount == 0 && go != model) Object.DestroyImmediate(go);
        }
    }

    static Bounds WorldBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(go.transform.position, Vector3.zero);
        }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }
        return bounds;
    }

    static float Largest(Vector3 size) => Mathf.Max(size.x, Mathf.Max(size.y, size.z));

    // Uniform scale so the largest side measures 'size'; returns the factor used
    static float FitLargest(GameObject go, float size)
    {
        float largest = Largest(WorldBounds(go).size);
        float factor = largest > 0.0001f ? size / largest : 1f;
        go.transform.localScale *= factor;
        return factor;
    }

    // Turns the object so its long side runs along X (tables, chests and books read better that way)
    static void LongSideAlongX(GameObject go)
    {
        Vector3 size = WorldBounds(go).size;
        if (size.z > size.x * 1.05f)
        {
            go.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * go.transform.rotation;
        }
    }

    // Moves the object so its bottom center sits on 'point'
    static void StandOn(GameObject go, Vector3 point)
    {
        Bounds bounds = WorldBounds(go);
        Vector3 bottom = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        go.transform.position += point - bottom;
    }

    static void FitBoxCollider(GameObject root)
    {
        BoxCollider box = root.GetComponent<BoxCollider>();
        if (box == null) box = root.AddComponent<BoxCollider>();
        Bounds world = WorldBounds(root);
        // The roots are built at the origin without rotation or scale, so world = local here
        box.center = root.transform.InverseTransformPoint(world.center);
        Vector3 scale = root.transform.lossyScale;
        box.size = new Vector3(world.size.x / scale.x, world.size.y / scale.y, world.size.z / scale.z);
    }

    static GameObject SaveNew(GameObject root, string folder)
    {
        EnsureFolder(folder);
        string path = $"{folder}/{root.name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // Same scale the desk uses for the diary set, so the pickup inkpot matches the one on the desk
    static float DiaryScale()
    {
        GameObject probe = SpawnModel(DiaryModel, null, "Probe");
        try
        {
            Transform diary = probe.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.ToLowerInvariant().Contains("diary"));
            Renderer renderer = diary != null ? diary.GetComponent<Renderer>() : null;
            float largest = renderer != null ? Largest(renderer.bounds.size) : Largest(WorldBounds(probe).size);
            return largest > 0.0001f ? DiaryLength / largest : 1f;
        }
        finally { Object.DestroyImmediate(probe); }
    }

    // Camera yaw that looks straight at the faces using the given texture area (a label), or null if none do
    static float? LabelYaw(GameObject visual, Rect uvArea)
    {
        Vector3? facing = LabelFacing(visual, uvArea);
        if (!facing.HasValue)
        {
            Debug.LogWarning($"[Props] Label of {visual.name} not found on the texture: its icon uses the automatic angle.");
            return null;
        }
        // The camera looks against the label's facing
        Vector3 look = -facing.Value;
        return Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
    }

    // Horizontal direction the faces using the given texture area point to (in the object's root space)
    static Vector3? LabelFacing(GameObject visual, Rect uvArea)
    {
        Vector3 sum = Vector3.zero;
        foreach (MeshFilter filter in visual.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null) continue;
            Vector3[] vertices = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.triangles;
            if (uvs.Length != vertices.Length) continue;
            // The prefab asset's root sits at the origin, so its matrices give the pose it is shown in
            Matrix4x4 toRoot = visual.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector2 uv = (uvs[triangles[i]] + uvs[triangles[i + 1]] + uvs[triangles[i + 2]]) / 3f;
                if (!uvArea.Contains(uv)) continue;
                Vector3 a = toRoot.MultiplyPoint3x4(vertices[triangles[i]]);
                Vector3 b = toRoot.MultiplyPoint3x4(vertices[triangles[i + 1]]);
                Vector3 c = toRoot.MultiplyPoint3x4(vertices[triangles[i + 2]]);
                Vector3 face = Vector3.Cross(b - a, c - a);
                // The imported normals say which way is out; the cross product's length weights by area
                if (normals.Length == vertices.Length)
                {
                    Vector3 outward = toRoot.MultiplyVector(normals[triangles[i]] + normals[triangles[i + 1]] + normals[triangles[i + 2]]);
                    if (Vector3.Dot(face, outward) < 0f) face = -face;
                }
                sum += face;
            }
        }
        sum.y = 0f;
        return sum.sqrMagnitude < 1e-12f ? (Vector3?)null : sum.normalized;
    }

    // ---------------------------------------------------------------- item visuals and pickups

    static GameObject BuildInkpotVisual(Dictionary<string, Material> m)
    {
        GameObject root = new GameObject("Inkpot");
        GameObject model = SpawnModel(DiaryModel, root.transform, "Model");
        StripParts(model, name => !name.Contains("ink"));
        // Turned 45° so it faces neither the front of the desk nor the diary straight on
        foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
        {
            part.transform.localRotation = Quaternion.Euler(0f, InkpotTurn, 0f) * part.transform.localRotation;
        }
        AssignMaterials(model, m, "diary");
        model.transform.localScale *= DiaryScale();
        StandOn(model, Vector3.zero);
        return SaveNew(root, VisualsFolder);
    }

    static GameObject BuildAmmoVisual(Dictionary<string, Material> m)
    {
        GameObject root = new GameObject("Ammo9mmBox");
        GameObject model = SpawnModel(AmmoModel, root.transform, "Model");
        AssignMaterials(model, m, "ammo");
        LongSideAlongX(model);
        FitLargest(model, AmmoLength);
        StandOn(model, Vector3.zero);
        return SaveNew(root, VisualsFolder);
    }

    // Visual + collider + TestItem: drop it in a scene to place a pickup (it gets its UniqueId there)
    static GameObject BuildPickup(string name, GameObject visual, ItemData data, int quantity)
    {
        GameObject root = new GameObject(name);
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(visual);
        model.transform.SetParent(root.transform, false);
        FitBoxCollider(root);
        TestItem pickup = root.AddComponent<TestItem>();
        SerializedObject so = new SerializedObject(pickup);
        so.FindProperty("data").objectReferenceValue = data;
        so.FindProperty("quantity").intValue = quantity;
        so.ApplyModifiedPropertiesWithoutUndo();
        return SaveNew(root, WorldItemsFolder);
    }

    static ItemData CreateInkItem()
    {
        ItemData ink = AssetDatabase.LoadAssetAtPath<ItemData>(InkItemPath);
        if (ink == null)
        {
            EnsureFolder(Path.GetDirectoryName(InkItemPath).Replace('\\', '/'));
            ink = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(ink, InkItemPath);
        }
        SerializedObject so = new SerializedObject(ink);
        so.FindProperty("itemType").enumValueIndex = (int)ItemType.Other;
        so.FindProperty("itemName").stringValue = "Ink";
        so.FindProperty("description").stringValue = "A small pot of ink. Enough to write one entry in a diary and record your progress.";
        so.FindProperty("width").intValue = 1;
        so.FindProperty("height").intValue = 1;
        so.FindProperty("stackable").boolValue = true;
        so.FindProperty("maxStack").intValue = 10;
        so.FindProperty("discardable").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ink);
        return ink;
    }

    static void SetItemModels(ItemData item, GameObject inspectModel, GameObject worldPrefab)
    {
        if (item == null)
        {
            return;
        }
        SerializedObject so = new SerializedObject(item);
        so.FindProperty("inspectModel").objectReferenceValue = inspectModel;
        so.FindProperty("worldPrefab").objectReferenceValue = worldPrefab;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(item);
    }

    // ---------------------------------------------------------------- save point and item box
    // Separate pieces, each usable alone on any surface (pivot at the bottom center, front toward +Z):
    //   Desk (table), Candles (with light), SaveDiary (diary + pen: the save interaction), Item_Ink.
    // SavePoint is the ready-made set of all four, kept so the scenes that already use it keep working

    // Removes the placeholder cube look and the old pieces, keeping the root (scenes reference it)
    static void ClearPlaceholder(GameObject root)
    {
        Object.DestroyImmediate(root.GetComponent<MeshRenderer>());
        Object.DestroyImmediate(root.GetComponent<MeshFilter>());
        root.transform.localScale = Vector3.one;
        foreach (string name in new[] { "Model", "PromptPoint", "CandleLight", "InkPickup", "Desk", "Candles", "SaveDiary" })
        {
            Transform child = root.transform.Find(name);
            if (child != null) Object.DestroyImmediate(child.gameObject);
        }
    }

    static GameObject Place(GameObject prefab, Transform parent, string name, Vector3 bottom)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.name = name;
        StandOn(instance, bottom);
        return instance;
    }

    static void BuildSavePoint(Dictionary<string, Material> m, ItemData ink, GameObject inkPickup)
    {
        GameObject deskPrefab = BuildDesk(m);
        GameObject candlesPrefab = BuildCandles(m);
        GameObject diaryPrefab = BuildSaveDiary(m, ink);

        GameObject root = PrefabUtility.LoadPrefabContents(SavePointPath);
        try
        {
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            ClearPlaceholder(root);
            // The interaction now lives on the diary
            Object.DestroyImmediate(root.GetComponent<SavePoint>());
            Object.DestroyImmediate(root.GetComponent<BoxCollider>());

            GameObject desk = Place(deskPrefab, root.transform, "Desk", new Vector3(0f, SavePointFloor, 0f));
            Bounds top = WorldBounds(desk);
            float y = top.max.y;
            Place(diaryPrefab, root.transform, "SaveDiary", new Vector3(top.center.x - top.size.x * 0.04f, y, top.center.z + top.size.z * 0.05f));
            Place(candlesPrefab, root.transform, "Candles", new Vector3(top.center.x + top.size.x * 0.36f, y, top.center.z - top.size.z * 0.18f));
            Place(inkPickup, root.transform, "InkPickup", new Vector3(top.center.x - top.size.x * 0.34f, y, top.center.z + top.size.z * 0.1f));

            PrefabUtility.SaveAsPrefabAsset(root, SavePointPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // Plain table, drawers toward the player (+Z). Put items on it with the End key (Drop To Surface)
    static GameObject BuildDesk(Dictionary<string, Material> m)
    {
        GameObject root = new GameObject("Desk");
        GameObject table = SpawnModel(TableModel, root.transform, "Model");
        AssignMaterials(table, m, "table");
        LongSideAlongX(table);
        table.transform.rotation = Quaternion.Euler(0f, 180f, 0f) * table.transform.rotation;
        FitLargest(table, TableLength);
        StandOn(table, Vector3.zero);
        // Solid up to the tabletop, so the items on it are aimed at first
        FitBoxCollider(root);
        return SaveNew(root, PropsFolder);
    }

    // Two candles with a warm flickering light just above the flames (decoration, no collider)
    static GameObject BuildCandles(Dictionary<string, Material> m)
    {
        GameObject root = new GameObject("Candles");
        GameObject candles = SpawnModel(CandlesModel, root.transform, "Model");
        AssignMaterials(candles, m, "candles");
        Vector3 size = WorldBounds(candles).size;
        candles.transform.localScale *= size.y > 0.0001f ? CandlesHeight / size.y : 1f;
        StandOn(candles, Vector3.zero);
        Bounds bounds = WorldBounds(candles);

        GameObject lightObject = new GameObject("CandleLight");
        lightObject.transform.SetParent(root.transform, false);
        lightObject.transform.position = new Vector3(bounds.center.x, bounds.max.y + 0.05f, bounds.center.z);
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.62f, 0.3f);
        light.range = CandleRange;
        light.intensity = CandleIntensity;
        light.shadows = LightShadows.Soft;
        CandleFlicker flicker = lightObject.AddComponent<CandleFlicker>();
        SerializedObject flickerSo = new SerializedObject(flicker);
        flickerSo.FindProperty("baseIntensity").floatValue = CandleIntensity;
        flickerSo.FindProperty("flicker").floatValue = 0.25f;
        flickerSo.ApplyModifiedPropertiesWithoutUndo();
        return SaveNew(root, PropsFolder);
    }

    // Open diary and pen: interacting with it opens the save screen (spends 1 Ink)
    static GameObject BuildSaveDiary(Dictionary<string, Material> m, ItemData ink)
    {
        GameObject root = new GameObject("SaveDiary");
        GameObject diary = SpawnModel(DiaryModel, root.transform, "Model");
        StripParts(diary, name => name.Contains("ink"));
        AssignMaterials(diary, m, "diary");
        diary.transform.localScale *= DiaryScale();
        // Facing the player: the open pages spread left to right
        diary.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * diary.transform.rotation;
        StandOn(diary, Vector3.zero);

        Bounds bounds = WorldBounds(diary);
        // Pages measured on the book alone: the pen lying beside it would push the left page off the book
        Renderer book = diary.GetComponentsInChildren<Renderer>().OrderByDescending(r => r.bounds.size.sqrMagnitude).First();
        AddPages(root, diary, book, m);
        GameObject prompt = new GameObject("PromptPoint");
        prompt.transform.SetParent(root.transform, false);
        prompt.transform.position = new Vector3(bounds.center.x, bounds.max.y + 0.15f, bounds.center.z);

        // A little taller than the flat book, so it is easy to aim at
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = bounds.center + Vector3.up * 0.02f;
        box.size = bounds.size + new Vector3(0.02f, 0.04f, 0.02f);

        SavePoint savePoint = root.AddComponent<SavePoint>();
        SerializedObject so = new SerializedObject(savePoint);
        so.FindProperty("requiredItem").objectReferenceValue = ink;
        so.FindProperty("promptPoint").objectReferenceValue = prompt.transform;
        so.ApplyModifiedPropertiesWithoutUndo();
        return SaveNew(root, PropsFolder);
    }

    // Where the save screen writes: one anchor per open page, lying on the paper. The reader is on +Z,
    // so the reader's left page is on +X. Also the close-up extras: pen rest in the fold, unlit materials
    static void AddPages(GameObject root, GameObject diary, Renderer book, Dictionary<string, Material> m)
    {
        Bounds bounds = book.bounds;
        // Smaller than half the book: the cover sticks out around the paper and the pages curl near the fold
        // Pulled in from the outer edges, where the paper ends before the canvas would
        var size = new Vector2(bounds.size.x * 0.5f * 0.64f, bounds.size.z * 0.72f);
        float pageOffset = bounds.size.x * 0.235f;
        DiaryPages pages = root.AddComponent<DiaryPages>();
        pages.leftPage = PageAnchor(root, book, "LeftPage", new Vector3(bounds.center.x + pageOffset, 0f, bounds.center.z), size);
        pages.rightPage = PageAnchor(root, book, "RightPage", new Vector3(bounds.center.x - pageOffset, 0f, bounds.center.z), size);
        pages.pageSize = size;

        pages.book = book;
        pages.pen = diary.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r != book);
        pages.penRest = PenRest(root, book, pages.pen, bounds);
        pages.bookViewMaterial = Unlit("M_Diary_View", m["Diary"]);
        pages.penViewMaterial = Unlit("M_Pen_View", m["Pen"]);
    }

    // Top of the book's surface straight below (x, z), or null when the ray misses it
    static float? SurfaceHeight(Renderer book, float x, float z)
    {
        MeshFilter filter = book.GetComponent<MeshFilter>();
        float startY = book.bounds.max.y + 0.05f;
        if (filter != null && DropToSurface.RaycastMesh(filter, new Vector3(x, startY, z), out float distance))
        {
            return startY - distance;
        }
        return null;
    }

    // Anchor on a plane fitted to the page: pages curve (they rise toward the fold), so the plane is tilted
    // like the paper and lifted just enough that no part of the page pokes through the text.
    // Its forward goes into the paper and its up toward the top of the page: a canvas on it faces the reader
    static Transform PageAnchor(GameObject root, Renderer book, string name, Vector3 center, Vector2 size)
    {
        var samples = new List<Vector3>();
        const int n = 7;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                float x = center.x + (i / (n - 1f) - 0.5f) * size.x;
                float z = center.z + (j / (n - 1f) - 0.5f) * size.y;
                float? height = SurfaceHeight(book, x, z);
                if (height.HasValue) samples.Add(new Vector3(x - center.x, height.Value, z - center.z));
            }
        }
        // Least squares plane y = a*x + b*z + c (x, z relative to the page center)
        float a = 0f, b = 0f, c = book.bounds.max.y;
        if (samples.Count >= 3)
        {
            float sxx = 0, sxz = 0, szz = 0, sx = 0, sz = 0, sy = 0, sxy = 0, szy = 0;
            foreach (Vector3 p in samples)
            {
                sxx += p.x * p.x; sxz += p.x * p.z; szz += p.z * p.z;
                sx += p.x; sz += p.z; sy += p.y; sxy += p.x * p.y; szy += p.z * p.y;
            }
            float count = samples.Count;
            float mx = sx / count, mz = sz / count, my = sy / count;
            // Centered sums, then the 2x2 system for the slopes
            float cxx = sxx - count * mx * mx, cxz = sxz - count * mx * mz, czz = szz - count * mz * mz;
            float cxy = sxy - count * mx * my, czy = szy - count * mz * my;
            float det = cxx * czz - cxz * cxz;
            if (Mathf.Abs(det) > 1e-12f)
            {
                a = (cxy * czz - czy * cxz) / det;
                b = (czy * cxx - cxy * cxz) / det;
            }
            c = my - a * mx - b * mz;
        }
        float lift = 0f;
        foreach (Vector3 p in samples)
        {
            lift = Mathf.Max(lift, p.y - (a * p.x + b * p.z + c));
        }
        Vector3 normal = new Vector3(-a, 1f, -b).normalized;
        Vector3 top = Vector3.ProjectOnPlane(Vector3.back, normal).normalized;

        GameObject anchor = new GameObject(name);
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.position = new Vector3(center.x, c + lift + 0.0015f, center.z);
        anchor.transform.rotation = Quaternion.LookRotation(-normal, top);
        Debug.Log($"[Props] {name}: tilted {Vector3.Angle(normal, Vector3.up):0.0}°, lifted {lift * 1000f:0.0} mm over the paper.");
        return anchor.transform;
    }

    // Lays the pen on the right page's outer margin (the reader's right, -X), along the page and slightly
    // turned, resting on the highest paper under it. Stored as an anchor with the pen's pose; the view moves it there
    static Transform PenRest(GameObject root, Renderer book, Renderer pen, Bounds bounds)
    {
        GameObject rest = new GameObject("PenRest");
        rest.transform.SetParent(root.transform, false);
        if (pen == null)
        {
            return rest.transform;
        }
        Transform penTransform = pen.transform;
        Vector3 savedPosition = penTransform.position;
        Quaternion savedRotation = penTransform.rotation;

        // Long axis from the actual geometry (the pen's own axes may not follow its length)
        Vector3[] points = WorldVertices(pen);
        Vector3 mean = Vector3.zero;
        foreach (Vector3 p in points) mean += p;
        mean /= Mathf.Max(1, points.Length);
        Vector3 axis = new Vector3(1f, 0.3f, 0.2f).normalized;
        for (int iteration = 0; iteration < 30; iteration++)
        {
            Vector3 next = Vector3.zero;
            foreach (Vector3 p in points)
            {
                Vector3 d = p - mean;
                next += d * Vector3.Dot(d, axis);
            }
            if (next.sqrMagnitude < 1e-12f) break;
            axis = next.normalized;
        }
        // Along the page, turned a few degrees so it looks put down by hand
        Vector3 along = Quaternion.Euler(0f, 6f, 0f) * Vector3.forward;
        Vector3 target = Vector3.Dot(axis, along) >= 0f ? along : -along;
        penTransform.rotation = Quaternion.FromToRotation(axis, target) * penTransform.rotation;

        // Between the end of the text and the cover's edge
        Bounds penBounds = pen.bounds;
        float halfLength = penBounds.extents.z, halfWidth = Mathf.Max(penBounds.extents.x, 0.006f) * 1.5f;
        float x = bounds.min.x + bounds.size.x * 0.075f;
        float y = float.NegativeInfinity;
        for (int i = 0; i < 5; i++)
        {
            for (int j = 0; j < 9; j++)
            {
                float? height = SurfaceHeight(book, x + (i / 4f - 0.5f) * 2f * halfWidth, bounds.center.z + (j / 8f - 0.5f) * 2f * halfLength);
                if (height.HasValue) y = Mathf.Max(y, height.Value);
            }
        }
        if (float.IsNegativeInfinity(y)) y = bounds.max.y;
        penTransform.position += new Vector3(x, y + 0.001f, bounds.center.z + bounds.size.z * 0.04f) - new Vector3(penBounds.center.x, penBounds.min.y, penBounds.center.z);

        rest.transform.SetPositionAndRotation(penTransform.position, penTransform.rotation);
        penTransform.SetPositionAndRotation(savedPosition, savedRotation);
        return rest.transform;
    }

    // Unlit copy of a material (same texture, slightly warm), for the close-up
    static Material Unlit(string name, Material source)
    {
        string path = $"{MaterialsFolder}/{name}.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
        material.SetColor("_BaseColor", new Color(0.9f, 0.86f, 0.78f));
        EditorUtility.SetDirty(material);
        return material;
    }

    static void BuildItemBox(Dictionary<string, Material> m)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ItemBoxPath);
        try
        {
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            ClearPlaceholder(root);
            Object.DestroyImmediate(root.GetComponent<ChestLid>());

            GameObject chest = SpawnModel(ChestModel, root.transform, "Model");
            AssignMaterials(chest, m, "chest");
            LongSideAlongX(chest);
            FitLargest(chest, ChestLength);
            StandOn(chest, new Vector3(0f, ItemBoxFloor, 0f));

            // Lid and lock flap turn together around the back edge of the lid
            Renderer[] parts = chest.GetComponentsInChildren<Renderer>();
            Renderer lid = parts.FirstOrDefault(r => r.name.ToLowerInvariant().Contains("cover"));
            Renderer flap = parts.FirstOrDefault(r => r.name.ToLowerInvariant().Contains("flap"));
            if (lid != null)
            {
                float front = flap == null || flap.bounds.center.z >= lid.bounds.center.z ? 1f : -1f;
                Vector3[] points = WorldVertices(lid);
                // The hinge is the lowest point of the lid: its back bottom edge
                Vector3 low = points.OrderBy(p => p.y).First();
                GameObject hinge = new GameObject("LidHinge");
                hinge.transform.SetParent(chest.transform, true);
                hinge.transform.position = new Vector3(lid.bounds.center.x, low.y, low.z);
                hinge.transform.rotation = Quaternion.identity;
                lid.transform.SetParent(hinge.transform, true);
                if (flap != null) flap.transform.SetParent(hinge.transform, true);

                // The model comes with the lid ajar: the far end of its bottom rim is raised by some angle.
                // Turning the hinge by that angle shuts it. Rotating about +X lowers +Z
                float ajar = AjarAngle(points, hinge.transform.position, front);
                hinge.transform.localRotation = Quaternion.Euler(ajar * front, 0f, 0f);

                ChestLid chestLid = root.AddComponent<ChestLid>();
                SerializedObject lidSo = new SerializedObject(chestLid);
                lidSo.FindProperty("hinge").objectReferenceValue = hinge.transform;
                lidSo.FindProperty("openAngle").floatValue = -100f * front;
                lidSo.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[Props] Chest lid not found (no part named *Cover*): the lid won't open.");
            }

            FitBoxCollider(root);
            PrefabUtility.SaveAsPrefabAsset(root, ItemBoxPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static Vector3[] WorldVertices(Renderer renderer)
    {
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
        {
            return new[] { renderer.bounds.min, renderer.bounds.max };
        }
        return filter.sharedMesh.vertices.Select(v => renderer.transform.TransformPoint(v)).ToArray();
    }

    // Angle (degrees) the lid's front rim sits above the hinge: among the points farthest toward the front,
    // the lowest angle is the bottom rim (the dome is above it)
    static float AjarAngle(Vector3[] points, Vector3 hinge, float front)
    {
        float reach = points.Max(p => (p.z - hinge.z) * front);
        if (reach <= 0.0001f)
        {
            return 0f;
        }
        float angle = points
            .Where(p => (p.z - hinge.z) * front > reach * 0.85f)
            .Min(p => Mathf.Atan2(p.y - hinge.y, (p.z - hinge.z) * front) * Mathf.Rad2Deg);
        // Small values are modelling noise, big ones mean the guess went wrong: leave the lid as modelled
        return angle > 2f && angle < 60f ? angle : 0f;
    }

    // ---------------------------------------------------------------- healing

    static ItemData[] BuildHealing(Dictionary<string, Material> m)
    {
        GameObject herbVisual = BuildSimpleVisual("GreenHerb", HerbPotModel, "herbpot", m, HerbPotHeight, byHeight: true, doubleSided: true);
        GameObject mixVisual = BuildSimpleVisual("MixedHerbs_GG", HerbMixModel, "herbmix", m, HerbMixLength, byHeight: false);
        GameObject strongVisual = BuildSimpleVisual("MixedHerbs_GGG", HerbMixModel, "herbmixstrong", m, HerbMixLength, byHeight: false);
        // Label toward -Z: facing the camera when held up to drink, and the reader in the world
        GameObject serumVisual = BuildSimpleVisual("Serum", SerumModel, "serum", m, SerumHeight, byHeight: true, keepPart: "bottle", faceLabel: SerumLabelUV);

        ItemData herb = LoadOrCreateItem("GreenHerb");
        ItemData mix = LoadOrCreateItem("MixedHerbs_GG");
        ItemData strong = LoadOrCreateItem("MixedHerbs_GGG");
        ItemData serum = LoadOrCreateItem("Serum");
        ItemEffect heal1 = AssetDatabase.LoadAssetAtPath<ItemEffect>($"{HealingFolder}/HealEffect_1Life.asset");
        ItemEffect heal3 = AssetDatabase.LoadAssetAtPath<ItemEffect>($"{HealingFolder}/HealEffect_3Lives.asset");
        ItemEffect healFull = AssetDatabase.LoadAssetAtPath<ItemEffect>($"{HealingFolder}/HealEffect_Full.asset");

        SetupHealing(herb, "Green Herb", "A medicinal herb. Restores 1 life.\nCombine green herbs to make a stronger mix.", heal1, false, herb, mix);
        SetupHealing(mix, "Mixed Herbs (G+G)", "Two green herbs ground together. Restores 3 lives.\nAdd one more green herb for a full recovery.", heal3, false, herb, strong);
        SetupHealing(strong, "Mixed Herbs (G+G+G)", "Three green herbs ground together. Restores all lives.", healFull, false, null, null);
        SetupHealing(serum, "Serum", "A bitter medicinal syrup in a small bottle. Drinking it restores all lives.", healFull, true, null, null);

        SetItemModels(herb, herbVisual, BuildPickup("Item_GreenHerb", herbVisual, herb, 1));
        SetItemModels(mix, mixVisual, BuildPickup("Item_MixedHerbs_GG", mixVisual, mix, 1));
        SetItemModels(strong, strongVisual, BuildPickup("Item_MixedHerbs_GGG", strongVisual, strong, 1));
        SetItemModels(serum, serumVisual, BuildPickup("Item_Serum", serumVisual, serum, 1));
        return new[] { herb, mix, strong, serum };
    }

    // Flat leaves drawn from both sides with a single face showed black from behind (their normal pointed away
    // from the light). Each mesh gets a copy of its triangles turned the other way, with flipped normals, saved
    // next to the model; the material then culls back faces as usual
    static void MakeDoubleSided(GameObject model, string name)
    {
        int index = 0;
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh source = filter.sharedMesh;
            if (source == null)
            {
                continue;
            }
            string sourcePath = AssetDatabase.GetAssetPath(source);
            string target = $"{Path.GetDirectoryName(sourcePath).Replace('\\', '/')}/{name}_DoubleSided_{index++}.asset";
            Mesh doubled = new Mesh { name = source.name + " (double sided)" };
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector2[] uv = source.uv;
            int n = vertices.Length;
            var allVertices = new Vector3[n * 2];
            var allNormals = new Vector3[n * 2];
            var allUv = new Vector2[n * 2];
            var allTangents = tangents.Length == n ? new Vector4[n * 2] : null;
            for (int i = 0; i < n; i++)
            {
                allVertices[i] = allVertices[i + n] = vertices[i];
                Vector3 normal = normals.Length == n ? normals[i] : Vector3.up;
                allNormals[i] = normal;
                allNormals[i + n] = -normal;
                if (uv.Length == n) allUv[i] = allUv[i + n] = uv[i];
                if (allTangents != null)
                {
                    allTangents[i] = tangents[i];
                    allTangents[i + n] = new Vector4(-tangents[i].x, -tangents[i].y, -tangents[i].z, tangents[i].w);
                }
            }
            doubled.indexFormat = n * 2 > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            doubled.vertices = allVertices;
            doubled.normals = allNormals;
            doubled.uv = allUv;
            if (allTangents != null) doubled.tangents = allTangents;
            doubled.subMeshCount = source.subMeshCount;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                int[] triangles = source.GetTriangles(sub);
                var both = new int[triangles.Length * 2];
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    both[t] = triangles[t];
                    both[t + 1] = triangles[t + 1];
                    both[t + 2] = triangles[t + 2];
                    // Same triangle, other way round, on the flipped copy of the vertices
                    both[triangles.Length + t] = triangles[t] + n;
                    both[triangles.Length + t + 1] = triangles[t + 2] + n;
                    both[triangles.Length + t + 2] = triangles[t + 1] + n;
                }
                doubled.SetTriangles(both, sub);
            }
            doubled.RecalculateBounds();
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(target);
            if (existing != null)
            {
                EditorUtility.CopySerialized(doubled, existing);
                doubled = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(doubled, target);
            }
            filter.sharedMesh = doubled;
        }
    }

    // ---------------------------------------------------------------- keys

    const string KeysFolder = "Assets/_Project/_Scripts/ScriptableObjects/Keys";
    // Real length of a door key
    const float KeyLength = 0.17f;

    static ItemData[] BuildKeys(Dictionary<string, Material> m)
    {
        var built = new List<ItemData>();
        foreach (string name in new[] { "BrassKey", "IronKey", "PadlockKey" })
        {
            ItemData key = AssetDatabase.LoadAssetAtPath<ItemData>($"{KeysFolder}/{name}.asset");
            string extension = name == "IronKey" ? "obj" : "fbx";
            string model = $"{ModelsFolder}/Keys/{name}/{name}.{extension}";
            if (key == null || AssetDatabase.LoadAssetAtPath<GameObject>(model) == null)
            {
                Debug.LogWarning($"[Props] {name}: item or model missing, skipped.");
                continue;
            }
            GameObject visual = BuildSimpleVisual(name, model, name.ToLowerInvariant(), m, KeyLength, byHeight: false, lieFlat: true);
            GameObject pickup = BuildPickup($"Item_{name}", visual, key, 1);
            SetItemModels(key, visual, pickup);
            ReplacePlaceholders(key, visual);
            built.Add(key);
        }
        return built.ToArray();
    }

    // Keys already placed in the open scenes are small grey boxes (test pickups): their box goes and the key
    // model takes its place, on the same spot. Same object, so puzzles pointing at it and its save id still work
    static void ReplacePlaceholders(ItemData key, GameObject visual)
    {
        foreach (TestItem pickup in Object.FindObjectsByType<TestItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            MeshRenderer box3d = pickup.GetComponent<MeshRenderer>();
            if (pickup.data != key || box3d == null || EditorUtility.IsPersistent(pickup))
            {
                continue;
            }
            // Already swapped on an earlier run: the key model follows its prefab, only the collider is refitted
            Transform swapped = pickup.transform.Find("Model");
            if (swapped != null)
            {
                FitPickupCollider(pickup, swapped.gameObject);
                continue;
            }
            Transform root = pickup.transform;
            Bounds old = box3d.bounds;
            Vector3 rest = new Vector3(old.center.x, old.min.y, old.center.z);

            // Hidden rather than removed: these pickups are prefab instances, whose components can't be deleted
            box3d.enabled = false;
            MeshFilter filter = pickup.GetComponent<MeshFilter>();
            if (filter != null) filter.sharedMesh = null;
            // Pivot on the spot it rested on: the key model stands on its own pivot
            root.localScale = Vector3.one;
            root.position = rest;
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(visual, root);
            model.name = "Model";

            FitPickupCollider(pickup, model);
            EditorUtility.SetDirty(pickup.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(pickup.gameObject.scene);
            Debug.Log($"[Props] {pickup.name}: box replaced by the {key.name} model. Save the scene.", pickup);
        }
    }

    // Collider fitted to the key, worked out with the pickup unrotated
    static void FitPickupCollider(TestItem pickup, GameObject model)
    {
        Transform root = pickup.transform;
        Quaternion rotation = root.rotation;
        root.rotation = Quaternion.identity;
        Bounds bounds = WorldBounds(model);
        BoxCollider box = pickup.GetComponent<BoxCollider>();
        if (box != null)
        {
            box.center = root.InverseTransformPoint(bounds.center);
            box.size = bounds.size;
            EditorUtility.SetDirty(box);
        }
        root.rotation = rotation;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(pickup.gameObject.scene);
    }

    // Model standing on its bottom center at real size; 'keepPart' keeps only the parts whose name contains it
    static GameObject BuildSimpleVisual(string name, string modelPath, string model, Dictionary<string, Material> m,
        float size, bool byHeight, string keepPart = null, Rect? faceLabel = null, bool lieFlat = false, bool doubleSided = false)
    {
        GameObject root = new GameObject(name);
        GameObject instance = SpawnModel(modelPath, root.transform, "Model");
        if (doubleSided)
        {
            MakeDoubleSided(instance, name);
        }
        if (keepPart != null)
        {
            StripParts(instance, name => !name.Contains(keepPart));
        }
        // Lying down on its thinnest side (a key on a table)
        if (lieFlat)
        {
            Vector3 extents = WorldBounds(instance).size;
            if (extents.x < extents.y && extents.x <= extents.z)
            {
                instance.transform.rotation = Quaternion.Euler(0f, 0f, 90f) * instance.transform.rotation;
            }
            else if (extents.z < extents.y && extents.z < extents.x)
            {
                instance.transform.rotation = Quaternion.Euler(90f, 0f, 0f) * instance.transform.rotation;
            }
        }
        // Turns it so the label faces -Z
        Vector3? facing = faceLabel.HasValue ? LabelFacing(root, faceLabel.Value) : null;
        if (facing.HasValue)
        {
            // Around the vertical only (FromToRotation could flip it upside down when the label faces exactly +Z)
            float yaw = Vector3.SignedAngle(facing.Value, Vector3.back, Vector3.up);
            instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * instance.transform.rotation;
        }
        AssignMaterials(instance, m, model);
        if (byHeight)
        {
            float height = WorldBounds(instance).size.y;
            instance.transform.localScale *= height > 0.0001f ? size / height : 1f;
        }
        else
        {
            FitLargest(instance, size);
        }
        StandOn(instance, Vector3.zero);
        return SaveNew(root, VisualsFolder);
    }

    static ItemData LoadOrCreateItem(string name)
    {
        string path = $"{HealingFolder}/{name}.asset";
        ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(item, path);
        }
        return item;
    }

    // Healing items don't stack (one slot each, like the herbs they are combined from)
    static void SetupHealing(ItemData item, string itemName, string description, ItemEffect effect, bool drink,
        ItemData combineWith, ItemData result)
    {
        SerializedObject so = new SerializedObject(item);
        so.FindProperty("itemType").enumValueIndex = (int)ItemType.Consumable;
        so.FindProperty("itemName").stringValue = itemName;
        so.FindProperty("description").stringValue = description;
        so.FindProperty("width").intValue = 1;
        so.FindProperty("height").intValue = 1;
        so.FindProperty("useEffect").objectReferenceValue = effect;
        so.FindProperty("drinkOnUse").boolValue = drink;
        so.FindProperty("stackable").boolValue = false;
        so.FindProperty("discardable").boolValue = true;
        SerializedProperty combinations = so.FindProperty("combinations");
        combinations.arraySize = combineWith != null ? 1 : 0;
        if (combineWith != null)
        {
            SerializedProperty recipe = combinations.GetArrayElementAtIndex(0);
            recipe.FindPropertyRelative("with").objectReferenceValue = combineWith;
            recipe.FindPropertyRelative("result").objectReferenceValue = result;
            recipe.FindPropertyRelative("resultQuantity").intValue = 1;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(item);
    }
}
