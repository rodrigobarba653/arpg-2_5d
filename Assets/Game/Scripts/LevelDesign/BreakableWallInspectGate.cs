using UnityEngine;
using Roque.Earthborn;

/// <summary>
/// Disables wall inspect interaction once the linked ROQUE breakable is fully open.
/// </summary>
[DisallowMultipleComponent]
public class BreakableWallInspectGate : MonoBehaviour
{
    [SerializeField] ROQUE_BreakableWall wall;
    [SerializeField] ROQUE_BreakableGrid grid;
    [SerializeField] float findRadius = 12f;

    WorldInteractable interactable;
    EventRunner runner;
    bool cleared;

    void Awake()
    {
        interactable = GetComponent<WorldInteractable>();
        runner = GetComponent<EventRunner>();
        ResolveBreakable();
    }

    void LateUpdate()
    {
        if (cleared)
            return;

        if (wall == null && grid == null)
            ResolveBreakable();

        if (!IsFullyBroken())
            return;

        ClearInteraction();
    }

    /// <summary>Call after a breakable stage hit so inspect shuts off immediately.</summary>
    public static void NotifyBreakableOpened(Component breakable)
    {
        if (breakable == null)
            return;

        var gates = Object.FindObjectsByType<BreakableWallInspectGate>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < gates.Length; i++)
        {
            var gate = gates[i];
            if (gate == null || gate.cleared)
                continue;

            if (gate.wall != null && gate.wall == breakable)
            {
                gate.ClearInteraction();
                continue;
            }
            if (gate.grid != null && gate.grid == breakable)
            {
                gate.ClearInteraction();
                continue;
            }

            // Fallback: any inspect near this breakable.
            float r = Mathf.Max(1f, gate.findRadius);
            if ((gate.transform.position - breakable.transform.position).sqrMagnitude <= r * r)
                gate.ClearInteraction();
        }
    }

    bool IsFullyBroken()
    {
        if (wall != null)
            return wall.IsOpen || wall.Stage >= 3;
        if (grid != null)
            return grid.IsOpen || grid.Stage >= 3;
        return false;
    }

    void ClearInteraction()
    {
        if (cleared)
            return;
        cleared = true;

        if (interactable != null)
        {
            interactable.available = false;
            interactable.enabled = false;
        }
        if (runner != null)
            runner.enabled = false;

        // Hard stop: removes registry entry and kills prompt/dialogue entirely.
        gameObject.SetActive(false);
    }

    void ResolveBreakable()
    {
        if (wall != null || grid != null)
            return;

        Vector3 origin = transform.position;
        float best = findRadius * findRadius;

        var walls = Object.FindObjectsByType<ROQUE_BreakableWall>(FindObjectsSortMode.None);
        for (int i = 0; i < walls.Length; i++)
        {
            var w = walls[i];
            if (w == null)
                continue;
            float d = (w.transform.position - origin).sqrMagnitude;
            if (d > best)
                continue;
            best = d;
            wall = w;
        }

        if (wall != null)
            return;

        best = findRadius * findRadius;
        var grids = Object.FindObjectsByType<ROQUE_BreakableGrid>(FindObjectsSortMode.None);
        for (int i = 0; i < grids.Length; i++)
        {
            var g = grids[i];
            if (g == null)
                continue;
            float d = (g.transform.position - origin).sqrMagnitude;
            if (d > best)
                continue;
            best = d;
            grid = g;
        }
    }
}
