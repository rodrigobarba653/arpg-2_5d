using System;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Temporarily shortens Cinemachine Lens far clip (and optionally URP shadow
/// distance) so horizon shots do not render the whole level.
/// Must write the vcam Lens — the Brain overwrites Camera.farClipPlane every frame.
/// Pair Apply with Restore.
/// </summary>
[Serializable]
public class CameraFarClipAction : EventAction
{
    public enum TuneMode
    {
        Apply = 0,
        Restore = 1,
    }

    public TuneMode mode = TuneMode.Apply;

    [Tooltip("Far clip while applied. Ignored on Restore.")]
    [Min(5f)]
    public float farClip = 80f;

    [Tooltip("Also shorten URP shadow distance while applied (big CPU/GPU win on horizon shots).")]
    public bool alsoShortenShadows = true;

    [Tooltip("URP shadow distance while applied. Ignored on Restore / when Also Shorten Shadows is off.")]
    [Min(5f)]
    public float shadowDistance = 25f;

    [Min(0f)]
    public float blendSeconds = 0.35f;

    static float baselineFar = -1f;
    static float baselineShadow = -1f;
    static bool hasBaseline;
    static bool hasShadowBaseline;

    public override string DisplayName =>
        mode == TuneMode.Restore
            ? $"Camera Far Clip Restore ({blendSeconds:0.##}s)"
            : $"Camera Far Clip → {farClip:0.#} ({blendSeconds:0.##}s)";

    public override IEnumerator Execute(EventContext ctx)
    {
        CinemachineCamera vcam = ResolveVcam();
        Camera cam = ResolveLiveCamera();
        if (vcam == null && cam == null)
        {
            ctx?.RequestStop("Camera Far Clip: no live Cinemachine / Camera.");
            yield break;
        }

        if (mode == TuneMode.Apply)
        {
            if (!hasBaseline)
            {
                baselineFar = ReadFar(vcam, cam);
                hasBaseline = true;
            }

            if (alsoShortenShadows)
                CaptureShadowBaseline();

            float targetFar = Mathf.Max(5f, farClip);
            float targetShadow = alsoShortenShadows ? Mathf.Max(5f, shadowDistance) : -1f;
            ctx?.Log(
                alsoShortenShadows
                    ? $"Camera far clip → {targetFar:0.#}, shadows → {targetShadow:0.#}."
                    : $"Camera far clip → {targetFar:0.#}.");

            yield return Blend(vcam, cam, ReadFar(vcam, cam), targetFar, ReadShadow(), targetShadow, blendSeconds, ctx);
        }
        else
        {
            if (!hasBaseline)
            {
                ctx?.Log("Camera far clip restore skipped (no baseline).");
                yield break;
            }

            float targetFar = baselineFar;
            float targetShadow = hasShadowBaseline ? baselineShadow : -1f;
            ctx?.Log($"Camera far clip restore → {targetFar:0.#}.");
            yield return Blend(vcam, cam, ReadFar(vcam, cam), targetFar, ReadShadow(), targetShadow, blendSeconds, ctx);

            hasBaseline = false;
            baselineFar = -1f;
            hasShadowBaseline = false;
            baselineShadow = -1f;
        }
    }

    public override void Cancel(EventContext ctx)
    {
        if (!hasBaseline && !hasShadowBaseline)
            return;

        CinemachineCamera vcam = ResolveVcam();
        Camera cam = ResolveLiveCamera();
        if (hasBaseline)
            WriteFar(vcam, cam, baselineFar);
        if (hasShadowBaseline)
            WriteShadow(baselineShadow);

        hasBaseline = false;
        baselineFar = -1f;
        hasShadowBaseline = false;
        baselineShadow = -1f;
    }

    static IEnumerator Blend(
        CinemachineCamera vcam,
        Camera cam,
        float fromFar,
        float toFar,
        float fromShadow,
        float toShadow,
        float seconds,
        EventContext ctx)
    {
        bool blendShadow = toShadow > 0f && fromShadow > 0f;

        if (seconds <= 0.0001f)
        {
            WriteFar(vcam, cam, toFar);
            if (blendShadow)
                WriteShadow(toShadow);
            yield break;
        }

        float t = 0f;
        while (t < seconds)
        {
            if (ctx != null && ctx.IsCancelled)
                yield break;

            // Re-resolve — Brain / gameplay cam can change mid-blend.
            vcam = ResolveVcam() ?? vcam;
            cam = ResolveLiveCamera() ?? cam;

            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / seconds);
            u = u * u * (3f - 2f * u);
            WriteFar(vcam, cam, Mathf.LerpUnclamped(fromFar, toFar, u));
            if (blendShadow)
                WriteShadow(Mathf.LerpUnclamped(fromShadow, toShadow, u));
            yield return null;
        }

        vcam = ResolveVcam() ?? vcam;
        cam = ResolveLiveCamera() ?? cam;
        WriteFar(vcam, cam, toFar);
        if (blendShadow)
            WriteShadow(toShadow);
    }

    static float ReadFar(CinemachineCamera vcam, Camera cam)
    {
        if (vcam != null)
            return Mathf.Max(1f, vcam.Lens.FarClipPlane);
        if (cam != null)
            return Mathf.Max(1f, cam.farClipPlane);
        return 1000f;
    }

    static void WriteFar(CinemachineCamera vcam, Camera cam, float far)
    {
        far = Mathf.Max(1f, far);

        // DoorCenter softens gameplay follow — write that lens first.
        // Also stamp the live Brain vcam and both director slots so a blend
        // mid-shot cannot leave a stale FarClipPlane.
        var director = CameraDirector.Ensure();
        if (director != null)
        {
            WriteLensFar(director.GameplayCamera, far);
            WriteLensFar(director.EventCamera, far);
        }

        WriteLensFar(vcam, far);

        int count = CinemachineBrain.ActiveBrainCount;
        for (int i = 0; i < count; i++)
        {
            CinemachineBrain brain = CinemachineBrain.GetActiveBrain(i);
            if (brain?.ActiveVirtualCamera is CinemachineCamera live)
                WriteLensFar(live, far);
        }

        if (cam != null)
            cam.farClipPlane = far;
    }

    static void WriteLensFar(CinemachineCamera vcam, float far)
    {
        if (vcam == null)
            return;
        var lens = vcam.Lens;
        if (Mathf.Approximately(lens.FarClipPlane, far))
            return;
        lens.FarClipPlane = far;
        vcam.Lens = lens;
    }

    static void CaptureShadowBaseline()
    {
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null)
            return;

        if (!hasShadowBaseline)
        {
            baselineShadow = urp.shadowDistance;
            hasShadowBaseline = true;
        }
    }

    static float ReadShadow()
    {
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        return urp != null ? urp.shadowDistance : -1f;
    }

    static void WriteShadow(float distance)
    {
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null || distance <= 0f)
            return;
        urp.shadowDistance = distance;
    }

    static CinemachineCamera ResolveVcam()
    {
        // Prefer the live Brain vcam (whatever is actually driving the lens).
        int count = CinemachineBrain.ActiveBrainCount;
        for (int i = 0; i < count; i++)
        {
            CinemachineBrain brain = CinemachineBrain.GetActiveBrain(i);
            if (brain == null)
                continue;
            if (brain.ActiveVirtualCamera is CinemachineCamera live)
                return live;
        }

        var director = CameraDirector.Ensure();
        if (director != null)
        {
            // DoorCenter uses GameplayFollowOffset — gameplay lens is the fallback.
            if (director.GameplayCamera != null)
                return director.GameplayCamera;
            if (director.EventCamera != null)
                return director.EventCamera;
        }

        return null;
    }

    static Camera ResolveLiveCamera()
    {
        int count = CinemachineBrain.ActiveBrainCount;
        for (int i = 0; i < count; i++)
        {
            CinemachineBrain brain = CinemachineBrain.GetActiveBrain(i);
            if (brain != null && brain.OutputCamera != null)
                return brain.OutputCamera;
        }

        return Camera.main;
    }
}
