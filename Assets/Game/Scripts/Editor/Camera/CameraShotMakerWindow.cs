using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Authoring helper for cinematic CameraShotMarkers: create from the Scene View
/// and preview the framed shot without entering Play Mode.
/// </summary>
public class CameraShotMakerWindow : EditorWindow
{
    string shotName = "Shot_";
    CameraShotMarker.CameraShotMode mode = CameraShotMarker.CameraShotMode.Fixed;
    bool overrideFov = true;
    float fieldOfView = 45f;
    bool showInsetPreview = true;
    bool showFrustum = true;
    CameraShotMarker selectedMarker;
    Vector2 scroll;

    [MenuItem("Tools/ARPG/Cinematics/Camera Shot Maker", false, 140)]
    public static void Open()
    {
        var w = GetWindow<CameraShotMakerWindow>("Camera Shot Maker");
        w.minSize = new Vector2(360f, 420f);
    }

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        Selection.selectionChanged += OnSelectionChanged;
        OnSelectionChanged();
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        Selection.selectionChanged -= OnSelectionChanged;
        CameraShotPreviewUtility.CleanupPreviewResources();
    }

    void OnSelectionChanged()
    {
        selectedMarker = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponent<CameraShotMarker>()
            : null;
        Repaint();
    }

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("Camera Shot Maker", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "Create Fixed/Follow markers from the Scene View and preview the shot frame in Scene.",
            EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(8);

        EditorGUILayout.LabelField("Create", EditorStyles.boldLabel);
        shotName = EditorGUILayout.TextField("Name", shotName);
        mode = (CameraShotMarker.CameraShotMode)EditorGUILayout.EnumPopup("Mode", mode);
        overrideFov = EditorGUILayout.Toggle("Override FOV", overrideFov);
        using (new EditorGUI.DisabledScope(!overrideFov))
            fieldOfView = EditorGUILayout.Slider("Field Of View", fieldOfView, 1f, 120f);

        if (GUILayout.Button("Create Shot From Scene View", GUILayout.Height(28)))
            CreateShotFromSceneView();

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
        showFrustum = EditorGUILayout.Toggle("Show Frustum In Scene", showFrustum);
        showInsetPreview = EditorGUILayout.Toggle("Show Inset Preview", showInsetPreview);

        selectedMarker = (CameraShotMarker)EditorGUILayout.ObjectField(
            "Selected Marker", selectedMarker, typeof(CameraShotMarker), true);

        using (new EditorGUI.DisabledScope(selectedMarker == null))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Preview In Scene View"))
            {
                Selection.activeGameObject = selectedMarker.gameObject;
                CameraShotPreviewUtility.AlignSceneViewToShot(selectedMarker);
                SceneView.RepaintAll();
            }

            if (GUILayout.Button("Capture Scene View → Shot"))
            {
                CameraShotPreviewUtility.CaptureSceneViewToMarker(selectedMarker);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();
        }

        if (selectedMarker == null)
        {
            EditorGUILayout.HelpBox(
                "Select a CameraShotMarker (or create one above) to preview/capture.",
                MessageType.Info);
        }
        else
        {
            EditorGUILayout.HelpBox(
                $"Previewing '{selectedMarker.name}' ({selectedMarker.mode}). " +
                "Inset preview appears in the Scene View top-right while this window is open or the marker is selected.",
                MessageType.None);
        }

        EditorGUILayout.EndScrollView();
        SceneView.RepaintAll();
    }

    void OnSceneGUI(SceneView view)
    {
        CameraShotMarker marker = selectedMarker;
        if (marker == null)
            return;

        CameraShotPreviewUtility.ResolvePose(marker, out Vector3 pos, out Quaternion rot);
        float fov = CameraShotPreviewUtility.ResolveFov(marker);

        if (showFrustum)
        {
            Color color = marker.mode == CameraShotMarker.CameraShotMode.Follow
                ? new Color(0.2f, 0.85f, 1f, 0.95f)
                : new Color(0.95f, 0.45f, 0.1f, 0.95f);
            CameraShotPreviewUtility.DrawFrustum(pos, rot, fov, color);
            Handles.color = color;
            Handles.SphereHandleCap(0, pos, Quaternion.identity, 0.12f, EventType.Repaint);
            if (marker.lookAt != null)
                Handles.DrawDottedLine(pos, marker.lookAt.position, 4f);
        }

        if (!showInsetPreview)
            return;

        Handles.BeginGUI();
        float w = 300f;
        float h = 170f;
        Rect rect = new Rect(view.position.width - w - 18f, 18f, w, h);
        EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.55f));
        Rect inner = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f);
        CameraShotPreviewUtility.DrawInsetPreview(marker, inner);
        Handles.EndGUI();
    }

    void CreateShotFromSceneView()
    {
        SceneView view = SceneView.lastActiveSceneView;
        if (view == null || view.camera == null)
        {
            EditorUtility.DisplayDialog(
                "Camera Shot Maker",
                "Open a Scene View first, frame the shot, then create.",
                "OK");
            return;
        }

        string name = string.IsNullOrWhiteSpace(shotName) ? "Shot_" : shotName.Trim();
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create Camera Shot Marker");

        Camera cam = view.camera;
        go.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);

        var marker = Undo.AddComponent<CameraShotMarker>(go);
        marker.mode = mode;
        marker.overrideFieldOfView = overrideFov;
        marker.fieldOfView = Mathf.Max(1f, fieldOfView);

        selectedMarker = marker;
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        EditorGUIUtility.PingObject(go);
        SceneView.RepaintAll();
    }
}
