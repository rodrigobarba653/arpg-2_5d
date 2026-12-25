using UnityEngine;
using UnityEngine.UI;

/// <summary>One diamond of the action buttons: blurred background, frame and icon.</summary>
[DisallowMultipleComponent]
public class ActionButtonTile : MonoBehaviour
{
    [Tooltip("Dark plate. Its alpha is how much the color covers the blurred scene.")]
    public Image fill;
    public Image frame;

    [Tooltip("What the button does outside spell aim.")]
    public Image actionIcon;

    [Tooltip("Spell equipped on this button. Shown while aiming spells.")]
    public Image spellIcon;

    float spellBlend;
    float lightBlend;

    /// <param name="aiming">Spell aim is held.</param>
    /// <param name="spell">Spell equipped on this button, or null.</param>
    /// <param name="spellReady">The spell can be cast now.</param>
    /// <param name="highlighted">Light version, when the button has something to do.</param>
    /// <param name="step">How far the transitions advance this frame (0 to 1).</param>
    public void Tick(ActionButtonsHud style, bool aiming, SpellItem spell, bool spellReady,
        bool highlighted, float step)
    {
        spellBlend = Mathf.MoveTowards(spellBlend, aiming ? 1f : 0f, step);
        lightBlend = Mathf.MoveTowards(lightBlend, highlighted ? 1f : 0f, step);

        Sprite icon = spell != null ? spell.icon : null;
        if (aiming && spellIcon.sprite != icon)
            spellIcon.sprite = icon;
        bool empty = spellIcon.sprite == null;

        fill.color = Color.Lerp(style.fillColor, style.lightFillColor, lightBlend);

        Color frameColor = Color.Lerp(style.frameColor, style.aimFrameColor, spellBlend);
        if (empty)
            frameColor.a *= Mathf.Lerp(1f, style.emptySlotAlpha, spellBlend);
        frame.color = frameColor;

        // The first half hides the action icon, the second half shows the spell.
        Color actionColor = Color.Lerp(style.iconColor, style.lightIconColor, lightBlend);
        actionColor.a *= Mathf.Clamp01(1f - spellBlend * 2f);
        actionIcon.color = actionColor;

        float shown = empty ? 0f : Mathf.Clamp01(spellBlend * 2f - 1f);
        spellIcon.color = new Color(1f, 1f, 1f, shown * (spellReady ? 1f : style.blockedSpellAlpha));
    }
}
