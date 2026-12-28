using System.Collections;
using System.Collections.Generic;
using Mathra.Chests;
using UnityEngine;

/// <summary>
/// Claims one chest via Event Runner. Supports:
/// - Legacy <see cref="ChestView"/> (swap closed/open visuals)
/// - <see cref="MathraCyberChest"/> (lid open + openingSound on the chest)
///
/// Opens the cyber chest (sound included), grants rewards, writes the
/// persistent claim flag, then waits for the reward notice. Cancel cannot
/// separate items from the claim once grant succeeds.
/// </summary>
[System.Serializable]
public class ClaimChestAction : EventAction
{
    [Tooltip("Legacy chest visuals (Closed/Open GameObjects). Optional if Cyber Chest is set.")]
    public ChestView chest;

    [Tooltip("Cyber / Mathra lid chest. Open + Opening Sound run from here.")]
    public MathraCyberChest cyberChest;

    [Tooltip("WorldState flag for the claim. Required when using Cyber Chest only. " +
             "If Chest View is set, its Persistent Id is used instead.")]
    public string persistentId = "";

    [Tooltip("Open the Cyber Chest lid before granting (plays Opening Sound on the chest).")]
    public bool openCyberChest = true;

    [Tooltip("Wait until the lid finishes opening before the reward delay.")]
    public bool waitForOpen = true;

    [Tooltip("Start the reward notice this many seconds before the lid finishes opening. " +
             "0 = wait until fully open. Clamped so it never fires before Open().")]
    [Min(0f)]
    public float noticeEarlySeconds = 0.4f;

    [Tooltip("Seconds to wait after the (early) open beat before reward SFX + notice. 0 = immediate.")]
    [Min(0f)]
    public float rewardDelaySeconds = 0.25f;

    public List<RewardItemEntry> items = new List<RewardItemEntry>();

    [Min(0)]
    public int varium;

    [Tooltip("Optional SFX when the reward notice appears (Event Runner Audio). " +
             "Chest open sound stays on MathraCyberChest.Opening Sound.")]
    public AudioClip rewardSound;

    string ResolvedId
    {
        get
        {
            if (chest != null && !string.IsNullOrEmpty(chest.persistentId))
                return chest.persistentId;
            return persistentId;
        }
    }

    public override string DisplayName
    {
        get
        {
            string id = ResolvedId;
            if (!string.IsNullOrEmpty(id))
                return $"Claim chest '{id}'";
            if (cyberChest != null)
                return $"Claim chest ({cyberChest.name})";
            return "Claim chest (?)";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        string id = ResolvedId;
        if (string.IsNullOrEmpty(id))
        {
            if (ctx != null)
                ctx.RequestStop("chest claim missing persistentId");
            yield break;
        }

        if (chest == null && cyberChest == null)
        {
            if (ctx != null)
                ctx.RequestStop("chest claim missing Chest View / Cyber Chest");
            yield break;
        }

        // Already claimed — restore open look and stop (no double rewards).
        if (WorldState.GetFlag(id))
        {
            if (ctx != null && ctx.Runner != null && ctx.Runner.debugLog)
                ctx.Log($"Chest '{id}' already claimed.");

            if (chest != null)
                chest.ApplyState();
            if (cyberChest != null)
                cyberChest.RestoreState(open: true, wasLooted: true);

            yield break;
        }

        // 1) Open cyber lid (+ Opening Sound on the chest component).
        if (openCyberChest && cyberChest != null)
        {
            if (!cyberChest.IsOpen)
                cyberChest.Open();

            if (waitForOpen)
            {
                float early = Mathf.Max(0f, noticeEarlySeconds);
                float openBudget = Mathf.Max(0.01f, cyberChest.openSeconds) +
                                   Mathf.Max(0f, cyberChest.openingSoundLeadSeconds);
                float proceedAfter = Mathf.Max(0f, openBudget - early);
                float waited = 0f;
                while (cyberChest != null && cyberChest.IsMoving)
                {
                    if (ctx != null && ctx.IsCancelled)
                        yield break;
                    if (waited >= proceedAfter)
                        break;
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
        }

        // 2) Short beat before reward fanfare / notice.
        float delay = Mathf.Max(0f, rewardDelaySeconds);
        if (delay > 0f)
        {
            float t = 0f;
            while (t < delay)
            {
                if (ctx != null && ctx.IsCancelled)
                    yield break;
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // 3) Grant + claim flag (atomic before the notice yield).
        if (!RewardDelivery.TryGrant(items, varium, out string failure))
        {
            if (ctx != null)
                ctx.RequestStop(failure);
            yield break;
        }

        WorldState.SetFlag(id, true);

        if (chest != null)
            chest.ApplyState();
        if (cyberChest != null)
            cyberChest.SetLooted(true);

        if (ctx != null && ctx.Runner != null && ctx.Runner.debugLog)
            ctx.Log($"Chest '{id}' claimed.");

        if (rewardSound != null)
            AudioManager.Play2DOrFallback(rewardSound);

        // 4) Modal reward notice.
        yield return RewardNoticePanel.WaitUntilIdle();
    }

    public override void Cancel(EventContext ctx)
    {
        RewardNoticePanel.CancelAll();
    }
}
