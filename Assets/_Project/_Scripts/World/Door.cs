using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// Door that swings away from whoever opens it and closes by itself.
// The player opens it with the interact button or by walking into it: the leaf moves ahead of the
// player keeping a small gap (it never waits for a collision), and pushing far enough swings it fully open. It stays open while the player is in the leaf's
// swing path and closes closeDelay seconds after they left it. The interact button also closes it.
// A closing leaf never hits anyone: it stops at the contact with bodies on its side (player, enemies that
// already crossed) and shoves enemies on the other side back out of the doorway.
// When closed it stays locked for enemies: they bash it until its health runs out,
// which forces it open. It never breaks, and its health is restored once it closes again
public class Door : Passage, IBashable, IInteractable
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

    [Header("Player")]
    [Tooltip("When off, only enemies can open this door")]
    [SerializeField] bool playerCanOpen = true;
    [Tooltip("Max distance from the door center to open/close it with the interact button")]
    [SerializeField] float interactDistance = 2f;
    [Tooltip("How much slower the player walks while pushing this door, in % of their speed")]
    [Range(0f, 90f)]
    [SerializeField] float pushSlowdown = 40f;
    [Tooltip("How much of the opening the player has to push (0.4 = 40% of openAngle) before the door swings open the rest by itself")]
    [Range(0.05f, 1f)]
    [SerializeField] float pushToOpen = 0.4f;
    [Tooltip("Width in meters of the magnet zone around the player. The leaf may enter it but is pushed back out softly. Shrinks near the hinge, where the leaf can't get away")]
    [SerializeField] float pushClearance = 0.15f;
    [Tooltip("Seconds the magnet takes to push the leaf out of its zone. Higher = softer. The leaf never touches the player regardless")]
    [SerializeField] float pushSoftness = 0.1f;
    [Tooltip("Seconds the player takes to get back to full speed after the push ends")]
    [SerializeField] float pushSlowdownRecovery = 0.5f;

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
    bool fullyOpen;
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
        if (targetAngle != 0f && holders.Count == 0)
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

        bool wasPushed = beingPushed;
        UpdatePush();

        // While pushed the leaf angle is set directly by UpdatePush, following the player
        if (!beingPushed)
        {
            // Push just stopped short of opening: the leaf stays where the player left it
            if (wasPushed && !fullyOpen)
            {
                angularVelocity = 0f;
            }
            MoveToTarget();
        }

        if (targetAngle == 0f && currentAngle != 0f)
        {
            PushEnemiesOut();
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

        float previous = currentAngle;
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

        // Closing into a body: stop at the contact and wait there (never moves the leaf back out)
        if (closing && previous != 0f)
        {
            float limit = ClosingLimit();
            if (Mathf.Abs(currentAngle) < limit)
            {
                currentAngle = Mathf.Sign(previous) * Mathf.Min(Mathf.Abs(previous), limit);
                angularVelocity = 0f;
            }
        }
    }

    // ========================================================
    // CLOSING AGAINST BODIES
    // ========================================================

    // Smallest leaf angle (absolute) the closing leaf may reach without going into the player or an
    // enemy on its side of the doorway
    float ClosingLimit()
    {
        float limit = 0f;

        if (player != null)
        {
            // Same zone the push uses (contact + magnet, looking ahead), so stopping here never counts as a push
            Vector3 position = player.position;
            if (playerController != null)
            {
                position += playerController.DesiredVelocity * Time.deltaTime * PushLookAheadFrames;
            }
            float contact = PlayerContactDistance();
            float distance = HorizontalOffset(position).magnitude;
            float fade = Mathf.Clamp01((distance - contact) / (pushClearance + ClearanceFade));
            limit = Mathf.Max(limit, BlockingAngle(position, contact + pushClearance * fade));
        }

        foreach (EnemyBrain enemy in EnemyBrain.All)
        {
            Vector3 position = enemy.transform.position;
            // Enemies on the other side of the closed leaf are pushed out instead
            if (SwingAngle(position) > 0f)
            {
                limit = Mathf.Max(limit, BlockingAngle(position, enemy.BodyRadius + leafHalfThickness + ContactMargin));
            }
        }
        return limit;
    }

    // Leaf angle (absolute) at which the leaf touches a body at this position, or 0 when it can't touch it
    float BlockingAngle(Vector3 position, float contact)
    {
        float distance = HorizontalOffset(position).magnitude;
        float leafAngle = Mathf.Abs(currentAngle);
        if (distance > leafLength + contact)
        {
            return 0f;
        }

        float angle = SwingAngle(position);
        // Behind the leaf: the closing leaf moves away from it
        if (angle > leafAngle + 1f)
        {
            return 0f;
        }
        // Squeezed against the hinge: the leaf can't close any further
        if (distance <= contact)
        {
            return leafAngle;
        }
        return angle + Mathf.Asin(contact / distance) * Mathf.Rad2Deg;
    }

    // Enemies on the far side of the closing leaf, with their body in the doorway, get shoved out:
    // rotated around the hinge just enough to clear the leaf
    void PushEnemiesOut()
    {
        float leafAngle = Mathf.Abs(currentAngle);
        float direction = Mathf.Sign(currentAngle);
        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        Vector3 axis = closedWorld * Vector3.up;

        // Copy: a pushed enemy may leave the list
        foreach (EnemyBrain enemy in new List<EnemyBrain>(EnemyBrain.All))
        {
            Vector3 position = enemy.transform.position;
            Vector3 offset = HorizontalOffset(position);
            float distance = offset.magnitude;
            float contact = enemy.BodyRadius + leafHalfThickness + ContactMargin;
            if (distance > leafLength + contact || distance <= contact || SwingAngle(position) > 0f)
            {
                continue;
            }

            float allowed = leafAngle - Mathf.Asin(contact / distance) * Mathf.Rad2Deg;
            float angle = SwingAngle(position);
            if (angle <= allowed)
            {
                continue;
            }

            Vector3 moved = Quaternion.AngleAxis((allowed - angle) * direction, axis) * offset;
            enemy.PushedByDoor(this, moved - offset);
        }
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

    // Angle of a position around the hinge in the current swing direction: 0 = closed leaf line,
    // positive = towards the open leaf, negative = the other side of the doorway
    float SwingAngle(Vector3 position)
    {
        Quaternion closedWorld = hinge.parent.rotation * closedRotation;
        float direction = currentAngle != 0f ? Mathf.Sign(currentAngle) : 1f;
        return Vector3.SignedAngle(closedWorld * Vector3.right, HorizontalOffset(position), closedWorld * Vector3.up) * direction;
    }

    // ========================================================
    // OPEN / CLOSE
    // ========================================================

    // Keeps the door open while held, swinging away from the holder
    public void Hold(Component holder)
    {
        holders.Add(holder);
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

    void Close()
    {
        targetAngle = 0f;
        fullyOpen = false;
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

    // Interact button: opens away from the player, or closes it when open or opening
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

        if (targetAngle != 0f)
        {
            Close();
        }
        else
        {
            Open(player.position);
        }
    }

    // Moves the leaf ahead of a player walking into it. The leaf angle is computed straight from the
    // player's position every frame, so it never lags behind and never touches them.
    // Once pushed past pushToOpen it swings open by itself, keeping its current speed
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

        // Squeezed against the hinge: no leaf angle keeps them clear, just open it
        if (distance <= contact)
        {
            PushOpen(direction, 0f);
            return;
        }

        // Smallest leaf angles that stay out of the hard limit and out of the magnet zone
        float hardAngle = playerAngle + Mathf.Asin(contact / distance) * Mathf.Rad2Deg;
        float magnetAngle = playerAngle + Mathf.Asin(magnet / distance) * Mathf.Rad2Deg;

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

        float pushSpeed = (needed - leafAngle) / Time.deltaTime;
        if (needed >= openAngle * pushToOpen)
        {
            currentAngle = needed * direction;
            PushOpen(direction, pushSpeed);
            return;
        }

        beingPushed = true;
        pushedByPlayer = true;
        currentAngle = needed * direction;
        targetAngle = currentAngle;
        angularVelocity = pushSpeed * direction;
        closeTimer = closeDelay;
        SlowPlayer();
    }

    // Swings fully open away from the player, carrying on at the speed the push left it
    void PushOpen(float direction, float pushSpeed)
    {
        pushedByPlayer = true;
        // A point on the pusher's side, so Open picks this direction even from closed
        Open(transform.position + transform.forward * direction);
        angularVelocity = Mathf.Min(pushSpeed, openSpeed) * direction;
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
