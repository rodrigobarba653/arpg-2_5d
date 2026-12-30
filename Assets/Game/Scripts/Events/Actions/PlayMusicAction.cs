using System.Collections;
using UnityEngine;

/// <summary>
/// Changes the music through <see cref="AudioManager"/> and continues. The music outlives the
/// event and the scene. For it to go on in the next scene, that scene's <see cref="AreaAudio"/>
/// must have the same clip: another clip replaces it and an empty one stops it.
/// </summary>
[System.Serializable]
public class PlayMusicAction : EventAction
{
    [Tooltip("It loops. Empty = fade out the current music.")]
    public AudioClip clip;

    [Tooltip("Level of this music, on top of the BGM volume of the settings.")]
    [Range(0f, 1f)] public float volume = 1f;

    [Tooltip("Crossfade with the previous music. 0 = starts at once.")]
    [Min(0f)] public float fadeSeconds;

    public override string DisplayName => clip != null ? $"Play Music {clip.name}" : "Stop Music";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (AudioManager.Instance == null)
        {
            ctx?.Log("Play Music skipped — no AudioManager.");
            yield break;
        }

        if (clip != null)
            AudioManager.Instance.PlayBGM(clip, fadeSeconds, volume);
        else
            AudioManager.Instance.StopBGM(fadeSeconds);
    }
}
