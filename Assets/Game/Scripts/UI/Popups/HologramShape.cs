using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds small shapes for the Game/HologramGrid shader, which draws a line at every whole UV
/// and uses the vertex color as line strength (rgb) and light between the lines (alpha).
/// </summary>
public sealed class HologramShape
{
    const int PinSegments = 24;

    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<Color> colors = new List<Color>();
    readonly List<int> triangles = new List<int>();
    Color light;

    public void Begin(float fill)
    {
        vertices.Clear();
        uvs.Clear();
        colors.Clear();
        triangles.Clear();
        light = new Color(1f, 1f, 1f, fill);
    }

    public void Apply(Mesh mesh)
    {
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }

    /// <summary>Square bar between two points.</summary>
    public void AddBar(Vector3 a, Vector3 b, float width)
    {
        Axes(b - a, out Vector3 along, out Vector3 side, out Vector3 up);
        side *= width * 0.5f;
        up *= width * 0.5f;
        Vector3 middle = (a + b) * 0.5f;
        float cells = Mathf.Max(1f, Mathf.Round(Vector3.Distance(a, b) / width));

        Vector3[] corners = { -side - up, side - up, side + up, -side + up };
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = corners[i], q = corners[(i + 1) % 4];
            AddQuad(a + p, a + q, b + q, b + p, 1f, cells, p + q);
        }
        AddQuad(a + corners[0], a + corners[1], a + corners[2], a + corners[3], 1f, 1f, -along);
        AddQuad(b + corners[0], b + corners[1], b + corners[2], b + corners[3], 1f, 1f, along);
    }

    /// <summary>Pyramid with its tip on a point.</summary>
    public void AddArrow(Vector3 tip, Vector3 direction, float size)
    {
        Axes(direction, out Vector3 along, out Vector3 side, out Vector3 up);
        Vector3 back = tip - along * size;
        side *= size * 0.45f;
        up *= size * 0.45f;

        Vector3[] corners = { -side - up, side - up, side + up, -side + up };
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = back + corners[i], q = back + corners[(i + 1) % 4];
            Vector3 outward = corners[i] + corners[(i + 1) % 4];
            Vector3 half = (p + q) * 0.5f;
            // In two halves, so that both long edges are lines.
            AddTriangle(p, half, tip, new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), outward);
            AddTriangle(q, half, tip, new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), outward);
        }
        AddQuad(back + corners[0], back + corners[1], back + corners[2], back + corners[3], 2f, 2f, -along);
    }

    /// <summary>Map pin with a hole, standing on the origin and facing Z.</summary>
    public void AddPin(float height)
    {
        float radius = height * 0.33f;
        Vector3 center = Vector3.up * (height - radius);
        Vector3 depth = Vector3.forward * (radius * 0.35f);
        // The sides leave the circle where they touch it on their way to the tip.
        float touch = Mathf.Acos(radius / (height - radius));

        for (int i = 0; i < PinSegments; i++)
        {
            float t0 = (float)i / PinSegments, t1 = (float)(i + 1) / PinSegments;
            Vector3 outer0 = PinEdge(t0, center, radius, touch), outer1 = PinEdge(t1, center, radius, touch);
            Vector3 inner0 = center + (outer0 - center).normalized * (radius * 0.42f);
            Vector3 inner1 = center + (outer1 - center).normalized * (radius * 0.42f);
            // One line across every three segments.
            float u0 = i / 3f, u1 = (i + 1) / 3f;
            Vector3 outward = (outer0 + outer1) * 0.5f - center;

            AddStrip(outer0 + depth, outer1 + depth, inner1 + depth, inner0 + depth, u0, u1, 2f, depth);
            AddStrip(outer0 - depth, outer1 - depth, inner1 - depth, inner0 - depth, u0, u1, 2f, -depth);
            AddStrip(outer0 - depth, outer1 - depth, outer1 + depth, outer0 + depth, u0, u1, 1f, outward);
            AddStrip(inner0 - depth, inner1 - depth, inner1 + depth, inner0 + depth, u0, u1, 1f, -outward);
        }
    }

    // From the tip, around the head and back to the tip.
    static Vector3 PinEdge(float t, Vector3 center, float radius, float touch)
    {
        const float SidePart = 0.125f;
        float down = -Mathf.PI * 0.5f;
        if (t <= SidePart)
            return Vector3.Lerp(Vector3.zero, OnCircle(down + touch, center, radius), t / SidePart);
        if (t >= 1f - SidePart)
            return Vector3.Lerp(Vector3.zero, OnCircle(down - touch, center, radius), (1f - t) / SidePart);
        float around = (t - SidePart) / (1f - 2f * SidePart);
        return OnCircle(Mathf.Lerp(down + touch, down + 2f * Mathf.PI - touch, around), center, radius);
    }

    static Vector3 OnCircle(float radians, Vector3 center, float radius) =>
        center + new Vector3(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;

    static void Axes(Vector3 direction, out Vector3 along, out Vector3 side, out Vector3 up)
    {
        along = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;
        side = Vector3.Cross(Mathf.Abs(along.y) > 0.99f ? Vector3.forward : Vector3.up, along).normalized;
        up = Vector3.Cross(along, side);
    }

    void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u, float v, Vector3 outward) =>
        AddStrip(a, b, c, d, 0f, u, v, outward);

    void AddStrip(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v, Vector3 outward)
    {
        AddTriangle(a, b, c, new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, v), outward);
        AddTriangle(a, c, d, new Vector2(u0, 0f), new Vector2(u1, v), new Vector2(u0, v), outward);
    }

    void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector3 outward)
    {
        // Unity's front faces are clockwise.
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;
        int first = vertices.Count;
        vertices.Add(a);
        vertices.Add(flip ? c : b);
        vertices.Add(flip ? b : c);
        uvs.Add(uvA);
        uvs.Add(flip ? uvC : uvB);
        uvs.Add(flip ? uvB : uvC);
        for (int i = 0; i < 3; i++)
        {
            colors.Add(light);
            triangles.Add(first + i);
        }
    }
}
