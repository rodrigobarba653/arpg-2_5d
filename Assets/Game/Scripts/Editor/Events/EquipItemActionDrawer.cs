using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(EquipItemAction))]
public sealed class EquipItemActionDrawer : PropertyDrawer
{
    const float Pad = 2f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (property == null || !property.isExpanded)
            return EditorGUIUtility.singleLineHeight;

        float line = EditorGUIUtility.singleLineHeight + Pad;
        return line * 6f + 8f; // foldout + character + item + addIfMissing + showNotification + help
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
        SerializedProperty item = property.FindPropertyRelative("item");
        SerializedProperty addIfMissing = property.FindPropertyRelative("addToInventoryIfMissing");
        SerializedProperty showNotification = property.FindPropertyRelative("showNotification");

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            character,
            new GUIContent("Character", "Ax or Jyn — who receives the equipment."),
            false);
        y += line + Pad;

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            item,
            new GUIContent("Item", "Weapon or Weapon Part."),
            false);
        y += line + Pad;

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            addIfMissing,
            new GUIContent("Add To Inventory If Missing"),
            false);
        y += line + Pad;

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            showNotification,
            new GUIContent("Show Notification", "Same reward notice box as Obtained items."),
            false);
        y += line + Pad;

        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            "Inventory is shared. Equipment is per character.",
            EditorStyles.miniLabel);

        EditorGUI.indentLevel--;
        EditorGUI.EndProperty();
    }
}
