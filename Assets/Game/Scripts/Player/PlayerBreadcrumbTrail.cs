using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Dense player footstep trail: ~2 crumbs/sec, max 20 (oldest dropped).
/// Enemies follow by sequence id (oldest→newest), starting near last-seen.
/// </summary>
[DisallowMultipleComponent]
public class PlayerBreadcrumbTrail : MonoBehaviour
{
    public static PlayerBreadcrumbTrail Instance { get; private set; }

    /// <summary>Bump when recommended defaults change — migrates old Inspector values once.</summary>
    const int CurrentSettingsVersion = 3;
    const int DefaultCapacity = 20;
    const float DefaultInterval = 0.5f; // 2 crumbs per second
    const float DefaultMinMove = 0.12f;
    const float DefaultMaxSpacing = 1.1f;

    struct Crumb
    {
        public Vector3 position;
        public int seq;
    }

    [Header("Recording")]
    [Tooltip("Max crumbs kept. Oldest are dropped when full. Recommended: 20.")]
    [Min(2)]
    public int capacity = DefaultCapacity;

    [Tooltip("Seconds between crumbs while moving. 0.5 = 2 crumbs per second.")]
    [Min(0.05f)]
    public float recordInterval = DefaultInterval;

    [Tooltip("Min planar move from last crumb before a timed drop counts.")]
    [Min(0.05f)]
    public float minMoveToRecord = DefaultMinMove;

    [Tooltip("If the player sprints farther than this before the timer, force a crumb so the path stays dense.")]
    [Min(0.1f)]
    public float maxSpacing = DefaultMaxSpacing;

    [Tooltip("Snap crumbs onto the NavMesh when possible.")]
    public bool snapToNavMesh = true;

    [Header("Debugger")]
    [Tooltip("Show runtime spheres + line in Play Mode (no Gizmos needed).")]
    public bool debugDraw = true;
    public Color debugColor = new Color(1f, 0.85f, 0.15f, 1f);
    public Color debugActiveColor = new Color(1f, 0.35f, 0.1f, 1f);
    public float debugRadius = 0.25f;

    [HideInInspector]
    public int settingsVersion;

    Crumb[] crumbs;
    int count;
    int head;
    int nextSeq;
    float nextRecordTime;
    int debugFocusSeq = -1;

    Transform debugRoot;
    LineRenderer debugLine;
    Transform debugActiveMarker;
    readonly List<Transform> debugMarkers = new List<Transform>(24);
    Material debugMat;
    Material debugActiveMat;

    public int Count => count;
    public int LatestSeq => nextSeq - 1;

    void Reset()
    {
        ApplyRecommendedDefaults();
        debugDraw = true;
        debugRadius = 0.25f;
    }

    void Awake()
    {
        MigrateSettingsIfNeeded();
        EnsureBuffer();
        Instance = this;
    }

    void OnEnable()
    {
        MigrateSettingsIfNeeded();
        EnsureBuffer();
        Instance = this;
    }

    void OnValidate()
    {
        capacity = Mathf.Max(2, capacity);
        recordInterval = Mathf.Max(0.05f, recordInterval);
        minMoveToRecord = Mathf.Max(0.05f, minMoveToRecord);
        maxSpacing = Mathf.Max(minMoveToRecord + 0.05f, maxSpacing);
        debugRadius = Mathf.Max(0.05f, debugRadius);
    }

    /// <summary>
    /// One-shot upgrade for components that still carry old AddComponent values
    /// (e.g. Capacity 48 / Interval 2). After this, the Inspector owns the values.
    /// </summary>
    void MigrateSettingsIfNeeded()
    {
        if (settingsVersion >= CurrentSettingsVersion)
            return;

        ApplyRecommendedDefaults();
        settingsVersion = CurrentSettingsVersion;
    }

    public void ApplyRecommendedDefaults()
    {
        capacity = DefaultCapacity;
        recordInterval = DefaultInterval;
        minMoveToRecord = DefaultMinMove;
        maxSpacing = DefaultMaxSpacing;
        snapToNavMesh = true;
    }

    void OnDisable()
    {
        if (Instance == this)
            Instance = null;
        DestroyDebugVisuals();
    }

    void OnDestroy()
    {
        DestroyDebugVisuals();
        if (debugMat != null)
            Destroy(debugMat);
        if (debugActiveMat != null)
            Destroy(debugActiveMat);
    }

    void LateUpdate()
    {
        EnsureBuffer();
        TryRecord(transform.position);

        if (debugDraw && Application.isPlaying)
            RefreshDebugVisuals();
        else if (debugRoot != null)
            debugRoot.gameObject.SetActive(false);
    }

    void EnsureBuffer()
    {
        int cap = Mathf.Max(2, capacity);
        if (crumbs != null && crumbs.Length == cap)
            return;

        crumbs = new Crumb[cap];
        count = 0;
        head = 0;
        nextRecordTime = 0f;
    }

    public static PlayerBreadcrumbTrail Resolve(Transform player)
    {
        if (Instance != null)
            return Instance;

        if (player == null)
            return null;

        var trail = player.GetComponent<PlayerBreadcrumbTrail>();
        if (trail == null)
        {
            trail = player.gameObject.AddComponent<PlayerBreadcrumbTrail>();
            trail.debugDraw = true;
            trail.ApplyRecommendedDefaults();
            trail.settingsVersion = CurrentSettingsVersion;
        }
        else
        {
            trail.MigrateSettingsIfNeeded();
        }

        return trail;
    }

    public void Clear()
    {
        count = 0;
        head = 0;
        nextRecordTime = 0f;
        debugFocusSeq = -1;
    }

    public void TryRecord(Vector3 worldPos)
    {
        EnsureBuffer();
        Vector3 point = Snap(worldPos);

        if (count <= 0)
        {
            WriteCrumb(point);
            return;
        }

        int last = (head - 1 + crumbs.Length) % crumbs.Length;
        float spacing = PlanarDistance(crumbs[last].position, point);
        float minMove = Mathf.Max(0.05f, minMoveToRecord);
        float maxGap = Mathf.Max(minMove + 0.05f, maxSpacing);

        // Sprint / big gap: force a crumb so the path never gets sparse.
        if (spacing >= maxGap)
        {
            WriteCrumb(point);
            return;
        }

        if (Time.unscaledTime < nextRecordTime)
            return;

        if (spacing < minMove)
        {
            nextRecordTime = Time.unscaledTime + Mathf.Max(0.05f, recordInterval);
            return;
        }

        WriteCrumb(point);
    }

    Vector3 Snap(Vector3 worldPos)
    {
        if (snapToNavMesh
            && NavMesh.SamplePosition(worldPos, out NavMeshHit nh, 1.5f, NavMesh.AllAreas))
            return nh.position;
        return worldPos;
    }

    void WriteCrumb(Vector3 point)
    {
        crumbs[head] = new Crumb { position = point, seq = nextSeq++ };
        head = (head + 1) % crumbs.Length;
        if (count < crumbs.Length)
            count++;
        nextRecordTime = Time.unscaledTime + Mathf.Max(0.05f, recordInterval);
    }

    /// <summary>
    /// Seq of the crumb closest to <paramref name="worldPos"/> (use last-seen).
    /// </summary>
    public int FindClosestSeq(Vector3 worldPos)
    {
        EnsureBuffer();
        if (count <= 0)
            return -1;

        int bestSeq = -1;
        float bestDist = float.PositiveInfinity;
        int oldest = (head - count + crumbs.Length) % crumbs.Length;

        for (int i = 0; i < count; i++)
        {
            Crumb c = crumbs[(oldest + i) % crumbs.Length];
            float d = PlanarDistance(worldPos, c.position);
            if (d < bestDist)
            {
                bestDist = d;
                bestSeq = c.seq;
            }
        }

        return bestSeq;
    }

    public bool TryGetBySeq(int seq, out Vector3 position)
    {
        position = default;
        EnsureBuffer();
        if (count <= 0 || seq < 0)
            return false;

        int oldest = (head - count + crumbs.Length) % crumbs.Length;
        for (int i = 0; i < count; i++)
        {
            Crumb c = crumbs[(oldest + i) % crumbs.Length];
            if (c.seq == seq)
            {
                position = c.position;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Lowest seq still in the buffer that is &gt;= <paramref name="seq"/>
    /// (when old crumbs were dropped).
    /// </summary>
    public int ClampToExistingSeq(int seq)
    {
        EnsureBuffer();
        if (count <= 0)
            return -1;

        int oldest = (head - count + crumbs.Length) % crumbs.Length;
        int oldestSeq = crumbs[oldest].seq;
        int newestSeq = crumbs[(head - 1 + crumbs.Length) % crumbs.Length].seq;

        if (seq < oldestSeq)
            return oldestSeq;
        if (seq > newestSeq)
            return newestSeq;

        if (TryGetBySeq(seq, out _))
            return seq;

        // Hole (shouldn't happen with contiguous seq) — scan forward.
        for (int s = seq; s <= newestSeq; s++)
        {
            if (TryGetBySeq(s, out _))
                return s;
        }

        return newestSeq;
    }

    /// <summary>
    /// Follow cursor: advance to the next crumb before fully arriving at the
    /// current one (look-ahead) so the path stays smooth. Starts at last-seen
    /// when seq is unset; only moves forward along the trail.
    /// </summary>
    public bool TryGetFollowTarget(
        ref int followSeq,
        Vector3 followerPos,
        Vector3 lastSeenHint,
        float arriveDistance,
        out Vector3 target)
    {
        target = default;
        EnsureBuffer();
        if (count <= 0)
        {
            debugFocusSeq = -1;
            return false;
        }

        if (followSeq < 0)
            followSeq = FindClosestSeq(lastSeenHint);

        followSeq = ClampToExistingSeq(followSeq);
        if (followSeq < 0)
        {
            debugFocusSeq = -1;
            return false;
        }

        // Switch early — waiting until true arrive caused a one-frame hitch per dot.
        float advance = Mathf.Max(0.85f, arriveDistance);
        int guard = 0;
        while (guard++ < crumbs.Length + 2)
        {
            if (!TryGetBySeq(followSeq, out target))
            {
                followSeq = ClampToExistingSeq(followSeq + 1);
                if (followSeq < 0 || !TryGetBySeq(followSeq, out target))
                {
                    debugFocusSeq = -1;
                    return false;
                }
            }

            float dist = PlanarDistance(followerPos, target);
            int next = ClampToExistingSeq(followSeq + 1);
            Vector3 nextPos = default;
            bool hasNext = next != followSeq && TryGetBySeq(next, out nextPos);

            // Near current and a next exists → commit to next immediately (smooth).
            if (hasNext && dist <= advance)
            {
                followSeq = next;
                target = nextPos;
                continue;
            }

            if (dist > advance)
            {
                debugFocusSeq = followSeq;
                return true;
            }

            // At tip (or past advance with no next).
            if (!hasNext)
            {
                debugFocusSeq = followSeq;
                return false;
            }

            followSeq = next;
        }

        debugFocusSeq = -1;
        return false;
    }

    public void SetDebugFocusSeq(int seq) => debugFocusSeq = seq;

    void EnsureDebugVisuals()
    {
        if (debugRoot != null)
            return;

        var rootGo = new GameObject("BreadcrumbDebug");
        debugRoot = rootGo.transform;
        debugRoot.SetParent(null, false);
        DontDestroyOnLoad(rootGo);

        debugLine = rootGo.AddComponent<LineRenderer>();
        debugLine.sharedMaterial = GetDebugMaterial(ref debugMat, debugColor);
        debugLine.widthMultiplier = Mathf.Max(0.08f, debugRadius * 0.55f);
        debugLine.startWidth = debugLine.widthMultiplier;
        debugLine.endWidth = debugLine.widthMultiplier;
        debugLine.positionCount = 0;
        debugLine.useWorldSpace = true;
        debugLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        debugLine.receiveShadows = false;
        debugLine.allowOcclusionWhenDynamic = false;
        debugLine.numCapVertices = 4;
        debugLine.numCornerVertices = 4;

        debugActiveMarker = CreateMarker("ActiveCrumb", debugActiveColor, ref debugActiveMat);
        debugActiveMarker.gameObject.SetActive(false);
    }

    Transform CreateMarker(string name, Color color, ref Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(debugRoot, false);

        var rend = go.GetComponent<MeshRenderer>();
        rend.sharedMaterial = GetDebugMaterial(ref mat, color);
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        rend.allowOcclusionWhenDynamic = false;
        return go.transform;
    }

    void RefreshDebugVisuals()
    {
        EnsureDebugVisuals();
        debugRoot.gameObject.SetActive(true);

        if (count <= 0)
        {
            debugLine.positionCount = 0;
            for (int i = 0; i < debugMarkers.Count; i++)
                debugMarkers[i].gameObject.SetActive(false);
            if (debugActiveMarker != null)
                debugActiveMarker.gameObject.SetActive(false);
            return;
        }

        EnsureMarkerCount(count);
        int oldest = (head - count + crumbs.Length) % crumbs.Length;
        debugLine.positionCount = count;
        debugLine.sharedMaterial = GetDebugMaterial(ref debugMat, debugColor);
        float markerScale = debugRadius * 2f;

        Vector3 focusPos = default;
        bool hasFocus = debugFocusSeq >= 0 && TryGetBySeq(debugFocusSeq, out focusPos);

        for (int i = 0; i < count; i++)
        {
            Crumb c = crumbs[(oldest + i) % crumbs.Length];
            Vector3 p = c.position + Vector3.up * 0.35f;
            debugLine.SetPosition(i, p);

            Transform marker = debugMarkers[i];
            marker.gameObject.SetActive(true);
            marker.position = p;
            marker.localScale = Vector3.one * markerScale;
            var rend = marker.GetComponent<MeshRenderer>();
            if (rend != null)
                rend.sharedMaterial = GetDebugMaterial(ref debugMat, debugColor);
        }

        for (int i = count; i < debugMarkers.Count; i++)
            debugMarkers[i].gameObject.SetActive(false);

        if (hasFocus && debugActiveMarker != null)
        {
            debugActiveMarker.gameObject.SetActive(true);
            debugActiveMarker.position = focusPos + Vector3.up * 0.35f;
            debugActiveMarker.localScale = Vector3.one * (debugRadius * 3f);
            var rend = debugActiveMarker.GetComponent<MeshRenderer>();
            if (rend != null)
                rend.sharedMaterial = GetDebugMaterial(ref debugActiveMat, debugActiveColor);
        }
        else if (debugActiveMarker != null)
        {
            debugActiveMarker.gameObject.SetActive(false);
        }
    }

    void EnsureMarkerCount(int needed)
    {
        while (debugMarkers.Count < needed)
            debugMarkers.Add(CreateMarker($"Crumb_{debugMarkers.Count}", debugColor, ref debugMat));
    }

    static Material GetDebugMaterial(ref Material mat, Color color)
    {
        if (mat == null)
        {
            Shader shader =
                Shader.Find("Sprites/Default")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");
            mat = new Material(shader);
            mat.name = "BreadcrumbDebugMat";
            mat.renderQueue = 3000;
        }

        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
        return mat;
    }

    void DestroyDebugVisuals()
    {
        if (debugRoot != null)
        {
            if (Application.isPlaying)
                Destroy(debugRoot.gameObject);
            else
                DestroyImmediate(debugRoot.gameObject);
        }

        debugRoot = null;
        debugLine = null;
        debugActiveMarker = null;
        debugMarkers.Clear();
    }

    static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
