using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns an electric hazard on/off on a looping pattern list.
/// Wires damage volumes (e.g. <see cref="PlayerDamageVolume"/>) and electricity visuals
/// (GameObjects / ParticleSystems / Animators) to the same active state.
/// </summary>
[DisallowMultipleComponent]
public class ElectricHazardCycle : MonoBehaviour
{
    [Serializable]
    public class PatternStep
    {
        [Tooltip("Seconds the electricity stays ON.")]
        [Min(0.05f)]
        public float onSeconds = 4f;

        [Tooltip("Seconds the electricity stays OFF (rest / cooldown).")]
        [Min(0f)]
        public float offSeconds = 4f;
    }

    [Header("Patterns")]
    [Tooltip("Played in order, then loops. Example: 4s on / 4s off, then 2s on / 8s off.")]
    public List<PatternStep> patterns = new List<PatternStep>
    {
        new PatternStep { onSeconds = 4f, offSeconds = 4f },
        new PatternStep { onSeconds = 2f, offSeconds = 8f },
    };

    [Tooltip("Delay before the first ON pulse after enable.")]
    [Min(0f)]
    public float startDelay = 0f;

    [Tooltip("If true, begins in the ON state of pattern[0]. If false, waits startDelay then starts ON.")]
    public bool startPowered = true;

    [Tooltip("Run automatically OnEnable.")]
    public bool playOnEnable = true;

    [Header("Damage")]
    [Tooltip("PlayerDamageVolume (or any Behaviour) enabled only while electricity is ON.")]
    public Behaviour[] damageBehaviours;

    [Tooltip("Colliders enabled only while electricity is ON (usually the damage triggers).")]
    public Collider[] damageColliders;

    [Header("Electricity visuals")]
    [Tooltip("Roots toggled with SetActive while ON (ray VFX hierarchies, meshes, etc.).")]
    public GameObject[] visualRoots;

    [Tooltip("Optional. If empty, ParticleSystems under Visual Roots are collected on Awake.")]
    public ParticleSystem[] particleSystems;

    [Tooltip("Animators driven by Animator Bool while ON.")]
    public Animator[] animators;

    [Tooltip("Bool parameter set true while electricity is ON.")]
    public string animatorBool = "IsOn";

    [Header("Debug")]
    public bool debugLog;

    public bool IsPowered { get; private set; }
    public int CurrentPatternIndex { get; private set; }

    Coroutine loop;
    readonly List<ParticleSystem> resolvedParticles = new List<ParticleSystem>(16);
    static readonly int EmptyHash = 0;
    int animatorBoolHash;

    void Awake()
    {
        animatorBoolHash = string.IsNullOrEmpty(animatorBool)
            ? EmptyHash
            : Animator.StringToHash(animatorBool);
        ResolveParticles();
    }

    void OnEnable()
    {
        // Prefab FX under Visual Roots may finish loading after Awake.
        ResolveParticles();
        if (playOnEnable)
            StartCycle();
    }

    void OnDisable()
    {
        StopCycle(setPowered: false);
    }

    [ContextMenu("Start Cycle")]
    public void StartCycle()
    {
        if (!isActiveAndEnabled)
            return;
        if (loop != null)
            StopCoroutine(loop);
        loop = StartCoroutine(RunCycle());
    }

    [ContextMenu("Stop Cycle (Power Off)")]
    public void StopCycle()
    {
        StopCycle(setPowered: false);
    }

    void StopCycle(bool setPowered)
    {
        if (loop != null)
        {
            StopCoroutine(loop);
            loop = null;
        }
        ApplyPowered(setPowered);
    }

    IEnumerator RunCycle()
    {
        if (patterns == null || patterns.Count == 0)
        {
            Debug.LogWarning($"[ElectricHazardCycle] '{name}' has no patterns.", this);
            ApplyPowered(false);
            yield break;
        }

        if (startDelay > 0f)
            yield return new WaitForSeconds(startDelay);

        CurrentPatternIndex = 0;
        if (!startPowered)
        {
            ApplyPowered(false);
            // Jump straight into first pattern's ON after an optional cold start.
        }

        while (enabled)
        {
            PatternStep step = patterns[CurrentPatternIndex];
            if (step == null)
            {
                CurrentPatternIndex = (CurrentPatternIndex + 1) % patterns.Count;
                continue;
            }

            float on = Mathf.Max(0.05f, step.onSeconds);
            float off = Mathf.Max(0f, step.offSeconds);

            if (debugLog)
            {
                Debug.Log(
                    $"[ElectricHazardCycle] '{name}' pattern {CurrentPatternIndex}: ON {on:0.##}s → OFF {off:0.##}s",
                    this);
            }

            ApplyPowered(true);
            yield return new WaitForSeconds(on);

            ApplyPowered(false);
            if (off > 0f)
                yield return new WaitForSeconds(off);

            CurrentPatternIndex = (CurrentPatternIndex + 1) % patterns.Count;
        }
    }

    void ApplyPowered(bool powered)
    {
        IsPowered = powered;

        if (damageBehaviours != null)
        {
            for (int i = 0; i < damageBehaviours.Length; i++)
            {
                if (damageBehaviours[i] != null)
                    damageBehaviours[i].enabled = powered;
            }
        }

        if (damageColliders != null)
        {
            for (int i = 0; i < damageColliders.Length; i++)
            {
                if (damageColliders[i] != null)
                    damageColliders[i].enabled = powered;
            }
        }

        if (visualRoots != null)
        {
            for (int i = 0; i < visualRoots.Length; i++)
            {
                if (visualRoots[i] != null && visualRoots[i].activeSelf != powered)
                    visualRoots[i].SetActive(powered);
            }
        }

        for (int i = 0; i < resolvedParticles.Count; i++)
        {
            var ps = resolvedParticles[i];
            if (ps == null)
                continue;
            if (powered)
            {
                if (!ps.isPlaying)
                    ps.Play(true);
            }
            else
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        if (animators != null && animatorBoolHash != EmptyHash)
        {
            for (int i = 0; i < animators.Length; i++)
            {
                var anim = animators[i];
                if (anim == null)
                    continue;
                anim.SetBool(animatorBoolHash, powered);
            }
        }
    }

    void ResolveParticles()
    {
        resolvedParticles.Clear();
        if (particleSystems != null && particleSystems.Length > 0)
        {
            for (int i = 0; i < particleSystems.Length; i++)
            {
                if (particleSystems[i] != null)
                    resolvedParticles.Add(particleSystems[i]);
            }
            return;
        }

        if (visualRoots == null)
            return;

        for (int i = 0; i < visualRoots.Length; i++)
        {
            var root = visualRoots[i];
            if (root == null)
                continue;
            var found = root.GetComponentsInChildren<ParticleSystem>(true);
            for (int p = 0; p < found.Length; p++)
            {
                if (found[p] != null)
                    resolvedParticles.Add(found[p]);
            }
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (patterns == null)
            patterns = new List<PatternStep>();
        for (int i = 0; i < patterns.Count; i++)
        {
            if (patterns[i] == null)
                patterns[i] = new PatternStep();
            patterns[i].onSeconds = Mathf.Max(0.05f, patterns[i].onSeconds);
            patterns[i].offSeconds = Mathf.Max(0f, patterns[i].offSeconds);
        }
    }
#endif
}
