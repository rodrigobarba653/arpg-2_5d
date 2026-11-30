using UnityEditor;
using UnityEngine;

/// <summary>
/// Shared Scene-view preview helpers for CameraShotMarker authoring.
/// </summary>
public static class CameraShotPreviewUtility
{
    public static readonly Vector3 FallbackFollowOffset = new Vector3(0f, 4.5f, -9.3f);
    const float DefaultFov = 45f;

    static Camera previewCamera;
    static RenderTexture previewRt;

    public static float ResolveFov(CameraShotMarker marker)
    {
        if (marker != null && marker.overrideFieldOfView)
            return Mathf.Max(1f, marker.fieldOfView);
        return DefaultFov;
    }

    public static Vector3 ResolveFollowOffset(CameraShotMarker marker)
    {
        if (marker != null && marker.overrideFollowOffset)
            return marker.followOffset;
        return FallbackFollowOffset;
    }

    /// <summary>
    /// Approximate world pose the directed shot will use.
    /// Follow is an estimate of CinemachineFollow with world-space offset.
    /// </summary>
    public static void ResolvePose(CameraShotMarker marker, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (marker == null)
            return;

        if (marker.mode == CameraShotMarker.CameraShotMode.Follow)
        {
            Transform target = marker.followTarget != null ? marker.followTarget : marker.transform;
            Vector3 offset = ResolveFollowOffset(marker);
            position = target.position + offset;

            Transform look = marker.lookAt != null ? marker.lookAt : target;
            Vector3 to = look.position - position;
            rotation = to.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(to.normalized, Vector3.up)
                : target.rotation;
            return;
        }

        position = marker.transform.position;
        if (marker.lookAt != null)
        {
            Vector3 to = marker.lookAt.position - position;
            rotation = to.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(to.normalized, Vector3.up)
                : marker.transform.rotation;
        }
        else
        {
            rotation = marker.transform.rotation;
        }
    }

    public static void DrawFrustum(Vector3 position, Quaternion rotation, float fov, Color color, float distance = 4f)
    {
        float aspect = 16f / 9f;
        SceneView sv = SceneView.currentDrawingSceneView;
        if (sv != null && sv.camera != null && sv.camera.aspect > 0.1f)
            aspect = sv.camera.aspect;

        float halfH = Mathf.Tan(0.5f * fov * Mathf.Deg2Rad) * distance;
        float halfW = halfH * aspect;

        Vector3 fwd = rotation * Vector3.forward;
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 center = position + fwd * distance;

        Vector3 tl = center + up * halfH - right * halfW;
        Vector3 tr = center + up * halfH + right * halfW;
        Vector3 bl = center - up * halfH - right * halfW;
        Vector3 br = center - up * halfH + right * halfW;

        Handles.color = color;
        Handles.DrawLine(position, tl);
        Handles.DrawLine(position, tr);
        Handles.DrawLine(position, bl);
        Handles.DrawLine(position, br);
        Handles.DrawLine(tl, tr);
        Handles.DrawLine(tr, br);
        Handles.DrawLine(br, bl);
        Handles.DrawLine(bl, tl);
    }

    public static void AlignSceneViewToShot(CameraShotMarker marker)
    {
        if (marker == null)
            return;

        SceneView view = SceneView.lastActiveSceneView;
        if (view == null)
            return;

        ResolvePose(marker, out Vector3 pos, out Quaternion rot);
        view.LookAt(pos + rot * Vector3.forward * 4f, rot, 4f);
        view.Repaint();
    }

    public static void CaptureSceneViewToMarker(CameraShotMarker marker)
    {
        if (marker == null)
            return;

        SceneView view = SceneView.lastActiveSceneView;
        if (view == null || view.camera == null)
            return;

        Undo.RecordObject(marker.transform, "Capture Scene View To Camera Shot");
        Camera cam = view.camera;
        marker.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);

        if (marker.mode == CameraShotMarker.CameraShotMode.Fixed)
            marker.lookAt = null;

        EditorUtility.SetDirty(marker);
    }

    public static void DrawInsetPreview(CameraShotMarker marker, Rect rect)
    {
        if (marker == null || Event.current.type != EventType.Repaint)
            return;

        EnsurePreviewResources(Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height));
        if (previewCamera == null || previewRt == null)
            return;

        ResolvePose(marker, out Vector3 pos, out Quaternion rot);
        previewCamera.transform.SetPositionAndRotation(pos, rot);
        previewCamera.fieldOfView = ResolveFov(marker);
        previewCamera.Render();

        GUI.DrawTexture(rect, previewRt, ScaleMode.StretchToFill, false);
        Handles.BeginGUI();
        GUI.Label(new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, 18f),
            $"Preview: {marker.name}", EditorStyles.whiteLabel);
        Handles.EndGUI();
    }

    public static void CleanupPreviewResources()
    {
        if (previewCamera != null)
        {
            Object.DestroyImmediate(previewCamera.gameObject);
            previewCamera = null;
        }

        if (previewRt != null)
        {
            previewRt.Release();
            Object.DestroyImmediate(previewRt);
            previewRt = null;
        }
    }

    static void EnsurePreviewResources(int width, int height)
    {
        width = Mathf.Clamp(width, 64, 1024);
        height = Mathf.Clamp(height, 64, 1024);

        if (previewRt == null || previewRt.width != width || previewRt.height != height)
        {
            if (previewRt != null)
            {
                previewRt.Release();
                Object.DestroyImmediate(previewRt);
            }

            previewRt = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 1,
                name = "CameraShotPreviewRT"
            };
            previewRt.Create();
        }

        if (previewCamera == null)
        {
            var go = EditorUtility.CreateGameObjectWithHideFlags(
                "CameraShotPreviewCam",
                HideFlags.HideAndDontSave,
                typeof(Camera));
            previewCamera = go.GetComponent<Camera>();
            previewCamera.enabled = false;
            previewCamera.cameraType = CameraType.Preview;
            previewCamera.clearFlags = CameraClearFlags.Skybox;
            previewCamera.nearClipPlane = 0.1f;
            previewCamera.farClipPlane = 500f;
            previewCamera.depth = -100;
        }

        previewCamera.targetTexture = previewRt;
        previewCamera.aspect = height > 0 ? (float)width / height : (16f / 9f);
    }
}
