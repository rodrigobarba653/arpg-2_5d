using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Multiplies a character's sprite by a color: black = silhouette in the shadows,
/// white = normal. Give it seconds to fade from the current tint. Cancelling the event
/// returns the character to normal.
/// </summary>
[System.Serializable]
public class TintCharacterAction : EventAction
{
    public ScriptedCharacterTarget character = new ScriptedCharacterTarget();

    [Tooltip("Black = silhouette. White = normal look.")]
    public Color color = Color.black;

    [Min(0f)]
    public float seconds;

    readonly List<SpriteRenderer> sprites = new List<SpriteRenderer>(4);

    public override string DisplayName =>
        $"Tint Character (#{ColorUtility.ToHtmlStringRGB(color)}, {seconds:0.##}s)";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (!character.TryResolve(out Transform body, out _, out _, out string failure))
        {
            ctx?.RequestStop(failure);
            yield break;
        }

        CollectBodySprites(body);
        if (sprites.Count == 0)
        {
            ctx?.RequestStop("character has no animated sprite to tint");
            yield break;
        }

        Color from = sprites[0].color;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (ctx != null && ctx.IsCancelled)
                yield break;
            Apply(Color.Lerp(from, color, t / seconds));
            yield return null;
        }

        Apply(color);
    }

    public override void Cancel(EventContext ctx) => Apply(Color.white);

    /// <summary>Only the animated body and the player's weapon: shadows, icons and effects keep their color.</summary>
    void CollectBodySprites(Transform body)
    {
        sprites.Clear();
        foreach (var animator in body.GetComponentsInChildren<Animator>())
        {
            var sprite = animator.GetComponent<SpriteRenderer>();
            if (sprite != null)
                sprites.Add(sprite);
        }

        var combat = body.GetComponent<PlayerCombatController>();
        if (combat != null && combat.WeaponSprite != null && !sprites.Contains(combat.WeaponSprite))
            sprites.Add(combat.WeaponSprite);
    }

    void Apply(Color value)
    {
        for (int i = 0; i < sprites.Count; i++)
        {
            if (sprites[i] == null)
                continue;
            value.a = sprites[i].color.a;
            sprites[i].color = value;
        }
    }
}
