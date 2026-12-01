using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// Door that swings away from whoever opens it (Resident Evil 7 style).
// Interact button: closed → opens a crack (peekAngle), ajar → swings fully open, fully open → closes.
// Walking into it opens it only as far as the player pushes; the leaf moves ahead of them keeping a small gap.
// A moving leaf pushes bodies in its way (player and enemies alike): along its swing when they are in the
// middle of it, sideways off the tip when they are at its edge, whichever is the shorter push.
// A body that can't be moved (wall behind it) stops the leaf instead.
// Doors forced or held open by enemies close by themselves; player-opened ones only with autoClose.
// When closed it stays locked for enemies: they bash it until its health runs out,
// which forces it open. It never breaks, and its health is restored once it closes again
public class Door : Passage, IBashable, IInteractable, IInteractionPrompt
{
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
    [Tooltip("Max distance from the door center to open/close it with the interact button")]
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

    [Header("Interaction prompt")]
    [Tooltip("Optional: where the prompt's arrowhead points (e.g. a point on the handle, child of the leaf so it swings with it). " +
             "If empty, the center of the leaf")]
    [SerializeField] Transform promptPoint;

    [Header("Health")]
    [Tooltip("Bash damage needed to force the door open")]
    [SerializeField] float maxHealth = 30f;

    // Whoever is keeping the door open (enemy walking through)
    readonly HashSet<Component> holders = new();
    // Players inside the door area: only used to allow the interact button
    readonly HashSet<Collider> occupants = new();

    Quaternion closedRotation;
    float currentAngle;
    float targetAngle;
    // Signed degrees per second
    float angularVelocity;
    // True on frames the player is pushing the leaf ahead of them
    bool beingPushed;
    // The player opened it by pushing and is still in the swing path: keeps them slowed down
    bool pushedByPlayer;
    // Target is the fully open angle (not a peek or a pushed-ajar position)
    bool fullyOpen;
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

    // Half the leaf thickness, measured from its collider
    float leafHalfThickness = 0.05f;
    // Extra safety margin on top of the exact touching distance
    const float ContactMargin = 0.01f;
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
    public float Health => currentHealth;
    public float MaxHealth => maxHealth;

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
            if (!playerCanOpen || player == null || occupants.Count == 0)
            {
                return false;
            }
            Vector3 offset = player.position - transform.position;
            offset.y = 0f;
            return offset.magnitude <= interactDistance;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        closedRotation = hinge.localRotation;
        currentHealth = maxHealth;
        leafLength = MeasureLeafLength();
        leafHalfThickness = MeasureLeafHalfThickness();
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
        // Colliders disabled inside the trigger never fire OnTriggerExit
        occupants.RemoveWhere(occupant => occupant == null || !occupant.enabled || !occupant.gameObject.activeInHierarchy);

        // The delay only counts while the player is out of the leaf's swing path
        if ((autoClose || openedByEnemy) && targetAngle != 0f && holders.Count == 0)
        {
            if (PlayerInSwingPath())
            {
                closeTimer = closeDelay;
            }
            else
            {
                closeTimer -= Time.deltaTime;
                if (closeTimer <= 0f)
                {
                    Close();
                }
            }
        }

        float previousAngle = currentAngle;
        bool wasPushed = beingPushed;
        UpdatePush();

        // While pushed the leaf angle is set directly by UpdatePush, following the player
        if (!beingPushed)
        {
            // Push just stopped: the leaf stays where the player left it
            if (wasPushed && !fullyOpen)
            {
                angularVelocity = 0f;
            }
            MoveToTarget();
        }

        // Bodies in the way are moved before the leaf is drawn at its new angle
        if (currentAngle != previousAngle)
        {
            SweepBodies(previousAngle);
        }
        hinge.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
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
                playerController.PushBy(push);
                to = LimitBy(player.position, contact, direction, from, to);
            }
        }

        // Copy: a pushed enemy may leave the list
        foreach (EnemyBrain enemy in new List<EnemyBrain>(EnemyBrain.All))
        {
            float contact = enemy.BodyRadius + leafHalfThickness + ContactMargin;
            if (TryGetPush(enemy.transform.position, contact, direction, from, to, out Vector3 push))
            {
                enemy.PushedByDoor(this, push);
                to = LimitBy(enemy.transform.position, contact, direction, from, to);
            }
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

    // Keeps the door open while held (enemies walking through), swinging away from the holder
    public void Hold(Component holder)
    {
        holders.Add(holder);
        openedByEnemy = true;
        if (!fullyOpen)
        {
            Open(holder.transform.position);
        }
    }

    public void Release(Component holder)
    {
        holders.Remove(holder);
    }

    // Swings fully open away from the given position
    void Open(Vector3 openerPosition)
    {
        float direction = OpenDirection(openerPosition);
        // Already ajar towards the other side: keep that side so the leaf doesn't swing through the opener
        if (currentAngle != 0f)
        {
            direction = Mathf.Sign(currentAngle);
        }
        targetAngle = openAngle * direction;
        fullyOpen = true;
        closeTimer = closeDelay;
    }

    // Opens a closed door just a crack, away from the given position
    void Peek(Vector3 openerPosition)
    {
        targetAngle = Mathf.Min(peekAngle, openAngle) * OpenDirection(openerPosition);
        fullyOpen = false;
        closeTimer = closeDelay;
    }

    void Close()
    {
        targetAngle = 0f;
        fullyOpen = false;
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
        Vector3 toPlayer = Vector3.ProjectOnPlane(player.position - hinge.position, axis);
        float distance = toPlayer.magnitude;
        float radius = playerBody != null ? playerBody.radius : 0.4f;

        if (distance > leafLength + radius)
        {
            return false;
        }

        // Angle of the player around the hinge, measured like the leaf angle (0 = closed)
        float playerAngle = Vector3.SignedAngle(closedWorld * Vector3.right, toPlayer, axis);
        float margin = distance > radius ? Mathf.Asin(radius / distance) * Mathf.Rad2Deg : 180f;
        float from = Mathf.Min(0f, currentAngle) - margin;
        float to = Mathf.Max(0f, currentAngle) + margin;
        return playerAngle > from && playerAngle < to;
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
        if (!playerCanOpen || player == null || occupants.Count == 0)
        {
            return;
        }

        Vector3 offset = player.position - transform.position;
        offset.y = 0f;
        if (offset.magnitude > interactDistance)
        {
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

    // Moves the leaf ahead of a player walking into it. The leaf angle is computed straight from the
    // player's position every frame, so it never lags behind and never touches them.
    // It opens only as far as the player pushes
    void UpdatePush()
    {
        beingPushed = false;
        if (!playerCanOpen || player == null)
        {
            return;
        }

        // Keep the player slowed down while still in the way of a door they pushed open
        if (pushedByPlayer)
        {
            if (PlayerInSwingPath())
            {
                SlowPlayer();
            }
            else
            {
                pushedByPlayer = false;
            }
        }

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
        if (needed <= leafAngle + 0.001f)
        {
            angularVelocity = 0f;
            return;
        }

        // Opens only as far as it's pushed. Pushed all the way it counts as fully open
        beingPushed = true;
        pushedByPlayer = true;
        openedByEnemy = false;
        currentAngle = needed * direction;
        targetAngle = currentAngle;
        angularVelocity = (needed - leafAngle) / Time.deltaTime * direction;
        fullyOpen = needed >= openAngle - 0.5f;
        closeTimer = closeDelay;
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
        }
    }

    public void Bash(Object basher, float damage)
    {
        if (currentBasher != basher || fullyOpen)
        {
            return;
        }

        currentHealth -= damage;
        Debug.Log($"{name} bashed for {damage} ({currentHealth}/{maxHealth})");

        if (currentHealth <= 0f)
        {
            currentBasher = null;
            Vector3 from = basher is Component component ? component.transform.position : transform.position + transform.forward;
            Open(from);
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

    void OnTriggerEnter(Collider other)
    {
        PlayerController controller = other.GetComponentInParent<PlayerController>();
        if (controller != null)
        {
            occupants.Add(other);
            SetPlayer(controller);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<PlayerController>() != null)
        {
            occupants.Remove(other);
        }
    }
}
