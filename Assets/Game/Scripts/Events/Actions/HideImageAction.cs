using System.Collections;
using UnityEngine;

/// <summary>Closes the image opened by <see cref="ShowImageAction"/> and waits for the fade.</summary>
[System.Serializable]
public class HideImageAction : EventAction
{
    [Min(0f)] public float fadeSeconds = 0.35f;

    public override string DisplayName => "Hide Image";

    public override IEnumerator Execute(EventContext ctx)
    {
        ImageViewPanel closing = ShowImageAction.Hide(fadeSeconds);
        while (closing != null && !(ctx != null && ctx.IsCancelled))
            yield return null;
    }
}
