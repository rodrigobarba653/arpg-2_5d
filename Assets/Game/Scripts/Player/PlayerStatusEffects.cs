using System.Collections;
using UnityEngine;

/// <summary>
/// Reusable Electrocute / Burn. After normal Hit/Hurt plays, freezes on the
/// Hurt animator pose via Stun / StunCombat states (copied from Hurt).
///
/// VFX size/position: Electrocute/Burn → Vfx World Offset / Vfx World Scale.
/// </summary>
[DisallowMultipleComponent]
public class PlayerStatusEffects : MonoBehaviour
{
    [System.Serializable]
    public class Profile
    {
        public DamageType type = DamageType.Electrocute;

        [Tooltip("Max seconds to wait for Hit/Hurt before forcing Stun.")]
        public float hurtLeadIn = 0.35f;

        [Tooltip("How long Stun holds (no movement).")]
        public float duration = 0.45f;

        [Tooltip("VFX on the player. Swap freely in the Inspector.")]
        public GameObject vfxPrefab;

        [Header("VFX Transform (edit these)")]
        [Tooltip("World-space offset from the player root.")]
        public Vector3 vfxWorldOffset = new Vector3(0f, 1.1f, 0f);

        [Tooltip("Uniform world scale of the VFX.")]
        [Min(0.01f)]
        public float vfxWorldScale = 0.55f;
    }

    [Header("Profiles — VFX size/position live here")]
    public Profile electrocute = new Profile
    {
        type = DamageType.Electrocute,
        hurtLeadIn = 0.35f,
        duration = 0.45f
    };

    public Profile burn = new Profile
    {
        type = DamageType.Burn,
        hurtLeadIn = 0.35f,
        duration = 0.45f
    };

    [Header("Refs (auto)")]
    public Animator animator;
    public SpriteRenderer bodyRenderer;
    public PlayerMotor motor;

    static readonly int HitHash = Animator.StringToHash("Hit");
    static readonly int HitXHash = Animator.StringToHash("HitX");
    static readonly int HitYHash = Animator.StringToHash("HitY");
    static readonly int StunHash = Animator.StringToHash("Stun");
    static readonly int IsStunnedHash = Animator.StringToHash("IsStunned");
    static readonly int InCombatHash = Animator.StringToHash("InCombat");

    Profile activeProfile;
    GameObject activeVfx;
    Vector3 activeVfxOffset;
    float activeVfxScale = 1f;
    Quaternion activeVfxRotation = Quaternion.identity;
    Coroutine routine;
    Vector2 stunFacing;
    bool stunActive;

    public bool IsActive => routine != null || stunActive;

    void Awake()
    {
        ResolveRefs();
        EnsureDefaults();
    }

    public void EnsureDefaults()
    {
        var catalog = PlayerStatusCatalog.Get();
        if (catalog == null)
            return;

        if (electrocute == null)
            electrocute = new Profile { type = DamageType.Electrocute };
        if (burn == null)
            burn = new Profile { type = DamageType.Burn };

        if (electrocute.vfxPrefab == null && catalog.electrocuteVfx != null)
            electrocute.vfxPrefab = catalog.electrocuteVfx;
        if (burn.vfxPrefab == null && catalog.burnVfx != null)
            burn.vfxPrefab = catalog.burnVfx;

        if (electrocute.hurtLeadIn <= 0f) electrocute.hurtLeadIn = 0.35f;
        if (electrocute.duration <= 0f) electrocute.duration = 0.45f;
        if (burn.hurtLeadIn <= 0f) burn.hurtLeadIn = 0.35f;
        if (burn.duration <= 0f) burn.duration = 0.45f;
    }

    void ResolveRefs()
    {
        if (motor == null)
            motor = GetComponent<PlayerMotor>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        if (bodyRenderer == null && animator != null)
            bodyRenderer = animator.GetComponent<SpriteRenderer>();
        if (bodyRenderer == null)
        {
            Transform body = transform.Find("SpriteBody");
            if (body != null)
                bodyRenderer = body.GetComponent<SpriteRenderer>();
        }
    }

    /// <summary>
    /// Call after Hit is triggered. Returns total lock time (hurt + stun).
    /// </summary>
    public float Apply(DamageType type, Vector2 faceAttacker)
    {
        if (type == DamageType.Normal)
            return 0f;

        ResolveRefs();
        EnsureDefaults();
        ClearImmediate();

        Profile profile = GetProfile(type);
        if (profile == null)
            return 0f;

        activeProfile = profile;
        stunFacing = faceAttacker;
        float lead = Mathf.Max(0.05f, profile.hurtLeadIn);
        float stun = Mathf.Max(0.05f, profile.duration);

        if (motor != null)
        {
            motor.LockFacing(faceAttacker);
            motor.LockMovement(true);
        }

        SpawnVfx(profile);
        routine = StartCoroutine(HurtThenStunRoutine(lead, stun));
        return lead + stun;
    }

    Profile GetProfile(DamageType type)
    {
        switch (type)
        {
            case DamageType.Electrocute: return electrocute;
            case DamageType.Burn: return burn;
            default: return null;
        }
    }

    IEnumerator HurtThenStunRoutine(float lead, float stun)
    {
        // 1) Let Hurt play; snap to Stun the frame Hurt ends (no Idle gap).
        float t = 0f;
        bool enteredHurt = false;

        while (t < lead)
        {
            t += Time.deltaTime;

            if (animator != null && animator.enabled)
            {
                bool inHurt = IsHurtState(animator.GetCurrentAnimatorStateInfo(0));
                if (animator.IsInTransition(0)
                    && IsHurtState(animator.GetNextAnimatorStateInfo(0)))
                    inHurt = true;

                if (inHurt)
                    enteredHurt = true;
                else if (enteredHurt)
                    break;
            }

            yield return null;
        }

        EnterStunAnimator();

        t = 0f;
        while (t < stun)
        {
            t += Time.deltaTime;
            yield return null;
        }

        routine = null;
        ClearImmediate();
    }

    void EnterStunAnimator()
    {
        if (animator == null)
        {
            Debug.LogWarning(
                "[PlayerStatusEffects] No Animator. Run Tools → TOM → Player → Wire Stun States (Copy Hurt).",
                this);
            return;
        }

        // Keep animator ON — Stun state reuses Hurt blend tree at speed 0.
        animator.enabled = true;
        animator.speed = 1f;

        animator.SetFloat(HitXHash, stunFacing.x);
        animator.SetFloat(HitYHash, stunFacing.y);
        animator.SetBool(IsStunnedHash, true);
        animator.ResetTrigger(HitHash);
        animator.ResetTrigger(StunHash);
        animator.SetTrigger(StunHash);

        // Hard snap in case the trigger races a transition.
        bool inCombat = animator.GetBool(InCombatHash);
        animator.Play(inCombat ? "StunCombat" : "Stun", 0, 0f);

        stunActive = true;
    }

    static bool IsHurtState(AnimatorStateInfo info)
    {
        return info.IsName("Hurt")
            || info.IsName("HurtCombat")
            || info.IsName("HurtBlend Tree");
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
        activeVfx.name = $"StatusVfx_{profile.type}";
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

    public void ClearImmediate()
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        if (activeVfx != null)
        {
            Destroy(activeVfx);
            activeVfx = null;
        }

        if (stunActive && animator != null)
        {
            animator.SetBool(IsStunnedHash, false);
            animator.ResetTrigger(StunHash);
            animator.speed = 1f;
            animator.enabled = true;
        }

        stunActive = false;
        activeProfile = null;
    }

    void OnDisable()
    {
        ClearImmediate();
    }
}
