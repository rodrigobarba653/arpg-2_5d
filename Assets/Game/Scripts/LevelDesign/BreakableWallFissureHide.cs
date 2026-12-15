using UnityEngine;
using Roque.Earthborn;

/// <summary>
/// Hides this fissure sprite after the linked breakable takes its first stage hit.
/// </summary>
[DisallowMultipleComponent]
public class BreakableWallFissureHide : MonoBehaviour
{
    [SerializeField] ROQUE_BreakableWall wall;
    [SerializeField] ROQUE_BreakableGrid grid;
    [SerializeField] int hideFromStage = 1;

    bool hidden;

    void Awake()
    {
        if (wall == null)
            wall = GetComponentInParent<ROQUE_BreakableWall>();
        if (grid == null && wall == null)
            grid = GetComponentInParent<ROQUE_BreakableGrid>();
    }

    void LateUpdate()
    {
        if (hidden)
            return;
        if (!ShouldHide())
            return;
        Hide();
    }

    /// <summary>Call after a successful breakable stage hit.</summary>
    public static void NotifyBreakableHit(Component breakable)
    {
        if (breakable == null)
            return;

        var fissures = Object.FindObjectsByType<BreakableWallFissureHide>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < fissures.Length; i++)
        {
            var f = fissures[i];
            if (f == null || f.hidden)
                continue;

            if (f.wall != null && f.wall == breakable)
            {
                if (f.ShouldHide())
                    f.Hide();
                continue;
            }
            if (f.grid != null && f.grid == breakable)
            {
                if (f.ShouldHide())
                    f.Hide();
                continue;
            }

            // Child fissure under this breakable.
            if (f.transform.IsChildOf(breakable.transform) && f.ShouldHide())
                f.Hide();
        }
    }

    bool ShouldHide()
    {
        int stage = 0;
        if (wall != null)
            stage = wall.Stage;
        else if (grid != null)
            stage = grid.Stage;
        else
            return false;
        return stage >= hideFromStage;
    }

    void Hide()
    {
        if (hidden)
            return;
        hidden = true;
        gameObject.SetActive(false);
    }
}
