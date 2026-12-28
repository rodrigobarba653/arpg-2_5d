using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps the shoot point on the eye drawn in the sprite, whatever frame is showing.
/// The position is measured in pixels on the drawing, so it follows the billboard,
/// its stretch and the size of each instance. Use it instead of DirectionalShootPoint.
/// </summary>
[DefaultExecutionOrder(10003)] // After BillboardToCamera has placed the sprite.
public class SpriteEyePoint : MonoBehaviour
{
    // Toward the camera (or away, behind the body). It keeps the beam from fighting with
    // the sprite for depth, and it does not move the point on screen.
    const float DepthNudge = 0.1f;

    [Serializable]
    public struct View
    {
        [Tooltip("Eye position in pixels, from the bottom left corner of the frame.")]
        public Vector2 eyePixel;
        [Tooltip("The robot looks away: the eye is on the far side of the body.")]
        public bool behindBody;
        [Tooltip("Frames that draw the eye there.")]
        public Sprite[] sprites;
    }

    public SpriteRenderer sprite;
    public Transform shootPoint;
    public View[] views;

    readonly Dictionary<Sprite, int> viewBySprite = new Dictionary<Sprite, int>();
    int current;

    /// <summary>The eye is on the far side of the body right now.</summary>
    public bool BehindBody => views.Length > 0 && views[current].behindBody;

    void Awake()
    {
        for (int i = 0; i < views.Length; i++)
            foreach (Sprite frame in views[i].sprites)
                if (frame != null)
                    viewBySprite[frame] = i;
    }

    void LateUpdate()
    {
        Sprite frame = sprite.sprite;
        if (frame == null || views.Length == 0)
            return;

        // A frame that is not listed (hurt, jump) keeps the last view.
        if (viewBySprite.TryGetValue(frame, out int index))
            current = index;

        Vector2 local = (views[current].eyePixel - frame.pivot) / frame.pixelsPerUnit;
        Vector3 eye = sprite.transform.TransformPoint(local);

        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 away = (eye - cam.transform.position).normalized;
            eye += away * (BehindBody ? DepthNudge : -DepthNudge);
        }

        shootPoint.position = eye;
    }
}
