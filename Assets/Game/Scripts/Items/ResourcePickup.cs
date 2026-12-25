using UnityEngine;

/// <summary>Restores health or mana, or gives varium, to the character that collects it.</summary>
[DisallowMultipleComponent]
public class ResourcePickup : WorldPickup
{
    public enum Resource
    {
        Health,
        Mana,
        Varium
    }

    public Resource resource;

    [Min(1)] public int amount = 1;

    [Header("Lifetime")]
    [Tooltip("Seconds until it disappears if nobody takes it. 0 = never.")]
    [Min(0f)] public float lifetime = 20f;

    [Tooltip("It blinks during its last seconds.")]
    [Min(0f)] public float blinkTime = 4f;

    [Header("FX")]
    public AudioClip pickupSound;

    [Range(0f, 1f)] public float pickupVolume = 0.35f;

    const float BlinkInterval = 0.12f;

    PickupAbsorb absorb;
    Renderer[] renderers;
    float age;

    void Awake()
    {
        absorb = GetComponent<PickupAbsorb>();
        renderers = GetComponentsInChildren<Renderer>();
    }

    void Update()
    {
        if (lifetime <= 0f)
            return;

        // Never disappears on its way to the player.
        bool absorbing = absorb != null && absorb.IsAbsorbing;
        if (!absorbing)
            age += Time.deltaTime;

        if (age >= lifetime)
        {
            Destroy(gameObject);
            return;
        }

        bool blinking = !absorbing && age >= lifetime - blinkTime;
        bool visible = !blinking || (int)(age / BlinkInterval) % 2 == 0;
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].enabled = visible;
    }

    public override void Collect(PlayerInventory collector)
    {
        var health = collector.GetComponent<PlayerHealth>();
        switch (resource)
        {
            case Resource.Health:
                // Healing does not revive.
                if (health != null && health.currentHealth > 0)
                    health.Heal(amount);
                break;
            case Resource.Mana:
                if (health != null)
                    health.RestoreMP(amount);
                break;
            case Resource.Varium:
                if (PlayerWallet.Instance != null)
                    PlayerWallet.Instance.AddVarium(amount);
                break;
        }

        AudioManager.PlaySfxOrFallback(pickupSound, transform.position, pickupVolume);
        Destroy(gameObject);
    }
}
