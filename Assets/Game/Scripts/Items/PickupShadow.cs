using UnityEngine;

/// <summary>
/// Flat shadow under a dropped pickup. It stays on the floor while the pickup bounces or flies
/// to the player, and gets smaller and fainter with the height.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public class PickupShadow : MonoBehaviour
{
    const float FloorOffset = 0.03f;

    [Tooltip("How much each meter over the rest height shrinks and fades the shadow.")]
    [Min(0f)] public float heightFade = 0.6f;

    PickupDropMotion pickup;
    SpriteRenderer body;
    Vector3 baseScale;
    float baseAlpha;

    void Awake()
    {
        pickup = GetComponentInParent<PickupDropMotion>(true);
        body = GetComponent<SpriteRenderer>();
        baseScale = transform.localScale;
        baseAlpha = body.color.a;
    }

    void LateUpdate()
    {
        if (pickup == null)
            return;

        Vector3 p = pickup.transform.position;
        float lift = Mathf.Max(0f, p.y - pickup.GroundY - pickup.restHeight);
        float strength = 1f / (1f + lift * heightFade);

        transform.position = new Vector3(p.x, pickup.GroundY + FloorOffset, p.z);
        transform.localScale = baseScale * strength;

        Color c = body.color;
        c.a = baseAlpha * strength;
        body.color = c;
    }
}
