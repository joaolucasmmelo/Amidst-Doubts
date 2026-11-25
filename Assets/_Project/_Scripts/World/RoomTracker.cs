using System;
using UnityEngine;

// Keeps track of which room this object is in. While crossing spots that belong to no room
// (passages, gaps) it keeps the last known room
public class RoomTracker : MonoBehaviour
{
    [Tooltip("Seconds between room checks")]
    [SerializeField] float checkInterval = 0.2f;
    [Tooltip("Shows the current room on screen")]
    [SerializeField] bool showDebug;

    float nextCheckTime;

    public Room CurrentRoom { get; private set; }
    public Zone CurrentZone => CurrentRoom != null ? CurrentRoom.Zone : null;

    // Previous room (can be null), new room
    public event Action<Room, Room> RoomChanged;

    void Update()
    {
        if (Time.time < nextCheckTime || Map.Instance == null)
        {
            return;
        }
        nextCheckTime = Time.time + checkInterval;

        Room room = Map.Instance.GetRoomAt(transform.position);
        if (room != null && room != CurrentRoom)
        {
            Room previous = CurrentRoom;
            CurrentRoom = room;
            RoomChanged?.Invoke(previous, room);
        }
    }

    void OnGUI()
    {
        if (!showDebug)
        {
            return;
        }

        string roomName = CurrentRoom != null ? CurrentRoom.name : "-";
        string zoneName = CurrentZone != null ? CurrentZone.name : "-";
        GUI.Label(new Rect(10f, 10f, 400f, 25f), $"{name}: {roomName} ({zoneName})");
    }
}
