using UnityEngine;

/// <summary>
/// Toggles "controlled" state on a party member: when controlled, renderer is
/// visible, CharacterController + motor + combat are enabled, and the player
/// can be steered. When NOT controlled, these are disabled — the GameObject
/// still exists (and PlayerHealth is still registered with Party.Members), but
/// it's invisible and doesn't process input or physics.
///
/// Auto-discovers the components on Awake. Drop on each party member's root.
/// PartyRoot calls SetControlled(true/false) on swap.
/// </summary>
[DisallowMultipleComponent]
public class PartyMemberControl : MonoBehaviour
{
    [Tooltip("Initial state. Usually set externally by PartyRoot — this just " +
             "defines what the character looks like in the editor / first frame.")]
    public bool isControlled = true;

    Renderer[] renderers;
    PlayerMotor motor;
    PlayerCombatController combat;
    PlayerJump jump;
    PlayerSwimming swimming;
    PlayerEquipment equipment;
    CharacterController cc;
    UnityEngine.InputSystem.PlayerInput playerInput;
    Animator[] animators;

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
        animators = GetComponentsInChildren<Animator>(includeInactive: true);
        motor = GetComponent<PlayerMotor>();
        combat = GetComponent<PlayerCombatController>();
        jump = GetComponent<PlayerJump>();
        swimming = GetComponent<PlayerSwimming>();
        equipment = GetComponent<PlayerEquipment>();
        cc = GetComponent<CharacterController>();
        playerInput = GetComponent<UnityEngine.InputSystem.PlayerInput>();

        ApplyControl();
    }

    public void SetControlled(bool value)
    {
        if (isControlled == value) return;
        isControlled = value;
        ApplyControl();
    }

    void ApplyControl()
    {
        // CharacterController off when not controlled so the puppet doesn't
        // collide / fall on its own. Re-enabled on the next active swap.
        if (cc != null) cc.enabled = isControlled;

        // Disable input-processing scripts on the puppet.
        if (motor != null)     motor.enabled    = isControlled;
        if (combat != null)    combat.enabled   = isControlled;
        if (jump != null)      jump.enabled     = isControlled;
        if (swimming != null)  swimming.enabled = isControlled;

        // Disable PlayerEquipment too so the dormant member doesn't react to
        // inventory events (auto-equip a pickup, swap its animator controller
        // mid-game, etc.). Only the active member tracks equipment changes.
        if (equipment != null) equipment.enabled = isControlled;

        // Dormant members are snapped onto the active character. If their
        // melee hitbox stays on (Ax ships enabled), it swings from Jyn's spot.
        if (!isControlled && combat != null)
            combat.CancelCombatImmediate();

        // Stop the dormant attack clip so its EnableHitbox events can't
        // turn Ax's volume back on during Jyn's combo.
        if (animators != null)
        {
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null)
                    animators[i].enabled = isControlled;
        }

        if (!isControlled)
            ForceHitboxesOff();

        // Toggle PlayerInput via PlayerInputGate so GamePause / GameplayLock /
        // LoadingScreen ownership is preserved. Disable first so the next
        // enable cycle discards in-flight input (e.g. held interact → jump).
        if (playerInput != null)
        {
            playerInput.enabled = false;
            PlayerInputGate.Refresh(playerInput);
        }

        // Hide all renderers (sprite + shadow + child sprites etc.).
        if (renderers != null)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = isControlled;
        }
    }

    void LateUpdate()
    {
        if (isControlled)
            return;

        ForceHitboxesOff();

        // FeetBodyMirror / other LateUpdates can re-enable child renderers on the
        // dormant puppet (looks like the active character wearing the wrong feet).
        if (renderers != null)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].enabled)
                    renderers[i].enabled = false;
            }
        }

        if (animators != null)
        {
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] != null && animators[i].enabled)
                    animators[i].enabled = false;
            }
        }
    }

    void ForceHitboxesOff()
    {
        var hitboxes = GetComponentsInChildren<MeleeHitbox>(true);
        for (int i = 0; i < hitboxes.Length; i++)
        {
            if (hitboxes[i] == null) continue;
            if (hitboxes[i].gameObject.activeSelf)
                hitboxes[i].gameObject.SetActive(false);
        }
    }
}
