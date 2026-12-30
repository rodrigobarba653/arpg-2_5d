using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Opens a picture or a turning 3D model over the dark blurred background of the menu and
/// continues, so a Start Dialogue can play on top. <see cref="HideImageAction"/> closes it;
/// it also closes by itself when the event ends, stops or is cancelled.
/// </summary>
[System.Serializable]
public class ShowImageAction : EventAction
{
    static EventRunner owner;
    static ImageViewPanel panel;

    [Tooltip("Still picture. Ignored when Model is set.")]
    public Sprite image;

    [Tooltip("Prefab drawn as a turning 3D model. Only its meshes are drawn; use unlit materials.")]
    public GameObject model;

    [Tooltip("Model only. Seconds for one full turn. 0 = it does not turn.")]
    [Min(0f)] public float secondsPerTurn = 30f;

    [Tooltip("Model only. Side of the model that faces the camera when it opens.")]
    [Range(0f, 360f)] public float startAngle;

    [Tooltip("Model only. How much the camera looks down: 0 = from the side, 90 = from above.")]
    [Range(0f, 90f)] public float tiltDegrees = 40f;

    [Tooltip("Model only. 1 = fits whole at any angle of its turn. Higher = bigger; the corners may leave the picture.")]
    [Range(0.5f, 2f)] public float zoom = 1f;

    [Tooltip("Model only. Pins, painted areas and routes over the map. Each can wait for a line of a dialogue.")]
    public List<MapAnnotation> annotations = new List<MapAnnotation>();

    [Min(0f)] public float fadeSeconds = 0.35f;

    public override string DisplayName =>
        $"Show Image ({(model != null ? model.name : image != null ? image.name : "?")})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (panel != null)
            panel.Close(0f);

        owner = ctx?.Runner;
        panel = ImageViewPanel.Open(this);
        while (panel != null && panel.IsFading && !(ctx != null && ctx.IsCancelled))
            yield return null;
    }

    /// <summary>Starts closing the open image. Returns it so the caller can wait for the fade.</summary>
    public static ImageViewPanel Hide(float fadeSeconds)
    {
        ImageViewPanel closing = panel;
        panel = null;
        owner = null;
        if (closing != null)
            closing.Close(fadeSeconds);
        return closing;
    }

    public static void ReleaseForRunner(EventRunner runner)
    {
        if (panel != null && ReferenceEquals(owner, runner))
            Hide(panel.FadeSeconds);
    }
}
