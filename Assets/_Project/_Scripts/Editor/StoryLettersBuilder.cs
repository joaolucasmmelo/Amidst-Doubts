using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Places (or replaces) the three story letters of the House: flat sheets lying on furniture that are read, not
// picked up (ReadableNote). Each one is laid on a free spot of its surface, clear of what is already on it:
// - Mike's diary page on the living room coffee table
// - Johan's letter on the pantry bookshelf, beside the brass key
// - Maggie's letter on the sewing table, beside the torn photo (never over it)
// Textures from SourceArt/House/make_letter_textures.py, texts in LocTable ("Story letters")
public static class StoryLettersBuilder
{
    const string ScenePath = "Assets/_Project/Scenes/House.unity";
    const string TexturesFolder = "Assets/_Project/Textures/Props";
    const string MaterialsFolder = "Assets/_Project/Materials/Props";

    // Gap left between a letter and the things already on the surface
    const float Clearance = 0.03f;
    // How high above the surface something still counts as being on it
    const float ObstacleHeight = 0.3f;
    // Lifted a hair off the surface so the sheet doesn't flicker into it
    const float Lift = 0.003f;

    sealed class Letter
    {
        public string name;          // Letter_<name>, T_Letter_<name>.png
        public string textStart;     // start of the English text in LocTable
        public string signature;
        public Vector2 size;         // meters (width, length)
        public Vector4 margins;      // text area on the sheet (left, top, right, bottom)
        public Color ink;
        public float fontSize;
        public float tilt;
    }

    static readonly Letter Mike = new Letter
    {
        name = "Mike",
        textStart = "Lately Daddy",
        signature = "Mike",
        size = new Vector2(0.18f, 0.24f),
        // Right of the red margin, under the header line
        margins = new Vector4(0.2f, 0.12f, 0.08f, 0.1f),
        ink = new Color(0.22f, 0.22f, 0.26f),
        fontSize = 50f,
        tilt = 2f,
    };

    static readonly Letter Johan = new Letter
    {
        name = "Johan",
        textStart = "I haven't been feeling well",
        signature = "Johan",
        size = new Vector2(0.21f, 0.28f),
        margins = new Vector4(0.1f, 0.09f, 0.1f, 0.08f),
        ink = new Color(0.1f, 0.12f, 0.24f),
        fontSize = 40f,
        tilt = -1.5f,
    };

    static readonly Letter Maggie = new Letter
    {
        name = "Maggie",
        textStart = "I knew there was something wrong",
        signature = "Maggie",
        size = new Vector2(0.21f, 0.28f),
        margins = new Vector4(0.1f, 0.09f, 0.1f, 0.1f),
        ink = new Color(0.14f, 0.08f, 0.07f),
        fontSize = 42f,
        tilt = 1f,
    };

    [MenuItem("Tools/Amidst Doubts/Props/Place Story Letters")]
    static void PlaceMenu()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }
            scene = EditorSceneManager.OpenScene(ScenePath);
        }
        Transform props = FindInScene("Level")?.Find("Props");
        if (props == null)
        {
            EditorUtility.DisplayDialog("Place Story Letters", "No Level/Props in the House scene.", "OK");
            return;
        }

        ConfigureTextures();
        foreach (Letter letter in new[] { Mike, Johan, Maggie })
        {
            Transform old = props.Find($"Letter_{letter.name}");
            if (old != null)
            {
                Undo.DestroyObjectImmediate(old.gameObject);
            }
        }
        Physics.SyncTransforms();

        var placed = new List<GameObject>();
        placed.Add(PlaceMike(props));
        placed.Add(PlaceJohan(props));
        placed.Add(PlaceMaggie(props));
        placed.RemoveAll(p => p == null);

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.objects = placed.ToArray();
        Debug.Log($"Place Story Letters: {placed.Count} of 3 letters placed under Level/Props. Check them and save the scene (Ctrl+S)");
    }

    // ========================================================
    // PLACEMENT
    // ========================================================

    static GameObject PlaceMike(Transform props)
    {
        Transform table = FindInScene("gothic_coffee_table_LivingRoom");
        if (table == null)
        {
            return Missing("gothic_coffee_table_LivingRoom", Mike);
        }
        Bounds bounds = RendererBounds(table);
        // A little off the middle of the table, turned as if dropped there
        Vector3 preferred = bounds.center + table.right * 0.16f - table.forward * 0.1f;
        float yaw = table.eulerAngles.y + 22f;
        float y = SurfaceHeight(table, preferred, bounds);
        return Place(props, Mike, table, bounds, y, preferred, yaw);
    }

    static GameObject PlaceJohan(Transform props)
    {
        Transform shelf = FindInScene("wooden_bookshelf_worn_Pantry");
        Transform key = FindInScene("Pickup_BrassKey");
        if (shelf == null || key == null)
        {
            return Missing(shelf == null ? "wooden_bookshelf_worn_Pantry" : "Pickup_BrassKey", Johan);
        }
        Bounds bounds = RendererBounds(shelf);
        Bounds keyBounds = RendererBounds(key);
        // The bookshelf's collider is one box around it all: the shelf the key lies on is found from the key itself
        float y = keyBounds.min.y;
        // Beside the key, on the side of the shelf with more room. Long side along the shelf so it fits its depth
        Vector3 right = shelf.right;
        float toRight = Vector3.Dot(bounds.center - keyBounds.center, right);
        Vector3 preferred = keyBounds.center + right * (toRight >= 0f ? 0.28f : -0.28f);
        float yaw = shelf.eulerAngles.y + 90f + 7f;
        return Place(props, Johan, shelf, bounds, y, preferred, yaw);
    }

    static GameObject PlaceMaggie(Transform props)
    {
        Transform table = FindInScene("SewingTable");
        Transform photo = FindInScene("TornPhoto");
        if (table == null)
        {
            return Missing("SewingTable", Maggie);
        }
        Bounds bounds = RendererBounds(table);
        // Next to the photo, towards the middle of the table; the search keeps it off the photo and the lamp
        Vector3 preferred = bounds.center;
        if (photo != null)
        {
            Vector3 away = bounds.center - photo.position;
            away.y = 0f;
            preferred = photo.position + (away.sqrMagnitude > 0.0001f ? away.normalized : table.right) * 0.4f;
        }
        float yaw = table.eulerAngles.y - 14f;
        float y = SurfaceHeight(table, preferred, bounds);
        return Place(props, Maggie, table, bounds, y, preferred, yaw);
    }

    static GameObject Missing(string what, Letter letter)
    {
        Debug.LogWarning($"Place Story Letters: '{what}' not found in the House, {letter.name}'s letter was not placed");
        return null;
    }

    // Lays the letter on the free spot of the surface closest to the preferred point
    static GameObject Place(Transform props, Letter letter, Transform surface, Bounds area, float y, Vector3 preferred, float yaw)
    {
        List<Bounds> obstacles = Obstacles(surface, area, y);
        Vector3? spot = FreeSpot(area, y, preferred, letter.size, yaw, obstacles);
        if (!spot.HasValue)
        {
            Debug.LogWarning($"Place Story Letters: no free spot on {surface.name} for {letter.name}'s letter, " +
                             "it was put at the preferred point; move it by hand");
        }
        Vector3 position = spot ?? new Vector3(preferred.x, y, preferred.z);
        position.y = y + Lift;

        GameObject root = Build(letter);
        Undo.RegisterCreatedObjectUndo(root, "Place Story Letters");
        root.transform.SetParent(props, true);
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return root;
    }

    // Things already on the surface (renderer bounds), so the letter isn't laid over them. The surface itself and
    // big pieces (walls, floors) are left out
    static List<Bounds> Obstacles(Transform surface, Bounds area, float y)
    {
        var result = new List<Bounds>();
        foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!renderer.enabled || renderer.transform.IsChildOf(surface) || renderer.GetComponentInParent<ReadableNote>() != null)
            {
                continue;
            }
            Bounds b = renderer.bounds;
            if (b.size.x > 2.5f || b.size.z > 2.5f || b.size.y > 3f)
            {
                continue;
            }
            bool onTop = b.max.y > y - 0.01f && b.min.y < y + ObstacleHeight;
            bool overArea = b.max.x > area.min.x && b.min.x < area.max.x && b.max.z > area.min.z && b.min.z < area.max.z;
            if (onTop && overArea)
            {
                result.Add(b);
            }
        }
        return result;
    }

    // Closest point to preferred where the turned sheet stays on the surface and clear of the obstacles
    static Vector3? FreeSpot(Bounds area, float y, Vector3 preferred, Vector2 size, float yaw, List<Bounds> obstacles)
    {
        // Half extents on X/Z of the sheet once turned
        float radians = yaw * Mathf.Deg2Rad;
        float cos = Mathf.Abs(Mathf.Cos(radians));
        float sin = Mathf.Abs(Mathf.Sin(radians));
        float halfX = (size.x * cos + size.y * sin) / 2f;
        float halfZ = (size.x * sin + size.y * cos) / 2f;
        // Furniture edges are often rounded or carved: stay a bit inside them
        const float Inset = 0.04f;

        const float Step = 0.02f;
        Vector3? best = null;
        float bestDistance = float.PositiveInfinity;
        for (float x = area.min.x + Inset + halfX; x <= area.max.x - Inset - halfX; x += Step)
        {
            for (float z = area.min.z + Inset + halfZ; z <= area.max.z - Inset - halfZ; z += Step)
            {
                bool blocked = false;
                foreach (Bounds b in obstacles)
                {
                    if (x + halfX > b.min.x - Clearance && x - halfX < b.max.x + Clearance &&
                        z + halfZ > b.min.z - Clearance && z - halfZ < b.max.z + Clearance)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked)
                {
                    continue;
                }
                float distance = (x - preferred.x) * (x - preferred.x) + (z - preferred.z) * (z - preferred.z);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = new Vector3(x, y, z);
                }
            }
        }
        return best;
    }

    // Top of the surface under the point (its collider), or the top of its renderers when nothing is hit
    static float SurfaceHeight(Transform surface, Vector3 point, Bounds bounds)
    {
        Ray ray = new Ray(new Vector3(point.x, bounds.max.y + 0.5f, point.z), Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits.OrderBy(h => h.distance))
        {
            if (hit.collider.transform.IsChildOf(surface))
            {
                return hit.point.y;
            }
        }
        return bounds.max.y;
    }

    // ========================================================
    // OBJECT
    // ========================================================

    // Root (turned on Y only) with the ReadableNote and a thin collider to aim at; the sheet is a quad lying on it
    static GameObject Build(Letter letter)
    {
        GameObject root = new GameObject($"Letter_{letter.name}");
        BoxCollider collider = root.AddComponent<BoxCollider>();
        // A little larger than the sheet: easier to aim at something this flat
        collider.size = new Vector3(letter.size.x + 0.04f, 0.03f, letter.size.y + 0.04f);
        collider.center = new Vector3(0f, 0.015f, 0f);

        GameObject sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
        sheet.name = "Sheet";
        Object.DestroyImmediate(sheet.GetComponent<Collider>());
        sheet.transform.SetParent(root.transform, false);
        sheet.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        sheet.transform.localScale = new Vector3(letter.size.x, letter.size.y, 1f);
        MeshRenderer renderer = sheet.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = LetterMaterial(letter.name);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        string text = LocTable.Entries.FirstOrDefault(e => e.english.StartsWith(letter.textStart)).english;
        if (string.IsNullOrEmpty(text))
        {
            Debug.LogWarning($"Place Story Letters: no LocTable line starts with \"{letter.textStart}\"");
        }
        Texture2D paper = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/T_Letter_{letter.name}.png");
        root.AddComponent<ReadableNote>().Setup(text, letter.signature, paper, letter.margins, letter.ink, letter.fontSize, letter.tilt);
        return root;
    }

    // Lit, alpha cut out (torn edges), the sheet with scribbled writing
    static Material LetterMaterial(string name)
    {
        string path = $"{MaterialsFolder}/M_Letter_{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/Materials", "Props");
            }
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/T_Letter_{name}_World.png"));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", 0.1f);
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        material.EnableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    // Transparent torn edges, kept at their own size (not stretched to a power of two: the screen uses the
    // sheet's proportions) and not tiled
    static void ConfigureTextures()
    {
        foreach (string name in new[] { Mike.name, Johan.name, Maggie.name })
        {
            foreach (string suffix in new[] { "", "_World" })
            {
                string path = $"{TexturesFolder}/T_Letter_{name}{suffix}.png";
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                {
                    Debug.LogWarning($"Place Story Letters: no texture at {path} (run SourceArt/House/make_letter_textures.py)");
                    continue;
                }
                bool screen = suffix == "";
                if (importer.alphaIsTransparency && importer.npotScale == TextureImporterNPOTScale.None &&
                    importer.wrapMode == TextureWrapMode.Clamp && importer.mipmapEnabled != screen)
                {
                    continue;
                }
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                // On screen it's shown at its size; in the world it's seen from afar
                importer.mipmapEnabled = !screen;
                importer.SaveAndReimport();
            }
        }
    }

    // ========================================================
    // HELPERS
    // ========================================================

    static Transform FindInScene(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name == name)
            {
                return root.transform;
            }
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                {
                    return child;
                }
            }
        }
        return null;
    }

    static Bounds RendererBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(root.position, Vector3.zero);
        }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }
        return bounds;
    }
}
