using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A boss: patrols the rooms of its zones (walks to a room, looks around or stands there for a while, then picks
// another), has sharp senses (sees far and wide, feels the player close behind it, hears well and keeps tracking
// for a while after losing sight), chases the player through the map bashing closed doors open, and attacks with a
// heavy blow that costs several lives and throws the player back. Lost, it searches where the player went, then
// goes back to its patrol. Never goes into a safe room: the moment the player gets into one it goes back to patrolling.
// Shots on its weak point hurt more and make it reel (BossHealth, BossHitZone).
// Separate from the Hollow's EnemyBrain: it only shares the world systems (rooms, passages, doors, noise, save)
[RequireComponent(typeof(NavMeshAgent), typeof(BossHealth), typeof(BossMotor))]
public class BossBrain : MonoBehaviour
{
    enum State
    {
        Patrol,
        Chase,
        Attack,
        // Lost the player: checks where they were last seen, then the rooms they likely went to
        Search
    }

    enum PatrolStep
    {
        Walking,
        LookingAround,
        Pausing
    }

    // A passage's near side counts as reached at this distance, then it heads across
    const float SideReachDistance = 0.7f;
    // Extra gap kept between the body and the passage frame when crossing
    const float PassageMargin = 0.05f;
    // Slack added to the stopping distance when checking arrival
    const float ArriveSlack = 0.3f;
    const float PatrolStoppingDistance = 0.4f;
    const float SearchStoppingDistance = 0.6f;
    // How far it turns each way while looking around
    const float LookSweepAngle = 75f;
    // Most seconds it may take to reach a spot before giving up on it
    const float SpotTimeout = 25f;

    [SerializeField] BossData data;

    [Header("Patrol")]
    [Tooltip("Zones it patrols, visiting their rooms. Empty = the zone it's placed in")]
    [SerializeField] List<Zone> patrolZones = new();
    [Tooltip("Rooms also visited on patrol, outside those zones")]
    [SerializeField] List<Room> extraRooms = new();
    [Tooltip("Rooms of those zones it never visits on patrol (it still chases the player into them)")]
    [SerializeField] List<Room> skippedRooms = new();

    [Header("Chase")]
    [Tooltip("On = chases the player anywhere on the map (but safe rooms). Off = never leaves its patrol rooms")]
    [SerializeField] bool chaseOutsidePatrol = true;
    [Tooltip("Passages it never goes through (too small for it, or to keep it in an area). " +
             "Crouch and crawl passages and restricted ones are already off limits")]
    [SerializeField] List<Passage> blockedPassages = new();

    [Header("Debug")]
    [Tooltip("In Play, draws the state, room and current path in the Scene view (Gizmos on)")]
    [SerializeField] bool showDebug;

    NavMeshAgent agent;
    BossMotor motor;
    BossHealth health;
    BossAnimator bossAnimator;
    AudioSource voice;

    PlayerController player;
    Collider playerCollider;
    IDamageable playerDamageable;

    State state;
    Room currentRoom;
    readonly List<Room> patrolRooms = new();
    readonly HashSet<Room> patrolSet = new();
    readonly List<Room> recentRooms = new();

    // Patrol
    PatrolStep patrolStep;
    Room patrolRoom;
    Vector3 patrolSpot;
    float stepUntil;
    float spotDeadline;
    float lookBaseYaw;
    float lookStart;
    float lookDuration;
    Vector3 pauseFacing;

    // Senses
    Vector3 lastKnownPosition;
    Vector3 lastSeenVelocity;
    float lastSeenTime;
    float trackUntil;
    // Calm since this time (a roar on spotting the player only after a calm stretch)
    float calmSince;

    // Attack
    float attackStart;
    float attackLength;
    bool attackHit;
    float nextAttackTime;
    Vector3 strikeDirection;
    float lungeCovered;
    float staggerUntil;
    float nextStaggerTime;

    // Search
    Vector3 searchSpot;
    bool searchLooking;
    float searchLookStart;
    float searchBaseYaw;
    float searchDeadline;
    // This search is checking out a sound (never saw the player): no trail to follow, and it still counts as calm
    bool investigating;
    int searchRoomsLeft;
    bool searchGuessed;
    Room searchFromRoom;
    readonly HashSet<Room> searchedRooms = new();

    // Movement: current leg (a passage side or the final target) and the passage it's heading across
    Vector3 legDestination;
    bool hasLeg;
    bool onFinalLeg;
    Passage crossing;
    bool traversingLink;
    Coroutine traversal;
    Door crossingDoor;

    // Save: UniqueId key ("Scene/id"); wounds and position from the session (applied in Start)
    string saveKey;
    SavedEnemy restoredState;
    bool removedOnLoad;

    static readonly List<BossBrain> all = new();

    // Every active boss (noise and the ambience read it)
    public static IReadOnlyList<BossBrain> All => all;
    public BossData Data => data;
    // Result of this frame's vision check
    public bool SeesPlayer { get; private set; }
    public bool IsAttacking => state == State.Attack;

    void OnEnable()
    {
        all.Add(this);
    }

    void OnDisable()
    {
        all.Remove(this);
    }

    // Dead (BossRagdoll): lets go of the door it was crossing and stops thinking
    public void Die()
    {
        StopAllCoroutines();
        traversal = null;
        ReleaseDoor();
        traversingLink = false;
        enabled = false;
    }

    void Awake()
    {
        if (GetComponent<BossVoice>() == null)
        {
            gameObject.AddComponent<BossVoice>();
        }
        // Killed earlier in this session (or in the loaded save): gone before anything sees it
        saveKey = UniqueId.KeyOf(this);
        if (GameSession.IsEnemyDead(saveKey))
        {
            removedOnLoad = true;
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }

        if (data == null)
        {
            Debug.LogError($"{name} has no BossData assigned", this);
            enabled = false;
            return;
        }

        agent = GetComponent<NavMeshAgent>();
        // Links are crossed by hand so doors can be dealt with first
        agent.autoTraverseOffMeshLink = false;
        motor = GetComponent<BossMotor>();
        motor.Setup(data);
        motor.MoveSpeed = data.patrolSpeed;
        health = GetComponent<BossHealth>();
        health.Setup(data);
        // Wounds never heal: the saved health replaces the full health
        if (GameSession.TryGetEnemyState(saveKey, out restoredState))
        {
            health.Restore(restoredState);
        }
        health.Damaged += OnDamaged;
        health.Died += OnDied;
        bossAnimator = GetComponent<BossAnimator>();

        voice = GetComponent<AudioSource>();
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
        }
        voice.playOnAwake = false;
        voice.spatialBlend = 1f;
        voice.rolloffMode = AudioRolloffMode.Linear;
        voice.minDistance = 2f;
        voice.maxDistance = data.voiceDistance;
        voice.dopplerLevel = 0f;
    }

    void Start()
    {
        if (restoredState != null)
        {
            // Back where it was left, facing the same way (the patrol picks up from there)
            agent.Warp(restoredState.position);
            transform.rotation = restoredState.rotation;
            motor.ResetMotion();
        }

        currentRoom = RoomAt(transform.position);
        BuildPatrolRooms();

        player = FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            // The CharacterController is the player's real collider (the prefab also has a disabled capsule)
            playerCollider = player.GetComponent<CharacterController>();
            playerDamageable = player.GetComponent<IDamageable>();
            // Without a history it can't tell where the player went; added here if the prefab lacks it
            if (player.GetComponent<PassageHistory>() == null)
            {
                player.gameObject.AddComponent<PassageHistory>();
            }
        }

        calmSince = Time.time;
        StartPatrol();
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

        Room room = RoomAt(transform.position);
        if (room != null)
        {
            currentRoom = room;
        }

        bool seesPlayer = CanSeePlayer();
        if (seesPlayer)
        {
            Vector3 position = player.transform.position;
            if (SeesPlayer && Time.deltaTime > 0f)
            {
                Vector3 velocity = (position - lastKnownPosition) / Time.deltaTime;
                velocity.y = 0f;
                lastSeenVelocity = Vector3.Lerp(lastSeenVelocity, velocity, 0.2f);
            }
            else
            {
                lastSeenVelocity = Vector3.zero;
            }
            lastKnownPosition = position;
            lastSeenTime = Time.time;
            trackUntil = Time.time + data.trackingTime;
        }
        // A little cheating: out of sight it still knows where the player is for a while
        else if (Time.time < trackUntil && player != null)
        {
            lastKnownPosition = player.transform.position;
            lastSeenTime = Time.time;
        }
        SeesPlayer = seesPlayer;

        // The player made it into a safe room: drops everything (chase, search, even a blow on its way) and goes
        // back to its patrol right away. It forgets where they were: only seeing or hearing them out again restarts it
        if (state != State.Patrol && PlayerInSafeRoom())
        {
            trackUntil = 0f;
            SeesPlayer = false;
            StartPatrol();
            return;
        }

        // Reeling from a weak point hit: stands there
        if (Time.time < staggerUntil && state != State.Attack)
        {
            StopMoving();
            return;
        }

        switch (state)
        {
            case State.Patrol:
                UpdatePatrol(seesPlayer);
                break;
            case State.Chase:
                UpdateChase(seesPlayer);
                break;
            case State.Attack:
                UpdateAttack();
                break;
            case State.Search:
                UpdateSearch(seesPlayer);
                break;
        }

        // Checking out a sound still counts as calm: spotting the player there makes it roar
        if (state == State.Patrol || (state == State.Search && investigating))
        {
            if (calmSince < 0f)
            {
                calmSince = Time.time;
            }
        }
        else
        {
            calmSince = -1f;
        }
    }

    // ========================================================
    // PATROL
    // ========================================================

    // Patrol rooms: every room of the patrol zones (the zone it stands in when none are set) plus the extra rooms,
    // minus the skipped ones and safe rooms
    void BuildPatrolRooms()
    {
        patrolRooms.Clear();
        patrolSet.Clear();
        Map map = Map.Instance;
        if (map == null)
        {
            Debug.LogWarning($"{name}: no Map in the scene (Bake Map): it can't patrol rooms", this);
            return;
        }

        var zones = new List<Zone>(patrolZones);
        zones.RemoveAll(zone => zone == null);
        if (zones.Count == 0 && currentRoom != null && currentRoom.Zone != null)
        {
            zones.Add(currentRoom.Zone);
        }

        foreach (Room room in map.Rooms)
        {
            if (room != null && zones.Contains(room.Zone))
            {
                AddPatrolRoom(room);
            }
        }
        foreach (Room room in extraRooms)
        {
            AddPatrolRoom(room);
        }
        if (patrolRooms.Count == 0)
        {
            Debug.LogWarning($"{name}: no rooms to patrol (set Patrol Zones, or place it inside a zone)", this);
        }
    }

    void AddPatrolRoom(Room room)
    {
        if (room == null || room.IsSafeRoom || skippedRooms.Contains(room) || patrolSet.Contains(room))
        {
            return;
        }
        patrolRooms.Add(room);
        patrolSet.Add(room);
    }

    void StartPatrol()
    {
        ReleaseAttack();
        state = State.Patrol;
        motor.MoveSpeed = data.patrolSpeed;
        NextPatrolRoom();
    }

    void UpdatePatrol(bool seesPlayer)
    {
        if (seesPlayer && CanChase())
        {
            StartChase();
            return;
        }

        switch (patrolStep)
        {
            case PatrolStep.Walking:
                if (Time.time > spotDeadline || !TravelTo(patrolSpot, PatrolStoppingDistance))
                {
                    // Can't get there (blocked door it gave up on, no route): somewhere else then
                    NextPatrolRoom();
                    return;
                }
                if (Arrived())
                {
                    ArriveInRoom();
                }
                break;

            case PatrolStep.LookingAround:
            {
                // Looks one way, the other and back over the time, like taking in the room
                float t = (Time.time - lookStart) / Mathf.Max(0.1f, lookDuration);
                if (t >= 1f)
                {
                    NextPatrolRoom();
                    return;
                }
                Quaternion look = Quaternion.Euler(0f, lookBaseYaw + LookSweepAngle * Mathf.Sin(t * Mathf.PI * 2f), 0f);
                motor.FaceDirection(look * Vector3.forward);
                break;
            }

            case PatrolStep.Pausing:
                if (Time.time >= stepUntil)
                {
                    NextPatrolRoom();
                    return;
                }
                motor.FaceDirection(pauseFacing);
                break;
        }
    }

    // Stops in the room: looks around or just stands there, for a random while
    void ArriveInRoom()
    {
        StopMoving();
        if (Random.value < data.lookAroundChance)
        {
            patrolStep = PatrolStep.LookingAround;
            lookStart = Time.time;
            lookDuration = RandomRange(data.lookAroundTime);
            lookBaseYaw = transform.eulerAngles.y;
        }
        else
        {
            patrolStep = PatrolStep.Pausing;
            stepUntil = Time.time + RandomRange(data.pauseTime);
            // Faces somewhere a bit off from where it came in, like stopping to listen
            pauseFacing = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * transform.forward;
        }
    }

    // Picks the next room: not the one it's in nor the last few, reachable. With a single room it wanders inside it
    void NextPatrolRoom()
    {
        patrolStep = PatrolStep.Walking;
        spotDeadline = Time.time + SpotTimeout;

        if (patrolRooms.Count == 0)
        {
            // No map or rooms: stays where it is
            patrolStep = PatrolStep.Pausing;
            stepUntil = Time.time + RandomRange(data.pauseTime);
            pauseFacing = transform.forward;
            StopMoving();
            return;
        }

        var options = new List<Room>();
        foreach (Room room in patrolRooms)
        {
            if (room != currentRoom && !recentRooms.Contains(room) && Reachable(room))
            {
                options.Add(room);
            }
        }
        if (options.Count == 0)
        {
            foreach (Room room in patrolRooms)
            {
                if (room != currentRoom && Reachable(room))
                {
                    options.Add(room);
                }
            }
        }

        patrolRoom = options.Count > 0 ? options[Random.Range(0, options.Count)] : currentRoom;
        if (patrolRoom == null)
        {
            patrolRoom = patrolRooms[0];
        }
        patrolSpot = RandomSpotIn(patrolRoom);

        recentRooms.Remove(patrolRoom);
        recentRooms.Add(patrolRoom);
        while (recentRooms.Count > Mathf.Max(0, data.recentRoomMemory))
        {
            recentRooms.RemoveAt(0);
        }
    }

    bool Reachable(Room room)
    {
        Map map = Map.Instance;
        if (map == null || currentRoom == null || room == currentRoom)
        {
            return true;
        }
        return map.FindRoute(currentRoom, room, CanEnter, true, CanUse) != null;
    }

    // A walkable spot in the room, somewhere around its center (a different one each visit)
    Vector3 RandomSpotIn(Room room)
    {
        Vector3 center = RoomPoint(room);
        for (int i = 0; i < 8; i++)
        {
            Vector2 offset = Random.insideUnitCircle * data.roomSpotSpread;
            Vector3 probe = center + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 1f, agent.areaMask) && RoomAt(hit.position) == room)
            {
                return hit.position;
            }
        }
        return center;
    }

    static float RandomRange(Vector2 range)
    {
        return Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));
    }

    // ========================================================
    // CHASE
    // ========================================================

    void StartChase()
    {
        bool fromCalm = calmSince >= 0f && Time.time - calmSince > 3f;
        state = State.Chase;
        motor.MoveSpeed = data.chaseSpeed;
        if (fromCalm)
        {
            PlayVoice(data.roars);
        }
    }

    void UpdateChase(bool seesPlayer)
    {
        if (player == null)
        {
            StartPatrol();
            return;
        }

        if (seesPlayer && InAttackRange())
        {
            if (Time.time >= nextAttackTime && FacesPlayer())
            {
                StartAttack();
                return;
            }
            // Close enough: turns to face the player (and waits for the cooldown) before striking
            StopMoving();
            motor.FacePoint(player.transform.position);
            return;
        }

        // Out of sight for a while: go look for them
        if (!seesPlayer && Time.time - lastSeenTime > data.loseInterestTime)
        {
            StartSearch();
            return;
        }

        if (!CanChase())
        {
            // The player is where it can't go: looks for them around there instead
            StartSearch();
            return;
        }
        if (!TravelTo(lastKnownPosition, data.attackRange * 0.8f))
        {
            // No way over there (a passage it can't use): stares them down while it sees them, then searches
            if (seesPlayer)
            {
                StopMoving();
                motor.FacePoint(player.transform.position);
                return;
            }
            StartSearch();
            return;
        }

        // Reached the last spot the player was known at and they're gone: search from here
        if (!seesPlayer && Arrived())
        {
            StartSearch();
        }
    }

    // Chases a player in a room it may enter (never a safe room; never outside the patrol rooms when it may not leave them)
    bool CanChase()
    {
        if (PlayerInSafeRoom())
        {
            return false;
        }
        Room playerRoom = RoomAt(lastKnownPosition);
        return playerRoom == null || CanEnter(playerRoom);
    }

    // ========================================================
    // SEARCH
    // ========================================================

    // Walks to where the player was last known and looks around. Then checks searchRooms rooms: first the one the
    // player went into right after being lost (passage history), else the neighbour they were heading toward, then
    // other unchecked neighbours. Sees the player = chase again. Nothing left = back to the patrol
    void StartSearch()
    {
        state = State.Search;
        investigating = false;
        motor.MoveSpeed = data.searchSpeed;
        searchedRooms.Clear();
        searchRoomsLeft = Mathf.Max(0, data.searchRooms);
        searchGuessed = false;
        searchFromRoom = RoomAt(lastKnownPosition);
        if (searchFromRoom == null)
        {
            searchFromRoom = currentRoom;
        }
        if (searchFromRoom != null)
        {
            searchedRooms.Add(searchFromRoom);
        }
        // A spot it may not go to (a safe room): starts guessing from its own side
        BeginSearchSpot(searchFromRoom != null && !CanEnter(searchFromRoom) ? transform.position : lastKnownPosition);
    }

    void UpdateSearch(bool seesPlayer)
    {
        if (seesPlayer && CanChase())
        {
            StartChase();
            return;
        }

        if (!searchLooking)
        {
            if (Time.time > searchDeadline || !TravelTo(searchSpot, SearchStoppingDistance))
            {
                NextSearchSpot();
                return;
            }
            if (Arrived())
            {
                StopMoving();
                searchLooking = true;
                searchLookStart = Time.time;
                searchBaseYaw = transform.eulerAngles.y;
            }
            return;
        }

        float t = (Time.time - searchLookStart) / Mathf.Max(0.1f, data.searchLookTime);
        if (t >= 1f)
        {
            NextSearchSpot();
            return;
        }
        Quaternion look = Quaternion.Euler(0f, searchBaseYaw + LookSweepAngle * Mathf.Sin(t * Mathf.PI * 2f), 0f);
        motor.FaceDirection(look * Vector3.forward);
    }

    void BeginSearchSpot(Vector3 spot)
    {
        searchSpot = spot;
        searchLooking = false;
        searchDeadline = Time.time + SpotTimeout;
    }

    void NextSearchSpot()
    {
        if (searchRoomsLeft <= 0 || searchFromRoom == null || Map.Instance == null)
        {
            StartPatrol();
            return;
        }

        bool firstGuess = !searchGuessed;
        searchGuessed = true;

        if (firstGuess && !investigating && TryGetTrail(out PassageCrossing trail) && CanEnter(trail.toRoom) && CanUse(trail.passage)
            && !searchedRooms.Contains(trail.toRoom))
        {
            VisitSearchRoom(trail.toRoom);
            return;
        }

        RoomConnection next = PickSearchConnection(firstGuess);
        if (next == null)
        {
            StartPatrol();
            return;
        }
        VisitSearchRoom(next.GetOtherRoom(searchFromRoom));
    }

    void VisitSearchRoom(Room room)
    {
        searchRoomsLeft--;
        searchedRooms.Add(room);
        searchFromRoom = room;
        BeginSearchSpot(RandomSpotIn(room));
    }

    // The player went from the room they were lost in through a passage shortly after being lost
    bool TryGetTrail(out PassageCrossing trail)
    {
        trail = default;
        PassageHistory history = PassageHistory.Instance;
        if (history == null)
        {
            return false;
        }
        // Oldest first: the first crossing after being lost is the one out of that room
        IReadOnlyList<PassageCrossing> crossings = history.Crossings;
        for (int i = 0; i < crossings.Count; i++)
        {
            PassageCrossing crossing = crossings[i];
            if (crossing.passage != null && crossing.toRoom != null && crossing.fromRoom == searchFromRoom
                && crossing.time >= lastSeenTime - 0.5f && crossing.time <= lastSeenTime + data.trailTime)
            {
                trail = crossing;
                return true;
            }
        }
        return false;
    }

    // Unchecked neighbour it may go to. The first guess favours the passage the player was heading toward
    RoomConnection PickSearchConnection(bool firstGuess)
    {
        Vector3 heading = firstGuess && lastSeenVelocity.sqrMagnitude > 0.25f ? lastSeenVelocity.normalized : Vector3.zero;
        RoomConnection best = null;
        float bestScore = float.MinValue;

        foreach (RoomConnection connection in Map.Instance.GetConnections(searchFromRoom))
        {
            if (connection.passage == null)
            {
                continue;
            }
            Room other = connection.GetOtherRoom(searchFromRoom);
            if (other == null || searchedRooms.Contains(other) || !CanEnter(other) || !CanUse(connection.passage))
            {
                continue;
            }
            float score = Random.value;
            if (heading != Vector3.zero)
            {
                Vector3 toPassage = connection.passage.transform.position - lastKnownPosition;
                toPassage.y = 0f;
                if (toPassage.sqrMagnitude > 0.01f)
                {
                    score += 2f * Vector3.Dot(toPassage.normalized, heading);
                }
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = connection;
            }
        }
        return best;
    }

    // ========================================================
    // ATTACK
    // ========================================================

    // A heavy blow on the Attack clip. Aim: stops and keeps turning toward the player. Then the direction locks and
    // during the hit window it steps forward; the blow hits if the player is within reach and inside the hit angle
    // (stepping aside or back in time dodges it). It plays to the end of the clip, then chases again
    void StartAttack()
    {
        state = State.Attack;
        StopMoving();
        attackStart = Time.time;
        attackHit = false;
        lungeCovered = 0f;
        float clip = data.attackDuration > 0f ? data.attackDuration : bossAnimator != null ? bossAnimator.AttackClipLength : 0f;
        attackLength = clip > 0f ? clip : data.attackHitEnd + 0.8f;
        if (bossAnimator != null)
        {
            bossAnimator.PlayAttack(data.attackClipSpeed);
        }
        // The roar it woke up with (when no attack grunts are set on the BossData)
        PlayVoice(data.attackGrunts, Sounds.BossRoar);
    }

    void UpdateAttack()
    {
        // Clip time: the numbers in BossData follow the clip's playback speed
        float t = (Time.time - attackStart) * Mathf.Max(0.05f, data.attackClipSpeed);

        if (t < data.attackAimTime)
        {
            if (player != null)
            {
                motor.FacePoint(player.transform.position);
            }
            strikeDirection = Flat(transform.forward).normalized;
            return;
        }

        if (t >= data.attackHitStart && t <= data.attackHitEnd)
        {
            // Steps into the blow over the hit window
            float window = Mathf.Max(0.01f, data.attackHitEnd - data.attackHitStart);
            float covered = data.attackLunge * Mathf.SmoothStep(0f, 1f, (t - data.attackHitStart) / window);
            float step = covered - lungeCovered;
            lungeCovered = covered;
            if (step > 0f)
            {
                motor.Nudge(strikeDirection * step);
            }
            if (!attackHit && PlayerInHitZone())
            {
                attackHit = true;
                HitPlayer();
            }
        }

        if (t >= attackLength)
        {
            nextAttackTime = Time.time + data.attackCooldown;
            ReleaseAttack();
            state = State.Chase;
            motor.MoveSpeed = data.chaseSpeed;
        }
    }

    bool PlayerInHitZone()
    {
        if (player == null || PlayerInSafeRoom())
        {
            return false;
        }
        Vector3 toPlayer = Flat(player.transform.position - transform.position);
        return toPlayer.magnitude <= data.attackReach
            && (toPlayer.sqrMagnitude < 0.0001f || Vector3.Angle(strikeDirection, toPlayer) <= data.attackHitAngle)
            && !SolidBetween(Eye, PlayerCenter());
    }

    // Several lives at once, and the player is thrown back
    void HitPlayer()
    {
        if (playerDamageable != null)
        {
            for (int i = 0; i < Mathf.Max(1, data.livesPerHit); i++)
            {
                playerDamageable.TakeDamage(1f);
            }
        }
        if (player != null && data.hitPushDistance > 0f)
        {
            Vector3 away = Flat(player.transform.position - transform.position);
            Vector3 direction = away.sqrMagnitude > 0.0001f ? away.normalized : strikeDirection;
            StartCoroutine(PushPlayer(direction * data.hitPushDistance, Mathf.Max(0.01f, data.hitPushTime)));
        }
    }

    // Throws the player back over a short time, easing out (moves through their controller, so walls stop it)
    IEnumerator PushPlayer(Vector3 total, float duration)
    {
        float done = 0f;
        float elapsed = 0f;
        while (elapsed < duration && player != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float reach = 1f - (1f - t) * (1f - t);
            player.PushBy(total * (reach - done));
            done = reach;
            yield return null;
        }
    }

    // Leaves the attack clip (attack over, cut short, or another state taking over)
    void ReleaseAttack()
    {
        if (bossAnimator != null)
        {
            bossAnimator.EndAttack();
        }
    }

    bool InAttackRange()
    {
        if (player == null || PlayerInSafeRoom())
        {
            return false;
        }
        return Flat(player.transform.position - transform.position).magnitude <= data.attackRange;
    }

    // Body already turned toward the player (it must aim before it strikes)
    bool FacesPlayer()
    {
        Vector3 toPlayer = Flat(player.transform.position - transform.position);
        return toPlayer.sqrMagnitude < 0.0001f || Vector3.Angle(transform.forward, toPlayer) <= 30f;
    }

    // ========================================================
    // SENSES
    // ========================================================

    Vector3 Eye => transform.position + Vector3.up * (data.eyeHeight - agent.baseOffset);

    Vector3 PlayerCenter()
    {
        return playerCollider != null ? playerCollider.bounds.center : player.transform.position;
    }

    // In the vision cone (or close enough to feel them behind it) with a clear line to the body or the head
    bool CanSeePlayer()
    {
        if (player == null || playerCollider == null || !playerCollider.enabled)
        {
            return false;
        }
        Vector3 eye = Eye;
        Bounds bounds = playerCollider.bounds;
        Vector3 center = bounds.center;
        Vector3 toPlayer = center - eye;
        float distance = toPlayer.magnitude;
        if (distance > data.viewDistance)
        {
            return false;
        }
        bool close = Flat(toPlayer).magnitude <= data.senseRadius;
        if (!close && Vector3.Angle(transform.forward, Flat(toPlayer)) > data.viewAngle / 2f)
        {
            return false;
        }
        Vector3 head = new Vector3(center.x, bounds.max.y - 0.15f, center.z);
        return ClearLine(eye, center) || ClearLine(eye, head);
    }

    // Nothing solid between the eye and the point but the player (its own body doesn't count)
    bool ClearLine(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        int count = Physics.RaycastNonAlloc(from, offset.normalized, sightHits, offset.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = sightHits[i].collider;
            if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(player.transform))
            {
                continue;
            }
            return false;
        }
        return true;
    }

    readonly RaycastHit[] sightHits = new RaycastHit[16];

    // Something solid between two points (walls, door leaves); bodies don't count
    bool SolidBetween(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        int count = Physics.RaycastNonAlloc(from, offset.normalized, sightHits, offset.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = sightHits[i].collider;
            if (hit.transform.IsChildOf(transform) || hit.GetComponentInParent<PlayerController>() != null
                || hit.GetComponentInParent<EnemyBrain>() != null || hit.GetComponentInParent<BossBrain>() != null)
            {
                continue;
            }
            return true;
        }
        return false;
    }

    // A noise of the player (footsteps, a shot) within this radius of where it was made (Noise.Emit). Through walls
    // it carries only part of the way; some noises (shots) only within the same room
    public void Hear(Vector3 position, float radius, bool sameRoomOnly = false)
    {
        if (!enabled || data == null || health == null || health.IsDead)
        {
            return;
        }
        if (sameRoomOnly)
        {
            // Sharper than the Hollow: it also hears it from the next rooms (BossData.hearingRoomReach)
            Room noiseRoom = RoomAt(position);
            if (noiseRoom != null && currentRoom != null && !WithinRooms(currentRoom, noiseRoom, data.hearingRoomReach))
            {
                return;
            }
        }
        float range = radius * data.hearing;
        Vector3 ears = Eye;
        float distance = Vector3.Distance(ears, position);
        if (distance > range)
        {
            return;
        }
        if (distance > range * data.hearingThroughWalls && SolidBetween(ears, position))
        {
            return;
        }
        if (showDebug)
        {
            Debug.Log($"[{name}] heard a noise {distance:F1} m away (range {range:F1} m)", this);
        }
        Investigate(position);
    }

    // Scripted start (BossAmbush): it knows exactly where the player is and charges, bashing through what's in
    // the way. Called a frame after it's switched on, once its own setup has run
    // target: where it charges first (the far side of the door it bursts through); it chases the player from there
    public void Ambush(Vector3? target = null)
    {
        if (health == null || health.IsDead)
        {
            return;
        }
        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
        }
        if (player == null)
        {
            return;
        }
        lastKnownPosition = target ?? player.transform.position;
        lastSeenVelocity = Vector3.zero;
        lastSeenTime = Time.time;
        StartChase();
    }

    // Heard something (a noise, a shot going by): it doesn't know where the player is, only where the sound came
    // from. Calm or searching, it goes to that spot, looks around and checks the rooms nearby (no cheating, no trail).
    // Already chasing, the sound is just a fresh lead on where they went
    void Investigate(Vector3 position)
    {
        if (PlayerInSafeRoom())
        {
            return;
        }
        Room room = RoomAt(position);
        if (room != null && !CanEnter(room))
        {
            return;
        }
        if (state == State.Chase || state == State.Attack)
        {
            if (!SeesPlayer)
            {
                lastKnownPosition = position;
                lastSeenTime = Time.time;
            }
            return;
        }
        lastKnownPosition = position;
        lastSeenVelocity = Vector3.zero;
        StartSearch();
        investigating = true;
    }

    // A player's shot from one point to where it landed (PlayerShooting): every boss it passes or lands close to
    // knows where the shooter is, however far away they are or whatever room they're in
    public static void NoticeShot(Vector3 from, Vector3 to)
    {
        for (int i = all.Count - 1; i >= 0; i--)
        {
            all[i].NoticeShotNear(from, to);
        }
    }

    void NoticeShotNear(Vector3 from, Vector3 to)
    {
        if (!enabled || data == null || health == null || health.IsDead || data.shotNoticeRadius <= 0f)
        {
            return;
        }
        // Closest point of the shot's line to the middle of the body
        Vector3 body = transform.position + Vector3.up * (data.eyeHeight * 0.55f - agent.baseOffset);
        Vector3 line = to - from;
        float t = line.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(body - from, line) / line.sqrMagnitude) : 0f;
        if ((from + line * t - body).sqrMagnitude > data.shotNoticeRadius * data.shotNoticeRadius)
        {
            return;
        }
        if (showDebug)
        {
            Debug.Log($"[{name}] a shot went by {Vector3.Distance(from + line * t, body):F1} m away", this);
        }
        // Goes to where the shot came from (the player may have moved since)
        Investigate(from);
    }

    // The room is this many connections away or fewer
    static bool WithinRooms(Room from, Room to, int steps)
    {
        if (from == to)
        {
            return true;
        }
        if (steps <= 0 || Map.Instance == null)
        {
            return false;
        }
        var seen = new HashSet<Room> { from };
        var frontier = new List<Room> { from };
        for (int i = 0; i < steps && frontier.Count > 0; i++)
        {
            var next = new List<Room>();
            foreach (Room room in frontier)
            {
                foreach (RoomConnection connection in Map.Instance.GetConnections(room))
                {
                    Room other = connection.GetOtherRoom(room);
                    if (other == null || !seen.Add(other))
                    {
                        continue;
                    }
                    if (other == to)
                    {
                        return true;
                    }
                    next.Add(other);
                }
            }
            frontier = next;
        }
        return false;
    }

    // Knows where the player is (it was hit: it feels where the shot came from): tracks them for a while and goes after them if it may
    void Alert(Vector3 position)
    {
        lastKnownPosition = position;
        lastSeenTime = Time.time;
        trackUntil = Mathf.Max(trackUntil, Time.time + data.trackingTime);
        if ((state == State.Patrol || state == State.Search) && CanChase())
        {
            StartChase();
        }
    }

    // ========================================================
    // DAMAGE AND DEATH
    // ========================================================

    // Being shot gives the shooter away. A weak point hit makes it reel (not too often): an attack still being aimed is lost
    void OnDamaged(float damage, Vector3 point, Vector3 direction, bool weakPoint)
    {
        if (player != null)
        {
            Alert(player.transform.position);
        }
        if (!weakPoint || data.weakPointStagger <= 0f || Time.time < nextStaggerTime || health.IsDead)
        {
            return;
        }
        nextStaggerTime = Time.time + data.staggerCooldown;
        staggerUntil = Time.time + data.weakPointStagger;
        if (state == State.Attack)
        {
            float t = (Time.time - attackStart) * Mathf.Max(0.05f, data.attackClipSpeed);
            if (t < data.attackHitStart)
            {
                ReleaseAttack();
                nextAttackTime = Time.time + data.attackCooldown;
                state = State.Chase;
                motor.MoveSpeed = data.chaseSpeed;
            }
        }
        StopMoving();
    }

    void OnDied(Vector3 point, Vector3 direction)
    {
        GameSession.MarkEnemyDead(saveKey);
    }

    // ========================================================
    // SAVE
    // ========================================================

    // Leaving the scene alive: its state goes to the session (not while a save is being loaded)
    void OnDestroy()
    {
        if (IsTracked() && GameSession.SavesOnUnload(gameObject))
        {
            GameSession.SetEnemyState(CaptureState());
        }
    }

    // Saving to a file while the scene runs
    public void WriteLiveState(SaveFile file)
    {
        if (IsTracked())
        {
            file.SetEnemy(CaptureState());
        }
    }

    bool IsTracked()
    {
        return saveKey != null && !removedOnLoad && health != null && !health.IsDead;
    }

    SavedEnemy CaptureState()
    {
        var saved = new SavedEnemy
        {
            key = saveKey,
            position = transform.position,
            rotation = transform.rotation
        };
        health.WriteTo(saved);
        return saved;
    }

#if UNITY_EDITOR
    // Bosses placed in a scene get a UniqueId (save the scene afterwards)
    void OnValidate()
    {
        UniqueId.EnsureOn(this);
    }
#endif

    // ========================================================
    // ROOMS
    // ========================================================

    static Room RoomAt(Vector3 point)
    {
        return Map.Instance != null ? Map.Instance.GetRoomAt(point) : null;
    }

    // Never a safe room. When it may not leave its patrol, only patrol rooms (any room is fine to walk back from outside)
    bool CanEnter(Room room)
    {
        if (room == null)
        {
            return true;
        }
        if (room.IsSafeRoom)
        {
            return false;
        }
        if (chaseOutsidePatrol || patrolSet.Count == 0)
        {
            return true;
        }
        bool inside = currentRoom == null || patrolSet.Contains(currentRoom);
        return !inside || patrolSet.Contains(room);
    }

    // Plain walk-through passages only (no crouch or crawl holes, nothing restricted or blocked for it), never into a safe room
    bool CanUse(Passage passage)
    {
        return passage != null && passage.Traversal == TraversalType.Walk && !passage.IsRestricted
            && !blockedPassages.Contains(passage) && !LeadsToSafeRoom(passage);
    }

    static bool LeadsToSafeRoom(Passage passage)
    {
        if (passage == null || Map.Instance == null)
        {
            return false;
        }
        RoomConnection connection = Map.Instance.GetConnection(passage);
        return connection != null
            && ((connection.roomA != null && connection.roomA.IsSafeRoom) || (connection.roomB != null && connection.roomB.IsSafeRoom));
    }

    bool PlayerInSafeRoom()
    {
        if (player == null)
        {
            return false;
        }
        Room room = RoomAt(player.transform.position);
        return room != null && room.IsSafeRoom;
    }

    // A walkable point inside the room (its seed can be mid-air at the center of its colliders)
    Vector3 RoomPoint(Room room)
    {
        Vector3 seed = room.GetSeedPoint();
        if (NavMesh.SamplePosition(seed, out NavMeshHit hit, 3f, NavMesh.AllAreas) && RoomAt(hit.position) == room)
        {
            return hit.position;
        }
        return seed;
    }

    // ========================================================
    // MOVEMENT
    // ========================================================

    // Walks toward a point room by room, only through rooms and passages it may use: first to the near side of the
    // next passage (so the path can't sneak through another one), then across. False when there's no way there
    bool TravelTo(Vector3 target, float stoppingDistance)
    {
        Map map = Map.Instance;
        Room targetRoom = RoomAt(target);
        if (map == null || currentRoom == null || targetRoom == null || targetRoom == currentRoom)
        {
            SetLeg(target, stoppingDistance, true);
            return true;
        }

        List<RoomConnection> route = map.FindRoute(currentRoom, targetRoom, CanEnter, true, CanUse);
        if (route == null || route.Count == 0)
        {
            return false;
        }

        RoomConnection next = route[0];
        bool fromSideA = next.roomA == currentRoom;
        Transform near = fromSideA ? next.passage.SideA : next.passage.SideB;
        Transform far = fromSideA ? next.passage.SideB : next.passage.SideA;

        if (crossing != next.passage)
        {
            Vector3 offset = Flat(near.position - transform.position);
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
        // Never mid-crossing: resetting the path drops the link under TraverseLink, and the agent stays behind at the
        // link's start while the body walks across (stuck for good). The crossing finishes, then it stops
        if (agent.isOnNavMesh && !agent.isOnOffMeshLink)
        {
            agent.ResetPath();
        }
    }

    bool Arrived()
    {
        return onFinalLeg && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + ArriveSlack;
    }

    static Vector3 Flat(Vector3 vector)
    {
        return new Vector3(vector.x, 0f, vector.z);
    }

    void PlayVoice(AudioClip[] clips, string fallbackSound = null)
    {
        if (voice == null || clips == null || clips.Length == 0)
        {
            if (fallbackSound != null)
            {
                SoundBank.Play(fallbackSound, transform.position + Vector3.up * 2f, data.voiceVolume);
            }
            return;
        }
        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip != null)
        {
            voice.PlayOneShot(clip, data.voiceVolume);
        }
    }

    // ========================================================
    // PASSAGES AND DOORS
    // ========================================================

    // Crosses a passage link by hand: a closed door is bashed until it gives, then held open while it walks through
    IEnumerator TraverseLink()
    {
        traversingLink = true;
        OffMeshLinkData link = agent.currentOffMeshLinkData;
        Component owner = link.owner as Component;
        Passage passage = owner != null ? owner.GetComponent<Passage>() : null;
        Door door = passage as Door;
        Room endRoom = RoomAt(link.endPos);

        // A passage it may not use, or into a room it can't enter: stays on this side
        if ((passage != null && !CanUse(passage)) || !CanEnter(endRoom))
        {
            LeaveLink();
            RefuseCrossing();
            yield break;
        }

        // Lines up at the entry, then walks straight across, kept inside the clear width so the body never clips the frame
        Vector3 start = ClampToPassage(passage, link.startPos) + Vector3.up * agent.baseOffset;
        Vector3 end = ClampToPassage(passage, link.endPos) + Vector3.up * agent.baseOffset;

        if (door != null && !door.IsOpen)
        {
            crossingDoor = door;
            yield return BashDoor(door);
            if (!door.IsOpen)
            {
                // Gave up on it: back off and do something else
                LeaveLink();
                RefuseCrossing();
                yield break;
            }
            // Forcing a door counts as a fresh lead on the player
            if (state == State.Chase)
            {
                lastSeenTime = Time.time;
            }
        }

        if (door != null)
        {
            crossingDoor = door;
            door.Hold(this);
        }
        foreach (Vector3 target in new[] { start, end })
        {
            while (!motor.StepStraight(target))
            {
                // Shut while it walks through: shoves it open again (nothing stops it in a doorway)
                if (door != null && !door.StaysOpen)
                {
                    door.Hold(this);
                }
                yield return null;
            }
        }

        agent.CompleteOffMeshLink();
        ReleaseDoor();
        if (endRoom != null)
        {
            currentRoom = endRoom;
        }
        hasLeg = false;
        crossing = null;
        traversingLink = false;
        traversal = null;
    }

    // Bashes the door until it opens or bashGiveUpTime runs out
    IEnumerator BashDoor(Door door)
    {
        float giveUpTime = Time.time + data.bashGiveUpTime;
        float nextBashTime = Time.time;
        while (!door.IsOpen && Time.time < giveUpTime)
        {
            // The player got into a safe room meanwhile: no point breaking in anymore (back to the patrol)
            if (state != State.Patrol && PlayerInSafeRoom())
            {
                break;
            }
            motor.FacePoint(door.transform.position);
            if (Time.time >= nextBashTime && door.TryStartBashing(this))
            {
                nextBashTime = Time.time + data.bashCooldown;
                door.Bash(this, data.doorDamage);
            }
            yield return null;
        }
        door.StopBashing(this);
    }

    void LeaveLink()
    {
        agent.Warp(transform.position);
        motor.ResetMotion();
        StopMoving();
        ReleaseDoor();
        traversingLink = false;
        traversal = null;
    }

    void ReleaseDoor()
    {
        if (crossingDoor != null)
        {
            crossingDoor.Release(this);
            crossingDoor.StopBashing(this);
            crossingDoor = null;
        }
    }

    // Couldn't cross: chasing, it looks around this side; patrolling or searching, it moves on
    void RefuseCrossing()
    {
        switch (state)
        {
            case State.Chase:
                StartSearch();
                break;
            case State.Search:
                NextSearchSpot();
                break;
            case State.Patrol:
                NextPatrolRoom();
                break;
        }
    }

    // Pulls a link point sideways so the whole body fits through the passage (link width minus the radius on each side)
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

#if UNITY_EDITOR
    // ========================================================
    // DEBUG
    // ========================================================

    // Show Debug, in Play: state and room above the head, cyan = current path, sphere = where it's going
    // (yellow = a passage side, red = the final spot). Selected: the vision cone and the sense radius
    void OnDrawGizmos()
    {
        if (!showDebug || !Application.isPlaying || agent == null || data == null)
        {
            return;
        }
        string roomName = currentRoom != null ? currentRoom.name : "-";
        string detail = state switch
        {
            State.Patrol => $" {patrolStep} → {(patrolRoom != null ? patrolRoom.name : "-")}",
            State.Search => (investigating ? " INVESTIGATE" : "") + (searchLooking ? " LOOK" : "") + $" ({searchRoomsLeft} left)",
            State.Attack => attackHit ? " HIT" : "",
            _ => ""
        };
        if (Time.time < staggerUntil)
        {
            detail += " STAGGER";
        }
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1.6f,
            $"{state}{detail}\n{roomName}  HP {health.Health:0}/{health.MaxHealth:0}", Map.LabelStyle(new Color(1f, 0.5f, 0.2f)));

        if (agent.hasPath)
        {
            Vector3[] corners = agent.path.corners;
            Gizmos.color = Color.cyan;
            for (int i = 1; i < corners.Length; i++)
            {
                Gizmos.DrawLine(corners[i - 1] + Vector3.up * 0.1f, corners[i] + Vector3.up * 0.1f);
            }
            Gizmos.color = onFinalLeg ? Color.red : Color.yellow;
            Gizmos.DrawSphere(legDestination, 0.25f);
        }
    }

    void OnDrawGizmosSelected()
    {
        if (data == null)
        {
            return;
        }
        NavMeshAgent navAgent = agent != null ? agent : GetComponent<NavMeshAgent>();
        float baseOffset = navAgent != null ? navAgent.baseOffset : 0f;
        Vector3 eye = transform.position + Vector3.up * (data.eyeHeight - baseOffset);
        Vector3 left = Quaternion.Euler(0f, -data.viewAngle / 2f, 0f) * transform.forward;
        Vector3 right = Quaternion.Euler(0f, data.viewAngle / 2f, 0f) * transform.forward;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(eye, eye + left * data.viewDistance);
        Gizmos.DrawLine(eye, eye + right * data.viewDistance);
        UnityEditor.Handles.color = new Color(1f, 0.9f, 0.2f, 0.6f);
        UnityEditor.Handles.DrawWireDisc(eye, Vector3.up, data.viewDistance);
        UnityEditor.Handles.color = new Color(1f, 0.4f, 0.2f, 0.8f);
        UnityEditor.Handles.DrawWireDisc(transform.position - Vector3.up * (baseOffset - 0.05f), Vector3.up, data.senseRadius);
    }
#endif
}
