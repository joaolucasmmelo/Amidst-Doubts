using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

// Permanent identifier of an object placed in a scene, so the session can remember what happened to it
// (item picked up, puzzle solved) after the scene is unloaded and loaded again from disk.
// The id is generated in the editor and saved in the scene. Duplicated objects get a new one, and prefab
// assets keep it empty, so only the instances placed in a scene have one
[DisallowMultipleComponent]
public class UniqueId : MonoBehaviour
{
    [SerializeField] string id;

    public string Id => id;

    // Key used by the GameSession. It includes the scene name because copying a scene
    // (e.g. TestScene -> TestScene2) also copies the ids of its objects.
    // Null for objects without an id, like items created at runtime: those are not tracked
    public static string KeyOf(Component owner)
    {
        UniqueId uniqueId = owner.GetComponent<UniqueId>();
        if (uniqueId == null || string.IsNullOrEmpty(uniqueId.id))
        {
            return null;
        }
        return $"{owner.gameObject.scene.name}/{uniqueId.id}";
    }

#if UNITY_EDITOR
    // Ids in use in the open scenes (scene path + id), used to detect duplicates
    static readonly Dictionary<string, UniqueId> registry = new Dictionary<string, UniqueId>();

    public void Regenerate()
    {
        id = Guid.NewGuid().ToString("N");
        SaveChange();
    }

    void Reset()
    {
        OnValidate();
    }

    void OnValidate()
    {
        if (Application.isPlaying)
        {
            return;
        }
        // Prefab assets (in the Project window or opened in prefab mode) never have an id,
        // otherwise every instance would inherit the same one
        if (PrefabUtility.IsPartOfPrefabAsset(this) || PrefabStageUtility.GetPrefabStage(gameObject) != null)
        {
            if (!string.IsNullOrEmpty(id))
            {
                id = "";
                EditorUtility.SetDirty(this);
            }
            return;
        }
        if (!gameObject.scene.IsValid())
        {
            return;
        }

        // Empty, or already used by another object of the same scene (e.g. a Ctrl+D copy)
        if (string.IsNullOrEmpty(id) || IsTakenByAnother())
        {
            Regenerate();
        }
        registry[RegistryKey()] = this;
    }

    bool IsTakenByAnother()
    {
        return registry.TryGetValue(RegistryKey(), out UniqueId other)
            && other != null && other != this && other.id == id && other.gameObject.scene == gameObject.scene;
    }

    string RegistryKey()
    {
        return $"{gameObject.scene.path}/{id}";
    }

    // Marks the change so it is saved with the scene. Done a frame later because the scene
    // can't be marked dirty from inside OnValidate while it is loading
    void SaveChange()
    {
        EditorApplication.delayCall += () =>
        {
            if (this == null)
            {
                return;
            }
            EditorUtility.SetDirty(this);
            // Without this, a prefab instance would go back to the prefab's (empty) value
            PrefabUtility.RecordPrefabInstancePropertyModifications(this);
            if (gameObject.scene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
        };
    }

    // Called from the OnValidate of the components that need an id (TestItem, PuzzleObject), so objects
    // that already existed in the scenes before this component get one without any manual setup
    public static void EnsureOn(Component owner)
    {
        if (Application.isPlaying || owner == null || !owner.gameObject.scene.IsValid() || PrefabUtility.IsPartOfPrefabAsset(owner))
        {
            return;
        }
        if (owner.GetComponent<UniqueId>() != null)
        {
            return;
        }
        // Components can't be added inside OnValidate
        EditorApplication.delayCall += () =>
        {
            if (owner != null && owner.GetComponent<UniqueId>() == null)
            {
                Undo.AddComponent<UniqueId>(owner.gameObject);
            }
        };
    }
#endif
}
