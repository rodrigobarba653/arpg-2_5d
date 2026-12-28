using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Colors of a menu button or card: resting, focused (keyboard, gamepad or mouse) and
/// "current" (its panel is the one on screen). Paints the plate, the label and the outline
/// together, which the Button's own color tint cannot do. Set the Button transition to None.
/// </summary>
[DisallowMultipleComponent]
public class MenuButtonVisual : MonoBehaviour,
    ISelectHandler, IDeselectHandler, IPointerEnterHandler, IPointerExitHandler
{
    [Header("Parts (all optional)")]
    public Graphic plate;
    public Graphic label;
    public Graphic outline;

    [Tooltip("Active while this button's panel is the one on screen. The owner of the panels toggles it.")]
    public GameObject currentMarker;

    [Header("Resting")]
    public Color plateColor = new Color32(0x22, 0x2B, 0x32, 0xFF);
    public Color labelColor = new Color32(0x63, 0xD5, 0xCC, 0xFF);
    public Color outlineColor = new Color32(0xE3, 0x63, 0x62, 0xFF);

    [Header("Focused")]
    public Color focusedPlateColor = new Color32(0xE3, 0x63, 0x62, 0xFF);
    public Color focusedLabelColor = Color.white;
    public Color focusedOutlineColor = new Color32(0x63, 0xD5, 0xCC, 0xFF);

    [Header("Current, without focus")]
    public Color currentPlateColor = new Color32(0x7A, 0x3A, 0x40, 0xFF);
    public Color currentLabelColor = Color.white;

    bool selected;
    bool hovered;
    bool current;

    void OnEnable()
    {
        selected = EventSystem.current != null
            && EventSystem.current.currentSelectedGameObject == gameObject;
        current = IsCurrent;
        Paint();
    }

    void OnDisable()
    {
        selected = false;
        hovered = false;
    }

    void LateUpdate()
    {
        if (current == IsCurrent) return;
        current = IsCurrent;
        Paint();
    }

    bool IsCurrent => currentMarker != null && currentMarker.activeSelf;

    public void OnSelect(BaseEventData eventData) { selected = true; Paint(); }
    public void OnDeselect(BaseEventData eventData) { selected = false; Paint(); }
    public void OnPointerEnter(PointerEventData eventData) { hovered = true; Paint(); }
    public void OnPointerExit(PointerEventData eventData) { hovered = false; Paint(); }

    void Paint()
    {
        bool focused = selected || hovered;
        if (plate != null)
            plate.color = focused ? focusedPlateColor : current ? currentPlateColor : plateColor;
        if (label != null)
            label.color = focused ? focusedLabelColor : current ? currentLabelColor : labelColor;
        if (outline != null)
            outline.color = focused ? focusedOutlineColor : outlineColor;
    }
}
