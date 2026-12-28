using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The life container next to the bars. Its liquid stands at current / max health, moves to a
/// new level smoothly and shakes when it drops.
/// </summary>
[DisallowMultipleComponent]
public class HealthOrbWidget : MonoBehaviour
{
    const float ReferenceHeight = 1080f;

    static readonly int LevelId = Shader.PropertyToID("_Level");
    static readonly int SloshId = Shader.PropertyToID("_Slosh");

    [Tooltip("Image with a Game/UI/OrbLiquid material.")]
    public Image liquid;

    [Tooltip("Seconds the liquid takes to reach a new level.")]
    [Min(0.01f)] public float moveTime = 0.45f;

    [Tooltip("Seconds the liquid keeps shaking after a hit.")]
    [Min(0.01f)] public float sloshTime = 1.1f;

    [Tooltip("Share of the life that has to be lost at once for the strongest shake.")]
    [Range(0.01f, 1f)] public float strongHit = 0.2f;

    RectTransform canvasRect;
    Material material;
    float level;
    float target;
    float velocity;
    float slosh;
    bool hasLevel;

    void Awake()
    {
        canvasRect = GetComponentInParent<Canvas>().rootCanvas.transform as RectTransform;
        material = new Material(liquid.material);
        liquid.material = material;
        Apply();
    }

    void OnDestroy()
    {
        Destroy(material);
    }

    public void SetValues(float current, float max)
    {
        float amount = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        if (!hasLevel)
        {
            hasLevel = true;
            level = target = amount;
            return;
        }

        if (amount < target)
            slosh = Mathf.Max(slosh, Mathf.Lerp(0.35f, 1f, (target - amount) / strongHit));
        target = amount;
    }

    /// <summary>Empties it when no character is bound.</summary>
    public void Clear()
    {
        hasLevel = false;
        level = target = velocity = slosh = 0f;
    }

    void Update()
    {
        // The HUD canvas works in pixels: keep the same size on every resolution.
        transform.localScale = Vector3.one * (canvasRect.rect.height / ReferenceHeight);

        float dt = Time.unscaledDeltaTime;
        level = Mathf.SmoothDamp(level, target, ref velocity, moveTime * 0.4f, Mathf.Infinity, dt);
        if (Mathf.Abs(level - target) < 0.001f)
            level = target;
        slosh = Mathf.MoveTowards(slosh, 0f, dt / sloshTime);
        Apply();
    }

    void Apply()
    {
        material.SetFloat(LevelId, level);
        material.SetFloat(SloshId, slosh);
    }
}
