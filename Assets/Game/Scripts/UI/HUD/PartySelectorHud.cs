using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The character selector over the player's head while the swap button is held: the name, one
/// box with the face of each party member, and the time left. Only shows what
/// <see cref="PartySwapInput"/> decides.
/// </summary>
[DisallowMultipleComponent]
public class PartySelectorHud : MonoBehaviour
{
    const float ReferenceHeight = 1080f;

    [Header("Parts")]
    public CanvasGroup group;
    [Tooltip("Follows the player. Its pivot is the point over the head.")]
    public RectTransform panel;
    [Tooltip("Holds the name and the time left. As wide as the name needs.")]
    public RectTransform header;
    public TMP_Text nameLabel;
    [Tooltip("Copied once per party member.")]
    public PartySelectorTile tileTemplate;
    [Tooltip("Shortened from the right by its anchor.")]
    public RectTransform timeFill;

    [Header("Layout")]
    [Tooltip("World height over the player's position.")]
    public float headHeight = 2.1f;
    [Tooltip("Distance between the centers of the boxes.")]
    public float spacing = 104f;
    [Tooltip("Least width of the header, and space around the name.")]
    public float headerWidth = 172f;
    public float namePadding = 44f;
    [Tooltip("Seconds to appear, to disappear and to move the highlight.")]
    [Min(0.01f)] public float transitionTime = 0.12f;

    [Header("Boxes")]
    [Range(0.1f, 1f)] public float restScale = 0.72f;
    public Color fillColor = new Color(0.129f, 0.094f, 0.141f, 0.9f);
    public Color frameColor = new Color(0.8902f, 0.3882f, 0.3843f, 1f);
    public Color restPortraitColor = new Color(0.5f, 0.5f, 0.56f, 1f);
    public Color selectedFillColor = new Color(0.13f, 0.32f, 0.35f, 0.95f);
    public Color selectedFrameColor = new Color(0.38039216f, 0.8509804f, 0.8235294f, 1f);

    readonly List<PartySelectorTile> tiles = new List<PartySelectorTile>();
    RectTransform canvasRect;
    Canvas canvas;
    float shown;
    bool wasSelecting;

    void Awake()
    {
        canvas = GetComponentInParent<Canvas>().rootCanvas;
        canvasRect = canvas.transform as RectTransform;
        tileTemplate.gameObject.SetActive(false);
        group.alpha = 0f;
    }

    // After the camera has moved.
    void LateUpdate()
    {
        PartySwapInput swap = PartySwapInput.Instance;
        bool selecting = swap != null && swap.IsSelecting;

        if (selecting && !wasSelecting)
            Build(swap);
        wasSelecting = selecting;

        float step = Time.unscaledDeltaTime / transitionTime;
        shown = Mathf.MoveTowards(shown, selecting ? 1f : 0f, step);
        group.alpha = shown;
        if (shown <= 0f)
            return;

        if (selecting)
        {
            ShowName(NameOf(swap.Candidates[swap.SelectedIndex]));
            timeFill.anchorMax = new Vector2(swap.Charge, 1f);
        }

        for (int i = 0; i < tiles.Count; i++)
        {
            if (swap != null && tiles[i].gameObject.activeSelf)
                tiles[i].Tick(this, i == swap.SelectedIndex, step);
        }

        Follow(Party.ActiveTransform);
    }

    void Build(PartySwapInput swap)
    {
        int count = swap.Candidates.Count;
        while (tiles.Count < count)
            tiles.Add(Instantiate(tileTemplate, tileTemplate.transform.parent));

        for (int i = 0; i < tiles.Count; i++)
        {
            tiles[i].gameObject.SetActive(i < count);
            if (i >= count)
                continue;

            var rect = (RectTransform)tiles[i].transform;
            rect.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * spacing, rect.anchoredPosition.y);
            tiles[i].Show(swap.Candidates[i].character, i == swap.SelectedIndex);
        }
    }

    void ShowName(string text)
    {
        if (nameLabel.text == text)
            return;

        nameLabel.text = text;
        float width = Mathf.Max(headerWidth, nameLabel.GetPreferredValues(text).x + namePadding);
        header.sizeDelta = new Vector2(width, header.sizeDelta.y);
    }

    static string NameOf(PlayerHealth member)
    {
        return member != null && member.character != null
            ? member.character.displayName.ToUpperInvariant()
            : string.Empty;
    }

    void Follow(Transform player)
    {
        Camera view = Camera.main;
        if (player == null || view == null)
            return;

        // The HUD canvas works in pixels: keep the same size on every resolution.
        float pop = Mathf.Lerp(0.85f, 1f, Mathf.SmoothStep(0f, 1f, shown));
        panel.localScale = Vector3.one * (canvasRect.rect.height / ReferenceHeight * pop);

        Vector2 screen = view.WorldToScreenPoint(player.position + Vector3.up * headHeight);
        Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)panel.parent, screen, uiCamera, out Vector2 local))
            panel.localPosition = local;
    }
}
