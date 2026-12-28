using UnityEngine;

/// <summary>
/// Wind-up of a robot attack: sparks fly into a point while a ball of energy grows there.
/// Drawn by the PixelCharge shader in pixels of the same size as the robot's sprite.
/// The shot charges in the eye; the dash charges behind the body.
/// The weapon that charges sets the progress and destroys the object when it is done.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(10004)] // After SpriteEyePoint has placed the eye.
[RequireComponent(typeof(MeshRenderer))]
public class PixelChargeVfx : MonoBehaviour
{
    // Enough to draw over (or hide behind) the whole upright sprite, which leans in depth.
    const float DepthOffset = 0.7f;
    // The body charge is centered and small. Any deeper and the floor would cut it.
    const float BodyDepthOffset = 0.35f;

    static readonly int ChargeId = Shader.PropertyToID("_Charge");
    static readonly int AgeId = Shader.PropertyToID("_Age");
    static readonly int DepthOffsetId = Shader.PropertyToID("_DepthOffset");
    static readonly int HalfSizeId = Shader.PropertyToID("_HalfSize");

    [Tooltip("Half the side of the drawing, in sprite pixels.")]
    [Range(16, 64)] public int halfSizePixels = 40;

    [Tooltip("Always behind the body, so only the part around it shows.")]
    public bool behindBody;

    MeshRenderer body;
    MaterialPropertyBlock block;
    SpriteRenderer sprite;
    Transform point;
    SpriteEyePoint eye;
    float progress;
    float age;

    /// <summary>Charge on the shoot point. With a SpriteEyePoint it hides when the robot looks away.</summary>
    public void BeginAt(Transform shootPoint, SpriteEyePoint eyePoint, SpriteRenderer bodySprite, float scale)
    {
        point = shootPoint;
        eye = eyePoint;
        Begin(bodySprite, scale);
    }

    /// <summary>Charge on the center of the body.</summary>
    public void BeginOnBody(SpriteRenderer bodySprite, float scale)
    {
        Begin(bodySprite, scale);
    }

    void Begin(SpriteRenderer bodySprite, float scale)
    {
        sprite = bodySprite;
        body = GetComponent<MeshRenderer>();
        block = new MaterialPropertyBlock();

        float pixel = sprite != null && sprite.sprite != null
            ? Mathf.Abs(sprite.transform.lossyScale.x) / sprite.sprite.pixelsPerUnit
            : 0.02f;
        transform.localScale = Vector3.one * (pixel * scale * halfSizePixels * 2f);
        // The shader turns the quad toward the camera.
        body.localBounds = new Bounds(Vector3.zero, Vector3.one * 1.5f);
        Apply();
    }

    /// <summary>0 when the wind-up starts, 1 when the attack goes off.</summary>
    public void SetProgress(float value)
    {
        progress = Mathf.Clamp01(value);
    }

    void LateUpdate()
    {
        age += EnemyClock.deltaTime;
        Apply();
    }

    void Apply()
    {
        if (point != null)
            transform.position = point.position;
        else if (sprite != null)
            transform.position = sprite.bounds.center;

        bool eyeHidden = eye != null && eye.BehindBody;
        float depth = behindBody ? BodyDepthOffset : eyeHidden ? DepthOffset : -DepthOffset;
        block.SetFloat(ChargeId, progress);
        block.SetFloat(AgeId, age);
        block.SetFloat(HalfSizeId, halfSizePixels);
        block.SetFloat(DepthOffsetId, depth);
        body.SetPropertyBlock(block);
    }
}
