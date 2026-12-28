using UnityEngine;

/// <summary>
/// Global interactive/ambient layout defaults (reference UI units @ CanvasScaler reference resolution).
/// Convert to screen pixels via <see cref="DialogueLayoutSolver.RefToScreen"/>.
/// </summary>
[System.Serializable]
public class DialogueLayoutSettings
{
    [Header("Defaults")]
    public DialogueChatboxPlacement defaultPreferred = DialogueChatboxPlacement.Auto;

    [Tooltip("Inset from each screen edge, in Canvas reference units.")]
    public float screenMarginRef = 24f;

    [Tooltip("Gap between speaker anchor and chatbox edge, in Canvas reference units.")]
    public float speakerOffsetRef = 24f;

    [Tooltip("Interactive chatbox minimum width in Canvas reference units.")]
    public float interactiveMinWidthRef = 760f;

    [Tooltip("Interactive chatbox max width in Canvas reference units.")]
    public float interactiveMaxWidthRef = 1200f;

    [Tooltip("Interactive chatbox height hint in Canvas reference units.")]
    public float interactiveHeightRef = 340f * DialogueBubbleKitBuilder.SizeScale;

    [Tooltip("Ambient chatbox width in Canvas reference units.")]
    public float ambientWidthRef = 540f * DialogueBubbleKitBuilder.SizeScale;

    [Tooltip("Ambient chatbox height in Canvas reference units.")]
    public float ambientHeightRef = 210f * DialogueBubbleKitBuilder.SizeScale;

    [Tooltip("Extra upward lift when ambient follows the NPC (ref units). Keeps the box a bit above the head / speechAnchor.")]
    public float ambientLiftRef = 72f;

    [Tooltip("Seconds to lerp when the chosen placement slot changes.")]
    [Min(0f)]
    public float slotTransitionSeconds = 0.15f;

    [Header("Speaker avoidance")]
    public float speakerAvoidWidthRef = 96f;
    public float speakerAvoidHeightRef = 160f;

    [Tooltip("Avoid-rect scale when placing OTHER speakers' boxes near the player (keep NPC bubbles off Jyn/Ax).")]
    [Min(1f)]
    public float playerAvoidScale = 1.75f;

    [Tooltip("Avoid-rect scale for the player's OWN chatbox. Lower = sits closer to the body.")]
    [Range(0.4f, 1.5f)]
    public float playerSelfAvoidScale = 0.85f;

    [Tooltip("Scales conversation offset for the player's own chatbox (1 = default lift/side gap, lower = closer).")]
    [Range(0.35f, 1.25f)]
    public float playerChatboxOffsetScale = 0.7f;

    [Tooltip("Reject a slot if it covers this fraction of the character avoid rect (0-1).")]
    [Range(0.01f, 1f)]
    public float speakerCoverRejectRatio = 0.08f;

    [Tooltip("Overlap area / bubble area above this forces a slot change (0-1).")]
    [Range(0.01f, 1f)]
    public float significantOverlapRatio = 0.18f;

    [Header("Conversation layout")]
    [Tooltip("Horizontal gap from speaker toward their reserved side (ref units).")]
    public float conversationSideGapRef = 36f;

    [Tooltip("Upward lift from speaker head / speechAnchor (ref units). Tail on bottom.")]
    public float conversationLiftRef = 110f;

    [Tooltip("Upward lift when only one speaker is in the conversation.")]
    public float conversationSoloLiftRef = 72f;

    [Tooltip("Extra upward clearance for Above slots (tail on bottom) so the bubble clears the head.")]
    public float conversationAboveClearanceRef = 72f;

    [Tooltip("Downward gap past the speaker when the chatbox sits Below (tail on top). Ref units.")]
    public float conversationBelowGapRef = 240f;

    [Tooltip("Extra downward clearance for Below slots so the bubble does not cover the character.")]
    public float conversationBelowClearanceRef = 100f;

    [Tooltip("Minimum free screen margin beside outer speakers before Left/Right slots are allowed (ref units).")]
    public float conversationSideSpaceMinRef = 280f;

    [Tooltip("Rebuild plan if any speaker's screen X order flips and moves more than this (ref units). Mid-dialogue rebuilds are disabled by default.")]
    public float planRebuildDeltaRef = 160f;

    [Header("Choice menu")]
    [Tooltip("Default choice-menu placement. Near player chatbox unless an asset overrides it.")]
    public DialogueChoicePresentation choicePresentation = DialogueChoicePresentation.NearPlayerDefault;
}
