using System.Collections;
using UnityEngine;

/// <summary>
/// Enemy Electrocute / Burn style status. Electrocute holds the Hurt pose,
/// plays CFXR Electrified_STATUS (same defaults as Jyn), and locks movement.
/// </summary>
[DisallowMultipleComponent]
public class EnemyStatusEffects : MonoBehaviour
{
    [System.Serializable]
    public class Profile
    {
        public DamageType type = DamageType.Electrocute;

        [Tooltip("Default stun when the enemy has no EnemyAffinity override (non-robots = 1s).")]
        public float duration = 1f;

        [Tooltip("Normalized time on Hurt to freeze (hurt pose).")]
        [Range(0f, 1f)]
        public float hurtFreezeNormalizedTime = 0.55f;

        [Header("Tint + Flicker")]
        public Color flashColor = new Color(0.25f, 0.55f, 1f, 1f);

        [Range(0f, 1f)]
        public float flashStrength = 1f;

        public float flickerInterval = 0.05f;

        [Header("VFX (same idea as Jyn)")]
        public GameObject vfxPrefab;
        public Vector3 vfxWorldOffset = new Vector3(0f, 1.1f, 0f);

        [Min(0.01f)]
        public float vfxWorldScale = 0.55f;
    }

    [Header("Profiles")]
    public Profile electrocute = new Profile
    {
        type = DamageType.Electrocute,
        duration = 1f,
        hurtFreezeNormalizedTime = 0.55f,
        flashColor = new Color(0.25f, 0.55f, 1f, 1f),
        flashStrength = 1f,
        flickerInterval = 0.05f,
        vfxWorldOffset = new Vector3(0f, 1.1f, 0f),
        vfxWorldScale = 0.55f
    };

    [Header("Refs (auto)")]
    public Animator animator;
    public EnemyMotor motor;
    public EnemyCombatController combat;
    public EnemyRangedCombatController ranged;
    public EnemyVisuals visuals;
    public SpriteRenderer bodyRenderer;

    static readonly int HurtTrigger = Animator.StringToHash("Hurt");
    static readonly int HitXHash = Animator.StringToHash("HitX");
    static readonly int HitYHash = Animator.StringToHash("HitY");

    Profile activeProfile;
    GameObject activeVfx;
    Vector3 activeVfxOffset;
    float activeVfxScale = 1f;
    Quaternion activeVfxRotation = Quaternion.identity;
    Coroutine routine;
    float savedAnimatorSpeed = 1f;
    bool animatorFrozen;

    public bool IsActive => routine != null;

    void Awake()
    {
        ResolveRefs();
        EnsureDefaults();
    }

    void ResolveRefs()
    {
        if (!motor) motor = GetComponent<EnemyMotor>();
        if (!combat) combat = GetComponent<EnemyCombatController>();
        if (!ranged) ranged = GetComponent<EnemyRangedCombatController>();
        if (!visuals) visuals = GetComponent<EnemyVisuals>();
        if (!animator) animator = GetComponentInChildren<Animator>();
        if (!bodyRenderer) bodyRenderer = GetComponentInChildren<SpriteRenderer>();
    }

    public void EnsureDefaults()
    {
        if (electrocute == null)
            electrocute = new Profile();
        if (electrocute.duration <= 0f)
            electrocute.duration = 1f;
        if (electrocute.flickerInterval <= 0f)
            electrocute.flickerInterval = 0.05f;

        if (electrocute.vfxPrefab == null)
        {
            var catalog = PlayerStatusCatalog.Get();
            if (catalog != null && catalog.electrocuteVfx != null)
                electrocute.vfxPrefab = catalog.electrocuteVfx;
            else
                electrocute.vfxPrefab = Resources.Load<GameObject>("CFXR Electrified_STATUS");
        }
    }

    /// <summary>
    /// Call after the normal Hurt reaction has been triggered.
    /// </summary>
    public void Apply(DamageType type, Vector3 hitDir)
    {
        if (type != DamageType.Electrocute)
            return;

        ResolveRefs();
        EnsureDefaults();

        Profile profile = electrocute;
        float hold = profile.duration;
        var affinity = GetComponent<EnemyAffinity>();
        if (affinity != null)
            hold = affinity.ResolveStunDuration(type, hold);

        if (routine != null)
            StopCoroutine(routine);

        ClearVfxOnly();
        UnfreezeAnimator();

        activeProfile = profile;
        SpawnVfx(profile);
        routine = StartCoroutine(ElectrocuteRoutine(hold, hitDir, profile));
    }

    IEnumerator ElectrocuteRoutine(float hold, Vector3 hitDir, Profile profile)
    {
        // Let Hurt blend tree start from OnTakeDamage.
        yield return null;
        yield return null;

        FreezeHurtPose(hitDir, profile.hurtFreezeNormalizedTime);

        if (motor != null)
            motor.AddMovementLock(hold);

        combat?.ExtendHitStun(hold);
        ranged?.ExtendHitStun(hold);

        float interval = Mathf.Max(0.02f, profile.flickerInterval);
        float t = 0f;
        bool flashOn = true;
        float nextFlicker = 0f;

        while (t < hold)
        {
            t += EnemyClock.deltaTime;

            if (t >= nextFlicker)
            {
                nextFlicker = t + interval;
                flashOn = !flashOn;
                if (visuals != null)
                {
                    if (flashOn)
                        visuals.SetFlashColor(profile.flashColor * profile.flashStrength);
                    else
                        visuals.SetFlashColor(Color.black);
                }
            }

            yield return null;
        }

        routine = null;
        ClearImmediate();
    }

    void FreezeHurtPose(Vector3 hitDir, float normalizedTime)
    {
        if (animator == null || !animator.isActiveAndEnabled)
            return;

        hitDir.y = 0f;
        Vector3 sourceDir = hitDir.sqrMagnitude > 0.0001f ? -hitDir.normalized : Vector3.forward;

        animator.SetFloat(HitXHash, sourceDir.x);
        animator.SetFloat(HitYHash, sourceDir.z);
        animator.ResetTrigger(HurtTrigger);
        animator.SetTrigger(HurtTrigger);
        animator.Play("Hurt", 0, Mathf.Clamp01(normalizedTime));
        animator.Update(0f);

        savedAnimatorSpeed = animator.speed;
        if (savedAnimatorSpeed <= 0.01f)
            savedAnimatorSpeed = 1f;
        animator.speed = 0f;
        animatorFrozen = true;
    }

    void UnfreezeAnimator()
    {
        if (!animatorFrozen || animator == null)
            return;

        animator.speed = savedAnimatorSpeed > 0.01f ? savedAnimatorSpeed : 1f;
        animatorFrozen = false;
    }

    void LateUpdate()
    {
        if (activeVfx == null)
            return;

        activeVfx.transform.SetPositionAndRotation(
            transform.position + activeVfxOffset,
            activeVfxRotation);
        activeVfx.transform.localScale = Vector3.one * activeVfxScale;
    }

    void SpawnVfx(Profile profile)
    {
        if (profile.vfxPrefab == null)
            return;

        activeVfxOffset = profile.vfxWorldOffset;
        activeVfxScale = Mathf.Max(0.01f, profile.vfxWorldScale);
        activeVfxRotation = profile.vfxPrefab.transform.rotation;

        activeVfx = Instantiate(
            profile.vfxPrefab,
            transform.position + activeVfxOffset,
            activeVfxRotation);
        activeVfx.name = $"EnemyStatusVfx_{profile.type}";
        activeVfx.transform.localScale = Vector3.one * activeVfxScale;

        int sortLayer = bodyRenderer != null ? bodyRenderer.sortingLayerID : 0;
        int sortOrder = bodyRenderer != null ? bodyRenderer.sortingOrder + 25 : 200;

        var systems = activeVfx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            var renderer = systems[i].GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.sortingLayerID = sortLayer;
                renderer.sortingOrder = sortOrder;
            }

            systems[i].Clear(true);
            systems[i].Play(true);
        }
    }

    void ClearVfxOnly()
    {
        if (activeVfx != null)
        {
            Destroy(activeVfx);
            activeVfx = null;
        }
    }

    public void ClearImmediate()
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        ClearVfxOnly();
        UnfreezeAnimator();

        if (visuals != null)
            visuals.SetFlashColor(Color.black);

        activeProfile = null;
    }

    void OnDisable()
    {
        ClearImmediate();
    }
}
