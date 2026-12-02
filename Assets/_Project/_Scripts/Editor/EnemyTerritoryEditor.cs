using UnityEditor;

// Shows which room an empty Home Room field resolves to, and territory setup problems
[CustomEditor(typeof(EnemyTerritory))]
[CanEditMultipleObjects]
public class EnemyTerritoryEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        if (targets.Length > 1)
        {
            return;
        }

        EnemyTerritory territory = (EnemyTerritory)target;
        Room home = territory.HomeRoom;
        bool manualHome = serializedObject.FindProperty("homeRoom").objectReferenceValue != null;

        if (!manualHome)
        {
            if (home != null)
            {
                EditorGUILayout.HelpBox($"Home Room (auto): {home.name}", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox("Home Room (auto): none. The enemy is not standing on any room's floor, or the Map is not baked", MessageType.Warning);
            }
        }

        if (home == null)
        {
            return;
        }

        if (territory.IsBlocked(home))
        {
            EditorGUILayout.HelpBox($"Home Room '{home.name}' is in Blocked Rooms", MessageType.Error);
        }
        else if (!territory.Contains(home))
        {
            EditorGUILayout.HelpBox($"Home Room '{home.name}' is outside the territory (its zone is not in the Zones list)", MessageType.Warning);
        }

        Room spawn = territory.RoomHere();
        if (spawn != null && !territory.Contains(spawn))
        {
            EditorGUILayout.HelpBox($"Spawns outside its territory (in '{spawn.name}'): walks home on start", MessageType.Info);
        }
    }
}
