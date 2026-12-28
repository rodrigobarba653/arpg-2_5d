using System.Collections;
using UnityEngine;

/// <summary>
/// Deactivates scene objects previously revealed (or any targets). Clears
/// EventRunner combat-hold on any <see cref="EnemyAI"/> found under a target.
/// </summary>
[System.Serializable]
public class HideObjectAction : EventAction
{
    [Tooltip("Roots to hide / deactivate.")]
    public GameObject[] targets;

    [Tooltip("Set each target inactive when this action runs.")]
    public bool setInactive = true;

    [Tooltip("If a target has EnemyAI, clear combat-held-by-event before hiding.")]
    public bool clearCombatHold = true;

    public override string DisplayName
    {
        get
        {
            int n = CountTargets();
            string act = setInactive ? "deactivate" : "touch";
            return n <= 0 ? "Hide Object (?)" : $"Hide Object ({act} ×{n})";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (targets == null || targets.Length == 0)
        {
            ctx?.RequestStop("Hide Object has no targets");
            yield break;
        }

        int changed = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            GameObject go = targets[i];
            if (go == null)
                continue;

            if (clearCombatHold)
            {
                EnemyAI ai = go.GetComponent<EnemyAI>();
                if (ai == null)
                    ai = go.GetComponentInChildren<EnemyAI>(true);
                if (ai != null)
                    ai.SetCombatHeldByEvent(false);
            }

            if (setInactive && go.activeSelf)
            {
                go.SetActive(false);
                changed++;
            }
        }

        ctx?.Log($"Hide Object: deactivated={changed} of {CountTargets()}.");
        yield break;
    }

    int CountTargets()
    {
        if (targets == null)
            return 0;
        int n = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] != null)
                n++;
        }
        return n;
    }
}
