using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Marks a Room as a safe room: no enemy may ever enter it, whatever its territory says.
// Goes on the same object as the Room. An enemy chasing the player in here goes to the door they
// came through, waits there for its EnemyData.borderWaitTime without bashing it, then goes home
[DisallowMultipleComponent]
[RequireComponent(typeof(Room))]
public class SafeRoom : MonoBehaviour
{
#if UNITY_EDITOR
    // Label above the room in the Scene view, so safe rooms are easy to spot
    void OnDrawGizmos()
    {
        Room room = GetComponent<Room>();
        Vector3 point = room != null ? room.GetSeedPoint() : transform.position;
        Handles.Label(point + Vector3.up * 2.5f, "SAFE ROOM", Map.LabelStyle(new Color(0.4f, 0.9f, 1f)));
    }
#endif
}
