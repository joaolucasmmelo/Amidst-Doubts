using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Weapon Sway": puts a WeaponSway on the arms model (SK_FP_Arms_Pistol, the gun is
// its child) in the Player prefab. Not on the ViewmodelHolder: the camera sits in there too and would sway with them.
// Removes one left on the ViewmodelHolder by an older run. Safe to run again (keeps tuned values)
public static class WeaponSwaySetup
{
    const string PlayerPrefab = "Assets/_Project/Prefabs/Units/Player.prefab";
    const string ArmsName = "SK_FP_Arms_Pistol";

    [MenuItem("Tools/Amidst Doubts/Setup Weapon Sway")]
    static void Setup()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
        try
        {
            Transform arms = null;
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == ArmsName)
                {
                    arms = child;
                    break;
                }
            }
            if (arms == null)
            {
                EditorUtility.DisplayDialog("Setup Weapon Sway", $"No '{ArmsName}' in the Player prefab.", "OK");
                return;
            }

            foreach (WeaponSway sway in root.GetComponentsInChildren<WeaponSway>(true))
            {
                if (sway.transform != arms)
                {
                    Object.DestroyImmediate(sway, true);
                }
            }
            if (arms.GetComponent<WeaponSway>() == null)
            {
                arms.gameObject.AddComponent<WeaponSway>();
            }
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            Debug.Log($"Setup Weapon Sway: WeaponSway on {arms.name} (moves the arms and gun, not the camera)");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
