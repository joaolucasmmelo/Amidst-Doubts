using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Basic enemy behaviour: waits at its spot, chases the player on sight, goes through
// passages (bashing closed doors open) and attacks in range. Gives up and walks back
// home when the player has been out of sight for a while or got too far.
// Movement between rooms follows the room graph, only through rooms of its territory
[RequireComponent(typeof(NavMeshAgent), typeof(EnemyVision), typeof(EnemyHealth))]
[RequireComponent(typeof(EnemyTerritory))]
public class EnemyBrain : MonoBehaviour
{
    enum State
    {
        Idle,
        Chase,
        Attack,
        Return
    }

    const float TurnSpeed = 360f;
    const float HomeStoppingDistance = 0.1f;
    // A passage's near side counts as reached at this distance, then the enemy heads across
    const float SideReachDistance = 0.6f;

    [SerializeField] EnemyData data;
    [Tooltip("In Play, draws the state, room and current path in the Scene view (Gizmos on)")]
    [SerializeField] bool showDebug;

    NavMeshAgent agent;
    EnemyVision vision;
    EnemyTerritory territory;
    PlayerController player;
    Collider playerCollider;
    IDamageable playerDamageable;

    State state;
    Vector3 homePosition;
    Quaternion homeRotation;
    Vector3 lastKnownPosition;
    float lastSeenTime;
    float nextAttackTime;
    bool traversingLink;
    // The player is past a passage this enemy can't cross: it waits at the edge of its territory
    bool heldAtBorder;

    // Last room the enemy was seen in (kept while crossing spots without a room)
    Room currentRoom;
    bool insideTerritory = true;
    bool crossesZones;
    int borderArea = -1;
    int fullAreaMask;

    // Current walking leg: a passage side or the final target
    Vector3 legDestination;
    bool hasLeg;
    bool onFinalLeg;
    // Passage it already reached and is now heading across
    Passage crossing;

    public EnemyData Data => data;
    public EnemyTerritory Territory => territory;

    void Awake()
    {
        if (data == null)
        {
            Debug.LogError($"{name} has no EnemyData assigned", this);
            enabled = false;
            return;
        }

        agent = GetComponent<NavMeshAgent>();
        vision = GetComponent<EnemyVision>();
        vision.Setup(data);
        GetComponent<EnemyHealth>().Setup(data);

        // Enemies placed before territories existed don't have the component yet
        territory = GetComponent<EnemyTerritory>();
        if (territory == null)
        {
            territory = gameObject.AddComponent<EnemyTerritory>();
        }

        agent.speed = data.moveSpeed;
        // Links are traversed by hand so doors can be checked first
        agent.autoTraverseOffMeshLink = false;
    }

    void Start()
    {
        homePosition = transform.position;
        homeRotation = transform.rotation;

        // Spawned outside a manually set home room: home is that room's center instead
        Room home = territory.HomeRoom;
        Room spawnRoom = RoomAt(transform.position);
        if (home != null && spawnRoom != home
            && NavMesh.SamplePosition(home.GetSeedPoint(), out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            homePosition = hit.position;
        }

        fullAreaMask = agent.areaMask;
        borderArea = NavMesh.GetAreaFromName(Map.ZoneBorderArea);
        crossesZones = territory.CrossesZones();
        currentRoom = spawnRoom;
        insideTerritory = currentRoom == null || territory.Contains(currentRoom);
        ApplyAreaMask();

        player = FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            // The CharacterController is the player's real collider (the prefab also has a disabled capsule)
            playerCollider = player.GetComponent<CharacterController>();
            playerDamageable = player.GetComponent<IDamageable>();
        }

        if (!insideTerritory)
        {
            GoHome();
        }
    }

    void Update()
    {
        if (traversingLink)
        {
            return;
        }

        if (agent.isOnOffMeshLink)
        {
            StartCoroutine(TraverseLink());
            return;
        }

        UpdateCurrentRoom();

        bool seesPlayer = vision.CanSee(playerCollider);
        if (seesPlayer)
        {
            lastKnownPosition = player.transform.position;
            lastSeenTime = Time.time;
        }

        switch (state)
        {
            case State.Idle:
                UpdateIdle(seesPlayer);
                break;
            case State.Chase:
                UpdateChase(seesPlayer);
                break;
            case State.Attack:
                UpdateAttack(seesPlayer);
                break;
            case State.Return:
                UpdateReturn(seesPlayer);
                break;
        }
    }

    // ========================================================
    // STATES
    // ========================================================

    void UpdateIdle(bool seesPlayer)
    {
        if (seesPlayer && CanChase())
        {
            StartChase();
            return;
        }
        transform.rotation = Quaternion.RotateTowards(transform.rotation, homeRotation, TurnSpeed * Time.deltaTime);
    }

    void UpdateChase(bool seesPlayer)
    {
        if (seesPlayer && InAttackRange())
        {
            state = State.Attack;
            StopMoving();
            return;
        }

        if (LostInterest() || !CanChase())
        {
            GoHome();
            return;
        }

        if (heldAtBorder)
        {
            // Waits at the edge until the player comes back into a room it may enter
            if (!CanEnter(RoomAt(lastKnownPosition)))
            {
                StopMoving();
                if (seesPlayer)
                {
                    FaceTowards(player.transform.position);
                }
                return;
            }
            heldAtBorder = false;
        }

        if (!TravelTo(lastKnownPosition, data.attackRange * 0.8f))
        {
            // No allowed way toward the player: wait here
            heldAtBorder = true;
            StopMoving();
        }
    }

    void UpdateAttack(bool seesPlayer)
    {
        if (!seesPlayer || !InAttackRange())
        {
            StartChase();
            return;
        }

        FaceTowards(player.transform.position);

        if (Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + data.attackCooldown;
            playerDamageable?.TakeDamage(data.attackDamage);
        }
    }

    void UpdateReturn(bool seesPlayer)
    {
        if (seesPlayer && CanChase())
        {
            StartChase();
            return;
        }

        if (!TravelTo(homePosition, HomeStoppingDistance))
        {
            StopMoving();
            state = State.Idle;
            return;
        }

        if (onFinalLeg && !agent.pathPending && agent.remainingDistance <= HomeStoppingDistance)
        {
            StopMoving();
            state = State.Idle;
        }
    }

    void StartChase()
    {
        state = State.Chase;
    }

    void GoHome()
    {
        state = State.Return;
        heldAtBorder = false;
        if (!TravelTo(homePosition, HomeStoppingDistance))
        {
            Debug.LogWarning($"{name} found no allowed route home from '{(currentRoom != null ? currentRoom.name : "-")}'", this);
            StopMoving();
            state = State.Idle;
        }
    }

    bool InAttackRange()
    {
        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        return offset.magnitude <= data.attackRange;
    }

    bool LostInterest()
    {
        if (Time.time - lastSeenTime > data.loseInterestTime)
        {
            return true;
        }
        return (player.transform.position - transform.position).sqrMagnitude > data.giveUpDistance * data.giveUpDistance;
    }

    void FaceTowards(Vector3 point)
    {
        Vector3 direction = point - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
        {
            return;
        }
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), TurnSpeed * Time.deltaTime);
    }

    // ========================================================
    // TERRITORY
    // ========================================================

    static Room RoomAt(Vector3 point)
    {
        return Map.Instance != null ? Map.Instance.GetRoomAt(point) : null;
    }

    void UpdateCurrentRoom()
    {
        Room room = RoomAt(transform.position);
        if (room != null)
        {
            currentRoom = room;
        }

        bool inside = currentRoom == null || territory.Contains(currentRoom);
        if (inside != insideTerritory)
        {
            insideTerritory = inside;
            ApplyAreaMask();
        }
    }

    // Border links are hidden from enemies kept in one zone, except while they are outside
    // their territory and need any way back
    void ApplyAreaMask()
    {
        if (borderArea < 0)
        {
            return;
        }
        bool needsBorders = crossesZones || !insideTerritory;
        agent.areaMask = needsBorders ? fullAreaMask : fullAreaMask & ~(1 << borderArea);
    }

    // Inside its territory: only territory rooms. Outside it: anything not blocked, so it can
    // always walk back. The territory only stops it from leaving, never from coming back.
    // A spot without a room (prop tops, gaps) is always allowed
    bool CanEnter(Room room)
    {
        if (room == null)
        {
            return true;
        }
        return insideTerritory ? territory.Contains(room) : !territory.IsBlocked(room);
    }

    // Outside its territory it only chases a player that is in its territory or in its own room
    bool CanChase()
    {
        if (insideTerritory)
        {
            return true;
        }
        Room playerRoom = RoomAt(lastKnownPosition);
        return playerRoom == null || playerRoom == currentRoom || territory.Contains(playerRoom);
    }

    // ========================================================
    // MOVEMENT
    // ========================================================

    // Walks toward a point room by room, only through rooms it may enter. When the point is in a room
    // it can't enter, it walks up to the passage into that room (and the link check stops it there).
    // Returns false when no allowed route exists
    bool TravelTo(Vector3 target, float stoppingDistance)
    {
        Map map = Map.Instance;
        Room targetRoom = RoomAt(target);
        if (map == null || currentRoom == null || targetRoom == null || targetRoom == currentRoom)
        {
            SetLeg(target, stoppingDistance, true);
            return true;
        }

        List<RoomConnection> route = map.FindRoute(currentRoom, targetRoom, CanEnter, true);
        if (route == null || route.Count == 0)
        {
            return false;
        }

        RoomConnection next = route[0];
        bool fromSideA = next.roomA == currentRoom;
        Transform near = fromSideA ? next.passage.SideA : next.passage.SideB;
        Transform far = fromSideA ? next.passage.SideB : next.passage.SideA;

        // Reaches this side first, so the path can't sneak through a different passage.
        // Once reached it keeps heading across, even if it drifts a bit away from the side point
        if (crossing != next.passage)
        {
            Vector3 offset = near.position - transform.position;
            offset.y = 0f;
            if (offset.magnitude <= SideReachDistance)
            {
                crossing = next.passage;
            }
        }
        SetLeg(crossing == next.passage ? far.position : near.position, 0f, false);
        return true;
    }

    void SetLeg(Vector3 destination, float stoppingDistance, bool final)
    {
        onFinalLeg = final;
        agent.stoppingDistance = stoppingDistance;
        // Only repaths when the destination actually moved
        if (!hasLeg || (legDestination - destination).sqrMagnitude > 0.01f || (!agent.hasPath && !agent.pathPending))
        {
            legDestination = destination;
            hasLeg = true;
            agent.SetDestination(destination);
        }
    }

    void StopMoving()
    {
        hasLeg = false;
        crossing = null;
        onFinalLeg = false;
        agent.ResetPath();
    }

#if UNITY_EDITOR
    // Show Debug, in Play: state and room above the head, cyan = NavMesh path of the current leg,
    // sphere = leg destination (yellow = passage side, red = final target)
    void OnDrawGizmos()
    {
        if (!showDebug || !Application.isPlaying || agent == null)
        {
            return;
        }

        string roomName = currentRoom != null ? currentRoom.name : "-";
        string flags = (heldAtBorder ? " HELD" : "") + (insideTerritory ? "" : " OUTSIDE") + (traversingLink ? " LINK" : "");
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1.5f, $"{state}{flags}\n{roomName}", Map.LabelStyle(Color.cyan));

        if (!agent.hasPath)
        {
            return;
        }

        Vector3[] corners = agent.path.corners;
        Gizmos.color = Color.cyan;
        for (int i = 1; i < corners.Length; i++)
        {
            Gizmos.DrawLine(corners[i - 1] + Vector3.up * 0.1f, corners[i] + Vector3.up * 0.1f);
        }

        Gizmos.color = onFinalLeg ? Color.red : Color.yellow;
        Gizmos.DrawSphere(legDestination, 0.25f);
    }
#endif

    // ========================================================
    // PASSAGES
    // ========================================================

    // Walks across a passage link by hand. Closed doors are opened or bashed first
    IEnumerator TraverseLink()
    {
        traversingLink = true;
        OffMeshLinkData link = agent.currentOffMeshLinkData;
        Component owner = link.owner as Component;
        Door door = owner != null ? owner.GetComponent<Door>() : null;

        // The other side is a room it can't enter: stay on this side
        Room endRoom = RoomAt(link.endPos);
        if (!CanEnter(endRoom))
        {
            agent.Warp(transform.position);
            StopMoving();
            traversingLink = false;
            if (state == State.Chase)
            {
                heldAtBorder = true;
            }
            else
            {
                state = State.Idle;
            }
            yield break;
        }

        if (door != null)
        {
            yield return OpenDoor(door);

            if (!door.IsOpen)
            {
                // Gave up: leave the link and head back
                agent.Warp(transform.position);
                hasLeg = false;
                crossing = null;
                traversingLink = false;
                GoHome();
                yield break;
            }
            door.Hold(this);
        }

        Vector3 end = link.endPos + Vector3.up * agent.baseOffset;
        while ((transform.position - end).sqrMagnitude > 0.0025f)
        {
            FaceTowards(end);
            transform.position = Vector3.MoveTowards(transform.position, end, agent.speed * Time.deltaTime);
            yield return null;
        }

        agent.CompleteOffMeshLink();
        if (door != null)
        {
            door.Release(this);
        }
        // Next leg is picked from the new room
        if (endRoom != null)
        {
            currentRoom = endRoom;
        }
        hasLeg = false;
        crossing = null;
        traversingLink = false;
    }

    // Waits until the door is open: opens it directly if allowed, otherwise bashes it.
    // Stops trying after bashGiveUpTime
    IEnumerator OpenDoor(Door door)
    {
        if (data.Can(EnemyCapabilities.OpenDoors))
        {
            door.Hold(this);
            while (!door.IsOpen)
            {
                yield return null;
            }
            yield break;
        }

        float giveUpTime = Time.time + data.bashGiveUpTime;
        float nextBashTime = Time.time;

        while (!door.IsOpen && Time.time < giveUpTime)
        {
            FaceTowards(door.transform.position);

            if (Time.time >= nextBashTime && door.TryStartBashing(this))
            {
                nextBashTime = Time.time + data.bashCooldown;
                door.Bash(this, data.doorDamage);
            }
            yield return null;
        }

        door.StopBashing(this);

        if (door.IsOpen)
        {
            // Forcing the door through counts as a fresh lead on the player
            lastSeenTime = Time.time;
        }
    }
}
