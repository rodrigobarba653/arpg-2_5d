using UnityEngine;
using UnityEngine.InputSystem;
using ROQUE.ElectroDome;

/// <summary>
/// Jyn Thunder Punch. Feel (CFX, hitbox, knockback) is edited on this component.
/// Shared damage / anim name live on <see cref="ThunderPunchConfig"/>.
/// </summary>
public class ThunderPunch : MonoBehaviour
{
    [Header("Config (damage / anim / VFX profile)")]
    [SerializeField] ThunderPunchConfig config;

    [Header("VFX — when / size / facing placement")]
    [Tooltip("Seconds after anim start when the ElectroDome CFX fires. Frame N ≈ N * 0.1s.")]
    [Min(0f)]
    [SerializeField] float electroDomeDelay = 0.70f;

    [Tooltip("World scale multiplier for the ElectroDome (player root is often 2.5).")]
    [Min(0.01f)]
    [SerializeField] float electroDomeSize = 0.45f;

    [Tooltip("How far in front of the player's facing the CFX spawns (same idea as hitbox forward).")]
    [SerializeField] float electroDomeForwardDistance = 0.85f;

    [Tooltip("Extra shift in facing space: X = character right, Y = up, Z = further forward.")]
    [SerializeField] Vector3 electroDomeOffset = Vector3.zero;

    [Header("Cooldown")]
    [Tooltip("Seconds after the punch ends before it can be used again. Vulnerable during cooldown.")]
    [Min(0f)]
    [SerializeField] float cooldown = 0.45f;

    [Header("Invulnerability")]
    [Tooltip("Seconds after start before full i-frames (no damage / knockback) until the punch ends. Ends with the punch — cooldown is fully vulnerable.")]
    [Min(0f)]
    [SerializeField] float invulnerabilityDelay = 1f;

    [Header("Enemy knockback")]
    [Tooltip("If off, deals damage but does not push.")]
    [SerializeField] bool pushEnemy = true;

    [Tooltip("Push speed in world units/sec (Attack3 combo uses ~10).")]
    [Min(0f)]
    [SerializeField] float knockbackForce = 12f;

    [Tooltip("How long the push lasts (seconds).")]
    [Min(0f)]
    [SerializeField] float knockbackDuration = 0.32f;

    [Header("Camera shake")]
    [SerializeField] bool enableCameraShake = true;

    [Tooltip("Seconds after anim start when the shake begins.")]
    [Min(0f)]
    [SerializeField] float cameraShakeDelay = 0.65f;

    [Tooltip("How long the shake lasts.")]
    [Min(0f)]
    [SerializeField] float cameraShakeDuration = 0.22f;

    [SerializeField] float cameraShakeAmplitude = 1.4f;

    [SerializeField] float cameraShakeFrequency = 3.5f;

    [SerializeField] CameraShakeCinemachine cameraShake;

    [Header("Hitbox — when it appears / disappears")]
    [Tooltip("Seconds after anim start when the hitbox turns on. Frame N ≈ N * 0.1s.")]
    [Min(0f)]
    [SerializeField] float hitboxEnableDelay = 0.65f;

    [Tooltip("If on, hitbox stays until the Thunder Punch anim ends.")]
    [SerializeField] bool hitboxUntilAnimEnd = true;

    [Tooltip("Only used when Hitbox Until Anim End is off.")]
    [Min(0.02f)]
    [SerializeField] float hitboxActiveDuration = 0.22f;

    [Header("Hitbox — size / position")]
    [Tooltip("World-space distance in front of facing.")]
    [SerializeField] float hitboxForwardDistance = 0.85f;

    [Tooltip("Extra shift: X = character right, Y = up, Z = further forward.")]
    [SerializeField] Vector3 hitboxLocalOffset = Vector3.zero;

    [Tooltip("BoxCollider size. Leave at 0 to keep the prefab default.")]
    [SerializeField] Vector3 hitboxBoxSize = new Vector3(1.4f, 1.6f, 1.4f);

    [Tooltip("Uniform scale on the hitbox transform.")]
    [Min(0.01f)]
    [SerializeField] float hitboxWorldScale = 0.7f;

    [Header("Hitbox — debug")]
    [SerializeField] bool showHitboxDebug = true;
    [SerializeField] Color hitboxDebugColor = new Color(1f, 0.85f, 0.15f, 0.35f);

    [Header("References")]
    [SerializeField] PlayerCombatController combat;
    [SerializeField] PlayerMotor motor;
    [SerializeField] PlayerJump jump;
    [SerializeField] Animator spriteAnimator;
    [SerializeField] GameObject meleeHitbox;
    [SerializeField] Transform meleeHitboxTransform;
    [SerializeField] RoqueElectroDomeEmitter electroDome;

    [Header("Test")]
    [Tooltip("TEMP: press T in Play Mode to preview. Turn off when the skill is bound for real.")]
    [SerializeField] bool enableTestKey = true;

    static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");
    static readonly int ComboIndexHash = Animator.StringToHash("ComboIndex");
    static readonly int AttackTrigger = Animator.StringToHash("Attack");
    static readonly int ThunderPunchHash = Animator.StringToHash("ThunderPunch");

    PlayerHealth health;
    PlayerSwimming swim;
    PlayerClimbing climbing;
    BoxCollider meleeHitboxCollider;
    float defaultHitboxHeightWorld;

    bool active;
    bool invulnerable;
    float endAt = -1f;
    float fxAt = -1f;
    float hitboxAt = -1f;
    float hitboxEnd = -1f;
    float shakeAt = -1f;
    float invulnAt = -1f;
    float cooldownReadyAt = -1f;

    public bool IsActive => active;
    public bool IsOnCooldown => Time.time < cooldownReadyAt;
    /// <summary>Full i-frames after <see cref="invulnerabilityDelay"/> until the punch ends.</summary>
    public bool IsInvulnerable => active && invulnerable;
    public ThunderPunchConfig Config => config;

    void Awake()
    {
        if (!combat) combat = GetComponent<PlayerCombatController>();
        if (!motor) motor = GetComponent<PlayerMotor>();
        if (!jump) jump = GetComponent<PlayerJump>();
        if (!spriteAnimator) spriteAnimator = GetComponentInChildren<Animator>();

        health = GetComponent<PlayerHealth>();
        swim = GetComponent<PlayerSwimming>();
        climbing = GetComponent<PlayerClimbing>();

        if (!cameraShake)
            cameraShake = FindFirstObjectByType<CameraShakeCinemachine>();

        if (!meleeHitbox && combat != null)
            combat.GetMeleeHitbox(out meleeHitbox, out meleeHitboxTransform);

        if (meleeHitbox && !meleeHitboxTransform)
            meleeHitboxTransform = meleeHitbox.transform;

        if (meleeHitbox)
        {
            meleeHitboxCollider = meleeHitbox.GetComponent<BoxCollider>();
            if (meleeHitboxTransform)
                defaultHitboxHeightWorld = meleeHitboxTransform.position.y - transform.position.y;
        }
    }

    void Update()
    {
        if (active)
            Tick();

        if (!enableTestKey || Keyboard.current == null)
            return;

        if (Keyboard.current.tKey.wasPressedThisFrame)
            TryPlay();
    }

    /// <summary>Null if ready; otherwise a short reason string for the cast wheel.</summary>
    public string GetPlayBlockReason()
    {
        if (active)
            return "already active";
        if (IsOnCooldown)
            return "on cooldown";
        if (config == null)
            return "missing config";
        if (health != null && health.isTakingDamage)
            return "hitstun";
        if (swim != null && swim.IsSwimming())
            return "swimming";
        if (climbing != null && climbing.IsClimbing())
            return "climbing";
        if (jump != null && !jump.IsGrounded)
            return "airborne";
        if (spriteAnimator == null)
            return "no animator";
        return null;
    }

    /// <summary>Start Thunder Punch if the character is free. Used by test key and spell wheel.</summary>
    public bool TryPlay(bool spendMana = true)
    {
        if (GetPlayBlockReason() != null)
            return false;
        if (config == null)
        {
            Debug.LogWarning(
                "[ThunderPunch] Assign a ThunderPunchConfig (Assets/Game/Data/Skills/Jyn_ThunderPunch).",
                this);
            return false;
        }
        if (spendMana && health != null && !health.HasMP(config.manaCost))
            return false;
        if (combat != null && !combat.BeginSkillAttack())
            return false;

        // Spend after the skill lock succeeds so a failed BeginSkillAttack never drains MP.
        // Spell-wheel casts pass spendMana:false — PlayerMagic charges SpellItem.manaCost instead.
        if (spendMana && health != null && !health.TrySpendMP(config.manaCost))
        {
            combat?.EndSkillAttack(interrupted: true);
            return false;
        }

        active = true;
        invulnerable = false;

        Vector2 facing = motor != null ? motor.GetFacing2D() : Vector2.down;
        motor?.LockFacing(facing);
        motor?.LockMovement(true);
        motor?.CancelAttackLunge();

        spriteAnimator.SetBool(IsAttackingHash, true);
        spriteAnimator.SetInteger(ComboIndexHash, 0);
        spriteAnimator.ResetTrigger(AttackTrigger);

        int stateHash = string.IsNullOrEmpty(config.animatorStateName)
            ? ThunderPunchHash
            : Animator.StringToHash(config.animatorStateName);
        spriteAnimator.Play(stateHash, 0, 0f);

        float duration = config.durationOverride > 0.01f ? config.durationOverride : 1.4f;
        var info = spriteAnimator.GetCurrentAnimatorStateInfo(0);
        if (config.durationOverride <= 0.01f
            && info.shortNameHash == stateHash
            && info.length > 0.01f)
        {
            duration = info.length / Mathf.Max(0.01f, info.speed);
        }

        EnsureElectroDome();

        float now = Time.time;
        endAt = now + duration;
        fxAt = now + Mathf.Max(0f, electroDomeDelay);
        hitboxAt = now + Mathf.Max(0f, hitboxEnableDelay);
        shakeAt = enableCameraShake
            ? now + Mathf.Max(0f, cameraShakeDelay)
            : -1f;
        invulnAt = now + Mathf.Max(0f, invulnerabilityDelay);
        if (invulnerabilityDelay <= 0f)
            invulnerable = true;

        if (hitboxUntilAnimEnd)
            hitboxEnd = endAt;
        else
            hitboxEnd = hitboxAt + Mathf.Max(0.02f, hitboxActiveDuration);

        combat?.RefreshCombatTimer(duration + 0.25f);
        return true;
    }

    public void Cancel()
    {
        if (!active)
            return;
        Finish(interrupted: true);
    }

    void Tick()
    {
        if (fxAt > 0f && Time.time >= fxAt)
        {
            fxAt = -1f;
            PlayElectroDomeInFront();
        }

        if (shakeAt > 0f && Time.time >= shakeAt)
        {
            shakeAt = -1f;
            PlayCameraShake();
        }

        if (invulnAt > 0f && Time.time >= invulnAt)
        {
            invulnAt = -1f;
            invulnerable = true;
        }

        if (hitboxAt > 0f && Time.time >= hitboxAt)
        {
            hitboxAt = -1f;
            EnableHitbox();
        }

        if (hitboxEnd > 0f && Time.time >= hitboxEnd)
        {
            hitboxEnd = -1f;
            DisableHitbox();
        }

        if (Time.time >= endAt)
            Finish(interrupted: false);
    }

    void Finish(bool interrupted)
    {
        active = false;
        invulnerable = false;
        fxAt = hitboxAt = hitboxEnd = shakeAt = invulnAt = endAt = -1f;
        DisableHitbox();

        // Cooldown starts when the punch ends — player is vulnerable again here.
        cooldownReadyAt = Time.time + Mathf.Max(0f, cooldown);

        spriteAnimator?.SetBool(IsAttackingHash, false);
        motor?.LockMovement(false);
        motor?.UnlockFacing();

        combat?.EndSkillAttack(interrupted);
    }

    void PlayCameraShake()
    {
        if (!enableCameraShake || cameraShakeDuration <= 0f)
            return;

        if (!cameraShake)
            cameraShake = FindFirstObjectByType<CameraShakeCinemachine>();
        if (!cameraShake)
            return;

        cameraShake.Shake(cameraShakeDuration, cameraShakeAmplitude, cameraShakeFrequency);
    }

    void EnableHitbox()
    {
        if (!meleeHitbox || !meleeHitboxTransform || motor == null || config == null)
            return;

        // Apply size/pose while off so the first visible frame is already correct
        // (avoids a flash of the combo Attack1 hitbox size).
        if (meleeHitbox.activeSelf)
            meleeHitbox.SetActive(false);

        PositionHitbox(hitboxForwardDistance, hitboxLocalOffset, hitboxWorldScale);
        if (hitboxBoxSize.sqrMagnitude > 0.0001f)
        {
            if (!meleeHitboxCollider)
                meleeHitboxCollider = meleeHitbox.GetComponent<BoxCollider>();
            if (meleeHitboxCollider)
                meleeHitboxCollider.size = hitboxBoxSize;
        }

        float window = hitboxUntilAnimEnd
            ? Mathf.Max(0.02f, endAt - Time.time)
            : Mathf.Max(0.02f, hitboxActiveDuration);

        var hb = meleeHitbox.GetComponent<MeleeHitbox>();
        if (hb)
        {
            hb.SetOwner(transform);
            hb.SetKnockback(pushEnemy, knockbackForce, knockbackDuration);
            hb.SetOutgoingDamageType(DamageType.Electrocute);
            if (config.useWeaponDamage)
                hb.ClearOverrideDamage();
            else
                hb.SetOverrideDamage(config.damage);
            hb.SetDebugVisual(showHitboxDebug, hitboxDebugColor);
        }

        meleeHitbox.SetActive(true);
        if (hb)
            hb.BeginHitWindow(3, window);
    }

    void DisableHitbox()
    {
        if (meleeHitbox)
            meleeHitbox.SetActive(false);
    }

    void PositionHitbox(float forwardDistance, Vector3 localOffset, float worldScale)
    {
        Vector2 dir2 = motor.GetFacing2D();
        if (dir2.sqrMagnitude < 0.001f) dir2 = Vector2.down;
        dir2.Normalize();

        Vector3 forward = new Vector3(dir2.x, 0f, dir2.y);
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
        else right.Normalize();

        Vector3 parentLossy = transform.lossyScale;
        float s = Mathf.Max(0.0001f, worldScale);
        meleeHitboxTransform.localScale = new Vector3(
            s / Mathf.Max(0.0001f, parentLossy.x),
            s / Mathf.Max(0.0001f, parentLossy.y),
            s / Mathf.Max(0.0001f, parentLossy.z)
        );

        float height = !Mathf.Approximately(localOffset.y, 0f)
            ? localOffset.y
            : defaultHitboxHeightWorld;

        Vector3 worldPos = transform.position
                           + forward * (forwardDistance + localOffset.z)
                           + right * localOffset.x;
        worldPos.y = transform.position.y + height;

        meleeHitboxTransform.SetPositionAndRotation(
            worldPos,
            Quaternion.LookRotation(forward, Vector3.up));
        Physics.SyncTransforms();
    }

    void PlayElectroDomeInFront()
    {
        var fx = EnsureElectroDome();
        if (fx == null)
            return;

        fx.size = Mathf.Max(0.01f, electroDomeSize);

        Vector2 face = motor != null ? motor.GetFacing2D() : Vector2.down;
        Vector3 forward = motor != null
            ? motor.FacingToWorld(face)
            : new Vector3(face.x, 0f, face.y);
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 0.0001f)
            right = Vector3.right;
        else
            right.Normalize();

        Vector3 point = transform.position
                        + forward * (electroDomeForwardDistance + electroDomeOffset.z)
                        + right * electroDomeOffset.x
                        + Vector3.up * electroDomeOffset.y;

        Vector3 normal = Vector3.up;
        if (fx.groundDetection
            && gameObject.scene.IsValid()
            && gameObject.scene.GetPhysicsScene().Raycast(
                point + Vector3.up * fx.groundDistance,
                Vector3.down,
                out var hit,
                fx.groundDistance * 2f,
                fx.groundMask,
                QueryTriggerInteraction.Ignore))
        {
            point = hit.point;
            normal = hit.normal;
        }

        fx.TriggerImpactAt(point, normal);
    }

    RoqueElectroDomeEmitter EnsureElectroDome()
    {
        if (electroDome == null)
            electroDome = GetComponent<RoqueElectroDomeEmitter>();
        if (electroDome == null)
            electroDome = gameObject.AddComponent<RoqueElectroDomeEmitter>();

        electroDome.useResonance = true;
        electroDome.useOriginalTuning = false;
        electroDome.size = Mathf.Max(0.01f, electroDomeSize);
        // Placement is driven by PlayElectroDomeInFront (facing), not transform-local offset.
        electroDome.localOffset = Vector3.zero;

        if (electroDome.facingSprite == null)
        {
            if (spriteAnimator != null)
                electroDome.facingSprite = spriteAnimator.GetComponent<SpriteRenderer>();
            if (electroDome.facingSprite == null)
                electroDome.facingSprite = GetComponentInChildren<SpriteRenderer>();
        }

        if (config != null && config.qualityOverride != null)
            electroDome.quality = config.qualityOverride;
        else if (electroDome.quality == null)
            electroDome.quality = Resources.Load<RoqueElectroDomeQuality>("RoqueElectroDomeV2/High V2");

        if (config != null && config.profileOverride != null)
            electroDome.resonanceProfile = config.profileOverride;
        else if (electroDome.resonanceProfile == null)
            electroDome.resonanceProfile =
                Resources.Load<RoqueElectroDomeProfile>("RoqueElectroDomeV2/JYN Thunder God V2 Resonance");

        return electroDome;
    }
}
