using UnityEngine;

/// <summary>Melee weapon: swing, attack step, dash or parabolic leap, hitbox and hop back.</summary>
public class EnemyCombatController : EnemyAttackController
{
    [Header("Melee Refs")]
    public GameObject meleeHitbox;
    public Transform meleeHitboxTransform;

    [Header("Attack")]
    public float attackDistance = 1.4f;
    public float attackCooldown = 1.2f;

    [Header("Attack Step Forward")]
    public bool useAttackStepForward = true;
    public float attackStepDistance = 0.35f;
    public float attackStepDuration = 0.12f;
    public float attackStepDelay = 0.05f;

    [Tooltip("Enemy will not step closer than this distance from the player.")]
    public float minDistanceToPlayerAfterStep = 1.0f;

    [Header("Dash Attack")]
    [Tooltip("Charge at the player instead of taking the short attack step. The idle sprite stays on; the motion and the dash effect carry the attack.")]
    public bool useDashAttack;

    [Tooltip("Max flat distance the dash/leap can travel. The landing is locked at takeoff so the player can roll out.")]
    public float dashDistance = 2.6f;
    public float dashDuration = 0.22f;

    [Tooltip("For flat dashes: stop this far from the player. For parabolic leaps: gap left from the locked aim point.")]
    public float dashMinDistance = 0.4f;

    public GameObject dashVfxPrefab;
    public float dashVfxScale = 0.55f;

    [Tooltip("How long the dash waits while the charge effect grows. The lunge and the hitbox start after this. 0 skips the wind-up.")]
    public float dashWindup;

    [Tooltip("Played on the body during the wind-up. It goes away when the dash starts.")]
    public GameObject dashChargeVfxPrefab;

    public float dashChargeVfxScale = 0.55f;

    [Tooltip("If > 0, the dash becomes a parabolic leap toward a locked aim point (dodgeable). 0 keeps a flat lunge.")]
    public float dashJumpHeight;

    [Tooltip("After the dash connects, hop back so the enemy does not stay on top of the player.")]
    public bool hopBackOnHit = true;
    public float hopBackDistance = 1.15f;
    public float hopBackDuration = 0.16f;

    [Header("Hitbox")]
    public float hitboxForwardDistance = 0.6f;

    [Tooltip("Extra local offset for the melee hitbox. X/Z are used normally. Y is overridden by Hitbox Local Height below.")]
    public Vector3 hitboxLocalOffset;

    [Tooltip("Fixed local Y height for the melee hitbox. Raise this if the hitbox is too low.")]
    public float hitboxLocalHeight = 0.5f;

    [Header("Timer-based Hitbox (no anim events needed)")]
    public bool useTimerBasedHitbox = true;
    public float hitboxEnableDelay = 0.20f;
    public float hitboxDisableDelay = 0.35f;
    public float attackEndDelay = 0.55f;

    // ============================================================
    // ATTACK VARIANTS
    // ============================================================
    [System.Serializable]
    public class AttackVariant
    {
        [Tooltip("Human label for this attack, only shown in the Inspector.")]
        public string id = "Attack";

        [Tooltip("Animator trigger to fire when this attack starts. If empty, " +
                 "uses the default 'Attack' trigger.")]
        public string animatorTrigger = "";

        [Tooltip("Damage this attack deals. If -1, uses the MeleeHitbox's baseDamage.")]
        public int damage = -1;

        [Header("Range Restriction")]
        [Tooltip("Minimum distance to player for this attack to be selectable.")]
        public float minDistance = 0f;

        [Tooltip("Maximum distance to player for this attack to be selectable.")]
        public float maxDistance = 3f;

        [Header("Selection Weight")]
        [Tooltip("Relative probability of being picked when multiple attacks " +
                 "match the range. 0 = never picked automatically.")]
        [Min(0f)] public float weight = 1f;

        [Header("Timing Overrides")]
        [Tooltip("If > 0, overrides the base hitboxEnableDelay for this attack.")]
        public float hitboxEnableDelay = -1f;

        [Tooltip("If > 0, overrides the base hitboxDisableDelay for this attack.")]
        public float hitboxDisableDelay = -1f;

        [Tooltip("If > 0, overrides the base attackEndDelay for this attack.")]
        public float attackEndDelay = -1f;

        [Header("Cooldown")]
        [Tooltip("Multiplier applied to attackCooldown after this attack. " +
                 "1 = same cooldown, 2 = double, 0.5 = half.")]
        [Min(0f)] public float cooldownMultiplier = 1f;

        [Header("Interrupt")]
        [Tooltip("Heavy hits break Thunder Punch armor. Leave off for normal swings.")]
        public bool isHeavy;
    }

    /// <summary>True while the active AttackVariant is marked heavy (interrupts player armor).</summary>
    public bool CurrentAttackIsHeavy => currentAttack != null && currentAttack.isHeavy;

    [Header("Attack Variants (optional)")]
    [Tooltip("If populated, one variant is picked at random (weighted by " +
             "'weight') from the ones whose range matches the current distance " +
             "to the player. If empty, the base attack fields above are used.")]
    public System.Collections.Generic.List<AttackVariant> attackVariants =
        new System.Collections.Generic.List<AttackVariant>();

    AttackVariant currentAttack;

    bool hitboxEnabledByTimer;
    bool hitboxDisabledByTimer;

    bool attackStepActive;
    bool attackStepStarted;
    Vector3 attackStepDirection;
    float attackStepMoved;
    bool hoppingBack;
    float hopMoved;
    Vector3 hopDir;
    GameObject dashVfxInstance;
    EnemyTopDownAnimDriver animDriver;
    GameObject dashChargeInstance;
    PixelChargeVfx dashPixelCharge;
    Transform dashSpriteBody;
    float dashSpriteBaseLocalY;
    bool dashSpriteLifted;
    Vector3 dashLeapOrigin;
    Vector3 dashLeapLanding;
    float dashLeapElapsed;
    bool dashLeapActive;
    bool windupFacingLocked;
    bool windupSavedLockFacing;
    MaterialPropertyBlock chargeBlock;
    Color chargeTintBefore = Color.white;
    Color chargeFlashBefore = new Color(0f, 0f, 0f, 1f);
    bool chargeTinted;

    static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");
    static readonly Color DashChargeTint = new Color(0.35f, 0.62f, 1f, 1f);
    static readonly Color DashChargeFlash = new Color(0.15f, 0.4f, 1f, 1f);

    static readonly int AttackTrigger = Animator.StringToHash("Attack");

    static readonly int HitXHash = Animator.StringToHash("HitX");
    static readonly int HitYHash = Animator.StringToHash("HitY");
    static readonly int MoveXHash = Animator.StringToHash("MoveX");
    static readonly int MoveYHash = Animator.StringToHash("MoveY");

    protected override void Awake()
    {
        base.Awake();
        animDriver = GetComponentInChildren<EnemyTopDownAnimDriver>();
        DisableHitbox();
    }

    void Update()
    {
        if (!CanTick())
            return;

        if (isAttacking)
        {
            TickDashCharge();
            UpdateAttackStepForward();
        }

        UpdateHopBack();

        if (isAttacking && useTimerBasedHitbox)
        {
            float elapsed = AttackElapsed;

            float strikeAt = DashWindup();
            float enableAt = strikeAt + CurrentEnableDelay();
            float disableAt = strikeAt + CurrentDisableDelay();
            float endAt = strikeAt + CurrentEndDelay();

            if (!hitboxEnabledByTimer && elapsed >= enableAt)
            {
                EnableHitbox();
                hitboxEnabledByTimer = true;
            }

            if (!hitboxDisabledByTimer && elapsed >= disableAt)
            {
                DisableHitbox();
                hitboxDisabledByTimer = true;
            }

            if (elapsed >= endAt)
                EndAttack();
        }

        if (isAttacking && AttackElapsed > maxAttackDuration)
            EndAttack();

        if (!MayStartAttack())
            return;

        if (ai != null && !ai.UsesMelee)
            return;

        // Match EnemyAI's planar distance — 3D distance was disarming the orbit
        // countdown while they were clearly strafing on the ring.
        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        float range = ai != null ? ai.MeleeRange(this) : attackDistance;
        if (ai != null)
            ai.TickCloseInMix(dist);

        if (dist > EnemyAI.PunchExitRange(range) && !(ai != null && ai.InOrbit(dist)))
        {
            DisarmOrbitCountdown();
            return;
        }

        if (ai != null && ai.ClosesIn)
        {
            // The mix already picked this attack. A Hold, Step Back, or Defend still waits.
            DisarmOrbitCountdown();
            if (reactions != null)
                reactions.Tick();
            if (!ai.CloseInChoseMelee)
                return;
            if (reactions != null && !reactions.AllowsAttack)
                return;
            if (!CooldownReady || !TakeAttackSlot())
                return;
            StartAttack();
            ai.ConsumeCloseInChoice();
            return;
        }

        if (reactions != null)
        {
            reactions.Tick();
            if (reactions.CloseActive)
            {
                // Keep Distance: the close row owns this range. A matrix hold still waits.
                DisarmOrbitCountdown();
                if (!reactions.AllowsAttack || !reactions.WantsCloseMelee || !CooldownReady)
                    return;
                if (!TakeAttackSlot())
                    return;
                StartAttack();
                return;
            }

            if (!reactions.AllowsAttack)
            {
                PauseOrbitCountdown();
                return;
            }
        }

        // Opening rush: swing as soon as we're in range — don't wait for orbit/strafe.
        if (ai != null && ai.IsOpeningRushing)
        {
            DisarmOrbitCountdown();
            if (!CooldownReady || !TakeAttackSlot())
                return;
            StartAttack();
            return;
        }

        // Countdown starts on the orbit / while strafing, not while still walking in.
        if (ai != null && !ai.InOrbit(dist) && !ai.IsStrafing)
        {
            DisarmOrbitCountdown();
            return;
        }

        ArmOrbitCountdown(attackCooldown);

        if (!OrbitCountdownDone || dist > range || !TakeAttackSlot())
            return;

        StartAttack();
    }

    void StartAttack()
    {
        MarkAttackStarted();
        if (ai != null && ai.IsOpeningRushing)
            ai.NotifyOpeningRushStrike();
        hitboxEnabledByTimer = false;
        hitboxDisabledByTimer = false;

        attackStepActive = false;
        attackStepStarted = false;
        attackStepMoved = 0f;
        hoppingBack = false;
        hopMoved = 0f;
        dashLeapActive = false;
        dashLeapElapsed = 0f;
        EndDashVfx();
        CacheDashSpriteBody();
        ResetDashSpriteHeight();

        // Pick which attack variant to use (if any are configured). Null =
        // fall back to the base fields — legacy behaviour.
        currentAttack = PickAttackVariant();

        Vector3 dir = player.position - transform.position;
        dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f)
            dir = transform.forward;

        attackStepDirection = dir.normalized;
        if (reactions != null && reactions.WantsCloseMelee && reactions.WantsCloseStepBack)
            attackStepDirection = -attackStepDirection;

        if (motor != null && lockMovementDuringAttack)
            motor.Stop();

        // Freeze the attack blend on the wind-up facing. AimDash used to
        // keep turning toward the player and that restarted the clip.
        LockWindupFacing(attackStepDirection);

        BeginDashCharge();

        animator.SetBool(IsAttackingHash, true);
        animator.ResetTrigger(HurtTrigger);

        // Fire the variant's animator trigger (or the default one).
        string trigger = (currentAttack != null && !string.IsNullOrEmpty(currentAttack.animatorTrigger))
            ? currentAttack.animatorTrigger
            : "Attack";

        int triggerHash = Animator.StringToHash(trigger);
        animator.ResetTrigger(triggerHash);
        animator.SetTrigger(triggerHash);

        float cooldown = attackCooldown;
        if (currentAttack != null) cooldown *= currentAttack.cooldownMultiplier;
        nextAttackTime = EnemyClock.time + cooldown;
    }

    // ============================================================
    // ATTACK VARIANT SELECTION & TIMING HELPERS
    // ============================================================
    AttackVariant PickAttackVariant()
    {
        if (attackVariants == null || attackVariants.Count == 0) return null;
        if (player == null) return null;

        float dist = Vector3.Distance(transform.position, player.position);

        // Collect valid variants (in range + weight > 0).
        float totalWeight = 0f;
        int validCount = 0;
        for (int i = 0; i < attackVariants.Count; i++)
        {
            var v = attackVariants[i];
            if (v == null) continue;
            if (v.weight <= 0f) continue;
            if (dist < v.minDistance || dist > v.maxDistance) continue;
            totalWeight += v.weight;
            validCount++;
        }

        if (validCount == 0) return null;

        // Weighted random pick.
        float roll = Random.value * totalWeight;
        float acc = 0f;
        for (int i = 0; i < attackVariants.Count; i++)
        {
            var v = attackVariants[i];
            if (v == null) continue;
            if (v.weight <= 0f) continue;
            if (dist < v.minDistance || dist > v.maxDistance) continue;
            acc += v.weight;
            if (roll <= acc) return v;
        }

        return attackVariants[0]; // shouldn't reach, but safe fallback
    }

    float CurrentEnableDelay() => OverrideOr(currentAttack?.hitboxEnableDelay, hitboxEnableDelay);
    float CurrentDisableDelay() => OverrideOr(currentAttack?.hitboxDisableDelay, hitboxDisableDelay);
    float CurrentEndDelay() => OverrideOr(currentAttack?.attackEndDelay, attackEndDelay);

    /// <summary>A variant's timing when it sets one (above 0), otherwise the base timing.</summary>
    static float OverrideOr(float? variant, float baseValue) => variant > 0f ? variant.Value : baseValue;

    /// <summary>Damage the current attack should deal. -1 means "use MeleeHitbox
    /// baseDamage as-is". Called by EnableHitbox to override the hitbox damage
    /// for the duration of this attack.</summary>
    int CurrentDamageOverride()
    {
        if (currentAttack != null && currentAttack.damage >= 0)
            return currentAttack.damage;
        return -1;
    }

    void UpdateAttackStepForward()
    {
        if (!useAttackStepForward)
            return;

        float elapsed = AttackElapsed;

        if (!attackStepStarted)
        {
            float startAt = useDashAttack ? Mathf.Max(DashWindup(), attackStepDelay) : attackStepDelay;
            if (elapsed < startAt)
            {
                // Keep the chosen wind-up sprite; retarget only when the leap starts.
                return;
            }

            attackStepStarted = true;
            attackStepActive = true;
            EndDashCharge();

            if (UsesParabolicLeap())
            {
                // Leap keeps facing locked on the commit aim so the clip
                // does not retarget mid-air while the player rolls away.
                BeginParabolicLeap();
            }
            else
            {
                ReleaseWindupFacing();
                AimDash();
                // A flat dash commits its aim too: leftover strafe must not turn the sprite.
                if (useDashAttack)
                    LockWindupFacing(attackStepDirection);
            }
        }

        if (!attackStepActive)
            return;

        if (dashLeapActive)
        {
            UpdateParabolicLeap();
            return;
        }

        float stepDistance = useDashAttack ? dashDistance : attackStepDistance;
        float stepDuration = useDashAttack ? dashDuration : attackStepDuration;

        if (stepDuration <= 0f || stepDistance <= 0f)
        {
            attackStepActive = false;
            return;
        }

        if (useDashAttack && dashVfxInstance == null)
            BeginDashVfx();
        else if (dashVfxInstance != null)
            dashVfxInstance.transform.position = DashVfxPosition();

        float remainingStep = stepDistance - attackStepMoved;

        if (remainingStep <= 0f)
        {
            attackStepActive = false;
            return;
        }

        float distToPlayer = Vector3.Distance(transform.position, player.position);
        float stopGap = useDashAttack ? dashMinDistance : minDistanceToPlayerAfterStep;
        float allowedDistance = distToPlayer - stopGap;

        if (allowedDistance <= 0f)
        {
            attackStepActive = false;
            return;
        }

        float speed = stepDistance / stepDuration;
        float moveAmount = speed * EnemyClock.deltaTime;

        moveAmount = Mathf.Min(moveAmount, remainingStep);
        moveAmount = Mathf.Min(moveAmount, allowedDistance);

        MoveSelf(attackStepDirection * moveAmount);

        attackStepMoved += moveAmount;
    }

    /// <summary>Attack motion (step, dash, leap, hop) goes through the capsule so walls still stop it.</summary>
    void MoveSelf(Vector3 delta)
    {
        if (motor != null && motor.controller != null)
            motor.controller.Move(delta);
        else
            transform.position += delta;
    }

    bool UsesParabolicLeap()
    {
        return useDashAttack && dashJumpHeight > 0f;
    }

    void BeginParabolicLeap()
    {
        dashLeapActive = true;
        dashLeapElapsed = 0f;
        dashLeapOrigin = transform.position;

        // Commit aim once at takeoff — no mid-air homing.
        Vector3 aim = player != null ? player.position : (dashLeapOrigin + attackStepDirection);
        aim.y = dashLeapOrigin.y;

        Vector3 toAim = aim - dashLeapOrigin;
        toAim.y = 0f;
        float distToAim = toAim.magnitude;

        Vector3 dir = distToAim > 0.001f
            ? toAim / distToAim
            : (attackStepDirection.sqrMagnitude > 0.001f ? attackStepDirection.normalized : transform.forward);

        float travel = Mathf.Min(Mathf.Max(0f, dashDistance), distToAim);
        if (dashMinDistance > 0f && distToAim > dashMinDistance)
            travel = Mathf.Min(travel, distToAim - dashMinDistance);

        attackStepDirection = dir;
        dashLeapLanding = dashLeapOrigin + dir * travel;
        dashLeapLanding.y = dashLeapOrigin.y;

        LockWindupFacing(dir);
        ResetDashSpriteHeight();

        if (motor != null)
            motor.suppressLocomotion = true;

        if (useDashAttack && dashVfxInstance == null)
            BeginDashVfx();
    }

    void UpdateParabolicLeap()
    {
        if (dashDuration <= 0f)
        {
            EndParabolicLeap();
            return;
        }

        if (dashVfxInstance != null)
            dashVfxInstance.transform.position = DashVfxPosition();

        dashLeapElapsed += EnemyClock.deltaTime;
        float t = Mathf.Clamp01(dashLeapElapsed / dashDuration);

        // World-space hop: flat travel toward the locked landing + vertical parabola.
        Vector3 desired = Vector3.Lerp(dashLeapOrigin, dashLeapLanding, t);
        desired.y = dashLeapOrigin.y + (4f * t * (1f - t) * Mathf.Max(0f, dashJumpHeight));

        MoveSelf(desired - transform.position);

        if (t >= 1f)
            EndParabolicLeap();
    }

    void EndParabolicLeap()
    {
        dashLeapActive = false;
        attackStepActive = false;

        // Snap back onto the ground plane at the locked landing.
        Vector3 grounded = transform.position;
        grounded.y = dashLeapLanding.y;
        MoveSelf(grounded - transform.position);

        if (motor != null)
            motor.suppressLocomotion = false;

        ReleaseWindupFacing();
        ResetDashSpriteHeight();
    }

    public void EnableHitbox()
    {
        // A late animation event must not strike during an event hold.
        if (!meleeHitbox || (ai != null && ai.IsHeldByEvent))
            return;

        PositionHitbox();

        var hb = meleeHitbox.GetComponent<MeleeHitbox>();

        if (hb)
        {
            hb.SetOwner(transform);

            // If the current attack variant specifies a damage override, apply it.
            int dmg = CurrentDamageOverride();
            if (dmg >= 0) hb.SetOverrideDamage(dmg);
            else hb.ClearOverrideDamage();

            hb.SetHeavyAttack(CurrentAttackIsHeavy);
        }

        meleeHitbox.SetActive(true);
    }

    public void DisableHitbox()
    {
        if (meleeHitbox)
            meleeHitbox.SetActive(false);
    }

    public override void EndAttack()
    {
        if (!isAttacking)
            return;

        isAttacking = false;
        attackStepActive = false;
        attackStepStarted = false;
        EndDashCharge();
        EndDashVfx();
        dashLeapActive = false;
        if (motor != null)
            motor.suppressLocomotion = false;
        // A hop back still running releases it when it lands.
        if (!hoppingBack)
            ReleaseWindupFacing();
        ResetDashSpriteHeight();

        if (animator != null)
            animator.SetBool(IsAttackingHash, false);

        DisableHitbox();

        ReleaseAttackSlot();
    }

    public override void CancelAttack()
    {
        base.CancelAttack();
        hoppingBack = false;
        ReleaseWindupFacing();

        if (animator != null)
            animator.ResetTrigger(AttackTrigger);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        EndDashCharge();
        if (motor != null)
            motor.suppressLocomotion = false;
        ReleaseWindupFacing();
        ResetDashSpriteHeight();
        DisableHitbox();
    }

    void PositionHitbox()
    {
        if (!player || !meleeHitboxTransform)
            return;

        Vector3 dir = player.position - transform.position;
        dir.y = 0f;

        if (dir.sqrMagnitude < 0.001f)
            dir = transform.forward;

        dir.Normalize();

        Vector3 localDir = transform.InverseTransformDirection(dir);
        Vector3 forward = new Vector3(localDir.x, 0f, localDir.z).normalized;

        Vector3 finalLocalPosition =
            forward * hitboxForwardDistance + hitboxLocalOffset;

        finalLocalPosition.y = hitboxLocalHeight;

        meleeHitboxTransform.localPosition = finalLocalPosition;
    }

    /// <summary>Called by MeleeHitbox when this enemy's swing connects with the player.</summary>
    public void NotifyPlayerHit()
    {
        if (!useDashAttack || !hopBackOnHit || hoppingBack)
            return;

        hoppingBack = true;
        attackStepActive = false;
        dashLeapActive = false;
        hopMoved = 0f;
        hopDir = -attackStepDirection;
        // It moves backwards but keeps looking at the player.
        LockWindupFacing(attackStepDirection);
        EndDashVfx();
        ResetDashSpriteHeight();

        if (motor != null)
            motor.AddMovementLock(hopBackDuration + 0.05f);
    }

    void CacheDashSpriteBody()
    {
        dashSpriteBody = animator != null ? animator.transform : null;
        if (dashSpriteBody != null)
            dashSpriteBaseLocalY = dashSpriteBody.localPosition.y;
        dashSpriteLifted = false;
    }

    void ResetDashSpriteHeight()
    {
        if (!dashSpriteLifted || dashSpriteBody == null)
            return;

        Vector3 local = dashSpriteBody.localPosition;
        local.y = dashSpriteBaseLocalY;
        dashSpriteBody.localPosition = local;
        dashSpriteLifted = false;
    }

    void UpdateHopBack()
    {
        if (!hoppingBack)
            return;

        if (hopBackDuration <= 0f || hopBackDistance <= 0f || hopMoved >= hopBackDistance)
        {
            hoppingBack = false;
            if (!isAttacking)
                ReleaseWindupFacing();
            return;
        }

        float speed = hopBackDistance / hopBackDuration;
        float moveAmount = Mathf.Min(speed * EnemyClock.deltaTime, hopBackDistance - hopMoved);

        MoveSelf(hopDir * moveAmount);

        hopMoved += moveAmount;
    }

    float DashWindup()
    {
        if (!useDashAttack)
            return 0f;
        return Mathf.Max(0f, dashWindup);
    }

    void AimDash()
    {
        if (player == null)
            return;

        Vector3 dir = player.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            return;

        attackStepDirection = dir.normalized;
        if (motor != null)
            motor.RotateToward(attackStepDirection);
    }

    void LockWindupFacing(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            dir = transform.forward;
        dir.Normalize();
        attackStepDirection = dir;

        if (motor != null)
        {
            if (!windupFacingLocked)
                windupSavedLockFacing = motor.lockFacing;
            motor.RotateToward(dir);
            motor.lockFacing = true;
        }

        if (animator != null)
        {
            animator.SetFloat(MoveXHash, dir.x);
            animator.SetFloat(MoveYHash, dir.z);
        }

        if (animDriver != null)
            animDriver.FacingOverride = dir;

        windupFacingLocked = true;
    }

    void ReleaseWindupFacing()
    {
        if (!windupFacingLocked)
            return;

        windupFacingLocked = false;
        if (animDriver != null)
            animDriver.FacingOverride = Vector3.zero;
        if (motor != null)
            motor.lockFacing = windupSavedLockFacing;
    }

    void BeginDashCharge()
    {
        EndDashCharge();
        if (DashWindup() <= 0f)
            return;

        SetChargeTint(true);
        if (dashChargeVfxPrefab == null)
            return;

        dashChargeInstance = Instantiate(dashChargeVfxPrefab, DashChargePosition(), Quaternion.identity);
        VfxSeeThrough.Apply(dashChargeInstance);
        if (dashChargeInstance.TryGetComponent(out dashPixelCharge))
        {
            dashPixelCharge.BeginOnBody(BodySprite(), dashChargeVfxScale);
            return;
        }

        dashChargeInstance.transform.localScale = Vector3.one * ChargeVfxScale(0f, DashWindup(), dashChargeVfxScale);
        HitStopVfx.Arm(dashChargeInstance, DashWindup() + 0.2f);
    }

    void TickDashCharge()
    {
        if (dashChargeInstance == null)
            return;

        float elapsed = AttackElapsed;
        if (elapsed >= DashWindup())
        {
            EndDashCharge();
            return;
        }

        if (dashPixelCharge != null)
        {
            dashPixelCharge.SetProgress(elapsed / DashWindup());
            return;
        }

        dashChargeInstance.transform.position = DashChargePosition();
        dashChargeInstance.transform.localScale = Vector3.one * ChargeVfxScale(elapsed, DashWindup(), dashChargeVfxScale);
    }

    void EndDashCharge()
    {
        SetChargeTint(false);
        if (dashChargeInstance == null)
            return;

        Destroy(dashChargeInstance);
        dashChargeInstance = null;
    }

    void SetChargeTint(bool on)
    {
        SpriteRenderer sprite = BodySprite();
        if (sprite == null)
            return;

        if (chargeBlock == null)
            chargeBlock = new MaterialPropertyBlock();

        if (on)
        {
            if (!chargeTinted)
            {
                Material mat = sprite.sharedMaterial;
                if (mat != null && mat.HasProperty(TintColorId))
                    chargeTintBefore = mat.GetColor(TintColorId);
                if (mat != null && mat.HasProperty(FlashColorId))
                    chargeFlashBefore = mat.GetColor(FlashColorId);
            }

            sprite.GetPropertyBlock(chargeBlock);
            chargeBlock.SetColor(TintColorId, DashChargeTint);
            chargeBlock.SetColor(FlashColorId, DashChargeFlash);
            sprite.SetPropertyBlock(chargeBlock);
            chargeTinted = true;
            return;
        }

        if (!chargeTinted)
            return;

        sprite.GetPropertyBlock(chargeBlock);
        chargeBlock.SetColor(TintColorId, chargeTintBefore);
        chargeBlock.SetColor(FlashColorId, chargeFlashBefore);
        sprite.SetPropertyBlock(chargeBlock);
        chargeTinted = false;
    }

    void BeginDashVfx()
    {
        if (dashVfxPrefab == null)
            return;

        dashVfxInstance = Instantiate(dashVfxPrefab, DashVfxPosition(), Quaternion.identity);
        VfxSeeThrough.Apply(dashVfxInstance);
        dashVfxInstance.transform.localScale = Vector3.one * Mathf.Max(0.05f, dashVfxScale);
    }

    Vector3 DashVfxPosition()
    {
        return transform.position + Vector3.up * 0.45f;
    }

    Vector3 DashChargePosition()
    {
        SpriteRenderer sprite = BodySprite();
        if (sprite != null && sprite.sprite != null)
            return sprite.bounds.center;

        return transform.position + Vector3.up * 0.57f;
    }

    void EndDashVfx()
    {
        if (dashVfxInstance == null)
            return;

        Destroy(dashVfxInstance, 0.55f);
        dashVfxInstance = null;
    }

    public override void OnTakeDamage(Vector3 hitDir)
    {
        base.OnTakeDamage(hitDir);
        hitDir.y = 0f;

        attackStepActive = false;
        attackStepStarted = false;
        hoppingBack = false;
        dashLeapActive = false;
        EndDashCharge();
        EndDashVfx();
        if (motor != null)
            motor.suppressLocomotion = false;
        ReleaseWindupFacing();
        ResetDashSpriteHeight();

        if (isAttacking)
        {
            isAttacking = false;

            if (animator != null)
                animator.SetBool(IsAttackingHash, false);

            ReleaseAttackSlot();
        }

        DisableHitbox();

        if (motor != null)
            motor.Stop();

        if (animator != null)
        {
            Vector3 sourceDir = -hitDir.normalized;

            animator.SetFloat(HitXHash, sourceDir.x);
            animator.SetFloat(HitYHash, sourceDir.z);

            animator.ResetTrigger(AttackTrigger);
            animator.ResetTrigger(HurtTrigger);
            animator.SetTrigger(HurtTrigger);
        }
    }
}