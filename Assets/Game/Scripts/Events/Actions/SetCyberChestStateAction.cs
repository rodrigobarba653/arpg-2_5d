using System.Collections;
using Mathra.Chests;
using UnityEngine;

[System.Serializable]
public class SetCyberChestStateAction : EventAction
{
    public MathraCyberChest chest;
    public bool open = true;

    [Tooltip("If true, play the normal open/close motion and optionally wait. " +
             "If false, snap immediately (no sound / loot / UnityEvents).")]
    public bool animate = true;

    public bool waitForCompletion = true;

    public override string DisplayName =>
        chest != null
            ? $"SetCyberChest ({chest.name}) → {(open ? "Open" : "Closed")}"
            : "SetCyberChestState (?)";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (chest == null)
        {
            Debug.LogWarning("[SetCyberChestStateAction] Chest reference is missing.", ctx.Runner);
            yield break;
        }

        if (!animate)
        {
            chest.RestoreState(open, chest.IsLooted);
            yield break;
        }

        if (open)
        {
            if (!chest.IsOpen)
                chest.Open();
        }
        else
        {
            if (chest.IsOpen)
                chest.Close();
        }

        if (waitForCompletion)
        {
            while (chest != null && chest.IsMoving)
            {
                if (ctx.IsCancelled)
                    yield break;
                yield return null;
            }
        }
    }
}
