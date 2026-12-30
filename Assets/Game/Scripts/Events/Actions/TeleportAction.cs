using System.Collections;
using UnityEngine;

/// <summary>
/// Instantly moves the active player, an NPC, or any Transform to a marker,
/// world point, or another character. Optionally sets facing after the snap
/// (keep, marker forward, world direction, look-at, or face the destination).
/// </summary>
[System.Serializable]
public class TeleportAction : EventAction
{
    public enum TargetMode
    {
        Character = 0,
        Transform = 1,
    }

    public enum DestinationMode
    {
        Marker = 0,
        WorldPosition = 1,
        /// <summary>Snap beside/onto another character (player or explicit NPC Transform).</summary>
        Character = 2,
    }

    /// <summary>Where to land relative to the Marker (local: Forward = North).</summary>
    public enum MarkerSlot
    {
        OnMarker = 0,
        North = 1,
        South = 2,
        East = 3,
        West = 4,
        NorthEast = 5,
        NorthWest = 6,
        SouthEast = 7,
        SouthWest = 8,
    }

    public enum FacingMode
    {
        Keep = 0,
        MarkerForward = 1,
        WorldDirection = 2,
        LookAt = 3,
        /// <summary>Look at the destination Character / Marker after landing.</summary>
        FaceDestination = 4,
    }

    [Tooltip("Character = player/NPC motors. Transform = any scene object.")]
    public TargetMode targetMode = TargetMode.Character;

    public ScriptedCharacterTarget character = new ScriptedCharacterTarget();

    [Tooltip("Used when Target Mode = Transform.")]
    public Transform objectTransform;

    public DestinationMode destinationMode = DestinationMode.Marker;

    [Tooltip("Used when Destination Mode = Marker. Also supplies forward when Facing = Marker Forward.")]
    public Transform destination;

    [Tooltip("Where on/around the Marker to appear. North = marker forward.")]
    public MarkerSlot markerSlot = MarkerSlot.OnMarker;

    [Tooltip("Distance from the Marker when Slot is not On Marker.")]
    [Min(0f)]
    public float markerSlotDistance = 1.5f;

    [Tooltip("Used when Destination Mode = World Position.")]
    public Vector3 worldPosition;

    [Tooltip("Used when Destination Mode = Character. Who to teleport to (Active Player or Explicit NPC).")]
    public ScriptedCharacterTarget destinationCharacter = new ScriptedCharacterTarget
    {
        source = ScriptedCharacterSource.Explicit,
    };

    [Tooltip("Offset from the destination character. Local = rotated by their yaw; World = raw XYZ.")]
    public Vector3 characterOffset = new Vector3(0f, 0f, 1.5f);

    [Tooltip("If on, Character Offset is in the destination character's local space (XZ yaw).")]
    public bool characterOffsetInLocalSpace = true;

    [Tooltip("Player/NPC land with their feet on the floor under the destination, even if its pivot floats above it.")]
    public bool snapToGround = true;

    [Tooltip("How the body faces after the teleport. Face Destination = look at the marker/NPC you teleported to.")]
    public FacingMode facingMode = FacingMode.FaceDestination;

    [Tooltip("Used when Facing = World Direction (Y ignored for characters).")]
    public Vector3 worldDirection = Vector3.forward;

    [Tooltip("Used when Facing = Look At.")]
    public Transform lookAt;

    [Tooltip("For Transform targets (and character roots): also apply yaw rotation to the Transform.")]
    public bool applyTransformYaw = true;

    [Tooltip("If on, player can move / be pushed during the snap. Off = freeze locomotion.")]
    public bool allowPlayerMovement = false;

    [Tooltip("Brief settle so hazard triggers do not yank the player right after a snap.")]
    [Min(0f)]
    public float hazardSuspendSeconds = 1.5f;

    public override string DisplayName
    {
        get
        {
            string who = targetMode == TargetMode.Transform
                ? (objectTransform != null ? objectTransform.name : "?")
                : "Character";
            string dest = destinationMode switch
            {
                DestinationMode.Marker => DescribeMarkerDest(),
                DestinationMode.Character => DescribeDestinationCharacter(),
                _ => $"({worldPosition.x:0.#},{worldPosition.z:0.#})",
            };
            return $"Teleport {who} → {dest} ({facingMode})";
        }
    }

    public override IEnumerator Execute(EventContext ctx)
    {
        if (!TryResolveBody(out Transform body, out PlayerMotor playerMotor, out ScriptedNpcMotor npcMotor, out string fail))
        {
            ctx?.RequestStop(fail);
            yield break;
        }

        if (!TryResolveDestination(out Vector3 pos, out Transform faceFocus, out string destFail))
        {
            ctx?.RequestStop(destFail);
            yield break;
        }

        if (!TryResolveFacingDir(pos, faceFocus, out Vector3 faceDir, out string faceFail))
        {
            ctx?.RequestStop(faceFail);
            yield break;
        }

        if (snapToGround && (playerMotor != null || npcMotor != null))
            pos = PlaceFeetOnGround(body, pos);

        if (playerMotor != null)
            playerMotor.EndScriptedMove(this);
        if (npcMotor != null)
            npcMotor.EndScriptedMove(this);

        if (!allowPlayerMovement && playerMotor != null)
            FreezePlayer(playerMotor);

        SnapTransform(body, pos);

        if (playerMotor != null)
            playerMotor.SetVerticalVelocity(0f);

        if (facingMode != FacingMode.Keep && faceDir.sqrMagnitude > 0.0001f)
            ApplyFacing(body, playerMotor, npcMotor, faceDir);

        if (playerMotor != null && hazardSuspendSeconds > 0f)
            HazardRespawn.SuspendForSeconds(hazardSuspendSeconds);

        ctx?.Log($"Teleport '{body.name}' → ({pos.x:0.0}, {pos.y:0.0}, {pos.z:0.0}) face={facingMode}.");
        // Keep frozen while a Fade To Black owns the freeze; otherwise unlock after one frame.
        if (!allowPlayerMovement && playerMotor != null &&
            !ScreenFadeOverlay.HoldsPlayerFreeze(ctx != null ? ctx.Runner : null))
        {
            yield return null;
            UnfreezePlayer(playerMotor);
        }
    }

    public override void Cancel(EventContext ctx)
    {
        if (allowPlayerMovement)
            return;
        if (character != null &&
            character.TryResolve(out _, out PlayerMotor playerMotor, out _, out _) &&
            playerMotor != null &&
            !ScreenFadeOverlay.HoldsPlayerFreeze(ctx != null ? ctx.Runner : null))
        {
            UnfreezePlayer(playerMotor);
        }
    }

    public static void FreezePlayer(PlayerMotor motor)
    {
        if (motor == null)
            return;
        motor.CancelKnockback();
        motor.EndScriptedMove(null);
        motor.SetVerticalVelocity(0f);
        motor.LockMovement(true);
    }

    public static void UnfreezePlayer(PlayerMotor motor)
    {
        if (motor == null)
            return;
        motor.LockMovement(false);
    }

    bool TryResolveBody(
        out Transform body,
        out PlayerMotor playerMotor,
        out ScriptedNpcMotor npcMotor,
        out string failure)
    {
        body = null;
        playerMotor = null;
        npcMotor = null;
        failure = null;

        if (targetMode == TargetMode.Transform)
        {
            if (objectTransform == null)
            {
                failure = "Teleport Transform target is missing";
                return false;
            }

            body = objectTransform;
            playerMotor = objectTransform.GetComponent<PlayerMotor>();
            if (playerMotor == null)
                playerMotor = objectTransform.GetComponentInParent<PlayerMotor>();
            npcMotor = objectTransform.GetComponent<ScriptedNpcMotor>();
            if (npcMotor == null)
                npcMotor = objectTransform.GetComponentInParent<ScriptedNpcMotor>();
            if (playerMotor != null)
                body = playerMotor.transform;
            else if (npcMotor != null)
                body = npcMotor.transform;
            return true;
        }

        return character.TryResolve(out body, out playerMotor, out npcMotor, out failure);
    }

    bool TryResolveDestination(out Vector3 pos, out Transform faceFocus, out string failure)
    {
        pos = default;
        faceFocus = null;
        failure = null;

        DestinationMode mode = destinationMode;
        if (mode == DestinationMode.WorldPosition && destination != null && worldPosition == Vector3.zero)
            mode = DestinationMode.Marker;

        switch (mode)
        {
            case DestinationMode.Marker:
                if (destination == null)
                {
                    failure = "Teleport Marker mode needs a Destination Transform";
                    return false;
                }

                pos = destination.position + ResolveMarkerSlotOffset(destination);
                faceFocus = destination;
                return true;

            case DestinationMode.Character:
            {
                if (!TryResolveDestinationCharacter(out Transform destBody, out string charFail))
                {
                    failure = charFail;
                    return false;
                }

                Vector3 offset = characterOffset;
                if (characterOffsetInLocalSpace)
                {
                    Vector3 flatFwd = destBody.forward;
                    flatFwd.y = 0f;
                    if (flatFwd.sqrMagnitude < 0.0001f)
                        flatFwd = Vector3.forward;
                    flatFwd.Normalize();
                    Vector3 flatRight = Vector3.Cross(Vector3.up, flatFwd).normalized;
                    offset = flatRight * characterOffset.x
                             + Vector3.up * characterOffset.y
                             + flatFwd * characterOffset.z;
                }

                pos = destBody.position + offset;
                faceFocus = destBody;
                return true;
            }

            default:
                pos = worldPosition;
                faceFocus = destination;
                return true;
        }
    }

    Vector3 ResolveMarkerSlotOffset(Transform marker)
    {
        if (markerSlot == MarkerSlot.OnMarker || markerSlotDistance <= 0f)
            return Vector3.zero;

        Vector3 flatFwd = marker.forward;
        flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.0001f)
            flatFwd = Vector3.forward;
        flatFwd.Normalize();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatFwd).normalized;

        Vector3 dir = markerSlot switch
        {
            MarkerSlot.North => flatFwd,
            MarkerSlot.South => -flatFwd,
            MarkerSlot.East => flatRight,
            MarkerSlot.West => -flatRight,
            MarkerSlot.NorthEast => (flatFwd + flatRight).normalized,
            MarkerSlot.NorthWest => (flatFwd - flatRight).normalized,
            MarkerSlot.SouthEast => (-flatFwd + flatRight).normalized,
            MarkerSlot.SouthWest => (-flatFwd - flatRight).normalized,
            _ => Vector3.zero,
        };

        return dir * markerSlotDistance;
    }

    bool TryResolveDestinationCharacter(out Transform destBody, out string failure)
    {
        destBody = null;
        failure = null;

        if (destinationCharacter == null)
        {
            failure = "Teleport Character destination is missing";
            return false;
        }

        if (destinationCharacter.source == ScriptedCharacterSource.Explicit
            && destinationCharacter.explicitTransform != null)
        {
            Transform t = destinationCharacter.explicitTransform;
            var player = t.GetComponentInParent<PlayerMotor>();
            if (player != null)
            {
                destBody = player.transform;
                return true;
            }

            var npc = t.GetComponentInParent<ScriptedNpcMotor>();
            if (npc != null)
            {
                destBody = npc.transform;
                return true;
            }

            destBody = t;
            return true;
        }

        if (!destinationCharacter.TryResolve(out destBody, out _, out _, out failure))
            return false;

        return destBody != null;
    }

    bool TryResolveFacingDir(
        Vector3 teleportPos,
        Transform faceFocus,
        out Vector3 faceDir,
        out string failure)
    {
        faceDir = Vector3.zero;
        failure = null;

        switch (facingMode)
        {
            case FacingMode.Keep:
                return true;

            case FacingMode.MarkerForward:
                if (destination == null)
                {
                    failure = "Teleport Facing Marker Forward needs a Destination Transform";
                    return false;
                }

                faceDir = destination.forward;
                faceDir.y = 0f;
                if (faceDir.sqrMagnitude < 0.0001f)
                    faceDir = destination.forward;
                return true;

            case FacingMode.WorldDirection:
                faceDir = worldDirection;
                faceDir.y = 0f;
                if (faceDir.sqrMagnitude < 0.0001f)
                {
                    failure = "Teleport Facing World Direction is zero";
                    return false;
                }

                return true;

            case FacingMode.LookAt:
                if (lookAt == null)
                {
                    failure = "Teleport Facing Look At needs a Look At Transform";
                    return false;
                }

                return FaceToward(lookAt.position, teleportPos, out faceDir, out failure, "Look At");

            case FacingMode.FaceDestination:
                if (faceFocus == null)
                {
                    failure = "Teleport Facing Face Destination needs a destination Marker or Character";
                    return false;
                }

                if (!FaceToward(faceFocus.position, teleportPos, out faceDir, out _, "Face Destination")
                    || faceDir.sqrMagnitude < 0.0001f)
                {
                    faceDir = faceFocus.forward;
                    faceDir.y = 0f;
                    if (faceDir.sqrMagnitude < 0.0001f)
                    {
                        failure = "Teleport Face Destination has no look direction";
                        return false;
                    }
                }

                return true;

            default:
                return true;
        }
    }

    static bool FaceToward(
        Vector3 focusPos,
        Vector3 fromPos,
        out Vector3 faceDir,
        out string failure,
        string label)
    {
        faceDir = focusPos - fromPos;
        faceDir.y = 0f;
        failure = null;
        if (faceDir.sqrMagnitude < 0.0001f)
        {
            failure = $"Teleport {label} direction is zero";
            return false;
        }

        return true;
    }

    const float GroundProbeUp = 0.5f;
    const float GroundProbeDown = 3f;

    static Vector3 PlaceFeetOnGround(Transform body, Vector3 pos)
    {
        var cc = body.GetComponentInChildren<CharacterController>();
        if (cc == null)
            return pos;

        bool found = false;
        RaycastHit ground = default;
        foreach (RaycastHit hit in Physics.RaycastAll(pos + Vector3.up * GroundProbeUp, Vector3.down,
                     GroundProbeUp + GroundProbeDown, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            if ((!found || hit.distance < ground.distance) && !IsCharacter(hit.collider))
            {
                ground = hit;
                found = true;
            }
        }
        if (!found)
            return pos;

        Transform shape = cc.transform;
        float feet = shape.TransformPoint(cc.center).y
                     - Mathf.Max(cc.height * 0.5f * Mathf.Abs(shape.lossyScale.y),
                         cc.radius * Mathf.Max(Mathf.Abs(shape.lossyScale.x), Mathf.Abs(shape.lossyScale.z)));
        pos.y = ground.point.y + cc.skinWidth + (body.position.y - feet);
        return pos;
    }

    static bool IsCharacter(Collider collider)
    {
        return collider.GetComponentInParent<CharacterController>() != null
               || collider.GetComponentInParent<ScriptedNpcMotor>() != null;
    }

    static void SnapTransform(Transform body, Vector3 pos)
    {
        var cc = body.GetComponent<CharacterController>();
        if (cc == null)
            cc = body.GetComponentInChildren<CharacterController>();

        var rb = body.GetComponent<Rigidbody>();
        if (rb == null)
            rb = body.GetComponentInParent<Rigidbody>();

        bool ccWasEnabled = false;
        if (cc != null)
        {
            ccWasEnabled = cc.enabled;
            cc.enabled = false;
        }

        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = pos;
        }

        body.position = pos;

        if (cc != null)
            cc.enabled = ccWasEnabled;

        Physics.SyncTransforms();
    }

    void ApplyFacing(Transform body, PlayerMotor playerMotor, ScriptedNpcMotor npcMotor, Vector3 faceDir)
    {
        faceDir.y = 0f;
        if (faceDir.sqrMagnitude < 0.0001f)
            return;
        faceDir.Normalize();

        if (playerMotor != null)
        {
            Vector2 face = playerMotor.WorldToFacing(faceDir);
            playerMotor.SetFacing(face);
            playerMotor.LockFacing(face);
            playerMotor.UnlockFacing();
            return;
        }

        if (npcMotor != null)
        {
            npcMotor.FaceWorldDirection(faceDir);
            return;
        }

        if (!applyTransformYaw)
            return;

        Quaternion yaw = Quaternion.LookRotation(faceDir, Vector3.up);
        body.rotation = Quaternion.Euler(0f, yaw.eulerAngles.y, 0f);
    }

    string DescribeMarkerDest()
    {
        string name = destination != null ? destination.name : "?";
        return markerSlot == MarkerSlot.OnMarker ? name : $"{name} ({markerSlot})";
    }

    string DescribeDestinationCharacter()
    {
        if (destinationCharacter == null)
            return "Character (?)";
        if (destinationCharacter.source == ScriptedCharacterSource.ActivePlayer)
            return "Active Player";
        if (destinationCharacter.explicitTransform != null)
            return destinationCharacter.explicitTransform.name;
        return "Character (?)";
    }
}
