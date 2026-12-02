using System.Collections;
using UnityEngine;

// The boss's entrance, always the same: once the Padlock Key is in the inventory it waits (switched off) behind a
// door, and the moment the player sets foot on the ground floor (down the main stairs or any other way) it is
// switched on there, the door shut, and it charges: it bashes the door open (the break-in sound) and comes for them.
// Set up by Tools > Amidst Doubts > House > Setup Boss Ambush, on the Act 4 group
public class BossAmbush : MonoBehaviour
{
    [SerializeField] BossBrain boss;
    [Tooltip("The door it bursts through")]
    [SerializeField] Door door;
    [Tooltip("Room the player has to enter to set it off (any room on the ground floor also does, see below)")]
    [SerializeField] Room triggerRoom;
    [Tooltip("The player below this height (the ground floor) sets it off too")]
    [SerializeField] float groundFloorBelow = 1.6f;
    [Tooltip("Where it waits, just behind the door")]
    [SerializeField] Transform waitPoint;
    [Tooltip("Item that arms it (the Padlock Key)")]
    [SerializeField] ItemData key;

    const float CheckInterval = 0.15f;

    Inventory inventory;
    Transform player;
    float nextCheck;
    bool done;

    void Start()
    {
        inventory = FindFirstObjectByType<Inventory>();
        PlayerController controller = FindFirstObjectByType<PlayerController>();
        player = controller != null ? controller.transform : null;
        if (boss != null && boss.gameObject.activeSelf)
        {
            boss.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        if (done || Time.time < nextCheck || boss == null || player == null || Map.Instance == null)
        {
            return;
        }
        nextCheck = Time.time + CheckInterval;
        bool armed = key == null || (inventory != null && inventory.CountOf(key) > 0);
        // From the key on, the door stays shut and the Hollows leave it alone: the boss is the one to open it
        if (armed && door != null)
        {
            door.HeldShut = true;
            if (!door.IsClosed && !PlayerSees(door.transform.position))
            {
                door.SnapShut();
            }
        }
        bool downstairs = player.position.y < groundFloorBelow || Map.Instance.GetRoomAt(player.position) == triggerRoom;
        if (!armed || !downstairs)
        {
            return;
        }
        done = true;
        StartCoroutine(Burst());
    }

    [Tooltip("Hollows closer than this to the door or to the boss are taken away when it bursts in")]
    [SerializeField] float clearRadius = 5f;

    // Hollows near the door or where the boss waits would get in its way (or open the door first): they go.
    // The player is upstairs or just coming down, so none of this is seen
    void ClearHollowsAround()
    {
        Vector3 doorPoint = door != null ? door.transform.position : boss.transform.position;
        Vector3 bossPoint = waitPoint != null ? waitPoint.position : boss.transform.position;
        foreach (EnemyBrain hollow in FindObjectsByType<EnemyBrain>(FindObjectsSortMode.None))
        {
            Vector3 p = hollow.transform.position;
            if ((p - doorPoint).sqrMagnitude < clearRadius * clearRadius || (p - bossPoint).sqrMagnitude < clearRadius * clearRadius)
            {
                EnemyHealth health = hollow.GetComponent<EnemyHealth>();
                if (health == null || !health.IsDead)
                {
                    hollow.gameObject.SetActive(false);
                }
            }
        }
    }

    // The door's side away from where the boss waits, a step past it
    Vector3 FarSide()
    {
        Transform a = door.SideA, b = door.SideB;
        if (a == null || b == null)
        {
            return player.position;
        }
        Transform far = (a.position - boss.transform.position).sqrMagnitude > (b.position - boss.transform.position).sqrMagnitude ? a : b;
        Vector3 away = far.position - door.transform.position;
        away.y = 0f;
        return far.position + away.normalized * 1.2f;
    }

    // Rough line of sight from the player's eyes (so the door isn't seen snapping shut)
    bool PlayerSees(Vector3 point)
    {
        Camera view = Camera.main;
        if (view == null)
        {
            return false;
        }
        Vector3 local = view.transform.InverseTransformPoint(point);
        return local.z > 0f && local.magnitude < 12f && Mathf.Abs(local.x) < local.z * 1.2f;
    }

    IEnumerator Burst()
    {
        // The stage is set: door shut, nobody around it but the boss
        if (door != null)
        {
            door.HeldShut = true;
            door.SnapShut();
        }
        ClearHollowsAround();
        if (waitPoint != null)
        {
            boss.transform.SetPositionAndRotation(waitPoint.position, waitPoint.rotation);
        }
        boss.gameObject.SetActive(true);
        // Its own setup runs first (Awake, Start), then it charges
        yield return null;
        yield return null;
        // Straight through that door first, whichever way the player came down: then the usual chase
        boss.Ambush(door != null ? FarSide() : (Vector3?)null);
        // Once it's through, the door is an ordinary door again
        while (door != null && door.IsClosed && boss != null && boss.isActiveAndEnabled)
        {
            yield return null;
        }
        if (door != null)
        {
            door.HeldShut = false;
        }
    }
}
