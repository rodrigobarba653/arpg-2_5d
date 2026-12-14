using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared full-screen black overlay for EventRunner cinematic fades.
/// Created on demand; survives scene loads so a fade can bridge teleports.
/// </summary>
public class ScreenFadeOverlay : MonoBehaviour
{
    public static ScreenFadeOverlay Instance { get; private set; }

    CanvasGroup group;
    Image overlay;
    Coroutine fadeRoutine;
    EventRunner owner;
    EventRunner playerFreezeOwner;

    public static ScreenFadeOverlay Ensure()
    {
        if (Instance != null)
            return Instance;

        var go = new GameObject("ScreenFadeOverlay");
        return go.AddComponent<ScreenFadeOverlay>();
    }

    public bool IsFading => fadeRoutine != null;

    public float Alpha => group != null ? group.alpha : 0f;

    /// <summary>True when a fade sequence for this runner is holding player locomotion frozen.</summary>
    public static bool HoldsPlayerFreeze(EventRunner runner)
    {
        return Instance != null &&
               runner != null &&
               Instance.playerFreezeOwner != null &&
               ReferenceEquals(Instance.playerFreezeOwner, runner);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent != null)
            transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        BuildUI();
        SetAlpha(0f, blocks: false);
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void BuildUI()
    {
        var cgo = new GameObject("Canvas");
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9000;

        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        cgo.AddComponent<GraphicRaycaster>();
        group = cgo.AddComponent<CanvasGroup>();

        var ogo = new GameObject("Overlay");
        ogo.transform.SetParent(cgo.transform, false);
        overlay = ogo.AddComponent<Image>();
        overlay.color = Color.black;
        overlay.raycastTarget = true;

        var rt = ogo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    public void SetColor(Color color)
    {
        if (overlay != null)
            overlay.color = color;
    }

    /// <summary>Starts a fade on this overlay. Safe to call again mid-fade (restarts).</summary>
    public void BeginFade(float targetAlpha, float duration, EventRunner runner)
    {
        EnsureReady();
        owner = runner;

        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }

        fadeRoutine = StartCoroutine(FadeRoutine(Mathf.Clamp01(targetAlpha), Mathf.Max(0f, duration)));
    }

    IEnumerator FadeRoutine(float targetAlpha, float duration)
    {
        if (duration <= 0.0001f)
        {
            SetAlpha(targetAlpha, blocks: targetAlpha > 0.01f);
            fadeRoutine = null;
            yield break;
        }

        float start = group.alpha;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float a = Mathf.Lerp(start, targetAlpha, Mathf.Clamp01(t / duration));
            SetAlpha(a, blocks: a > 0.01f);
            yield return null;
        }

        SetAlpha(targetAlpha, blocks: targetAlpha > 0.01f);
        fadeRoutine = null;
    }

    public void BeginPlayerFreeze(EventRunner runner)
    {
        if (runner == null)
            return;
        playerFreezeOwner = runner;
        var motor = Party.Active != null ? Party.Active.GetComponent<PlayerMotor>() : null;
        TeleportAction.FreezePlayer(motor);
    }

    public void EndPlayerFreeze(EventRunner runner)
    {
        if (playerFreezeOwner != null && runner != null && !ReferenceEquals(playerFreezeOwner, runner))
            return;
        var motor = Party.Active != null ? Party.Active.GetComponent<PlayerMotor>() : null;
        TeleportAction.UnfreezePlayer(motor);
        playerFreezeOwner = null;
    }

    public void HideImmediate()
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }

        SetAlpha(0f, blocks: false);
        owner = null;
        if (playerFreezeOwner != null)
        {
            var motor = Party.Active != null ? Party.Active.GetComponent<PlayerMotor>() : null;
            TeleportAction.UnfreezePlayer(motor);
            playerFreezeOwner = null;
        }
    }

    /// <summary>Clear the overlay / player freeze if this runner owns them (cancel safety).</summary>
    public static void ReleaseForRunner(EventRunner runner)
    {
        if (Instance == null || runner == null)
            return;

        bool ownsFade = Instance.owner == null || ReferenceEquals(Instance.owner, runner);
        bool ownsFreeze = Instance.playerFreezeOwner != null &&
                          ReferenceEquals(Instance.playerFreezeOwner, runner);

        if (!ownsFade && !ownsFreeze)
            return;

        if (ownsFade)
            Instance.HideImmediate();
        else
            Instance.EndPlayerFreeze(runner);
    }

    void EnsureReady()
    {
        if (group == null || overlay == null)
            BuildUI();
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
        group.gameObject.SetActive(true);
    }

    void SetAlpha(float alpha, bool blocks)
    {
        if (group == null)
            return;
        group.alpha = Mathf.Clamp01(alpha);
        group.blocksRaycasts = blocks;
        group.interactable = blocks;
    }
}
