using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Modular floor pieces rarely meet at the same height, so characters bump or drop a few
/// centimetres at the joints. This builds one invisible collider that turns those small steps
/// into gentle slopes. The floor pieces themselves are not touched.
/// Run it again after moving floor pieces: the same collider is updated.
/// </summary>
public static class FloorSmoothingBuilder
{
    const string Folder = "Assets/Game/Art/Models/FloorSmoothing";
    const string ObjectName = "Floor Smoothing Collider";
    const string EnvironmentRoot = "ENVIRONMENT";

    const float Cell = 0.25f;
    const int ExpandCells = 3;
    const float ProbeUp = 0.7f;
    const float ProbeDown = 0.8f;
    const float MinStep = 0.008f;
    const float MaxStep = 0.42f;
    const float MaxQuadStep = 0.55f;
    // Points tested between two cells to find where a floor piece ends.
    const int EdgeSamples = 6;
    const float RampEndAlignment = 0.6f;
    // Slope length per metre of step height, so a higher step gets a longer slope.
    const float RunPerStep = 6f;
    const float MinRun = 0.5f;
    const float MaxRun = 2f;
    const float FlatNormal = 0.9986f;

    static readonly Vector2Int[] Sides =
    {
        new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
    };

    sealed class Node
    {
        public Vector2Int cell;
        public float height;
        public float raised;
        public Vector3 normal;
        public bool flat;
        public int vertex = -1;
    }

    [MenuItem("Tools/ARPG/Level Design/Smooth Floor Steps")]
    public static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        NavMeshTriangulation nav = NavMesh.CalculateTriangulation();
        if (nav.vertices.Length == 0)
        {
            Debug.LogWarning("[Floor Smoothing] The open scene has no baked NavMesh.");
            return;
        }

        GameObject target = FindTarget(scene);
        if (target != null)
            target.SetActive(false);
        Physics.SyncTransforms();

        var nodes = new Dictionary<Vector2Int, List<Node>>();
        SampleFloor(nav, nodes);
        int steps = RaiseLowSides(nodes);
        Mesh mesh = SaveMesh(scene.name, nodes);

        if (target == null)
            target = CreateTarget(scene);
        var collider = target.GetComponent<MeshCollider>();
        // A mesh assigned while the object is inactive is lost.
        target.SetActive(true);
        collider.sharedMesh = null;
        collider.sharedMesh = mesh;
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[Floor Smoothing] {steps} step edges smoothed, {mesh.triangles.Length / 3} triangles.", target);
    }

    static GameObject FindTarget(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != EnvironmentRoot)
                continue;
            Transform found = root.transform.Find(ObjectName);
            if (found != null)
                return found.gameObject;
        }
        return null;
    }

    static GameObject CreateTarget(Scene scene)
    {
        var target = new GameObject(ObjectName, typeof(MeshCollider));
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == EnvironmentRoot)
                target.transform.SetParent(root.transform, false);
        target.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        return target;
    }

    static void SampleFloor(NavMeshTriangulation nav, Dictionary<Vector2Int, List<Node>> nodes)
    {
        var open = new Queue<(Node node, int left)>();
        for (int i = 0; i < nav.indices.Length; i += 3)
        {
            Vector3 a = nav.vertices[nav.indices[i]];
            Vector3 b = nav.vertices[nav.indices[i + 1]];
            Vector3 c = nav.vertices[nav.indices[i + 2]];
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(area) < 1e-6f)
                continue;

            int minX = Mathf.CeilToInt(Mathf.Min(a.x, b.x, c.x) / Cell);
            int maxX = Mathf.FloorToInt(Mathf.Max(a.x, b.x, c.x) / Cell);
            int minZ = Mathf.CeilToInt(Mathf.Min(a.z, b.z, c.z) / Cell);
            int maxZ = Mathf.FloorToInt(Mathf.Max(a.z, b.z, c.z) / Cell);
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    float px = x * Cell, pz = z * Cell;
                    float v = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) / area;
                    float w = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) / area;
                    if (v < 0f || w < 0f || v + w > 1f)
                        continue;
                    float height = a.y + v * (b.y - a.y) + w * (c.y - a.y);
                    Node added = TryAdd(nodes, new Vector2Int(x, z), height);
                    if (added != null)
                        open.Enqueue((added, ExpandCells));
                }
            }
        }

        // The NavMesh stops short of the walls; characters do not.
        while (open.Count > 0)
        {
            (Node node, int left) = open.Dequeue();
            if (left == 0)
                continue;
            foreach (Vector2Int side in Sides)
            {
                Node added = TryAdd(nodes, node.cell + side, node.height);
                if (added != null)
                    open.Enqueue((added, left - 1));
            }
        }
    }

    static Node TryAdd(Dictionary<Vector2Int, List<Node>> nodes, Vector2Int cell, float near)
    {
        if (Find(nodes, cell, near, ProbeUp) != null)
            return null;

        var origin = new Vector3(cell.x * Cell, near + ProbeUp, cell.y * Cell);
        if (!ProbeFloor(origin, out RaycastHit best) || Find(nodes, cell, best.point.y, 0.05f) != null)
            return null;

        var node = new Node
        {
            cell = cell,
            height = best.point.y,
            raised = best.point.y,
            normal = best.normal,
            flat = best.normal.y >= FlatNormal,
        };
        if (!nodes.TryGetValue(cell, out List<Node> column))
            nodes.Add(cell, column = new List<Node>(1));
        column.Add(node);
        return node;
    }

    static bool ProbeFloor(Vector3 origin, out RaycastHit best)
    {
        bool found = false;
        best = default;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, Vector3.down, ProbeUp + ProbeDown,
                     Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            if ((!found || hit.distance < best.distance) && IsFloor(hit.collider))
            {
                best = hit;
                found = true;
            }
        }
        return found;
    }

    static Node Find(Dictionary<Vector2Int, List<Node>> nodes, Vector2Int cell, float height, float reach)
    {
        if (!nodes.TryGetValue(cell, out List<Node> column))
            return null;
        Node best = null;
        foreach (Node node in column)
        {
            float gap = Mathf.Abs(node.height - height);
            if (gap <= reach && (best == null || gap < Mathf.Abs(best.height - height)))
                best = node;
        }
        return best;
    }

    static bool IsFloor(Collider collider)
    {
        if (collider.attachedRigidbody != null || collider.GetComponentInParent<MovableObject>() != null)
            return false;
        for (Transform t = collider.transform.parent; t != null; t = t.parent)
            if (t.name == "Floor" || t.name == "Colliders")
                return true;
        return false;
    }

    static int RaiseLowSides(Dictionary<Vector2Int, List<Node>> nodes)
    {
        int steps = 0;
        foreach (List<Node> column in nodes.Values)
        {
            foreach (Node node in column)
            {
                // Each pair of neighbours once.
                for (int i = 0; i < Sides.Length; i += 2)
                {
                    Node other = Find(nodes, node.cell + Sides[i], node.height, MaxQuadStep);
                    if (other == null || (!node.flat && !other.flat))
                        continue;
                    if (node.flat && other.flat && Mathf.Abs(node.height - other.height) < MinStep)
                        continue;
                    if (!FindEdge(node, other, out float edge, out bool nodeIsHigh))
                        continue;

                    Node high = nodeIsHigh ? node : other;
                    Node low = nodeIsHigh ? other : node;
                    if (!low.flat || edge <= low.height || (!high.flat && !IsRampEnd(high, Sides[i])))
                        continue;
                    steps++;
                    RaiseAround(nodes, high.cell, edge, low);
                }
            }
        }
        return steps;
    }

    /// <summary>The height where the upper piece ends, which on a ramp differs from its cell height.</summary>
    static bool FindEdge(Node a, Node b, out float edge, out bool aIsHigh)
    {
        edge = 0f;
        aIsHigh = false;
        float top = Mathf.Max(a.height, b.height) + ProbeUp * 0.5f;
        float previous = a.height;
        float biggest = 0f;
        for (int i = 1; i <= EdgeSamples; i++)
        {
            float current = b.height;
            if (i < EdgeSamples)
            {
                Vector2 point = Vector2.Lerp(a.cell, b.cell, i / (float)EdgeSamples) * Cell;
                if (!ProbeFloor(new Vector3(point.x, top, point.y), out RaycastHit hit))
                    return false;
                current = hit.point.y;
            }
            float jump = Mathf.Abs(current - previous);
            if (jump > biggest)
            {
                biggest = jump;
                edge = Mathf.Max(current, previous);
                aIsHigh = previous > current;
            }
            previous = current;
        }
        // A ramp also changes height between samples: only a clear jump is a step.
        float least = a.flat && b.flat ? MinStep : 0.035f;
        return biggest >= least && biggest <= MaxStep;
    }

    /// <summary>True at the top or bottom of a ramp, false along its sides.</summary>
    static bool IsRampEnd(Node ramp, Vector2Int side)
    {
        Vector2 slope = new Vector2(ramp.normal.x, ramp.normal.z).normalized;
        return Mathf.Abs(Vector2.Dot(slope, side)) >= RampEndAlignment;
    }

    static void RaiseAround(Dictionary<Vector2Int, List<Node>> nodes, Vector2Int from, float edge, Node start)
    {
        float run = Mathf.Clamp((edge - start.height) * RunPerStep, MinRun, MaxRun);
        var visited = new HashSet<Node> { start };
        var open = new Queue<Node>();
        open.Enqueue(start);
        while (open.Count > 0)
        {
            Node node = open.Dequeue();
            float step = edge - node.height;
            float distance = Vector2Int.Distance(node.cell, from) * Cell - Cell;
            float target = edge - step * Mathf.Clamp01(distance / run);
            node.raised = Mathf.Max(node.raised, target);
            foreach (Vector2Int side in Sides)
            {
                Node next = Find(nodes, node.cell + side, node.height, MaxStep);
                if (next == null || !next.flat || next.height >= edge || edge - next.height > MaxStep
                    || Vector2Int.Distance(next.cell, from) * Cell - Cell >= run || !visited.Add(next))
                    continue;
                open.Enqueue(next);
            }
        }
    }

    static Mesh SaveMesh(string sceneName, Dictionary<Vector2Int, List<Node>> nodes)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var quad = new Node[4];
        foreach (List<Node> column in nodes.Values)
        {
            foreach (Node node in column)
            {
                quad[0] = node;
                quad[1] = Find(nodes, node.cell + new Vector2Int(0, 1), node.height, MaxQuadStep);
                quad[2] = Find(nodes, node.cell + new Vector2Int(1, 1), node.height, MaxQuadStep);
                quad[3] = Find(nodes, node.cell + new Vector2Int(1, 0), node.height, MaxQuadStep);
                AddTriangle(quad[0], quad[1], quad[2], vertices, triangles);
                AddTriangle(quad[0], quad[2], quad[3], vertices, triangles);
            }
        }

        Directory.CreateDirectory(Folder);
        string path = $"{Folder}/{sceneName}_FloorSmoothing.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = mesh == null;
        if (isNew)
            mesh = new Mesh();
        mesh.Clear();
        mesh.name = $"{sceneName}_FloorSmoothing";
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (isNew)
            AssetDatabase.CreateAsset(mesh, path);
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        return mesh;
    }

    static void AddTriangle(Node a, Node b, Node c, List<Vector3> vertices, List<int> triangles)
    {
        if (a == null || b == null || c == null)
            return;
        if (a.raised <= a.height && b.raised <= b.height && c.raised <= c.height)
            return;
        triangles.Add(Vertex(a, vertices));
        triangles.Add(Vertex(b, vertices));
        triangles.Add(Vertex(c, vertices));
    }

    static int Vertex(Node node, List<Vector3> vertices)
    {
        if (node.vertex < 0)
        {
            node.vertex = vertices.Count;
            vertices.Add(new Vector3(node.cell.x * Cell, node.raised, node.cell.y * Cell));
        }
        return node.vertex;
    }
}
