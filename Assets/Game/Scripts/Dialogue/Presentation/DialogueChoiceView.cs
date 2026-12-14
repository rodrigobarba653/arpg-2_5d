using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Choice menu. Can float as its own panel, or embed inside a player chatbox body
/// so options share the same chrome / tail.
/// </summary>
public class DialogueChoiceView : MonoBehaviour
{
    public const float RowHeight = 64f;
    public const float EmbeddedRowGap = 8f;
    public const float PromptHeight = 52f;
    public const float Pad = 16f;
    public const float EmbeddedPad = 4f;
    public RectTransform rectTransform;
    public TMP_Text promptLabel;

    readonly List<Image> rowBackgrounds = new List<Image>();
    readonly List<Image> rowAccents = new List<Image>();
    readonly List<TMP_Text> rowLabels = new List<TMP_Text>();
    readonly List<RectTransform> rowRects = new List<RectTransform>();
    RectTransform rowsRoot;
    RectTransform rowsContent;
    Image rootBackground;
    int selectedIndex = -1;
    float rowViewportHeight;
    bool embedded;
    float activeRowHeight = RowHeight;
    float activeRowStep = RowHeight;
    float activeLabelSize;
    float lastNeededColumnWidth = -1f;
    bool choiceWidthLocked;
    float lockedHostWidth = -1f;
    float choiceBodyHeightCached;
    DialogueChatboxView hostChatbox;
    TMP_FontAsset labelFont;

    public bool IsShown => gameObject.activeSelf && rowLabels.Count > 0;
    public bool IsEmbedded => embedded;
    public int OptionCount => rowLabels.Count;
    public DialogueChatboxView HostChatbox => hostChatbox;

    public void Show(IList<string> labels, int selected, string prompt)
    {
        EmbedPrepare(false, null);
        ShowInternal(labels, selected, prompt, revealImmediately: false);
    }

    /// <summary>
    /// Mounts options inside the player chatbox body (same frame + tail).
    /// Full option text on one line; bubble grows up to choiceMaxWidth to fit.
    /// </summary>
    public void ShowEmbedded(DialogueChatboxView chatbox, IList<string> labels, int selected)
    {
        if (chatbox == null || chatbox.bodyLabel == null || chatbox.rectTransform == null)
        {
            Show(labels, selected, null);
            Reveal();
            return;
        }

        EmbedPrepare(true, chatbox);
        transform.SetParent(chatbox.rectTransform, false);
        transform.SetAsLastSibling();

        var bodyRt = chatbox.bodyLabel.rectTransform;
        chatbox.bodyLabel.gameObject.SetActive(false);
        chatbox.SetContinuePrompt(false);

        rectTransform.anchorMin = bodyRt.anchorMin;
        rectTransform.anchorMax = bodyRt.anchorMax;
        rectTransform.pivot = bodyRt.pivot;
        rectTransform.anchoredPosition = bodyRt.anchoredPosition;
        rectTransform.offsetMin = bodyRt.offsetMin;
        rectTransform.offsetMax = bodyRt.offsetMax;
        rectTransform.localScale = Vector3.one;

        ShowInternal(labels, selected, null, revealImmediately: true);
        choiceWidthLocked = false;
        lockedHostWidth = -1f;
        // Pre-size once from ALL options (widest wins); selection must not change width.
        ApplyEmbeddedFit(chatbox, allowResizeWidth: true);
    }

    public void Reveal()
    {
        if (rowLabels.Count == 0)
            return;
        gameObject.SetActive(true);
    }

    /// <summary>
    /// Keep choice host height in sync after layout. Width stays locked from ShowEmbedded
    /// so highlighting a longer/shorter option never resizes the bubble.
    /// </summary>
    public float MeasureEmbeddedBodyHeight()
    {
        if (!embedded || hostChatbox == null)
            return 0f;
        ApplyEmbeddedFit(hostChatbox, allowResizeWidth: false);
        return choiceBodyHeightCached;
    }

    void ApplyEmbeddedFit(DialogueChatboxView chatbox, bool allowResizeWidth)
    {
        Canvas.ForceUpdateCanvases();
        float bodyH = RelayoutEmbeddedRows(out float columnW);
        choiceBodyHeightCached = bodyH;

        if (allowResizeWidth && !choiceWidthLocked)
        {
            lastNeededColumnWidth = columnW;
            chatbox.FitSizeForChoiceBody(bodyH, columnW);
            choiceWidthLocked = true;
            lockedHostWidth = chatbox.rectTransform.sizeDelta.x;
        }
        else
        {
            // Height only — force the predetermined width back on.
            chatbox.FitSizeForChoiceBody(bodyH, -1f);
            if (lockedHostWidth > 8f && chatbox.rectTransform != null)
            {
                var sd = chatbox.rectTransform.sizeDelta;
                chatbox.rectTransform.sizeDelta = new Vector2(lockedHostWidth, sd.y);
            }
        }

        Canvas.ForceUpdateCanvases();
        RelayoutEmbeddedRows(out _);
    }

    public void SetSelected(int index)
    {
        if (rowBackgrounds.Count == 0)
        {
            selectedIndex = -1;
            return;
        }

        selectedIndex = Mathf.Clamp(index, 0, rowBackgrounds.Count - 1);
        for (int i = 0; i < rowBackgrounds.Count; i++)
        {
            bool on = i == selectedIndex;
            if (embedded)
            {
                rowBackgrounds[i].color = on
                    ? new Color(1f, 0.45f, 0.78f, 0.18f)
                    : new Color(0f, 0f, 0f, 0f);
                if (i < rowAccents.Count && rowAccents[i] != null)
                    rowAccents[i].color = on
                        ? new Color(1f, 0.55f, 0.85f, 1f)
                        : new Color(1f, 0.55f, 0.85f, 0f);
            }
            else
            {
                rowBackgrounds[i].color = on
                    ? new Color(0.32f, 0.55f, 0.95f, 1f)
                    : new Color(0.12f, 0.12f, 0.16f, 0.95f);
                if (i < rowAccents.Count && rowAccents[i] != null)
                    rowAccents[i].color = Color.clear;
            }

            if (rowLabels[i] != null)
            {
                // Never Bold — it changes visual weight/size vs body dialogue text.
                rowLabels[i].enableAutoSizing = false;
                rowLabels[i].fontSize = activeLabelSize;
                rowLabels[i].fontStyle = FontStyles.Normal;
                rowLabels[i].color = Color.white;
            }
        }

        KeepSelectedVisible();
    }

    public void Hide()
    {
        selectedIndex = -1;
        DetachFromHost();
        gameObject.SetActive(false);
    }

    /// <summary>Unparent from chatbox before destroy so the bubble is not left dirty.</summary>
    public void DetachFromHost()
    {
        Transform parent = transform.parent;
        RestoreHostBody();
        if (parent != null && parent.GetComponent<DialogueChatboxView>() != null)
            transform.SetParent(null, false);
    }

    public Rect GetScreenRect()
    {
        if (rectTransform == null)
            rectTransform = transform as RectTransform;

        Vector3[] corners = new Vector3[4];
        rectTransform.GetWorldCorners(corners);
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

    public Vector2 PreferredSize(float maxWidth, float maxHeight)
    {
        float width = maxWidth > 8f ? maxWidth : 720f;
        float cap = maxHeight > 8f ? maxHeight : 420f;
        float prompt = promptLabel != null && promptLabel.gameObject.activeSelf ? PromptHeight : 0f;
        float body = Mathf.Max(activeRowHeight, rowLabels.Count * activeRowStep);
        float pad = embedded ? EmbeddedPad : Pad;
        float height = Mathf.Clamp(pad * 2f + prompt + body, activeRowHeight + pad * 2f, cap);
        rowViewportHeight = Mathf.Max(activeRowHeight, height - pad * 2f - prompt);
        return new Vector2(width, height);
    }

    /// <summary>Normalize option copy — never truncate; width expands to show everything.</summary>
    public static string ClampOptionLabel(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return "";
        return raw.Trim();
    }

    void EmbedPrepare(bool embed, DialogueChatboxView chatbox)
    {
        if (rectTransform == null)
            rectTransform = transform as RectTransform;
        if (rootBackground == null)
            rootBackground = GetComponent<Image>();

        RestoreHostBody();
        embedded = embed;
        hostChatbox = chatbox;
        labelFont = null;
        choiceWidthLocked = false;
        lockedHostWidth = -1f;

        // Exact same point size as dialogue body — independent of bubble width.
        activeLabelSize = DialogueChatboxView.BodyFontSize;
        if (chatbox != null)
        {
            chatbox.LockTypography();
            if (chatbox.bodyLabel != null && chatbox.bodyLabel.font != null)
                labelFont = chatbox.bodyLabel.font;
            else if (chatbox.speakerLabel != null && chatbox.speakerLabel.font != null)
                labelFont = chatbox.speakerLabel.font;
        }

        activeRowHeight = embed
            ? Mathf.Max(EmbeddedRowGap + 28f, activeLabelSize * 1.45f + 10f)
            : RowHeight;
        activeRowStep = embed ? activeRowHeight + EmbeddedRowGap : RowHeight;

        if (rootBackground != null)
        {
            rootBackground.enabled = !embed;
            rootBackground.raycastTarget = false;
            if (embed)
                rootBackground.color = Color.clear;
        }
    }

    void RestoreHostBody()
    {
        if (hostChatbox != null)
        {
            hostChatbox.ClearChoiceFit();
            if (hostChatbox.bodyLabel != null)
                hostChatbox.bodyLabel.gameObject.SetActive(true);
        }
        hostChatbox = null;
        embedded = false;
        labelFont = null;
        lastNeededColumnWidth = -1f;
        choiceWidthLocked = false;
        lockedHostWidth = -1f;
    }

    void ShowInternal(IList<string> labels, int selected, string prompt, bool revealImmediately)
    {
        bool hasPrompt = !embedded && !string.IsNullOrEmpty(prompt);
        if (promptLabel != null)
        {
            promptLabel.gameObject.SetActive(hasPrompt);
            promptLabel.text = hasPrompt ? prompt : "";
        }

        EnsureRowsRoot();
        ApplyRowInsets(hasPrompt);
        ClearRows();

        int count = labels != null ? labels.Count : 0;
        for (int i = 0; i < count; i++)
            CreateRow(i, ClampOptionLabel(labels[i] ?? ""));

        if (rowsContent != null)
            rowsContent.sizeDelta = new Vector2(0f, count * activeRowStep);

        gameObject.SetActive(revealImmediately);
        SetSelected(selected);
    }

    float RelayoutEmbeddedRows(out float neededColumnWidth)
    {
        neededColumnWidth = 0f;
        if (!embedded || rowsContent == null || rowLabels.Count == 0)
            return activeRowHeight;

        float widestText = 0f;
        float y = 0f;
        for (int i = 0; i < rowLabels.Count; i++)
        {
            TMP_Text label = rowLabels[i];
            RectTransform rt = rowRects[i];
            if (label == null || rt == null)
                continue;

            label.enableAutoSizing = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.fontSize = activeLabelSize;
            label.fontStyle = FontStyles.Normal;
            Vector2 pref = label.GetPreferredValues(label.text);
            widestText = Mathf.Max(widestText, pref.x);

            float h = activeRowHeight;
            rt.sizeDelta = new Vector2(0f, h);
            rt.anchoredPosition = new Vector2(0f, -y);
            y += h;
            if (i < rowLabels.Count - 1)
                y += EmbeddedRowGap;
        }

        // Accent (6) + label inset (14+8) + pad.
        neededColumnWidth = widestText + 6f + 14f + 8f + EmbeddedPad * 2f;
        rowsContent.sizeDelta = new Vector2(0f, y);
        rowViewportHeight = y;
        return y + EmbeddedPad * 2f;
    }

    void EnsureRowsRoot()
    {
        if (rowsRoot != null)
        {
            var mask = rowsRoot.GetComponent<RectMask2D>();
            if (mask != null)
                mask.enabled = !embedded;
            return;
        }

        var go = new GameObject("Rows", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        rowsRoot = go.GetComponent<RectTransform>();
        rowsRoot.anchorMin = new Vector2(0f, 0f);
        rowsRoot.anchorMax = new Vector2(1f, 1f);
        rowsRoot.offsetMin = new Vector2(Pad, Pad);
        ApplyRowInsets(promptLabel != null && promptLabel.gameObject.activeSelf);

        var contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(rowsRoot, false);
        rowsContent = contentGo.GetComponent<RectTransform>();
        rowsContent.anchorMin = new Vector2(0f, 1f);
        rowsContent.anchorMax = new Vector2(1f, 1f);
        rowsContent.pivot = new Vector2(0.5f, 1f);
        rowsContent.offsetMin = Vector2.zero;
        rowsContent.offsetMax = Vector2.zero;
    }

    void ApplyRowInsets(bool hasPrompt)
    {
        if (rowsRoot == null)
            return;
        float pad = embedded ? EmbeddedPad : Pad;
        float top = hasPrompt ? pad + PromptHeight : pad;
        rowsRoot.offsetMin = new Vector2(pad, pad);
        rowsRoot.offsetMax = new Vector2(-pad, -top);
    }

    void CreateRow(int index, string label)
    {
        var go = new GameObject("Option_" + index, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(rowsContent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(0f, activeRowHeight);
        rt.anchoredPosition = new Vector2(0f, -index * activeRowStep);
        rowRects.Add(rt);

        var bg = go.GetComponent<Image>();
        bg.raycastTarget = false;
        rowBackgrounds.Add(bg);

        var accentGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
        accentGo.transform.SetParent(go.transform, false);
        var accentRt = accentGo.GetComponent<RectTransform>();
        accentRt.anchorMin = new Vector2(0f, 0.18f);
        accentRt.anchorMax = new Vector2(0f, 0.82f);
        accentRt.pivot = new Vector2(0f, 0.5f);
        accentRt.sizeDelta = new Vector2(6f, 0f);
        accentRt.anchoredPosition = Vector2.zero;
        var accent = accentGo.GetComponent<Image>();
        accent.raycastTarget = false;
        accent.color = Color.clear;
        rowAccents.Add(accent);

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var tmp = textGo.AddComponent<TextMeshProUGUI>();
        if (labelFont != null)
            tmp.font = labelFont;
        tmp.enableAutoSizing = false;
        tmp.fontSize = activeLabelSize;
        tmp.fontStyle = FontStyles.Normal;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.enableWordWrapping = false;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        tmp.text = label;
        var tr = tmp.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(embedded ? 14f : 8f, 2f);
        tr.offsetMax = new Vector2(-8f, -2f);
        rowLabels.Add(tmp);
    }

    void ClearRows()
    {
        for (int i = 0; i < rowBackgrounds.Count; i++)
        {
            if (rowBackgrounds[i] != null)
                Destroy(rowBackgrounds[i].gameObject);
        }

        rowBackgrounds.Clear();
        rowAccents.Clear();
        rowLabels.Clear();
        rowRects.Clear();
    }

    void KeepSelectedVisible()
    {
        if (rowsContent == null || selectedIndex < 0 || embedded)
            return;

        float content = rowLabels.Count * activeRowStep;
        float viewport = rowViewportHeight > 1f ? rowViewportHeight : content;
        if (content <= viewport + 0.5f)
        {
            rowsContent.anchoredPosition = Vector2.zero;
            return;
        }

        float rowTop = selectedIndex * activeRowStep;
        float rowBottom = rowTop + activeRowHeight;
        float scrolled = rowsContent.anchoredPosition.y;
        if (rowTop < scrolled)
            scrolled = rowTop;
        else if (rowBottom > scrolled + viewport)
            scrolled = rowBottom - viewport;

        float maxScroll = content - viewport;
        rowsContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(scrolled, 0f, maxScroll));
    }
}
