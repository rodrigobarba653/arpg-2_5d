using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Teaches the pause menu one button at a time: darkens everything except the target,
/// keeps the focus on it, ignores every other button (gamepad, keyboard and mouse) and talks
/// through the regular dialogue box. It knows nothing about equipment or spells; the caller
/// decides the text and the target (see <see cref="MenuTutorialAction"/>).
///
/// While one is alive the player cannot open, close or go back in the menu.
/// </summary>
[DisallowMultipleComponent]
public sealed class MenuGuide : MonoBehaviour, ICanvasRaycastFilter
{
    // Above the menu (90), below the dialogue boxes (200).
    const int SortingOrder = 150;
    const float CharsPerSecond = 40f;
    const float BoxMargin = 40f;
    const float FramePadding = 8f;
    const float FrameThickness = 4f;
    const float DimAlpha = 0.62f;

    static MenuGuide current;

    /// <summary>True while a guide owns the menu input.</summary>
    public static bool IsActive => current != null;

    string speaker;
    Sprite portrait;
    DialogueUIController boxOwner;
    DialogueChatboxView box;
    float shownChars;
    int totalChars;

    Selectable target;
    Navigation targetNavigation;

    RectTransform overlay;
    readonly RectTransform[] dims = new RectTransform[4];
    readonly RectTransform[] frame = new RectTransform[4];
    Rect hole;

    bool TextRevealed => box == null || shownChars >= totalChars;

    public static MenuGuide Begin(string speaker, Sprite portrait)
    {
        if (current != null)
            current.End();

        var guide = new GameObject(nameof(MenuGuide)).AddComponent<MenuGuide>();
        guide.speaker = speaker;
        guide.portrait = portrait;
        guide.BuildOverlay();
        GameplayLock.Acquire(guide, GameplayLockChannels.PlayerControl);
        current = guide;
        return guide;
    }

    public void End()
    {
        if (current == this)
            current = null;
        PointAt(null);
        HideBox();
        GameplayLock.Release(this);
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (current != this)
            return;
        current = null;
        HideBox();
        GameplayLock.Release(this);
    }

    /// <summary>Shows a line and waits for the player to confirm it. Nothing else can be pressed.</summary>
    public IEnumerator Say(string text)
    {
        if (string.IsNullOrEmpty(text))
            yield break;

        PointAt(null);
        Show(text);
        DialogueInput.SuppressConfirmForCurrentPress();
        yield return null;

        while (true)
        {
            if (ConfirmPressed())
            {
                if (TextRevealed)
                    break;
                shownChars = totalChars;
            }

            if (box != null)
                box.SetContinuePrompt(TextRevealed);
            yield return null;
        }

        HideBox();
    }

    /// <summary>Shows a line that stays until the next one, <see cref="Say"/> or <see cref="HideBox"/>.</summary>
    public void Show(string text)
    {
        HideBox();
        if (string.IsNullOrEmpty(text))
            return;

        var service = DialogueService.Ensure();
        if (service == null)
            return;

        boxOwner = service.UI;
        box = boxOwner.SpawnInteractive(withTail: false, screenBanner: true);
        box.SetSpeaker(speaker);
        box.SetPortrait(portrait);
        box.PrepareBodyFit(text);
        box.BeginBodyTypewriter(text);
        box.SetVisible(true);
        // The box must never swallow a click meant for the highlighted button.
        if (box.canvasGroup != null)
            box.canvasGroup.blocksRaycasts = false;

        shownChars = 0f;
        totalChars = box.bodyLabel != null ? box.bodyLabel.textInfo.characterCount : 0;
        PlaceBox();
    }

    public void HideBox()
    {
        if (box != null && boxOwner != null)
            boxOwner.Release(box);
        box = null;
    }

    /// <summary>The only button the player can press. Null = none.</summary>
    public void PointAt(Selectable selectable)
    {
        if (target == selectable)
            return;

        if (target != null)
            target.navigation = targetNavigation;

        target = selectable;
        if (target != null)
            targetNavigation = target.navigation;

        PlaceBox();
    }

    static bool ConfirmPressed()
    {
        return DialogueInput.ConfirmPressedThisFrame()
               || MenuInput.AcceptKeyPressed
               || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
    }

    // Runs after the menu panels, which move the focus on their own when they open.
    void LateUpdate()
    {
        if (box != null)
        {
            shownChars = Mathf.Min(totalChars, shownChars + CharsPerSecond * Time.unscaledDeltaTime);
            box.SetBodyVisibleCharacterCount(TextRevealed ? int.MaxValue : Mathf.FloorToInt(shownChars));
        }

        bool menuOpen = MenuManager.Instance != null && MenuManager.Instance.IsOpen;
        overlay.gameObject.SetActive(menuOpen);
        if (!menuOpen)
            return;

        bool hasTarget = target != null && target.isActiveAndEnabled;
        if (hasTarget)
        {
            // Submit still works; there is just nowhere to move to.
            var navigation = target.navigation;
            if (navigation.mode != Navigation.Mode.None)
            {
                targetNavigation = navigation;
                navigation.mode = Navigation.Mode.None;
                target.navigation = navigation;
            }
        }

        var events = EventSystem.current;
        GameObject wanted = hasTarget ? target.gameObject : null;
        if (events != null && events.currentSelectedGameObject != wanted)
            events.SetSelectedGameObject(wanted);

        DrawHole(hasTarget);
    }

    /// <summary>Blocks the mouse everywhere but over the target.</summary>
    public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
    {
        return !hole.Contains(screenPoint);
    }

    void DrawHole(bool visible)
    {
        float unit = Screen.height / 1080f;
        hole = visible ? ScreenRect((RectTransform)target.transform, FramePadding * unit) : default;

        float w = Screen.width, h = Screen.height;
        Place(dims[0], 0f, hole.yMax, w, h);
        Place(dims[1], 0f, 0f, w, hole.yMin);
        Place(dims[2], 0f, hole.yMin, hole.xMin, hole.yMax);
        Place(dims[3], hole.xMax, hole.yMin, w, hole.yMax);

        float t = FrameThickness * unit * (1.25f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f));
        if (!visible) t = 0f;
        Place(frame[0], hole.xMin - t, hole.yMax, hole.xMax + t, hole.yMax + t);
        Place(frame[1], hole.xMin - t, hole.yMin - t, hole.xMax + t, hole.yMin);
        Place(frame[2], hole.xMin - t, hole.yMin, hole.xMin, hole.yMax);
        Place(frame[3], hole.xMax, hole.yMin, hole.xMax + t, hole.yMax);
    }

    /// <summary>Puts the box in the half of the screen the target is not in.</summary>
    void PlaceBox()
    {
        if (box == null)
            return;

        bool top = target == null
            ? MenuManager.Instance == null || !MenuManager.Instance.IsOpen
            : ScreenRect((RectTransform)target.transform, 0f).center.y < Screen.height * 0.5f;

        float edge = top ? 1f : 0f;
        var rt = box.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, edge);
        rt.anchoredPosition = new Vector2(0f, top ? -BoxMargin : BoxMargin);
    }

    static Rect ScreenRect(RectTransform rt, float padding)
    {
        // The menu canvas is Screen Space Overlay: world units are pixels.
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        return Rect.MinMaxRect(
            corners[0].x - padding, corners[0].y - padding,
            corners[2].x + padding, corners[2].y + padding);
    }

    static void Place(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
    {
        rt.anchoredPosition = new Vector2(xMin, yMin);
        rt.sizeDelta = new Vector2(Mathf.Max(0f, xMax - xMin), Mathf.Max(0f, yMax - yMin));
    }

    void BuildOverlay()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        gameObject.AddComponent<GraphicRaycaster>();

        // Invisible, over the whole screen. Its raycasts go through this component's filter.
        var blocker = NewImage("Blocker", transform, Color.clear);
        blocker.raycastTarget = true;
        overlay = blocker.rectTransform;
        overlay.anchorMin = Vector2.zero;
        overlay.anchorMax = Vector2.one;
        overlay.offsetMin = overlay.offsetMax = Vector2.zero;

        for (int i = 0; i < dims.Length; i++)
            dims[i] = NewImage("Dim", overlay, new Color(0f, 0f, 0f, DimAlpha)).rectTransform;
        for (int i = 0; i < frame.Length; i++)
            frame[i] = NewImage("Frame", overlay, UiKitSprites.Cyan).rectTransform;

        overlay.gameObject.SetActive(false);
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        image.raycastTarget = false;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = image.rectTransform.pivot = Vector2.zero;
        return image;
    }
}
