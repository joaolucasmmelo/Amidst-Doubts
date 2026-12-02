using UnityEngine;
using UnityEngine.AI;

// Tuning tool: makes the enemy walk in place, as if on a treadmill, so the procedural walk can be watched
// and tuned calmly (EnemyLegs Live Tuning + the GaitProfile asset in the Inspector). While enabled the AI and the
// motor are off and the body stays where it is; disable the component (or stop Play) and everything comes back.
// Add it to an enemy in the scene, in Play or before
[RequireComponent(typeof(EnemyLegs))]
public class EnemyTreadmill : MonoBehaviour
{
    [Tooltip("Walking speed in m/s the legs act out (the Hollow's moveSpeed is a good start)")]
    [SerializeField] float speed = 0.8f;
    [Tooltip("Degrees per second the body turns in place while walking (0 = straight ahead), to look at turning steps")]
    [SerializeField] float turnSpeed = 0f;

    EnemyLegs legs;
    EnemyBrain brain;
    EnemyMotor motor;
    NavMeshAgent agent;
    bool brainWasOn;
    bool motorWasOn;

    void Awake()
    {
        legs = GetComponent<EnemyLegs>();
        brain = GetComponent<EnemyBrain>();
        motor = GetComponent<EnemyMotor>();
        agent = GetComponent<NavMeshAgent>();
    }

    void OnEnable()
    {
        brainWasOn = brain != null && brain.enabled;
        motorWasOn = motor != null && motor.enabled;
        if (brain != null)
        {
            brain.enabled = false;
        }
        if (motor != null)
        {
            motor.enabled = false;
        }
        if (agent != null && agent.isOnNavMesh)
        {
            agent.ResetPath();
        }
    }

    void Update()
    {
        legs.SetTreadmill(speed);
        if (turnSpeed != 0f)
        {
            transform.Rotate(0f, turnSpeed * Time.deltaTime, 0f);
        }
    }

    void OnDisable()
    {
        legs.SetTreadmill(0f);
        if (brain != null)
        {
            brain.enabled = brainWasOn;
        }
        if (motor != null)
        {
            motor.enabled = motorWasOn;
        }
    }
}
