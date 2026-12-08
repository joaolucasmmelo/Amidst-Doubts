using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Basic enemy behaviour: waits at its spot, chases the player on sight, goes through
// passages (bashing closed doors open) and attacks in range. Gives up and walks back
// home when the player has been out of sight for a while or got too far.
// Movement between rooms follows the room graph, only through rooms of its territory
[RequireComponent(typeof(NavMeshAgent), typeof(EnemyVision), typeof(EnemyHealth))]
[RequireComponent(typeof(EnemyTerritory), typeof(EnemyMotor))]
public class EnemyBrain : MonoBehaviour
{
    enum State
    {
        Idle,
        Chase,
        Attack,
        Return,
        // The player left its territory: waits at the passage they went out through
        Blocked,
        // Lost the player: checks where they were last seen, then the rooms they likely went to
        Search
    }

    enum AttackPhase
    {
        Windup,
        Lunge,
        // The lunge connected: holding the player until it bites or they break free
        Grab,
        Recover
    }

    const float HomeStoppingDistance = 0.1f;
    // A passage's near side counts as reached at this distance, then the enemy heads across
    const float SideReachDistance = 0.6f;
    // Extra gap kept between the enemy's body and the passage frame when crossing
    const float PassageMargin = 0.05f;
    // Distance to the passage side that counts as arrived when blocked
    const float BorderArriveDistance = 0.3f;
    // Search: how close to a spot counts as there, how far it turns each way while looking around,
    // and how long it may take to reach a spot before skipping it
    const float SearchStoppingDistance = 0.5f;
    const float SearchSweepAngle = 70f;
    const float SearchSpotTimeout = 15f;
    // Slack added to the stopping distance when checking arrival
    const float ArriveSlack = 0.3f;
    // A door shut in its face is bashed, not opened, for this long (seconds)
    const float ShutOutMemory = 8f;
    // Most it waits for that door to finish closing before it starts bashing
    const float ShutOutCloseWait = 1.5f;
    // A door shove never lasts longer than this (seconds): lands where it was going even if not there yet
    const float MaxShoveTime = 1f;

    [SerializeField] EnemyData data;
    [Tooltip("In Play, draws the state, room and current path in the Scene view (Gizmos on)")]
    [SerializeField] bool showDebug;

    NavMeshAgent agent;
    EnemyMotor motor;
    EnemyVision vision;
    EnemyHealth health;
    EnemyAnimator enemyAnimator;
    EnemyTerritory territory;

    // A leg gave out: on the floor for good, crawling (same states, slower, lower, shorter reach)
    bool crawling;
    PlayerController player;
    Collider playerCollider;
    IDamageable playerDamageable;

    State state;
    Vector3 homePosition;
    Quaternion homeRotation;
    Vector3 lastKnownPosition;
    float lastSeenTime;
    float nextAttackTime;
    AttackPhase attackPhase;
    float attackPhaseStart;
    Vector3 lungeDirection;
    float lungeCovered;
    bool attackHit;
    // This attack's wind-up and lunge length (the individual's tempo and a per-attack variation)
    float attackTimeScale = 1f;
    float windupTime;
    float lungeTime;
    AudioSource voice;
    PlayerGrab playerGrab;
    // This grab's bite already did its damage
    bool grabBit;
    // The camera of a grabbed player looks at this
    Transform headBone;
    bool traversingLink;
    // Being slid out of a door leaf's way, towards a NavMesh point (the brain waits until it gets there)
    bool shoved;
    Vector3 shoveLanding;
    // Head/leg shot knockback: velocity it started with, how long it lasts and seconds left
    Vector3 knockbackVelocity;
    float knockbackDuration;
    float knockbackLeft;
    float shoveEndTime;
    // The player is past a passage this enemy can't cross: it waits there until the player changes room
    bool heldAtBorder;
    Room heldTargetRoom;

    // Blocked state: passage the player left through and the side of it inside the territory
    Passage blockedPassage;
    Vector3 blockedSidePoint;
    bool blockedArrived;
    float blockedUntil;
    // Player inside a safe room and the door they went in through is unknown: waits where it is until
    // this time, then goes home. -1 = not waiting
    float safeRoomWaitUntil = -1f;
    float nextBashTime;

    // Search state: spot being checked, room the next guess starts from and rooms already checked
    Vector3 searchSpot;
    bool searchLooking;
    float searchLookStart;
    float searchBaseYaw;
    float searchSpotDeadline;
    int searchRoomsLeft;
    bool searchGuessed;
    Room searchFromRoom;
    readonly HashSet<Room> searchedRooms = new();
    // Where the player was heading when last seen (guesses the room they went to)
    Vector3 lastSeenVelocity;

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
    // Door of the passage being crossed (held open or bashed): let go of it if this enemy dies
    Door crossingDoor;
    // The door being crossed was shut before it got past the middle (CrossDoorway)
    bool doorShut;
    // Until when it keeps knowing where the player really is without seeing them (memory, hearing, being shot)
    float trackUntil;
    // Last door shut in its face and until when it remembers it (bashes it instead of opening it)
    Door shutOutDoor;
    float shutOutUntil;

    // Running coroutine walking across a link, so a door can cancel it
    Coroutine traversal;

    // Save: UniqueId key ("Scene/id"), null for enemies without one (not remembered)
    string saveKey;
    // Wounds and position this enemy had when the scene was left or the game saved (applied in Start)
    SavedEnemy restoredState;
    // Already killed: removed on load, so it has nothing to save
    bool removedOnLoad;

    static readonly List<EnemyBrain> all = new();

    // Every active enemy (doors use it to stop at or push enemies in the doorway)
    public static IReadOnlyList<EnemyBrain> All => all;
    public EnemyData Data => data;
    public EnemyTerritory Territory => territory;
    public float BodyRadius => agent != null ? agent.radius : 0.5f;
    // Result of this frame's vision check (other components read it instead of casting again)
    public bool SeesPlayer { get; private set; }
    // In the middle of an attack (wind-up, lunge or recovery); EnemyAnimator plays the attack clip
    public bool IsAttacking => state == State.Attack;
    // How much longer than EnemyData this attack's wind-up and lunge take (the clip plays slower by it)
    public float AttackTimeScale => attackTimeScale;
    // Holding the player (EnemyAnimator plays the bite)
    public bool IsGrabbing => state == State.Attack && attackPhase == AttackPhase.Grab;

    void OnEnable()
    {
        all.Add(this);
    }

    // Dead (EnemyRagdoll): lets go of everything (door held or bashed, the player) and stops thinking
    public void Die()
    {
        StopAllCoroutines();
        traversal = null;
        if (crossingDoor != null)
        {
            crossingDoor.Release(this);
            crossingDoor.StopBashing(this);
            crossingDoor = null;
        }
        traversingLink = false;
        ReleaseGrab(Vector3.zero);
        enabled = false;
    }

    void OnDisable()
    {
        all.Remove(this);
        if (removedOnLoad)
        {
            return;
        }
        // Never leaves the player stuck if it dies or is turned off mid-grab
        ReleaseGrab(Vector3.zero);
    }

    void Awake()
    {
        if (GetComponent<EnemyVoice>() == null)
        {
            gameObject.AddComponent<EnemyVoice>();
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
            Debug.LogError($"{name} has no EnemyData assigned", this);
            enabled = false;
            return;
        }

        agent = GetComponent<NavMeshAgent>();
        vision = GetComponent<EnemyVision>();
        vision.Setup(data);
        health = GetComponent<EnemyHealth>();
        health.Setup(data);
        // Wounds never heal: the saved health replaces the full health Setup gave
        if (GameSession.TryGetEnemyState(saveKey, out restoredState))
        {
            health.Restore(restoredState);
        }
        health.Crippled += OnCrippled;
        health.Damaged += OnDamaged;
        health.Killed += OnDied;
        enemyAnimator = GetComponent<EnemyAnimator>();

        // Enemies placed before territories existed don't have the component yet
        Animator modelAnimator = GetComponentInChildren<Animator>();
        headBone = modelAnimator != null && modelAnimator.isHuman ? modelAnimator.GetBoneTransform(HumanBodyBones.Head) : null;

        territory = GetComponent<EnemyTerritory>();
        if (territory == null)
        {
            territory = gameObject.AddComponent<EnemyTerritory>();
        }

        // Body movement (slow turns, forward-only walking); prefabs made before it get one here
        motor = GetComponent<EnemyMotor>();
        if (motor == null)
        {
            motor = gameObject.AddComponent<EnemyMotor>();
        }

        // Each individual walks at its own pace (procedural legs adapt to any speed)
        EnemyLegs legs = GetComponent<EnemyLegs>();
        agent.speed = data.moveSpeed * (legs != null ? legs.Gait.speedScale : 1f);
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

        // Home stays where it was placed in the scene (read above); the enemy itself goes back to where it
        // was left. Done here and not in Awake: its gait is drawn from its scene position in EnemyLegs.Awake,
        // so it keeps walking the same way
        if (restoredState != null)
        {
            ApplyRestoredState();
            spawnRoom = RoomAt(transform.position);
        }

        // Never starts inside a safe room (saved while standing in the doorway of one, placed a little off):
        // put outside it before anything else, so it can't take the safe room as its own
        if (spawnRoom != null && spawnRoom.IsSafeRoom)
        {
            MoveOutOfSafeRoom();
            spawnRoom = RoomAt(transform.position);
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

            // Grabs need the player side; added here if the prefab lacks it
            playerGrab = player.GetComponent<PlayerGrab>();
            if (playerGrab == null)
            {
                playerGrab = player.gameObject.AddComponent<PlayerGrab>();
            }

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
        GuardSafeRooms();
        // Lies still while the fall plays
        if (IsFalling)
        {
            return;
        }

        if (shoved)
        {
            UpdateShove();
            return;
        }
        UpdateKnockback();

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
        // A little cheating: out of sight it still knows where the player is for a while (and while it hears them)
        else if (Time.time < trackUntil && player != null)
        {
            lastKnownPosition = player.transform.position;
            lastSeenTime = Time.time;
        }
        SeesPlayer = seesPlayer;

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
            case State.Search:
                UpdateSearch(seesPlayer);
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
        motor.FaceDirection(homeRotation * Vector3.forward);
    }

    void UpdateChase(bool seesPlayer)
    {
        if (seesPlayer && InAttackRange())
        {
            if (CanStartAttack && FacesPlayer())
            {
                StartAttack();
                return;
            }
            // Close enough: turns to face the player (and waits for the cooldown) before attacking
            StopMoving();
            FaceTowards(player.transform.position);
            return;
        }

        // Player made it into a safe room: never followed. Waits at the door they went in through
        // (Blocked), or right here if that door is unknown, for borderWaitTime, then goes home
        if (PlayerInSafeRoom())
        {
            if (TryStartBlocked())
            {
                safeRoomWaitUntil = -1f;
                return;
            }
            if (safeRoomWaitUntil < 0f)
            {
                safeRoomWaitUntil = Time.time + data.borderWaitTime;
            }
            StopMoving();
            if (seesPlayer)
            {
                FaceTowards(player.transform.position);
            }
            if (Time.time >= safeRoomWaitUntil)
            {
                safeRoomWaitUntil = -1f;
                GoHome();
            }
            return;
        }
        safeRoomWaitUntil = -1f;

        if (TooFar() || !CanChase())
        {
            GoHome();
            return;
        }

        // Out of sight for a while (also while held at a border): go look for them
        if (!seesPlayer && Time.time - lastSeenTime > data.loseInterestTime)
        {
            StartSearch();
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

        if (!TravelTo(lastKnownPosition, AttackRange * 0.8f, true))
        {
            // No allowed way toward the player: wait here
            HoldAtBorder();
            return;
        }

        // Reached the last spot the player was seen at and they're gone: search from here
        if (!seesPlayer && Arrived())
        {
            StartSearch();
        }
    }

    // ========================================================
    // ATTACK
    // ========================================================

    // Lunge in three phases. Wind-up: stops and keeps turning toward the player at its slow pace (the
    // warning). Lunge: the direction locks where the body faces and it throws itself forward; it hits
    // only if, during the hit window, the player is within reach and inside a narrow angle of that
    // direction, so stepping aside during the wind-up dodges it. Recover: stuck in place, longer after
    // a miss. Then back to the chase (attacks again after attackCooldown)
    void StartAttack()
    {
        state = State.Attack;
        StopMoving();
        attackHit = false;

        // Each individual has its own tempo, and no two attacks take quite the same time
        EnemyLegs legs = GetComponent<EnemyLegs>();
        GaitProfile gait = legs != null ? legs.Gait : null;
        float tempo = gait != null && gait.attackTempo > 0.01f ? gait.attackTempo : 1f;
        float irregular = gait != null ? 1f + gait.attackIrregularity * legs.RandomSpread() : 1f;
        attackTimeScale = irregular / tempo;
        windupTime = data.attackWindupTime * attackTimeScale;
        lungeTime = data.attackLungeTime * attackTimeScale;

        Growl(legs, gait);
        BeginAttackPhase(AttackPhase.Windup);
    }

    // A random growl from EnemyData at the start of the wind-up, in this individual's voice
    void Growl(EnemyLegs legs, GaitProfile gait)
    {
        AudioClip[] growls = data.attackGrowls;
        if (growls == null || growls.Length == 0 || System.Array.TrueForAll(growls, g => g == null))
        {
            // No growls set on the EnemyData: the game's attack sound
            SoundBank.Play(Sounds.HollowAttack, transform.position + Vector3.up * 1.5f, data.growlVolume);
            return;
        }
        if (voice == null)
        {
            voice = GetComponent<AudioSource>();
            if (voice == null)
            {
                voice = gameObject.AddComponent<AudioSource>();
            }
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 1f;
        }
        voice.maxDistance = data.growlDistance;

        float pick = legs != null ? (legs.RandomSpread() + 1f) * 0.5f : Random.value;
        AudioClip growl = growls[Mathf.Clamp(Mathf.FloorToInt(pick * growls.Length), 0, growls.Length - 1)];
        if (growl == null)
        {
            return;
        }
        float pitchJitter = legs != null ? 1f + 0.05f * legs.RandomSpread() : 1f;
        voice.pitch = (gait != null ? gait.voicePitch : 1f) * pitchJitter;
        voice.PlayOneShot(growl, data.growlVolume);
    }

    void BeginAttackPhase(AttackPhase phase)
    {
        attackPhase = phase;
        attackPhaseStart = Time.time;
    }

    void UpdateAttack(bool seesPlayer)
    {
        float elapsed = Time.time - attackPhaseStart;
        switch (attackPhase)
        {
            case AttackPhase.Windup:
                FaceTowards(player.transform.position);
                if (elapsed >= windupTime)
                {
                    lungeDirection = Flat(transform.forward).normalized;
                    lungeCovered = 0f;
                    BeginAttackPhase(AttackPhase.Lunge);
                }
                break;

            case AttackPhase.Lunge:
                UpdateLunge(elapsed);
                break;

            case AttackPhase.Grab:
                UpdateGrab(elapsed);
                break;

            case AttackPhase.Recover:
                float recover = attackHit ? data.attackRecoverTime : data.attackMissRecoverTime;
                if (elapsed >= recover)
                {
                    nextAttackTime = Time.time + data.attackCooldown;
                    StartChase();
                }
                break;
        }
    }

    void UpdateLunge(float elapsed)
    {
        float t = lungeTime > 0f ? Mathf.Clamp01(elapsed / lungeTime) : 1f;
        float distance = crawling ? data.crawlLungeDistance : data.attackLungeDistance;
        // Heavy body: speeds up from standing, brakes at the end (peaks at 1.5x the average speed)
        float covered = distance * Mathf.SmoothStep(0f, 1f, t);
        float step = covered - lungeCovered;
        lungeCovered = covered;

        // Never runs into the player: stops short when they're right on its line
        Vector3 toPlayer = Flat(player.transform.position - transform.position);
        float along = Vector3.Dot(toPlayer, lungeDirection);
        float aside = (toPlayer - lungeDirection * along).magnitude;
        if (along > 0f && aside < data.attackStopGap)
        {
            step = Mathf.Min(step, Mathf.Max(0f, along - data.attackStopGap));
        }
        // A door leaf (or anything solid) in the way stops it: the NavMesh doesn't know an ajar leaf
        step = Mathf.Min(step, ClearDistance(lungeDirection, step));
        if (step > 0f)
        {
            agent.Move(lungeDirection * step);
        }

        if (!attackHit && t >= data.attackHitStart && t <= data.attackHitEnd && PlayerInHitZone())
        {
            attackHit = true;
            // It grabs instead of hitting (unless someone already holds the player). On the floor too: the view
            // turns to its face, down there
            float holdDistance = crawling ? data.crawlGrabHoldDistance : data.grabHoldDistance;
            if (data.grabOnHit && playerGrab != null
                && playerGrab.TryGrab(this, transform, headBone, holdDistance))
            {
                grabBit = false;
                BeginAttackPhase(AttackPhase.Grab);
                return;
            }
            // The player is already being bitten by another enemy: that grab is the only thing that hurts them
            if (playerGrab == null || !playerGrab.IsGrabbed)
            {
                // Useless arms hit weaker
                playerDamageable?.TakeDamage(data.attackDamage * health.AttackScale);
            }
        }

        if (t >= 1f)
        {
            BeginAttackPhase(AttackPhase.Recover);
        }
    }

    // Holds the player in front of it (PlayerGrab pulls them in and turns their view to its face). The
    // player breaking free = let go and stuck in the long miss recovery; time up = bite, then let go.
    // Either way the player is shoved back
    void UpdateGrab(float elapsed)
    {
        StopMoving();
        FaceTowards(player.transform.position);

        if (playerGrab == null || !playerGrab.IsGrabbed)
        {
            attackHit = false;
            BeginAttackPhase(AttackPhase.Recover);
            return;
        }

        Vector3 away = Flat(player.transform.position - transform.position);
        Vector3 shove = (away.sqrMagnitude > 0.0001f ? away.normalized : transform.forward) * data.grabReleasePush;

        // One press of Interact breaks free: let go and stuck in the long miss recovery (if it came
        // before the teeth landed, the player got away unhurt)
        if (playerGrab.BrokeFree)
        {
            ReleaseGrab(shove);
            attackHit = grabBit;
            BeginAttackPhase(AttackPhase.Recover);
            return;
        }

        if (!grabBit && elapsed >= data.grabBiteDelay)
        {
            grabBit = true;
            // The bite doesn't care about useless arms (same mouth)
            playerDamageable?.TakeDamage(data.grabBiteDamage);
        }

        // Holds on until the bite animation ends (or grabMaxTime without one). Crawling there's no bite clip
        // (the crawl attack holds its biting pose): a short hold after the teeth land
        bool animationDone = crawling ? elapsed >= data.grabBiteDelay + data.crawlBiteHoldTime
            : enemyAnimator != null && enemyAnimator.HasBiteAnimation ? enemyAnimator.BiteFinished : elapsed >= data.grabBiteDelay;
        if ((grabBit && animationDone) || elapsed >= data.grabMaxTime)
        {
            ReleaseGrab(shove);
            attackHit = true;
            BeginAttackPhase(AttackPhase.Recover);
        }
    }

    void ReleaseGrab(Vector3 shove)
    {
        if (playerGrab != null && playerGrab.IsGrabbed)
        {
            // Does nothing if another enemy is the one holding them
            playerGrab.Release(this, shove);
        }
    }

    bool PlayerInHitZone()
    {
        Vector3 toPlayer = Flat(player.transform.position - transform.position);
        float reach = crawling ? data.crawlAttackRange : data.attackReach;
        return toPlayer.magnitude <= reach
            && (toPlayer.sqrMagnitude < 0.0001f || Vector3.Angle(lungeDirection, toPlayer) <= data.attackHitAngle)
            && !SolidBetweenPlayer();
    }

    // ==== SOLID OBSTACLES (door leaves, walls) ====

    const float BodyCastHeight = 1f;
    const float BodyCastSkin = 0.05f;
    readonly RaycastHit[] obstacleHits = new RaycastHit[16];

    // How far the body can move along the direction before touching something solid
    // (a sphere at waist height, a bit thinner than the agent so it doesn't catch on the floor)
    float ClearDistance(Vector3 direction, float distance)
    {
        Vector3 origin = transform.position + Vector3.up * (BodyCastHeight - agent.baseOffset);
        float radius = agent.radius * 0.8f;
        int count = Physics.SphereCastNonAlloc(origin, radius, direction, obstacleHits, distance + BodyCastSkin,
            ~0, QueryTriggerInteraction.Ignore);
        float clear = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = obstacleHits[i];
            // distance 0 = already overlapping at the start: not something ahead
            if (hit.distance <= 0f || IgnoredObstacle(hit.collider))
            {
                continue;
            }
            clear = Mathf.Min(clear, Mathf.Max(0f, hit.distance - BodyCastSkin));
        }
        return clear;
    }

    // Something solid between this enemy's chest and the player (a closed or ajar door leaf, a wall)
    bool SolidBetweenPlayer()
    {
        Vector3 from = transform.position + Vector3.up * (1.2f - agent.baseOffset);
        Vector3 to = playerCollider != null ? playerCollider.bounds.center : player.transform.position;
        Vector3 offset = to - from;
        int count = Physics.RaycastNonAlloc(from, offset.normalized, obstacleHits, offset.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!IgnoredObstacle(obstacleHits[i].collider))
            {
                return true;
            }
        }
        return false;
    }

    // Bodies are not obstacles: this enemy, other enemies, the player
    bool IgnoredObstacle(Collider collider)
    {
        return collider.transform.IsChildOf(transform)
            || collider.GetComponentInParent<EnemyBrain>() != null
            || collider.GetComponentInParent<PlayerController>() != null;
    }

    // Body already turned toward the player (a slow turner must aim before it lunges)
    bool FacesPlayer()
    {
        Vector3 toPlayer = Flat(player.transform.position - transform.position);
        return toPlayer.sqrMagnitude < 0.0001f || Vector3.Angle(Flat(transform.forward), toPlayer) <= data.attackStartAngle;
    }

    static Vector3 Flat(Vector3 vector)
    {
        return new Vector3(vector.x, 0f, vector.z);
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
        ReleaseGrab(Vector3.zero);
        state = State.Chase;
    }

    // Walks to the inner side of the passage the player last left the territory through, then
    // bashes it if it's a closed door (real damage only with permission) or just watches.
    // Never crosses. Goes home after borderWaitTime, chases again if the player comes back in
    void UpdateBlocked(bool seesPlayer)
    {
        // In a safe room the player's real position decides: the last spot it saw them may be the doorway,
        // which belongs to no room, and would send it back to chasing every frame (never giving up)
        bool safeRoom = PlayerInSafeRoom();
        Room playerRoom = RoomAt(lastKnownPosition);
        if (!safeRoom && (playerRoom == null || CanEnter(playerRoom)))
        {
            EndBlocked();
            StartChase();
            return;
        }

        if (seesPlayer && InAttackRange() && CanStartAttack && FacesPlayer())
        {
            EndBlocked();
            StartAttack();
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

        // A safe room's door is never bashed: the enemy only stands there watching until it gives up
        if (safeRoom || LeadsToSafeRoom(blockedPassage))
        {
            return;
        }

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

    // Last resort, whatever let it through (a door pushed open, a gap in the doorway checks): an enemy is never
    // inside a safe room. It's put back where it last stood outside (or the nearest spot outside) and sent home
    Vector3 lastOutside;
    bool hasLastOutside;
    float nextSafeCheck;

    void GuardSafeRooms()
    {
        if (territory == null || Time.time < nextSafeCheck || health == null || health.IsDead)
        {
            return;
        }
        nextSafeCheck = Time.time + 0.2f;
        Room here = territory.RoomHere();
        if (here != null && here.IsSafeRoom)
        {
            if (hasLastOutside)
            {
                agent.Warp(lastOutside);
            }
            else
            {
                MoveOutOfSafeRoom();
            }
            StopMoving();
            GoHome();
            return;
        }
        if (here == null || !here.IsSafeRoom)
        {
            lastOutside = transform.position;
            hasLastOutside = true;
        }
    }

    // Out of the safe room it's in: home if that's outside one, else the nearest walkable spot outside
    void MoveOutOfSafeRoom()
    {
        Room homeRoom = RoomAt(homePosition);
        if (homeRoom == null || !homeRoom.IsSafeRoom)
        {
            if (NavMesh.SamplePosition(homePosition, out NavMeshHit home, 1f, agent.areaMask))
            {
                agent.Warp(home.position);
                return;
            }
        }
        for (float radius = 0.5f; radius <= 8f; radius += 0.5f)
        {
            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI * 2f / 16f;
                Vector3 probe = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 0.4f, agent.areaMask))
                {
                    Room room = RoomAt(hit.position);
                    if (room != null && !room.IsSafeRoom)
                    {
                        agent.Warp(hit.position);
                        return;
                    }
                }
            }
        }
        Debug.LogWarning($"{name} is inside a safe room and found no spot outside it", this);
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

    // ========================================================
    // SEARCH
    // ========================================================

    // Walks to where the player was last seen and looks around. Then checks searchRooms rooms:
    // first the one the player was heard leaving to (crossed a passage within trailTime of being
    // lost), else the neighbour they were heading toward, then random unchecked neighbours.
    // Sees the player = chase again. Nothing left to check = home
    void StartSearch()
    {
        EndBlocked();
        heldAtBorder = false;
        state = State.Search;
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
        BeginSearchSpot(lastKnownPosition);
    }

    void UpdateSearch(bool seesPlayer)
    {
        if (seesPlayer && CanChase())
        {
            StartChase();
            return;
        }
        if (TooFar())
        {
            GoHome();
            return;
        }

        if (!searchLooking)
        {
            if (Time.time > searchSpotDeadline || !TravelTo(searchSpot, SearchStoppingDistance))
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

        // Looks right, back, left and back again over searchLookTime
        float t = (Time.time - searchLookStart) / Mathf.Max(0.1f, data.searchLookTime);
        if (t >= 1f)
        {
            NextSearchSpot();
            return;
        }
        Quaternion look = Quaternion.Euler(0f, searchBaseYaw + SearchSweepAngle * Mathf.Sin(t * Mathf.PI * 2f), 0f);
        motor.FaceDirection(look * Vector3.forward);
    }

    void BeginSearchSpot(Vector3 spot)
    {
        searchSpot = spot;
        searchLooking = false;
        searchSpotDeadline = Time.time + SearchSpotTimeout;
    }

    void NextSearchSpot()
    {
        if (searchRoomsLeft <= 0 || searchFromRoom == null || Map.Instance == null)
        {
            GoHome();
            return;
        }

        bool firstGuess = !searchGuessed;
        searchGuessed = true;

        if (firstGuess && TryGetTrail(out PassageCrossing trail))
        {
            if (!CanEnter(trail.toRoom))
            {
                // Heard them leave its territory: believes they're over there and waits at that passage
                lastKnownPosition = RoomPoint(trail.toRoom);
                if (!TryStartBlocked())
                {
                    GoHome();
                }
                return;
            }
            if (CanUse(trail.passage) && !searchedRooms.Contains(trail.toRoom))
            {
                VisitSearchRoom(trail.toRoom);
                return;
            }
        }

        RoomConnection next = PickSearchConnection(firstGuess);
        if (next == null)
        {
            GoHome();
            return;
        }
        VisitSearchRoom(next.GetOtherRoom(searchFromRoom));
    }

    void VisitSearchRoom(Room room)
    {
        searchRoomsLeft--;
        searchedRooms.Add(room);
        searchFromRoom = room;
        BeginSearchSpot(RoomPoint(room));
    }

    // Player went from the room they were lost in through a passage shortly after being lost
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

    // Never true while the player stands in a safe room, even right past its door: no attack starts
    // there, so the chase falls back to waiting at the passage (Blocked)
    bool InAttackRange()
    {
        Room playerRoom = RoomAt(player.transform.position);
        if (playerRoom != null && playerRoom.IsSafeRoom)
        {
            return false;
        }
        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        return offset.magnitude <= AttackRange;
    }

    float AttackRange => crawling ? data.crawlAttackRange : data.attackRange;
    bool IsFalling => crawling && enemyAnimator != null && enemyAnimator.IsFalling;

    // ========================================================
    // CRAWLING
    // ========================================================

    // Every hit slows it down for a moment (stacks), walking or crawling
    // Each part reacts its own way: legs slow it down a lot, the torso a little, arms not at all,
    // and a head shot throws it back (the spine bends back in EnemyBody)
    void OnDamaged(BodyPart part, float damage, Vector3 point, Vector3 direction)
    {
        // Shot: it knows where it came from and goes after the shooter
        if (direction.sqrMagnitude > 0.0001f && player != null)
        {
            Alert(player.transform.position);
        }

        float slow = part switch
        {
            BodyPart.LeftLeg or BodyPart.RightLeg => data.legHitSlow,
            BodyPart.LeftArm or BodyPart.RightArm => data.armHitSlow,
            BodyPart.Head => data.headHitSlow,
            _ => data.torsoHitSlow,
        };
        if (slow > 0f)
        {
            motor.Slow(slow, data.hitSlowMax, data.hitSlowRecovery);
        }

        // Head and leg shots throw it back (a stagger): no attack can start until it's over
        bool head = part == BodyPart.Head;
        bool leg = part == BodyPart.LeftLeg || part == BodyPart.RightLeg;
        float knockback = head ? data.headKnockback : leg ? data.legKnockback : 0f;
        float knockbackTime = head ? data.headKnockbackTime : leg ? data.legKnockbackTime : 0f;
        if (!crawling && knockback > 0f && knockbackTime > 0f)
        {
            Vector3 back = Flat(direction);
            back = back.sqrMagnitude > 0.0001f ? back.normalized : -Flat(transform.forward).normalized;
            knockbackVelocity = back * knockback;
            knockbackDuration = knockbackTime;
            knockbackLeft = knockbackTime;
            // Thrown back mid-attack: the attack is lost (a grab holds on)
            if (state == State.Attack && (attackPhase == AttackPhase.Windup || attackPhase == AttackPhase.Lunge))
            {
                StartChase();
            }
        }
    }

    // Cooldown over and not being thrown back by a head or leg shot
    bool CanStartAttack => Time.time >= nextAttackTime && knockbackLeft <= 0f;

    // Head or leg shot knockback: thrown back along the shot, slowing to a stop. Goes through agent.Move (stays on the
    // NavMesh) and stops at door leaves; not while crossing a passage or holding the player
    void UpdateKnockback()
    {
        if (knockbackLeft <= 0f)
        {
            return;
        }
        float dt = Time.deltaTime;
        float fade = knockbackLeft / knockbackDuration;
        knockbackLeft -= dt;
        if (traversingLink || state == State.Attack && attackPhase == AttackPhase.Grab
            || !agent.isOnNavMesh || agent.isOnOffMeshLink)
        {
            return;
        }
        float speed = knockbackVelocity.magnitude * fade;
        if (speed <= 0.001f)
        {
            return;
        }
        Vector3 direction = knockbackVelocity.normalized;
        float step = Mathf.Min(speed * dt, ClearDistance(direction, speed * dt));
        agent.Move(direction * step);
    }

    // Crawling speed by the limbs it still has: full with three (it lost the leg that dropped it), a third less
    // for each other one lost, stuck (0) with none
    void UpdateCrawlSpeed()
    {
        int left = 0;
        foreach (BodyPart limb in new[] { BodyPart.LeftArm, BodyPart.RightArm, BodyPart.LeftLeg, BodyPart.RightLeg })
        {
            if (!health.IsSevered(limb))
            {
                left++;
            }
        }
        EnemyLegs legs = GetComponent<EnemyLegs>();
        float scale = legs != null ? legs.Gait.speedScale : 1f;
        agent.speed = data.crawlSpeed * scale * Mathf.Clamp01(left / 3f);
    }

    // A leg gave out: falls (procedural legs and body hand over to the fall and crawl clips) and from
    // then on crawls: slower, sees from the floor, shorter reach, low movement capsule
    void OnCrippled(BodyPart part)
    {
        // Already on the floor: every limb lost makes it crawl slower
        if (crawling)
        {
            UpdateCrawlSpeed();
            return;
        }
        if (part != BodyPart.LeftLeg && part != BodyPart.RightLeg)
        {
            return;
        }
        StartCrawling(true);
    }

    // playFall false: restored from a save already on the floor, so it starts in the crawl clip
    void StartCrawling(bool playFall)
    {
        if (crawling)
        {
            return;
        }
        crawling = true;

        // A link being crossed finishes after the fall (CrossDoorway waits)
        if (!traversingLink)
        {
            StopMoving();
        }
        motor.ResetMotion();
        // A fall cancels the attack
        if (state == State.Attack)
        {
            StartChase();
        }

        EnemyLegs legs = GetComponent<EnemyLegs>();
        if (legs != null)
        {
            legs.Release();
        }
        EnemyBody body = GetComponent<EnemyBody>();
        if (body != null)
        {
            body.Release();
        }

        UpdateCrawlSpeed();
        vision.SetEyeHeight(data.crawlEyeHeight);

        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule != null)
        {
            float height = data.crawlColliderHeight;
            capsule.direction = 1;
            capsule.radius = Mathf.Min(capsule.radius, height * 0.5f);
            capsule.height = height;
            capsule.center = new Vector3(0f, height * 0.5f - agent.baseOffset, 0f);
        }

        if (enemyAnimator != null)
        {
            if (playFall)
            {
                enemyAnimator.Fall();
            }
            else
            {
                enemyAnimator.StartOnFloor();
            }
        }
    }

    // ========================================================
    // SAVE
    // ========================================================

    // Back where it was left, facing the same way, with its crippled limbs as they were
    void ApplyRestoredState()
    {
        agent.Warp(restoredState.position);
        transform.rotation = restoredState.rotation;

        EnemyBody body = GetComponent<EnemyBody>();
        if (body != null)
        {
            body.SnapDeadArms();
        }
        EnemyDismember dismember = GetComponent<EnemyDismember>();
        if (dismember != null)
        {
            foreach (BodyPart limb in new[] { BodyPart.LeftArm, BodyPart.RightArm, BodyPart.LeftLeg, BodyPart.RightLeg })
            {
                if (health.IsSevered(limb))
                {
                    dismember.HideRestored(limb);
                }
            }
        }
        if (health.LegCrippled)
        {
            StartCrawling(false);
        }
    }

    void OnDied()
    {
        GameSession.MarkEnemyDead(saveKey);
    }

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
        return saveKey != null && !removedOnLoad && health != null && health.Health > 0f;
    }

    SavedEnemy CaptureState()
    {
        SavedEnemy state = new SavedEnemy
        {
            key = saveKey,
            position = transform.position,
            rotation = transform.rotation
        };
        health.WriteTo(state);
        return state;
    }

#if UNITY_EDITOR
    // Adds the UniqueId to enemies placed in the scenes before it existed (save the scene afterwards)
    void OnValidate()
    {
        UniqueId.EnsureOn(this);
    }
#endif

    bool TooFar()
    {
        return (player.transform.position - transform.position).sqrMagnitude > data.giveUpDistance * data.giveUpDistance;
    }

    // On the final leg and at its end
    bool Arrived()
    {
        return onFinalLeg && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + ArriveSlack;
    }

    // Turns in place at the motor's pace (call every frame while it should keep facing the point)
    void FaceTowards(Vector3 point)
    {
        motor.FacePoint(point);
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

    // The passage connects to a safe room (on either side): enemies never go through it nor bash it
    static bool LeadsToSafeRoom(Passage passage)
    {
        return passage != null && passage.LeadsToSafeRoom;
    }

    // The player is standing inside a safe room right now (the doorway doesn't count: no room there)
    bool PlayerInSafeRoom()
    {
        if (player == null)
        {
            return false;
        }
        Room room = RoomAt(player.transform.position);
        return room != null && room.IsSafeRoom;
    }

    // Never a player in a safe room (so going home it doesn't start over on seeing them in there).
    // Outside its territory it only chases a player that is in its territory or in its own room
    bool CanChase()
    {
        if (PlayerInSafeRoom())
        {
            return false;
        }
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
    // Hit zone on the floor: yellow while winding up (still turning), red during the lunge (locked; brighter
    // in the hit window), gray while recovering
    void DrawAttackZone()
    {
        Vector3 direction = attackPhase == AttackPhase.Windup ? Flat(transform.forward).normalized : lungeDirection;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }
        float reach = crawling ? data.crawlAttackRange : data.attackReach;
        Color color = Color.gray;
        if (attackPhase == AttackPhase.Windup)
        {
            color = Color.yellow;
        }
        else if (attackPhase == AttackPhase.Lunge)
        {
            float t = lungeTime > 0f ? (Time.time - attackPhaseStart) / lungeTime : 1f;
            color = t >= data.attackHitStart && t <= data.attackHitEnd ? Color.red : new Color(1f, 0.5f, 0f);
        }
        Vector3 center = transform.position - Vector3.up * (agent.baseOffset - 0.05f);
        Vector3 from = Quaternion.AngleAxis(-data.attackHitAngle, Vector3.up) * direction;
        UnityEditor.Handles.color = new Color(color.r, color.g, color.b, 0.35f);
        UnityEditor.Handles.DrawSolidArc(center, Vector3.up, from, data.attackHitAngle * 2f, reach);
        UnityEditor.Handles.color = color;
        UnityEditor.Handles.DrawWireArc(center, Vector3.up, from, data.attackHitAngle * 2f, reach);
    }

    void OnDrawGizmos()
    {
        if (!showDebug || !Application.isPlaying || agent == null)
        {
            return;
        }

        string roomName = currentRoom != null ? currentRoom.name : "-";
        string flags = (heldAtBorder ? " HELD" : "") + (insideTerritory ? "" : " OUTSIDE") + (traversingLink ? " LINK" : "")
            + (state == State.Search ? (searchLooking ? " LOOK" : "") + $" ({searchRoomsLeft} left)" : "")
            + (state == State.Attack ? $" {attackPhase}" + (attackHit ? " HIT" : "") : "")
            + (crawling ? " CRAWL" : "");
        if (state == State.Search)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(searchSpot, 0.4f);
        }
        if (state == State.Attack)
        {
            DrawAttackZone();
        }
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

    // The player walking into this enemy shoves it a little, so it can't pin them. Goes through agent.Move,
    // so it stays on the NavMesh. Ignored while crossing a passage, so the crossing isn't broken
    public void PushedByPlayer(Vector3 displacement)
    {
        if (shoved || traversingLink || agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink)
        {
            return;
        }
        displacement.y = 0f;
        agent.Move(displacement);
    }

    // True while crossing this passage and already past its middle (on the other side from where the crossing started)
    public bool HasCrossedMiddle(Passage passage)
    {
        if (!traversingLink || !agent.isOnOffMeshLink)
        {
            return false;
        }
        OffMeshLinkData link = agent.currentOffMeshLinkData;
        Component owner = link.owner as Component;
        if (owner == null || owner.GetComponent<Passage>() != passage)
        {
            return false;
        }
        return passage.SideOf(transform.position) != passage.SideOf(link.startPos);
    }

    // A moving door leaf is shoving this enemy (same push as the player gets): it stops crossing, gets
    // moved by the leaf and picks its way again from there (opening or bashing the door like before)
    public void PushedByDoor(Door door, Vector3 displacement)
    {
        // Already sliding out of the way: keep that landing. Picking a new one every frame the leaf still
        // touched made it wobble between targets and sometimes never arrive
        if (shoved)
        {
            return;
        }
        // A closing leaf shoving it back: shut in its face
        if (!door.StaysOpen)
        {
            RememberShutOut(door);
        }

        // Nowhere to land (the doorway floor is cut out of the NavMesh): leave it as it is. The leaf stops
        // at its body instead. Stopping a crossing without warping off the link left it stuck in the doorway
        Vector3 target = transform.position + displacement - Vector3.up * agent.baseOffset;
        if (!TryFindPushLanding(door.transform, target, displacement, out Vector3 landing))
        {
            return;
        }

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

        // Slides there over the next frames (UpdateShove). The agent stops syncing the transform meanwhile:
        // the start can be in the doorway, off the NavMesh
        shoveLanding = landing;
        shoveEndTime = Time.time + MaxShoveTime;
        shoved = true;
        motor.ResetMotion();
        StopMoving();
        agent.updatePosition = false;
        // Shoved by a door: the attack is lost
        if (state == State.Attack)
        {
            StartChase();
        }
    }

    // Slides the body flat towards the shove landing (height untouched: the Warp at the end sets it, so it
    // never sinks or pops out of the floor midway), then puts the agent there, which also takes it off a link.
    // Gives up sliding after MaxShoveTime and lands anyway
    void UpdateShove()
    {
        Vector3 position = transform.position;
        Vector3 flatTarget = new Vector3(shoveLanding.x, position.y, shoveLanding.z);
        transform.position = Vector3.MoveTowards(position, flatTarget, data.doorShoveSpeed * Time.deltaTime);
        if ((transform.position - flatTarget).sqrMagnitude > 0.0001f && Time.time < shoveEndTime)
        {
            return;
        }

        agent.Warp(shoveLanding);
        agent.updatePosition = true;
        motor.ResetMotion();
        shoved = false;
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
        crossingDoor = door;

        // A passage into a safe room: stays on this side without bashing. Checked on the passage itself,
        // because the link's end point can fall in the doorway, which belongs to no room
        if (LeadsToSafeRoom(passage))
        {
            agent.Warp(transform.position);
            StopMoving();
            traversingLink = false;
            RefuseCrossing();
            yield break;
        }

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

        // Lines up at the entry first, then walks straight across, both kept inside the clear width
        // of the passage so the body never clips the frame
        Vector3 start = ClampToPassage(passage, link.startPos) + Vector3.up * agent.baseOffset;
        Vector3 end = ClampToPassage(passage, link.endPos) + Vector3.up * agent.baseOffset;

        while (true)
        {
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

            doorShut = false;
            yield return CrossDoorway(door, start, end);
            if (!doorShut)
            {
                break;
            }
            // The door was shut in its face before the middle: let go and deal with it again from this side
            door.Release(this);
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
        // Shut in its face a moment ago: it doesn't open this one, it lets it close and bashes it down
        bool shutOut = door == shutOutDoor && Time.time < shutOutUntil;
        if (shutOut)
        {
            float waitUntil = Time.time + ShutOutCloseWait;
            while (!door.IsClosed && Time.time < waitUntil)
            {
                yield return null;
            }
        }

        if (data.Can(EnemyCapabilities.OpenDoors) && !shutOut)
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

    // ========================================================
    // HEARING
    // ========================================================

    // A noise of the player (footsteps, a shot) within this radius of where it was made (Noise.Emit).
    // Through walls it carries only part of the way; some noises (shots) only within the same room
    public void Hear(Vector3 position, float radius, bool sameRoomOnly = false)
    {
        if (!enabled || data == null || health.IsDead)
        {
            return;
        }
        // Only heard in the room it was made in (both rooms known and different: not heard)
        if (sameRoomOnly)
        {
            Room noiseRoom = RoomAt(position);
            if (noiseRoom != null && currentRoom != null && noiseRoom != currentRoom)
            {
                return;
            }
        }
        float range = radius * data.hearing;
        Vector3 ears = transform.position + Vector3.up * (1.5f - agent.baseOffset);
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
        Alert(position);
    }

    // Knows where the player is (heard, shot): tracks them for a while and goes after them if it may
    void Alert(Vector3 position)
    {
        lastKnownPosition = position;
        lastSeenTime = Time.time;
        trackUntil = Mathf.Max(trackUntil, Time.time + data.trackingTime);
        if ((state == State.Idle || state == State.Return || state == State.Search) && CanChase())
        {
            StartChase();
        }
    }

    // Something solid between two points (walls, door leaves); bodies don't count
    bool SolidBetween(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        int count = Physics.RaycastNonAlloc(from, offset.normalized, obstacleHits, offset.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!IgnoredObstacle(obstacleHits[i].collider))
            {
                return true;
            }
        }
        return false;
    }

    // A door shut in its face: for a while it bashes that door instead of opening it (else it opened it again
    // right away and the door never stayed shut)
    void RememberShutOut(Door door)
    {
        shutOutDoor = door;
        shutOutUntil = Time.time + ShutOutMemory;
    }

    // Walks to the entry and then across, checking the door every step: shut on it before the middle, it stops
    // (doorShut; TraverseLink opens or bashes it again). Past the middle it shoves the door open again and goes on.
    // (Walking straight without looking let it go right through a door closed before the leaf ever touched it)
    IEnumerator CrossDoorway(Door door, Vector3 start, Vector3 end)
    {
        foreach (Vector3 target in new[] { start, end })
        {
            while (IsFalling || !motor.StepStraight(target))
            {
                if (door != null && !door.StaysOpen)
                {
                    if (!HasCrossedMiddle(door))
                    {
                        doorShut = true;
                        RememberShutOut(door);
                        yield break;
                    }
                    door.Hold(this);
                }
                yield return null;
            }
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
        else if (state == State.Search)
        {
            NextSearchSpot();
        }
        else
        {
            state = State.Idle;
        }
    }
}
