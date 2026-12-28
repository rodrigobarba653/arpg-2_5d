using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(RemoveItemAction))]
public sealed class RemoveItemActionDrawer : PropertyDrawer
{
    const float Pad = 2f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (property == null || !property.isExpanded)
            return EditorGUIUtility.singleLineHeight;

        float line = EditorGUIUtility.singleLineHeight + Pad;
        float h = line; // foldout
        h += line; // item
        h += line; // removeFromInventory

        SerializedProperty remove = property.FindPropertyRelative("removeFromInventory");
        if (remove != null && remove.boolValue)
            h += line; // quantity

        h += line; // unequipIfEquipped
        SerializedProperty unequip = property.FindPropertyRelative("unequipIfEquipped");
        if (unequip != null && unequip.boolValue)
            h += line; // unequipOnCharacter

        h += line; // help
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

        SerializedProperty item = property.FindPropertyRelative("item");
        SerializedProperty quantity = property.FindPropertyRelative("quantity");
        SerializedProperty removeFromInventory = property.FindPropertyRelative("removeFromInventory");
        SerializedProperty unequipIfEquipped = property.FindPropertyRelative("unequipIfEquipped");
        SerializedProperty unequipOnCharacter = property.FindPropertyRelative("unequipOnCharacter");

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            item,
            new GUIContent("Item"),
            false);
        y += line + Pad;

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            removeFromInventory,
            new GUIContent("Remove From Inventory"),
            false);
        y += line + Pad;

        if (removeFromInventory != null && removeFromInventory.boolValue)
        {
            EditorGUI.PropertyField(
                new Rect(position.x, y, full, line),
                quantity,
                new GUIContent("Quantity"),
                false);
            y += line + Pad;
        }

        EditorGUI.PropertyField(
            new Rect(position.x, y, full, line),
            unequipIfEquipped,
            new GUIContent("Unequip If Equipped"),
            false);
        y += line + Pad;

        if (unequipIfEquipped != null && unequipIfEquipped.boolValue)
        {
            EditorGUI.PropertyField(
                new Rect(position.x, y, full, line),
                unequipOnCharacter,
                new GUIContent("Unequip On Character", "Ax or Jyn."),
                false);
            y += line + Pad;
        }

        EditorGUI.LabelField(
            new Rect(position.x, y, full, line),
            "Enable remove, unequip, or both. Empty toggles fail the action.",
            EditorStyles.miniLabel);

        EditorGUI.indentLevel--;
        EditorGUI.EndProperty();
    }
}
