using System.Collections;
using UnityEngine;

/// <summary>
/// Cuts a sound that an earlier <see cref="PlayAudioAction"/> (SFX 2D with Stop On Cancel, or
/// Voice) left playing, and continues.
/// </summary>
[System.Serializable]
public class StopAudioAction : EventAction
{
    [Tooltip("The clip to cut. Empty = the current voice line.")]
    public AudioClip clip;

    [Tooltip("SFX only. A very short fade avoids a click.")]
    [Min(0f)] public float fadeSeconds = 0.05f;

    public override string DisplayName => $"Stop Audio {(clip != null ? clip.name : "(voice)")}";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (AudioManager.Instance == null)
            yield break;

        if (clip != null)
            AudioManager.Instance.StopSFXManaged(clip, fadeSeconds);
        else
            AudioManager.Instance.StopVoice();
    }
}
