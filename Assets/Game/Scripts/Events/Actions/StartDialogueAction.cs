using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One WorldState flag write. Empty <see cref="flagId"/> is ignored.
/// </summary>
[System.Serializable]
public class EventFlagAssignment
{
    public string flagId = "";
    public bool value = true;
}

/// <summary>
/// Starts one interactive dialogue from an event and, by default, waits for that session.
/// Optional flag gate: if Required Flag Id is set, runs only when the flag equals Required Flag Value.
/// Empty flag id = always run. Multiple matching Start Dialogue actions run in EventRunner order.
/// Optional Set Flags On Finished: writes listed flags when the dialogue completes successfully.
/// </summary>
[System.Serializable]
public class StartDialogueAction : EventAction
{
    public enum LockWorldMode
    {
        /// <summary>Use DialogueAsset.lockGameplay.</summary>
        UseAsset = 0,
        /// <summary>Stop player / world input for this session.</summary>
        StopWorld = 1,
        /// <summary>Leave the world moving (no GameplayLock from dialogue).</summary>
        KeepMoving = 2,
    }

    public DialogueAsset dialogueAsset;

    [Tooltip("If set, this dialogue only runs when the flag equals Required Flag Value. Empty = always run.")]
    public string requiredFlagId = "";

    [Tooltip("Flag value required to run this dialogue. Ignored when Required Flag Id is empty.")]
    public bool requiredFlagValue = true;

    [Tooltip("Written when this dialogue completes successfully. Empty Flag Id rows do nothing.")]
    public List<EventFlagAssignment> setFlagsOnFinished = new List<EventFlagAssignment>();

    [Tooltip("If true, ends the EventRunner successfully after this dialogue finishes. " +
             "Skipped dialogues (flag gate miss) do not end the event.")]
    public bool stopEventOnFinished = false;

    public List<DialogueCharacterAssetOverride> dialogueByCharacter =
        new List<DialogueCharacterAssetOverride>();

    [Tooltip("Scene object this dialogue is tied to (NPC root). Required when the Dialogue Asset origin is Npc. " +
             "Ignored when origin is Active Player and every line is the player.")]
    public Transform npcAnchor;

    [Tooltip("Speaker id that maps to Npc Anchor. Leave empty to use the Dialogue Asset origin speaker id.")]
    public string npcSpeakerId = "";

    [Tooltip("Yield until the session started by this action finishes.")]
    public bool waitUntilFinished = true;

    public bool allowCancel = true;

    [Tooltip("Stop World = freeze player control. Keep Moving = world keeps going. Use Asset = DialogueAsset.lockGameplay.")]
    public LockWorldMode lockWorld = LockWorldMode.UseAsset;

    public DialogueProgressionMode progressionMode = DialogueProgressionMode.Manual;

    [Tooltip("Automatic mode only. Negative uses the session default (1.75s). 0 advances immediately.")]
    public float autoAdvanceHoldSeconds = 1.75f;

    DialogueSession session;

    public override string DisplayName
    {
        get
        {
            string id = dialogueAsset == null ? "?" : dialogueAsset.dialogueId;
            if (!string.IsNullOrEmpty(requiredFlagId))
                return $"Start Dialogue '{id}' if '{requiredFlagId}'={requiredFlagValue}";
            string lockLabel = lockWorld switch
            {
                LockWorldMode.StopWorld => "stop",
                LockWorldMode.KeepMoving => "moving",
                _ => "asset",
            };
            return $"Start Dialogue '{id}' ({lockLabel})";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        session = null;

        if (!PassesFlagGate(ctx, out string skipReason))
        {
            if (ctx.Runner != null && ctx.Runner.debugLog)
                Debug.Log($"[Event:{ctx.Runner.name}] {skipReason}", ctx.Runner);
            yield break;
        }

        var service = DialogueService.Ensure();
        if (service == null)
        {
            ctx.RequestStop("no DialogueService");
            yield break;
        }

        var asset = DialogueCharacterAssetResolver.ResolveForActivePartyMember(
            dialogueAsset, dialogueByCharacter);
        if (asset == null)
        {
            ctx.RequestStop("no DialogueAsset");
            yield break;
        }

        DialogueActiveCharacter.TryGetActiveCharacterId(out string characterId);
        DialogueActiveCharacter.TryGetActiveTransform(out Transform actor);

        // Prefer per-line DialogueSpeakerBinding in the scene. Legacy npcAnchor/npcSpeakerId
        // remain for NpcDialogueHost and Sprint fixtures.
        string resolvedNpcSpeakerId = ResolveNpcSpeakerId(asset);

        bool? lockOverride = lockWorld switch
        {
            LockWorldMode.StopWorld => true,
            LockWorldMode.KeepMoving => false,
            _ => null,
        };

        // Nested inside the running EventRunner — allowed even when that event holds player control.
        bool started = service.TryStartInteractive(
            asset,
            npcAnchor: npcAnchor,
            npcSpeakerId: resolvedNpcSpeakerId,
            manualOffsetRef: Vector2.zero,
            preferred: DialogueChatboxPlacement.Auto,
            scale: 1f,
            lockGameplayOverride: lockOverride,
            allowCancel: allowCancel,
            initiatorCharacterId: characterId,
            initiatorTransform: actor,
            progressionMode: progressionMode,
            autoAdvanceHoldSeconds: autoAdvanceHoldSeconds,
            allowWhilePlayerEvent: true);

        if (!started)
        {
            ctx.RequestStop($"dialogue rejected asset='{asset.dialogueId}'");
            yield break;
        }

        session = service.LastInteractiveSession;
        if (session == null || session.Asset != asset)
        {
            session = null;
            ctx.RequestStop($"dialogue session missing asset='{asset.dialogueId}'");
            yield break;
        }

        if (!waitUntilFinished)
        {
            ctx.Log($"Dialogue started '{asset.dialogueId}' (not waiting).");
            session = null;
            yield break;
        }

        while (!session.IsFinished)
        {
            if (ctx.IsCancelled)
                yield break;
            yield return null;
        }

        var ended = session;
        session = null;
        var outcome = ended.Outcome;
        ctx.Log($"Dialogue outcome={outcome} asset='{asset.dialogueId}'.");
        if (outcome != DialogueSessionOutcome.Completed)
        {
            ctx.RequestStop($"dialogue {outcome} asset='{asset.dialogueId}'");
            yield break;
        }

        ApplyFinishedFlags(ctx);

        if (stopEventOnFinished)
        {
            string id = asset != null ? asset.dialogueId : "?";
            ctx.RequestEnd($"Start Dialogue '{id}' stopEventOnFinished");
        }
    }

    public override void Cancel(EventContext ctx)
    {
        var running = session;
        session = null;
        if (running != null && !running.IsFinished)
            running.Cancel("event-cancel");
    }

    /// <summary>
    /// Prefer the authored override, else the Dialogue Asset origin speaker id.
    /// </summary>
    public string ResolveNpcSpeakerId(DialogueAsset asset)
    {
        if (!string.IsNullOrEmpty(npcSpeakerId))
            return npcSpeakerId.Trim();
        if (asset == null)
            return "";
        string fromOrigin = asset.GetOriginNpcSpeakerId();
        if (!string.IsNullOrEmpty(fromOrigin))
            return fromOrigin;
        return asset.FindFirstNonPlayerSpeakerId();
    }

    bool PassesFlagGate(EventContext ctx, out string skipReason)
    {
        skipReason = null;
        if (string.IsNullOrEmpty(requiredFlagId))
            return true;

        // Snapshot at first gate read this run — SetFlag on finish must not unlock later dialogues.
        bool current = ctx.GetFlagForGate(requiredFlagId);
        if (current == requiredFlagValue)
            return true;

        string id = dialogueAsset == null ? "?" : dialogueAsset.dialogueId;
        skipReason =
            $"Skip Start Dialogue '{id}' — flag '{requiredFlagId}' is {current} (run snapshot), need {requiredFlagValue}.";
        return false;
    }

    void ApplyFinishedFlags(EventContext ctx)
    {
        if (setFlagsOnFinished == null || setFlagsOnFinished.Count == 0)
            return;

        for (int i = 0; i < setFlagsOnFinished.Count; i++)
        {
            EventFlagAssignment write = setFlagsOnFinished[i];
            if (write == null || string.IsNullOrEmpty(write.flagId))
                continue;

            WorldState.SetFlag(write.flagId, write.value);
            if (ctx.Runner != null && ctx.Runner.debugLog)
            {
                Debug.Log(
                    $"[Event:{ctx.Runner.name}] Dialogue finished → SetFlag '{write.flagId}' = {write.value}",
                    ctx.Runner);
            }
        }
    }
}
