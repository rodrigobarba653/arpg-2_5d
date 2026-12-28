using UnityEngine;
using ROQUE.ElectroDome;

/// <summary>
/// Shared Thunder Punch combat data. Feel (hitbox, CFX placement, knockback)
/// is edited on the <see cref="ThunderPunch"/> component.
/// </summary>
[CreateAssetMenu(menuName = "TOM/Skills/Thunder Punch", fileName = "ThunderPunch")]
public class ThunderPunchConfig : ScriptableObject
{
    [Header("Animation")]
    [Tooltip("Animator state name (blend tree state).")]
    public string animatorStateName = "ThunderPunch";

    [Tooltip("How long movement stays locked. 0 = use the animation clip length.")]
    [Min(0f)]
    public float durationOverride = 0f;

    [Header("VFX profile (optional overrides)")]
    [Tooltip("Optional. Leave empty to use JYN Thunder God V2 Resonance from Resources.")]
    public RoqueElectroDomeProfile profileOverride;

    [Tooltip("Optional. Leave empty to use High V2 from Resources.")]
    public RoqueElectroDomeQuality qualityOverride;

    [Header("Damage")]
    [Tooltip("Flat damage dealt by Thunder Punch.")]
    [Min(0)]
    public int damage = 30;

    [Tooltip("If on, uses equipped weapon damage instead of the flat damage above.")]
    public bool useWeaponDamage;

    [Header("Cost")]
    [Tooltip("MP spent when Thunder Punch starts. 2.5 with 10 MP = 4 casts.")]
    [Min(0f)]
    public float manaCost = 2.5f;
}
