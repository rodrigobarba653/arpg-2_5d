/// <summary>
/// Explicit party member for EventRunner item/equipment actions.
/// Maps to <see cref="CharacterDefinition.id"/>.
/// </summary>
public enum EventPartyCharacter
{
    Ax = 0,
    Jyn = 1,
}

public static class EventPartyCharacterUtil
{
    public static string ToCharacterId(EventPartyCharacter character)
    {
        return character switch
        {
            EventPartyCharacter.Jyn => "Jyn",
            _ => "Ax",
        };
    }

    public static PlayerHealth Find(EventPartyCharacter character)
    {
        return Party.FindByCharacterId(ToCharacterId(character));
    }

    public static PlayerEquipment FindEquipment(EventPartyCharacter character, out string failure)
    {
        failure = null;
        var health = Find(character);
        if (health == null)
        {
            failure = $"party member '{ToCharacterId(character)}' not found";
            return null;
        }

        var equipment = health.GetComponent<PlayerEquipment>();
        if (equipment == null)
        {
            failure = $"'{ToCharacterId(character)}' has no PlayerEquipment";
            return null;
        }

        return equipment;
    }

    public static PlayerMagic FindMagic(EventPartyCharacter character, out string failure)
    {
        failure = null;
        var health = Find(character);
        if (health == null)
        {
            failure = $"party member '{ToCharacterId(character)}' not found";
            return null;
        }

        var magic = health.GetComponent<PlayerMagic>();
        if (magic == null)
        {
            failure = $"'{ToCharacterId(character)}' has no PlayerMagic";
            return null;
        }

        return magic;
    }
}
