using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class EnemyHealth : MonoBehaviour
{
    // Registry for combat queries (soft targeting, AOE, etc.) — mirrors PlayerHealth.All.
    static readonly List<EnemyHealth> all = new List<EnemyHealth>(64);
    public static IReadOnlyList<EnemyHealth> All => all;

    /// <summary>
    /// Fired once when this enemy dies (after <see cref="IsDead"/> is true).
    /// Used by <c>EncounterKillGate</c> and other encounter logic.
    /// </summary>
    public static event System.Action<EnemyHealth> Died;

    EnemyAI ai;
    EnemyCombatController combat;
    EnemyMotor motor;

    [Header("Health")]
    public int maxHealth = 30;
    public int currentHealth;

    [Header("Damage Reaction")]
    [Tooltip("If OFF, the enemy IGNORES hit-flinch: no Hurt animation, no " +
             "knockback, no hit-stun, and the current attack is NOT cancelled. " +
             "Damage still applies. Use this for hyperarmor bosses or enemies " +
             "whose attacks can't be interrupted by hitting them.")]
    public bool canBeInterrupted = true;

    [Header("Hit Stun")]
    public float hitStunTime = 0.08f;

    [Header("Default Knockback")]
    public float defaultKnockbackForce = 6f;
    public float defaultKnockbackTime = 0.25f;

    [Header("Knockback Response")]
    [Tooltip("Multiplies incoming knockback force (and duration). " +
             "1 = normal, 0 = immovable, 0.3 = heavy/large enemy. " +
             "Attacker still provides the base intent (Jyn/Ax/combo step).")]
    [Min(0f)]
    public float knockbackReceiveMultiplier = 1f;

    [Header("Per Hit Knockback (fallback)")]
    [Tooltip("Used when the attacker does NOT send its own knockback " +
             "(e.g. spells). Player melee uses PlayerCombatController → " +
             "Knockback Per Combo Step instead.\n" +
             "Index 0 = Attack1, 1 = Attack2, 2 = Attack3.")]
    public bool[] knockbackEnabledPerStep = new bool[] { false, true, true };

    [Tooltip("Fallback push speed per combo step (world units/sec).")]
    public float[] knockbackForcePerStep = new float[] { 0f, 2.5f, 10f };

    [Tooltip("Fallback push duration per combo step.")]
    public float[] knockbackTimePerStep = new float[] { 0f, 0.1f, 0.28f };

    [Header("Flash")]
    [SerializeField] private float flashDuration = 0.08f;
    [Tooltip("How white the hit makes the enemy. Sprites: below 0.8 the sprite shows through, above 0.9 it glows with the scene bloom. Meshes: emission, can go over 1.")]
    [SerializeField] private float flashIntensity = 0.83f;

    const float BlockFlashDuration = 0.05f;
    static readonly Color BlockFlashColor = Color.white * 0.83f;

    [Header("Loot")]
    [Tooltip("What it leaves on the floor when it dies. Empty = nothing.")]
    [SerializeField] private EnemyLootTable loot;

    [Header("Hurt SFX")]
    [SerializeField] private AudioClip[] hurtSounds;
    [SerializeField] private AudioClip deathSound;

    [Range(0f, 1f)]
    [SerializeField] private float hurtVolume = 1f;

    [Range(0f, 0.5f)]
    [SerializeField] private float hurtPitchVariation = 0.1f;

    [Header("Death")]
    [SerializeField] private float deathHurtPlayTime = 0.15f;
    [SerializeField] private float deathFadeTime = 0.8f;
    [SerializeField] private string deathHurtStateName = "Hurt";

    [Range(0f, 1f)]
    [SerializeField] private float deathFreezeNormalizedTime = 0.8f;

    [Header("Death White + Clip Threshold")]
    [SerializeField] private float deathWhiteIntensity = 5f;
    [SerializeField] private float deathDitherStart = 0.01f;
    [SerializeField] private float deathDitherEnd = -1f;

    EnemyVisuals visuals;
    Coroutine flashRoutine;

    bool isDead;
    public bool IsDead => isDead;

    void Awake()
    {
        currentHealth = maxHealth;

        ai = GetComponent<EnemyAI>();
        combat = GetComponent<EnemyCombatController>();
        motor = GetComponent<EnemyMotor>();

        // Resolve the visual driver. If none is present, auto-add the sprite
        // variant so legacy 2D enemy prefabs keep working with no changes.
        visuals = GetComponent<EnemyVisuals>();
        if (visuals == null)
            visuals = gameObject.AddComponent<EnemySpriteVisuals>();
    }

    void OnEnable()
    {
        if (!all.Contains(this))
            all.Add(this);
    }

    void OnDisable()
    {
        all.Remove(this);
    }

    public void TakeDamage(int amount, Vector3 hitDir, int step)
    {
        TakeDamage(amount, hitDir, step, useAttackerKnockback: false, push: false, force: 0f, duration: 0f, DamageType.Normal);
    }

    /// <summary>
    /// Player melee overload: knockback comes from the attacker's combo profile
    /// (PlayerCombatController.knockbackPerStep), not this enemy's fallback arrays.
    /// </summary>
    public void TakeDamage(int amount, Vector3 hitDir, int step, bool push, float force, float duration)
    {
        TakeDamage(amount, hitDir, step, useAttackerKnockback: true, push, force, duration, DamageType.Normal);
    }

    public void TakeDamage(int amount, Vector3 hitDir, int step, bool push, float force, float duration, DamageType damageType)
    {
        TakeDamage(amount, hitDir, step, useAttackerKnockback: true, push, force, duration, damageType);
    }

    void TakeDamage(int amount, Vector3 hitDir, int step, bool useAttackerKnockback, bool push, float force, float duration, DamageType damageType)
    {
        if (isDead) return;

        hitDir.y = 0f;

        if (hitDir.sqrMagnitude < 0.0001f)
        {
            if (ai != null && ai.player != null)
            {
                hitDir = (transform.position - ai.player.position).normalized;
                hitDir.y = 0f;
            }
            else
            {
                hitDir = -transform.forward;
            }
        }

        // Hits that never pass through MeleeHitbox (spells, other damage) land here.
        // A blocked player swing already returned inside MeleeHitbox, so it does
        // not flash or shake a second time.
        if (ai != null && ai.BlocksAttackFrom(transform.position - hitDir))
        {
            ai.NotifyBlockedHit();
            StartFlash(BlockFlashColor, BlockFlashDuration);
            return;
        }

        if (ai != null)
            ai.BreakDefense();

        var affinity = GetComponent<EnemyAffinity>();
        if (affinity != null)
            amount = affinity.ModifyDamage(amount, damageType);

        currentHealth -= amount;
        currentHealth = Mathf.Max(currentHealth, 0);

        if (currentHealth <= 0)
        {
            Die();
            return;
        }

        bool statusHit = damageType == DamageType.Electrocute || damageType == DamageType.SteamBurn;

        // Flash + hurt sfx always happen (visual/audio feedback of the hit).
        // Electrocute owns a longer blue flicker via EnemyStatusEffects — skip the white flash.
        if (!statusHit)
            StartFlash(Color.white * flashIntensity, flashDuration);
        PlayHurtSfx();

        // If the enemy is uninterruptible, skip ALL flinch behaviour:
        // no knockback, no hitstun, no Hurt animation, current attack keeps
        // going. The damage still counted (currentHealth already reduced).
        if (!canBeInterrupted) return;

        // IMPORTANT:
        // Face / knockback must happen BEFORE Hurt animation is triggered.
        bool didKnockback = useAttackerKnockback
            ? ApplyAttackerKnockback(hitDir, push, force, duration)
            : ApplyStepKnockback(hitDir, step);

        if (motor != null)
        {
            if (!didKnockback)
                motor.FaceDirection(-hitDir);

            motor.ApplyHitStun(hitStunTime);
        }

        if (combat != null)
            combat.OnTakeDamage(hitDir);

        var ranged = GetComponent<EnemyRangedCombatController>();
        if (ranged != null)
            ranged.OnTakeDamage(hitDir);

        if (statusHit)
        {
            var status = GetComponent<EnemyStatusEffects>();
            if (status == null)
                status = gameObject.AddComponent<EnemyStatusEffects>();
            status.Apply(damageType, hitDir);
        }
    }

    bool ApplyAttackerKnockback(Vector3 hitDir, bool push, float force, float duration)
    {
        if (motor == null) return false;
        if (!push || force <= 0f || duration <= 0f) return false;

        return ApplyScaledKnockback(hitDir, force, duration);
    }

    bool ApplyStepKnockback(Vector3 hitDir, int step)
    {
        if (motor == null) return false;

        int index = step - 1;
        if (index < 0) return false;

        bool enabled = StepValue(knockbackEnabledPerStep, index, false);
        if (!enabled) return false;

        float force = StepValue(knockbackForcePerStep, index, defaultKnockbackForce);
        float time = StepValue(knockbackTimePerStep, index, defaultKnockbackTime);

        if (force <= 0f || time <= 0f) return false;

        return ApplyScaledKnockback(hitDir, force, time);
    }

    bool ApplyScaledKnockback(Vector3 hitDir, float force, float duration)
    {
        float mul = Mathf.Max(0f, knockbackReceiveMultiplier);
        if (mul <= 0f) return false;

        motor.DoKnockback(hitDir, force * mul, duration * mul);
        return true;
    }

    static T StepValue<T>(T[] perStep, int index, T fallback)
    {
        return perStep != null && index >= 0 && index < perStep.Length ? perStep[index] : fallback;
    }

    void Die()
    {
        if (isDead) return;
        isDead = true;

        StopAllMovementImmediately();

        if (loot != null)
            loot.Drop(motor != null ? motor.FeetPosition : transform.position);

        PlayDeathSfx();

        try
        {
            Died?.Invoke(this);
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex, this);
        }

        StartCoroutine(DieRoutine());
    }

    void StopAllMovementImmediately()
    {
        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            flashRoutine = null;
        }

        if (ai != null) ai.enabled = false;

        if (combat != null)
        {
            EnemyAttackScheduler.ReleaseIfExists(combat);
            combat.DisableHitbox();
            combat.enabled = false;
        }

        var ranged = GetComponent<EnemyRangedCombatController>();
        if (ranged != null)
        {
            EnemyAttackScheduler.ReleaseIfExists(ranged);
            ranged.enabled = false;
        }

        if (motor != null)
        {
            motor.Stop();
            motor.enabled = false;
        }

        var push = GetComponent<CharacterPushApart>();
        if (push != null) push.enabled = false;

        var rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }

        var rb2d = GetComponent<Rigidbody2D>();
        if (rb2d != null)
        {
            rb2d.linearVelocity = Vector2.zero;
            rb2d.angularVelocity = 0f;
            rb2d.bodyType = RigidbodyType2D.Kinematic;
        }

        var cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        foreach (var c in GetComponentsInChildren<Collider>())
            if (c != null) c.enabled = false;

        foreach (var c in GetComponentsInChildren<Collider2D>())
            if (c != null) c.enabled = false;
    }

    IEnumerator DieRoutine()
    {
        Vector3 frozenPosition = transform.position;

        var animator = GetComponentInChildren<Animator>();

        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.ResetTrigger("Attack");
            animator.SetBool("IsAttacking", false);
            animator.SetBool("isDefending", false);
            animator.ResetTrigger("Hurt");

            animator.speed = 1f;
            animator.Play(deathHurtStateName, 0, 0f);
            animator.Update(0f);
        }

        SetDeathVisual(1f, deathDitherStart, deathWhiteIntensity);

        float hurtTimer = 0f;

        while (hurtTimer < deathHurtPlayTime)
        {
            transform.position = frozenPosition;
            hurtTimer += EnemyClock.deltaTime;
            yield return null;
        }

        if (animator != null)
        {
            animator.Play(deathHurtStateName, 0, deathFreezeNormalizedTime);
            animator.Update(0f);
            animator.speed = 0f;
        }

        float dur = Mathf.Max(0.01f, deathFadeTime);
        float t = 0f;

        while (t < dur)
        {
            transform.position = frozenPosition;

            if (animator != null)
            {
                animator.Play(deathHurtStateName, 0, deathFreezeNormalizedTime);
                animator.Update(0f);
            }

            t += EnemyClock.deltaTime;

            float normalized = Mathf.Clamp01(t / dur);

            float alpha = 1f;
            float dither = Mathf.Lerp(deathDitherStart, deathDitherEnd, normalized);
            float white = deathWhiteIntensity;

            SetDeathVisual(alpha, dither, white);

            yield return null;
        }

        SetDeathVisual(1f, deathDitherEnd, deathWhiteIntensity);

        Destroy(gameObject);
    }

    void SetDeathVisual(float alpha, float dither, float white)
    {
        if (visuals != null) visuals.SetDeathVisual(alpha, dither, white);
    }

    AudioClip RandomHurtClip()
    {
        return hurtSounds != null && hurtSounds.Length > 0
            ? hurtSounds[Random.Range(0, hurtSounds.Length)]
            : null;
    }

    void PlayHurtSfx()
    {
        if (AudioManager.Instance != null)
            PlaySfx(RandomHurtClip());
    }

    void PlayDeathSfx()
    {
        if (AudioManager.Instance != null)
            PlaySfx(deathSound != null ? deathSound : RandomHurtClip());
    }

    void PlaySfx(AudioClip clip)
    {
        if (clip == null) return;

        var src = AudioManager.Instance.PlaySFXAt(clip, transform.position, hurtVolume);

        if (src != null && hurtPitchVariation > 0f)
            src.pitch = 1f + Random.Range(-hurtPitchVariation, hurtPitchVariation);
    }

    void StartFlash(Color color, float duration)
    {
        if (flashRoutine != null)
            StopCoroutine(flashRoutine);

        flashRoutine = StartCoroutine(Flash(color, duration));
    }

    IEnumerator Flash(Color color, float duration)
    {
        if (visuals == null) yield break;
        visuals.SetFlashColor(color);
        float t = 0f;
        while (t < duration)
        {
            t += EnemyClock.deltaTime;
            yield return null;
        }
        visuals.SetFlashColor(Color.black);
        flashRoutine = null;
    }
}
