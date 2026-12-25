using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Keeps a small blurred copy of the finished game image for UI that uses the
/// "Game/UI/BlurPanel" shader. Works while it is enabled; needs no renderer feature.
/// </summary>
[DisallowMultipleComponent]
public class UiBackgroundBlur : MonoBehaviour
{
    static readonly int BlurTexture = Shader.PropertyToID("_UIBackgroundBlur");
    static readonly int BlurScreen = Shader.PropertyToID("_UIBackgroundBlurScreen");

    [Tooltip("Material with the Hidden/Game/UI/BackgroundBlur shader.")]
    public Material blurMaterial;

    [Tooltip("The copy is this many times smaller than the screen. Higher = more blur, cheaper.")]
    [Range(4, 16)] public int downsample = 8;

    [Range(1, 4)] public int iterations = 2;

    RectTransform canvasRect;
    BlurPass pass;

    void Awake()
    {
        canvasRect = GetComponentInParent<Canvas>().rootCanvas.transform as RectTransform;
    }

    void OnEnable()
    {
        pass = new BlurPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        Shader.SetGlobalVector(BlurScreen, Vector4.zero);
        Shader.SetGlobalTexture(BlurTexture, Texture2D.blackTexture);
        pass.Dispose();
        pass = null;
    }

    void OnBeginCamera(ScriptableRenderContext context, Camera view)
    {
        if (blurMaterial == null || view.cameraType != CameraType.Game || view != Camera.main)
            return;

        // The shader turns canvas positions into screen coordinates with this.
        // Zero = there is no blurred image yet.
        Vector2 size = canvasRect.rect.size;
        Shader.SetGlobalVector(BlurScreen, pass.HasImage && size.x > 0f && size.y > 0f
            ? new Vector4(1f / size.x, 1f / size.y, 1f, 0f)
            : Vector4.zero);

        pass.Setup(blurMaterial, downsample, iterations);
        view.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
    }

    sealed class BlurPass : ScriptableRenderPass
    {
        const int Shrink = 0;
        const int Horizontal = 1;
        const int Vertical = 2;

        Material material;
        int downsample;
        int iterations;
        // Kept between frames: the overlay UI is drawn after the render graph ends.
        RTHandle result;

        public bool HasImage { get; private set; }

        public void Setup(Material blur, int shrinkBy, int rounds)
        {
            material = blur;
            downsample = shrinkBy;
            iterations = rounds;
        }

        public void Dispose()
        {
            result?.Release();
            result = null;
            HasImage = false;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer)
                return;

            TextureHandle source = resources.activeColorTexture;
            RenderTextureDescriptor camera = frame.Get<UniversalCameraData>().cameraTargetDescriptor;

            var small = new RenderTextureDescriptor(
                Mathf.Max(1, camera.width / downsample), Mathf.Max(1, camera.height / downsample),
                RenderTextureFormat.ARGB32, 0) { sRGB = true };
            var half = small;
            half.width = Mathf.Max(1, camera.width / 4);
            half.height = Mathf.Max(1, camera.height / 4);

            RenderingUtils.ReAllocateHandleIfNeeded(ref result, small, FilterMode.Bilinear,
                TextureWrapMode.Clamp, name: "_UIBackgroundBlur");
            Shader.SetGlobalTexture(BlurTexture, result);

            TextureHandle output = graph.ImportTexture(result);
            TextureHandle shrunk = UniversalRenderer.CreateRenderGraphTexture(graph, half, "_UIBlurShrunk", false, FilterMode.Bilinear);
            TextureHandle swap = UniversalRenderer.CreateRenderGraphTexture(graph, small, "_UIBlurSwap", false, FilterMode.Bilinear);

            Blit(graph, source, shrunk, Shrink);
            Blit(graph, shrunk, output, Shrink);
            for (int i = 0; i < iterations; i++)
            {
                Blit(graph, output, swap, Horizontal);
                Blit(graph, swap, output, Vertical);
            }

            HasImage = true;
        }

        void Blit(RenderGraph graph, TextureHandle from, TextureHandle to, int shaderPass)
        {
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(from, to, material, shaderPass),
                "UI background blur");
        }
    }
}
