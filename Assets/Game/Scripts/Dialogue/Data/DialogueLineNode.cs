using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class DialogueLineNode : DialogueNode
{
    [Tooltip("Active Player / Scene NPC / Manual (typed name). Legacy assets without this field migrate in the Dialogue editor.")]
    public DialogueSpeakerKind speakerKind = DialogueSpeakerKind.ActivePlayer;

    [Tooltip("Roster / binding id (e.g. jyn, villager_a). Manual lines may use a free id.")]
    public string speakerId = "";

    [Tooltip("Name shown on the chatbox. Required for Manual. Optional override for Player/NPC (empty = roster / binding).")]
    public string speakerDisplayName = "";

    [TextArea(2, 6)]
    [Tooltip("Default body. Used when no variant matches the frozen session character.")]
    public string text = "";

    [Tooltip("Optional body overrides keyed by CharacterDefinition.id. " +
             "First non-empty match wins. Empty text is skipped.")]
    public List<DialogueTextVariant> textVariants = new List<DialogueTextVariant>();

    [Tooltip("Use Default / Custom / Hidden. Ambient never shows portraits.")]
    public DialoguePortraitMode portraitMode = DialoguePortraitMode.UseDefault;

    [Tooltip("Roster expression when Use Default falls back to CharacterPortraitRoster.")]
    public string portraitExpression = "Neutral";

    [Tooltip("Custom portrait for NPC / fixed speaker lines when Portrait Mode is Custom.")]
    public Sprite portraitSprite;

    [Tooltip("Custom portraits for Active Player (jyn / ax) when Portrait Mode is Custom.")]
    public List<DialoguePortraitVariant> portraitVariants = new List<DialoguePortraitVariant>();

    [Tooltip("Next node id. Empty = end conversation.")]
    public string nextNodeId = "";

    [Tooltip("Follow Speaker = point at character. Screen = docked banner, no tail (off-camera VO still uses Player/NPC portraits).")]
    public DialogueChatboxAim chatboxAim = DialogueChatboxAim.FollowSpeaker;

    [Tooltip("Screen aim only. Automatic = top-center. Manual = pick a compass edge/corner.")]
    public DialogueScreenPositionMode screenPositionMode = DialogueScreenPositionMode.Automatic;

    [Tooltip("Screen aim + Manual only. Where the banner docks on the safe area.")]
    public DialogueScreenCompass screenCompass = DialogueScreenCompass.North;

    [Tooltip("Default = coral kit. Teal = hue-shifted frame/outline (pick per line).")]
    public DialogueChatboxStyle chatboxStyle = DialogueChatboxStyle.Default;

    [Tooltip("Optional typewriter chars/sec override. 0 = use asset/service default.")]
    public float typewriterCharsPerSecond = 0f;

    [Tooltip("Ambient: seconds to keep the finished line visible. 0 = use host/service default.")]
    public float ambientHoldSeconds = 0f;

    [Tooltip("Optional voice / VO clip. Plays when this line's chatbox starts (with typewriter). Stops on Continue / cancel / next line.")]
    public AudioClip voiceClip;

    [Range(0f, 1f)]
    [Tooltip("Per-line volume scale for voiceClip (multiplied by AudioManager voice + master).")]
    public float voiceVolume = 1f;

    public override string DisplayName =>
        string.IsNullOrEmpty(nodeId) ? "Line (?)" : $"Line '{nodeId}'";
}
