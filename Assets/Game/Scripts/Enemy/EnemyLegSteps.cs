using UnityEngine;

/// <summary>
/// Constant patter of many small legs, like a spider, while the enemy walks on the ground.
/// One short clip repeated fast. Every step changes pitch, volume and timing, and every enemy
/// has its own base pitch, so a group does not sound like one loop.
/// </summary>
public class EnemyLegSteps : MonoBehaviour
{
    [Header("Sound")]
    public AudioClip stepSound;
    [Range(0f, 1f)] public float volume = 0.2f;

    [Header("Timing")]
    [Tooltip("Seconds between steps. Small = many legs.")]
    [Min(0.03f)] public float stepInterval = 0.085f;
    [Tooltip("Random part added to or taken from the interval.")]
    [Min(0f)] public float intervalVariation = 0.03f;
    [Tooltip("Slowest ground speed that sounds.")]
    public float speedDeadzone = 0.15f;

    [Header("Variation")]
    [Tooltip("Lowest and highest pitch of a step.")]
    public Vector2 pitchRange = new Vector2(0.8f, 1.35f);
    [Tooltip("How much the base pitch changes from one enemy to another (1 ± this).")]
    [Range(0f, 0.3f)] public float enemyPitchVariation = 0.1f;
    [Range(0f, 1f)] public float volumeVariation = 0.35f;

    [Header("3D")]
    public float minDistance = 8f;
    public float maxDistance = 26f;

    // Steps overlap. Changing the pitch of a source also bends the step it is still playing,
    // so consecutive steps use different sources.
    const int VoiceCount = 3;
    // The level has more looping sounds than real voices. At their priority (128) or below, Unity
    // plays the steps muted. Lower number = more important.
    const int VoicePriority = 90;

    // Steps heard at once, all enemies together. More than this is noise, not legs.
    const int MaxStepsAtOnce = 5;
    static readonly float[] stepEndTimes = new float[MaxStepsAtOnce];

    EnemyMotor motor;
    AudioSource[] voices;
    int nextVoice;
    float timer;
    float basePitch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSharedSteps() => System.Array.Clear(stepEndTimes, 0, stepEndTimes.Length);

    void Awake()
    {
        motor = GetComponent<EnemyMotor>();
        basePitch = 1f + Random.Range(-enemyPitchVariation, enemyPitchVariation);

        voices = new AudioSource[VoiceCount];
        for (int i = 0; i < VoiceCount; i++)
        {
            AudioSource voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.clip = stepSound;
            voice.spatialBlend = 1f;
            voice.dopplerLevel = 0f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = minDistance;
            voice.maxDistance = maxDistance;
            voice.priority = VoicePriority;
            voices[i] = voice;
        }
    }

    void Update()
    {
        if (motor == null || stepSound == null || AudioManager.Instance == null)
            return;

        if (HitStopperManager.Frozen || !IsWalking())
            return;

        timer -= EnemyClock.deltaTime;
        if (timer > 0f)
            return;

        timer = Mathf.Max(0.03f, stepInterval + Random.Range(-intervalVariation, intervalVariation));
        PlayStep();
    }

    bool IsWalking()
    {
        return motor.controller != null && motor.controller.isGrounded
            && !motor.suppressLocomotion && !motor.IsInKnockback()
            && motor.GetSpeed() > speedDeadzone;
    }

    /// <summary>Index of a free shared step, or -1 when the maximum is already sounding.</summary>
    static int FindFreeStep()
    {
        for (int i = 0; i < stepEndTimes.Length; i++)
        {
            if (Time.unscaledTime >= stepEndTimes[i])
                return i;
        }

        return -1;
    }

    /// <summary>Too far to be heard: must not use up one of the shared steps.</summary>
    bool IsOutOfRange()
    {
        Camera cam = Camera.main; // carries the AudioListener
        return cam != null
            && (cam.transform.position - transform.position).sqrMagnitude > maxDistance * maxDistance;
    }

    void PlayStep()
    {
        if (IsOutOfRange())
            return;

        int step = FindFreeStep();
        if (step < 0)
            return;

        AudioManager manager = AudioManager.Instance;
        AudioSource voice = voices[nextVoice];
        nextVoice = (nextVoice + 1) % voices.Length;

        voice.pitch = basePitch * Random.Range(pitchRange.x, pitchRange.y);
        voice.volume = volume * (1f - Random.Range(0f, volumeVariation)) * manager.sfxVolume * manager.masterVolume;
        voice.outputAudioMixerGroup = manager.defaultMixerGroup;
        voice.Play();
        stepEndTimes[step] = Time.unscaledTime + stepSound.length / Mathf.Max(0.1f, voice.pitch);
    }
}
