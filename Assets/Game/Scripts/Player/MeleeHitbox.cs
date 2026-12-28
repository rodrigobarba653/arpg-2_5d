using UnityEngine;
using System.Collections.Generic;
using Roque.Earthborn;

[RequireComponent(typeof(BoxCollider))]
public class MeleeHitbox : MonoBehaviour
{
    [Header("Damage")]
    [SerializeField] private int baseDamage = 10;

    [Tooltip("If true and the owner has PlayerEquipment with a weapon equipped, " +
             "use that weapon's damage instead of baseDamage.")]
    [SerializeField] private bool useEquippedWeaponDamage = true;

    [Tooltip("When this hitbox belongs to an enemy: Normal Hit, or Electrocute/SteamBurn status. Ignored for player→enemy hits.")]
    [SerializeField] private DamageType damageType = DamageType.Normal;

    [Tooltip("Enemy→player: heavy hits interrupt Thunder Punch armor. Leave off until an attack needs it.")]
    [SerializeField] private bool isHeavyAttack;

    [Header("Hit Stop")]
    [SerializeField] private bool enableHitStop = true;
    [SerializeField] private float hitStopStep1 = 0.04f;
    [SerializeField] private float hitStopStep2 = 0.06f;
    [SerializeField] private float hitStopStep3 = 0.08f;

    [Header("Hit SFX")]
    [Tooltip("Played at the enemy's position when the hit lands. " +
             "One per combo step if you want variation (otherwise it falls back to index 0).")]
    [SerializeField] private AudioClip[] hitSounds = new AudioClip[3];

    [Tooltip("Optional separate sound played when the hit is blocked by an enemy's guard.")]
    [SerializeField] private AudioClip blockSound;

    [Header("Hit VFX")]
    [Tooltip("Spawned at the enemy when a player melee hit deals damage. Leave empty for no effect.")]
    [SerializeField] private GameObject hitVfxPrefab;

    [Tooltip("Scale multiplier for the spawned effect. 1 is the prefab's own size.")]
    [SerializeField] private float hitVfxScale = 1f;

    [Tooltip("Multiplied into the spawned effect's colors. White leaves the prefab colors alone.")]
    [ColorUsage(true, true)]
    [SerializeField] private Color hitVfxTint = Color.white;

    [Tooltip("How long the spawned effect stays before it is destroyed.")]
    [SerializeField] private float hitVfxLifetime = 2f;

    [Header("Hit Camera Shake")]
    [Tooltip("Small shake when this hit deals damage. Defenders and blocked hits do not shake.")]
    [SerializeField] private bool shakeCameraOnHit = true;
    [SerializeField] private float hitShakeDuration = 0.16f;
    [SerializeField] private float hitShakeAmplitude = 2.5f;
    [SerializeField] private float hitShakeFrequency = 1.5f;

    CameraShakeCinemachine cameraShake;

    [Header("Block Clash")]
    [SerializeField] private float blockEnemyPushForce = 1.25f;
    [SerializeField] private float blockEnemyPushTime = 0.08f;
    [SerializeField] private float blockPlayerPushSpeed = 5f;
    [SerializeField] private float blockPlayerPushTime = 0.12f;

    [Range(0f, 1f)]
    [SerializeField] private float hitVolume = 1f;

    [Header("Safety")]
    [SerializeField] private float autoDisableAfter = 0.20f;

    [Header("Breakable environment (Jyn + Industrial Wrist)")]
    [Tooltip("Item id that must be equipped as a weapon part (Wrist) before " +
             "normal Jyn punches can damage ROQUE breakable walls/grids.")]
    [SerializeField] private string breakableWristPartId = "IndustrialWrist";

    [Tooltip("Only these combo steps damage breakables (1 = Attack1, 3 = Attack3).")]
    [SerializeField] private int[] breakableComboSteps = { 1, 3 };

    [Tooltip("Push away from the wall after a successful stage hit.")]
    [SerializeField] private float breakableKnockbackSpeed = 11f;
    [SerializeField] private float breakableKnockbackDuration = 0.28f;

    [Tooltip("Wait this long (realtime) after the hit lands, then freeze the world.")]
    [SerializeField] private float breakableFreezeDelay = 0.08f;

    [Tooltip("World freeze length (HitStopper) after the impact window.")]
    [SerializeField] private float breakableWorldFreeze = 3f;

    [Tooltip("Seconds before another breakable stage hit is accepted. Also locks player movement.")]
    [SerializeField] private float breakableHitCooldown = 1.25f;

    [Header("Debug")]
    [SerializeField] private bool logDebug = true;
    [SerializeField] private bool alwaysShowDebug = true;
    [SerializeField] private Color debugColor = new Color(1f, 0f, 1f, 0.25f);

    Transform owner;

    private readonly HashSet<int> hitEnemyIds = new HashSet<int>();
    private readonly HashSet<int> hitPlayerIds = new HashSet<int>();
    private readonly HashSet<int> hitBreakableIds = new HashSet<int>();

    private float disableAtTime = -1f;
    private float nextBreakableHitAt = -1f;

    private GameObject debugCube;
    private BoxCollider box;

    private int attackStep = 1;

    // Knockback for the current swing (set by PlayerCombatController per combo step).
    private bool hasAttackerKnockback;
    private bool knockbackPush;
    private float knockbackForce;
    private float knockbackDuration;

    // Outgoing flavor for player→enemy hits (Thunder Punch = Electrocute).
    private bool hasOutgoingDamageType;
    private DamageType outgoingDamageType = DamageType.Normal;

    public void SetAttackStep(int step)
    {
        attackStep = Mathf.Clamp(step, 1, 99);
    }

    /// <summary>
    /// Per-swing knockback owned by the attacker (combo step). When set, EnemyHealth
    /// uses these values instead of its own per-step fallback tables.
    /// </summary>
    public void SetKnockback(bool pushEnemy, float force, float duration)
    {
        hasAttackerKnockback = true;
        knockbackPush = pushEnemy;
        knockbackForce = Mathf.Max(0f, force);
        knockbackDuration = Mathf.Max(0f, duration);
    }

    public void ClearKnockback()
    {
        hasAttackerKnockback = false;
        knockbackPush = false;
        knockbackForce = 0f;
        knockbackDuration = 0f;
    }

    public void SetOutgoingDamageType(DamageType type)
    {
        hasOutgoingDamageType = true;
        outgoingDamageType = type;
    }

    public void ClearOutgoingDamageType()
    {
        hasOutgoingDamageType = false;
        outgoingDamageType = DamageType.Normal;
    }

    public void SetHeavyAttack(bool heavy) => isHeavyAttack = heavy;

    /// <summary>
    /// Start a fresh hit window for this swing. Each enemy/player can be damaged
    /// at most once until the next BeginHitWindow (multi-target still allowed).
    /// Pass <paramref name="duration"/> &gt; 0 to own the window length (skills);
    /// otherwise uses <see cref="SetWindowDuration"/> override or <see cref="autoDisableAfter"/>.
    /// </summary>
    public void BeginHitWindow(int step, float duration = -1f)
    {
        SetAttackStep(step);
        hitEnemyIds.Clear();
        hitPlayerIds.Clear();
        hitBreakableIds.Clear();

        if (box == null)
            box = GetComponent<BoxCollider>();
        if (box)
            box.enabled = true;

        float window = duration > 0f
            ? duration
            : (overrideWindowDuration > 0f ? overrideWindowDuration : autoDisableAfter);
        overrideWindowDuration = -1f;
        disableAtTime = (window > 0f) ? Time.time + window : -1f;
        UpdateDebugCubeActive();
    }

    public void SetOwner(Transform t)
    {
        owner = t;
    }

    void Awake()
    {
        box = GetComponent<BoxCollider>();
        box.isTrigger = true;

        if (alwaysShowDebug)
            CreateDebugCube();

        box.enabled = false;
    }

    void OnEnable()
    {
        if (logDebug)
            Debug.Log($"[Hitbox] ENABLED on {name} | owner={(owner ? owner.name : "NULL")} | step={attackStep}", this);

        // Fresh list when the GO turns on. Window length is owned by BeginHitWindow
        // (or a pre-set SetWindowDuration consumed there) — not by autoDisableAfter here,
        // so skills don't fight the 0.2s failsafe.
        hitEnemyIds.Clear();
        hitPlayerIds.Clear();
        hitBreakableIds.Clear();

        if (box == null)
            box = GetComponent<BoxCollider>();
        if (box)
            box.enabled = true;

        disableAtTime = -1f;
        UpdateDebugCubeActive();
    }

    void OnDisable()
    {
        if (box) box.enabled = false;
        disableAtTime = -1f;
        ClearOverrideDamage();
        ClearKnockback();
        ClearOutgoingDamageType();

        UpdateDebugCubeActive();
    }

    void Update()
    {
        if (disableAtTime > 0f && Time.time >= disableAtTime)
        {
            box.enabled = false;
            disableAtTime = -1f;

            if (logDebug)
                Debug.Log("[Hitbox] AUTO DISABLED collider (failsafe)", this);

            UpdateDebugCubeActive();
        }

        if (debugCube && box)
        {
            debugCube.transform.localPosition = box.center;
            debugCube.transform.localScale = box.size;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (logDebug)
            Debug.Log($"[Hitbox] TRIGGER with: {other.name}", this);

        if (owner == null)
            TryResolveOwner();

        if (!IsOwnerTheActivePlayer())
            return;

        if (BelongsToAx())
            LogAxHit(other);

        if (owner == null)
            return;

        // ignorar al propio dueño
        if (other.transform == owner || other.transform.IsChildOf(owner))
            return;

        bool ownerIsEnemy = owner.GetComponent<EnemyHealth>() != null;
        bool ownerIsPlayer = owner.GetComponent<PlayerHealth>() != null;

        // ======================
        // OWNER = ENEMY
        // ======================
        if (ownerIsEnemy)
        {
            PlayerHealth player = other.GetComponentInParent<PlayerHealth>();

            if (player == null)
                return;

            // Only damage the ACTIVE party member. The dormant player's colliders
            // may still be enabled (pickup triggers, hitboxes, etc.) which would
            // otherwise let one enemy attack damage both characters at once.
            if (Party.Active != null && player != Party.Active)
            {
                if (logDebug)
                    Debug.Log($"[Hitbox] Enemy hit dormant '{player.name}' — ignored (only active takes damage).", this);
                return;
            }

            if (!hitPlayerIds.Add(player.GetInstanceID()))
                return;

            if (logDebug)
                Debug.Log($"[Hitbox] Enemy hit player {player.name}", this);

            DoHitStop();
            Vector3 dir = (player.transform.position - owner.position).normalized;
            bool heavy = isHeavyAttack;
            var enemyAttack = owner.GetComponent<EnemyCombatController>();
            if (enemyAttack != null)
                heavy = heavy || enemyAttack.CurrentAttackIsHeavy;
            player.TakeDamage(ResolveDamage(), dir, damageType, heavy);

            if (enemyAttack != null)
                enemyAttack.NotifyPlayerHit();
            return;
        }

        // ======================
        // OWNER = PLAYER
        // ======================
        if (ownerIsPlayer)
        {
            // Only solid hurtboxes / CharacterController count.
            // Enemy MeleeHitbox (and other triggers) stay active often and would
            // register "phantom" hits far from the visible body.
            if (other.isTrigger)
            {
                if (logDebug)
                    Debug.Log($"[Hitbox] Ignoring trigger collider '{other.name}' (not a hurtbox).", this);
                return;
            }

            // Breakable walls/grids before enemy damage — solid blocker colliders.
            if (TryHitBreakable(other))
                return;

            EnemyHealth enemy = other.GetComponentInParent<EnemyHealth>();

            if (enemy == null)
                return;

            if (!hitEnemyIds.Add(enemy.GetInstanceID()))
                return;

            if (logDebug)
                Debug.Log($"[Hitbox] Player hit enemy {enemy.name}", this);

            // 🔥 OBTENER AI
            EnemyAI ai = enemy.GetComponent<EnemyAI>();

            Vector3 dir = (enemy.transform.position - owner.position).normalized;

            // Player melee that the guard absorbs never reaches EnemyHealth.
            // BlocksAttackFrom is the only test: front arc, or 360 when coverage says so.
            // The clash push below is only this path. A hit that gets through falls
            // through to TakeDamage, which then drops the guard.
            if (ai != null && ai.BlocksAttackFrom(owner.position))
            {
                if (logDebug)
                    Debug.Log("🛡️ BLOCK!", this);

                ai.NotifyBlockedHit();

                var motor = enemy.GetComponent<EnemyMotor>();
                if (motor)
                    motor.DoKnockback(dir, blockEnemyPushForce, blockEnemyPushTime);

                Vector3 pushPlayer = owner.position - enemy.transform.position;
                pushPlayer.y = 0f;
                PlayerMotor playerMotor = owner.GetComponentInParent<PlayerMotor>();
                if (playerMotor != null)
                    playerMotor.BeginKnockback(pushPlayer, blockPlayerPushSpeed, blockPlayerPushTime);

                DoHitStop();
                PlayBlockOrHitSfx(enemy.transform.position, blocked: true);
                return;
            }

            // ======================
            // ⚔️ NORMAL DAMAGE
            // ======================
            DoHitStop();
            PlayBlockOrHitSfx(enemy.transform.position, blocked: false);
            SpawnHitVfx(enemy.transform.position, dir);
            if (!IsDefender(ai))
                ShakeCameraOnHit();

            DamageType outType = hasOutgoingDamageType ? outgoingDamageType : DamageType.Normal;

            if (hasAttackerKnockback)
                enemy.TakeDamage(ResolveDamage(), dir, attackStep, knockbackPush, knockbackForce, knockbackDuration, outType);
            else if (outType != DamageType.Normal)
                enemy.TakeDamage(ResolveDamage(), dir, attackStep, false, 0f, 0f, outType);
            else
                enemy.TakeDamage(ResolveDamage(), dir, attackStep);

            owner.GetComponent<MeleeSoftTargeting>()?.NotifyConnectedHit(enemy);
        }
    }

    int overrideDamage = -1;
    float overrideWindowDuration = -1f;

    /// <summary>Set a damage value that overrides both baseDamage and the
    /// equipped-weapon damage until <see cref="ClearOverrideDamage"/> is called.
    /// Used by <see cref="EnemyCombatController"/> to swap in per-attack damage
    /// for the duration of a variant.</summary>
    public void SetOverrideDamage(int value) => overrideDamage = value;
    public void ClearOverrideDamage() => overrideDamage = -1;

    /// <summary>
    /// Overrides <see cref="autoDisableAfter"/> for the next BeginHitWindow / OnEnable only.
    /// </summary>
    public void SetWindowDuration(float seconds) => overrideWindowDuration = seconds;

    public void ClearWindowDuration() => overrideWindowDuration = -1f;

    /// <summary>
    /// Force the translucent debug cube on/off and optionally retint it for a skill preview.
    /// </summary>
    public void SetDebugVisual(bool show, Color? color = null)
    {
        alwaysShowDebug = show;
        if (color.HasValue)
            debugColor = color.Value;

        if (show && debugCube == null)
            CreateDebugCube();

        if (debugCube != null)
        {
            var renderer = debugCube.GetComponent<MeshRenderer>();
            if (renderer != null && renderer.material != null)
                renderer.material.color = debugColor;
        }

        UpdateDebugCubeActive();
    }

    int ResolveDamage()
    {
        if (overrideDamage >= 0) return overrideDamage;

        if (!useEquippedWeaponDamage || owner == null)
            return baseDamage;

        var eq = owner.GetComponentInParent<PlayerEquipment>();
        if (eq != null && eq.HasWeapon)
            return eq.TotalDamage;  // weapon base + Blade part bonus

        return baseDamage;
    }

    void TryResolveOwner()
    {
        var health = GetComponentInParent<PlayerHealth>();
        if (health != null)
            owner = health.transform;
    }

    bool IsOwnerTheActivePlayer()
    {
        var health = owner != null
            ? owner.GetComponentInParent<PlayerHealth>()
            : GetComponentInParent<PlayerHealth>();
        if (health == null)
            return true;
        return Party.Active == null || Party.Active == health;
    }

    bool BelongsToAx()
    {
        var health = owner != null
            ? owner.GetComponentInParent<PlayerHealth>()
            : GetComponentInParent<PlayerHealth>();

        if (health != null && health.character != null &&
            string.Equals(health.character.id, "Ax", System.StringComparison.OrdinalIgnoreCase))
            return true;

        Transform t = owner != null ? owner : transform;
        while (t != null)
        {
            if (t.name.IndexOf("Ax", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            t = t.parent;
        }
        return false;
    }

    /// <summary>
    /// Jyn normal melee vs ROQUE breakables. Requires Industrial Wrist, combo
    /// steps 1 or 3 only, and interrupts the combo on a successful stage hit.
    /// Third accepted hit opens the blocker inside the ROQUE component.
    /// </summary>
    bool TryHitBreakable(Collider other)
    {
        if (BelongsToAx())
            return false;

        // Thunder Punch / skill hits use the same hitbox with Electrocute — skip.
        if (hasOutgoingDamageType && outgoingDamageType != DamageType.Normal)
            return false;
        var thunder = owner.GetComponentInParent<ThunderPunch>();
        if (thunder != null && thunder.IsActive)
            return false;

        if (!IsBreakableComboStep(attackStep))
            return false;

        if (!HasBreakableWristEquipped())
            return false;

        var wall = other.GetComponentInParent<ROQUE_BreakableWall>();
        var grid = wall == null ? other.GetComponentInParent<ROQUE_BreakableGrid>() : null;
        if (wall == null && grid == null)
            return false;

        int id = wall != null ? wall.GetInstanceID() : grid.GetInstanceID();
        if (!hitBreakableIds.Add(id))
            return true; // already hit this swing — consume trigger, no double stage

        bool canHit = wall != null ? wall.CanHit : grid.CanHit;
        if (!canHit)
            return true;

        if (Time.time < nextBreakableHitAt)
            return true;

        Vector3 contact = other.ClosestPoint(transform.position);
        Vector3 dir = (other.bounds.center - owner.position);
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            dir = owner.forward;
        else
            dir.Normalize();

        if (wall != null)
            wall.Hit(contact, dir);
        else
            grid.Hit(contact, dir);

        if (wall != null)
        {
            BreakableWallFissureHide.NotifyBreakableHit(wall);
            if (wall.Stage >= 3)
                BreakableWallInspectGate.NotifyBreakableOpened(wall);
        }
        else if (grid != null)
        {
            BreakableWallFissureHide.NotifyBreakableHit(grid);
            if (grid.Stage >= 3)
                BreakableWallInspectGate.NotifyBreakableOpened(grid);
        }

        nextBreakableHitAt = Time.time + Mathf.Max(0f, breakableHitCooldown);

        if (logDebug)
            Debug.Log($"[Hitbox] Breakable hit step={attackStep} on {(wall != null ? wall.name : grid.name)}", this);

        PlayBlockOrHitSfx(contact, blocked: false);
        ShakeCameraOnHit();

        Vector3 away = -dir;
        var motor = owner != null ? owner.GetComponentInParent<PlayerMotor>() : null;
        if (motor != null && breakableKnockbackSpeed > 0f && breakableKnockbackDuration > 0f)
            motor.BeginKnockback(away, breakableKnockbackSpeed, breakableKnockbackDuration);

        // Hitbox is disabled by InterruptCombatActions — run feel on an active host.
        var combat = owner != null ? owner.GetComponentInParent<PlayerCombatController>() : null;
        MonoBehaviour feelHost = null;
        if (combat != null && combat.isActiveAndEnabled)
            feelHost = combat;
        else if (motor != null && motor.isActiveAndEnabled)
            feelHost = motor;
        else if (HitStopperManager.Instance != null && HitStopperManager.Instance.isActiveAndEnabled)
            feelHost = HitStopperManager.Instance;

        combat?.InterruptCombatActions();

        // After interrupt (EndRoll unlocks move) — lock for the cooldown window.
        float moveLock = Mathf.Max(0f, breakableHitCooldown);
        if (motor != null && moveLock > 0f)
            motor.LockMovement(true);

        if (feelHost != null)
            feelHost.StartCoroutine(BreakableImpactFeelRoutine(motor, moveLock));

        return true;
    }

    System.Collections.IEnumerator BreakableImpactFeelRoutine(PlayerMotor motor, float moveLockSeconds)
    {
        float delay = Mathf.Max(0f, breakableFreezeDelay);
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        float freeze = Mathf.Max(0f, breakableWorldFreeze);
        if (freeze > 0f && enableHitStop)
        {
            var mgr = HitStopperManager.Instance;
            if (mgr != null)
                mgr.DoHitStop(freeze);
        }

        // Keep movement locked for the remaining cooldown (realtime so hitstop doesn't stretch it).
        float remaining = moveLockSeconds - delay;
        if (remaining > 0f)
            yield return new WaitForSecondsRealtime(remaining);

        if (motor != null)
            motor.LockMovement(false);
    }

    bool IsBreakableComboStep(int step)
    {
        if (breakableComboSteps == null || breakableComboSteps.Length == 0)
            return step == 1 || step == 3;
        for (int i = 0; i < breakableComboSteps.Length; i++)
        {
            if (breakableComboSteps[i] == step)
                return true;
        }
        return false;
    }

    bool HasBreakableWristEquipped()
    {
        if (string.IsNullOrEmpty(breakableWristPartId) || owner == null)
            return false;

        var eq = owner.GetComponentInParent<PlayerEquipment>();
        if (eq == null || !eq.HasWeapon)
            return false;

        for (int i = 0; i < 3; i++)
        {
            var part = eq.GetSlotPart(i);
            if (part == null)
                continue;
            if (string.Equals(part.id, breakableWristPartId, System.StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    void LogAxHit(Collider other)
    {
        if (other == null) return;
        var enemy = other.GetComponentInParent<EnemyHealth>();
        if (enemy == null) return;
        Debug.LogWarning($"[Ax Hitbox] Hit enemy '{enemy.name}' via '{other.name}' (combo step {attackStep}).", this);
    }

    static bool IsDefender(EnemyAI ai)
    {
        return ai != null && ai.canDefend && !ai.UsesMelee && !ai.longRangeAttacker;
    }

    void ShakeCameraOnHit()
    {
        if (!shakeCameraOnHit)
            return;

        if (cameraShake == null)
            cameraShake = FindFirstObjectByType<CameraShakeCinemachine>();

        if (cameraShake != null)
            cameraShake.Shake(hitShakeDuration, hitShakeAmplitude, hitShakeFrequency);
    }

    void SpawnHitVfx(Vector3 enemyPos, Vector3 hitDir)
    {
        if (hitVfxPrefab == null)
            return;

        Vector3 pos = enemyPos;
        if (owner != null)
            pos.y = owner.position.y + 0.55f;

        hitDir.y = 0f;
        Quaternion rot = hitDir.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(hitDir.normalized, Vector3.up)
            : Quaternion.identity;

        GameObject vfx = Instantiate(hitVfxPrefab, pos, rot);
        float scale = Mathf.Max(0.01f, hitVfxScale);
        vfx.transform.localScale = hitVfxPrefab.transform.localScale * scale;
        ApplyHitVfxTint(vfx);
        HitStopVfx.Arm(vfx, hitVfxLifetime);
    }

    void ApplyHitVfxTint(GameObject vfx)
    {
        if (hitVfxTint == Color.white)
            return;

        ParticleSystem[] systems = vfx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            var main = systems[i].main;
            main.startColor = TintMinMaxGradient(main.startColor, hitVfxTint);
        }

        Light[] lights = vfx.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
            lights[i].color *= hitVfxTint;
    }

    static ParticleSystem.MinMaxGradient TintMinMaxGradient(ParticleSystem.MinMaxGradient source, Color tint)
    {
        switch (source.mode)
        {
            case ParticleSystemGradientMode.Color:
                source.color *= tint;
                break;
            case ParticleSystemGradientMode.TwoColors:
                source.colorMin *= tint;
                source.colorMax *= tint;
                break;
            case ParticleSystemGradientMode.Gradient:
                source.gradient = TintGradient(source.gradient, tint);
                break;
            case ParticleSystemGradientMode.TwoGradients:
                source.gradientMin = TintGradient(source.gradientMin, tint);
                source.gradientMax = TintGradient(source.gradientMax, tint);
                break;
        }

        return source;
    }

    static Gradient TintGradient(Gradient source, Color tint)
    {
        if (source == null)
            return source;

        var gradient = new Gradient();
        GradientColorKey[] colors = source.colorKeys;
        for (int i = 0; i < colors.Length; i++)
            colors[i].color *= tint;

        GradientAlphaKey[] alphas = source.alphaKeys;
        for (int i = 0; i < alphas.Length; i++)
            alphas[i].alpha *= tint.a;

        gradient.SetKeys(colors, alphas);
        return gradient;
    }

    void PlayBlockOrHitSfx(Vector3 worldPos, bool blocked)
    {
        if (AudioManager.Instance == null) return;

        AudioClip clip;

        if (blocked && blockSound != null)
        {
            clip = blockSound;
        }
        else
        {
            if (hitSounds == null || hitSounds.Length == 0) return;

            int idx = Mathf.Clamp(attackStep - 1, 0, hitSounds.Length - 1);
            clip = hitSounds[idx];

            if (clip == null) clip = hitSounds[0];
        }

        if (clip == null) return;

        AudioManager.Instance.PlaySFXAt(clip, worldPos, hitVolume);
    }

    void DoHitStop()
    {
        if (!enableHitStop)
            return;

        float dur =
            attackStep == 3 ? hitStopStep3 :
            attackStep == 2 ? hitStopStep2 :
                              hitStopStep1;

        // Use Unity's overloaded == null (not ?. operator) so a destroyed
        // HitStopperManager doesn't throw MissingReferenceException — which
        // would interrupt the damage flow before TakeDamage runs.
        var mgr = HitStopperManager.Instance;
        if (mgr != null) mgr.DoHitStop(dur);
    }

    private void CreateDebugCube()
    {
        debugCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        debugCube.name = "Hitbox_Debug";

        var c = debugCube.GetComponent<Collider>();
        if (c) Destroy(c);

        debugCube.transform.SetParent(transform);
        debugCube.transform.localPosition = Vector3.zero;
        debugCube.transform.localRotation = Quaternion.identity;
        debugCube.transform.localScale = Vector3.one;

        var renderer = debugCube.GetComponent<MeshRenderer>();

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader) shader = Shader.Find("Unlit/Color");

        var mat = new Material(shader);
        mat.color = debugColor;
        renderer.material = mat;

        UpdateDebugCubeActive();
    }

    private void UpdateDebugCubeActive()
    {
        if (!debugCube) return;
        debugCube.SetActive(alwaysShowDebug || gameObject.activeSelf);
    }

    void OnDrawGizmos()
    {
        var col = GetComponent<BoxCollider>();
        if (!col) return;

        Gizmos.color = Color.magenta;

        var old = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(col.center, col.size);
        Gizmos.matrix = old;
    }
}