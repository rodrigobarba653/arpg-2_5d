using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Activates scene objects (props, triggers, enemies, etc.). When a target has
/// <see cref="EnemyAI"/>, can hold combat until the EventRunner ends — gravity
/// still applies, but they will not notice or attack until the hold releases.
/// </summary>
[System.Serializable]
public class RevealObjectAction : EventAction
{
    [Tooltip("Roots to reveal. Inactive objects are fine — they are enabled here.")]
    public GameObject[] targets;

    [Tooltip("Set each target active when this action runs.")]
    public bool setActive = true;

    [Tooltip(
        "If a target has EnemyAI: while the event runs, ignore/chase/attack nothing. " +
        "Released on event end or cancel. Ignored for non-enemy objects.")]
    public bool holdCombatUntilEventEnds = true;

    EventRunner holdRunner;
    readonly List<EnemyAI> held = new List<EnemyAI>(8);

    static readonly List<RevealObjectAction> heldByEvents = new List<RevealObjectAction>(8);

    public override string DisplayName
    {
        get
        {
            int n = CountTargets();
            string hold = holdCombatUntilEventEnds ? " hold combat" : "";
            string act = setActive ? "activate" : "touch";
            return n <= 0 ? "Reveal Object (?)" : $"Reveal Object ({act} ×{n}{hold})";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        ClearLocalHold();

        if (targets == null || targets.Length == 0)
        {
            ctx?.RequestStop("Reveal Object has no targets");
            yield break;
        }

        EventRunner runner = ctx != null ? ctx.Runner : null;

        for (int i = 0; i < targets.Length; i++)
        {
            GameObject go = targets[i];
            if (go == null)
                continue;

            EnemyAI ai = go.GetComponent<EnemyAI>();
            if (ai == null)
                ai = go.GetComponentInChildren<EnemyAI>(true);

            // Hold before SetActive so the first AI tick cannot aggro.
            if (holdCombatUntilEventEnds && ai != null)
            {
                ai.SetCombatHeldByEvent(true);
                if (!held.Contains(ai))
                    held.Add(ai);
            }

            if (setActive && !go.activeSelf)
                go.SetActive(true);
        }

        if (holdCombatUntilEventEnds && held.Count > 0 && runner != null)
        {
            holdRunner = runner;
            if (!heldByEvents.Contains(this))
                heldByEvents.Add(this);
        }

        ctx?.Log($"Reveal Object: touched={CountTargets()} held={held.Count}.");
        yield break;
    }

    public override void Cancel(EventContext ctx)
    {
        // Hold stays until EventRunner.CleanupAfterRun → ReleaseHeldForRunner.
    }

    public static void ReleaseHeldForRunner(EventRunner runner)
    {
        if (runner == null || heldByEvents.Count == 0)
            return;

        for (int i = heldByEvents.Count - 1; i >= 0; i--)
        {
            RevealObjectAction action = heldByEvents[i];
            if (action == null || action.holdRunner != runner)
                continue;
            action.ReleaseHold();
        }
    }

    void ReleaseHold()
    {
        for (int i = 0; i < held.Count; i++)
        {
            EnemyAI ai = held[i];
            if (ai != null)
                ai.SetCombatHeldByEvent(false);
        }

        ClearLocalHold();
    }

    void ClearLocalHold()
    {
        held.Clear();
        holdRunner = null;
        heldByEvents.Remove(this);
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
