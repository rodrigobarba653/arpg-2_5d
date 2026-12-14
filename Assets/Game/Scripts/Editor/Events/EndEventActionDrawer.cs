using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(EndEventAction))]
public sealed class EndEventActionDrawer : PropertyDrawer
{
    const float Pad = 2f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (property == null || !property.isExpanded)
            return EditorGUIUtility.singleLineHeight;

        float line = EditorGUIUtility.singleLineHeight + Pad;
        float height = line; // foldout
        height += line; // flag id
        height += line; // flag value
        height += line; // help
        height += 6f;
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

        SerializedProperty flagId = property.FindPropertyRelative("requiredFlagId");
        SerializedProperty flagValue = property.FindPropertyRelative("requiredFlagValue");

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            flagId,
            new GUIContent(
                "Required Flag Id",
                "Empty = always end when this action is reached. If set, ends only when flag matches."));
        y += line + Pad;

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            flagValue,
            new GUIContent("Required Flag Value", "Ignored when Required Flag Id is empty."));
        y += line + Pad;

        bool gated = flagId != null && !string.IsNullOrEmpty(flagId.stringValue);
        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            gated
                ? "Flag gate follows EventRunner → Freeze Flag Gates During Run."
                : "Always ends the event successfully when reached.",
            EditorStyles.miniLabel);

        EditorGUI.indentLevel--;
        EditorGUI.EndProperty();
    }
}
