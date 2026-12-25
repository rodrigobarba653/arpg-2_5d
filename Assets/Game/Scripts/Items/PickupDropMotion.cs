using UnityEngine;

/// <summary>
/// Pops a pickup out of a floor point and bounces it until it rests. It can be collected
/// from the first landing or once it has settled, never while it pops out, so the player
/// gets to see it.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class PickupDropMotion : MonoBehaviour
{
    [Tooltip("Height of the pivot over the floor once it rests.")]
    [Min(0f)] public float restHeight = 0.6f;

    [Tooltip("Height of the first hop, over the rest height.")]
    [Min(0f)] public float hopHeight = 1.6f;

    [Tooltip("Height kept after each bounce.")]
    [Range(0f, 0.9f)] public float bounce = 0.4f;

    [Min(0.1f)] public float gravity = 16f;

    [Tooltip("A bounce lower than this ends the drop.")]
    [Min(0.01f)] public float settleHeight = 0.05f;

    [Tooltip("On: a nearby player absorbs it from its first landing, while it still bounces. Off: only once it rests.")]
    public bool collectWhileBouncing;

    /// <summary>It is still in the air or bouncing.</summary>
    public bool IsDropping => dropping;

    Collider trigger;
    float restY;
    float height;
    float speed;
    float hop;
    bool dropping;
    Vector3 travelFrom;
    Vector3 travelTo;
    float travelTime;
    float travelled;

    public Vector3 FloorPoint => transform.position + Vector3.down * restHeight;

    /// <summary>Height of the floor under the pickup, also while it bounces.</summary>
    public float GroundY => restY - restHeight;

    void Awake()
    {
        trigger = GetComponent<Collider>();
        restY = transform.position.y;
    }

    public void Drop(Vector3 floor) => Drop(floor, floor);

    /// <summary>Jumps out of <paramref name="origin"/> and lands on <paramref name="floor"/>.</summary>
    public void Drop(Vector3 floor, Vector3 origin)
    {
        restY = floor.y + restHeight;
        height = Mathf.Max(0f, origin.y - restY);
        transform.position = new Vector3(origin.x, restY + height, origin.z);
        StartHop(hopHeight);

        // The sideways travel ends with the first landing.
        travelFrom = origin;
        travelTo = floor;
        travelTime = (speed + Mathf.Sqrt(speed * speed + 2f * gravity * height)) / gravity;
        travelled = 0f;

        dropping = true;
        trigger.enabled = false;
    }

    void Update()
    {
        if (!dropping)
            return;

        speed -= gravity * Time.deltaTime;
        height += speed * Time.deltaTime;
        if (height <= 0f)
        {
            height = 0f;
            StartHop(hop * bounce);
            if (hop < settleHeight)
                dropping = false;
            if (!dropping || collectWhileBouncing)
                trigger.enabled = true;
        }

        travelled += Time.deltaTime;
        Vector3 p = Vector3.Lerp(travelFrom, travelTo, travelTime > 0f ? travelled / travelTime : 1f);
        p.y = restY + height;
        transform.position = p;
    }

    void StartHop(float newHop)
    {
        hop = newHop;
        speed = Mathf.Sqrt(2f * gravity * hop);
    }
}
