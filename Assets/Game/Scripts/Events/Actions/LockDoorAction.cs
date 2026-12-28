using System.Collections;
using UnityEngine;

/// <summary>
/// Keeps doors shut for the player (arena fights, cutscenes) or gives them back.
/// Locking also closes a door that was open. The lock is not saved.
/// </summary>
[System.Serializable]
public class LockDoorAction : EventAction
{
    public SimpleDoor[] doors;

    [Tooltip("On = the player cannot open them. Off = they work normally again.")]
    public bool locked = true;

    public override string DisplayName =>
        $"{(locked ? "Lock" : "Release")} Doors (×{(doors != null ? doors.Length : 0)})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (doors == null)
            yield break;

        for (int i = 0; i < doors.Length; i++)
        {
            var door = doors[i];
            if (door == null)
                continue;

            door.SetEventLocked(locked);
            if (locked && (door.IsOpen || door.IsMoving))
                door.SetStateImmediate(false, door.IsUnlocked, writePersist: false);
        }

        ctx?.Log($"Doors {(locked ? "locked" : "released")}.");
    }
}
