using System.Collections;
using UnityEngine;

/// <summary>
/// Fades the shared screen overlay to black. Pair with <see cref="FadeFromBlackAction"/>
/// around teleports / waits so the cut is hidden.
/// </summary>
[System.Serializable]
public class FadeToBlackAction : EventAction
{
    [Min(0f)]
    public float duration = 0.45f;

    [Tooltip("If on, wait until fully black before the next EventRunner action.")]
    public bool waitUntilFinished = true;

    [Tooltip("If on, player can still move / be pushed during the fade. Off = freeze until the EventRunner ends.")]
    public bool allowPlayerMovement = false;

    public Color color = Color.black;

    public override string DisplayName =>
        waitUntilFinished
            ? $"Fade To Black ({duration:0.##}s)"
            : $"Fade To Black ({duration:0.##}s, no wait)";

    public override IEnumerator Execute(EventContext ctx)
    {
        var overlay = ScreenFadeOverlay.Ensure();
        overlay.SetColor(color);

        if (!allowPlayerMovement && ctx != null)
            overlay.BeginPlayerFreeze(ctx.Runner);

        overlay.BeginFade(1f, duration, ctx != null ? ctx.Runner : null);

        if (!waitUntilFinished)
            yield break;

        while (overlay.IsFading)
        {
            if (ctx != null && (ctx.IsCancelled || ctx.StopRequested))
                yield break;
            yield return null;
        }
    }

    public override void Cancel(EventContext ctx)
    {
        ScreenFadeOverlay.ReleaseForRunner(ctx != null ? ctx.Runner : null);
    }
}
