using UnityEngine;

/// <summary>
/// The pickup flies into the player before it is collected. The radius of its trigger is the
/// absorb radius.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class PickupAbsorb : MonoBehaviour
{
    // The burst is drawn in front of the character's sprite, not inside it.
    const float BurstCameraOffset = 0.6f;

    [Tooltip("Seconds from entering the radius until the item is collected.")]
    [Min(0.05f)] public float duration = 0.5f;

    [Tooltip("Ease-in strength. 1 = constant speed; higher = starts slower and ends faster.")]
    [Range(1f, 6f)] public float easeIn = 3f;

    [Tooltip("Size when it reaches the player, relative to its normal size.")]
    [Range(0f, 1f)] public float endScale = 0.35f;

    [Header("Burst")]
    [Tooltip("Small particles where the item touches the character. Empty = none.")]
    public ParticleSystem burst;

    public Color burstColor = Color.white;

    public bool IsAbsorbing => collector != null;

    WorldPickup pickup;
    PickupDropMotion motion;
    PlayerInventory collector;
    Collider body;
    Vector3 startPosition;
    Vector3 startScale;
    float elapsed;

    void Awake()
    {
        pickup = GetComponent<WorldPickup>();
        motion = GetComponent<PickupDropMotion>();
    }

    // Stay, not Enter: swapping characters inside the radius raises no new Enter.
    void OnTriggerStay(Collider other)
    {
        // Only the body counts: the player's melee hitbox and sensors are triggers too.
        if (collector != null || other.isTrigger)
            return;

        var inventory = other.GetComponentInParent<PlayerInventory>();
        if (inventory == null)
            return;

        // The benched character keeps its colliders and stands in the same place.
        var member = inventory.GetComponent<PlayerHealth>();
        if (!Party.IsActive(member) || member.currentHealth <= 0)
            return;

        collector = inventory;
        body = other;
        startPosition = transform.position;
        startScale = transform.localScale;
        elapsed = 0f;
    }

    // Late, so the pull is added on top of the bounce of this frame.
    void LateUpdate()
    {
        if (collector == null)
            return;

        // Taken in mid-bounce: it keeps bouncing while the pull takes over, with no sudden stop.
        if (motion != null && motion.IsDropping)
            startPosition = transform.position;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        float eased = Mathf.Pow(t, easeIn);

        // The end point follows the player, so running away does not outpace the item.
        // A swapped-out character has no valid bounds: keep the last position and finish.
        if (body != null && body.enabled && body.gameObject.activeInHierarchy)
            transform.position = Vector3.LerpUnclamped(startPosition, body.bounds.center, eased);
        transform.localScale = startScale * Mathf.Lerp(1f, endScale, eased);

        if (t >= 1f)
        {
            PlayerInventory inventory = collector;
            collector = null;
            transform.localScale = startScale;
            PlayBurst();
            pickup.Collect(inventory);
        }
    }

    void PlayBurst()
    {
        if (burst == null)
            return;

        Vector3 position = transform.position;
        var view = Camera.main;
        if (view != null)
            position -= view.transform.forward * BurstCameraOffset;

        // The prefab destroys itself when it stops.
        var instance = Instantiate(burst, position, Quaternion.identity);
        var main = instance.main;
        main.startColor = burstColor;
        instance.Play();
    }
}
