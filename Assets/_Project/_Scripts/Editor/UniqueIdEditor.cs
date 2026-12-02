using UnityEditor;
using UnityEngine;

// Shows the id as read-only, with a button to generate a new one
[CustomEditor(typeof(UniqueId))]
public class UniqueIdEditor : Editor
{
    public override void OnInspectorGUI()
    {
        UniqueId uniqueId = (UniqueId)target;
        string id = uniqueId.Id;

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.TextField("Id", string.IsNullOrEmpty(id) ? "(none: prefab asset or not in a scene)" : id);
        }
        using (new EditorGUI.DisabledScope(Application.isPlaying || string.IsNullOrEmpty(id)))
        {
            if (GUILayout.Button("Generate new id"))
            {
                Undo.RecordObject(uniqueId, "Generate new id");
                uniqueId.Regenerate();
            }
        }
    }
}
