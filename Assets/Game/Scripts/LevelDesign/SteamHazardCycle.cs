using System;
using System.Collections;
using System.Collections.Generic;
using TearsOfMathra;
using UnityEngine;

/// <summary>
/// Turns a steam / burn hazard on/off on a looping pattern list
/// (same idea as <see cref="ElectricHazardCycle"/>).
/// Drives <see cref="MathraSteamVent"/> emission plus damage volumes.
/// </summary>
[DisallowMultipleComponent]
public class SteamHazardCycle : MonoBehaviour
{
    [Serializable]
    public class PatternStep
    {
        [Tooltip("Seconds the steam stays ON (damaging).")]
        [Min(0.05f)]
        public float onSeconds = 4f;

        [Tooltip("Seconds the steam stays OFF (rest / cooldown).")]
        [Min(0f)]
        public float offSeconds = 4f;
    }

    [Header("Patterns")]
    [Tooltip("Played in order, then loops.")]
    public List<PatternStep> patterns = new List<PatternStep>
    {
        new PatternStep { onSeconds = 4f, offSeconds = 4f },
        new PatternStep { onSeconds = 2f, offSeconds = 8f },
    };

    [Min(0f)]
    public float startDelay = 0f;

    public bool startPowered = true;
    public bool playOnEnable = true;

    [Header("Steam vents")]
    [Tooltip("If empty, MathraSteamVent on this object / children is used.")]
    public MathraSteamVent[] vents;

    [Header("Damage")]
    [Tooltip("PlayerDamageVolume (SteamBurn) enabled only while steam is ON.")]
    public Behaviour[] damageBehaviours;

    public Collider[] damageColliders;

    [Tooltip("If true, resizes BoxColliders in Damage Colliders to match vent reach/radius.")]
    public bool syncDamageColliderToVent = true;

    [Header("Extras")]
    public GameObject[] visualRoots;
    public ParticleSystem[] particleSystems;
    public Animator[] animators;
    public string animatorBool = "IsOn";
    public bool debugLog;

    public bool IsPowered { get; private set; }
    public int CurrentPatternIndex { get; private set; }

    Coroutine loop;
    readonly List<ParticleSystem> resolvedParticles = new List<ParticleSystem>(16);
    readonly List<MathraSteamVent> resolvedVents = new List<MathraSteamVent>(4);
    static readonly int EmptyHash = 0;
    int animatorBoolHash;

    void Awake()
    {
        animatorBoolHash = string.IsNullOrEmpty(animatorBool)
            ? EmptyHash
            : Animator.StringToHash(animatorBool);
        ResolveVents();
        ResolveParticles();
        SyncColliders();
    }

    void OnEnable()
    {
        ResolveVents();
        ResolveParticles();
        SyncColliders();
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

    [ContextMenu("Stop Cycle (Steam Off)")]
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
            Debug.LogWarning($"[SteamHazardCycle] '{name}' has no patterns.", this);
            ApplyPowered(false);
            yield break;
        }

        if (startDelay > 0f)
            yield return new WaitForSeconds(startDelay);

        CurrentPatternIndex = 0;
        if (!startPowered)
            ApplyPowered(false);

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
                    $"[SteamHazardCycle] '{name}' pattern {CurrentPatternIndex}: ON {on:0.##}s → OFF {off:0.##}s",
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

        for (int i = 0; i < resolvedVents.Count; i++)
        {
            if (resolvedVents[i] != null)
                resolvedVents[i].SetPowered(powered);
        }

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
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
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

    void ResolveVents()
    {
        resolvedVents.Clear();
        if (vents != null && vents.Length > 0)
        {
            for (int i = 0; i < vents.Length; i++)
            {
                if (vents[i] != null)
                    resolvedVents.Add(vents[i]);
            }
            return;
        }

        var self = GetComponent<MathraSteamVent>();
        if (self != null)
            resolvedVents.Add(self);
        else
        {
            var found = GetComponentsInChildren<MathraSteamVent>(true);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null)
                    resolvedVents.Add(found[i]);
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

    void SyncColliders()
    {
        if (!syncDamageColliderToVent || damageColliders == null || resolvedVents.Count == 0)
            return;

        var vent = resolvedVents[0];
        if (vent == null)
            return;

        Vector3 center = Vector3.forward * (vent.reach * 0.5f);
        Vector3 size = new Vector3(vent.radius * 2f, vent.radius * 2f, vent.reach);
        for (int i = 0; i < damageColliders.Length; i++)
        {
            if (damageColliders[i] is BoxCollider box)
            {
                box.center = center;
                box.size = size;
                box.isTrigger = true;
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
