using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Drag/drop + move helpers so root EventRunner actions can be dropped into a Parallel group.
/// </summary>
public static class EventActionListMove
{
    public const string DragType = "TOM.EventRunner.ActionMove";

    public sealed class Payload
    {
        public int TargetInstanceId;
        public string SourceListPath;
        public int SourceIndex;
    }

    public static void BeginDrag(SerializedProperty sourceList, int sourceIndex)
    {
        if (sourceList == null || sourceIndex < 0 || sourceIndex >= sourceList.arraySize)
            return;

        var element = sourceList.GetArrayElementAtIndex(sourceIndex);
        object value = element.managedReferenceValue;
        if (value == null || value is ParallelActions)
            return;

        if (!IsAllowedParallelChild(value.GetType()))
            return;

        var target = sourceList.serializedObject.targetObject;
        if (target == null)
            return;

        DragAndDrop.PrepareStartDrag();
        DragAndDrop.SetGenericData(
            DragType,
            new Payload
            {
                TargetInstanceId = target.GetInstanceID(),
                SourceListPath = sourceList.propertyPath,
                SourceIndex = sourceIndex,
            });
        DragAndDrop.objectReferences = new UnityEngine.Object[] { target };
        DragAndDrop.visualMode = DragAndDropVisualMode.Move;
        DragAndDrop.StartDrag("Move into Parallel");
    }

    public static bool IsDraggingInto(SerializedObject so)
    {
        if (!(DragAndDrop.GetGenericData(DragType) is Payload payload) || so == null)
            return false;
        var target = so.targetObject;
        return target != null && target.GetInstanceID() == payload.TargetInstanceId;
    }

    /// <summary>
    /// Drop zone for a Parallel children list. Returns true if a move was performed.
    /// </summary>
    public static bool HandleDropZone(Rect dropRect, SerializedProperty parallelChildren)
    {
        if (parallelChildren == null)
            return false;

        var e = Event.current;
        if (!dropRect.Contains(e.mousePosition))
            return false;

        if (!IsDraggingInto(parallelChildren.serializedObject))
            return false;

        if (e.type == EventType.DragUpdated)
        {
            DragAndDrop.visualMode = DragAndDropVisualMode.Move;
            e.Use();
            return false;
        }

        if (e.type == EventType.DragPerform)
        {
            DragAndDrop.AcceptDrag();
            var payload = DragAndDrop.GetGenericData(DragType) as Payload;
            e.Use();
            if (payload == null)
                return false;
            return TryMove(payload, parallelChildren);
        }

        if (e.type == EventType.Repaint && IsDraggingInto(parallelChildren.serializedObject))
        {
            EditorGUI.DrawRect(dropRect, new Color(0.2f, 0.7f, 1f, 0.18f));
        }

        return false;
    }

    public static bool TryMove(Payload payload, SerializedProperty destList)
    {
        if (payload == null || destList == null)
            return false;

        var so = destList.serializedObject;
        var target = so.targetObject;
        if (target == null || target.GetInstanceID() != payload.TargetInstanceId)
            return false;

        so.Update();
        var sourceList = so.FindProperty(payload.SourceListPath);
        if (sourceList == null || !sourceList.isArray)
            return false;
        if (payload.SourceIndex < 0 || payload.SourceIndex >= sourceList.arraySize)
            return false;

        // Same list = already a Parallel child; ignore.
        if (sourceList.propertyPath == destList.propertyPath)
            return false;

        var sourceEl = sourceList.GetArrayElementAtIndex(payload.SourceIndex);
        object value = sourceEl.managedReferenceValue;
        if (value == null || value is ParallelActions)
            return false;
        if (!IsAllowedParallelChild(value.GetType()))
        {
            Debug.LogWarning(
                $"[EventRunner] '{value.GetType().Name}' cannot be a Parallel child.",
                target);
            return false;
        }

        Undo.RecordObject(target, "Move Action Into Parallel");

        int destIndex = destList.arraySize;
        destList.arraySize++;
        destList.GetArrayElementAtIndex(destIndex).managedReferenceValue = value;

        // Remove from source (SerializeReference: one delete removes the slot).
        sourceList.DeleteArrayElementAtIndex(payload.SourceIndex);
        if (payload.SourceIndex < sourceList.arraySize &&
            sourceList.GetArrayElementAtIndex(payload.SourceIndex).managedReferenceValue == null)
        {
            // Older Unity sometimes leaves a null hole — clear it.
            sourceList.DeleteArrayElementAtIndex(payload.SourceIndex);
        }

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(target);
        return true;
    }

    public static void ShowMoveIntoParallelMenu(
        SerializedProperty rootActions,
        int sourceIndex,
        Rect buttonRect)
    {
        if (rootActions == null || sourceIndex < 0 || sourceIndex >= rootActions.arraySize)
            return;

        var sourceEl = rootActions.GetArrayElementAtIndex(sourceIndex);
        object value = sourceEl.managedReferenceValue;
        if (value == null || value is ParallelActions || !IsAllowedParallelChild(value.GetType()))
            return;

        var menu = new GenericMenu();
        bool any = false;
        for (int i = 0; i < rootActions.arraySize; i++)
        {
            if (i == sourceIndex)
                continue;
            var el = rootActions.GetArrayElementAtIndex(i);
            if (!(el.managedReferenceValue is ParallelActions))
                continue;

            int parallelIndex = i;
            string label = $"Move Into Parallel #{i + 1}";
            menu.AddItem(
                new GUIContent(label),
                false,
                () =>
                {
                    var children = rootActions
                        .GetArrayElementAtIndex(parallelIndex)
                        .FindPropertyRelative("actions");
                    if (children == null)
                        return;
                    TryMove(
                        new Payload
                        {
                            TargetInstanceId = rootActions.serializedObject.targetObject.GetInstanceID(),
                            SourceListPath = rootActions.propertyPath,
                            SourceIndex = sourceIndex,
                        },
                        children);
                });
            any = true;
        }

        if (!any)
            menu.AddDisabledItem(new GUIContent("No Parallel group in this list"));

        menu.DropDown(buttonRect);
    }

    public static bool IsAllowedParallelChild(Type type)
    {
        if (type == null || type == typeof(ParallelActions) || type == typeof(DelayedStartAction))
            return false;

        foreach (var entry in EventActionRegistry.ForContext(EventActionRegistry.AuthorContext.ParallelChild))
        {
            if (entry.Type == type)
                return true;
        }

        return false;
    }
}
