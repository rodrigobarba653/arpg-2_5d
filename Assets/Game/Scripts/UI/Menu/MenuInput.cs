using UnityEngine.InputSystem;

/// <summary>
/// The buttons every menu panel shares. The keyboard keys are the ones that do the same job
/// as the gamepad button during the game: South = Space (jump), East = L (roll).
/// </summary>
public static class MenuInput
{
    /// <summary>East on the gamepad; Esc or L on the keyboard.</summary>
    public static bool CancelPressed
    {
        get
        {
            // A guided menu decides by itself when to go back.
            if (MenuGuide.IsActive)
                return false;

            var keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.lKey.wasPressedThisFrame))
                return true;

            return Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;
        }
    }

    /// <summary>
    /// Space. South on the gamepad and Enter already reach the selected button through the
    /// EventSystem, so they are left out here to avoid pressing it twice.
    /// </summary>
    public static bool AcceptKeyPressed =>
        Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
}
