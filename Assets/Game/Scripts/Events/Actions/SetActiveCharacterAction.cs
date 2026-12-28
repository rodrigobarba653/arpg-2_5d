using System.Collections;
using UnityEngine;

/// <summary>
/// Puts a party member in control, for events written for one character.
/// The new character takes the place of the previous one.
/// </summary>
[System.Serializable]
public class SetActiveCharacterAction : EventAction
{
    public EventPartyCharacter character = EventPartyCharacter.Jyn;

    public override string DisplayName => $"Set Active Character ({character})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (!Party.SetActiveByCharacterId(EventPartyCharacterUtil.ToCharacterId(character)))
        {
            ctx?.RequestStop($"party member '{character}' not found");
            yield break;
        }

        // The swap shows the new body on the next frame.
        yield return null;
        ctx?.Log($"Active character → {character}.");
    }
}
