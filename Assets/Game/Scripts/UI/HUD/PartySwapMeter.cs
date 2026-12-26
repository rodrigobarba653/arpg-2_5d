using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The charge of the character change, next to the life and mana bars. Drains while the
/// selector is open and refills afterwards. Bright means it can be used.
/// </summary>
[DisallowMultipleComponent]
public class PartySwapMeter : MonoBehaviour
{
    const float FlashSeconds = 0.35f;

    public CanvasGroup group;
    public Image frame;
    [Tooltip("Shortened from the right by its anchor.")]
    public Image fill;

    [Header("Colors")]
    public Color readyColor = new Color(0.38039216f, 0.8509804f, 0.8235294f, 1f);
    public Color refillingColor = new Color(0.2f, 0.44f, 0.45f, 1f);
    public Color frameColor = new Color(0.8902f, 0.3882f, 0.3843f, 1f);

    float flash;
    Color flashColor;
    float shownDenial = float.NegativeInfinity;
    bool wasReady = true;

    void Update()
    {
        PartySwapInput swap = PartySwapInput.Instance;
        bool useful = swap != null && Party.MemberCount > 1;
        group.alpha = useful ? 1f : 0f;
        if (!useful)
            return;

        bool ready = swap.Charge >= 1f;
        if (ready && !wasReady)
            Flash(Color.white);
        wasReady = ready;

        if (swap.DeniedTime > shownDenial)
        {
            shownDenial = swap.DeniedTime;
            Flash(frameColor);
        }

        flash = Mathf.MoveTowards(flash, 0f, Time.unscaledDeltaTime / FlashSeconds);
        Color color = ready || swap.IsSelecting ? readyColor : refillingColor;
        fill.color = Color.Lerp(color, flashColor, flash);
        frame.color = Color.Lerp(frameColor, Color.white, flash);
        fill.rectTransform.anchorMax = new Vector2(swap.Charge, 1f);
    }

    void Flash(Color color)
    {
        flash = 1f;
        flashColor = color;
    }
}
