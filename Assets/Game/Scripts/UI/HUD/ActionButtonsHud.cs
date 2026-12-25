using UnityEngine;

/// <summary>
/// The four face buttons at the bottom right: Attack (west), Action (north), Jump (south) and
/// Roll (east). While spell aim (R2 / R) is held they show the spells equipped on the active
/// character. The Action button turns light when the player shows the "!" prompt.
/// </summary>
[DisallowMultipleComponent]
public class ActionButtonsHud : MonoBehaviour
{
    const float ReferenceHeight = 1080f;

    [Tooltip("In SpellSlotDir order: west, north, south, east.")]
    public ActionButtonTile[] tiles = new ActionButtonTile[PlayerMagic.SlotCount];

    [Header("Normal")]
    [Tooltip("Alpha = how much the color covers the blurred scene.")]
    public Color fillColor = new Color(0.11f, 0.08f, 0.122f, 0.82f);
    public Color frameColor = new Color(0.8902f, 0.3882f, 0.3843f, 1f);
    public Color iconColor = new Color(0.976f, 0.918f, 0.827f, 1f);

    [Header("Light (action available)")]
    public Color lightFillColor = new Color(0.976f, 0.918f, 0.827f, 0.95f);
    public Color lightIconColor = new Color(0.129f, 0.094f, 0.141f, 1f);

    [Header("Spell aim (R2 / keyboard R)")]
    public Color aimFrameColor = new Color(0.38039216f, 0.8509804f, 0.8235294f, 1f);
    [Tooltip("Frame opacity of a button with no spell.")]
    [Range(0f, 1f)] public float emptySlotAlpha = 0.45f;
    [Tooltip("Icon opacity while the spell is on cooldown or there is not enough mana.")]
    [Range(0f, 1f)] public float blockedSpellAlpha = 0.35f;

    [Tooltip("Seconds of each change.")]
    [Min(0.01f)] public float transitionTime = 0.14f;

    RectTransform canvasRect;
    PlayerHealth member;
    PlayerMagic magic;
    PlayerInteractionPrompt prompt;

    void Awake()
    {
        canvasRect = GetComponentInParent<Canvas>().rootCanvas.transform as RectTransform;
    }

    void Update()
    {
        // The HUD canvas works in pixels: keep the same size on every resolution.
        transform.localScale = Vector3.one * (canvasRect.rect.height / ReferenceHeight);

        BindActiveMember();

        bool aiming = MagicCastInput.BlocksFaceButtons
            && !GamePause.IsPaused
            && !GameplayLock.IsLocked(GameplayLockChannels.Magic);
        bool canAct = prompt != null
            && prompt.CurrentState == InteractPromptState.Interaction
            && !GameplayLock.IsLocked(GameplayLockChannels.Interact);
        float step = Time.unscaledDeltaTime / transitionTime;

        for (int i = 0; i < tiles.Length; i++)
        {
            SpellItem spell = magic != null ? magic.GetEquipped(i) : null;
            bool ready = aiming && spell != null && magic.GetCastBlockReason(i) == null;
            bool highlighted = !aiming && canAct && i == (int)SpellSlotDir.North;
            tiles[i].Tick(this, aiming, spell, ready, highlighted, step);
        }
    }

    void BindActiveMember()
    {
        PlayerHealth active = Party.Active;
        if (active == member)
            return;

        member = active;
        magic = active != null ? active.GetComponent<PlayerMagic>() : null;
        prompt = active != null ? active.GetComponentInChildren<PlayerInteractionPrompt>(true) : null;
    }
}
