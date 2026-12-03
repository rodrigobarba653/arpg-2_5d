/// <summary>
/// How a dialogue line picks who is speaking in the authoring UI.
/// </summary>
public enum DialogueSpeakerKind
{
    /// <summary>Jyn / Ax from the frozen session character (speakerId = active_player).</summary>
    ActivePlayer = 0,

    /// <summary>Scene instance with a DialogueSpeakerBinding.</summary>
    SceneNpc = 1,

    /// <summary>Free-typed display name (and optional id). No scene binding required.</summary>
    Manual = 2,
}
