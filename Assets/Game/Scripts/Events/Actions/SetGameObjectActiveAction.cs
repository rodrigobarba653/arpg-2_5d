using System.Collections;
using UnityEngine;

/// <summary>
/// Enables or disables scene objects from an EventRunner. No combat logic —
/// use <see cref="RevealObjectAction"/> when activating enemies that must not aggro yet.
/// </summary>
[System.Serializable]
public class SetGameObjectActiveAction : EventAction
{
    public GameObject[] targets;

    public bool active = true;

    public override string DisplayName
    {
        get
        {
            int n = 0;
            if (targets != null)
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    if (targets[i] != null)
                        n++;
                }
            }

            string verb = active ? "Enable" : "Disable";
            return n <= 0 ? $"{verb} GameObjects (?)" : $"{verb} GameObjects (×{n})";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (targets == null || targets.Length == 0)
        {
            ctx?.RequestStop("Set GameObject Active has no targets");
            yield break;
        }

        int changed = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            GameObject go = targets[i];
            if (go == null)
                continue;
            if (go.activeSelf == active)
                continue;
            go.SetActive(active);
            changed++;
        }

        ctx?.Log($"Set GameObject Active → {active} (changed {changed}).");
        yield break;
    }
}
