using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Tools > Amidst Doubts > Setup PS1 Effect: creates the screen material (Shaders/PS1Screen) and adds a Full Screen
// Pass running it to every URP renderer of the project, once. The pass does nothing until a scene has an enabled
// PS1Effect component (the House builder adds one)
public static class PS1EffectSetup
{
    const string ShaderName = "AmidstDoubts/PS1Screen";
    const string MaterialPath = "Assets/_Project/Materials/PostFX/M_PS1Screen.mat";
    const string FeatureName = "PS1Screen";

    [MenuItem("Tools/Amidst Doubts/Setup PS1 Effect")]
    public static void Setup()
    {
        Material material = GetMaterial();
        if (material == null)
        {
            return;
        }
        int added = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            UniversalRendererData data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data != null && AddFeature(data, material))
            {
                added++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Setup PS1 Effect: full screen pass added to {added} renderer(s)");
    }

    static Material GetMaterial()
    {
        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            Debug.LogError($"Setup PS1 Effect: shader {ShaderName} not found");
            return null;
        }
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material != null)
        {
            return material;
        }
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Materials/PostFX"))
        {
            AssetDatabase.CreateFolder("Assets/_Project/Materials", "PostFX");
        }
        material = new Material(shader);
        AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }

    // False when the renderer already has it
    static bool AddFeature(UniversalRendererData data, Material material)
    {
        foreach (ScriptableRendererFeature existing in data.rendererFeatures)
        {
            if (existing != null && existing.name == FeatureName)
            {
                return false;
            }
        }

        FullScreenPassRendererFeature feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
        feature.name = FeatureName;
        feature.passMaterial = material;
        // Last thing before the UI: after bloom and color grading
        feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.AfterRenderingPostProcessing;
        feature.fetchColorBuffer = true;
        AssetDatabase.AddObjectToAsset(feature, data);

        // The renderer keeps its features in a list plus a map of their file ids
        SerializedObject serialized = new SerializedObject(data);
        SerializedProperty features = serialized.FindProperty("m_RendererFeatures");
        SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");
        features.arraySize++;
        features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        data.SetDirty();
        EditorUtility.SetDirty(data);
        return true;
    }
}
