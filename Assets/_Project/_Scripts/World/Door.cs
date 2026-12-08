using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

// Door that swings away from whoever opens it (Resident Evil 7 style).
// Interact button: closed → opens a crack (peekAngle), ajar → swings fully open, fully open → closes.
// Walking into it opens it only as far as the player pushes; the leaf moves ahead of them keeping a small gap.
// A moving leaf pushes bodies in its way: along its swing when they are in the middle of it, sideways off
// the tip when they are at its edge, whichever is the shorter push. A closing leaf pushes enemies that haven't
// crossed the doorway's middle back out on their side; it rests against the ones past the middle and closes
// as they leave. A body that can't be moved stops the leaf instead.
// The player is slowed down only while pushing the leaf.
// Doors forced or held open by enemies close by themselves; player-opened ones only with autoClose.
// When closed it stays locked for enemies: they bash it until its health runs out,
// which forces it open. It never breaks, and its health is restored once it closes again.
// Locks (key item or a bolt on one side) keep it shut for everyone until the player unlocks it:
// it can't be pushed, enemies don't path through it and their blows do nothing
public class Door : Passage, IBashable, IInteractable, IInteractionPrompt
{
    public enum BoltSide { None, SideA, SideB }

    [Header("Lock")]
    [Tooltip("Puzzle on the lock (child of the hinge), requiring the key. Trying the locked door opens the inventory " +
             "beside the lock; using the key there unlocks it (its onSolved and onRestoredSolved call UnlockWithKey)")]
    [SerializeField] PuzzleObject keyLock;
    [Tooltip("Without Key Lock: item used automatically from the inventory when trying the door. Empty = no key lock")]
    [SerializeField] ItemData key;
    [Tooltip("Without Key Lock: removes the key from the inventory when it unlocks this door")]
    [SerializeField] bool consumeKey;
    [Tooltip("Without Key Lock: shown when trying the door without the key. Empty: \"Está trancada.\"")]
    [SerializeField] string lockedMessage;
    [Tooltip("Distance from the lock to the puzzle camera")]
    [SerializeField] float lockCameraDistance = 0.6f;
    [Tooltip("Bolted shut: only the player on this side can open it. Once unbolted it's a normal door. " +
             "Add a UniqueId to this object to keep it unbolted in saves")]
    [SerializeField] BoltSide bolt = BoltSide.None;

    [Header("Movement")]
    [SerializeField] Transform hinge;
    [SerializeField] float openAngle = 100f;
    [Tooltip("Degrees per second when swinging fully open (interact, pushed past the threshold, enemies)")]
    [FormerlySerializedAs("rotateSpeed")]
    [SerializeField] float openSpeed = 240f;
    [Tooltip("Degrees per second² to reach openSpeed, also used to brake before fully open")]
    [SerializeField] float openAcceleration = 600f;
    [Tooltip("Degrees per second when closing")]
    [SerializeField] float closeSpeed = 180f;
    [Tooltip("Degrees per second² to reach closeSpeed, also used to brake before fully closed")]
    [SerializeField] float closeAcceleration = 400f;
    [Tooltip("Seconds the door stays open after the player left the leaf's swing path and no one else is using it")]
    [SerializeField] float closeDelay = 1.5f;
    [Tooltip("Player-opened door also closes by itself after closeDelay. Doors forced or held open by enemies always do")]
    [SerializeField] bool autoClose = false;

    [Header("Player")]
    [Tooltip("When off, only enemies can open this door")]
    [SerializeField] bool playerCanOpen = true;
    [Tooltip("Max distance from the door center or the leaf to open/close it with the interact button")]
    [SerializeField] float interactDistance = 2f;
    [Tooltip("Angle the interact button opens a closed door to: a crack to peek through. Pressing again opens it fully")]
    [SerializeField] float peekAngle = 25f;
    [Tooltip("How much slower the player walks while pushing this door, in % of their speed")]
    [Range(0f, 90f)]
    [SerializeField] float pushSlowdown = 40f;
    [Tooltip("Width in meters of the magnet zone around the player. The leaf may enter it but is pushed back out softly. Shrinks near the hinge, where the leaf can't get away")]
    [SerializeField] float pushClearance = 0.15f;
    [Tooltip("Seconds the magnet takes to push the leaf out of its zone. Higher = softer. The leaf never touches the player regardless")]
    [SerializeField] float pushSoftness = 0.1f;
    [Tooltip("Seconds the player takes to get back to full speed after the push ends")]
    [SerializeField] float pushSlowdownRecovery = 0.5f;
    [Tooltip("Closing door and player near the leaf tip: if sliding them off the tip takes at most this many meters, " +
             "the door keeps closing and shoves them instead of stopping. Deeper in the swing the magnet holds the leaf off")]
    [SerializeField] float closePushTolerance = 0.3f;

    [Header("Interaction prompt")]
    [Tooltip("Optional: where the prompt's arrowhead points (e.g. a point on the handle, child of the leaf so it swings with it). " +
             "If empty, the center of the leaf")]
    [SerializeField] Transform promptPoint;

    [Header("Health")]
    [Tooltip("Bash damage needed to force the door open")]
    [SerializeField] float maxHealth = 30f;

    [Header("Enemies")]
    [Tooltip("Gap in meters the leaf keeps from an enemy's body, stopping or pushing (the enemy's magnet)")]
    [SerializeField] float enemyClearance = 0.1f;

    [Header("NavMesh")]
    [Tooltip("Cuts the leaf out of the NavMesh while it stands still (any angle), so enemies path around it instead of through it")]
    [SerializeField] bool carveLeaf = true;
    [Tooltip("Seconds the leaf must stand still before it's cut out again after moving")]
    [SerializeField] float carveDelay = 0.2f;

    // Whoever is keeping the door open (enemy walking through)
    readonly HashSet<Component> holders = new();
    readonly List<NavMeshObstacle> leafObstacles = new();

    Quaternion closedRotation;
    float currentAngle;
    float targetAngle;
    // Signed degrees per second
    float angularVelocity;
    // True on frames the player is pushing the leaf ahead of them
    bool beingPushed;
    // Target is the fully open angle (not a peek or a pushed-ajar position)
    bool fullyOpen;
    // Close was asked for and the door hasn't given up: the magnet may hold the leaf off the player for a while,
    // but it goes on closing once they leave. Cleared by opening it again (E, enemy, pushed all the way open)
    bool closePending;
    // Last opened by an enemy (held or bashed open): closes by itself even without autoClose
    bool openedByEnemy;
    float currentHealth;
    float closeTimer;
    Object currentBasher;
    Transform player;
    PlayerController playerController;
    CharacterController playerBody;
    // Horizontal reach of the leaf from the hinge, used to know what the swing can hit
    float leafLength;
    // Lock state. Key locks are saved by their PuzzleObject; the bolt by this door's UniqueId (when it has one)
    bool keyLocked;
    bool bolted;
    string boltSaveKey;

    // Half the leaf thickness, measured from its collider
    float leafHalfThickness = 0.05f;
    // Extra safety margin on top of the exact touching distance
    const float ContactMargin = 0.01f;
    // Degrees per second the leaf has to be swinging at for shutting to sound like a slam
    const float SlamMinSpeed = 20f;
    // Added to every shove of an enemy out of the leaf's way, so one shove clears it for a while
    const float EnemyShoveExtra = 0.15f;
    // Distance over which pushClearance fades out when getting close to the hinge
    const float ClearanceFade = 0.3f;
    // Frames the push looks ahead along the player's intended movement, covering update order and
    // the tiny clearance near the hinge. Intended (not actual) velocity, so a blocked player still pushes
    const float PushLookAheadFrames = 2f;

    // Multiplier applied to the player's speed while pushing (40% slowdown = 0.6)
    public float PushSpeedMultiplier => 1f - pushSlowdown / 100f;

    // Fully open, so it can be walked through
    public override bool IsOpen => fullyOpen && Mathf.Abs(Mathf.Abs(currentAngle) - openAngle) < 1f;
    public bool IsClosed => targetAngle == 0f && Mathf.Abs(currentAngle) < 1f;
    // Fully open or on its way there (nobody is closing it)
    public bool StaysOpen => fullyOpen;
    public float Health => currentHealth;
    public float MaxHealth => maxHealth;
    public bool IsLocked => keyLocked || bolted;

    // Locked doors are closed to every enemy, whatever the passage permissions say
    public override bool Allows(EnemyData enemy)
    {
        return !IsLocked && base.Allows(enemy);
    }

    // ---------- Interaction prompt: only the key, without a name ----------

    public string PromptLabel => null;

    // Follows the leaf, so it stays on the door while it swings
    public Vector3 PromptAnchor
    {
        get
        {
            if (promptPoint != null)
            {
                return promptPoint.position;
            }
            foreach (Collider leaf in hinge.GetComponentsInChildren<Collider>())
            {
                if (!leaf.isTrigger)
                {
                    return leaf.bounds.center;
                }
            }
            return hinge.position;
        }
    }

    // Same conditions as Interact, so the key only shows when pressing it would do something
    public bool PromptVisible
    {
        get
        {
            return playerCanOpen && player != null && DistanceToPlayer() <= interactDistance;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        closedRotation = hinge.localRotation;
        currentHealth = maxHealth;
        keyLocked = key != null || keyLock != null;
        bolted = bolt != BoltSide.None;
        // Opened in this session (or in the loaded save) already
        boltSaveKey = UniqueId.KeyOf(this);
        if (bolted && GameSession.TryGetPuzzleProgress(boltSaveKey, out bool[] unbolted) && unbolted.Length == 1 && unbolted[0])
        {
            bolted = false;
        }
        leafLength = MeasureLeafLength();
        leafHalfThickness = MeasureLeafHalfThickness();
        if (carveLeaf)
        {
            AddLeafObstacle();
        }
    }

    // NavMeshObstacle matching the leaf's box collider, turned on only while the leaf stands still (UpdateCarving).
    // Carves only while stationary: a moving leaf is handled by SweepBodies, and recarving every frame is expensive
    void AddLeafObstacle()
    {
        foreach (BoxCollider box in hinge.GetComponentsInChildren<BoxCollider>())
        {
            if (box.isTrigger)
            {
                continue;
            }
            NavMeshObstacle obstacle = box.GetComponent<NavMeshObstacle>();
            if (obstacle == null)
            {
                obstacle = box.gameObject.AddComponent<NavMeshObstacle>();
            }
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = box.center;
            obstacle.size = box.size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            obstacle.carvingTimeToStationary = carveDelay;
            obstacle.enabled = false;
            leafObstacles.Add(obstacle);
        }
    }

    // True when an enemy is close enough to the leaf that its cut (which also grows by the agent radius)
    // would reach under it, e.g. one standing behind the open leaf
    bool EnemyHuggingLeaf()
    {
        Vector3 axis = (hinge.parent.rotation * closedRotation) * Vector3.up;
        Vector3 leafDir = Vector3.ProjectOnPlane(hinge.rotation * Vector3.right, axis).normalized;
        foreach (EnemyBrain enemy in EnemyBrain.All)
        {
            Vector3 offset = HorizontalOffset(enemy.transform.position);
            float along = Mathf.Clamp(Vector3.Dot(offset, leafDir), 0f, leafLength);
            // The cut reaches the leaf's half thickness plus the NavMesh agent radius: a center inside that
            // would be off the NavMesh. Body radius + a margin keeps the center safely out of it
            float reach = enemy.BodyRadius + leafHalfThickness + enemyClearance + 0.1f;
            if ((offset - leafDir * along).sqrMagnitude < reach * reach)
            {
                return true;
            }
        }
        return false;
    }

    // Carves the leaf out while it stands still at any angle, unless an enemy is so close the cut (leaf + agent radius)
    // would take the floor from under it: that left it off the NavMesh, stuck and bobbing. Moving, SweepBodies handles
    // bodies, and the EnemyMotor slides along leaves the NavMesh doesn't know about
    void UpdateCarving()
    {
        // Any angle but shut (the doorway is cut anyway), standing still, nobody close enough to lose the floor
        bool still = !beingPushed && Mathf.Approximately(currentAngle, targetAngle) && Mathf.Approximately(angularVelocity, 0f);
        bool carve = still && Mathf.Abs(currentAngle) > 1f && !EnemyHuggingLeaf();
        foreach (NavMeshObstacle obstacle in leafObstacles)
        {
            if (obstacle != null && obstacle.enabled != carve)
            {
                obstacle.enabled = carve;
            }
        }
    }

    void Start()
    {
        // The player may stand in the swing path without ever entering the trigger
        if (player == null)
        {
            PlayerController controller = FindFirstObjectByType<PlayerController>();
            if (controller != null)
            {
                SetPlayer(controller);
            }
        }
    }

    void Update()
    {
        // Holders destroyed while holding (e.g. enemy killed in the doorway) stop counting
        holders.RemoveWhere(holder => holder == null);


        // Test: closes after the delay even with the player in the way; the push magnet keeps the leaf off them.
        // (Before, the delay only counted while PlayerInSwingPath was false)
        if ((autoClose || openedByEnemy) && targetAngle != 0f && holders.Count == 0)
        {
            closeTimer -= Time.deltaTime;
            if (closeTimer <= 0f)
            {
                Close();
            }
        }

        float previousAngle = currentAngle;
        bool wasPushed = beingPushed;
        UpdatePush();

        // While pushed the leaf angle is set directly by UpdatePush, following the player
        if (!beingPushed)
        {
            // Push just stopped: the leaf stays where the player left it (or resumes closing, if a close is pending)
            if (wasPushed && !fullyOpen)
            {
                angularVelocity = 0f;
            }
            MoveToTarget();
        }

        // Shut: the close is done, a later push opens the door normally
        if (closePending && targetAngle == 0f && Mathf.Abs(currentAngle) < 0.01f)
        {
            closePending = false;
        }

        // Bodies in the way are moved before the leaf is drawn at its new angle
        if (currentAngle != previousAngle)
        {
            SweepBodies(previousAngle);
        }
        hinge.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
        UpdateCarving();
        PlayMotionSounds();
    }

    // One sound when it leaves the frame (opened, pushed or forced) and one when it's fully shut again
    void PlayMotionSounds()
    {
        bool shut = Mathf.Abs(currentAngle) < 0.5f;
        // Doors that start open (or are restored open from a save) make no sound when the scene starts
        if (Time.timeSinceLevelLoad < 0.5f)
        {
            wasShut = shut;
            return;
        }
        if (shut != wasShut)
        {
            bashSoundPlayed = false;
            SoundBank.Play(shut ? Sounds.DoorClose : Sounds.DoorOpen, hinge.position + Vector3.up * 1.2f, 0.9f);
            wasShut = shut;
        }
    }

    // ========================================================
    // MOTION
    // ========================================================

    // Accelerates towards the target angle and brakes so it arrives without a hard stop
    void MoveToTarget()
    {
        float distance = targetAngle - currentAngle;
        if (Mathf.Approximately(distance, 0f) && Mathf.Approximately(angularVelocity, 0f))
        {
            return;
        }

        bool closing = Mathf.Abs(targetAngle) < Mathf.Abs(currentAngle);
        float maxSpeed = closing ? closeSpeed : openSpeed;
        float acceleration = closing ? closeAcceleration : openAcceleration;

        // Fastest speed that can still brake in time
        float desired = Mathf.Sign(distance) * Mathf.Min(maxSpeed, Mathf.Sqrt(2f * acceleration * Mathf.Abs(distance)));
        angularVelocity = Mathf.MoveTowards(angularVelocity, desired, acceleration * Time.deltaTime);

        float step = angularVelocity * Time.deltaTime;
        if (Mathf.Abs(distance) < 0.01f || (Mathf.Sign(step) == Mathf.Sign(distance) && Mathf.Abs(step) >= Mathf.Abs(distance)))
        {
            // Shut: slams as hard as it was swinging
            if (targetAngle == 0f && Mathf.Abs(angularVelocity) > SlamMinSpeed)
            {
                SoundBank.Play(Sounds.DoorSlam, transform.position + Vector3.up * 1.2f, Mathf.Clamp01(Mathf.Abs(angularVelocity) / closeSpeed));
            }
            currentAngle = targetAngle;
            angularVelocity = 0f;
        }
        else
        {
            currentAngle += step;
        }
    }

    // ========================================================
    // PUSHING BODIES
    // ========================================================

    // Pushes the player and enemies out of the way of the leaf that just moved from previousAngle.
    // A body that couldn't be moved far enough (wall behind it) stops the leaf at its contact
    void SweepBodies(float previousAngle)
    {
        float direction = Mathf.Sign(previousAngle != 0f ? previousAngle : currentAngle);
        float from = Mathf.Abs(previousAngle);
        float to = Mathf.Abs(currentAngle);

        // The player pushing the leaf is behind it, never in front
        if (player != null && playerController != null && !beingPushed)
        {
            float contact = PlayerContactDistance();
            if (TryGetPush(player.position, contact, direction, from, to, out Vector3 push))
            {
                // Closing with the player near the tip: always off the tip. Rotating them along with the leaf
                // (often the shorter push in a single frame) would carry them into the doorway and jam the door
                Vector3 offset = HorizontalOffset(player.position);
                float offTip = leafLength + contact - offset.magnitude;
                if (to < from && offTip <= closePushTolerance && offset.sqrMagnitude > 0.000001f)
                {
                    push = offset.normalized * offTip;
                }
                playerController.PushBy(push);
                to = LimitBy(player.position, contact, direction, from, to);
            }
        }

        // Copy: a pushed enemy may leave the list
        bool closing = to < from;
        foreach (EnemyBrain enemy in new List<EnemyBrain>(EnemyBrain.All))
        {
            // The clearance keeps the leaf a little off the body, whether it stops at it or pushes it
            float contact = enemy.BodyRadius + leafHalfThickness + ContactMargin + enemyClearance;
            if (!TryGetPush(enemy.transform.position, contact, direction, from, to, out Vector3 push))
            {
                continue;
            }
            bool holder = holders.Contains(enemy);
            bool crossedMiddle = closing && enemy.HasCrossedMiddle(this);

            // Closed on an enemy crossing it, past the middle: it forces the door back open (away from itself)
            // and keeps going. Before the middle the leaf wins and shoves it back out (below)
            if (holder && crossedMiddle && !LeadsToSafeRoom)
            {
                Open(enemy.transform.position, keepAjarSide: false);
                openedByEnemy = true;
                to = from;
                continue;
            }

            // Opening: never shove the enemy holding the door off its own crossing.
            // Closing: one past the middle isn't shoved either; the leaf rests on it and closes as it walks away
            bool shove = closing ? !crossedMiddle : !holder;
            if (shove)
            {
                // Closing: back out on its own side. Opening: the leaf's usual push
                Vector3 displacement = closing ? PushOut(enemy.transform.position, contact, direction) : push;
                if (displacement.sqrMagnitude < 0.000001f)
                {
                    displacement = HorizontalOffset(enemy.transform.position).normalized * 0.01f;
                }
                // One clear shove with room to spare. The bare push is often millimeters: shoving by that
                // every frame stopped and re-landed the enemy over and over (stuck, flickering in the floor)
                enemy.PushedByDoor(this, displacement + displacement.normalized * EnemyShoveExtra);
            }
            to = LimitBy(enemy.transform.position, contact, direction, from, to);
        }

        if (!Mathf.Approximately(to, Mathf.Abs(currentAngle)))
        {
            currentAngle = to * direction;
            angularVelocity = 0f;
        }
    }

    // Displacement that takes a body out of the way of a leaf going from 'from' to 'to' (absolute angles):
    // rotated along the swing, or slid off the tip away from the hinge, whichever is shorter
    bool TryGetPush(Vector3 position, float contact, float direction, float from, float to, out Vector3 push)
    {
        push = Vector3.zero;
        if (!TryGetOverlap(position, contact, direction, from, to, out float angle, out float required))
        {
            return false;
        }

        Vector3 offset = HorizontalOffset(position);
        float distance = offset.magnitude;
        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        Vector3 axis = closedWorld * Vector3.up;

        Vector3 alongSwing = Quaternion.AngleAxis((required - angle) * direction, axis) * offset - offset;
        Vector3 outward = distance > 0.001f ? offset / distance : closedWorld * Vector3.right;
        Vector3 offTip = outward * (leafLength + contact - distance);

        push = offTip.sqrMagnitude < alongSwing.sqrMagnitude ? offTip : alongSwing;
        return true;
    }

    // Leaf angle (absolute) to stop at if the body is still in the way after being pushed
    float LimitBy(Vector3 position, float contact, float direction, float from, float to)
    {
        if (!TryGetOverlap(position, contact, direction, from, to, out float angle, out _))
        {
            return to;
        }

        float margin = AngularMargin(HorizontalOffset(position).magnitude, contact);
        return to < from
            ? Mathf.Clamp(angle + margin, to, from)
            : Mathf.Clamp(angle - margin, from, to);
    }

    // Push that takes a body out of a closing leaf's way without crossing the doorway:
    // on the side the leaf swings into, off its tip (away from the hinge), since pushing back would go into the leaf;
    // on the other side, straight away from the closed leaf's line
    Vector3 PushOut(Vector3 position, float contact, float direction)
    {
        // A positive angle swings the leaf towards the door's local -Z side
        float leafSide = -direction;
        float side = SideOf(position);

        if (side == leafSide)
        {
            Vector3 offset = HorizontalOffset(position);
            float distance = offset.magnitude;
            Quaternion closedWorld = hinge.parent.rotation * closedRotation;
            Vector3 outward = distance > 0.001f ? offset / distance : closedWorld * Vector3.right;
            return outward * Mathf.Max(0f, leafLength + contact - distance);
        }

        float depth = Mathf.Abs(Vector3.Dot(position - transform.position, transform.forward));
        return transform.forward * side * Mathf.Max(0f, contact - depth + ContactMargin);
    }

    // True when a body is in front of the moving leaf and overlaps it at 'to'.
    // angle: the body's angle around the hinge (positive towards the open side).
    // required: the angle the body has to be moved to so it clears the leaf
    bool TryGetOverlap(Vector3 position, float contact, float direction, float from, float to, out float angle, out float required)
    {
        angle = 0f;
        required = 0f;
        float distance = HorizontalOffset(position).magnitude;
        if (distance >= leafLength + contact)
        {
            return false;
        }

        angle = AngleAround(position, direction);
        float margin = AngularMargin(distance, contact);
        bool closing = to < from;

        // Bodies behind the leaf: it moves away from them
        if (closing ? angle > from : angle < from)
        {
            return false;
        }

        required = closing ? to - margin : to + margin;
        return closing ? angle > required : angle < required;
    }

    // Angle the leaf has to keep from a body's center so it doesn't touch it
    static float AngularMargin(float distance, float contact)
    {
        return distance > contact ? Mathf.Asin(contact / distance) * Mathf.Rad2Deg : 90f;
    }

    // Angle of a position around the hinge for a given swing direction: 0 = closed leaf line,
    // positive = towards the open leaf, negative = the other side of the doorway
    float AngleAround(Vector3 position, float direction)
    {
        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        return Vector3.SignedAngle(closedWorld * Vector3.right, HorizontalOffset(position), closedWorld * Vector3.up) * direction;
    }

    float PlayerContactDistance()
    {
        float bodyRadius = playerBody != null ? playerBody.radius + playerBody.skinWidth : 0.5f;
        return bodyRadius + leafHalfThickness + ContactMargin;
    }

    // Offset from the hinge, flattened onto the swing plane
    Vector3 HorizontalOffset(Vector3 position)
    {
        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        return Vector3.ProjectOnPlane(position - hinge.position, closedWorld * Vector3.up);
    }

    // ========================================================
    // OPEN / CLOSE
    // ========================================================

    // For the open / close sounds
    bool wasShut = true;
    // The break-in sound plays once per forcing, not on every blow
    bool bashSoundPlayed;

    // Keeps the door open while held (enemies walking through), swinging away from the holder
    public void Hold(Component holder)
    {
        // Safe room doors never open for enemies, nor a door held shut for a scripted moment
        if (IsLocked || LeadsToSafeRoom || HeldShut)
        {
            return;
        }
        openedByEnemy = true;
        if (!fullyOpen)
        {
            // Already open some way toward it (the player opened it): it pushes it on the way it goes instead of
            // flipping it shut and open the other way. Not held yet, so the leaf can shove it out of its way;
            // it holds once the door is open and it comes back to cross
            if (OpeningToward(holder.transform.position))
            {
                Open(holder.transform.position, keepAjarSide: true);
                return;
            }
            Open(holder.transform.position, keepAjarSide: false);
        }
        holders.Add(holder);
    }

    // The leaf is open (or opening) toward this position's side
    bool OpeningToward(Vector3 position)
    {
        float side = Mathf.Abs(currentAngle) > 1f ? Mathf.Sign(currentAngle) : targetAngle != 0f ? Mathf.Sign(targetAngle) : 0f;
        return side != 0f && side != OpenDirection(position);
    }

    public void Release(Component holder)
    {
        holders.Remove(holder);
    }

    // Swings fully open away from the given position.
    // keepAjarSide: an ajar door keeps opening to the side it's already on (the player's E).
    // Enemies always open it away from themselves: keeping the side could swing the leaf into the enemy opening
    // it, which shoved it off its crossing, and it came back and held the door again, over and over
    void Open(Vector3 openerPosition, bool keepAjarSide = true)
    {
        float direction = OpenDirection(openerPosition);
        // Keep the side it's already open (or opening) to
        if (keepAjarSide && (currentAngle != 0f || targetAngle != 0f))
        {
            direction = Mathf.Sign(currentAngle != 0f ? currentAngle : targetAngle);
        }
        targetAngle = openAngle * direction;
        fullyOpen = true;
        closePending = false;
        closeTimer = closeDelay;
    }

    // Opens a closed door just a crack, away from the given position
    void Peek(Vector3 openerPosition)
    {
        targetAngle = Mathf.Min(peekAngle, openAngle) * OpenDirection(openerPosition);
        fullyOpen = false;
        closePending = false;
        closeTimer = closeDelay;
    }

    // For scripted moments (the boss bursting through it): swings shut like the player closing it
    public void CloseNow()
    {
        Close();
    }

    // Kept shut for a scripted moment (the boss ambush): Hollows can't open, hold or bash it
    public bool HeldShut { get; set; }

    // Shut this instant, no swing (nobody is watching when it's used)
    public void SnapShut()
    {
        holders.Clear();
        currentBasher = null;
        targetAngle = 0f;
        currentAngle = 0f;
        angularVelocity = 0f;
        fullyOpen = false;
        closePending = false;
        openedByEnemy = false;
        hinge.localRotation = closedRotation;
        UpdateCarving();
        wasShut = true;
    }

    void Close()
    {
        targetAngle = 0f;
        fullyOpen = false;
        closePending = true;
        openedByEnemy = false;
        currentHealth = maxHealth;
    }

    // ========================================================
    // SWING PATH
    // ========================================================

    // True when closing from the current angle would sweep the leaf through the player
    bool PlayerInSwingPath()
    {
        if (player == null || Mathf.Abs(currentAngle) < 0.5f)
        {
            return false;
        }

        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        Vector3 axis = closedWorld * Vector3.up;
        Vector3 closedDir = closedWorld * Vector3.right;
        Vector3 toPlayer = Vector3.ProjectOnPlane(player.position - hinge.position, axis);
        float radius = (playerBody != null ? playerBody.radius : 0.4f) + leafHalfThickness;

        if (toPlayer.magnitude > leafLength + radius)
        {
            return false;
        }

        // Center inside the wedge the leaf sweeps while closing (between the closed line and the leaf now)
        float playerAngle = Vector3.SignedAngle(closedDir, toPlayer, axis);
        if (playerAngle >= Mathf.Min(0f, currentAngle) && playerAngle <= Mathf.Max(0f, currentAngle))
        {
            return true;
        }

        // Outside it, only the leaf's final (closed) position can still reach the body.
        // Behind the open leaf doesn't count: closing moves the leaf away from there
        float along = Mathf.Clamp(Vector3.Dot(toPlayer, closedDir), 0f, leafLength);
        return (toPlayer - closedDir * along).magnitude < radius;
    }

    // Farthest horizontal point of the leaf colliders from the hinge
    float MeasureLeafLength()
    {
        float length = 0f;
        foreach (Collider leaf in hinge.GetComponentsInChildren<Collider>())
        {
            if (leaf.isTrigger)
            {
                continue;
            }
            Bounds bounds = leaf.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    hinge.position.y,
                    (i & 2) == 0 ? bounds.min.z : bounds.max.z);
                length = Mathf.Max(length, Vector3.Distance(corner, hinge.position));
            }
        }
        return length > 0f ? length : 1.2f;
    }

    // Half the thickness of the leaf collider, across the leaf (hinge local Z)
    float MeasureLeafHalfThickness()
    {
        foreach (Collider leaf in hinge.GetComponentsInChildren<Collider>())
        {
            if (!leaf.isTrigger && leaf is BoxCollider box)
            {
                Vector3 size = Vector3.Scale(box.size, box.transform.lossyScale);
                return Mathf.Abs(size.z) / 2f;
            }
        }
        return 0.05f;
    }

    // Lock label above the door
    protected override void OnDrawGizmos()
    {
        base.OnDrawGizmos();
#if UNITY_EDITOR
        bool hasKey = Application.isPlaying ? keyLocked : key != null || keyLock != null;
        bool hasBolt = Application.isPlaying ? bolted : bolt != BoltSide.None;
        if (hasKey || hasBolt)
        {
            string keyName = key != null ? key.ItemName : "puzzle";
            string label = hasKey ? $"LOCK: {keyName}" : $"BOLT ({bolt})";
            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.4f, label, Map.LabelStyle(new Color(1f, 0.85f, 0.2f)));
        }
#endif
    }

    // Swing area of the leaf (selected door only). Red while the player blocks it in Play mode
    void OnDrawGizmosSelected()
    {
        if (hinge == null)
        {
            return;
        }

        float length = Application.isPlaying ? leafLength : MeasureLeafLength();
        Quaternion closedWorld = (hinge.parent != null ? hinge.parent.rotation : Quaternion.identity)
            * (Application.isPlaying ? closedRotation : hinge.localRotation);
        Vector3 axis = closedWorld * Vector3.up;
        Vector3 closedDir = closedWorld * Vector3.right;

        Gizmos.color = Application.isPlaying && PlayerInSwingPath() ? Color.red : new Color(1f, 0.6f, 0f);
        const int Segments = 20;
        Vector3 previous = hinge.position + Quaternion.AngleAxis(-openAngle, axis) * closedDir * length;
        Gizmos.DrawLine(hinge.position, previous);
        for (int i = 1; i <= Segments; i++)
        {
            float angle = Mathf.Lerp(-openAngle, openAngle, i / (float)Segments);
            Vector3 point = hinge.position + Quaternion.AngleAxis(angle, axis) * closedDir * length;
            Gizmos.DrawLine(previous, point);
            previous = point;
        }
        Gizmos.DrawLine(hinge.position, previous);
    }

    void SetPlayer(PlayerController controller)
    {
        player = controller.transform;
        playerController = controller;
        playerBody = controller.GetComponent<CharacterController>();
    }

    // +1 or -1: the swing direction that moves the leaf away from the position.
    // A positive angle around Y swings the leaf towards the door's local -Z side
    float OpenDirection(Vector3 position)
    {
        float side = transform.InverseTransformPoint(position).z;
        return side >= 0f ? 1f : -1f;
    }

    // ========================================================
    // PLAYER: INTERACT AND PUSH
    // ========================================================

    // Interact button: closed → opens a crack, ajar → opens fully, fully open (or opening) → closes
    public void Interact()
    {
        // The PlayerInteractor only calls this when the player aims at the door within reach. No trigger check:
        // from the room the door swung into, the open leaf sits beside the doorway, outside the trigger
        if (!playerCanOpen || player == null || DistanceToPlayer() > interactDistance)
        {
            return;
        }

        if (IsLocked)
        {
            TryUnlock();
            return;
        }

        // The player takes over: it no longer closes by itself unless autoClose
        openedByEnemy = false;

        if (fullyOpen)
        {
            Close();
        }
        else if (Mathf.Abs(currentAngle) > 1f)
        {
            Open(player.position);
        }
        else
        {
            Peek(player.position);
        }
    }

    // Locked door tried by the player: the bolt opens from its own side, the key is used if they carry it.
    // Unlocking only unlocks: the next press opens it
    void TryUnlock()
    {
        Vector3 soundPoint = transform.position + Vector3.up * 1.2f;
        if (bolted)
        {
            bool onBoltSide = SideOf(player.position) < 0f == (bolt == BoltSide.SideA);
            if (!onBoltSide)
            {
                SoundBank.Play(Sounds.DoorLocked, soundPoint);
                WorldMessage.Show("It's locked from the other side.");
                return;
            }
            bolted = false;
            GameSession.SetPuzzleProgress(boltSaveKey, new[] { true });
            SoundBank.Play(Sounds.DoorUnlock, soundPoint);
            WorldMessage.Show("You slid the bolt open.");
            return;
        }

        // Lock puzzle: camera on the lock from the player's side, inventory beside it
        if (keyLock != null)
        {
            Vector3 lockPoint = keyLock.transform.position;
            Vector3 toPlayer = transform.forward * SideOf(player.position);
            Transform cameraPoint = keyLock.CameraPoint;
            cameraPoint.position = lockPoint + toPlayer * lockCameraDistance + Vector3.up * 0.1f;
            cameraPoint.rotation = Quaternion.LookRotation(lockPoint - cameraPoint.position);
            keyLock.Interact();
            return;
        }

        Inventory inventory = FindFirstObjectByType<Inventory>();
        if (inventory == null || inventory.CountOf(key) <= 0)
        {
            SoundBank.Play(Sounds.DoorLocked, soundPoint);
            WorldMessage.Show(string.IsNullOrEmpty(lockedMessage) ? "It's locked." : lockedMessage);
            return;
        }
        // Keys are kept after use
        if (consumeKey && !key.IsKey)
        {
            inventory.Consume(key, 1);
        }
        keyLocked = false;
        SoundBank.Play(Sounds.DoorUnlock, soundPoint);
        WorldMessage.Show(Loc.F("Used {0}.", key.ItemName));
    }

    // Called by the lock puzzle when the key is used on it, or when a save loads with it already solved
    public void UnlockWithKey()
    {
        if (!keyLocked)
        {
            return;
        }
        keyLocked = false;
        if (Time.timeSinceLevelLoad > 0.1f)
        {
            SoundBank.Play(Sounds.DoorUnlock, transform.position + Vector3.up * 1.2f);
        }
    }

    // Flat distance from the player to the door center or to the leaf, whichever is closer
    float DistanceToPlayer()
    {
        Vector3 position = player.position;
        Vector3 closest = transform.position;
        float best = FlatDistance(position, closest);
        foreach (Collider leaf in hinge.GetComponentsInChildren<Collider>())
        {
            if (!leaf.isTrigger && leaf.enabled)
            {
                best = Mathf.Min(best, FlatDistance(position, leaf.ClosestPoint(position)));
            }
        }
        return best;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // Moves the leaf ahead of a player walking into it. The leaf angle is computed straight from the
    // player's position every frame, so it never lags behind and never touches them.
    // It opens only as far as the player pushes
    void UpdatePush()
    {
        beingPushed = false;
        if (!playerCanOpen || player == null || IsLocked)
        {
            return;
        }

        // Slowed only while actually pushing the leaf: an open door doesn't slow anyone
        if (fullyOpen)
        {
            return;
        }

        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        Vector3 axis = closedWorld * Vector3.up;
        Vector3 position = player.position;
        if (playerController != null)
        {
            position += playerController.DesiredVelocity * Time.deltaTime * PushLookAheadFrames;
        }
        Vector3 toPlayer = Vector3.ProjectOnPlane(position - hinge.position, axis);
        float distance = toPlayer.magnitude;

        // Hard limit: where the character controller (radius + skin width) would touch the leaf.
        // Magnet zone: the limit plus pushClearance, fading out near the hinge so the leaf
        // can still get out of the way there instead of giving up
        float contact = PlayerContactDistance();

        // Closing on a player near the tip: no magnet, the leaf keeps going and SweepBodies slides them off the tip
        bool closing = Mathf.Abs(targetAngle) < Mathf.Abs(currentAngle);
        if (closing && leafLength + contact - distance <= closePushTolerance)
        {
            return;
        }

        float fade = Mathf.Clamp01((distance - contact) / (pushClearance + ClearanceFade));
        float magnet = contact + pushClearance * fade;
        if (distance > leafLength + magnet)
        {
            return;
        }

        // Work in "swing direction" terms: angles grow as the leaf opens away from the player
        float direction = Mathf.Approximately(currentAngle, 0f) ? OpenDirection(player.position) : Mathf.Sign(currentAngle);
        float playerAngle = Vector3.SignedAngle(closedWorld * Vector3.right, toPlayer, axis) * direction;
        float leafAngle = Mathf.Abs(currentAngle);

        // Player is on the side the leaf swings towards: walking there is not a push
        if (playerAngle > leafAngle + 1f)
        {
            return;
        }

        // Smallest leaf angles that stay out of the hard limit and out of the magnet zone.
        // Squeezed against the hinge no angle keeps them clear: the leaf goes square to them
        float hardAngle = playerAngle + AngularMargin(distance, contact);
        float magnetAngle = playerAngle + AngularMargin(distance, magnet);

        // Inside the magnet zone the leaf eases out; it is never allowed past the hard limit
        float eased = leafAngle;
        if (magnetAngle > leafAngle)
        {
            float blend = pushSoftness > 0f ? 1f - Mathf.Exp(-Time.deltaTime / pushSoftness) : 1f;
            eased = leafAngle + (magnetAngle - leafAngle) * blend;
        }

        float needed = Mathf.Min(Mathf.Max(hardAngle, eased), openAngle);
        // Not pushing it further. Don't touch the velocity: the leaf may be closing or opening by itself
        // (zeroing it here every frame made it crawl whenever the player was near). Update already stops
        // the leaf on the frame a push ends
        if (needed <= leafAngle + 0.001f)
        {
            return;
        }

        // Opens only as far as it's pushed. Pushed all the way it counts as fully open
        beingPushed = true;
        openedByEnemy = false;
        currentAngle = needed * direction;
        angularVelocity = (needed - leafAngle) / Time.deltaTime * direction;
        fullyOpen = needed >= openAngle - 0.5f;
        closeTimer = closeDelay;
        // Pushed all the way open: the player won, forget the close
        if (fullyOpen)
        {
            closePending = false;
        }

        if (closePending)
        {
            // The leaf is only held off the player: target stays shut, no slowdown for standing in the way
            return;
        }
        targetAngle = currentAngle;
        SlowPlayer();
    }

    void SlowPlayer()
    {
        if (playerController != null)
        {
            playerController.ApplyPushSlowdown(PushSpeedMultiplier, pushSlowdownRecovery);
        }
    }

    // ========================================================
    // BASHING
    // ========================================================

    public bool TryStartBashing(Object basher)
    {
        // A safe room door can't be forced: enemies ignore it. Held shut, only the boss may force it
        if (LeadsToSafeRoom || (HeldShut && basher is EnemyBrain))
        {
            return false;
        }
        if (currentBasher != null && currentBasher != basher)
        {
            return false;
        }
        currentBasher = basher;
        return true;
    }

    public void StopBashing(Object basher)
    {
        if (currentBasher == basher)
        {
            currentBasher = null;
            bashSoundPlayed = false;
        }
    }

    public void Bash(Object basher, float damage)
    {
        if (currentBasher != basher || fullyOpen)
        {
            return;
        }
        // The knocks of a real break-in, once while this enemy keeps at it
        if (!bashSoundPlayed)
        {
            bashSoundPlayed = true;
            SoundBank.Play(Sounds.DoorBash, hinge.position + Vector3.up * 1.2f);
        }
        // Locked: it shakes but never gives
        if (IsLocked)
        {
            return;
        }

        // Someone already opened it (it's ajar or opening): no more damage, the blow shoves it the rest of the way,
        // the way it's already going (it used to break it open the other way: shut, then open toward the player)
        if (Mathf.Abs(currentAngle) > 1f || targetAngle != 0f)
        {
            currentBasher = null;
            Vector3 opener = basher is Component pusher ? pusher.transform.position : transform.position + transform.forward;
            Open(opener, keepAjarSide: true);
            openedByEnemy = true;
            return;
        }

        currentHealth -= damage;
        Debug.Log($"{name} bashed for {damage} ({currentHealth}/{maxHealth})");

        if (currentHealth <= 0f)
        {
            currentBasher = null;
            Vector3 from = basher is Component component ? component.transform.position : transform.position + transform.forward;
            Open(from, keepAjarSide: false);
            openedByEnemy = true;
        }
    }

    [ContextMenu("Debug: Bash 10")]
    void DebugBash()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Debug Bash only works in Play mode");
            return;
        }

        if (TryStartBashing(this))
        {
            Bash(this, 10f);
            StopBashing(this);
        }
    }

    // ========================================================
    // PLAYER DETECTION
    // ========================================================

    // Only finds the player if Start missed it (spawned later)
    void OnTriggerEnter(Collider other)
    {
        PlayerController controller = other.GetComponentInParent<PlayerController>();
        if (controller != null)
        {
            SetPlayer(controller);
        }
    }
}
