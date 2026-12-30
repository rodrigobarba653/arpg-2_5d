using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>Something drawn over the 3D map of <see cref="ShowImageAction"/>.</summary>
[Serializable]
public class MapAnnotation
{
    public enum Kind
    {
        /// <summary>Pin with a label on the first point. Color is for the pin.</summary>
        Pin = 0,
        /// <summary>Paints the map around the first point. One per map.</summary>
        Area = 1,
        /// <summary>Dashed line with an arrow through all the points.</summary>
        Route = 2,
    }

    public Kind kind = Kind.Pin;

    [Tooltip("Places of the level. A level map has the size of the level, so scene objects can be used as they are.")]
    public List<Transform> points = new List<Transform>();

    public string label = "";
    public Color color = Color.white;

    [Tooltip("Area only. Metres of level painted around the point.")]
    [Min(0f)] public float radius = 14f;

    [Tooltip("Seconds it takes to appear. A route is drawn from its first point to the last.")]
    [Min(0f)] public float seconds = 0.4f;

    [Tooltip("Appears when this dialogue shows the line below. Empty = as soon as the map opens.")]
    public DialogueAsset dialogue;

    [Tooltip("Node id of the line, such as line_1.")]
    public string lineId = "line_1";

    [Tooltip("If this WorldState flag is on when the map opens, it is already drawn.")]
    public string alreadyDrawnFlag = "";
}

/// <summary>
/// Draws the <see cref="MapAnnotation"/>s of the map shown by <see cref="ImageViewPanel"/>.
/// Pins and routes are solid shapes of the same hologram grid as the map, drawn with it.
/// This graphic, over the picture and with its same size, only holds the labels and their plates.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class MapAnnotationLayer : MaskableGraphic
{
    static readonly int AreaId = Shader.PropertyToID("_Area");
    static readonly int AreaColorId = Shader.PropertyToID("_AreaColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int LineWidthId = Shader.PropertyToID("_LineWidth");
    static readonly int SolidId = Shader.PropertyToID("_Solid");
    static readonly int CullId = Shader.PropertyToID("_Cull");

    sealed class Item
    {
        public MapAnnotation data;
        public Vector3[] points;
        public bool shown;
        public float progress;
        public RectTransform label;
        public TMP_Text text;
        public Material material;
        public Mesh mesh;
        public Matrix4x4 place = Matrix4x4.identity;
    }

    [Tooltip("Text of a pin. Copied for each pin; its own object stays off.")]
    [SerializeField] RectTransform labelTemplate;

    [Tooltip("Dark plate behind the text of a pin.")]
    [SerializeField] Color plateColor = new Color(0.08f, 0.02f, 0.05f, 0.85f);
    [SerializeField] Vector2 platePadding = new Vector2(14f, 9f);

    [Header("Hologram")]
    [Tooltip("How much pins and routes hide the map behind them.")]
    [SerializeField, Range(0f, 1f)] float solid = 0.8f;
    [SerializeField, Range(0.5f, 4f)] float gridLineWidth = 1.6f;
    [Tooltip("Light between the lines.")]
    [SerializeField, Range(0f, 1f)] float fill = 0.45f;

    [Header("Sizes (metres of level)")]
    [SerializeField] float pinHeight = 18f;
    [Tooltip("Degrees the pin swings to each side.")]
    [SerializeField] float pinSwing = 35f;
    [SerializeField] float lineWidth = 2.2f;
    [SerializeField] float arrowSize = 9f;
    [SerializeField] float dashLength = 4.4f;
    [SerializeField] float gapLength = 2.6f;
    [SerializeField] float flowSpeed = 4f;

    readonly List<Item> items = new List<Item>();
    readonly HologramShape shape = new HologramShape();
    List<Material> mapMaterials;
    Matrix4x4 toClip;
    float flow;

    /// <param name="materials">Copies owned by the picture; the painted area is set on them.</param>
    public void Setup(List<MapAnnotation> annotations, List<Material> materials)
    {
        mapMaterials = materials;
        foreach (MapAnnotation data in annotations)
        {
            if (data == null)
                continue;
            var points = new List<Vector3>();
            foreach (Transform point in data.points)
                if (point != null)
                    points.Add(point.position);
            if (points.Count == 0)
                continue;

            var item = new Item { data = data, points = points.ToArray() };
            if (!string.IsNullOrEmpty(data.alreadyDrawnFlag) && WorldState.GetFlag(data.alreadyDrawnFlag))
            {
                item.shown = true;
                item.progress = 1f;
            }
            if (data.kind != MapAnnotation.Kind.Area && materials.Count > 0)
                CreateShape(item);
            if (data.kind == MapAnnotation.Kind.Pin)
                CreateLabel(item);
            items.Add(item);
        }
    }

    /// <param name="modelToClip">From the map's own space to the picture.</param>
    /// <param name="mapAngle">Turn of the map, so the pins can keep facing the camera.</param>
    public void Refresh(Matrix4x4 modelToClip, float mapAngle)
    {
        toClip = modelToClip;
        flow += Time.unscaledDeltaTime * flowSpeed;
        foreach (Item item in items)
        {
            if (!item.shown)
                item.shown = ShouldAppear(item.data);
            if (item.shown && item.progress < 1f)
                item.progress = item.data.seconds > 0f
                    ? Mathf.MoveTowards(item.progress, 1f, Time.unscaledDeltaTime / item.data.seconds)
                    : 1f;

            switch (item.data.kind)
            {
                case MapAnnotation.Kind.Pin:
                    PlacePin(item, mapAngle);
                    break;
                case MapAnnotation.Kind.Area:
                    PaintArea(item);
                    break;
                case MapAnnotation.Kind.Route:
                    if (item.shown && item.mesh != null && item.points.Length > 1)
                        BuildRoute(item);
                    break;
            }
        }
        SetVerticesDirty();
    }

    /// <summary>Adds the pins and routes to the picture of the map, over it.</summary>
    public void Draw(CommandBuffer commands, Matrix4x4 turn)
    {
        DrawKind(commands, turn, MapAnnotation.Kind.Route);
        DrawKind(commands, turn, MapAnnotation.Kind.Pin);
    }

    void DrawKind(CommandBuffer commands, Matrix4x4 turn, MapAnnotation.Kind kind)
    {
        foreach (Item item in items)
            if (item.data.kind == kind && item.shown && item.mesh != null)
                commands.DrawMesh(item.mesh, turn * item.place, item.material, 0, 0);
    }

    static bool ShouldAppear(MapAnnotation data)
    {
        if (data.dialogue == null)
            return true;
        DialogueService service = DialogueService.Instance;
        DialogueSession session = service != null ? service.InteractiveSession : null;
        return session != null && !session.IsFinished && session.Asset == data.dialogue
               && session.CurrentLineId == data.lineId;
    }

    void CreateShape(Item item)
    {
        item.material = new Material(mapMaterials[0]);
        // _Color is HDR in the shader, so Unity does not convert it to linear by itself.
        item.material.SetColor(ColorId, item.data.color.linear);
        item.material.SetColor(AreaColorId, Color.clear);
        item.material.SetFloat(LineWidthId, gridLineWidth);
        item.material.SetFloat(SolidId, solid);
        item.material.SetFloat(CullId, (float)CullMode.Back);

        item.mesh = new Mesh { name = "Map Annotation" };
        item.mesh.MarkDynamic();
        if (item.data.kind == MapAnnotation.Kind.Pin)
        {
            shape.Begin(fill);
            shape.AddPin(pinHeight);
            shape.Apply(item.mesh);
        }
    }

    void CreateLabel(Item item)
    {
        if (labelTemplate == null || string.IsNullOrEmpty(item.data.label))
            return;
        item.label = Instantiate(labelTemplate, transform);
        item.text = item.label.GetComponent<TMP_Text>();
        item.text.text = item.data.label;
        item.label.gameObject.SetActive(false);
    }

    void PlacePin(Item item, float mapAngle)
    {
        // Grows a little past its size and settles.
        float t = item.progress - 1f;
        float size = 1f + 2.7f * t * t * t + 1.7f * t * t;
        float yaw = Mathf.Sin(Time.unscaledTime * 1.4f) * pinSwing - mapAngle;
        item.place = Matrix4x4.TRS(item.points[0], Quaternion.Euler(0f, yaw, 0f), Vector3.one * size);

        if (item.label == null)
            return;
        item.label.gameObject.SetActive(item.shown);
        if (item.shown)
            item.label.localPosition = ToPicture(item.points[0] + Vector3.up * pinHeight * size)
                                       + Vector2.up * (platePadding.y + 8f);
    }

    void PaintArea(Item item)
    {
        Vector4 area = item.points[0];
        area.w = item.data.radius;
        Color paint = item.data.color;
        paint.a = item.progress * (0.8f + 0.2f * Mathf.Cos(Time.unscaledTime * 4f));
        foreach (Material map in mapMaterials)
        {
            map.SetVector(AreaId, area);
            map.SetColor(AreaColorId, paint);
        }
    }

    void BuildRoute(Item item)
    {
        float total = 0f;
        for (int i = 1; i < item.points.Length; i++)
            total += Vector3.Distance(item.points[i - 1], item.points[i]);
        float drawn = total * item.progress;

        shape.Begin(fill);
        // The dashes run toward the arrow, and stop where it begins.
        float step = dashLength + gapLength;
        float offset = Mathf.Repeat(flow, step) - step;
        float lineEnd = drawn - arrowSize;
        float start = 0f;
        for (int i = 1; i < item.points.Length && start < drawn; i++)
        {
            Vector3 a = item.points[i - 1], b = item.points[i];
            float length = Mathf.Max(Vector3.Distance(a, b), 0.001f);
            float end = Mathf.Min(start + length, lineEnd);
            for (float dash = offset + Mathf.Floor((start - offset) / step) * step; dash < end; dash += step)
            {
                float from = Mathf.Max(dash, start), to = Mathf.Min(dash + dashLength, end);
                if (to - from > 0.05f)
                    shape.AddBar(Vector3.Lerp(a, b, (from - start) / length),
                        Vector3.Lerp(a, b, (to - start) / length), lineWidth);
            }

            // The last one always has it: rounding can leave the sum just under the total.
            if (start + length >= drawn || i == item.points.Length - 1)
                shape.AddArrow(Vector3.Lerp(a, b, (drawn - start) / length), b - a, arrowSize);
            start += length;
        }
        shape.Apply(item.mesh);
    }

    Vector2 ToPicture(Vector3 point)
    {
        Vector4 clip = toClip * new Vector4(point.x, point.y, point.z, 1f);
        Rect rect = rectTransform.rect;
        return new Vector2(
            Mathf.LerpUnclamped(rect.xMin, rect.xMax, clip.x / clip.w * 0.5f + 0.5f),
            Mathf.LerpUnclamped(rect.yMin, rect.yMax, clip.y / clip.w * 0.5f + 0.5f));
    }

    // This mesh is behind its children: the plates stay under the texts.
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        foreach (Item item in items)
            if (item.shown && item.text != null)
                AddPlate(mesh, item);
    }

    void AddPlate(VertexHelper mesh, Item item)
    {
        Bounds text = item.text.textBounds;
        if (text.size.x <= 0f || text.size.x > 10000f)
            return;
        Vector2 at = item.label.localPosition;
        Vector2 min = at + (Vector2)text.min - platePadding, max = at + (Vector2)text.max + platePadding;
        int first = mesh.currentVertCount;
        mesh.AddVert(min, plateColor, Vector2.zero);
        mesh.AddVert(new Vector2(min.x, max.y), plateColor, Vector2.zero);
        mesh.AddVert(max, plateColor, Vector2.zero);
        mesh.AddVert(new Vector2(max.x, min.y), plateColor, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }

    protected override void OnDestroy()
    {
        foreach (Item item in items)
        {
            if (item.material != null)
                Destroy(item.material);
            if (item.mesh != null)
                Destroy(item.mesh);
        }
        base.OnDestroy();
    }
}
