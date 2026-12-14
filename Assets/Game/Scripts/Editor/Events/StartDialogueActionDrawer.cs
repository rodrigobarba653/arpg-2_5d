using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// Start Dialogue UI. Manual layout (no Header/PropertyField decorator stacking).
/// </summary>
[CustomPropertyDrawer(typeof(StartDialogueAction))]
public sealed class StartDialogueActionDrawer : PropertyDrawer
{
    const float Pad = 2f;
    const float SectionGap = 6f;

    readonly Dictionary<string, ReorderableList> flagsLists = new Dictionary<string, ReorderableList>();

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (property == null)
            return EditorGUIUtility.singleLineHeight;
        if (!property.isExpanded)
            return EditorGUIUtility.singleLineHeight;

        float line = EditorGUIUtility.singleLineHeight + Pad;
        float height = line; // foldout
        height += line; // dialogue asset
        height += SectionGap;
        height += line; // gate section label
        height += line; // required flag id
        height += line; // required flag value
        height += SectionGap;
        height += line; // finished section label
        height += GetFlagsList(property).GetHeight() + Pad;
        height += line; // stop event on finished
        height += SectionGap;
        height += line; // wait
        height += line; // cancel
        height += line; // lock world
        height += line; // progression
        height += line; // auto
        height += line; // help
        height += line; // advanced foldout
        SerializedProperty byCharacter = property.FindPropertyRelative("dialogueByCharacter");
        if (byCharacter != null && byCharacter.isExpanded)
        {
            height += line; // npc speaker
            height += line; // npc anchor
            height += EditorGUI.GetPropertyHeight(byCharacter, true) + Pad;
        }
        height += 8f;
        return height;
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

        SerializedProperty assetProp = property.FindPropertyRelative("dialogueAsset");
        SerializedProperty requiredFlagId = property.FindPropertyRelative("requiredFlagId");
        SerializedProperty requiredFlagValue = property.FindPropertyRelative("requiredFlagValue");
        SerializedProperty stopEventOnFinished = property.FindPropertyRelative("stopEventOnFinished");
        SerializedProperty waitUntilFinished = property.FindPropertyRelative("waitUntilFinished");
        SerializedProperty allowCancel = property.FindPropertyRelative("allowCancel");
        SerializedProperty lockWorld = property.FindPropertyRelative("lockWorld");
        SerializedProperty progressionMode = property.FindPropertyRelative("progressionMode");
        SerializedProperty autoAdvanceHoldSeconds = property.FindPropertyRelative("autoAdvanceHoldSeconds");
        SerializedProperty npcAnchor = property.FindPropertyRelative("npcAnchor");
        SerializedProperty npcSpeakerId = property.FindPropertyRelative("npcSpeakerId");
        SerializedProperty byCharacter = property.FindPropertyRelative("dialogueByCharacter");

        y = DrawField(position.x, y, full, line, assetProp, "Dialogue Asset");
        y += SectionGap;

        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            "Optional flag gate",
            EditorStyles.boldLabel);
        y += line + Pad;

        y = DrawField(
            position.x,
            y,
            full,
            line,
            requiredFlagId,
            "Required Flag Id",
            "Empty = always run. If set, dialogue runs only when flag equals Required Flag Value.");
        y = DrawField(
            position.x,
            y,
            full,
            line,
            requiredFlagValue,
            "Required Flag Value",
            "Ignored when Required Flag Id is empty.");
        y += SectionGap;

        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            "Set flags on finished",
            EditorStyles.boldLabel);
        y += line + Pad;

        ReorderableList list = GetFlagsList(property);
        float listHeight = list.GetHeight();
        list.DoList(new Rect(position.x, y, full, listHeight));
        y += listHeight + Pad;

        y = DrawField(
            position.x,
            y,
            full,
            line,
            stopEventOnFinished,
            "Stop Event On Finished",
            "Ends the event successfully after this dialogue completes. Skipped dialogues do not stop the event.");
        y += SectionGap;

        y = DrawField(position.x, y, full, line, waitUntilFinished, "Wait Until Finished");
        y = DrawField(position.x, y, full, line, allowCancel, "Allow Cancel");
        y = DrawField(
            position.x,
            y,
            full,
            line,
            lockWorld,
            "Lock World",
            "Stop World = freeze player control. Keep Moving = world keeps going. Use Asset = DialogueAsset.lockGameplay.");
        y = DrawField(position.x, y, full, line, progressionMode, "Progression Mode");
        y = DrawField(position.x, y, full, line, autoAdvanceHoldSeconds, "Auto Advance Hold Seconds");

        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            "Flag gates follow EventRunner → Freeze Flag Gates During Run.",
            EditorStyles.miniLabel);
        y += line + Pad;

        if (byCharacter != null)
        {
            byCharacter.isExpanded = EditorGUI.Foldout(
                new Rect(position.x, y, full, line),
                byCharacter.isExpanded,
                "Advanced (legacy / fixtures)",
                true);
            y += line + Pad;

            if (byCharacter.isExpanded)
            {
                y = DrawField(position.x, y, full, line, npcSpeakerId, "Legacy Npc Speaker Id");
                y = DrawField(position.x, y, full, line, npcAnchor, "Legacy Npc Anchor");
                float byH = EditorGUI.GetPropertyHeight(byCharacter, true);
                EditorGUI.PropertyField(
                    new Rect(position.x, y, full, byH),
                    byCharacter,
                    new GUIContent("Dialogue By Character"),
                    true);
            }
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
        // includeChildren=false avoids Header/Space decorator height surprises.
        EditorGUI.PropertyField(new Rect(x, y, width, line), prop, content, false);
        return y + line + Pad;
    }

    ReorderableList GetFlagsList(SerializedProperty property)
    {
        SerializedProperty flags = property.FindPropertyRelative("setFlagsOnFinished");
        string path = flags != null ? flags.propertyPath : property.propertyPath;

        if (flagsLists.TryGetValue(path, out ReorderableList existing) &&
            existing.serializedProperty != null &&
            existing.serializedProperty.propertyPath == path)
            return existing;

        var list = new ReorderableList(property.serializedObject, flags, true, true, true, true);
        list.drawHeaderCallback = rect =>
            EditorGUI.LabelField(rect, "On finished (empty Flag Id = skip row)");
        list.elementHeight = EditorGUIUtility.singleLineHeight + 4f;
        list.drawElementCallback = (rect, index, active, focused) =>
        {
            SerializedProperty listProp = list.serializedProperty;
            if (listProp == null || index < 0 || index >= listProp.arraySize)
                return;

            SerializedProperty element = listProp.GetArrayElementAtIndex(index);
            SerializedProperty flagId = element.FindPropertyRelative("flagId");
            SerializedProperty value = element.FindPropertyRelative("value");
            rect.y += 2f;
            rect.height = EditorGUIUtility.singleLineHeight;

            float valueWidth = 56f;
            float gap = 6f;
            var idRect = new Rect(rect.x, rect.y, rect.width - valueWidth - gap, rect.height);
            var valueRect = new Rect(idRect.xMax + gap, rect.y, valueWidth, rect.height);

            EditorGUI.PropertyField(idRect, flagId, GUIContent.none);
            value.boolValue = EditorGUI.ToggleLeft(
                valueRect,
                value.boolValue ? "True" : "False",
                value.boolValue);
        };

        flagsLists[path] = list;
        return list;
    }
}
