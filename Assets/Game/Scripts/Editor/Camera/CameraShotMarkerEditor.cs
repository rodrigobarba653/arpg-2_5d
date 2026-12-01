using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CameraShotMarker))]
public class CameraShotMarkerEditor : Editor
{
    static bool showInsetPreview = true;
    static bool showFrustum = true;

    void OnDisable()
    {
        // Keep RT around for other editors/windows; SceneView may still need it.
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var marker = (CameraShotMarker)target;
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Shot Preview", EditorStyles.boldLabel);

        showFrustum = EditorGUILayout.Toggle("Show Frustum In Scene", showFrustum);
        showInsetPreview = EditorGUILayout.Toggle("Show Inset Preview", showInsetPreview);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Preview In Scene View"))
        {
            CameraShotPreviewUtility.AlignSceneViewToShot(marker);
            SceneView.RepaintAll();
        }

        if (GUILayout.Button("Capture Scene View → Shot"))
        {
            CameraShotPreviewUtility.CaptureSceneViewToMarker(marker);
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(
            "Preview moves the Scene View to this shot's pose. " +
            "Capture copies the current Scene View camera into this marker (Fixed pose).",
            MessageType.Info);
    }

    void OnSceneGUI()
    {
        var marker = (CameraShotMarker)target;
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

        SceneView view = SceneView.currentDrawingSceneView;
        if (view == null)
            return;

        Handles.BeginGUI();
        float w = 280f;
        float h = 158f;
        Rect rect = new Rect(view.position.width - w - 18f, 18f, w, h);
        EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.55f));
        Rect inner = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f);
        CameraShotPreviewUtility.DrawInsetPreview(marker, inner);
        Handles.EndGUI();
    }
}
