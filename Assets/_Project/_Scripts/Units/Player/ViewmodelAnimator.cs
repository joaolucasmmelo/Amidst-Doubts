using UnityEngine;

// Drives the first-person arms and gun animators together:
// Idle/Walk/Run/Stop from the player's movement, Alert after shooting, Fire (additive layer) and Reload
public class ViewmodelAnimator : MonoBehaviour
{
    public const string MovingParam = "Moving";
    public const string RunningParam = "Running";
    public const string AlertParam = "Alert";
    public const string FireParam = "Fire";
    public const string ReloadParam = "Reload";

    const int BaseLayer = 0;

    static readonly int MovingHash = Animator.StringToHash(MovingParam);
    static readonly int RunningHash = Animator.StringToHash(RunningParam);
    static readonly int AlertHash = Animator.StringToHash(AlertParam);
    static readonly int FireHash = Animator.StringToHash(FireParam);
    static readonly int ReloadHash = Animator.StringToHash(ReloadParam);
    static readonly int AlertIdleState = Animator.StringToHash("Alert_Idle");
    static readonly int AlertWalkState = Animator.StringToHash("Alert_Walk");
    static readonly int ReloadState = Animator.StringToHash("Reload");
    static readonly int FireStateHash = Animator.StringToHash("Fire");
    const string FireLayer = "Fire";
    static readonly int IdleState = Animator.StringToHash("Idle");

    [Tooltip("Arms and gun animators; they share the same parameters and play in sync")]
    [SerializeField] Animator[] animators;
    [SerializeField] PlayerController player;

    [Header("Alert")]
    [Tooltip("Seconds without shooting before the gun goes back to the relaxed idle")]
    [SerializeField] float alertDuration = 5f;
    [Tooltip("How fast a shot brings the gun to the alert pose (seconds), so it always fires aimed forward")]
    [SerializeField] float fireToAlertBlend = 0.06f;

    float alertTimer;
    PlayerShooting shooting;

    public bool IsAlert => alertTimer > 0f;

    void Awake()
    {
        if (player == null)
        {
            player = GetComponentInParent<PlayerController>();
        }
        shooting = GetComponentInParent<PlayerShooting>();
        if (shooting == null)
        {
            shooting = GetComponentInChildren<PlayerShooting>();
        }
    }

    void Update()
    {
        bool moving = player != null && player.IsMoving;
        bool running = player != null && player.IsSprinting;

        // Running lowers the guard right away; aiming keeps it up; otherwise the alert fades after a while
        alertTimer = running ? 0f : Mathf.Max(0f, alertTimer - Time.deltaTime);
        if (shooting != null && shooting.IsAiming)
        {
            alertTimer = alertDuration;
        }

        foreach (Animator animator in animators)
        {
            animator.SetBool(MovingHash, moving);
            animator.SetBool(RunningHash, running);
            animator.SetBool(AlertHash, IsAlert);
        }
    }

    // ========================================================
    // ONE-SHOT ANIMATIONS
    // ========================================================

    // The kick is additive, so the base layer must already be in the alert pose (aimed forward):
    // jump there fast instead of waiting for the normal transition
    public void PlayFire()
    {
        alertTimer = alertDuration;
        bool moving = player != null && player.IsMoving;
        int target = moving ? AlertWalkState : AlertIdleState;

        foreach (Animator animator in animators)
        {
            animator.SetBool(AlertHash, true);
            animator.SetBool(RunningHash, false);
            // During a transition what matters is where it's going (e.g. Alert_Walk fading out to Walk)
            int current = animator.IsInTransition(BaseLayer)
                ? animator.GetNextAnimatorStateInfo(BaseLayer).shortNameHash
                : animator.GetCurrentAnimatorStateInfo(BaseLayer).shortNameHash;
            bool inAlert = current == AlertIdleState || current == AlertWalkState;
            if (!inAlert && current != ReloadState)
            {
                animator.CrossFadeInFixedTime(target, fireToAlertBlend, BaseLayer);
            }

            // The kick starts on its first frame the moment the shot goes off: no transition, no waiting for a trigger
            int fireLayer = animator.GetLayerIndex(FireLayer);
            if (fireLayer >= 0)
            {
                animator.ResetTrigger(FireHash);
                animator.Play(FireStateHash, fireLayer, 0f);
            }
            else
            {
                animator.ResetTrigger(FireHash);
                animator.SetTrigger(FireHash);
            }
        }
    }

    public void PlayReload()
    {
        SetTrigger(ReloadHash);
    }

    // The reload was cut (grabbed): back to holding the gun
    public void CancelReload()
    {
        foreach (Animator animator in animators)
        {
            animator.ResetTrigger(ReloadHash);
            int target = IsAlert ? AlertIdleState : IdleState;
            animator.CrossFadeInFixedTime(target, 0.15f, BaseLayer);
        }
    }

    void SetTrigger(int hash)
    {
        foreach (Animator animator in animators)
        {
            animator.ResetTrigger(FireHash);
            animator.SetTrigger(hash);
        }
    }
}
