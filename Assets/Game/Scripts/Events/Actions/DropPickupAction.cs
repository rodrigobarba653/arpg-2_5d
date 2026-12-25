using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Drops a scene pickup where the last enemy of an encounter died. The pickup waits inactive
/// in the scene, so its Pickup Id and its place after a load stay authored.
/// </summary>
[System.Serializable]
public class DropPickupAction : EventAction
{
    const float ReachableRadius = 3f;

    public PickupDropMotion pickup;

    [Tooltip("The pickup falls where this gate counted its last kill. Empty = where it is placed in the scene.")]
    public EncounterKillGate gate;

    public override string DisplayName => $"Drop Pickup ({(pickup != null ? pickup.name : "?")})";

    public override IEnumerator Execute(EventContext ctx)
    {
        if (pickup == null)
        {
            Debug.LogWarning("[DropPickupAction] Pickup reference is missing.", ctx?.Runner);
            yield break;
        }

        Vector3 floor = pickup.FloorPoint;
        if (gate != null)
        {
            // Never leave it inside a wall or off the walkable floor.
            if (NavMesh.SamplePosition(gate.LastKillPosition, out NavMeshHit hit, ReachableRadius, NavMesh.AllAreas))
                floor = hit.position;
            else
                Debug.LogWarning("[DropPickupAction] No walkable floor near the last kill. Using the scene position.", ctx?.Runner);
        }

        pickup.gameObject.SetActive(true);
        pickup.Drop(floor);
    }
}
