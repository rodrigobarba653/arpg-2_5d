using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Full screen picture or turning 3D model over the blurred, darkened game image.
/// It does not pause the world or read input; dialogue boxes draw above it.
/// The look lives in the prefab Resources/ImageViewPanel. Opened by <see cref="ShowImageAction"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed class ImageViewPanel : MonoBehaviour
{
    const string ResourcesName = "ImageViewPanel";
    const float FieldOfView = 25f;
    static readonly int FadeId = Shader.PropertyToID("_Fade");

    struct Part
    {
        public Mesh mesh;
        public Matrix4x4 matrix;
        public Material[] materials;
    }

    [Tooltip("Plate with the UI blur material of the menu.")]
    [SerializeField] Image background;
    [SerializeField] CanvasGroup content;
    [SerializeField] Image picture;
    [SerializeField] RawImage modelView;
    [SerializeField] MapAnnotationLayer annotationLayer;

    readonly List<Part> parts = new List<Part>();
    readonly List<Material> materialCopies = new List<Material>();
    Bounds modelBounds;
    Material backgroundMaterial;
    RenderTexture target;
    CommandBuffer commands;
    float secondsPerTurn;
    float tilt;
    float zoom;
    float angle;
    float alpha;
    float goal = 1f;

    public float FadeSeconds { get; private set; }
    public bool IsFading => !Mathf.Approximately(alpha, goal);

    public static ImageViewPanel Open(ShowImageAction settings)
    {
        var prefab = Resources.Load<ImageViewPanel>(ResourcesName);
        if (prefab == null)
        {
            Debug.LogError($"[ImageViewPanel] Missing Resources/{ResourcesName} prefab.");
            return null;
        }

        var panel = Instantiate(prefab);
        panel.Setup(settings);
        return panel;
    }

    public void Close(float fadeSeconds)
    {
        FadeSeconds = fadeSeconds;
        goal = 0f;
        if (fadeSeconds <= 0f)
            Destroy(gameObject);
    }

    void Setup(ShowImageAction settings)
    {
        FadeSeconds = settings.fadeSeconds;
        secondsPerTurn = settings.secondsPerTurn;
        angle = settings.startAngle;
        tilt = settings.tiltDegrees;
        zoom = Mathf.Max(0.1f, settings.zoom);

        backgroundMaterial = new Material(background.material);
        background.material = backgroundMaterial;

        bool hasModel = settings.model != null && CollectParts(settings.model);
        modelView.enabled = hasModel;
        picture.enabled = !hasModel && settings.image != null;
        picture.sprite = settings.image;
        if (hasModel)
            CreateTarget();
        if (annotationLayer != null)
        {
            annotationLayer.gameObject.SetActive(hasModel);
            if (hasModel)
                annotationLayer.Setup(settings.annotations, materialCopies);
        }

        ApplyAlpha(FadeSeconds > 0f ? 0f : 1f);
    }

    void OnDestroy()
    {
        if (backgroundMaterial != null)
            Destroy(backgroundMaterial);
        foreach (Material copy in materialCopies)
            Destroy(copy);
        if (target != null)
        {
            target.Release();
            Destroy(target);
        }
        commands?.Release();
    }

    void LateUpdate()
    {
        if (IsFading)
        {
            float step = FadeSeconds > 0f ? Time.unscaledDeltaTime / FadeSeconds : 1f;
            ApplyAlpha(Mathf.MoveTowards(alpha, goal, step));
            if (goal <= 0f && alpha <= 0f)
            {
                Destroy(gameObject);
                return;
            }
        }

        if (target == null)
            return;
        if (secondsPerTurn > 0f)
            angle = Mathf.Repeat(angle + 360f * Time.unscaledDeltaTime / secondsPerTurn, 360f);
        DrawModel();
    }

    void ApplyAlpha(float value)
    {
        alpha = value;
        backgroundMaterial.SetFloat(FadeId, value);
        content.alpha = value;
    }

    bool CollectParts(GameObject model)
    {
        Matrix4x4 toModel = model.transform.worldToLocalMatrix;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            var source = filter.GetComponent<MeshRenderer>();
            if (source == null || !source.enabled || filter.sharedMesh == null)
                continue;

            var part = new Part
            {
                mesh = filter.sharedMesh,
                matrix = toModel * filter.transform.localToWorldMatrix,
                materials = CopyMaterials(source.sharedMaterials),
            };
            Bounds bounds = GeometryUtility.CalculateBounds(Corners(part.mesh.bounds), part.matrix);
            if (parts.Count == 0)
                modelBounds = bounds;
            else
                modelBounds.Encapsulate(bounds);
            parts.Add(part);
        }

        return parts.Count > 0;
    }

    // The annotations paint on them, and the same map can be in the level.
    Material[] CopyMaterials(Material[] source)
    {
        var copies = new Material[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == null)
                continue;
            copies[i] = new Material(source[i]);
            materialCopies.Add(copies[i]);
        }
        return copies;
    }

    static Vector3[] Corners(Bounds bounds)
    {
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corners[i] = bounds.center + Vector3.Scale(bounds.extents,
                new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
        return corners;
    }

    void CreateTarget()
    {
        Vector2 size = modelView.rectTransform.rect.size;
        target = new RenderTexture(Mathf.Max(1, (int)size.x), Mathf.Max(1, (int)size.y), 24)
        {
            name = "ImageViewPanel Model",
            antiAliasing = 4,
        };
        modelView.texture = target;
        commands = new CommandBuffer { name = "ImageViewPanel Model" };
    }

    // Drawn by hand, without a camera: nothing of the level can appear in the picture
    // and the model never exists in the scene.
    void DrawModel()
    {
        float aspect = (float)target.width / target.height;
        float tanHalf = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
        float radius = new Vector2(modelBounds.extents.x, modelBounds.extents.z).magnitude;
        float sin = Mathf.Sin(tilt * Mathf.Deg2Rad);
        float cos = Mathf.Cos(tilt * Mathf.Deg2Rad);

        // Far enough for the model to fit at any angle of its turn.
        float halfHeight = radius * sin + modelBounds.extents.y * cos;
        float distance = Mathf.Max(radius / (tanHalf * aspect), halfHeight / tanHalf) + radius * cos;
        float depth = radius + modelBounds.extents.y;

        Quaternion look = Quaternion.Euler(tilt, 0f, 0f);
        Matrix4x4 eye = Matrix4x4.TRS(look * Vector3.back * distance, look, new Vector3(1f, 1f, -1f));
        Matrix4x4 projection = Matrix4x4.Perspective(
            2f * Mathf.Atan(tanHalf / zoom) * Mathf.Rad2Deg, aspect,
            Mathf.Max(0.01f, distance - depth), distance + depth);
        Matrix4x4 turn = Matrix4x4.Rotate(Quaternion.Euler(0f, angle, 0f))
                         * Matrix4x4.Translate(-modelBounds.center);

        if (annotationLayer != null)
            annotationLayer.Refresh(projection * eye.inverse * turn, angle);

        commands.Clear();
        commands.SetRenderTarget(target);
        commands.ClearRenderTarget(true, true, Color.clear);
        commands.SetViewProjectionMatrices(eye.inverse, projection);
        foreach (Part part in parts)
        {
            int count = Mathf.Min(part.mesh.subMeshCount, part.materials.Length);
            for (int i = 0; i < count; i++)
            {
                if (part.materials[i] != null)
                    commands.DrawMesh(part.mesh, turn * part.matrix, part.materials[i], i, 0);
            }
        }
        if (annotationLayer != null)
            annotationLayer.Draw(commands, turn);
        Graphics.ExecuteCommandBuffer(commands);
    }
}
