using UnityEngine;

/// <summary>
/// Takes the level music to silence when the player crosses this trigger, and brings it back
/// little by little while the player advances along <see cref="returnPath"/>. Going back does
/// not lower it again. A different music (a boss, an event) is never touched.
/// </summary>
[RequireComponent(typeof(Collider))]
public class MusicSilencePath : MonoBehaviour
{
    [Tooltip("Seconds from the current level to silence.")]
    [Min(0.05f)] public float fadeOutSeconds = 2f;

    [Tooltip("Points of the way back, in order. Music starts to come back at the first and is complete at the last.")]
    public Transform[] returnPath;

    [Tooltip("The player counts as on the path only within this distance of it.")]
    [Min(0.5f)] public float pathWidth = 8f;

    [Tooltip("Fastest the music can come back, in seconds from silence to full. Hides jumps in the progress.")]
    [Min(0.05f)] public float minReturnSeconds = 4f;

    bool active;
    float level = 1f;
    float best;
    AudioClip silenced;

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player") || AudioManager.Instance == null)
            return;

        active = true;
        best = 0f;
        silenced = AudioManager.Instance.CurrentBgmClip;
    }

    void OnDisable()
    {
        if (active && AudioManager.Instance != null && AudioManager.Instance.CurrentBgmClip == silenced)
            AudioManager.Instance.SetBgmZoneScale(1f);
        active = false;
        level = 1f;
    }

    void Update()
    {
        if (!active)
            return;

        var audio = AudioManager.Instance;
        if (audio == null || audio.CurrentBgmClip != silenced)
        {
            active = false;
            level = 1f;
            return;
        }

        if (Party.Active != null)
            best = Mathf.Max(best, Progress(Party.Active.transform.position));

        float seconds = best < level ? fadeOutSeconds : minReturnSeconds;
        level = Mathf.MoveTowards(level, best, Time.deltaTime / seconds);
        audio.SetBgmZoneScale(level);

        if (best >= 1f && level >= 1f)
            active = false;
    }

    /// <summary>0 to 1 along the path. 0 when the position is not on it.</summary>
    float Progress(Vector3 position)
    {
        if (returnPath == null || returnPath.Length < 2)
            return 0f;

        float total = 0f, along = 0f, nearest = pathWidth * pathWidth;
        for (int i = 1; i < returnPath.Length; i++)
        {
            if (returnPath[i - 1] == null || returnPath[i] == null)
                continue;

            Vector3 a = returnPath[i - 1].position;
            Vector3 ab = returnPath[i].position - a;
            float length = ab.magnitude;
            if (length < 0.001f)
                continue;

            float t = Mathf.Clamp01(Vector3.Dot(position - a, ab) / (length * length));
            float distance = (a + ab * t - position).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                along = total + t * length;
            }

            total += length;
        }

        // The last metre counts as the end: the player rarely touches the exact point.
        return total > 1f ? Mathf.Clamp01(along / (total - 1f)) : 0f;
    }

    void OnDrawGizmosSelected()
    {
        if (returnPath == null)
            return;
        Gizmos.color = Color.cyan;
        for (int i = 1; i < returnPath.Length; i++)
            if (returnPath[i - 1] != null && returnPath[i] != null)
                Gizmos.DrawLine(returnPath[i - 1].position, returnPath[i].position);
    }
}
