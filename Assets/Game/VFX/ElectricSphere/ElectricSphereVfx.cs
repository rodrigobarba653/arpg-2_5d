using UnityEngine;

/// <summary>
/// Electrocution: lightning that runs over an invisible sphere and sometimes jumps through
/// it, from one point of the surface to another. The bolts and a faint rim are the only
/// thing drawn, in one mesh rebuilt every frame. Loops until the object is destroyed.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class ElectricSphereVfx : MonoBehaviour
{
    const int Points = 16;

    [Min(0.01f)] public float radius = 1.9f;

    [Header("Lightning")]
    [Tooltip("Bolts that run over the surface. Each new one starts where the last one ended.")]
    [Range(1, 24)] public int surfaceBolts = 13;
    [Tooltip("Bolts that cross the inside, between two points of the surface.")]
    [Range(0, 12)] public int crossingBolts = 5;
    [Tooltip("Seconds a bolt takes to travel its path.")]
    public Vector2 travelTime = new Vector2(0.22f, 0.45f);
    [Tooltip("Part of the path that is lit at the same time.")]
    [Range(0.1f, 1f)] public float length = 0.9f;
    [Min(0.001f)] public float width = 0.3f;
    [Tooltip("How far the bolts zigzag, as a fraction of the radius.")]
    [Range(0f, 0.4f)] public float jaggedness = 0.13f;
    [Tooltip("Times per second the zigzag changes.")]
    [Range(1f, 60f)] public float jitterRate = 22f;

    [Header("Sphere")]
    [Tooltip("Brightness of the outline. 0 = only lightning.")]
    [Range(0f, 1f)] public float rim = 0.05f;
    [Tooltip("Seconds it takes to grow to full size.")]
    [Min(0f)] public float growTime = 0.08f;

    [Header("Light (optional)")]
    public Light glow;

    struct Bolt
    {
        public Vector3 from, to, bend;
        public float time, duration, brightness;
        public bool crossing;
    }

    Mesh mesh;
    Bolt[] bolts;
    Vector2[] zigzag;
    Vector3[] path;
    Vector3[] vertices;
    Vector3[] uvs;
    Color32[] colors;
    float age;
    float nextJitter;
    float glowIntensity;
    Camera view;

    void Awake()
    {
        bolts = new Bolt[surfaceBolts + crossingBolts];
        zigzag = new Vector2[bolts.Length * Points];
        path = new Vector3[Points];

        int vertexCount = bolts.Length * Points * 2 + 4;
        vertices = new Vector3[vertexCount];
        uvs = new Vector3[vertexCount];
        colors = new Color32[vertexCount];

        for (int i = 0; i < bolts.Length; i++)
        {
            bolts[i].crossing = i >= surfaceBolts;
            bolts[i].to = Random.onUnitSphere;
            Launch(ref bolts[i]);
            // Out of step from the start, so they do not blink together.
            bolts[i].time = Random.value * bolts[i].duration;
        }

        BuildMesh(vertexCount);

        if (glow != null)
            glowIntensity = glow.intensity;
    }

    void OnDestroy()
    {
        Destroy(mesh);
    }

    void BuildMesh(int vertexCount)
    {
        var triangles = new int[bolts.Length * (Points - 1) * 6 + 6];
        int t = 0;
        for (int b = 0; b < bolts.Length; b++)
        {
            for (int p = 0; p < Points; p++)
            {
                int v = (b * Points + p) * 2;
                uvs[v] = new Vector3(-1f, 0f, 0f);
                uvs[v + 1] = new Vector3(1f, 0f, 0f);
                if (p < Points - 1)
                    t = AddQuad(triangles, t, v);
            }
        }

        int corner = vertexCount - 4;
        uvs[corner] = new Vector3(-1f, -1f, 1f);
        uvs[corner + 1] = new Vector3(1f, -1f, 1f);
        uvs[corner + 2] = new Vector3(-1f, 1f, 1f);
        uvs[corner + 3] = new Vector3(1f, 1f, 1f);
        AddQuad(triangles, t, corner);

        mesh = new Mesh { name = "Electric Sphere" };
        mesh.MarkDynamic();
        mesh.vertices = vertices;
        mesh.SetUVs(0, uvs);
        mesh.triangles = triangles;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 2.6f);
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    static int AddQuad(int[] triangles, int t, int v)
    {
        triangles[t++] = v;
        triangles[t++] = v + 1;
        triangles[t++] = v + 2;
        triangles[t++] = v + 2;
        triangles[t++] = v + 1;
        triangles[t++] = v + 3;
        return t;
    }

    void LateUpdate()
    {
        if (view == null)
            view = Camera.main;
        if (view == null)
            return;

        age += Time.deltaTime;
        if (age >= nextJitter)
        {
            nextJitter = age + 1f / jitterRate;
            for (int i = 0; i < zigzag.Length; i++)
                zigzag[i] = Random.insideUnitCircle;
            if (glow != null)
                glow.intensity = glowIntensity * Random.Range(0.55f, 1f);
        }

        float size = radius * (growTime > 0f ? Mathf.SmoothStep(0.35f, 1f, age / growTime) : 1f);
        Vector3 eye = transform.InverseTransformPoint(view.transform.position);

        for (int i = 0; i < bolts.Length; i++)
        {
            bolts[i].time += Time.deltaTime;
            if (bolts[i].time >= bolts[i].duration)
                Launch(ref bolts[i]);
            DrawBolt(i, size, eye);
        }

        DrawRim(size, eye);

        mesh.vertices = vertices;
        mesh.colors32 = colors;
    }

    static void Launch(ref Bolt bolt, float minAngle, float maxAngle, Vector2 travel)
    {
        bolt.from = bolt.to;
        Vector3 axis = Vector3.Cross(bolt.from, Random.onUnitSphere).normalized;
        bolt.to = Quaternion.AngleAxis(Random.Range(minAngle, maxAngle), axis) * bolt.from;
        bolt.bend = Random.insideUnitSphere;
        bolt.duration = Random.Range(travel.x, travel.y);
        bolt.brightness = Random.Range(0.65f, 1f);
        bolt.time = 0f;
    }

    void Launch(ref Bolt bolt)
    {
        // Under 150 degrees, a bolt that crosses the inside keeps away from the center.
        if (bolt.crossing)
            Launch(ref bolt, 90f, 145f, travelTime * 0.7f);
        else
            Launch(ref bolt, 50f, 140f, travelTime);
    }

    void DrawBolt(int index, float size, Vector3 eye)
    {
        Bolt bolt = bolts[index];
        // The lit part enters at one end of the path and leaves by the other.
        float head = bolt.time / bolt.duration * (1f + length);
        float start = Mathf.Clamp01(head - length);
        float end = Mathf.Clamp01(head);

        for (int p = 0; p < Points; p++)
        {
            float along = Mathf.Lerp(start, end, p / (Points - 1f));
            Vector3 point = bolt.crossing
                ? Vector3.Lerp(bolt.from, bolt.to, along) + bolt.bend * (0.25f * Mathf.Sin(along * Mathf.PI))
                : Vector3.Slerp(bolt.from, bolt.to, along);

            // Both ends touch the surface, and a short bolt zigzags less than a long one.
            float loose = Mathf.Min(1f, Mathf.Min(along, 1f - along) * 8f) * Mathf.Clamp01((end - start) * 1.6f);
            Vector3 side = Vector3.Cross(point, bolt.to - bolt.from).normalized;
            Vector2 offset = zigzag[index * Points + p] * (jaggedness * loose);
            path[p] = (point + side * offset.x + point.normalized * (offset.y * 0.4f)) * size;
        }

        for (int p = 0; p < Points; p++)
        {
            Vector3 forward = path[Mathf.Min(p + 1, Points - 1)] - path[Mathf.Max(p - 1, 0)];
            Vector3 toEye = (eye - path[p]).normalized;
            Vector3 across = Vector3.Cross(forward, toEye).normalized;

            float taper = Mathf.Sin((p + 0.5f) / Points * Mathf.PI);
            // The far side is dimmer and thinner: it gives the sphere its volume.
            float near = bolt.crossing
                ? 0.8f
                : Mathf.Lerp(0.3f, 1f, Vector3.Dot(path[p].normalized, eye.normalized) * 0.5f + 0.5f);
            Vector3 half = across * (width * 0.5f * near * (0.35f + 0.65f * taper));

            int v = (index * Points + p) * 2;
            vertices[v] = path[p] - half;
            vertices[v + 1] = path[p] + half;
            var color = new Color32(255, 255, 255, (byte)(255f * bolt.brightness * near * Mathf.Sqrt(taper)));
            colors[v] = color;
            colors[v + 1] = color;
        }
    }

    void DrawRim(float size, Vector3 eye)
    {
        Quaternion facing = Quaternion.LookRotation(eye, transform.InverseTransformDirection(view.transform.up));
        Vector3 right = facing * Vector3.right * size;
        Vector3 up = facing * Vector3.up * size;
        var color = new Color32(255, 255, 255, (byte)(255f * rim));

        int corner = vertices.Length - 4;
        vertices[corner] = -right - up;
        vertices[corner + 1] = right - up;
        vertices[corner + 2] = -right + up;
        vertices[corner + 3] = right + up;
        for (int i = 0; i < 4; i++)
            colors[corner + i] = color;
    }
}
