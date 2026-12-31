using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Electrocute / SteamBurn status. Plays Stun / StunCombat (Jyn-Stun-*), runs a
/// customizable tint + flicker for the full stun clip, and keeps the player
/// locked (no move / no damage) until it ends.
/// </summary>
[DisallowMultipleComponent]
public class PlayerStatusEffects : MonoBehaviour
{
    [System.Serializable]
    public class Profile
    {
        public DamageType type = DamageType.Electrocute;

        [Tooltip("Brief wait after Hit before starting Stun (usually near 0).")]
        public float hurtLeadIn = 0.05f;

        [Tooltip("Minimum Stun hold. Actual hold is max(this, Stun clip length).")]
        public float duration = 0.85f;

        [Header("Tint + Flicker (status-only)")]
        [Tooltip("Flash / paint color while stunned. Electrocute = blue, SteamBurn = red.")]
        public Color flashColor = new Color(0.25f, 0.55f, 1f, 1f);

        [Range(0f, 1f)]
        public float flashStrength = 1f;

        [Tooltip("How fast the sprite blinks during stun.")]
        public float flickerInterval = 0.05f;

        [Tooltip("VFX on the player. Swap freely in the Inspector.")]
        public GameObject vfxPrefab;

        [Header("VFX Transform (edit these)")]
        [Tooltip("World-space offset from the player root.")]
        public Vector3 vfxWorldOffset = new Vector3(0f, 1.1f, 0f);

        [Tooltip("Uniform world scale of the VFX.")]
        [Min(0.01f)]
        public float vfxWorldScale = 0.55f;
    }

    [Header("Profiles — tint / VFX live here")]
    public Profile electrocute = new Profile
    {
        type = DamageType.Electrocute,
        hurtLeadIn = 0.05f,
        duration = 0.85f,
        flashColor = new Color(0.25f, 0.55f, 1f, 1f),
        flashStrength = 1f
    };

    [FormerlySerializedAs("burn")]
    public Profile steamBurn = new Profile
    {
        type = DamageType.SteamBurn,
        hurtLeadIn = 0.05f,
        duration = 0.85f,
        flashColor = new Color(1f, 0.12f, 0.08f, 1f),
        flashStrength = 1f
    };

    [Header("Refs (auto)")]
    public Animator animator;
    public SpriteRenderer bodyRenderer;
    public PlayerMotor motor;
    public PlayerHealth health;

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
        if (electrocute == null)
            electrocute = new Profile { type = DamageType.Electrocute };
        if (steamBurn == null)
            steamBurn = new Profile { type = DamageType.SteamBurn };

        if (electrocute.duration <= 0f) electrocute.duration = 0.85f;
        if (steamBurn.duration <= 0f) steamBurn.duration = 0.85f;
        if (electrocute.flickerInterval <= 0f) electrocute.flickerInterval = 0.05f;
        if (steamBurn.flickerInterval <= 0f) steamBurn.flickerInterval = 0.05f;
        steamBurn.type = DamageType.SteamBurn;

        var catalog = PlayerStatusCatalog.Get();
        if (catalog == null)
            return;

        if (electrocute.vfxPrefab == null && catalog.electrocuteVfx != null)
            electrocute.vfxPrefab = catalog.electrocuteVfx;
        if (steamBurn.vfxPrefab == null && catalog.steamBurnVfx != null)
            steamBurn.vfxPrefab = catalog.steamBurnVfx;
    }

    void ResolveRefs()
    {
        if (motor == null)
            motor = GetComponent<PlayerMotor>();
        if (health == null)
            health = GetComponent<PlayerHealth>();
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
    /// Call after Hit is triggered. Returns estimated lock time (lead + stun min).
    /// Actual lock / visuals are extended to the full Stun clip inside the coroutine.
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
        float lead = Mathf.Max(0f, profile.hurtLeadIn);
        float stun = Mathf.Max(0.05f, profile.duration);

        if (motor != null)
        {
            motor.LockFacing(faceAttacker);
            motor.LockMovement(true);
        }

        if (health != null)
            health.BeginStatusLock(lead + stun);

        SpawnVfx(profile);
        routine = StartCoroutine(HurtThenStunRoutine(lead, stun, profile));
        return lead + stun;
    }

    Profile GetProfile(DamageType type)
    {
        switch (type)
        {
            case DamageType.Electrocute: return electrocute;
            case DamageType.SteamBurn: return steamBurn;
            default: return null;
        }
    }

    IEnumerator HurtThenStunRoutine(float lead, float stunMin, Profile profile)
    {
        float t = 0f;
        while (t < lead)
        {
            t += Time.deltaTime;
            yield return null;
        }

        EnterStunAnimator();
        yield return null;

        float hold = stunMin;
        if (animator != null && animator.enabled)
        {
            var info = animator.GetCurrentAnimatorStateInfo(0);
            if (IsStunState(info) && info.length > 0.01f)
                hold = Mathf.Max(hold, info.length);
        }

        if (health != null)
        {
            health.BeginStatusLock(hold);
            // Status owns tint + flicker for the full stun (not Hurt's short red flash).
            health.PlayDamageVisuals(
                profile.flashColor,
                profile.flashStrength,
                hold,
                profile.flickerInterval);
        }

        t = 0f;
        while (t < hold)
        {
            t += Time.deltaTime;
            if (motor != null)
                motor.LockMovement(true);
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
                "[PlayerStatusEffects] No Animator on SpriteBody.",
                this);
            return;
        }

        animator.enabled = true;
        animator.speed = 1f;

        animator.SetFloat(HitXHash, stunFacing.x);
        animator.SetFloat(HitYHash, stunFacing.y);
        animator.SetBool(IsStunnedHash, true);
        animator.ResetTrigger(HitHash);
        animator.ResetTrigger(StunHash);
        animator.SetTrigger(StunHash);

        bool inCombat = animator.GetBool(InCombatHash);
        animator.Play(inCombat ? "StunCombat" : "Stun", 0, 0f);

        stunActive = true;
    }

    static bool IsStunState(AnimatorStateInfo info)
    {
        return info.IsName("Stun") || info.IsName("StunCombat");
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
        VfxSeeThrough.Apply(activeVfx);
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
