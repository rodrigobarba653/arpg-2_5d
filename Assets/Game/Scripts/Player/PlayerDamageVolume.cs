using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Trigger collider that hits the player the same way enemies do:
/// <see cref="PlayerHealth.TakeDamage"/> → hurt anim + knockback + damage lock.
/// Add to any GameObject with a Collider (Is Trigger = on).
/// </summary>
[RequireComponent(typeof(Collider))]
public class PlayerDamageVolume : MonoBehaviour
{
    [Tooltip("Damage dealt each hit. Same path as enemy melee/projectiles.")]
    public int damage = 1;

    [Tooltip("Normal = usual Hit anim. Electrocute / SteamBurn = status pose + VFX (reusable with enemies).")]
    public DamageType damageType = DamageType.Normal;

    [Tooltip("Heavy hits interrupt Thunder Punch armor.")]
    public bool isHeavy;

    [Tooltip("Seconds before the same player can be hit again by this volume.")]
    public float hitCooldown = 0.45f;

    [Tooltip("Only hurt the active party member (matches enemy hitboxes).")]
    public bool activePartyOnly = true;

    [Tooltip("Push direction. AwayFromVolume = from this transform toward the player.")]
    public KnockbackMode knockbackMode = KnockbackMode.AwayFromVolume;

    [Tooltip("Used when Knockback Mode is FixedDirection (world-space, Y ignored).")]
    public Vector3 fixedKnockbackDirection = Vector3.back;

    public enum KnockbackMode
    {
        AwayFromVolume,
        FixedDirection
    }

    readonly Dictionary<int, float> nextHitTime = new Dictionary<int, float>(4);

    void Reset()
    {
        var col = GetComponent<Collider>();
        if (col != null)
            col.isTrigger = true;
    }

    void OnTriggerEnter(Collider other) => TryHit(other);

    void OnTriggerStay(Collider other) => TryHit(other);

    void TryHit(Collider other)
    {
        if (other == null || damage <= 0)
            return;

        PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
        if (health == null)
            return;

        if (activePartyOnly && Party.Active != null && health != Party.Active)
            return;

        int id = health.GetInstanceID();
        if (nextHitTime.TryGetValue(id, out float readyAt) && Time.time < readyAt)
            return;

        Vector3 dir = ResolveKnockbackDir(health.transform.position);
        health.TakeDamage(damage, dir, damageType, isHeavy);
        nextHitTime[id] = Time.time + Mathf.Max(0.05f, hitCooldown);
    }

    Vector3 ResolveKnockbackDir(Vector3 playerPos)
    {
        if (knockbackMode == KnockbackMode.FixedDirection)
        {
            Vector3 fixedDir = fixedKnockbackDirection;
            fixedDir.y = 0f;
            if (fixedDir.sqrMagnitude > 0.0001f)
                return fixedDir.normalized;
        }

        Vector3 away = playerPos - transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            away = -transform.forward;
        return away.normalized;
    }
}
