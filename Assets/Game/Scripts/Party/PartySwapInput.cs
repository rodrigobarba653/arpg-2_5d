using System.Collections.Generic;
using Mathra.Visibility;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Changing the controlled character. Holding the swap button (L1 / Q) slows the game down and
/// opens the selector; left and right move through the party. Letting go, or running out of
/// time, keeps the highlighted character: the old sprite dissolves, the new one forms, and the
/// game goes back to normal speed.
///
/// All of it is paid with one charge. It drains while the selector is open, a change empties it,
/// closing without a change costs at least <see cref="unusedCost"/>, and it has to be full again
/// before the next use.
///
/// The UI (<see cref="PartySelectorHud"/>, <see cref="PartySwapMeter"/>) only reads this.
/// </summary>
public class PartySwapInput : MonoBehaviour
{
    enum State { Idle, Selecting, Dissolving, Forming }

    const GameplayLockChannels HeldChannels =
        GameplayLockChannels.PlayerInput | GameplayLockChannels.Interact | GameplayLockChannels.Magic;

    public static PartySwapInput Instance { get; private set; }

    [Header("Input")]
    [Tooltip("Held to open the selector (L1 / Q).")]
    public InputActionReference swapAction;

    [Header("Selector")]
    [Tooltip("Game speed while choosing.")]
    [Range(0.02f, 1f)] public float slowMotionScale = 0.12f;

    [Tooltip("Real seconds a full charge lasts with the selector open.")]
    [Min(0.1f)] public float selectSeconds = 2f;

    [Tooltip("Seconds of play to refill the whole charge.")]
    [Min(0.1f)] public float refillSeconds = 2.5f;

    [Tooltip("Least part of the charge spent by closing the selector without a change.")]
    [Range(0f, 1f)] public float unusedCost = 0.25f;

    [Header("Change")]
    [Tooltip("Real seconds the old sprite takes to dissolve, and the new one to form.")]
    [Min(0.01f)] public float dissolveSeconds = 0.35f;
    [ColorUsage(false, true)] public Color dissolveColor = new Color(0.4f, 0.9f, 0.87f, 1f);

    [Header("State Restrictions")]
    [Tooltip("Only allow swap when grounded (no jumping / falling).")]
    public bool requireGrounded = true;

    [Tooltip("Seconds the active player must have been continuously grounded " +
             "before a swap is allowed. Prevents swapping the instant a fall " +
             "ends — which can leave the new active stuck in a fall animation.")]
    [Range(0f, 1f)]
    public float minGroundedDuration = 0.15f;

    [Tooltip("Block swap while rolling.")]
    public bool blockWhileRolling = true;

    [Tooltip("Block swap while attacking.")]
    public bool blockWhileAttacking = true;

    [Tooltip("Block swap while taking damage / knockback.")]
    public bool blockWhileTakingDamage = true;

    [Tooltip("Extra grace period after the player took damage during which swap " +
             "is blocked, in seconds. Prevents input-timing races where the swap " +
             "input arrives on the same frame as the hit and slips through before " +
             "isTakingDamage is set. Also swallows reflex L2 presses caused by " +
             "the shock of a hit or DualSense trigger jitter from rumble.")]
    [Range(0f, 2f)]
    public float postDamageGracePeriod = 0.5f;

    [Tooltip("Block swap while swimming.")]
    public bool blockWhileSwimming = true;

    [Tooltip("Block swap while climbing a ladder.")]
    public bool blockWhileClimbing = true;

    [Header("Audio (optional)")]
    [Tooltip("Played when the selector opens.")]
    public AudioClip openSound;

    [Tooltip("Played when another character is highlighted.")]
    public AudioClip moveSound;

    [Tooltip("Played when the change is made.")]
    public AudioClip swapSound;

    [Tooltip("Played when the charge is not full yet.")]
    public AudioClip cooldownDeniedSound;

    [Range(0f, 1f)] public float volume = 1f;

    static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");
    static readonly int DissolveColorId = Shader.PropertyToID("_DissolveColor");

    // Own copy of swapAction. The first party member's PlayerInput uses the same asset and
    // switches off every action in it when that member goes dormant, which would leave the
    // swap dead after the first change of character.
    InputAction hold;
    InputAction left;
    InputAction right;

    readonly List<PlayerHealth> candidates = new List<PlayerHealth>();
    readonly List<SpriteRenderer> dissolving = new List<SpriteRenderer>();
    readonly List<AXVisibility> silhouettes = new List<AXVisibility>();
    MaterialPropertyBlock block;

    State state;
    bool wantsToOpen;
    float progress;
    float normalFixedDeltaTime;
    float groundedSince = -1f;

    /// <summary>0 to 1. The selector opens only at 1.</summary>
    public float Charge { get; private set; } = 1f;

    /// <summary>Unscaled time of the last press refused because the charge was not full.</summary>
    public float DeniedTime { get; private set; } = float.NegativeInfinity;

    public bool IsSelecting => state == State.Selecting;

    /// <summary>Characters in the selector, in party order.</summary>
    public IReadOnlyList<PlayerHealth> Candidates => candidates;

    public int SelectedIndex { get; private set; }

    void Awake()
    {
        normalFixedDeltaTime = Time.fixedDeltaTime;
        block = new MaterialPropertyBlock();

        if (swapAction != null && swapAction.action != null)
            hold = swapAction.action.Clone();
        else
            Debug.LogWarning("[PartySwapInput] No swapAction assigned.", this);

        left = Direction("SelectLeft", "<Gamepad>/dpad/left", "<Gamepad>/leftStick/left",
            "<Keyboard>/leftArrow", "<Keyboard>/a");
        right = Direction("SelectRight", "<Gamepad>/dpad/right", "<Gamepad>/leftStick/right",
            "<Keyboard>/rightArrow", "<Keyboard>/d");
    }

    static InputAction Direction(string name, params string[] bindings)
    {
        var action = new InputAction(name, InputActionType.Button);
        for (int i = 0; i < bindings.Length; i++)
            action.AddBinding(bindings[i]);
        return action;
    }

    void OnEnable()
    {
        // A duplicate PartyRoot is destroyed right after waking up: it must not take the place.
        if (Instance == null)
            Instance = this;
        hold?.Enable();
        left.Enable();
        right.Enable();
    }

    void OnDisable()
    {
        hold?.Disable();
        left.Disable();
        right.Disable();
        End();
        if (Instance == this)
            Instance = null;
    }

    void OnDestroy()
    {
        hold?.Dispose();
        left.Dispose();
        right.Dispose();
    }

    void Update()
    {
        TrackGrounded();

        if (GamePause.IsPaused)
        {
            wantsToOpen = false;
            if (state == State.Selecting)
                CloseUnused();
            return;
        }

        switch (state)
        {
            case State.Idle:
                Charge = Mathf.MoveTowards(Charge, 1f, Time.deltaTime / refillSeconds);
                UpdateOpening();
                break;
            case State.Selecting:
                UpdateSelecting();
                break;
            default:
                UpdateChange();
                break;
        }

        if (state != State.Idle)
            SetTimeScale(slowMotionScale);
    }

    // ---------- SELECTOR ----------

    void UpdateOpening()
    {
        if (hold == null)
            return;

        if (hold.WasPressedThisFrame())
        {
            wantsToOpen = Charge >= 1f;
            if (!wantsToOpen && Party.MemberCount > 1)
            {
                DeniedTime = Time.unscaledTime;
                Play(cooldownDeniedSound);
            }
        }

        if (!hold.IsPressed())
            wantsToOpen = false;

        // Pressed a moment too early (landing, end of an attack): opens as soon as it can.
        if (wantsToOpen && CanOpen())
            Open();
    }

    bool CanOpen()
    {
        if (MenuManager.Instance != null && MenuManager.Instance.IsOpen)
            return false;
        if (GameplayLock.IsLocked(GameplayLockChannels.PartySwap | GameplayLockChannels.PlayerInput))
            return false;
        if (GetStateBlockReason() != null)
            return false;

        CollectCandidates();
        return candidates.Count > 1 && SelectedIndex >= 0;
    }

    void CollectCandidates()
    {
        candidates.Clear();
        var members = Party.Members;
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] != null && members[i].currentHealth > 0)
                candidates.Add(members[i]);
        }
        SelectedIndex = candidates.IndexOf(Party.Active);
    }

    void Open()
    {
        wantsToOpen = false;
        state = State.Selecting;
        GameplayLock.Acquire(this, HeldChannels);
        Play(openSound);
    }

    void UpdateSelecting()
    {
        PlayerHealth active = Party.Active;
        bool interrupted = active == null || active.currentHealth <= 0 || active.isTakingDamage
            || GameplayLock.IsLocked(GameplayLockChannels.PartySwap)
            || (MenuManager.Instance != null && MenuManager.Instance.IsOpen);
        if (interrupted)
        {
            CloseUnused();
            return;
        }

        Charge = Mathf.Max(0f, Charge - Time.unscaledDeltaTime / selectSeconds);

        int step = (right.WasPressedThisFrame() ? 1 : 0) - (left.WasPressedThisFrame() ? 1 : 0);
        if (step != 0)
        {
            SelectedIndex = (SelectedIndex + step + candidates.Count) % candidates.Count;
            Play(moveSound);
        }

        if (hold.IsPressed() && Charge > 0f)
            return;

        PlayerHealth chosen = candidates[SelectedIndex];
        if (chosen == null || chosen == active)
            CloseUnused();
        else
            BeginChange(active);
    }

    void CloseUnused()
    {
        Charge = Mathf.Min(Charge, 1f - unusedCost);
        End();
    }

    // ---------- CHANGE ----------

    void BeginChange(PlayerHealth from)
    {
        Charge = 0f;
        progress = 0f;
        state = State.Dissolving;
        CollectSprites(from);
        Play(swapSound);
    }

    void UpdateChange()
    {
        progress += Time.unscaledDeltaTime / dissolveSeconds;

        if (state == State.Dissolving)
        {
            PlayerHealth active = Party.Active;
            PlayerHealth chosen = candidates[SelectedIndex];
            if (active == null || active.currentHealth <= 0 || chosen == null)
            {
                End();
                return;
            }

            SetDissolve(Mathf.Clamp01(progress));
            if (progress < 1f)
                return;

            // The old sprite is gone. Leave it whole for the next time it is shown.
            ReleaseSprites();
            CollectSprites(chosen);
            SetDissolve(1f);
            Party.SetActive(chosen);
            state = State.Forming;
            progress = 0f;
            return;
        }

        SetDissolve(1f - Mathf.Clamp01(progress));
        if (progress >= 1f)
            End();
    }

    void CollectSprites(PlayerHealth member)
    {
        member.GetComponentsInChildren(true, dissolving);

        // The silhouette seen through walls draws the whole sprite, dissolved or not. Its
        // component can be on another party member: what counts is the sprite it draws.
        for (int i = 0; i < Party.Members.Count; i++)
        {
            foreach (var silhouette in Party.Members[i].GetComponentsInChildren<AXVisibility>(true))
            {
                if (!silhouette.enabled || !dissolving.Contains(silhouette.ax))
                    continue;
                silhouette.enabled = false;
                silhouettes.Add(silhouette);
            }
        }
    }

    void ReleaseSprites()
    {
        SetDissolve(0f);
        dissolving.Clear();

        for (int i = 0; i < silhouettes.Count; i++)
        {
            if (silhouettes[i] != null)
                silhouettes[i].enabled = true;
        }
        silhouettes.Clear();
    }

    void SetDissolve(float amount)
    {
        for (int i = 0; i < dissolving.Count; i++)
        {
            if (dissolving[i] == null)
                continue;

            dissolving[i].GetPropertyBlock(block);
            block.SetFloat(DissolveAmountId, amount);
            block.SetColor(DissolveColorId, dissolveColor);
            dissolving[i].SetPropertyBlock(block);
        }
    }

    /// <summary>Back to normal play from any state.</summary>
    void End()
    {
        if (state == State.Idle)
            return;

        state = State.Idle;
        ReleaseSprites();
        SetTimeScale(1f);
        GameplayLock.Release(this);
    }

    // ---------- SHARED ----------

    void SetTimeScale(float scale)
    {
        // While paused the time scale belongs to GamePause, which puts it back to 1.
        if (!GamePause.IsPaused)
            Time.timeScale = scale;
        Time.fixedDeltaTime = normalFixedDeltaTime * scale;
    }

    void Play(AudioClip clip)
    {
        if (clip != null)
            AudioManager.Play2DOrFallback(clip, volume);
    }

    /// <summary>How long the active player has been on the ground without a break.</summary>
    void TrackGrounded()
    {
        var active = Party.Active;
        var jump = active != null ? active.GetComponent<PlayerJump>() : null;
        if (jump == null || !jump.IsGrounded)
            groundedSince = -1f;
        else if (groundedSince < 0f)
            groundedSince = Time.unscaledTime;
    }

    /// <summary>
    /// Check the active player's components and return a non-null reason if
    /// they are in a state that should block the swap (jumping, rolling,
    /// attacking, taking damage, swimming). Returns null if the swap is allowed.
    /// </summary>
    string GetStateBlockReason()
    {
        var active = Party.Active;
        if (active == null) return null;

        if (requireGrounded)
        {
            var jump = active.GetComponent<PlayerJump>();
            var cc   = active.GetComponent<CharacterController>();

            // Use the CharacterController's LIVE grounded state — the most
            // reliable signal. PlayerJump's cached value is a fallback for
            // when there's no CC.
            bool ccSaysGrounded   = cc != null && cc.enabled && cc.isGrounded;
            bool jumpSaysGrounded = jump != null && jump.IsGrounded;

            // If CC exists, trust it. Otherwise fall back to PlayerJump cache.
            bool grounded = cc != null ? ccSaysGrounded : jumpSaysGrounded;

            if (!grounded)
            {
                if (!ccSaysGrounded) return "in the air (CC not grounded)";
                return "in the air (jumping / falling)";
            }

            // Also require grounded for a minimum continuous duration so the
            // player doesn't swap on the same frame they land.
            if (minGroundedDuration > 0f)
            {
                if (groundedSince < 0f) return "just landed";
                float elapsed = Time.unscaledTime - groundedSince;
                if (elapsed < minGroundedDuration)
                    return $"just landed ({elapsed:0.00}/{minGroundedDuration:0.00}s)";
            }
        }

        if (blockWhileRolling)
        {
            var motor = active.GetComponent<PlayerMotor>();
            if (motor != null && motor.rollActive) return "rolling";
        }

        if (blockWhileAttacking)
        {
            var combat = active.GetComponent<PlayerCombatController>();
            if (combat != null && combat.IsAttacking()) return "attacking";
        }

        if (blockWhileTakingDamage)
        {
            var health = active.GetComponent<PlayerHealth>();
            if (health != null && health.isTakingDamage) return "taking damage";

            // Party-wide last-damage timestamp — set at the very top of
            // PlayerHealth.TakeDamage, before isTakingDamage flips. This
            // reliably blocks reflex L2 presses (or DualSense trigger jitter
            // from rumble) that fire on/around the same frame as the hit.
            if (postDamageGracePeriod > 0f)
            {
                float elapsed = Time.time - Party.LastActiveDamageTime;
                if (elapsed >= 0f && elapsed < postDamageGracePeriod)
                    return $"post-damage grace ({elapsed:0.00}/{postDamageGracePeriod:0.00}s)";
            }
        }

        if (blockWhileSwimming)
        {
            var swim = active.GetComponent<PlayerSwimming>();
            if (swim != null && swim.IsSwimming()) return "swimming";
        }

        if (blockWhileClimbing)
        {
            var climbing = active.GetComponent<PlayerClimbing>();
            if (climbing != null && climbing.IsClimbing()) return "climbing";
        }

        return null;
    }
}
