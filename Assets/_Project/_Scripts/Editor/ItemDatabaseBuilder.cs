using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Keeps Resources/ItemDatabase listing every ItemData of the project, and every ItemData with its id.
// Runs before entering Play mode and before a build, and from Tools > Save > Refresh Item Database
[InitializeOnLoad]
public static class ItemDatabaseBuilder
{
    const string Folder = "Assets/_Project/Resources";
    const string AssetPath = Folder + "/" + ItemDatabase.ResourcePath + ".asset";

    static ItemDatabaseBuilder()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                Refresh();
            }
        };
    }

    [MenuItem("Tools/Save/Refresh Item Database")]
    public static void Refresh()
    {
        List<ItemData> items = new List<ItemData>();
        foreach (string guid in AssetDatabase.FindAssets("t:ItemData"))
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(guid));
            if (item == null)
            {
                continue;
            }
            // The id is the asset's GUID: unique, and kept when the asset is renamed or moved
            if (item.EditorAssignId(guid))
            {
                EditorUtility.SetDirty(item);
            }
            items.Add(item);
        }
        // Stable order, so the asset only changes when items are added or removed
        items.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        ItemDatabase database = AssetDatabase.LoadAssetAtPath<ItemDatabase>(AssetPath);
        if (database == null)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/_Project", "Resources");
            }
            database = ScriptableObject.CreateInstance<ItemDatabase>();
            AssetDatabase.CreateAsset(database, AssetPath);
        }
        if (database.SetItems(items))
        {
            EditorUtility.SetDirty(database);
        }
        // Writes the ids and the list to disk now (otherwise they could stay only in memory)
        AssetDatabase.SaveAssets();
    }
}

// Same refresh right before building, so the build always has the current list
class ItemDatabaseBuildStep : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        ItemDatabaseBuilder.Refresh();
    }
}
