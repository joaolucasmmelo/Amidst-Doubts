using UnityEngine;

// Drives the first-person arms and gun animators together (Idle/Walk, Fire, Reload)
public class ViewmodelAnimator : MonoBehaviour
{
    public const string MovingParam = "Moving";
    public const string FireParam = "Fire";
    public const string ReloadParam = "Reload";

    static readonly int MovingHash = Animator.StringToHash(MovingParam);
    static readonly int FireHash = Animator.StringToHash(FireParam);
    static readonly int ReloadHash = Animator.StringToHash(ReloadParam);

    [Tooltip("Arms and gun animators; they share the same parameters and play in sync")]
    [SerializeField] Animator[] animators;
    [SerializeField] PlayerController player;

    void Awake()
    {
        if (player == null)
        {
            player = GetComponentInParent<PlayerController>();
        }
    }

    void Update()
    {
        bool moving = player != null && player.IsMoving;
        foreach (Animator animator in animators)
        {
            animator.SetBool(MovingHash, moving);
        }
    }

    // ========================================================
    // ONE-SHOT ANIMATIONS
    // ========================================================

    public void PlayFire()
    {
        SetTrigger(FireHash);
    }

    public void PlayReload()
    {
        SetTrigger(ReloadHash);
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
