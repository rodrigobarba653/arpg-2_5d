using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Mathra.Visibility
{
    public sealed class AXVisibilityFeature : ScriptableRendererFeature
    {
        Pass pass;
        public override void Create()
        {
            pass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (!Pass.Collect(data.cameraData.camera))
                return;

            pass.ConfigureInput(Pass.AnyNeedsDepth
                ? ScriptableRenderPassInput.Depth
                : ScriptableRenderPassInput.None);
            renderer.EnqueuePass(pass);
        }

        sealed class Pass : ScriptableRenderPass
        {
            static readonly List<AXVisibility> Ready = new List<AXVisibility>(16);
            public static bool AnyNeedsDepth { get; private set; }

            public static bool Collect(Camera camera)
            {
                Ready.Clear();
                AnyNeedsDepth = false;
                if (camera == null)
                    return false;

                for (int i = 0; i < AXVisibility.Instances.Count; i++)
                {
                    AXVisibility target = AXVisibility.Instances[i];
                    if (target == null || !target.ready || target.Source != camera)
                        continue;
                    Ready.Add(target);
                    if (target.mode == AXVisibility.RevealMode.CombatSilhouette && target.depthOnlySilhouette)
                        AnyNeedsDepth = true;
                }

                return Ready.Count > 0;
            }

            sealed class Data
            {
                public List<Draw> draws;
            }

            sealed class Draw
            {
                public Material composite;
                public Material pose;
                public Mesh mesh;
                public Matrix4x4 matrix;
            }

            static readonly List<Draw> ScratchDraws = new List<Draw>(16);

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (!Collect(frame.Get<UniversalCameraData>().camera))
                    return;

                ScratchDraws.Clear();
                for (int i = 0; i < Ready.Count; i++)
                {
                    AXVisibility target = Ready[i];
                    bool pose = target.mode == AXVisibility.RevealMode.CombatSilhouette
                        || (target.mode == AXVisibility.RevealMode.Forcefield && target.UseAssist);
                    ScratchDraws.Add(new Draw
                    {
                        composite = target.mode == AXVisibility.RevealMode.CombatSilhouette
                            ? null
                            : target.composite,
                        pose = pose ? target.silhouette : null,
                        mesh = pose ? target.spriteMesh : null,
                        matrix = target.spriteMatrix,
                    });
                }

                using (var builder = graph.AddRasterRenderPass<Data>("AX visibility", out var draw))
                {
                    draw.draws = ScratchDraws;
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    if (AnyNeedsDepth)
                        builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    {
                        if (d.draws == null)
                            return;
                        for (int i = 0; i < d.draws.Count; i++)
                        {
                            Draw item = d.draws[i];
                            if (item.composite)
                                ctx.cmd.DrawProcedural(Matrix4x4.identity, item.composite, 0, MeshTopology.Triangles, 3);
                            if (item.pose && item.mesh)
                                ctx.cmd.DrawMesh(item.mesh, item.matrix, item.pose, 0, 0);
                        }
                    });
                }
            }
        }
    }
}
