using UnityEngine;

/// <summary>
/// Enables heavy content only while the player is nearby, then disables it again
/// when they leave. Put this on a shell that stays active; it toggles children
/// and/or sibling behaviours so the distance check keeps running.
/// </summary>
[DisallowMultipleComponent]
public class PlayerProximityActivation : MonoBehaviour
{
    [Tooltip("Roots toggled with SetActive. Empty = every direct child.")]
    public GameObject[] targets;

    [Tooltip("Optional behaviours toggled with enabled (e.g. TrashSpawner).")]
    public Behaviour[] behaviours;

    [Tooltip("Also enable/disable every Behaviour on this GameObject except this script.")]
    public bool controlSelfBehaviours;

    [Header("Distances (world units, planar XZ)")]
    [Min(0.5f)]
    public float activateDistance = 40f;

    [Min(0.5f)]
    public float deactivateDistance = 55f;

    [Tooltip("How often to sample player distance.")]
    [Min(0.05f)]
    public float checkInterval = 0.25f;

    [Tooltip("If true, content starts off until the player walks in range.")]
    public bool startInactive = true;

    [Header("Debug")]
    public bool drawGizmos = true;

    Transform player;
    float nextCheck;
    bool contentActive = true;
    bool resolvedTargets;
    GameObject[] resolved;

    void Awake()
    {
        if (deactivateDistance < activateDistance)
            deactivateDistance = activateDistance;

        ResolveTargets();
        if (startInactive)
            ApplyActive(false);
    }

    void OnEnable()
    {
        nextCheck = 0f;
    }

    void Update()
    {
        if (Time.time < nextCheck)
            return;
        nextCheck = Time.time + Mathf.Max(0.05f, checkInterval);

        if (!EnsurePlayer())
        {
            if (contentActive && startInactive)
                ApplyActive(false);
            return;
        }

        float dist = PlanarDistance(player.position, transform.position);
        if (contentActive)
        {
            if (dist > deactivateDistance)
                ApplyActive(false);
        }
        else if (dist <= activateDistance)
        {
            ApplyActive(true);
        }
    }

    bool EnsurePlayer()
    {
        if (player != null)
            return true;

        if (PersistentPlayer.Instance != null)
        {
            player = PersistentPlayer.Instance.transform;
            return true;
        }

        if (Party.Active != null)
        {
            player = Party.Active.transform;
            return true;
        }

        GameObject tagged = GameObject.FindWithTag("Player");
        if (tagged != null)
        {
            player = tagged.transform;
            return true;
        }

        return false;
    }

    void ResolveTargets()
    {
        if (resolvedTargets)
            return;
        resolvedTargets = true;

        if (targets != null && targets.Length > 0)
        {
            resolved = targets;
            return;
        }

        int childCount = transform.childCount;
        if (childCount <= 0)
        {
            resolved = System.Array.Empty<GameObject>();
            return;
        }

        resolved = new GameObject[childCount];
        for (int i = 0; i < childCount; i++)
            resolved[i] = transform.GetChild(i).gameObject;
    }

    void ApplyActive(bool active)
    {
        contentActive = active;
        ResolveTargets();

        if (resolved != null)
        {
            for (int i = 0; i < resolved.Length; i++)
            {
                GameObject go = resolved[i];
                if (go != null && go.activeSelf != active)
                    go.SetActive(active);
            }
        }

        if (behaviours != null)
        {
            for (int i = 0; i < behaviours.Length; i++)
            {
                Behaviour b = behaviours[i];
                if (b != null && b.enabled != active)
                    b.enabled = active;
            }
        }

        if (controlSelfBehaviours)
        {
            Behaviour[] self = GetComponents<Behaviour>();
            for (int i = 0; i < self.Length; i++)
            {
                Behaviour b = self[i];
                if (b == null || b == (Behaviour)this)
                    continue;
                if (b.enabled != active)
                    b.enabled = active;
            }
        }
    }

    static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        activateDistance = Mathf.Max(0.5f, activateDistance);
        deactivateDistance = Mathf.Max(activateDistance, deactivateDistance);
        checkInterval = Mathf.Max(0.05f, checkInterval);
    }

    void OnDrawGizmosSelected()
    {
        if (!drawGizmos)
            return;

        Vector3 center = transform.position;
        center.y += 0.05f;
        Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.35f);
        DrawCircle(center, activateDistance);
        Gizmos.color = new Color(0.95f, 0.45f, 0.15f, 0.35f);
        DrawCircle(center, deactivateDistance);
    }

    static void DrawCircle(Vector3 center, float radius)
    {
        const int segments = 48;
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
#endif
}
