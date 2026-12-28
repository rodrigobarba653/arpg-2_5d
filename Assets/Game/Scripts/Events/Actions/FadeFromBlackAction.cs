using System.Collections;
using UnityEngine;

/// <summary>
/// Fades the shared screen overlay from black back to clear.
/// Player freeze from Fade To Black (or started here) stays until the EventRunner ends.
/// </summary>
[System.Serializable]
public class FadeFromBlackAction : EventAction
{
    [Min(0f)]
    public float duration = 0.45f;

    [Tooltip("If on, wait until fully clear before the next EventRunner action.")]
    public bool waitUntilFinished = true;

    [Tooltip("If on, player can move during this fade. Off = keep frozen until the EventRunner ends.")]
    public bool allowPlayerMovement = false;

    public override string DisplayName =>
        waitUntilFinished
            ? $"Fade From Black ({duration:0.##}s)"
            : $"Fade From Black ({duration:0.##}s, no wait)";

    public override IEnumerator Execute(EventContext ctx)
    {
        var overlay = ScreenFadeOverlay.Ensure();

        if (!allowPlayerMovement && ctx != null)
            overlay.BeginPlayerFreeze(ctx.Runner);

        overlay.BeginFade(0f, duration, ctx != null ? ctx.Runner : null);

        if (!waitUntilFinished)
            yield break;

        while (overlay.IsFading)
        {
            if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                yield break;
            yield return null;
        }
        // Do not unfreeze here — EventRunner.CleanupAfterRun releases the freeze.
    }

    public override void Cancel(EventContext ctx)
    {
        ScreenFadeOverlay.ReleaseForRunner(ctx != null ? ctx.Runner : null);
    }
}
