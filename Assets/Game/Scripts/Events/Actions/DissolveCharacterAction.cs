using System.Collections;
using UnityEngine;

/// <summary>
/// Dissolves a scripted character with the same look as an enemy death (white tint plus
/// dither) and then deactivates it. For actors that die inside an event: real enemies
/// already do this through EnemyHealth.
/// </summary>
[System.Serializable]
public class DissolveCharacterAction : EventAction
{
    // Same range and intensity as the enemy death in EnemyHealth.
    const float DitherStart = 0.01f;
    const float DitherEnd = -1f;

    public ScriptedCharacterTarget character = new ScriptedCharacterTarget();

    [Min(0.05f)]
    public float seconds = 1f;

    [Tooltip("Brightness of the white tint while it dissolves. Enemies use 5. 0 = no tint.")]
    [Min(0f)]
    public float whiteIntensity = 5f;

    public override string DisplayName => $"Dissolve Character ({seconds:0.##}s)";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (!character.TryResolve(out Transform body, out _, out _, out string failure))
        {
            ctx?.RequestStop(failure);
            yield break;
        }

        var sprite = body.GetComponentInChildren<SpriteRenderer>();
        if (sprite == null)
        {
            ctx?.RequestStop("character has no sprite to dissolve");
            yield break;
        }

        if (!body.TryGetComponent(out EnemySpriteVisuals visuals))
            visuals = body.gameObject.AddComponent<EnemySpriteVisuals>();

        Material material = sprite.sharedMaterial;
        float livingClip = material.HasProperty(visuals.ditherProperty)
            ? material.GetFloat(visuals.ditherProperty)
            : 0.5f;

        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (body == null || (ctx != null && ctx.IsCancelled))
                break;
            visuals.SetDeathVisual(1f, Mathf.Lerp(DitherStart, DitherEnd, t / seconds), whiteIntensity);
            yield return null;
        }

        if (body == null)
            yield break;

        // Restore the normal look once hidden, so the actor can be activated again later.
        body.gameObject.SetActive(false);
        visuals.SetDeathVisual(1f, livingClip, 0f);
    }
}
