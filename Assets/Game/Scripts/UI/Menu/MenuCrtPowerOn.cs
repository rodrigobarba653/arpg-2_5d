using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Opens the menu like an old television: a bright line grows sideways, then unfolds into the
/// whole picture while the glow and the scanlines fade out. Plays every time it is enabled,
/// in unscaled time because the game is paused. The menu accepts input from the first frame.
/// PlayOff runs the same effect backwards to close it.
/// </summary>
[DisallowMultipleComponent]
public class MenuCrtPowerOn : MonoBehaviour
{
    static readonly int Glow = Shader.PropertyToID("_Glow");
    static readonly int Lines = Shader.PropertyToID("_Lines");

    // A slow frame (the first one after opening) must not skip the effect.
    const float LongestStep = 1f / 30f;

    [Tooltip("Covers the whole menu, last in the hierarchy, with a Game/UI/CrtPowerOn material.")]
    public Graphic screen;

    [Header("Timing (seconds)")]
    [Range(0.02f, 0.5f)] public float lineTime = 0.11f;
    [Range(0.05f, 1f)] public float unfoldTime = 0.2f;
    [Tooltip("How long the glow and the scanlines take to fade after the picture unfolds.")]
    [Range(0.05f, 1f)] public float settleTime = 0.3f;

    [Tooltip("How many times faster the scanlines come back when the menu closes.")]
    [Range(1f, 6f)] public float settleSpeedWhenClosing = 3f;

    [Header("Look")]
    [Tooltip("Height of the first line, as a fraction of the menu.")]
    [Range(0.001f, 0.05f)] public float lineHeight = 0.005f;
    [Range(0f, 0.1f)] public float overshoot = 0.025f;

    Material material;
    float time;
    Action onOff;

    float Total => lineTime + unfoldTime + settleTime;

    void Awake()
    {
        material = new Material(screen.material);
        screen.material = material;
    }

    void OnDestroy()
    {
        Destroy(material);
    }

    void OnEnable()
    {
        time = 0f;
        onOff = null;
        screen.raycastTarget = false;
        screen.enabled = true;
        Apply();
    }

    /// <summary>Plays the effect backwards, then calls <paramref name="done"/>.</summary>
    public void PlayOff(Action done)
    {
        onOff = done;
        // The screen covers every button: no clicks while it turns off.
        screen.raycastTarget = true;
        screen.enabled = true;
    }

    void OnDisable()
    {
        transform.localScale = Vector3.one;
    }

    void Update()
    {
        if (!screen.enabled) return;

        float step = Mathf.Min(Time.unscaledDeltaTime, LongestStep);
        if (onOff != null)
        {
            bool settling = time > lineTime + unfoldTime;
            time -= settling ? step * settleSpeedWhenClosing : step;
            Apply();
            if (time > 0f) return;

            Action done = onOff;
            onOff = null;
            done();
            return;
        }

        time += step;
        Apply();
        if (time >= Total)
        {
            time = Total;
            screen.enabled = false;
        }
    }

    void Apply()
    {
        float line = EaseOut(time / lineTime);
        float unfold = EaseOut((time - lineTime) / unfoldTime);
        float settle = Mathf.Clamp01((time - lineTime - unfoldTime) / settleTime);

        float width = Mathf.Lerp(0.02f, 1f, line);
        float height = Mathf.Lerp(lineHeight, 1f + overshoot, unfold);
        height = Mathf.Lerp(height, 1f, EaseOut(settle * 2f));
        transform.localScale = new Vector3(width, height, 1f);

        // Solid light until it starts to unfold, so the squashed menu is never seen.
        material.SetFloat(Glow, Mathf.Pow(1f - 0.75f * unfold, 1.5f) * (1f - EaseOut(settle)));
        material.SetFloat(Lines, 1f - settle);
    }

    static float EaseOut(float t)
    {
        t = 1f - Mathf.Clamp01(t);
        return 1f - t * t * t;
    }
}
