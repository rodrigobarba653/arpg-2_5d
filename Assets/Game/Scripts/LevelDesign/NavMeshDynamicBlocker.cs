using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Closes a passage on the NavMesh at runtime while this object physically blocks it
/// (closed door, intact breakable wall, active event barrier). The passage must be baked
/// open (blocker excluded from the bake); this carves it shut while blocking.
///
/// The carve follows the collider wherever it is, moving or not. "Open" is never read from
/// the door: a sliding panel that only clears half the doorway still blocks the other half.
/// Disabling the collider or deactivating the GameObject removes the carve.
/// </summary>
[DisallowMultipleComponent]
public class NavMeshDynamicBlocker : MonoBehaviour
{
    [Tooltip("Box that defines the carved area and whose enabled state means 'blocking'. " +
             "Defaults to the BoxCollider on this object.")]
    public BoxCollider shape;

    [Tooltip("Extra horizontal margin in meters carved around the box. The NavMesh is baked for a " +
             "thinner agent than the real enemy body, so without it enemies path through gaps they " +
             "do not fit in. Use roughly (biggest enemy body radius - baked agent radius).")]
    [Min(0f)]
    public float bodyMargin = 0.25f;

    NavMeshObstacle obstacle;

    void Awake()
    {
        if (shape == null)
            shape = GetComponent<BoxCollider>();

        obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle == null)
            obstacle = gameObject.AddComponent<NavMeshObstacle>();

        obstacle.shape = NavMeshObstacleShape.Box;
        if (shape != null)
        {
            obstacle.center = shape.center;
            obstacle.size = shape.size + LocalMargin();
        }
        obstacle.carving = true;
        // Stationary-only carving drops the hole while the door moves, so enemies would
        // path through a closing door.
        obstacle.carveOnlyStationary = false;
        obstacle.carvingMoveThreshold = 0.1f;

        Refresh();
    }

    /// <summary>bodyMargin on both sides of every horizontal axis, in this object's local units.</summary>
    Vector3 LocalMargin()
    {
        Vector3 scale = transform.lossyScale;
        Vector3 margin = Vector3.zero;
        for (int axis = 0; axis < 3; axis++)
        {
            Vector3 local = Vector3.zero;
            local[axis] = 1f;
            bool vertical = Mathf.Abs(Vector3.Dot(transform.rotation * local, Vector3.up)) > 0.7f;
            float axisScale = Mathf.Abs(scale[axis]);
            if (!vertical && axisScale > 0.0001f)
                margin[axis] = 2f * bodyMargin / axisScale;
        }
        return margin;
    }

    void LateUpdate()
    {
        Refresh();
    }

    void Refresh()
    {
        bool blocking = shape == null || shape.enabled;
        if (obstacle.enabled != blocking)
            obstacle.enabled = blocking;
    }
}
