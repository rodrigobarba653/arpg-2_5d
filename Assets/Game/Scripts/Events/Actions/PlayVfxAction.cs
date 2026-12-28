using System.Collections;
using UnityEngine;

/// <summary>
/// Spawns an effect prefab at a character or a scene Transform and removes it after a while.
/// Does not wait for the effect. Use it for impacts, dust or sparks inside a cutscene.
/// </summary>
[System.Serializable]
public class PlayVfxAction : EventAction
{
    public GameObject prefab;

    [Tooltip("Where to spawn it. Empty = at the character below.")]
    public Transform at;

    [Tooltip("Used when At is empty.")]
    public ScriptedCharacterTarget character = new ScriptedCharacterTarget();

    [Tooltip("World offset added to the spawn point.")]
    public Vector3 offset;

    [Tooltip("World direction the effect points to. Y is ignored. Zero keeps the prefab rotation.")]
    public Vector3 worldDirection = Vector3.zero;

    [Tooltip("Scale multiplier. 1 is the prefab's own size.")]
    [Min(0.01f)]
    public float scale = 1f;

    [Tooltip("Seconds before the spawned effect is destroyed.")]
    [Min(0.05f)]
    public float lifetime = 2f;

    public override string DisplayName => $"Play VFX ({(prefab != null ? prefab.name : "?")})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (prefab == null)
        {
            ctx?.RequestStop("Play VFX has no prefab");
            yield break;
        }

        Transform origin = at;
        if (origin == null && !character.TryResolve(out origin, out _, out _, out string failure))
        {
            ctx?.RequestStop(failure);
            yield break;
        }

        Vector3 flat = new Vector3(worldDirection.x, 0f, worldDirection.z);
        Quaternion rotation = prefab.transform.rotation;
        if (flat.sqrMagnitude > 0.0001f)
            rotation = Quaternion.LookRotation(flat, Vector3.up) * rotation;

        GameObject vfx = Object.Instantiate(prefab, origin.position + offset, rotation);
        vfx.transform.localScale = prefab.transform.localScale * scale;
        HitStopVfx.Arm(vfx, lifetime);
        ctx?.Log($"Play VFX '{prefab.name}'.");
    }
}
