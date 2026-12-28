using UnityEditor;
using UnityEngine;

/// <summary>
/// Move Character UI. Manual layout — no Header decorator stacking.
/// </summary>
[CustomPropertyDrawer(typeof(MoveCharacterAction))]
public sealed class MoveCharacterActionDrawer : PropertyDrawer
{
    const float Pad = 2f;
    const float SectionGap = 6f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (property == null)
            return EditorGUIUtility.singleLineHeight;
        if (!property.isExpanded)
            return EditorGUIUtility.singleLineHeight;

        float line = EditorGUIUtility.singleLineHeight + Pad;
        float h = line; // foldout

        SerializedProperty character = property.FindPropertyRelative("character");
        if (character != null)
            h += EditorGUI.GetPropertyHeight(character, true) + Pad;

        h += line; // destinationMode

        var mode = property.FindPropertyRelative("destinationMode");
        int modeIndex = mode != null ? mode.enumValueIndex : 0;
        if (modeIndex == (int)MoveCharacterAction.DestinationMode.Marker)
            h += line;
        else if (modeIndex == (int)MoveCharacterAction.DestinationMode.RelativeOffset)
            h += line;
        else if (modeIndex == (int)MoveCharacterAction.DestinationMode.WaypointPath)
        {
            SerializedProperty waypoints = property.FindPropertyRelative("waypoints");
            h += (waypoints != null ? EditorGUI.GetPropertyHeight(waypoints, true) : line) + Pad;
            h += line;
        }
        else
            h += line;

        h += line; // speed
        h += line; // stop
        h += line; // timeout
        h += line; // face
        h += line; // hold
        h += SectionGap;
        h += line; // jump section label
        h += line; // jumpDuringMove
        SerializedProperty jumpDuring = property.FindPropertyRelative("jumpDuringMove");
        if (jumpDuring != null && jumpDuring.boolValue)
        {
            h += line; // jumpSpeed
            h += line; // jumpFallGravity
            h += line; // jumpHeight
            h += line; // jumpCount
            h += line; // jumpGroundCooldown
        }

        h += 8f;
        return h;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        property.isExpanded = EditorGUI.Foldout(
            new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight),
            property.isExpanded,
            label,
            true);

        if (!property.isExpanded)
        {
            EditorGUI.EndProperty();
            return;
        }

        EditorGUI.indentLevel++;
        float y = position.y + EditorGUIUtility.singleLineHeight + Pad;
        float line = EditorGUIUtility.singleLineHeight;
        float full = position.width;

        SerializedProperty character = property.FindPropertyRelative("character");
        SerializedProperty destinationMode = property.FindPropertyRelative("destinationMode");
        SerializedProperty destination = property.FindPropertyRelative("destination");
        SerializedProperty worldPosition = property.FindPropertyRelative("worldPosition");
        SerializedProperty relativeOffset = property.FindPropertyRelative("relativeOffset");
        SerializedProperty waypoints = property.FindPropertyRelative("waypoints");
        SerializedProperty waypointPause = property.FindPropertyRelative("waypointPauseSeconds");
        SerializedProperty speed = property.FindPropertyRelative("speed");
        SerializedProperty stopDistance = property.FindPropertyRelative("stopDistance");
        SerializedProperty timeoutSeconds = property.FindPropertyRelative("timeoutSeconds");
        SerializedProperty faceMovementDirection = property.FindPropertyRelative("faceMovementDirection");
        SerializedProperty hold = property.FindPropertyRelative("holdPositionUntilEventEnds");
        SerializedProperty jumpDuringMove = property.FindPropertyRelative("jumpDuringMove");
        SerializedProperty jumpSpeed = property.FindPropertyRelative("jumpSpeed");
        SerializedProperty jumpHeight = property.FindPropertyRelative("jumpHeight");
        SerializedProperty jumpFallGravity = property.FindPropertyRelative("jumpFallGravity");
        SerializedProperty jumpCount = property.FindPropertyRelative("jumpCount");
        SerializedProperty jumpGroundCooldown = property.FindPropertyRelative("jumpGroundCooldown");

        if (character != null)
        {
            float ch = EditorGUI.GetPropertyHeight(character, true);
            EditorGUI.PropertyField(new Rect(position.x, y, full, ch), character, true);
            y += ch + Pad;
        }

        y = DrawField(position.x, y, full, line, destinationMode, "Destination Mode");

        int modeIndex = destinationMode != null ? destinationMode.enumValueIndex : 0;
        if (modeIndex == (int)MoveCharacterAction.DestinationMode.Marker)
        {
            y = DrawField(position.x, y, full, line, destination, "Destination");
        }
        else if (modeIndex == (int)MoveCharacterAction.DestinationMode.RelativeOffset)
        {
            y = DrawField(
                position.x,
                y,
                full,
                line,
                relativeOffset,
                "Relative Offset",
                "Added to the character's position when the move starts.");
        }
        else if (modeIndex == (int)MoveCharacterAction.DestinationMode.WaypointPath)
        {
            if (waypoints != null)
            {
                float wh = EditorGUI.GetPropertyHeight(waypoints, true);
                EditorGUI.PropertyField(
                    new Rect(position.x, y, full, wh),
                    waypoints,
                    new GUIContent("Waypoints", "Followed in order. Nulls skipped."),
                    true);
                y += wh + Pad;
            }

            y = DrawField(
                position.x,
                y,
                full,
                line,
                waypointPause,
                "Waypoint Pause",
                "Seconds to wait after each waypoint except the last.");
        }
        else
        {
            y = DrawField(position.x, y, full, line, worldPosition, "World Position");
        }

        y = DrawField(position.x, y, full, line, speed, "Speed");
        y = DrawField(position.x, y, full, line, stopDistance, "Stop Distance");
        y = DrawField(position.x, y, full, line, timeoutSeconds, "Timeout Seconds");
        y = DrawField(position.x, y, full, line, faceMovementDirection, "Face Movement Direction");
        y = DrawField(position.x, y, full, line, hold, "Hold Position Until Event Ends");

        y += SectionGap;
        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            "Jump during move",
            EditorStyles.boldLabel);
        y += line + Pad;

        y = DrawField(
            position.x,
            y,
            full,
            line,
            jumpDuringMove,
            "Jump During Move",
            "Jump while walking. Works for players and NPCs.");

        if (jumpDuringMove != null && jumpDuringMove.boolValue)
        {
            y = DrawField(
                position.x,
                y,
                full,
                line,
                jumpHeight,
                "Jump Height",
                "Peak height in meters. Independent from Jump Speed.");
            y = DrawField(
                position.x,
                y,
                full,
                line,
                jumpSpeed,
                "Jump Speed",
                "How fast the jump rises and falls (m/s). Does not change height.");
            y = DrawField(
                position.x,
                y,
                full,
                line,
                jumpFallGravity,
                "Jump Fall Gravity",
                "1 = falls as it rises. 4 = falls twice as fast, for a heavy landing.");
            y = DrawField(position.x, y, full, line, jumpCount, "Jump Count");
            y = DrawField(
                position.x,
                y,
                full,
                line,
                jumpGroundCooldown,
                "Jump Ground Cooldown",
                "Min grounded time between jumps.");
        }

        EditorGUI.indentLevel--;
        EditorGUI.EndProperty();
    }

    static float DrawField(
        float x,
        float y,
        float width,
        float line,
        SerializedProperty prop,
        string label,
        string tooltip = null)
    {
        if (prop == null)
            return y + line + Pad;

        var content = string.IsNullOrEmpty(tooltip)
            ? new GUIContent(label)
            : new GUIContent(label, tooltip);
        EditorGUI.PropertyField(new Rect(x, y, width, line), prop, content, false);
        return y + line + Pad;
    }
}
