using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Keeps a spawned effect visible when a wall or a prop stands between it and the camera, as
/// AXVisibility does with the characters. Call <see cref="Apply"/> right after Instantiate.
/// The hidden pixels are drawn in a second pass with the effect's own materials, before post
/// processing, so bloom is the same on both parts.
/// </summary>
[DisallowMultipleComponent]
public class VfxSeeThrough : MonoBehaviour
{
    /// <summary>Rendering layer that marks the renderers for the extra pass. No light uses it.</summary>
    const uint SeeThroughLayer = 1u << 30;

    static readonly List<VfxSeeThrough> Active = new List<VfxSeeThrough>();
    static readonly List<Renderer> Scratch = new List<Renderer>();
    static readonly float[] ProbeHeights = { 0.4f, 1.1f };
    static HiddenPass pass;
    static int occluderMask = -1;

    bool hidden;

    public static void Apply(GameObject vfx)
    {
        if (vfx != null && !vfx.TryGetComponent<VfxSeeThrough>(out _))
            vfx.AddComponent<VfxSeeThrough>();
    }

    void OnEnable()
    {
        if (Active.Count == 0)
            RenderPipelineManager.beginCameraRendering += Enqueue;
        Active.Add(this);
    }

    void OnDisable()
    {
        Active.Remove(this);
        if (Active.Count == 0)
            RenderPipelineManager.beginCameraRendering -= Enqueue;
        hidden = false;
    }

    void LateUpdate()
    {
        // Only while something is in front: otherwise the parts under the floor would show too.
        hidden = IsHidden(Camera.main);

        // Every frame: some effects create their renderers after they start.
        GetComponentsInChildren(true, Scratch);
        for (int i = 0; i < Scratch.Count; i++)
        {
            uint mask = Scratch[i].renderingLayerMask;
            uint wanted = hidden ? mask | SeeThroughLayer : mask & ~SeeThroughLayer;
            if (mask != wanted)
                Scratch[i].renderingLayerMask = wanted;
        }
    }

    bool IsHidden(Camera camera)
    {
        if (camera == null)
            return false;

        if (occluderMask == -1)
            occluderMask = ~LayerMask.GetMask("Player", "Player2", "Enemy", "Ignore Raycast", "Water", "UI");

        Vector3 eye = camera.transform.position;
        for (int i = 0; i < ProbeHeights.Length; i++)
        {
            Vector3 point = transform.position + Vector3.up * ProbeHeights[i];
            if (Physics.Linecast(eye, point, occluderMask, QueryTriggerInteraction.Ignore))
                return true;
        }

        return false;
    }

    static void Enqueue(ScriptableRenderContext context, Camera camera)
    {
        if (camera.cameraType != CameraType.Game || camera != Camera.main)
            return;

        bool any = false;
        for (int i = 0; i < Active.Count && !any; i++)
            any = Active[i].hidden;
        if (!any)
            return;

        if (pass == null)
            pass = new HiddenPass();
        camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
    }

#if UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        RenderPipelineManager.beginCameraRendering -= Enqueue;
        Active.Clear();
        pass = null;
        occluderMask = -1;
    }
#endif

    /// <summary>Draws the marked renderers only where the scene covers them.</summary>
    sealed class HiddenPass : ScriptableRenderPass
    {
        static readonly int DepthTexture = Shader.PropertyToID("_CameraDepthTexture");
        static readonly List<ShaderTagId> Tags = new List<ShaderTagId>
        {
            new ShaderTagId("SRPDefaultUnlit"),
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly"),
        };

        sealed class PassData
        {
            public RendererListHandle list;
            public TextureHandle far;
            public TextureHandle depth;
        }

        public HiddenPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            var rendering = frame.Get<UniversalRenderingData>();
            var cameraData = frame.Get<UniversalCameraData>();
            var lights = frame.Get<UniversalLightData>();

            using (var builder = graph.AddRasterRenderPass<PassData>("VFX see-through", out var data))
            {
                DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(
                    Tags, rendering, cameraData, lights, SortingCriteria.CommonTransparent);
                var filtering = new FilteringSettings(RenderQueueRange.all, -1, SeeThroughLayer);
                var state = new RenderStateBlock(RenderStateMask.Depth)
                {
                    depthState = new DepthState(false, CompareFunction.Greater),
                };

                var states = new Unity.Collections.NativeArray<RenderStateBlock>(1, Unity.Collections.Allocator.Temp);
                var tagValues = new Unity.Collections.NativeArray<ShaderTagId>(1, Unity.Collections.Allocator.Temp);
                states[0] = state;
                tagValues[0] = ShaderTagId.none;
                var parameters = new RendererListParams(rendering.cullResults, drawing, filtering)
                {
                    stateBlocks = states,
                    tagValues = tagValues,
                    isPassTagName = false,
                };
                data.list = graph.CreateRendererList(parameters);
                states.Dispose();
                tagValues.Dispose();

                builder.UseRendererList(data.list);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);

                // Soft particles fade out against the wall in front of them. For this pass the
                // depth texture says that everything is far away.
                data.depth = resources.cameraDepthTexture;
                data.far = SystemInfo.usesReversedZBuffer
                    ? graph.defaultResources.blackTexture
                    : graph.defaultResources.whiteTexture;
                if (data.depth.IsValid())
                {
                    builder.UseTexture(data.depth, AccessFlags.Read);
                    builder.UseTexture(data.far, AccessFlags.Read);
                    builder.AllowGlobalStateModification(true);
                }

                builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
                {
                    bool swap = d.depth.IsValid();
                    if (swap)
                        ctx.cmd.SetGlobalTexture(DepthTexture, d.far);
                    ctx.cmd.DrawRendererList(d.list);
                    if (swap)
                        ctx.cmd.SetGlobalTexture(DepthTexture, d.depth);
                });
            }
        }
    }
}
