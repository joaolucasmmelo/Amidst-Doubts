using System.Linq;
using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Ambience": puts an AmbiencePlayer on the Player prefab with the drone
// (Audio/Music/AMB_Drone_*) and the stingers (Audio/Music/STG_Spotted_*). Safe to run again
public static class AmbienceSetup
{
    const string PlayerPrefab = "Assets/_Project/Prefabs/Units/Player.prefab";
    const string MusicFolder = "Assets/_Project/Audio/Music";

    [MenuItem("Tools/Amidst Doubts/Setup Ambience")]
    static void Setup()
    {
        AudioClip[] clips = AssetDatabase.FindAssets("t:AudioClip", new[] { MusicFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(clip => clip != null)
            .OrderBy(clip => clip.name)
            .ToArray();
        AudioClip drone = clips.FirstOrDefault(clip => clip.name.StartsWith("AMB_Drone"));
        AudioClip[] stingers = clips.Where(clip => clip.name.StartsWith("STG_Spotted")).ToArray();

        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
        try
        {
            AmbiencePlayer ambience = root.GetComponent<AmbiencePlayer>();
            if (ambience == null)
            {
                ambience = root.AddComponent<AmbiencePlayer>();
            }
            SerializedObject serialized = new SerializedObject(ambience);
            serialized.FindProperty("drone").objectReferenceValue = drone;
            SerializedProperty list = serialized.FindProperty("stingers");
            list.arraySize = stingers.Length;
            for (int i = 0; i < stingers.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = stingers[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            Debug.Log($"Setup Ambience: drone {(drone != null ? drone.name : "none")}, {stingers.Length} stingers on the Player");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
