using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Optional UI Kit v2 chrome on a <see cref="DialogueChatboxView"/>.
/// Tail is split into bg (fill) + ot (outline); frame/background are 9-slice Images.
/// </summary>
[DisallowMultipleComponent]
public class DialogueChatboxKitView : MonoBehaviour
{
    public UiKitSprites kit;
    public Image backgroundImage;
    public Image frameImage;
    public Image tailBgImage;
    public Image tailOtImage;
    public Image tailMaskImage;
    public DialogueChatboxTailDirection tailDirection = DialogueChatboxTailDirection.Bottom;

    /// <summary>
    /// Higher = smaller 9-slice corners / edge chrome (frame + body PNGs).
    /// Always overwritten from <see cref="DialogueBubbleKitBuilder.DefaultSlicePpuMultiplier"/> so Play Mode
    /// / serialized leftovers cannot stick on an old value.
    /// </summary>
    public float slicePixelsPerUnitMultiplier = DialogueBubbleKitBuilder.DefaultSlicePpuMultiplier;

    Vector2 lastAimScreen;
    bool hasAimTarget;
    float alongEdge;
    DialogueChatboxStyle appliedStyle = DialogueChatboxStyle.Default;

    const float AxisBias = 1.15f;
    const string HueShiftShaderName = "Game/UI/HueShift";
    static Material tealHueMaterial;
    static bool tealHueLookupFailed;

    public void ClearTailAim()
    {
        hasAimTarget = false;
        alongEdge = 0f;
    }

    /// <summary>
    /// Pick Bottom/Top/Left/Right and slide the tip along that edge toward the speaker.
    /// </summary>
    public void AimTailAtScreen(Vector2 speakerScreen)
    {
        lastAimScreen = speakerScreen;
        hasAimTarget = true;
        ApplyAimFromStored();
    }

    public void SetTailDirection(DialogueChatboxTailDirection direction)
    {
        tailDirection = direction;
        if (kit != null)
        {
            if (tailBgImage != null)
                tailBgImage.sprite = kit.TailBgFor(direction);
            if (tailOtImage != null)
                tailOtImage.sprite = kit.TailOtFor(direction);
        }
        RefreshTailPlacement();
    }

    public void RefreshTailPlacement()
    {
        if (hasAimTarget)
        {
            ApplyAimFromStored();
            return;
        }

        PlaceCurrent(alongEdge);
    }

    void ApplyAimFromStored()
    {
        var bubble = transform as RectTransform;
        if (bubble == null)
            return;

        Rect screenRect = GetBubbleScreenRect(bubble);
        if (screenRect.width < 1f || screenRect.height < 1f)
        {
            PlaceCurrent(alongEdge);
            return;
        }

        Vector2 center = screenRect.center;
        Vector2 d = lastAimScreen - center;

        float boxW = Mathf.Max(bubble.rect.width, bubble.sizeDelta.x);
        float boxH = Mathf.Max(bubble.rect.height, bubble.sizeDelta.y);
        float sx = boxW / screenRect.width;
        float sy = boxH / screenRect.height;

        DialogueChatboxTailDirection next;
        float along;
        bool verticalDominant = Mathf.Abs(d.y) * AxisBias >= Mathf.Abs(d.x);

        if (verticalDominant)
        {
            next = d.y < 0f
                ? DialogueChatboxTailDirection.Bottom
                : DialogueChatboxTailDirection.Top;
            along = d.x * sx;
        }
        else
        {
            next = d.x < 0f
                ? DialogueChatboxTailDirection.Left
                : DialogueChatboxTailDirection.Right;
            along = d.y * sy;
        }

        alongEdge = along;
        if (next != tailDirection)
        {
            tailDirection = next;
            if (kit != null)
            {
                if (tailBgImage != null)
                    tailBgImage.sprite = kit.TailBgFor(next);
                if (tailOtImage != null)
                    tailOtImage.sprite = kit.TailOtFor(next);
            }
        }

        PlaceCurrent(alongEdge);
    }

    void PlaceCurrent(float along)
    {
        var bubble = transform as RectTransform;
        if (bubble == null)
            return;
        if (tailBgImage == null && tailOtImage == null)
            return;

        DialogueBubbleKitBuilder.PlaceTail(
            bubble,
            tailMaskImage != null ? tailMaskImage.rectTransform : null,
            tailBgImage != null ? tailBgImage.rectTransform : null,
            tailOtImage != null ? tailOtImage.rectTransform : null,
            tailDirection,
            DialogueBubbleKitBuilder.DefaultTailSize,
            along);
    }

    static Rect GetBubbleScreenRect(RectTransform bubble)
    {
        Canvas.ForceUpdateCanvases();
        Vector3[] corners = new Vector3[4];
        bubble.GetWorldCorners(corners);

        float xmin = corners[0].x;
        float xmax = corners[0].x;
        float ymin = corners[0].y;
        float ymax = corners[0].y;
        for (int i = 1; i < 4; i++)
        {
            xmin = Mathf.Min(xmin, corners[i].x);
            xmax = Mathf.Max(xmax, corners[i].x);
            ymin = Mathf.Min(ymin, corners[i].y);
            ymax = Mathf.Max(ymax, corners[i].y);
        }

        return Rect.MinMaxRect(xmin, ymin, xmax, ymax);
    }

    void Awake()
    {
        ApplySliceScale();
    }

    void OnEnable()
    {
        ApplySliceScale();
    }

    public void ApplySliceScale()
    {
        // Const wins — ignore stale serialized field from prior Play sessions.
        slicePixelsPerUnitMultiplier = DialogueBubbleKitBuilder.DefaultSlicePpuMultiplier;
        HardenSliced(frameImage, slicePixelsPerUnitMultiplier);
        HardenSliced(backgroundImage, slicePixelsPerUnitMultiplier);
        if (backgroundImage != null)
        {
            var c = backgroundImage.color;
            c.a = 1f;
            backgroundImage.color = c;
            backgroundImage.fillCenter = true;
        }

        if (tailBgImage != null)
        {
            var c = tailBgImage.color;
            c.a = 1f;
            tailBgImage.color = c;
        }

        if (tailMaskImage != null)
        {
            // Mask PNG matches dialogue BG (#211824); white tint keeps multiply exact.
            tailMaskImage.color = Color.white;
        }

        // Re-apply after slice harden so alpha/material restores stay intact.
        ApplyChromeStyle(appliedStyle);
    }

    /// <summary>
    /// Default = coral kit art. Teal = hue-shift frame + tail outline toward cyan.
    /// Fill / mask / body stay unchanged. Safe to call every line (sticky bubbles).
    /// </summary>
    public void ApplyChromeStyle(DialogueChatboxStyle style)
    {
        appliedStyle = style;
        Material mat = style == DialogueChatboxStyle.Teal ? GetTealHueMaterial() : null;

        ApplyChromeMaterial(frameImage, mat);
        ApplyChromeMaterial(tailOtImage, mat);

        var chatbox = GetComponent<DialogueChatboxView>();
        if (chatbox != null && chatbox.continueIndicator != null)
        {
            // Continue caret is already cyan-tinted; keep white multiply under teal material.
            chatbox.continueIndicator.material = mat;
            if (mat == null)
                chatbox.continueIndicator.color = UiKitSprites.Cyan;
            else
                chatbox.continueIndicator.color = Color.white;
        }
    }

    static void ApplyChromeMaterial(Image img, Material mat)
    {
        if (img == null)
            return;
        img.material = mat;
        // Sprite RGB is authored coral; white multiply keeps the shader/hue path clean.
        var c = img.color;
        c.r = 1f;
        c.g = 1f;
        c.b = 1f;
        c.a = 1f;
        img.color = c;
    }

    static Material GetTealHueMaterial()
    {
        if (tealHueMaterial != null)
            return tealHueMaterial;
        if (tealHueLookupFailed)
            return null;

        Shader shader = Shader.Find(HueShiftShaderName);
        if (shader == null)
        {
            tealHueLookupFailed = true;
            Debug.LogWarning($"[Dialogue] Missing shader '{HueShiftShaderName}' — Teal chatbox style disabled.");
            return null;
        }

        tealHueMaterial = new Material(shader) { name = "DialogueChatbox_TealHue", hideFlags = HideFlags.HideAndDontSave };
        Color.RGBToHSV(UiKitSprites.Coral, out float coralH, out _, out _);
        Color.RGBToHSV(UiKitSprites.Cyan, out float tealH, out _, out _);
        float delta = (tealH - coralH) * 360f;
        if (delta > 180f) delta -= 360f;
        if (delta < -180f) delta += 360f;
        tealHueMaterial.SetFloat("_HueShift", delta);
        return tealHueMaterial;
    }

    static void HardenSliced(Image img, float ppuMul)
    {
        if (img == null || img.type != Image.Type.Sliced)
            return;
        img.preserveAspect = false;
        img.fillCenter = true;
        // Fixed corner size: raise multiplier to shrink decorative borders without deforming them.
        img.pixelsPerUnitMultiplier = Mathf.Max(0.01f, ppuMul);
    }
}
