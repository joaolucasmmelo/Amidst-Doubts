using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Hollow Dismember": creates the blood particle material and puts an
// EnemyDismember and an EnemyRagdoll on the Hollow prefab. Needs the cut model (Setup Hollow Model). Safe to run again
public static class HollowDismemberSetup
{
    const string PrefabPath = "Assets/_Project/Prefabs/Units/Hollow.prefab";
    const string MaterialFolder = "Assets/_Project/Materials/Enemies";
    const string BloodPath = MaterialFolder + "/M_Blood.mat";

    [MenuItem("Tools/Amidst Doubts/Setup Hollow Dismember")]
    static void Setup()
    {
        Material blood = BloodMaterial();
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            if (root.GetComponent<EnemyHealth>() == null)
            {
                EditorUtility.DisplayDialog("Setup Hollow Dismember", "The Hollow prefab has no EnemyHealth.", "OK");
                return;
            }
            int pieces = 0;
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.name.StartsWith("Hollow_") && !renderer.name.EndsWith("_Body"))
                {
                    pieces++;
                }
            }
            if (pieces == 0)
            {
                EditorUtility.DisplayDialog("Setup Hollow Dismember", "No cut pieces (Hollow_ArmL, Hollow_Head...) in the Hollow model. Run Setup Hollow Model first.", "OK");
                return;
            }

            EnemyDismember dismember = root.GetComponent<EnemyDismember>();
            if (dismember == null)
            {
                dismember = root.AddComponent<EnemyDismember>();
            }
            SerializedObject serialized = new SerializedObject(dismember);
            serialized.FindProperty("bloodMaterial").objectReferenceValue = blood;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Death as a ragdoll (built at runtime on the Humanoid bones, nothing to set up)
            if (root.GetComponent<EnemyRagdoll>() == null)
            {
                root.AddComponent<EnemyRagdoll>();
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"Setup Hollow Dismember: EnemyDismember and EnemyRagdoll on the Hollow prefab ({pieces} pieces can come off)");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Material BloodMaterial()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project/Materials", "Enemies");
        }
        Material material = AssetDatabase.LoadAssetAtPath<Material>(BloodPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(material, BloodPath);
        }
        // White: the drops' own colors (dark reds) come through untouched
        material.SetColor("_BaseColor", Color.white);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }
}
