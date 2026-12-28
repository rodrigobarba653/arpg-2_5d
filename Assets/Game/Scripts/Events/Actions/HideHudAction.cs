using System.Collections;

/// <summary>
/// Hides the player's HUD until this event ends or is cancelled, so shots look like a cutscene.
/// Dialogue boxes, fades and tutorials are not part of the HUD and stay visible.
/// <see cref="PlayerHudBinder"/> reads <see cref="IsActive"/>.
/// </summary>
[System.Serializable]
public class HideHudAction : EventAction
{
    static EventRunner owner;

    /// <summary>True while an event keeps the HUD hidden.</summary>
    public static bool IsActive => owner != null;

    public override string DisplayName => "Hide HUD (until event ends)";

    public override IEnumerator Execute(EventContext ctx)
    {
        owner = ctx?.Runner;
        yield break;
    }

    public static void ReleaseForRunner(EventRunner runner)
    {
        if (ReferenceEquals(owner, runner))
            owner = null;
    }
}
