using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Makes the player equip things from the pause menu, step by step, with dialogue boxes and
/// every other option blocked (see <see cref="MenuGuide"/>). Each step is one weapon part or
/// one spell for one party member. Closes the menu at the end and optionally shows a notice.
///
/// The items must already be in the inventory: grant them earlier in the event
/// (Grant Rewards; Grant Spell with Auto Equip off).
/// </summary>
[System.Serializable]
public class MenuTutorialAction : EventAction
{
    [System.Serializable]
    public class Step
    {
        [Tooltip("Weapon Part (Equipment panel) or Spell (Magic panel).")]
        public ItemDefinition item;

        [Tooltip("Who equips it.")]
        public EventPartyCharacter character = EventPartyCharacter.Jyn;

        [Tooltip("Spells only. Slot to use: 0=West, 1=North, 2=South, 3=East. -1 = first empty.")]
        [Range(-1, PlayerMagic.SlotCount - 1)]
        public int spellSlot = -1;

        [Header("Lines — {item} and {character} are replaced")]
        [Tooltip("Before the step. The player confirms it. Empty = no line.")]
        [TextArea(1, 3)] public string introLine = "";

        [Tooltip("While the sidebar button is highlighted. Empty = default line.")]
        [TextArea(1, 3)] public string panelLine = "";

        [Tooltip("Weapon parts only: while the character is highlighted. Empty = default line.")]
        [TextArea(1, 3)] public string characterLine = "";

        [Tooltip("While the slot is highlighted. Empty = default line.")]
        [TextArea(1, 3)] public string slotLine = "";

        [Tooltip("While the item is highlighted in the list. Empty = default line.")]
        [TextArea(1, 3)] public string itemLine = "";

        [Tooltip("After equipping it. The player confirms it. Empty = no line.")]
        [TextArea(1, 3)] public string doneLine = "";
    }

    [Header("Who talks")]
    public string speakerName = "";
    public Sprite speakerPortrait;

    [Header("Opening the menu")]
    [Tooltip("On = the player has to press the menu button. Off = the menu opens by itself.")]
    public bool playerOpensMenu = true;

    [Tooltip("Shown until the player opens the menu. Empty = default line.")]
    [TextArea(1, 3)] public string openMenuLine = "";

    public List<Step> steps = new List<Step>();

    [Header("Notice after closing the menu")]
    [Tooltip("Empty = no notice.")]
    public string noticeText = "";
    public Sprite noticeIcon;

    // Longest wait for a button that does not show up before equipping the item directly,
    // so a menu problem can never leave the player locked in.
    const float LostTargetSeconds = 4f;

    enum Stage { None, Panel, Character, Slot, Item }

    MenuGuide guide;
    bool openedMenu;

    public override string DisplayName
    {
        get
        {
            var names = new List<string>();
            foreach (var step in steps)
                names.Add(step != null && step.item != null ? step.item.displayName : "?");
            return $"Menu Tutorial ({string.Join(", ", names)})";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        openedMenu = false;

        foreach (var step in steps)
        {
            if (!Validate(step, out string failure))
            {
                ctx?.RequestStop(failure);
                yield break;
            }
        }

        var menu = MenuManager.Instance;
        if (menu == null || menu.IsBlockedInCurrentScene)
        {
            Debug.LogWarning("[MenuTutorial] No menu in this scene — equipping everything without the tutorial.");
            foreach (var step in steps)
                EquipDirectly(step);
        }
        else
        {
            guide = MenuGuide.Begin(speakerName, speakerPortrait);

            if (playerOpensMenu)
            {
                guide.Show(OrDefault(openMenuLine, "Press START (or ESC) to open the menu."));
                while (!menu.TogglePressed)
                    yield return null;
                guide.HideBox();
            }

            menu.OpenForEvent();
            openedMenu = true;
            // Let the television effect finish before pointing at anything.
            yield return new WaitForSecondsRealtime(0.5f);

            foreach (var step in steps)
                yield return RunStep(step, menu);

            CloseModals(menu, null);
            yield return null;
            yield return null;
            menu.Close();
            while (menu != null && menu.IsOpen)
                yield return null;

            openedMenu = false;
            guide.End();
            guide = null;
        }

        if (!string.IsNullOrEmpty(noticeText))
        {
            RewardNoticePanel.Enqueue(noticeText, noticeIcon);
            yield return RewardNoticePanel.WaitUntilIdle();
        }
    }

    public override void Cancel(EventContext ctx)
    {
        if (guide != null)
            guide.End();
        guide = null;

        if (openedMenu && MenuManager.Instance != null)
        {
            CloseModals(MenuManager.Instance, null);
            MenuManager.Instance.Close();
        }

        openedMenu = false;
        RewardNoticePanel.CancelAll();
    }

    IEnumerator RunStep(Step step, MenuManager menu)
    {
        if (IsEquipped(step))
            yield break;

        yield return guide.Say(Fill(step.introLine, step));

        var shown = Stage.None;
        float lost = 0f;
        while (!IsEquipped(step))
        {
            var stage = menu.IsOpen ? FindTarget(step, menu, out Selectable target) : NoTarget(out target);
            guide.PointAt(target);

            if (target == null)
            {
                lost += Time.unscaledDeltaTime;
                if (lost > LostTargetSeconds)
                {
                    Debug.LogWarning($"[MenuTutorial] No button found for '{step.item.displayName}' — equipping it directly.");
                    EquipDirectly(step);
                    break;
                }
            }
            else
            {
                lost = 0f;
                if (stage != shown)
                {
                    shown = stage;
                    guide.Show(Fill(LineFor(step, stage), step));
                }
            }

            yield return null;
        }

        guide.PointAt(null);
        guide.HideBox();

        if (step.item is SpellItem spell)
            SelectSpell(step, spell);

        // The list closes itself on the next frame and gives the focus back.
        yield return null;
        yield return null;
        yield return guide.Say(Fill(step.doneLine, step));
    }

    static Stage NoTarget(out Selectable target)
    {
        target = null;
        return Stage.None;
    }

    // ---------- Where is the next button? Read from the menu itself, so it is always right. ----------

    static Stage FindTarget(Step step, MenuManager menu, out Selectable target)
    {
        target = null;
        bool isSpell = step.item is SpellItem;
        MenuPanel panel = isSpell
            ? (MenuPanel)menu.FindPanel<MagicPanel>(out int index)
            : menu.FindPanel<EquipmentPanel>(out index);
        if (panel == null)
            return Stage.None;

        if (menu.CurrentPanelIndex != index)
        {
            if (!CloseModals(menu, panel))
                target = menu.sidebarButtons[index];
            return Stage.Panel;
        }

        PlayerHealth player = EventPartyCharacterUtil.Find(step.character);
        return isSpell
            ? FindSpellTarget(step, (MagicPanel)panel, player, out target)
            : FindPartTarget((WeaponPart)step.item, (EquipmentPanel)panel, player, out target);
    }

    static Stage FindPartTarget(WeaponPart part, EquipmentPanel panel, PlayerHealth player, out Selectable target)
    {
        target = null;
        var slots = panel.weaponSlotsPanel;
        var list = slots != null ? slots.partSelectorPanel : null;

        if (list != null && list.gameObject.activeInHierarchy)
        {
            target = list.FindRow(part);
            return Stage.Item;
        }

        if (slots != null && slots.gameObject.activeInHierarchy)
        {
            target = slots.GetSlotButton(part.partKind);
            return Stage.Slot;
        }

        target = panel.FindRow(player);
        return Stage.Character;
    }

    static Stage FindSpellTarget(Step step, MagicPanel panel, PlayerHealth player, out Selectable target)
    {
        var list = panel.spellSelectorPanel;
        if (list != null && list.gameObject.activeInHierarchy)
        {
            target = list.FindRow((SpellItem)step.item);
            return Stage.Item;
        }

        target = panel.FindSlotButton(player, ResolveSpellSlot(step));
        return Stage.Slot;
    }

    /// <summary>Closes the lists that belong to another panel. True if something was still open.</summary>
    static bool CloseModals(MenuManager menu, MenuPanel except)
    {
        bool any = false;

        var equipment = menu.FindPanel<EquipmentPanel>(out _);
        if (equipment != null && equipment != except && equipment.weaponSlotsPanel != null)
        {
            var slots = equipment.weaponSlotsPanel;
            if (slots.partSelectorPanel != null && slots.partSelectorPanel.gameObject.activeInHierarchy)
            {
                slots.partSelectorPanel.Close();
                any = true;
            }

            if (slots.gameObject.activeInHierarchy)
            {
                slots.Close();
                any = true;
            }
        }

        var magic = menu.FindPanel<MagicPanel>(out _);
        if (magic != null && magic != except && magic.spellSelectorPanel != null
            && magic.spellSelectorPanel.gameObject.activeInHierarchy)
        {
            magic.spellSelectorPanel.Close();
            any = true;
        }

        return any;
    }

    // ---------- Equipment state ----------

    static bool Validate(Step step, out string failure)
    {
        failure = null;
        if (step == null || step.item == null)
        {
            failure = "Menu Tutorial has a step without an item";
            return false;
        }

        if (step.item is WeaponPart part)
        {
            var equipment = EventPartyCharacterUtil.FindEquipment(step.character, out failure);
            if (equipment == null)
                return false;
            if (equipment.CurrentWeapon == null || equipment.CurrentWeapon.FindSlotIndexForKind(part.partKind) < 0)
                failure = $"Menu Tutorial: '{part.displayName}' does not fit the weapon of {step.character}";
        }
        else if (step.item is SpellItem spell)
        {
            var magic = EventPartyCharacterUtil.FindMagic(step.character, out failure);
            if (magic == null)
                return false;
            if (!magic.IsCompatible(spell))
                failure = $"Menu Tutorial: {step.character} cannot use '{spell.displayName}'";
        }
        else
        {
            failure = $"Menu Tutorial: '{step.item.displayName}' is not a Weapon Part or a Spell";
        }

        if (failure == null)
        {
            var inventory = Object.FindFirstObjectByType<PlayerInventory>();
            if (inventory == null || !inventory.HasItem(step.item))
                failure = $"Menu Tutorial: '{step.item.displayName}' is not in the inventory — grant it first";
        }

        return failure == null;
    }

    static bool IsEquipped(Step step)
    {
        if (step.item is WeaponPart part)
        {
            var equipment = EventPartyCharacterUtil.FindEquipment(step.character, out _);
            return equipment != null && equipment.GetPart(part.partKind) == part;
        }

        var magic = EventPartyCharacterUtil.FindMagic(step.character, out _);
        return magic != null && SlotOf(magic, (SpellItem)step.item) >= 0;
    }

    static void EquipDirectly(Step step)
    {
        if (IsEquipped(step))
            return;

        if (step.item is WeaponPart part)
        {
            EventPartyCharacterUtil.FindEquipment(step.character, out _)?.EquipPart(part);
            return;
        }

        var spell = (SpellItem)step.item;
        EventPartyCharacterUtil.FindMagic(step.character, out _)?.Equip(spell, ResolveSpellSlot(step));
        SelectSpell(step, spell);
    }

    static void SelectSpell(Step step, SpellItem spell)
    {
        var magic = EventPartyCharacterUtil.FindMagic(step.character, out _);
        if (magic != null)
            magic.SetSelectedSlot(SlotOf(magic, spell));
    }

    static int ResolveSpellSlot(Step step)
    {
        if (step.spellSlot >= 0)
            return step.spellSlot;
        var magic = EventPartyCharacterUtil.FindMagic(step.character, out _);
        return magic != null ? Mathf.Max(0, magic.FirstEmptySlot()) : 0;
    }

    static int SlotOf(PlayerMagic magic, SpellItem spell)
    {
        for (int i = 0; i < PlayerMagic.SlotCount; i++)
            if (magic.GetEquipped(i) == spell)
                return i;
        return -1;
    }

    // ---------- Text ----------

    static string LineFor(Step step, Stage stage)
    {
        bool isSpell = step.item is SpellItem;
        switch (stage)
        {
            case Stage.Panel:
                return OrDefault(step.panelLine, isSpell ? "Open the Magic section." : "Open the Weapons section.");
            case Stage.Character:
                return OrDefault(step.characterLine, "Select {character}.");
            case Stage.Slot:
                return OrDefault(step.slotLine, isSpell ? "Choose this slot for the spell." : "This is the slot for {item}. Select it.");
            default:
                return OrDefault(step.itemLine, "Select {item} to equip it.");
        }
    }

    static string OrDefault(string text, string fallback) => string.IsNullOrEmpty(text) ? fallback : text;

    static string Fill(string text, Step step)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        return text.Replace("{item}", step.item.displayName)
                   .Replace("{character}", EventPartyCharacterUtil.ToCharacterId(step.character));
    }
}
