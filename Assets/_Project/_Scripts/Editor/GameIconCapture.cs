using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Takes the game's icon: a close-up of the boss's face, lit like a film still (warm key from above to one side,
// red rim from behind, faint cold fill, black background, vignette). The boss is posed with its idle animation,
// far away from the level, photographed and removed. The picture is saved as GameIcon.png (1024 px) and set as
// the default icon in Player Settings, so the next build's .exe carries it
public static class GameIconCapture
{
    const string BossPrefab = "Assets/_Project/Prefabs/Units/FirstBoss.prefab";
    const string IdleClip = "Assets/_Project/Animations/Enemies/Boss/FBossIdle.fbx";
    const string IconPath = "Assets/_Project/Textures/Icons/GameIcon.png";
    const int Size = 1024;
    static readonly Vector3 Stage = new Vector3(5000f, 5000f, 5000f);

    [MenuItem("Tools/Amidst Doubts/Capture Game Icon (Boss)")]
    static void Capture()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefab);
        if (prefab == null)
        {
            Debug.LogError($"Game Icon: {BossPrefab} not found");
            return;
        }

        var created = new System.Collections.Generic.List<Object>();
        AmbientMode ambientMode = RenderSettings.ambientMode;
        Color ambientLight = RenderSettings.ambientLight;
        bool fog = RenderSettings.fog;
        var hiddenLights = new System.Collections.Generic.List<Light>();
        try
        {
            GameObject boss = Object.Instantiate(prefab);
            created.Add(boss);
            boss.name = "IconBoss";
            boss.transform.SetPositionAndRotation(Stage, Quaternion.identity);
            foreach (MonoBehaviour behaviour in boss.GetComponentsInChildren<MonoBehaviour>())
            {
                behaviour.enabled = false;
            }

            // Idle pose rather than the bind pose
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(IdleClip))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview"))
                {
                    clip.SampleAnimation(boss, clip.length * 0.35f);
                    break;
                }
            }
            boss.transform.SetPositionAndRotation(Stage, Quaternion.identity);

            Transform head = FindDeep(boss.transform, "Head");
            Bounds body = Bounds(boss);
            Vector3 face = head != null ? head.position : new Vector3(body.center.x, body.max.y - body.size.y * 0.1f, body.center.z);
            float headSize = body.size.y * 0.13f;
            // Center a little below the head bone (the face, not the top of the skull)
            face += Vector3.up * headSize * 0.15f;
            Vector3 forward = boss.transform.forward;
            Vector3 right = boss.transform.right;

            // Only this stage's lights: every other light in the open scenes is switched off meanwhile
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.enabled)
                {
                    light.enabled = false;
                    hiddenLights.Add(light);
                }
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.035f, 0.035f, 0.045f);
            RenderSettings.fog = false;

            created.Add(Spot("IconKey", face + (forward * 1.2f + right * -0.9f + Vector3.up * 1.0f) * headSize * 4f, face,
                new Color(1f, 0.82f, 0.62f), 60f, headSize * 12f, 28f));
            created.Add(Spot("IconRim", face + (forward * -1.1f + right * 1.0f + Vector3.up * 0.5f) * headSize * 4f, face,
                new Color(1f, 0.18f, 0.08f), 90f, headSize * 12f, 35f));
            created.Add(Spot("IconRim2", face + (forward * -1.0f + right * -1.1f + Vector3.up * 0.2f) * headSize * 4f, face,
                new Color(0.85f, 0.12f, 0.05f), 45f, headSize * 12f, 35f));
            created.Add(Spot("IconFill", face + (forward * 1.3f + right * 1.0f - Vector3.up * 0.3f) * headSize * 4f, face,
                new Color(0.45f, 0.55f, 0.8f), 6f, headSize * 12f, 50f));

            GameObject cameraObject = new GameObject("IconCamera");
            created.Add(cameraObject);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.012f, 0.008f, 0.008f, 1f);
            camera.fieldOfView = 28f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 50f;
            camera.allowHDR = true;
            UniversalAdditionalCameraData data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            // A little from below and to the side: menacing three-quarter view
            Vector3 eye = face + (forward * 1f + right * 0.28f - Vector3.up * 0.12f).normalized * headSize * 3.6f;
            cameraObject.transform.position = eye;
            cameraObject.transform.LookAt(face);

            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(target);

            Grade(picture);
            Save(picture);
            Object.DestroyImmediate(picture);
        }
        finally
        {
            foreach (Object item in created)
            {
                if (item != null) Object.DestroyImmediate(item is Light light ? light.gameObject : item);
            }
            foreach (Light light in hiddenLights)
            {
                if (light != null) light.enabled = true;
            }
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambientLight;
            RenderSettings.fog = fog;
        }
    }

    static Light Spot(string name, Vector3 position, Vector3 target, Color color, float intensity, float range, float angle)
    {
        Light light = new GameObject(name).AddComponent<Light>();
        light.type = LightType.Spot;
        light.transform.position = position;
        light.transform.LookAt(target);
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.spotAngle = angle;
        light.shadows = LightShadows.Soft;
        return light;
    }

    // Slight contrast, warm shadows lifted a touch, dark vignette toward the corners
    static void Grade(Texture2D picture)
    {
        Color[] pixels = picture.GetPixels();
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                Color c = pixels[i];
                for (int k = 0; k < 3; k++)
                {
                    float v = c[k];
                    v = Mathf.Clamp01((v - 0.5f) * 1.15f + 0.5f);
                    c[k] = v;
                }
                float dx = (x + 0.5f) / Size - 0.5f;
                float dy = (y + 0.5f) / Size - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.7071f;
                float vignette = Mathf.Lerp(1f, 0.15f, Mathf.SmoothStep(0.35f, 1f, d));
                c.r *= vignette;
                c.g *= vignette;
                c.b *= vignette;
                c.a = 1f;
                pixels[i] = c;
            }
        }
        picture.SetPixels(pixels);
        picture.Apply();
    }

    static void Save(Texture2D picture)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
        File.WriteAllBytes(IconPath, picture.EncodeToPNG());
        AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(IconPath) is TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.isReadable = true;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }
        Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
        Selection.activeObject = icon;
        EditorGUIUtility.PingObject(icon);
        Debug.Log($"Game Icon: saved {IconPath} and set as the game's icon (Player Settings > Icon). Build again to use it.");
    }

    static Bounds Bounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(root.transform.position, Vector3.one);
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }
        return bounds;
    }

    // "mixamorig:Head", not "HeadTop_End"
    static Transform FindDeep(Transform root, string bone)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == bone || child.name.EndsWith(":" + bone))
            {
                return child;
            }
        }
        return null;
    }
}
