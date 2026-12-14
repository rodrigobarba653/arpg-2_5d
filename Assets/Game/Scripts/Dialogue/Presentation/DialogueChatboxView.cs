using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Base screen-space chatbox. Style is placeholder; swap prefab later without logic changes.
/// When no portrait is shown, text insets collapse so the body uses the full bubble width
/// (same idea as <c>display:none</c> on the portrait column).
/// </summary>
public class DialogueChatboxView : MonoBehaviour
{
    public RectTransform rectTransform;
    public CanvasGroup canvasGroup;
    public TMP_Text speakerLabel;
    public TMP_Text bodyLabel;
    public Image portraitImage;
    public GameObject portraitRoot;
    public Image bubbleBackground;
    public Image continueIndicator;

    [Tooltip("Left inset for speaker/body when a portrait is visible.")]
    public float textLeftWithPortrait = 320f;

    [Tooltip("Left inset for speaker/body when portrait is hidden / null.")]
    public float textLeftWithoutPortrait = 28f;

    /// <summary>Fixed body font — same for every line, regardless of text length / bubble height.</summary>
    public static float BodyFontSize => DialogueBubbleKitBuilder.Scaled(34f);

    /// <summary>Fixed speaker name font.</summary>
    public static float SpeakerFontSize => DialogueBubbleKitBuilder.Scaled(28f);

    [Tooltip("Minimum bubble width (ref / sizeDelta units).")]
    public float minWidth = 760f;

    [Tooltip("Maximum bubble width for normal dialogue (ref / sizeDelta units).")]
    public float maxWidth = 1200f;

    [Tooltip("Maximum bubble width while showing embedded choices.")]
    public float choiceMaxWidth = 1500f;

    [Tooltip("Preferred / max bubble height for normal lines. Width grows first so height stays at or below this.")]
    public float targetHeight = 374f;

    [Tooltip("Minimum body height counts as this many text lines (does not force wrapping).")]
    [Min(1f)]
    public float minBodyLineCount = 3f;

    public DialoguePresentationPriority Priority { get; private set; }

    /// <summary>True when spawned as a screen-docked banner (no world tail).</summary>
    public bool IsScreenBanner { get; set; }

    /// <summary>Screen aim: Automatic (top-center) or Manual compass.</summary>
    public DialogueScreenPositionMode ScreenPositionMode { get; set; } =
        DialogueScreenPositionMode.Automatic;

    /// <summary>Used when <see cref="ScreenPositionMode"/> is Manual.</summary>
    public DialogueScreenCompass ScreenCompass { get; set; } = DialogueScreenCompass.North;

    string bodyFitText;
    bool bodyFitReady;
    bool portraitVisible;
    bool choiceFitActive;
    int choiceFitRows;
    float choiceFitRowHeight;
    float choiceFitPad;
    float choiceFitColumnWidth = -1f;

    bool hasPinnedScreenPosition;
    Vector2 pinnedScreenPosition;
    Vector2 pinnedPivot;

    bool continuePromptVisible;
    Vector2 continueBasePos;
    bool continueBasePosReady;

    public bool HasPinnedScreenPosition => hasPinnedScreenPosition;

    /// <summary>True while embedded choices own the bubble size.</summary>
    public bool IsChoiceFitActive => choiceFitActive;

    /// <summary>Max width for the current mode (choices allow a wider bubble).</summary>
    public float EffectiveMaxWidth =>
        choiceFitActive && choiceMaxWidth > 8f
            ? Mathf.Max(minWidth, choiceMaxWidth)
            : Mathf.Max(minWidth, maxWidth);

    public void ConfigurePriority(DialoguePresentationPriority priority)
    {
        Priority = priority;
    }

    public void SetSpeaker(string displayName)
    {
        if (speakerLabel == null)
            return;
        bool has = !string.IsNullOrEmpty(displayName);
        speakerLabel.gameObject.SetActive(has);
        if (has)
            speakerLabel.text = displayName;
    }

    public void SetPortrait(Sprite sprite)
    {
        bool show = sprite != null && portraitImage != null;
        if (portraitRoot != null)
            portraitRoot.SetActive(show);
        else if (portraitImage != null)
            portraitImage.gameObject.SetActive(show);

        if (show)
        {
            portraitImage.sprite = sprite;
            portraitImage.enabled = true;
            portraitImage.preserveAspect = true;
            portraitImage.color = Color.white;
        }

        portraitVisible = show;
        ApplyTextColumnInsets(show);
    }

    public void SetBodyVisibleText(string text)
    {
        if (bodyLabel == null)
            return;
        LockTypography();
        // Full string replace — show everything (no typewriter mask).
        bodyLabel.maxVisibleCharacters = int.MaxValue;
        bodyLabel.text = text ?? "";
    }

    /// <summary>
    /// Sets the full line text but reveals 0 characters. TMP wraps using the full
    /// string, so the typewriter does not reflow mid-word as letters appear.
    /// </summary>
    public void BeginBodyTypewriter(string fullText)
    {
        if (bodyLabel == null)
            return;
        LockTypography();
        bodyLabel.text = fullText ?? "";
        bodyLabel.maxVisibleCharacters = 0;
        bodyLabel.ForceMeshUpdate();
    }

    /// <summary>Keep body/speaker fonts fixed; never let TMP auto-size alter them.</summary>
    public void LockTypography()
    {
        if (bodyLabel != null)
        {
            bodyLabel.enableAutoSizing = false;
            bodyLabel.fontSize = BodyFontSize;
        }

        if (speakerLabel != null)
        {
            speakerLabel.enableAutoSizing = false;
            speakerLabel.fontSize = SpeakerFontSize;
        }
    }

    /// <summary>Reveal the first <paramref name="visibleChars"/> of the prepared body text.</summary>
    public void SetBodyVisibleCharacterCount(int visibleChars)
    {
        if (bodyLabel == null)
            return;
        bodyLabel.maxVisibleCharacters = Mathf.Max(0, visibleChars);
    }

    public void RevealBodyFully()
    {
        if (bodyLabel == null)
            return;
        bodyLabel.maxVisibleCharacters = int.MaxValue;
    }

    /// <summary>
    /// Bottom-right caret shown when the line is fully revealed and the player can advance.
    /// </summary>
    public void SetContinuePrompt(bool visible)
    {
        continuePromptVisible = visible;
        if (continueIndicator == null)
            return;

        if (visible && !continueBasePosReady)
        {
            continueBasePos = continueIndicator.rectTransform.anchoredPosition;
            continueBasePosReady = true;
        }

        continueIndicator.gameObject.SetActive(visible);
        if (!visible && continueBasePosReady)
            continueIndicator.rectTransform.anchoredPosition = continueBasePos;
    }

    void Update()
    {
        if (!continuePromptVisible || continueIndicator == null || !continueIndicator.gameObject.activeSelf)
            return;

        // Soft bob — classic chatbox "press to continue".
        float bob = Mathf.Sin(Time.unscaledTime * 6f) * 3f;
        continueIndicator.rectTransform.anchoredPosition = continueBasePos + new Vector2(0f, bob);
    }

    /// <summary>
    /// Remember the full line and size the bubble: grow width first so height
    /// stays at/under <see cref="targetHeight"/>, then set the final height.
    /// </summary>
    public void PrepareBodyFit(string fullText)
    {
        bodyFitText = fullText ?? "";
        bodyFitReady = true;
        LockTypography();
        FitWidthToBodyText();
        FitHeightToBody();
    }

    /// <summary>
    /// Pick width in [minWidth, maxWidth] so the bubble does not exceed
    /// <see cref="targetHeight"/>. Short copy stays near min; long copy widens.
    /// </summary>
    public void FitWidthToBodyText()
    {
        if (rectTransform == null || bodyLabel == null)
            return;

        LockTypography();
        float minW = Mathf.Max(8f, minWidth);
        float maxW = Mathf.Max(minW, maxWidth);
        float capH = Mathf.Max(80f, targetHeight);

        float hugW = Mathf.Clamp(MeasureContentHugWidth(), minW, maxW);

        // If hugging already fits under the height cap, use that (short lines stay compact).
        if (MeasureBubbleHeightAtWidth(hugW) <= capH + 0.5f)
        {
            rectTransform.sizeDelta = new Vector2(hugW, rectTransform.sizeDelta.y);
            return;
        }

        // Too tall at hug width — widen until height fits, or hit maxWidth.
        if (MeasureBubbleHeightAtWidth(maxW) > capH + 0.5f)
        {
            rectTransform.sizeDelta = new Vector2(maxW, rectTransform.sizeDelta.y);
            return;
        }

        float lo = hugW;
        float hi = maxW;
        for (int i = 0; i < 14; i++)
        {
            float mid = (lo + hi) * 0.5f;
            if (MeasureBubbleHeightAtWidth(mid) <= capH + 0.5f)
                hi = mid;
            else
                lo = mid;
        }

        rectTransform.sizeDelta = new Vector2(hi, rectTransform.sizeDelta.y);
    }

    public void FitHeightToBody()
    {
        if (choiceFitActive)
        {
            ApplyChoiceFitHeight();
            return;
        }

        if (!bodyFitReady || rectTransform == null || bodyLabel == null)
            return;

        LockTypography();

        float minW = Mathf.Max(8f, minWidth);
        float maxW = Mathf.Max(minW, maxWidth);
        // Re-assert width against the height cap every layout pass.
        FitWidthToBodyText();
        float width = Mathf.Clamp(rectTransform.sizeDelta.x, minW, maxW);

        MeasureBodyMetrics(width, out float top, out float bodyH, out float bottom, out float minBodyH);
        ApplyResolvedHeight(width, top, bodyH, bottom, minBodyH);
    }

    float MeasureContentHugWidth()
    {
        float left = bodyLabel.rectTransform.offsetMin.x;
        float right = Mathf.Max(0f, -bodyLabel.rectTransform.offsetMax.x);
        // Flatten hard breaks so we measure the real run length (never use width=0 —
        // TMP then often returns the current narrow rect).
        string flat = FlattenForWidthMeasure(bodyFitText);
        float textW = bodyLabel.GetPreferredValues(flat, 99999f, 0f).x;
        return textW + left + right + 8f;
    }

    float MeasureBubbleHeightAtWidth(float width)
    {
        MeasureBodyMetrics(width, out float top, out float bodyH, out float bottom, out float minBodyH);
        float slack = Mathf.Max(18f, bodyLabel.fontSize * 0.35f);
        float height = top + bodyH + bottom + slack;
        if (portraitVisible && portraitRoot != null && portraitRoot.activeSelf)
        {
            var portraitRect = portraitRoot.transform as RectTransform;
            if (portraitRect != null)
                height = Mathf.Max(height, portraitRect.sizeDelta.y + DialogueBubbleKitBuilder.Scaled(48f));
        }

        float minSliceHeight = DialogueBubbleKitBuilder.Scaled(260f);
        float minHeight = Mathf.Max(minSliceHeight, top + minBodyH + bottom + slack);
        return Mathf.Max(height, minHeight);
    }

    void MeasureBodyMetrics(
        float width,
        out float top,
        out float bodyH,
        out float bottom,
        out float minBodyH)
    {
        float left = bodyLabel.rectTransform.offsetMin.x;
        float right = Mathf.Max(0f, -bodyLabel.rectTransform.offsetMax.x);
        bottom = Mathf.Max(0f, bodyLabel.rectTransform.offsetMin.y);
        top = Mathf.Max(0f, -bodyLabel.rectTransform.offsetMax.y);
        float column = Mathf.Max(48f, width - left - right);

        Vector2 preferred = bodyLabel.GetPreferredValues(bodyFitText ?? "", column, 0f);
        float lineH = bodyLabel.GetPreferredValues("Áy", column, 0f).y;
        if (lineH < 1f)
            lineH = Mathf.Max(1f, BodyFontSize) * 1.25f;
        minBodyH = lineH * Mathf.Max(1f, minBodyLineCount);
        bodyH = Mathf.Max(preferred.y, minBodyH);
    }

    static string FlattenForWidthMeasure(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        return text.Replace('\r', ' ').Replace('\n', ' ');
    }

    /// <summary>Resize the bubble so embedded choice rows fit in the body column.</summary>
    public void FitHeightForChoiceRows(int rowCount, float rowHeight, float pad)
    {
        float body = Mathf.Max(1, rowCount) * Mathf.Max(1f, rowHeight) + Mathf.Max(0f, pad) * 2f;
        FitHeightForChoiceBody(body);
    }

    /// <summary>Resize the bubble to a measured choice-body height.</summary>
    public void FitHeightForChoiceBody(float bodyContentHeight)
    {
        FitSizeForChoiceBody(bodyContentHeight, -1f);
    }

    /// <summary>
    /// Resize for embedded choices. <paramref name="neededBodyColumnWidth"/> &gt; 0 grows
    /// the bubble so single-line options fit (clamped to maxWidth).
    /// </summary>
    public void FitSizeForChoiceBody(float bodyContentHeight, float neededBodyColumnWidth)
    {
        choiceFitActive = true;
        choiceFitRows = 1;
        choiceFitRowHeight = Mathf.Max(1f, bodyContentHeight);
        choiceFitPad = 0f;
        // Keep the first measured option-column width; -1 means height-only refresh.
        if (neededBodyColumnWidth > 8f)
            choiceFitColumnWidth = neededBodyColumnWidth;
        ApplyChoiceFitHeight();
    }

    public void ClearChoiceFit()
    {
        choiceFitActive = false;
        choiceFitColumnWidth = -1f;
    }

    void ApplyChoiceFitHeight()
    {
        if (rectTransform == null || bodyLabel == null)
            return;

        LockTypography();

        float minW = Mathf.Max(8f, minWidth);
        float maxW = Mathf.Max(minW, choiceMaxWidth > 8f ? choiceMaxWidth : 1500f);
        float width = rectTransform.sizeDelta.x;
        width = Mathf.Clamp(width < 8f ? minW : width, minW, maxW);

        // Grow to fit the widest full option string (no ellipsis), up to choiceMaxWidth.
        if (choiceFitColumnWidth > 8f)
        {
            float left = bodyLabel.rectTransform.offsetMin.x;
            float right = Mathf.Max(0f, -bodyLabel.rectTransform.offsetMax.x);
            float want = left + choiceFitColumnWidth + right;
            width = Mathf.Clamp(want, minW, maxW);
        }

        float bottom = Mathf.Max(0f, bodyLabel.rectTransform.offsetMin.y);
        float top = Mathf.Max(0f, -bodyLabel.rectTransform.offsetMax.y);

        float lineH = Mathf.Max(1f, BodyFontSize) * 1.25f;
        float minBodyH = lineH * Mathf.Max(1f, minBodyLineCount);
        float bodyH = Mathf.Max(
            minBodyH,
            choiceFitRows * choiceFitRowHeight + choiceFitPad * 2f);
        ApplyResolvedHeight(width, top, bodyH, bottom, minBodyH, choiceTall: true);
    }

    void ApplyResolvedHeight(
        float width,
        float top,
        float bodyH,
        float bottom,
        float minBodyH,
        bool choiceTall = false)
    {
        float slack = Mathf.Max(18f, bodyLabel != null ? bodyLabel.fontSize * 0.35f : 18f);
        float height = top + bodyH + bottom + slack;

        if (portraitVisible && portraitRoot != null && portraitRoot.activeSelf)
        {
            var portraitRect = portraitRoot.transform as RectTransform;
            if (portraitRect != null)
                height = Mathf.Max(height, portraitRect.sizeDelta.y + DialogueBubbleKitBuilder.Scaled(48f));
        }

        float minSliceHeight = DialogueBubbleKitBuilder.Scaled(260f);
        // Choices may need more vertical room than a normal line bubble.
        float maxHeight = DialogueBubbleKitBuilder.Scaled(choiceTall ? 1400f : 780f);
        float minHeight = Mathf.Max(minSliceHeight, top + minBodyH + bottom + slack);
        bool capped = height > maxHeight;
        height = Mathf.Clamp(height, minHeight, maxHeight);
        if (bodyLabel != null)
            bodyLabel.overflowMode = capped ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
        rectTransform.sizeDelta = new Vector2(width, height);

        var kit = GetComponent<DialogueChatboxKitView>();
        if (kit != null)
        {
            kit.ApplySliceScale();
            kit.RefreshTailPlacement();
        }
    }

    public void SetVisible(bool visible)
    {
        if (!visible)
        {
            ClearPinnedScreenPosition();
            SetContinuePrompt(false);
        }

        if (canvasGroup != null)
        {
            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.blocksRaycasts = visible;
            canvasGroup.interactable = visible;
        }
        else
        {
            gameObject.SetActive(visible);
        }
    }

    public void ClearPinnedScreenPosition()
    {
        hasPinnedScreenPosition = false;
    }

    public void PinCurrentScreenPosition()
    {
        if (rectTransform == null)
            rectTransform = transform as RectTransform;
        if (rectTransform == null)
            return;

        pinnedScreenPosition = rectTransform.position;
        pinnedPivot = rectTransform.pivot;
        hasPinnedScreenPosition = true;
    }

    public void ApplyPinnedScreenPosition()
    {
        if (!hasPinnedScreenPosition)
            return;
        if (rectTransform == null)
            rectTransform = transform as RectTransform;
        if (rectTransform == null)
            return;

        rectTransform.pivot = pinnedPivot;
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.position = pinnedScreenPosition;
    }

    /// <summary>Screen-space AABB after layout rebuild.</summary>
    public Rect GetScreenRect()
    {
        if (rectTransform == null)
            rectTransform = transform as RectTransform;

        Canvas.ForceUpdateCanvases();
        Vector3[] corners = new Vector3[4];
        rectTransform.GetWorldCorners(corners);

        // Overlay canvas: world == screen.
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

    /// <summary>
    /// Collapses or restores the left text column so hidden portraits do not leave empty space.
    /// </summary>
    public void ApplyTextColumnInsets(bool showPortrait)
    {
        float left = showPortrait ? textLeftWithPortrait : textLeftWithoutPortrait;
        SetLeftInset(speakerLabel != null ? speakerLabel.rectTransform : null, left);
        SetLeftInset(bodyLabel != null ? bodyLabel.rectTransform : null, left);

        if (bodyFitReady)
        {
            FitWidthToBodyText();
            FitHeightToBody();
        }
    }

    static void SetLeftInset(RectTransform rt, float left)
    {
        if (rt == null)
            return;

        Vector2 min = rt.offsetMin;
        if (Mathf.Abs(min.x - left) < 0.01f)
            return;
        min.x = left;
        rt.offsetMin = min;
    }
}
