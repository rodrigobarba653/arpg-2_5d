using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One cell in the Items grid. Pure text: "Potion x3". The whole slot is the
/// Button — clicking it tries to use the item.
///
/// Every slot stays interactable so keyboard/gamepad navigation can land on
/// every item (otherwise Unity skips non-interactable buttons and you can
/// only select one slot). Items that are never used from the menu (keys, craft)
/// are dimmed and only play the cancel sound. Who can take a usable item is
/// decided in the ItemTargetSelector, one character at a time.
/// </summary>
[RequireComponent(typeof(Button))]
public class ItemSlotWidget : MonoBehaviour
{
    [Header("Visual")]
    [Tooltip("Text that shows the item: 'Potion x3'.")]
    public TMP_Text label;

    [Header("Format")]
    [Tooltip("Format string. {0} = item name, {1} = count.")]
    public string format = "{0} x{1}";

    [Header("Disabled Look")]
    [Tooltip("Label alpha of items that are never used from the menu (keys, craft).")]
    [Range(0f, 1f)]
    public float disabledLabelAlpha = 0.35f;

    Button button;
    ItemDefinition item;
    int count;
    bool usable;

    /// <summary>Fired when the slot of a usable item is clicked.</summary>
    public event Action<ItemDefinition> OnUseClicked;

    void Awake()
    {
        button = GetComponent<Button>();
        if (button != null)
            button.onClick.AddListener(HandleClicked);
    }

    public void Bind(ItemDefinition item, int count)
    {
        this.item = item;
        this.count = count;

        Refresh();
    }

    void Refresh()
    {
        if (item == null)
        {
            if (label != null) label.text = "";
            if (button != null) button.interactable = false;
            usable = false;
            return;
        }

        // The button stays interactable ALWAYS so it can be navigated to with
        // D-Pad / arrow keys. Whether it can be USED is a separate concept
        // tracked in usable and shown via dimming.
        if (button != null)
            button.interactable = true;

        if (label != null)
        {
            string name = string.IsNullOrEmpty(item.displayName) ? item.name : item.displayName;
            label.text = string.Format(format, name, count);
        }

        usable = item.IsUsable;

        if (label != null)
        {
            Color c = label.color;
            c.a = usable ? 1f : disabledLabelAlpha;
            label.color = c;
        }
    }

    void HandleClicked()
    {
        if (item == null) return;

        if (!usable)
        {
            MenuManager.PlayCancelSound();
            return;
        }

        MenuManager.PlaySelectSound();
        OnUseClicked?.Invoke(item);
    }
}
