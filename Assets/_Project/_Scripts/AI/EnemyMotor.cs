using UnityEngine;
using UnityEngine.AI;

// Moves the enemy's body like a slow, clumsy creature. The NavMeshAgent only plans the path; this
// walks it: the body only walks forward, turns at a limited speed with angular acceleration and reacts
// to a new direction after a delay. Following a path it keeps walking straight ahead while it turns (RE2-style:
// the head follows the player, the slow body comes around little by little; GaitProfile.turnSlowdown brings back
// slowing down and turning in place). Crossing passages it still lines up first (StepStraight).
// Movement goes through agent.Move, so it slides along walls but never leaves
// the NavMesh. EnemyBrain decides where to go and asks this for turning in place (FacePoint) and for
// walking straight across passages (StepStraight)
[DefaultExecutionOrder(50)]
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyMotor : MonoBehaviour
{
    // Below this distance a straight step doesn't wait to face the point (it's right there)
    const float StepAlignDistance = 0.2f;
    // Distance before the end of the path where it starts slowing down
    const float SlowDownDistance = 0.4f;

    // Turning and walking numbers live in the GaitProfile (EnemyLegs.Gait: this enemy's own copy, or the asset
    // itself with Live Tuning), read every frame
    static GaitProfile defaults;
    EnemyLegs legs;
    GaitProfile Gait => legs != null ? legs.Gait : defaults ??= ScriptableObject.CreateInstance<GaitProfile>();
    float turnSpeed => Gait.turnSpeed;
    float turnAcceleration => Gait.turnAcceleration;
    float reactionTime => Gait.reactionTime;
    float acceleration => Gait.acceleration;
    float fullSpeedAngle => Gait.fullSpeedAngle;
    float stopAngle => Gait.stopAngle;

    NavMeshAgent agent;
    float speed;
    float yawVelocity;
    float perceivedYaw;
    // Turn-in-place request for this frame
    bool faceRequested;
    Vector3 faceDirection;
    // A straight step already moved the body this frame
    bool steppedThisFrame;

    // Speed taken away by hits (0 = none, 1 = stopped) and how fast it comes back per second
    float slow;
    float slowRecovery = 1f;

    public float Speed => speed;

    // A hit: loses a fraction of its speed right away (stacking up to max) and wins it back over time
    public void Slow(float amount, float max, float recoveryPerSecond)
    {
        slow = Mathf.Max(slow, Mathf.Min(slow + amount, Mathf.Clamp01(max)));
        slowRecovery = recoveryPerSecond;
        speed *= 1f - amount;
    }

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        legs = GetComponent<EnemyLegs>();
        // The agent plans, this moves and turns
        agent.updateRotation = false;
        perceivedYaw = transform.eulerAngles.y;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || !agent.enabled || !agent.isOnNavMesh)
        {
            ConsumeRequests();
            return;
        }

        slow = Mathf.MoveTowards(slow, 0f, slowRecovery * dt);

        // The agent never walks by itself
        agent.isStopped = true;
        agent.velocity = Vector3.zero;

        if (steppedThisFrame)
        {
            ConsumeRequests();
            return;
        }

        // Crossing a link is driven by the brain (StepStraight); here it only turns in place if asked
        if (agent.isOnOffMeshLink)
        {
            speed = 0f;
            Turn(faceRequested ? faceDirection : Vector3.zero, dt);
            ConsumeRequests();
            return;
        }

        Vector3 goal = Vector3.zero;
        float goalSpeed = 0f;

        if (faceRequested)
        {
            goal = faceDirection;
        }
        else if (agent.hasPath && !agent.pathPending)
        {
            goal = agent.steeringTarget - transform.position;
            goal.y = 0f;

            float remaining = agent.remainingDistance - agent.stoppingDistance;
            if (remaining > 0.01f)
            {
                // Following its path it walks on straight ahead while it turns (turnSlowdown 0), like a slow body
                // that can't keep up with its head
                float walkFactor = Mathf.Lerp(1f, AlignFactor(goal), Gait.turnSlowdown);
                goalSpeed = agent.speed * (1f - slow) * walkFactor * Mathf.Clamp01(remaining / SlowDownDistance + 0.3f);
            }
        }

        Turn(goal, dt);

        speed = Mathf.MoveTowards(speed, goalSpeed, acceleration * dt);
        if (speed > 0.001f)
        {
            agent.Move(AvoidDoorLeaves(transform.forward * (speed * dt)));
        }

        ConsumeRequests();
    }

    // Turns in place toward a point this frame (call every frame while it should keep facing it)
    public void FacePoint(Vector3 point)
    {
        FaceDirection(point - transform.position);
    }

    public void FaceDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }
        faceRequested = true;
        faceDirection = direction;
    }

    // One frame of walking straight to a point (used across passages, where the path must stay
    // inside the doorway). Same turning and speed rules; the body slides along the straight line.
    // Returns true when there
    public bool StepStraight(Vector3 target)
    {
        float dt = Time.deltaTime;
        steppedThisFrame = true;

        Vector3 toTarget = target - transform.position;
        Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
        float factor = flat.magnitude < StepAlignDistance ? 1f : AlignFactor(flat);

        Turn(flat, dt);
        speed = Mathf.MoveTowards(speed, agent.speed * (1f - slow) * factor, acceleration * dt);
        // Never stalls completely right at the point
        float step = Mathf.Max(speed, flat.magnitude < StepAlignDistance ? agent.speed * 0.5f : 0f) * dt;
        transform.position = Vector3.MoveTowards(transform.position, target, step);
        return (transform.position - target).sqrMagnitude <= 0.0025f;
    }

    // ==== DOOR LEAVES ====

    const float LeafCastHeight = 1f;
    const float LeafCastSkin = 0.05f;
    readonly RaycastHit[] leafHits = new RaycastHit[8];

    // The NavMesh doesn't always know where a door leaf is (it's only cut out while the leaf stands still
    // with no enemy next to it). Walking into a leaf slides along it instead of going through
    Vector3 AvoidDoorLeaves(Vector3 motion)
    {
        float distance = motion.magnitude;
        if (distance < 0.0001f)
        {
            return motion;
        }
        Vector3 direction = motion / distance;
        Vector3 origin = transform.position + Vector3.up * (LeafCastHeight - agent.baseOffset);
        int count = Physics.SphereCastNonAlloc(origin, agent.radius * 0.8f, direction, leafHits, distance + LeafCastSkin,
            ~0, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        Vector3 normal = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = leafHits[i];
            if (hit.distance <= 0f || hit.distance >= nearest || hit.collider.GetComponentInParent<Door>() == null)
            {
                continue;
            }
            nearest = hit.distance;
            normal = hit.normal;
        }
        if (nearest == float.MaxValue)
        {
            return motion;
        }

        // Up to the leaf, then the rest slides along it
        float free = Mathf.Max(0f, nearest - LeafCastSkin);
        Vector3 flatNormal = new Vector3(normal.x, 0f, normal.z).normalized;
        Vector3 slide = Vector3.ProjectOnPlane(direction * (distance - free), flatNormal);
        return direction * free + slide;
    }

    // After a teleport (door push, warp): no leftover momentum
    public void ResetMotion()
    {
        speed = 0f;
        yawVelocity = 0f;
        perceivedYaw = transform.eulerAngles.y;
    }

    // 1 when the way to go is ahead, 0 when it's at stopAngle or more to the side
    float AlignFactor(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            return 0f;
        }
        float angle = Vector3.Angle(transform.forward, direction);
        return Mathf.InverseLerp(stopAngle, Mathf.Min(fullSpeedAngle, stopAngle - 1f), angle);
    }

    // Turns toward the direction as it is noticed (reaction delay), accelerating and braking the turn.
    // Zero direction = just stops turning
    void Turn(Vector3 direction, float dt)
    {
        float yaw = transform.eulerAngles.y;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.0001f)
        {
            float goalYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float notice = reactionTime > 0f ? 1f - Mathf.Exp(-dt / reactionTime) : 1f;
            perceivedYaw += Mathf.DeltaAngle(perceivedYaw, goalYaw) * notice;
        }
        else
        {
            perceivedYaw = yaw;
        }

        float delta = Mathf.DeltaAngle(yaw, perceivedYaw);
        // Fastest speed that can still brake before the goal
        float braking = Mathf.Sqrt(2f * turnAcceleration * Mathf.Abs(delta));
        float targetVelocity = Mathf.Sign(delta) * Mathf.Min(turnSpeed, braking);
        yawVelocity = Mathf.MoveTowards(yawVelocity, targetVelocity, turnAcceleration * dt);

        float turn = yawVelocity * dt;
        if (Mathf.Abs(delta) < 0.01f || (Mathf.Sign(turn) == Mathf.Sign(delta) && Mathf.Abs(turn) > Mathf.Abs(delta)))
        {
            turn = delta;
            yawVelocity = 0f;
        }
        transform.rotation = Quaternion.Euler(0f, yaw + turn, 0f);
    }

    void ConsumeRequests()
    {
        faceRequested = false;
        steppedThisFrame = false;
    }
}
