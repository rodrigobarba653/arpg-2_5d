using UnityEngine;

/// <summary>
/// What melee and ranged attacks share: references, the orbit countdown, hit stun,
/// the global attack slot, and the checks that decide whether this enemy may attack
/// at all this frame. The weapon itself lives in EnemyCombatController (melee) and
/// EnemyRangedCombatController (shots).
/// </summary>
public abstract class EnemyAttackController : MonoBehaviour
{
    [Header("Refs")]
    public Animator animator;
    public EnemyMotor motor;

    [Tooltip("Filled by EnemyAI with the active party member.")]
    public Transform player;

    [Header("While Attacking")]
    [Tooltip("If true, the enemy stops moving while attacking. Disable to allow kiting / strafing attacks.")]
    public bool lockMovementDuringAttack = true;

    [Tooltip("If an attack lasts longer than this it is ended by force (safety net).")]
    public float maxAttackDuration = 3f;

    [Header("Damage Reaction")]
    [Tooltip("Seconds without attacking after being hit.")]
    public float hitStunTime = 0.3f;

    [Tooltip("The next attack waits at least this long after being hit.")]
    public float attackDelayAfterHit = 0.45f;

    protected EnemyAI ai;
    protected EnemyReactionChart reactions;

    protected float nextAttackTime;
    protected float attackStartedAt;
    protected bool isAttacking;

    float hitStunUntil;
    bool orbitArmed;
    float orbitReadyAt;
    bool orbitPaused;
    float orbitRemaining;

    protected static readonly int HurtTrigger = Animator.StringToHash("Hurt");
    protected static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");

    public bool IsAttacking() => isAttacking;
    public bool LockMovementDuringAttack => lockMovementDuringAttack;

    protected float AttackElapsed => EnemyClock.time - attackStartedAt;
    protected bool CooldownReady => EnemyClock.time >= nextAttackTime;
    protected bool OrbitCountdownDone => EnemyClock.time >= orbitReadyAt;

    /// <summary>Ends the current attack. Timers call it; animation events may call it too.</summary>
    public abstract void EndAttack();

    /// <summary>Drop the attack at once (event hold), leaving nothing queued to resume later.</summary>
    public virtual void CancelAttack()
    {
        EndAttack();
        DisarmOrbitCountdown();
    }

    protected virtual void Awake()
    {
        if (!motor)
            motor = GetComponent<EnemyMotor>();

        if (!animator)
            animator = GetComponentInChildren<Animator>();

        ai = GetComponent<EnemyAI>();
        reactions = GetComponent<EnemyReactionChart>();
    }

    protected virtual void OnDisable()
    {
        ReleaseAttackSlot();
    }

    /// <summary>False while frozen by hit stop, held by an event, patrol-only, or without a player.</summary>
    protected bool CanTick()
    {
        if (HitStopperManager.Frozen)
            return false;

        if (ai != null && ai.IsCombatSuspended)
            return false;

        return player;
    }

    /// <summary>
    /// Everything that keeps any weapon from starting an attack: alert, guard, an attack
    /// already running, hit stun, not in the fight, knockback. Alert, guard and hit stun
    /// pause the orbit countdown; leaving the fight resets it.
    /// </summary>
    protected bool MayStartAttack()
    {
        if (ai != null && (ai.isAlerting || ai.isDefending))
        {
            PauseOrbitCountdown();
            return false;
        }

        if (isAttacking)
            return false;

        if (EnemyClock.time < hitStunUntil)
        {
            PauseOrbitCountdown();
            return false;
        }

        // Walking home / leash return must not attack from a leftover orbit arm.
        if (ai != null && (ai.IsReturningToPatrol || (!ai.IsChasing && !ai.IsOpeningRushing)))
        {
            DisarmOrbitCountdown();
            return false;
        }

        return motor == null || !motor.IsMovementLocked();
    }

    /// <summary>Marks the attack as running and clears the countdown that led to it.</summary>
    protected void MarkAttackStarted()
    {
        isAttacking = true;
        DisarmOrbitCountdown();
        attackStartedAt = EnemyClock.time;
    }

    protected bool TakeAttackSlot() => EnemyAttackScheduler.Instance.TryReserve(this);

    protected void ReleaseAttackSlot() => EnemyAttackScheduler.ReleaseIfExists(this);

    protected void PauseOrbitCountdown()
    {
        if (!orbitArmed || orbitPaused)
            return;

        orbitPaused = true;
        orbitRemaining = Mathf.Max(0f, orbitReadyAt - EnemyClock.time);
    }

    protected void ArmOrbitCountdown(float cooldown)
    {
        if (orbitPaused)
        {
            orbitPaused = false;
            orbitArmed = true;
            orbitReadyAt = EnemyClock.time + orbitRemaining;
            return;
        }

        if (orbitArmed)
            return;

        orbitArmed = true;
        orbitReadyAt = nextAttackTime > EnemyClock.time ? nextAttackTime : EnemyClock.time + cooldown;
    }

    protected void DisarmOrbitCountdown()
    {
        orbitArmed = false;
        orbitPaused = false;
        orbitRemaining = 0f;
    }

    /// <summary>Status effects (Electrocute) hold the enemy longer than a normal hit.</summary>
    public void ExtendHitStun(float seconds)
    {
        hitStunUntil = Mathf.Max(hitStunUntil, EnemyClock.time + Mathf.Max(0f, seconds));
    }

    /// <summary>A hit got through. Each weapon also cancels its own attack.</summary>
    public virtual void OnTakeDamage(Vector3 hitDir)
    {
        hitStunUntil = EnemyClock.time + hitStunTime;
        nextAttackTime = Mathf.Max(nextAttackTime, EnemyClock.time + attackDelayAfterHit);
    }

    protected SpriteRenderer BodySprite()
    {
        return animator != null ? animator.GetComponent<SpriteRenderer>() : null;
    }

    /// <summary>Size of a wind-up effect that grows from a third of its size to full over the wind-up.</summary>
    protected static float ChargeVfxScale(float elapsed, float windup, float fullScale)
    {
        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, windup));
        return Mathf.Max(0.05f, fullScale) * Mathf.SmoothStep(0.35f, 1f, t);
    }
}
