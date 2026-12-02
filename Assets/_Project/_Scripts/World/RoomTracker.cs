using System;
using System.Text.RegularExpressions;
using UnityEngine;

// Keeps track of which room this object is in. While crossing spots that belong to no room
// (passages, gaps) it keeps the last known room
public class RoomTracker : MonoBehaviour
{
    [Tooltip("Seconds between room checks")]
    [SerializeField] float checkInterval = 0.2f;
    [Tooltip("Shows the current room on screen")]
    [SerializeField] bool showDebug;
    [Tooltip("Font of the room name on screen (the game's MenuFont: Hauntress)")]
    [SerializeField] Font font;
    [SerializeField] int fontSize = 22;

    float nextCheckTime;
    GUIStyle style;
    GUIStyle shadowStyle;
    Room shownRoom;
    string shownName;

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

        if (CurrentRoom == null)
        {
            return;
        }
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { font = font, fontSize = fontSize };
            style.normal.textColor = Color.white;
            shadowStyle = new GUIStyle(style);
            shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
        }
        if (shownRoom != CurrentRoom)
        {
            shownRoom = CurrentRoom;
            // "LivingRoom" → "Living Room"
            shownName = Regex.Replace(CurrentRoom.name, "(?<=[a-z0-9])(?=[A-Z])", " ");
        }
        // Just the room's name, with a small drop shadow so it reads over any background
        var rect = new Rect(12f, 10f, 600f, fontSize * 1.6f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), shownName, shadowStyle);
        GUI.Label(rect, shownName, style);
    }
}
