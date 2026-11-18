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
        Return,
        // The player left its territory: waits at the passage they went out through
        Blocked
    }

    const float TurnSpeed = 360f;
    const float HomeStoppingDistance = 0.1f;
    // A passage's near side counts as reached at this distance, then the enemy heads across
    const float SideReachDistance = 0.6f;
    // Extra gap kept between the enemy's body and the passage frame when crossing
    const float PassageMargin = 0.05f;
    // Distance to the passage side that counts as arrived when blocked
    const float BorderArriveDistance = 0.3f;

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
    // The player is past a passage this enemy can't cross: it waits there until the player changes room
    bool heldAtBorder;
    Room heldTargetRoom;

    // Blocked state: passage the player left through and the side of it inside the territory
    Passage blockedPassage;
    Vector3 blockedSidePoint;
    bool blockedArrived;
    float blockedUntil;
    float nextBashTime;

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

    // Running coroutine walking across a link, so a door can cancel it
    Coroutine traversal;

    static readonly List<EnemyBrain> all = new();

    // Every active enemy (doors use it to stop at or push enemies in the doorway)
    public static IReadOnlyList<EnemyBrain> All => all;
    public EnemyData Data => data;
    public EnemyTerritory Territory => territory;
    public float BodyRadius => agent != null ? agent.radius : 0.5f;

    void OnEnable()
    {
        all.Add(this);
    }

    void OnDisable()
    {
        all.Remove(this);
    }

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

            // Without a history enemies can't tell where the player left; added here if the prefab lacks it
            if (player.GetComponent<PassageHistory>() == null)
            {
                player.gameObject.AddComponent<PassageHistory>();
            }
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
            traversal = StartCoroutine(TraverseLink());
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
            case State.Blocked:
                UpdateBlocked(seesPlayer);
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

        // Player in a room it can't enter: wait at the passage they left through
        Room playerRoom = RoomAt(lastKnownPosition);
        if (playerRoom != null && !CanEnter(playerRoom) && TryStartBlocked())
        {
            return;
        }

        if (heldAtBorder)
        {
            // Waits at the edge until the player moves to another room
            if (RoomAt(lastKnownPosition) == heldTargetRoom)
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

        if (!TravelTo(lastKnownPosition, data.attackRange * 0.8f, true))
        {
            // No allowed way toward the player: wait here
            HoldAtBorder();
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

    // Walks to the inner side of the passage the player last left the territory through, then
    // bashes it if it's a closed door (real damage only with permission) or just watches.
    // Never crosses. Goes home after borderWaitTime, chases again if the player comes back in
    void UpdateBlocked(bool seesPlayer)
    {
        Room playerRoom = RoomAt(lastKnownPosition);
        if (playerRoom == null || CanEnter(playerRoom))
        {
            EndBlocked();
            StartChase();
            return;
        }

        if (seesPlayer && InAttackRange())
        {
            EndBlocked();
            state = State.Attack;
            StopMoving();
            return;
        }

        if (!blockedArrived)
        {
            if (!TravelTo(blockedSidePoint, HomeStoppingDistance))
            {
                GoHome();
                return;
            }
            if (onFinalLeg && !agent.pathPending && agent.remainingDistance <= BorderArriveDistance)
            {
                blockedArrived = true;
                blockedUntil = Time.time + data.borderWaitTime;
                StopMoving();
            }
            return;
        }

        if (Time.time >= blockedUntil)
        {
            GoHome();
            return;
        }

        FaceTowards(seesPlayer ? player.transform.position : blockedPassage.transform.position);

        if (blockedPassage is Door door && !door.IsOpen && Time.time >= nextBashTime && door.TryStartBashing(this))
        {
            nextBashTime = Time.time + data.bashCooldown;
            door.Bash(this, CanUse(door) ? data.doorDamage : 0f);
        }
    }

    bool TryStartBlocked()
    {
        PassageHistory history = PassageHistory.Instance;
        if (history == null || Map.Instance == null || !history.TryGetLastExit(CanEnter, out PassageCrossing exit))
        {
            return false;
        }

        RoomConnection connection = Map.Instance.GetConnection(exit.passage);
        if (connection == null)
        {
            return false;
        }
        Transform side = connection.roomA == exit.fromRoom ? exit.passage.SideA : exit.passage.SideB;
        if (side == null)
        {
            return false;
        }

        state = State.Blocked;
        heldAtBorder = false;
        blockedPassage = exit.passage;
        blockedSidePoint = side.position;
        blockedArrived = false;
        return true;
    }

    void EndBlocked()
    {
        if (blockedPassage is Door door)
        {
            door.StopBashing(this);
        }
        blockedPassage = null;
        blockedArrived = false;
    }

    void HoldAtBorder()
    {
        heldAtBorder = true;
        heldTargetRoom = RoomAt(lastKnownPosition);
        StopMoving();
    }

    void GoHome()
    {
        EndBlocked();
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

    bool CanUse(Passage passage)
    {
        return passage.Allows(data);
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
    // Returns false when no allowed route exists. walkUpToForbidden: with no allowed route, still walk up to a
    // passage it may not use (chasing). Going home never does, or it would bash that passage forever
    bool TravelTo(Vector3 target, float stoppingDistance, bool walkUpToForbidden = false)
    {
        Map map = Map.Instance;
        Room targetRoom = RoomAt(target);
        if (map == null || currentRoom == null || targetRoom == null || targetRoom == currentRoom)
        {
            SetLeg(target, stoppingDistance, true);
            return true;
        }

        // Forbidden passages are avoided. With no other way it still walks up to one (and stops there)
        List<RoomConnection> route = map.FindRoute(currentRoom, targetRoom, CanEnter, true, CanUse);
        if (route == null && walkUpToForbidden)
        {
            route = map.FindRoute(currentRoom, targetRoom, CanEnter, true);
        }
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

    // A moving door leaf is shoving this enemy (same push as the player gets): it stops crossing, gets
    // moved by the leaf and picks its way again from there (opening or bashing the door like before)
    public void PushedByDoor(Door door, Vector3 displacement)
    {
        if (traversingLink)
        {
            if (traversal != null)
            {
                StopCoroutine(traversal);
                traversal = null;
            }
            door.Release(this);
            door.StopBashing(this);
            traversingLink = false;
        }

        Vector3 target = transform.position + displacement - Vector3.up * agent.baseOffset;
        if (TryFindPushLanding(door.transform, target, displacement, out Vector3 landing))
        {
            agent.Warp(landing);
        }
        StopMoving();
    }

    // The floor under the doorway is cut out of the NavMesh, so the nearest NavMesh point to a pushed
    // position can be back on the side the enemy came from. Lands on the side the push moves it to,
    // looking a bit further out from the doorway if needed
    bool TryFindPushLanding(Transform doorTransform, Vector3 target, Vector3 displacement, out Vector3 landing)
    {
        const float MaxExtra = 1.5f;
        const float Step = 0.25f;

        float targetSide = doorTransform.InverseTransformPoint(target).z;
        float side = Mathf.Sign(Mathf.Abs(targetSide) > 0.01f ? targetSide : Vector3.Dot(displacement, doorTransform.forward));

        for (float extra = 0f; extra <= MaxExtra; extra += Step)
        {
            Vector3 probe = target + doorTransform.forward * side * extra;
            if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 0.5f, agent.areaMask)
                && Mathf.Sign(doorTransform.InverseTransformPoint(hit.position).z) == side)
            {
                landing = hit.position;
                return true;
            }
        }

        landing = Vector3.zero;
        return false;
    }

    // Walks across a passage link by hand. Closed doors are opened or bashed first
    IEnumerator TraverseLink()
    {
        traversingLink = true;
        OffMeshLinkData link = agent.currentOffMeshLinkData;
        Component owner = link.owner as Component;
        Passage passage = owner != null ? owner.GetComponent<Passage>() : null;
        Door door = passage as Door;

        // A passage this enemy type may not use: bashes it if it's a closed door (no damage), never crosses
        if (passage != null && !CanUse(passage))
        {
            agent.Warp(transform.position);
            StopMoving();

            if (door != null && !door.IsOpen)
            {
                yield return BashDoor(door, 0f);
                traversingLink = false;
                GoHome();
                yield break;
            }

            traversingLink = false;
            RefuseCrossing();
            yield break;
        }

        // The other side is a room it can't enter: stay on this side
        Room endRoom = RoomAt(link.endPos);
        if (!CanEnter(endRoom))
        {
            agent.Warp(transform.position);
            StopMoving();
            traversingLink = false;
            RefuseCrossing();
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

        // Lines up at the entry first, then walks straight across, both kept inside the clear width
        // of the passage so the body never clips the frame
        Vector3 start = ClampToPassage(passage, link.startPos) + Vector3.up * agent.baseOffset;
        Vector3 end = ClampToPassage(passage, link.endPos) + Vector3.up * agent.baseOffset;
        yield return MoveStraight(start);
        yield return MoveStraight(end);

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

        yield return BashDoor(door, data.doorDamage);

        if (door.IsOpen)
        {
            // Forcing the door through counts as a fresh lead on the player
            lastSeenTime = Time.time;
        }
    }

    // Bashes the door until it opens or bashGiveUpTime runs out. Damage 0 = a door it may not go through
    IEnumerator BashDoor(Door door, float damage)
    {
        float giveUpTime = Time.time + data.bashGiveUpTime;
        float nextBashTime = Time.time;

        while (!door.IsOpen && Time.time < giveUpTime)
        {
            FaceTowards(door.transform.position);

            if (Time.time >= nextBashTime && door.TryStartBashing(this))
            {
                nextBashTime = Time.time + data.bashCooldown;
                door.Bash(this, damage);
            }
            yield return null;
        }

        door.StopBashing(this);
    }

    IEnumerator MoveStraight(Vector3 target)
    {
        while ((transform.position - target).sqrMagnitude > 0.0025f)
        {
            FaceTowards(target);
            transform.position = Vector3.MoveTowards(transform.position, target, agent.speed * Time.deltaTime);
            yield return null;
        }
    }

    // Pulls a link point sideways so the enemy's whole body fits through the passage
    // (link width minus the agent radius on each side)
    Vector3 ClampToPassage(Passage passage, Vector3 point)
    {
        if (passage == null || passage.Link == null)
        {
            return point;
        }

        Vector3 local = passage.transform.InverseTransformPoint(point);
        float halfClear = Mathf.Max(0f, passage.Link.width / 2f - agent.radius - PassageMargin);
        local.x = Mathf.Clamp(local.x, -halfClear, halfClear);
        return passage.transform.TransformPoint(local);
    }

    // Stops on this side of a passage: waits there while chasing, otherwise stays put
    void RefuseCrossing()
    {
        if (state == State.Chase)
        {
            HoldAtBorder();
        }
        else
        {
            state = State.Idle;
        }
    }
}
