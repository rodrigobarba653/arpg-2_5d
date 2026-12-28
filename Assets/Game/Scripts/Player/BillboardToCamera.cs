using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Upright camera billboard with foreshortening compensation for 2.5D sprites.
/// Attach to the visual SpriteBody child, never the physics root.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(10000)]
public class BillboardToCamera : MonoBehaviour
{
    [Header("Camera")]
    [Tooltip("Leave empty to use Camera.main / the Cinemachine Brain output.")]
    public Camera targetCamera;

    [Header("Upright Billboard")]
    [Tooltip("Faces the camera horizontally while keeping the sprite upright.")]
    public bool uprightMode = true;

    [Tooltip("Compensates for visual squashing from elevated camera angles.")]
    public bool correctForeshortening = true;

    [Range(0.5f, 1.5f)]
    [Tooltip("Changes visual proportions, not floor clearance. Start at 1.")]
    public float heightAdjustment = 1f;

    [Range(1f, 4f)]
    [Tooltip("Limits stretching at very steep camera angles.")]
    public float maxHeightStretch = 3f;

    [Header("Floor Alignment")]
    [InspectorName("Height Offset")]
    [Tooltip("Moves the whole image up/down after stretch. Negative lowers it toward the floor. Tune in Play, copy this number, paste after Stop. Do not copy Transform Position Y.")]
    public float verticalOffset = 0f;

    [Header("Low Camera")]
    [Tooltip("Raises the image when the camera looks almost horizontally and the floor would cover the feet. " +
             "Works with any camera (gameplay, events, Timeline). Never lowers it.")]
    public bool keepFeetAboveFloor = true;

    // Looking down more than this, FeetBody already draws the feet over the floor and the
    // regular pose is the tuned one: no compensation. Full compensation from LowCameraPitch.
    const float NormalCameraPitch = 30f;
    const float LowCameraPitch = 20f;
    // The floor is only searched this far above the feet, so a jump or a flying enemy is left alone.
    const float MaxFloorLift = 1f;
    // Feet move a few pixels between animation frames; easing down slowly keeps the body from bobbing.
    const float FloorLiftFallSpeed = 0.5f;
    // Unity leaves this many empty pixels around the drawing when it builds a tight mesh.
    const float TightMeshMarginPixels = 2f;

    static readonly Dictionary<Sprite, float> visibleFeet = new Dictionary<Sprite, float>();
    static readonly RaycastHit[] floorHits = new RaycastHit[16];
    static int floorMask;

    float floorLift;
    Vector3 originalLocalPosition;
    Vector3 originalLocalScale;
    Quaternion originalLocalRotation;
    float footLocalY;
    bool baseCaptured;
    bool appliedThisFrame;
    Vector3 runtimeExtraOffset;
    Sprite lastSprite;
    SpriteRenderer spriteRenderer;

    /// <summary>Runtime offset on top of the captured pose (water dip, hits, etc.). Cleared when the component disables.</summary>
    public Vector3 ExtraOffset
    {
        get => runtimeExtraOffset;
        set => runtimeExtraOffset = value;
    }

    void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        CaptureBaseIfNeeded();
    }

    void OnEnable()
    {
        CinemachineCore.CameraUpdatedEvent.AddListener(OnCinemachineCameraUpdated);
        appliedThisFrame = false;
        floorLift = 0f;
        CaptureBaseIfNeeded();
    }

    void OnDisable()
    {
        CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCinemachineCameraUpdated);
        runtimeExtraOffset = Vector3.zero;
        RestoreOriginalTransform();
    }

    void LateUpdate()
    {
        if (!appliedThisFrame)
            ApplyBillboard();

        appliedThisFrame = false;
    }

    void OnCinemachineCameraUpdated(CinemachineBrain brain)
    {
        if (brain != null && brain.OutputCamera != null)
            targetCamera = brain.OutputCamera;

        ApplyBillboard();
        appliedThisFrame = true;
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        // Scrubbing Height Offset in Play (or while paused) updates immediately.
        if (Application.isPlaying && isActiveAndEnabled)
            ApplyBillboard();
    }
#endif

    [ContextMenu("Refresh Paused Preview")]
    void RefreshPausedPreview()
    {
        if (Application.isPlaying && isActiveAndEnabled)
            ApplyBillboard();
    }

    [ContextMenu("Recapture Base Transform")]
    public void RecaptureBase()
    {
        baseCaptured = false;
        CaptureBaseIfNeeded();
        if (Application.isPlaying && isActiveAndEnabled)
            ApplyBillboard();
    }

    void ApplyBillboard()
    {
        Camera cam = ResolveCamera();
        if (cam == null)
            return;

        if (!uprightMode)
        {
            RestoreOriginalTransform();
            transform.forward = cam.transform.forward;
            return;
        }

        CaptureBaseIfNeeded();
        RefreshFootIfSpriteChanged();

        // 1) Rest pose only. Floor offset is applied last so it is never eaten
        //    by the stretch / foot-lock step.
        transform.localPosition = originalLocalPosition + runtimeExtraOffset;
        transform.localScale = originalLocalScale;

        // Yaw toward the camera position (cylindrical billboard), not camera.forward.
        // Using only camera.forward keeps every sprite parallel, so enemies off to
        // the sides go edge-on and look paper-thin until they enter center frame.
        Vector3 uprightForward = transform.position - cam.transform.position;
        uprightForward.y = 0f;
        if (uprightForward.sqrMagnitude < 0.000001f)
        {
            uprightForward = cam.transform.forward;
            uprightForward.y = 0f;
            if (uprightForward.sqrMagnitude < 0.000001f)
                uprightForward = Vector3.forward;
        }

        transform.rotation = Quaternion.LookRotation(uprightForward.normalized, Vector3.up);

        float heightStretch = 1f;
        if (correctForeshortening)
        {
            float sinPitch = Mathf.Abs(Vector3.Dot(cam.transform.forward, Vector3.up));
            float cosPitch = Mathf.Sqrt(Mathf.Max(0f, 1f - sinPitch * sinPitch));
            heightStretch = 1f / Mathf.Max(cosPitch, 0.001f);
            heightStretch = Mathf.Min(heightStretch, Mathf.Max(1f, maxHeightStretch));
        }
        heightStretch *= Mathf.Max(0.01f, heightAdjustment);

        // 2) Stretch Y while keeping the sprite's foot point fixed in world space.
        Vector3 footPoint = new Vector3(0f, footLocalY, 0f);
        Vector3 footBeforeStretch = transform.TransformPoint(footPoint);
        Vector3 adjustedScale = originalLocalScale;
        adjustedScale.y *= heightStretch;
        transform.localScale = adjustedScale;
        Vector3 footAfterStretch = transform.TransformPoint(footPoint);
        transform.position += footBeforeStretch - footAfterStretch;

        // 3) Floor alignment — moves the whole image after stretch is locked.
        if (verticalOffset != 0f)
            transform.localPosition += Vector3.up * verticalOffset;

        // 4) Low camera — the stretch above shrinks as the camera levels out, which
        //    drops the feet below the floor right when nothing hides it.
        if (keepFeetAboveFloor)
            ApplyLowCameraLift(cam);
    }

    void ApplyLowCameraLift(Camera cam)
    {
        // Prompts and alert icons hang from another billboard, which already moves them.
        if (lastSprite == null || transform.parent == null
            || transform.parent.GetComponentInParent<BillboardToCamera>() != null)
            return;

        // Positive = looking down. Looking level or up always counts as low.
        float pitch = -Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(NormalCameraPitch, LowCameraPitch, pitch));
        if (weight <= 0f)
        {
            floorLift = 0f;
            return;
        }

        Vector3 feet = transform.TransformPoint(new Vector3(0f, VisibleFeetLocalY(), 0f));
        // The water dip is meant to sink the body.
        feet -= transform.parent.TransformVector(runtimeExtraOffset);

        float needed = TryFindFloor(feet, out float floorY) ? Mathf.Max(0f, floorY - feet.y) : 0f;
        floorLift = Mathf.Max(needed, floorLift - FloorLiftFallSpeed * Time.deltaTime);
        transform.position += Vector3.up * (floorLift * weight);
    }

    /// <summary>Highest floor between the feet and <see cref="MaxFloorLift"/> above them, ignoring characters.</summary>
    bool TryFindFloor(Vector3 feet, out float floorY)
    {
        if (floorMask == 0)
            floorMask = LayerMask.GetMask("Default", "Walkable", "CameraTransparent");

        floorY = float.NegativeInfinity;
        int count = Physics.RaycastNonAlloc(
            feet + Vector3.up * MaxFloorLift, Vector3.down, floorHits, MaxFloorLift,
            floorMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hit = floorHits[i].collider;
            if (floorHits[i].point.y <= floorY
                || hit is CharacterController
                || IsCharacter(hit.transform))
                continue;
            floorY = floorHits[i].point.y;
        }

        return floorY > float.NegativeInfinity;
    }

    /// <summary>Direct children only: an elevator carrying a character is still floor.</summary>
    static bool IsCharacter(Transform root)
    {
        for (int i = 0; i < root.childCount; i++)
            if (root.GetChild(i).TryGetComponent(out BillboardToCamera _))
                return true;
        return false;
    }

    /// <summary>
    /// Lowest drawn point of the current sprite. The frames have empty rows under the feet;
    /// the tight mesh leaves them out, so there is no need to read the texture.
    /// </summary>
    float VisibleFeetLocalY()
    {
        if (spriteRenderer.flipY)
            return footLocalY;

        if (!visibleFeet.TryGetValue(lastSprite, out float y))
        {
            y = float.PositiveInfinity;
            foreach (Vector2 vertex in lastSprite.vertices)
                y = Mathf.Min(y, vertex.y);
            if (float.IsInfinity(y))
                y = footLocalY;
            else
                y += TightMeshMarginPixels / lastSprite.pixelsPerUnit;
            visibleFeet[lastSprite] = y;
        }

        return y;
    }

    Camera ResolveCamera()
    {
        // A cutscene may switch the main camera off and render with another one.
        if (targetCamera != null && targetCamera.isActiveAndEnabled)
            return targetCamera;

        int layerBit = 1 << gameObject.layer;

        // Prefer a camera that actually draws this object. Prompt lives on its
        // own layer and is rendered by the overlay "UI Camera" in NaveTest /
        // BattleRing, so Camera.main would billboard against the wrong view.
        Camera main = Camera.main;
        if (main != null && main.isActiveAndEnabled && (main.cullingMask & layerBit) != 0)
        {
            targetCamera = main;
            return targetCamera;
        }

        Camera[] cameras = Camera.allCameras;
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null || !cam.isActiveAndEnabled)
                continue;
            if ((cam.cullingMask & layerBit) == 0)
                continue;

            targetCamera = cam;
            return targetCamera;
        }

        GameObject uiCamGo = GameObject.Find("UI Camera");
        if (uiCamGo != null)
        {
            Camera uiCam = uiCamGo.GetComponent<Camera>();
            if (uiCam != null)
            {
                targetCamera = uiCam;
                return targetCamera;
            }
        }

        targetCamera = main;
        return targetCamera;
    }

    void CaptureBaseIfNeeded()
    {
        if (baseCaptured)
            return;

        originalLocalPosition = transform.localPosition - runtimeExtraOffset;
        originalLocalScale = transform.localScale;
        originalLocalRotation = transform.localRotation;
        CacheFootFromSprite();
        baseCaptured = true;
    }

    void RefreshFootIfSpriteChanged()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        Sprite current = spriteRenderer != null ? spriteRenderer.sprite : null;
        if (current == lastSprite)
            return;

        CacheFootFromSprite();
    }

    void CacheFootFromSprite()
    {
        footLocalY = 0f;
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        lastSprite = spriteRenderer != null ? spriteRenderer.sprite : null;
        if (lastSprite == null)
            return;

        Bounds spriteBounds = lastSprite.bounds;
        footLocalY = spriteRenderer.flipY ? -spriteBounds.max.y : spriteBounds.min.y;
    }

    void RestoreOriginalTransform()
    {
        if (!baseCaptured)
            return;

        transform.localPosition = originalLocalPosition;
        transform.localScale = originalLocalScale;
        transform.localRotation = originalLocalRotation;
    }
}
