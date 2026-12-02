using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

// Tools > Amidst Doubts > Setup Furniture: turns every model folder in Models/Furniture (Poly Haven CC0 models
// prepared by SourceArt/House/prepare_ph_model.py) into a ready prefab in Prefabs/Furniture:
// URP Lit material from its maps, the model inside, and a box collider around it (simple, cheap collision)
public static class FurnitureSetup
{
    public const string ModelsFolder = "Assets/_Project/Models/Furniture";
    public const string PrefabsFolder = "Assets/_Project/Prefabs/Furniture";
    const string MaterialsFolder = "Assets/_Project/Materials/Furniture";

    [MenuItem("Tools/Amidst Doubts/Setup Furniture")]
    static void SetupAll()
    {
        int count = 0;
        foreach (string folder in AssetDatabase.GetSubFolders(ModelsFolder))
        {
            if (Setup(Path.GetFileName(folder)))
            {
                count++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Furniture: {count} prefabs in {PrefabsFolder}");
    }

    // Also used by the House builder when a listed piece has no prefab yet
    public static bool Setup(string id)
    {
        string folder = $"{ModelsFolder}/{id}";
        string modelPath = $"{folder}/{id}.fbx";
        ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogWarning($"Setup Furniture: no model at {modelPath}");
            return false;
        }
        // The FBX's own materials are kept only for their names (each slot is swapped for ours by name)
        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription
            || importer.materialLocation != ModelImporterMaterialLocation.InPrefab
            || importer.animationType != ModelImporterAnimationType.None)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.animationType = ModelImporterAnimationType.None;
            importer.SaveAndReimport();
        }

        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        GameObject root = new GameObject(id);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        instance.transform.localPosition = Vector3.zero;
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in renderers)
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = MaterialFor(id, folder, slots[i] != null ? slots[i].name : id);
            }
            renderer.sharedMaterials = slots;
        }

        // Box around everything, in the root's space
        Bounds bounds = new Bounds(root.transform.position, Vector3.zero);
        bool found = false;
        foreach (Renderer renderer in renderers)
        {
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = bounds.center - root.transform.position;
        box.size = bounds.size;
        AddNavBlocker(root, box.center, box.size);

        EnsureFolder(PrefabsFolder);
        PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabsFolder}/{id}.prefab");
        Object.DestroyImmediate(root);
        Debug.Log($"Setup Furniture: {id} ({bounds.size.x:0.00} x {bounds.size.y:0.00} x {bounds.size.z:0.00} m)");
        return true;
    }

    // The NavMesh follows the visible mesh, which can be smaller than the collider (open bed frames, chests):
    // enemies would brush through the collider. This cuts the floor out under the whole box (in the object's
    // local space), with a margin, from a little under its base up to its top. Hung pieces don't reach the floor
    public const float NavBlockMargin = 0.15f;

    public static void AddNavBlocker(GameObject target, Vector3 localCenter, Vector3 localSize)
    {
        const float Below = 0.4f;
        NavMeshModifierVolume volume = target.GetComponent<NavMeshModifierVolume>();
        if (volume == null)
        {
            volume = target.AddComponent<NavMeshModifierVolume>();
        }
        volume.center = localCenter + Vector3.down * Below / 2f;
        volume.size = localSize + new Vector3(NavBlockMargin * 2f, Below, NavBlockMargin * 2f);
        volume.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
    }

    // Same, around a placed object that isn't a furniture prefab (item box, save desk): around its solid colliders
    // (what the map check tests), or what it shows when it has none
    public static void AddNavBlocker(GameObject target)
    {
        System.Collections.Generic.List<Bounds> boxes = new();
        foreach (Collider collider in target.GetComponentsInChildren<Collider>())
        {
            if (!collider.isTrigger)
            {
                boxes.Add(collider.bounds);
            }
        }
        if (boxes.Count == 0)
        {
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
            {
                boxes.Add(renderer.bounds);
            }
        }
        if (boxes.Count == 0)
        {
            return;
        }
        Transform t = target.transform;
        Vector3 min = Vector3.one * float.MaxValue;
        Vector3 max = Vector3.one * float.MinValue;
        foreach (Bounds b in boxes)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 local = t.InverseTransformPoint(corner);
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }
        }
        AddNavBlocker(target, (min + max) / 2f, max - min);
    }

    // A slot named like a texture set (<id> or <id>_<set>) gets that set; "glass" slots without textures get
    // the shared glass; anything else falls back to the model's main set
    static Material MaterialFor(string id, string folder, string slotName)
    {
        string setName = HasTextures(folder, slotName) ? slotName : id;
        if (!HasTextures(folder, slotName) && slotName.ToLowerInvariant().Contains("glass"))
        {
            return Glass();
        }
        return GetMaterial(setName, folder, setName.ToLowerInvariant().EndsWith("glass"));
    }

    static bool HasTextures(string folder, string setName)
    {
        return AssetImporter.GetAtPath($"{folder}/{setName}_BaseColor.jpg") != null
            || AssetImporter.GetAtPath($"{folder}/{setName}_BaseColor.png") != null;
    }

    static Material GetMaterial(string setName, string folder, bool transparent)
    {
        Material material = LoadOrCreate($"{MaterialsFolder}/M_{setName}.mat");
        HouseMaterials.SetupLit(material, $"{folder}/{setName}", $"{folder}/{setName}", Vector2.one, transparent);
        return material;
    }

    // Faint tinted see-through glass for cabinet doors, clock faces...
    static Material Glass()
    {
        Material material = LoadOrCreate($"{MaterialsFolder}/M_Glass.mat");
        HouseMaterials.MakeTransparent(material);
        material.SetColor("_BaseColor", new Color(0.75f, 0.8f, 0.78f, 0.18f));
        material.SetFloat("_Smoothness", 0.92f);
        material.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material LoadOrCreate(string path)
    {
        EnsureFolder(MaterialsFolder);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
