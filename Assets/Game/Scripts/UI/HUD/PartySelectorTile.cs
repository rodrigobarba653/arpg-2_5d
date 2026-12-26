using UnityEngine;
using UnityEngine.UI;

/// <summary>One character box of the selector: frame, background and face.</summary>
[DisallowMultipleComponent]
public class PartySelectorTile : MonoBehaviour
{
    public Image fill;
    public Image frame;
    [Tooltip("Full body portrait. Its parent masks everything below the face.")]
    public Image portrait;

    float highlight;

    public float Highlight => highlight;

    public void Show(CharacterDefinition character, bool selected)
    {
        Sprite sprite = character != null ? character.portrait : null;
        portrait.sprite = sprite;
        portrait.enabled = sprite != null;
        if (sprite != null)
        {
            // As wide as the box, hanging from its top edge: the box ends at the shoulders.
            float width = ((RectTransform)portrait.transform.parent).rect.width;
            portrait.rectTransform.sizeDelta =
                new Vector2(width, width * sprite.rect.height / sprite.rect.width);
        }

        highlight = selected ? 1f : 0f;
    }

    public void Tick(PartySelectorHud style, bool selected, float step)
    {
        highlight = Mathf.MoveTowards(highlight, selected ? 1f : 0f, step);
        float eased = Mathf.SmoothStep(0f, 1f, highlight);

        transform.localScale = Vector3.one * Mathf.Lerp(style.restScale, 1f, eased);
        fill.color = Color.Lerp(style.fillColor, style.selectedFillColor, eased);
        frame.color = Color.Lerp(style.frameColor, style.selectedFrameColor, eased);
        portrait.color = Color.Lerp(style.restPortraitColor, Color.white, eased);
    }
}
