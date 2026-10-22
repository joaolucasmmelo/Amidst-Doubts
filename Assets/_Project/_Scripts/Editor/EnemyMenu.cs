using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Adds "GameObject > Amidst Doubts > Enemy (Capsule)": a placeholder enemy already wired up
public static class EnemyMenu
{
    [MenuItem("GameObject/Amidst Doubts/Enemy (Capsule)", false, 30)]
    static void CreateEnemy(MenuCommand command)
    {
        GameObject enemy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        enemy.name = "Enemy";
        GameObjectUtility.SetParentAndAlign(enemy, command.context as GameObject);
        if (command.context == null && SceneView.lastActiveSceneView != null)
        {
            enemy.transform.position = SceneView.lastActiveSceneView.pivot + Vector3.up;
        }

        // Small box on the front so the facing direction is visible
        GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
        nose.name = "Nose";
        Object.DestroyImmediate(nose.GetComponent<Collider>());
        nose.transform.SetParent(enemy.transform, false);
        nose.transform.localPosition = new Vector3(0f, 0.5f, 0.5f);
        nose.transform.localScale = new Vector3(0.3f, 0.15f, 0.3f);

        NavMeshAgent agent = enemy.AddComponent<NavMeshAgent>();
        // Capsule pivot is at its center, 1m above the feet
        agent.baseOffset = 1f;

        EnemyBrain brain = enemy.AddComponent<EnemyBrain>();

        // Uses the first EnemyData found in the project, if any
        string[] guids = AssetDatabase.FindAssets("t:EnemyData");
        if (guids.Length > 0)
        {
            EnemyData data = AssetDatabase.LoadAssetAtPath<EnemyData>(AssetDatabase.GUIDToAssetPath(guids[0]));
            SerializedObject serialized = new SerializedObject(brain);
            serialized.FindProperty("data").objectReferenceValue = data;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        Undo.RegisterCreatedObjectUndo(enemy, "Create Enemy");
        Selection.activeGameObject = enemy;
    }
}
