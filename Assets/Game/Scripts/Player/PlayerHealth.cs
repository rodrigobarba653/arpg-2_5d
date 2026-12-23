using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    // ============================================================
    // STATIC REGISTRY — every PlayerHealth in the scene registers here so
    // the menu / UI can enumerate all party members without a separate manager.
    // ============================================================
    static readonly List<PlayerHealth> all = new List<PlayerHealth>();
    public static IReadOnlyList<PlayerHealth> All => all;

    [Header("Identity")]
    [Tooltip("Character template (portrait, name, class, element). Identity only — stats live below.")]
    public CharacterDefinition character;

    [Header("Health")]
    public int maxHealth = 100;
    public int currentHealth = 100;

    [Header("Mana")]
    public float maxMana = 100f;
    public float currentMana = 100f;

    [Header("AP")]
    public int maxAP = 8;
    public int currentAP = 2;

    [Header("Progression")]
    [Tooltip("Current level. Use Heal()/Damage()/SpendMP() etc. and LevelUp() to grow.")]
    public int level = 1;

    /// <summary>Fired whenever any stat changes. UI binds to this for live updates.</summary>
    public event Action OnStatsChanged;

    [Header("State")]
    public bool isTakingDamage;

    [Header("Damage Lock")]
    [SerializeField] private float damageLockTime = 0.3f;

    [Header("Knockback")]
    [SerializeField] private float knockbackForce = 6f;
    [SerializeField] private float knockbackDuration = 0.15f;

    [Header("Flicker")]
    [SerializeField] private float flickerDuration = 0.3f;
    [SerializeField] private float flickerInterval = 0.05f;

    [Header("Hit Flash")]
    [Tooltip("White flash on the body + child SpriteLightingControllers while the flicker runs.")]
    [SerializeField] private Color hitFlashColor = Color.white;
    [SerializeField, Range(0f, 1f)] private float hitFlashStrength = 1f;

    [Header("Camera Shake")]
    [SerializeField] private CameraShakeCinemachine cameraShake;
    [SerializeField] private float hitShakeDuration = 0.18f;
    [SerializeField] private float hitShakeMagnitude = 0.14f;

    SpriteRenderer[] spriteRenderers;
    SpriteLightingController[] lightingControllers;

    Animator animator;
    PlayerMotor motor;

    Coroutine damageRoutine;
    Coroutine flickerRoutine;
    Coroutine hitFlashRoutine;

    // Polled in Update — when reached, isTakingDamage is forced off. This is a
    // safety net so the player never gets stuck unable to attack / roll if the
    // DamageLockRoutine dies (scene transition, exception, etc.).
    float damageLockEndTime = -1f;

    /// <summary>Time.time at which the current damage lock ends. -1 if not
    /// currently locked. Read by PartySwapInput to enforce a grace period
    /// where swap is denied around the moment of a hit.</summary>
    public float DamageLockEndTime => damageLockEndTime;

    static readonly int FlashColorID = Shader.PropertyToID("_FlashColor");

    void Awake()
    {
        spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        lightingControllers = GetComponentsInChildren<SpriteLightingController>(true);
        animator = GetComponentInChildren<Animator>();
        motor = GetComponent<PlayerMotor>();

        if (cameraShake == null)
            cameraShake = FindFirstObjectByType<CameraShakeCinemachine>();
    }

    void OnEnable()
    {
        if (!all.Contains(this))
        {
            all.Add(this);
            Party.RaisePartyChanged();
        }

        // If we were disabled mid-damage (e.g. SceneTeleporter froze us during
        // a knockback), reset state so the player can attack / roll again.
        isTakingDamage = false;
        damageLockEndTime = -1f;
        damageRoutine = null;

        if (motor != null)
        {
            motor.LockMovement(false);
            motor.UnlockFacing();
        }
    }

    void OnDisable()
    {
        if (all.Remove(this))
            Party.RaisePartyChanged();

        // Stop any in-flight routines explicitly so they don't leak state.
        if (damageRoutine != null)
        {
            StopCoroutine(damageRoutine);
            damageRoutine = null;
        }
        if (flickerRoutine != null)
        {
            StopCoroutine(flickerRoutine);
            flickerRoutine = null;
        }
        if (hitFlashRoutine != null)
        {
            StopCoroutine(hitFlashRoutine);
            hitFlashRoutine = null;
        }
        ClearHitFlash();

        PlayerStatusEffects status = GetComponent<PlayerStatusEffects>();
        if (status != null)
            status.ClearImmediate();
    }

    void Update()
    {
        // Failsafe-style damage lock release. Polling Time.time is more robust
        // than a coroutine: if anything kills the coroutine mid-flight (scene
        // transition, exception, second hit timing edge case), the player would
        // be stuck unable to attack or roll. Polling guarantees release.
        if (!isTakingDamage)
            return;

        // Status stun owns the lock until it finishes (full Jyn-Stun-* length).
        PlayerStatusEffects status = GetComponent<PlayerStatusEffects>();
        if (status != null && status.IsActive)
        {
            if (motor != null)
                motor.LockMovement(true);
            if (Time.time >= damageLockEndTime)
                damageLockEndTime = Time.time + 0.05f;
            return;
        }

        if (Time.time >= damageLockEndTime)
        {
            isTakingDamage = false;
            damageLockEndTime = -1f;

            // Thunder Punch (and similar skills) own movement/facing while active.
            // Armor hits still set short i-frames — don't unlock their locks early.
            if (motor != null && !HasActiveArmorSkill())
            {
                motor.LockMovement(false);
                motor.UnlockFacing();
            }
        }
    }

    bool HasActiveArmorSkill()
    {
        var thunder = GetComponent<ThunderPunch>();
        return thunder != null && thunder.IsActive;
    }

    /// <summary>
    /// True while Thunder Punch is active but not yet in full i-frames.
    /// Non-heavy only chip damage + flash; heavy still interrupts.
    /// </summary>
    public bool AbsorbsNonHeavyHits()
    {
        var thunder = GetComponent<ThunderPunch>();
        return thunder != null && thunder.IsActive && !thunder.IsInvulnerable;
    }

    /// <summary>True during Thunder Punch late-window full i-frames (no damage / knockback).</summary>
    public bool IsSkillInvulnerable()
    {
        var thunder = GetComponent<ThunderPunch>();
        return thunder != null && thunder.IsInvulnerable;
    }

    /// <summary>
    /// Extends i-frames + movement lock (used by Electrocute/SteamBurn for full stun).
    /// </summary>
    public void BeginStatusLock(float seconds)
    {
        float end = Time.time + Mathf.Max(0.05f, seconds);
        if (!isTakingDamage || end > damageLockEndTime)
            damageLockEndTime = end;

        isTakingDamage = true;
        if (motor != null)
            motor.LockMovement(true);
    }

    /// <summary>
    /// Flicker + flash tint for a custom duration/color (status or normal hit).
    /// </summary>
    public void PlayDamageVisuals(Color flashColor, float flashStrength, float duration, float interval)
    {
        if (Party.Active != this)
            return;
        if (spriteRenderers == null || spriteRenderers.Length == 0)
            return;

        if (flickerRoutine != null)
            StopCoroutine(flickerRoutine);
        if (hitFlashRoutine != null)
            StopCoroutine(hitFlashRoutine);

        SetRenderersVisible(true);
        ApplyHitFlash(flashColor, flashStrength);
        flickerRoutine = StartCoroutine(FlickerRoutine(duration, interval));
        hitFlashRoutine = StartCoroutine(HitFlashRoutine(duration, flashColor, flashStrength));
    }

    public void NotifyStatsChanged() => OnStatsChanged?.Invoke();

    public void TakeDamage(int amount, Vector3 hitDirection)
    {
        TakeDamage(amount, hitDirection, DamageType.Normal, isHeavy: false);
    }

    public void TakeDamage(int amount, Vector3 hitDirection, DamageType damageType)
    {
        TakeDamage(amount, hitDirection, damageType, isHeavy: false);
    }

    /// <summary>
    /// Same as enemy hits. Electrocute/SteamBurn still play Hit, then stun pose + VFX
    /// via <see cref="PlayerStatusEffects"/>.
    /// Non-heavy hits during Thunder Punch chip HP + flash without suspending the punch.
    /// </summary>
    public void TakeDamage(int amount, Vector3 hitDirection, DamageType damageType, bool isHeavy)
    {
        // I-frames: no damage / re-hit while locked or mid-status stun.
        if (isTakingDamage)
            return;

        // Thunder Punch late window: full invuln until the punch ends (cooldown is vulnerable).
        if (IsSkillInvulnerable())
            return;

        PlayerStatusEffects activeStatus = GetComponent<PlayerStatusEffects>();
        if (activeStatus != null && activeStatus.IsActive)
            return;

        bool statusHit = damageType == DamageType.Electrocute || damageType == DamageType.SteamBurn;
        bool armorThrough = !isHeavy && !statusHit && AbsorbsNonHeavyHits();

        PlayerCombatController combat = GetComponent<PlayerCombatController>();
        if (!armorThrough && combat != null)
            combat.InterruptCombatActions();

        if (currentHealth <= 0) return;

        currentHealth = Mathf.Max(0, currentHealth - amount);
        OnStatsChanged?.Invoke();

        // Stamp the party-wide last-damage timestamp BEFORE isTakingDamage is
        // set below. PartySwapInput uses this to block reflex swap presses that
        // arrive on the same frame as the hit but before isTakingDamage flips.
        if (Party.Active == this)
            Party.NotifyActiveTookDamage();

        Debug.Log(
            $"[PlayerHealth] {name} took {amount} ({damageType}" +
            $"{(isHeavy ? ", heavy" : "")}{(armorThrough ? ", armor" : "")})" +
            $" damage. HP = {currentHealth}/{maxHealth}",
            this);

        if (cameraShake != null)
            cameraShake.Shake(hitShakeDuration, hitShakeMagnitude);

        if (armorThrough)
        {
            // Chip + blink only — keep Thunder Punch anim / hitbox / facing.
            BeginIFramesOnly(damageLockTime);
            PlayDamageVisuals(hitFlashColor, hitFlashStrength, flickerDuration, flickerInterval);

            if (currentHealth <= 0)
                ForceDeathFromArmorHit();
            return;
        }

        // hitDirection is the knockback push (attacker -> player). Sprite/facing
        // must look the opposite way — toward where the attack came from.
        Vector3 knockbackDir = hitDirection;
        knockbackDir.y = 0f;

        if (knockbackDir.sqrMagnitude < 0.001f)
            knockbackDir = -transform.forward;

        knockbackDir.Normalize();

        Vector2 faceAttacker2D = Vector2.down;
        if (motor != null)
        {
            faceAttacker2D = motor.WorldToFacing(-knockbackDir);
            motor.LockFacing(faceAttacker2D);
        }

        if (animator != null)
        {
            animator.SetFloat("HitX", faceAttacker2D.x);
            animator.SetFloat("HitY", faceAttacker2D.y);

            animator.ResetTrigger("Hit");
            animator.SetTrigger("Hit");
        }

        float statusLock = 0f;
        if (statusHit)
        {
            PlayerStatusEffects status = GetComponent<PlayerStatusEffects>();
            if (status == null)
                status = gameObject.AddComponent<PlayerStatusEffects>();
            status.EnsureDefaults();
            statusLock = status.Apply(damageType, faceAttacker2D);
        }

        if (motor != null)
            motor.BeginKnockback(knockbackDir, knockbackForce, knockbackDuration);

        float lockTime = Mathf.Max(damageLockTime, statusLock);
        BeginStatusLock(lockTime);

        // Normal Hit: short Hurt tint. Status: PlayerStatusEffects drives a
        // longer, per-status color for the full Stun clip — skip here.
        if (!statusHit)
            PlayDamageVisuals(hitFlashColor, hitFlashStrength, flickerDuration, flickerInterval);

        if (currentHealth <= 0)
            ForceDeathFromArmorHit();
    }

    /// <summary>
    /// Short i-frames without stealing movement/facing from an active skill.
    /// </summary>
    void BeginIFramesOnly(float seconds)
    {
        float end = Time.time + Mathf.Max(0.05f, seconds);
        if (!isTakingDamage || end > damageLockEndTime)
            damageLockEndTime = end;
        isTakingDamage = true;
    }

    void ForceDeathFromArmorHit()
    {
        if (damageRoutine != null)
            StopCoroutine(damageRoutine);

        if (flickerRoutine != null)
            StopCoroutine(flickerRoutine);

        if (hitFlashRoutine != null)
            StopCoroutine(hitFlashRoutine);

        ClearHitFlash();
        SetRenderersVisible(true);

        if (motor != null)
        {
            motor.CancelKnockback();
            motor.LockMovement(true);
        }

        Die();
    }

    IEnumerator FlickerRoutine(float duration, float interval)
    {
        float timer = 0f;
        bool visible = true;
        float step = Mathf.Max(0.01f, interval);

        while (timer < duration)
        {
            visible = !visible;
            SetRenderersVisible(visible);

            yield return new WaitForSeconds(step);
            timer += step;
        }

        SetRenderersVisible(true);
        flickerRoutine = null;
    }

    IEnumerator HitFlashRoutine(float duration, Color color, float strength)
    {
        // Re-assert tint while flickering (enabled toggles can drop property state).
        float timer = 0f;
        float step = 0.05f;
        while (timer < duration)
        {
            ApplyHitFlash(color, strength);
            yield return new WaitForSeconds(step);
            timer += step;
        }

        ClearHitFlash();
        hitFlashRoutine = null;
    }

    void ApplyHitFlash(Color color, float strength)
    {
        if (lightingControllers != null && lightingControllers.Length > 0)
        {
            for (int i = 0; i < lightingControllers.Length; i++)
            {
                SpriteLightingController lighting = lightingControllers[i];
                if (lighting == null) continue;
                lighting.TriggerFlash(color, strength);
            }
            return;
        }

        WriteFlashFallback(color * strength);
    }

    void ClearHitFlash()
    {
        if (lightingControllers != null)
        {
            for (int i = 0; i < lightingControllers.Length; i++)
            {
                SpriteLightingController lighting = lightingControllers[i];
                if (lighting == null) continue;
                lighting.ClearFlash();
            }
        }

        if (lightingControllers == null || lightingControllers.Length == 0)
            WriteFlashFallback(Color.black);
    }

    void WriteFlashFallback(Color color)
    {
        if (spriteRenderers == null) return;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            SpriteRenderer sr = spriteRenderers[i];
            if (sr == null) continue;

            Material matInstance = sr.material;
            if (matInstance != null && matInstance.HasProperty(FlashColorID))
                matInstance.SetColor(FlashColorID, color);

            var block = new MaterialPropertyBlock();
            sr.GetPropertyBlock(block);
            block.SetColor(FlashColorID, color);
            sr.SetPropertyBlock(block);
        }
    }

    void SetRenderersVisible(bool visible)
    {
        if (spriteRenderers == null || spriteRenderers.Length == 0)
            return;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] == null)
                continue;

            spriteRenderers[i].enabled = visible;
        }
    }

    public void Heal(int amount)
    {
        if (amount <= 0) return;

        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        OnStatsChanged?.Invoke();
    }

    public bool HasMP(float amount)
    {
        return amount <= 0f || currentMana + 0.0001f >= amount;
    }

    public bool TrySpendMP(float amount)
    {
        if (amount <= 0f)
            return true;
        if (!HasMP(amount))
            return false;
        SpendMP(amount);
        return true;
    }

    public void SpendMP(int amount) => SpendMP((float)amount);

    public void SpendMP(float amount)
    {
        if (amount <= 0f) return;
        currentMana = Mathf.Max(0f, currentMana - amount);
        OnStatsChanged?.Invoke();
    }

    public void RestoreMP(int amount) => RestoreMP((float)amount);

    public void RestoreMP(float amount)
    {
        if (amount <= 0f) return;
        currentMana = Mathf.Min(maxMana, currentMana + amount);
        OnStatsChanged?.Invoke();
    }

    public void SpendAP(int amount)
    {
        if (amount <= 0) return;
        currentAP = Mathf.Max(0, currentAP - amount);
        OnStatsChanged?.Invoke();
    }

    public void RestoreAP(int amount)
    {
        if (amount <= 0) return;
        currentAP = Mathf.Min(maxAP, currentAP + amount);
        OnStatsChanged?.Invoke();
    }

    void Die()
    {
        Debug.Log("Player Dead");
    }
}