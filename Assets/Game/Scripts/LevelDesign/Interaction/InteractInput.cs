using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Shared "interact" input used by switches, doors, pickups, EventRunners, etc.
///
/// If a script provides its own InputActionReference (assigned in inspector),
/// that one is used. Otherwise the static fallback action is enabled with:
///   Keyboard: Enter, K  (K matches PlayerControls face-row: West=J, North=K, East=L)
///   Gamepad : ButtonNorth (Triangle on PlayStation, Y on Xbox)
///
/// When <see cref="GameplayLock"/> holds the Interact channel, or the game is paused
/// (menu, notices), presses are ignored.
/// </summary>
public static class InteractInput
{
    static InputAction _default;

    public static InputAction GetOrCreateDefault()
    {
        if (_default == null)
        {
            _default = new InputAction("Interact", InputActionType.Button);
            _default.AddBinding("<Keyboard>/enter");
            // Face-button North keyboard twin in PlayerControls (was Spell; Spell moved to R1/R).
            _default.AddBinding("<Keyboard>/k");
            _default.AddBinding("<Gamepad>/buttonNorth");
            _default.Enable();
        }

        if (!_default.enabled)
            _default.Enable();

        return _default;
    }

    /// <summary>
    /// Returns true if the user pressed the interact button this frame, using
    /// either the assigned reference or the default fallback.
    /// </summary>
    public static bool WasPressedThisFrame(InputActionReference overrideAction)
    {
        // Enter also accepts in the menus: it must not reach the world behind them.
        if (GamePause.IsPaused)
            return false;

        if (GameplayLock.IsLocked(GameplayLockChannels.Interact))
            return false;

        if (overrideAction != null && overrideAction.action != null)
        {
            if (!overrideAction.action.enabled)
                overrideAction.action.Enable();

            return overrideAction.action.WasPressedThisFrame();
        }

        return GetOrCreateDefault().WasPressedThisFrame();
    }
}
