using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tool for level designers. Builds a complete climbable Ladder in one
/// click: the climb line (BottomPoint/TopPoint), the two places where the
/// player ends up (TopStand/BottomStand), the climb sprite and an optional
/// mesh prefab (or placeholder).
///
/// Mirrors DoorCreatorWindow's structure/conventions.
/// </summary>
public class LadderCreatorWindow : EditorWindow
{
    // Mesh
    GameObject ladderPrefab;

    // Size
    float ladderHeight = 3f;
    float ladderWidth = 1f;
    float ladderDepth = 0.6f;

    // Climb facing
    ClimberLook climberLook = ClimberLook.North;

    // Stands, measured from the climb line
    float topStandForward = 1.5f;
    float bottomStandBack = 0.7f;

    Vector2 scroll;

    [MenuItem("Tools/ARPG/Level Design/Ladder Creator", false, 103)]
    public static void Open()
    {
        var w = GetWindow<LadderCreatorWindow>("Ladder Creator");
        w.minSize = new Vector2(380, 420);
    }

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("Ladder Creator", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Builds a complete climbable ladder — climb line, " +
                                    "top/bottom stands, and climb sprite.",
                                    EditorStyles.miniLabel);
        EditorGUILayout.Space(8);

        // --- Mesh ---
        EditorGUILayout.LabelField("Mesh", EditorStyles.boldLabel);
        ladderPrefab = (GameObject)EditorGUILayout.ObjectField("Ladder Prefab", ladderPrefab, typeof(GameObject), false);
        EditorGUILayout.LabelField("Leave empty to create a placeholder box.", EditorStyles.miniLabel);
        EditorGUILayout.Space();

        // --- Size ---
        EditorGUILayout.LabelField("Size", EditorStyles.boldLabel);
        ladderHeight = EditorGUILayout.FloatField("Height", ladderHeight);
        ladderWidth  = EditorGUILayout.FloatField("Width",  ladderWidth);
        ladderDepth  = EditorGUILayout.FloatField("Depth", ladderDepth);
        EditorGUILayout.Space();

        // --- Climb facing ---
        EditorGUILayout.LabelField("Animation", EditorStyles.boldLabel);
        climberLook = (ClimberLook)EditorGUILayout.EnumPopup("Climber Look", climberLook);
        EditorGUILayout.LabelField("Which climb sprite plays: North, North East, or North West.",
                                    EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space();

        // --- Stands ---
        EditorGUILayout.LabelField("Where the player ends up", EditorStyles.boldLabel);
        topStandForward = EditorGUILayout.FloatField("Top: distance onto the platform", topStandForward);
        bottomStandBack = EditorGUILayout.FloatField("Bottom: distance from the ladder", bottomStandBack);
        EditorGUILayout.Space(16);

        // --- Validation + Create ---
        string err = Validate();
        if (!string.IsNullOrEmpty(err))
            EditorGUILayout.HelpBox(err, MessageType.Warning);

        GUI.enabled = string.IsNullOrEmpty(err);
        if (GUILayout.Button("Create Ladder", GUILayout.Height(36)))
            CreateLadder();
        GUI.enabled = true;

        EditorGUILayout.EndScrollView();
    }

    string Validate()
    {
        if (ladderHeight <= 0f) return "Height must be greater than 0.";
        if (ladderWidth <= 0f) return "Width must be greater than 0.";
        if (ladderDepth <= 0f) return "Depth must be greater than 0.";
        return "";
    }

    // ============================================================
    // BUILDER
    // ============================================================
    void CreateLadder()
    {
        string rootName = $"Ladder_{climberLook}";
        var root = new GameObject(rootName);
        Undo.RegisterCreatedObjectUndo(root, "Create Ladder");

        var sceneCam = SceneView.lastActiveSceneView;
        if (sceneCam != null && sceneCam.camera != null)
            root.transform.position = sceneCam.pivot;

        // Mesh (or placeholder)
        InstantiateMeshOrPlaceholder(root, ladderPrefab,
            new Vector3(ladderWidth, ladderHeight, ladderDepth * 0.5f),
            new Vector3(0f, ladderHeight * 0.5f, 0f));

        // Ladder component
        var ladder = Undo.AddComponent<Ladder>(root);
        ladder.climberLook = climberLook;

        // The climb line runs just in front of the rungs.
        const float Gap = 0.3f;
        float line = -ladderDepth * 0.25f - Gap;
        ladder.bottomPoint = CreatePoint(root, "BottomPoint", new Vector3(0f, 0f, line));
        ladder.topPoint    = CreatePoint(root, "TopPoint", new Vector3(0f, ladderHeight - 0.6f, line));
        ladder.topStand    = CreatePoint(root, "TopStand", new Vector3(0f, ladderHeight, line + topStandForward));
        ladder.bottomStand = CreatePoint(root, "BottomStand", new Vector3(0f, 0f, line - bottomStandBack));

        Selection.activeObject = root;
        EditorGUIUtility.PingObject(root);

        Debug.Log($"[LadderCreator] Created '{rootName}'. Position it against the wall, " +
                  "and drag your ladder mesh in if you used a placeholder.");
    }

    static Transform CreatePoint(GameObject root, string name, Vector3 localPosition)
    {
        var point = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(point, "Ladder " + name);
        point.transform.SetParent(root.transform, worldPositionStays: false);
        point.transform.localPosition = localPosition;
        return point.transform;
    }

    GameObject InstantiateMeshOrPlaceholder(GameObject parent, GameObject prefab,
        Vector3 placeholderScale, Vector3 placeholderLocalPos)
    {
        GameObject go;
        if (prefab != null)
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            Undo.RegisterCreatedObjectUndo(go, "Instantiate ladder mesh");
            go.transform.localPosition = Vector3.zero;
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Mesh (placeholder)";
            Undo.RegisterCreatedObjectUndo(go, "Ladder placeholder");
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.localScale = placeholderScale;
            go.transform.localPosition = placeholderLocalPos;
        }
        return go;
    }
}
