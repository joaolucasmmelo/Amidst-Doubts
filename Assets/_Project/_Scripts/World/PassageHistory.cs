using System;
using System.Collections.Generic;
using UnityEngine;

// One time the player went through a passage
public struct PassageCrossing
{
    public Passage passage;
    public Room fromRoom;
    public Room toRoom;
    public float time;
}

// Remembers the last passages the player went through, so an enemy knows where the player
// left its territory. Goes on the player; crossings come from its RoomTracker
[RequireComponent(typeof(RoomTracker))]
public class PassageHistory : MonoBehaviour
{
    [Tooltip("How many crossings are kept")]
    [SerializeField] int capacity = 16;
    [Tooltip("Logs every crossing in the Console")]
    [SerializeField] bool logCrossings;

    readonly List<PassageCrossing> crossings = new();
    RoomTracker tracker;

    public static PassageHistory Instance { get; private set; }
    // Oldest first
    public IReadOnlyList<PassageCrossing> Crossings => crossings;

    void Awake()
    {
        Instance = this;
        tracker = GetComponent<RoomTracker>();
    }

    void OnEnable()
    {
        if (tracker == null)
        {
            tracker = GetComponent<RoomTracker>();
        }
        tracker.RoomChanged += OnRoomChanged;
    }

    void OnDisable()
    {
        tracker.RoomChanged -= OnRoomChanged;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // Most recent crossing from a room where inside is true to one where it is false
    public bool TryGetLastExit(Func<Room, bool> inside, out PassageCrossing exit)
    {
        for (int i = crossings.Count - 1; i >= 0; i--)
        {
            PassageCrossing crossing = crossings[i];
            if (crossing.passage != null && inside(crossing.fromRoom) && !inside(crossing.toRoom))
            {
                exit = crossing;
                return true;
            }
        }
        exit = default;
        return false;
    }

    void OnRoomChanged(Room previous, Room next)
    {
        if (previous == null || next == null || Map.Instance == null)
        {
            return;
        }

        // Rooms can share more than one passage: the one closest to the player is the one used
        Passage used = null;
        float bestDistance = float.MaxValue;
        foreach (RoomConnection connection in Map.Instance.GetConnections(previous))
        {
            if (connection.passage == null || connection.GetOtherRoom(previous) != next)
            {
                continue;
            }
            float distance = (connection.passage.transform.position - transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                used = connection.passage;
            }
        }

        // Not neighbours (teleport, missed check): nothing to record
        if (used == null)
        {
            return;
        }

        crossings.Add(new PassageCrossing { passage = used, fromRoom = previous, toRoom = next, time = Time.time });
        if (crossings.Count > capacity)
        {
            crossings.RemoveAt(0);
        }

        if (logCrossings)
        {
            Debug.Log($"Player crossed '{used.name}': {previous.name} -> {next.name}", used);
        }
    }
}
