using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Card in the middle of the screen that teaches moves: a picture, the name and the buttons
/// of each one. Pauses the world until Confirm. It knows nothing about the moves; the caller
/// decides them (see <see cref="TutorialImageAction"/>).
/// </summary>
[DisallowMultipleComponent]
public sealed class TutorialImagePanel : MonoBehaviour
{
    // Above the HUD and the notifications, below the pause menu's guide and the fades.
    const int SortingOrder = 140;
    const float ColumnWidth = 460f;
    const float PanelHeight = 610f;
    // Character sprites have a lot of empty space around them, so the picture is wider than its column.
    const float PictureSize = 560f;
    const float OpenSeconds = 0.18f;

    // Confirm must not skip the card if the player was still pressing it from the fight or dialogue.
    const float MinimumSeconds = 0.6f;

    static readonly Color TextColor = new Color(0.976f, 0.918f, 0.827f, 1f);
    static readonly Color DimColor = new Color(0f, 0f, 0f, 0.6f);
    static readonly Color HintColor = new Color(1f, 1f, 1f, 0.6f);

    struct Clip
    {
        public Image image;
        public Sprite[] frames;
        public float fps;
    }

    readonly List<Clip> clips = new List<Clip>();
    RectTransform panel;
    GameObject hint;
    TMP_FontAsset font;
    float openedAt;
    bool pausedByUs;

    public bool IsDone { get; private set; }

    public static TutorialImagePanel Open(string title, IReadOnlyList<TutorialImageAction.Entry> entries)
    {
        var card = new GameObject(nameof(TutorialImagePanel)).AddComponent<TutorialImagePanel>();
        card.Build(title, entries);
        card.HoldWorld();
        return card;
    }

    public void Close()
    {
        if (this != null)
            Destroy(gameObject);
    }

    void OnDestroy()
    {
        GameplayLock.Release(this);
        if (pausedByUs)
            GamePause.SetPaused(false);
    }

    void HoldWorld()
    {
        GameplayLock.Acquire(this, GameplayLockChannels.PlayerControl);
        if (!GamePause.IsPaused)
        {
            GamePause.SetPaused(true);
            pausedByUs = true;
        }

        openedAt = Time.unscaledTime;
        // Update first runs next frame. Without this the card shows full size for one frame.
        panel.localScale = Vector3.zero;
        DialogueInput.SuppressConfirmForCurrentPress();
    }

    void Update()
    {
        float age = Time.unscaledTime - openedAt;
        panel.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, age / OpenSeconds);

        for (int i = 0; i < clips.Count; i++)
        {
            Clip clip = clips[i];
            clip.image.sprite = clip.frames[(int)(age * clip.fps) % clip.frames.Length];
        }

        bool canClose = age >= MinimumSeconds;
        if (hint.activeSelf != canClose)
            hint.SetActive(canClose);
        if (canClose && !IsDone && DialogueInput.ConfirmPressedThisFrame())
        {
            // The same button is Jump or Attack once the world is back.
            DialogueInput.SuppressConfirmForCurrentPress();
            IsDone = true;
        }
    }

    void Build(string title, IReadOnlyList<TutorialImageAction.Entry> entries)
    {
        font = FindFont();

        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var dim = CreateImage("Dim", transform, null, DimColor);
        Stretch(dim.rectTransform);

        int columns = Mathf.Max(1, entries.Count);
        panel = CreateRect("Panel", transform, new Vector2(columns * ColumnWidth + 100f, PanelHeight), Vector2.zero);

        var kit = UiKitRuntime.Get();
        if (kit != null && kit.dialogueFrame != null)
        {
            AddChrome(kit.dialogueBackground, Color.white);
            AddChrome(kit.dialogueFrame, Color.white);
        }
        else
        {
            AddChrome(null, UiKitSprites.Background);
        }

        CreateText("Title", title, 30f, UiKitSprites.Cyan, new Vector2(0f, 226f), columns * ColumnWidth);

        for (int i = 0; i < entries.Count; i++)
            BuildColumn(entries[i], (i - (columns - 1) * 0.5f) * ColumnWidth);

        hint = CreateText("Hint", "Press × to continue", 18f, HintColor, new Vector2(0f, -PanelHeight * 0.5f - 34f), 700f).gameObject;
        hint.SetActive(false);
    }

    void BuildColumn(TutorialImageAction.Entry entry, float x)
    {
        if (entry.frames != null && entry.frames.Length > 0)
        {
            var picture = CreateImage("Picture", panel, entry.frames[0], Color.white);
            picture.preserveAspect = true;
            Place(picture.rectTransform, new Vector2(PictureSize, PictureSize), new Vector2(x, 120f));
            clips.Add(new Clip { image = picture, frames = entry.frames, fps = Mathf.Max(1f, entry.framesPerSecond) });
        }

        CreateText("Name", entry.label, 26f, TextColor, new Vector2(x, -130f), ColumnWidth);
        CreateText("Buttons", $"{entry.keyboard}   or   {entry.gamepad}", 20f, UiKitSprites.Coral, new Vector2(x, -186f), ColumnWidth);
    }

    void AddChrome(Sprite sprite, Color color)
    {
        var image = CreateImage("Chrome", panel, sprite, color);
        if (sprite != null)
        {
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 2f;
        }
        Stretch(image.rectTransform);
    }

    TMP_Text CreateText(string name, string value, float size, Color color, Vector2 position, float width)
    {
        var rect = CreateRect(name, panel, new Vector2(width, 44f), position);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }

    static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var image = CreateRect(name, parent, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    static RectTransform CreateRect(string name, Transform parent, Vector2 size, Vector2 position)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, size, position);
        return rect;
    }

    static void Place(RectTransform rect, Vector2 size, Vector2 position)
    {
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>The dialogue font is already in memory: the HUD uses it.</summary>
    static TMP_FontAsset FindFont()
    {
        foreach (var asset in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (asset != null && asset.name.IndexOf("dogica", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return asset;
        }

        return TMP_Settings.defaultFontAsset;
    }
}
