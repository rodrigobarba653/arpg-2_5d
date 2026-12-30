using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

[CustomEditor(typeof(EventRunner))]
public class EventRunnerEditor : Editor
{
    static readonly Type[] ConditionTypes =
    {
        typeof(FlagIsTrueCondition),
        typeof(FlagIsFalseCondition),
        typeof(HasItemCondition),
        typeof(FlagAndHasItemCondition),
        typeof(FlagFalseOrMissingItemCondition),
        typeof(EventIsCompletedCondition),
        typeof(EventIsNotCompletedCondition),
    };

    SerializedProperty eventId;
    SerializedProperty seizesPlayerControl;
    SerializedProperty stopsEnemies;
    SerializedProperty executionMode;
    SerializedProperty persistOnce;
    SerializedProperty debugLog;
    SerializedProperty freezeFlagGatesDuringRun;
    SerializedProperty startMode;
    SerializedProperty triggerPlayerLayers;
    SerializedProperty triggerRequirePlayerTag;
    SerializedProperty triggerPlayerTag;
    SerializedProperty toggleCrossCooldownSeconds;
    SerializedProperty toggleCrossNormalAxis;
    SerializedProperty toggleCrossInvert;
    SerializedProperty conditions;
    SerializedProperty actions;
    SerializedProperty toggleOffActions;

    ReorderableList conditionList;
    ReorderableList actionList;
    ReorderableList toggleOffList;
    readonly List<string> warningBuffer = new List<string>(16);

    void OnEnable()
    {
        eventId = serializedObject.FindProperty("eventId");
        seizesPlayerControl = serializedObject.FindProperty("seizesPlayerControl");
        stopsEnemies = serializedObject.FindProperty("stopsEnemies");
        executionMode = serializedObject.FindProperty("executionMode");
        persistOnce = serializedObject.FindProperty("persistOnce");
        debugLog = serializedObject.FindProperty("debugLog");
        freezeFlagGatesDuringRun = serializedObject.FindProperty("freezeFlagGatesDuringRun");
        startMode = serializedObject.FindProperty("startMode");
        triggerPlayerLayers = serializedObject.FindProperty("triggerPlayerLayers");
        triggerRequirePlayerTag = serializedObject.FindProperty("triggerRequirePlayerTag");
        triggerPlayerTag = serializedObject.FindProperty("triggerPlayerTag");
        toggleCrossCooldownSeconds = serializedObject.FindProperty("toggleCrossCooldownSeconds");
        toggleCrossNormalAxis = serializedObject.FindProperty("toggleCrossNormalAxis");
        toggleCrossInvert = serializedObject.FindProperty("toggleCrossInvert");
        conditions = serializedObject.FindProperty("conditions");
        actions = serializedObject.FindProperty("actions");
        toggleOffActions = serializedObject.FindProperty("toggleOffActions");

        conditionList = BuildConditionList();
        actionList = BuildActionList();
        toggleOffList = BuildToggleOffList();

        foreach (UnityEngine.Object t in targets)
        {
            if (t is EventRunner runner)
                MigrateLegacyStartSources(runner);
        }
    }

    ReorderableList BuildConditionList()
    {
        var list = new ReorderableList(serializedObject, conditions, true, true, true, true)
        {
            drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Conditions (AND)"),
            elementHeightCallback = index => GetManagedHeight(conditions, index),
            drawElementCallback = (rect, index, active, focused) =>
                DrawManagedElement(conditions, rect, index, "Cond"),
            onAddDropdownCallback = (rect, _) =>
                ShowTypeMenu(rect, conditions, ConditionTypes),
        };
        return list;
    }

    ReorderableList BuildActionList()
    {
        var list = new ReorderableList(serializedObject, actions, true, true, true, true)
        {
            drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Actions"),
            elementHeightCallback = index => GetManagedHeight(actions, index),
            drawElementCallback = DrawRootActionElement,
            onAddDropdownCallback = (rect, _) =>
                ShowCategorizedAddMenu(rect, actions, EventActionRegistry.AuthorContext.EventRunner),
        };
        return list;
    }

    ReorderableList BuildToggleOffList()
    {
        var list = new ReorderableList(serializedObject, toggleOffActions, true, true, true, true)
        {
            drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Toggle OFF Actions (second cross)"),
            elementHeightCallback = index => GetManagedHeight(toggleOffActions, index),
            drawElementCallback = (rect, index, active, focused) =>
                DrawRootActionElementForList(toggleOffActions, rect, index),
            onAddDropdownCallback = (rect, _) =>
                ShowCategorizedAddMenu(rect, toggleOffActions, EventActionRegistry.AuthorContext.EventRunner),
        };
        return list;
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.PropertyField(eventId);
        EditorGUILayout.PropertyField(seizesPlayerControl);
        EditorGUILayout.PropertyField(stopsEnemies);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Run Limit", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(
            executionMode,
            new GUIContent(
                "Execution Mode",
                "How many times this event may complete successfully.\n" +
                "Once = at most one successful run (optionally saved).\n" +
                "Repeat = can complete again after finishing.\n" +
                "Independent of Start Mode (how it is triggered)."));

        using (new EditorGUI.DisabledScope(
                   executionMode.enumValueIndex != (int)EventExecutionMode.Once))
        {
            EditorGUILayout.PropertyField(
                persistOnce,
                new GUIContent(
                    "Persist Once (save)",
                    "Only with Once. Stores completion in WorldState so it survives save/load."));
        }

        if (persistOnce.boolValue && string.IsNullOrEmpty(eventId.stringValue))
        {
            EditorGUILayout.HelpBox(
                "Persist Once requires a stable Event Id.",
                MessageType.Warning);
        }

        EditorGUILayout.PropertyField(debugLog);
        EditorGUILayout.PropertyField(
            freezeFlagGatesDuringRun,
            new GUIContent(
                "Freeze Flag Gates During Run",
                "On: Start Dialogue / End Event flag gates lock on first read for this run. " +
                "SetFlag mid-event will not unlock later gated actions in the same sequence.\n" +
                "Off: gates always read live WorldState."));

        EditorGUILayout.Space(8);
        DrawStartModeSection();

        EditorGUILayout.Space(6);
        conditionList.DoLayoutList();
        EditorGUILayout.Space(4);

        DrawActionWarnings();
        EditorGUILayout.LabelField("Actions (Toggle ON / normal start)", EditorStyles.miniBoldLabel);
        actionList.DoLayoutList();

        if (DetectStartMode((EventRunner)target) == EventStartMode.ToggleCross)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(
                "Toggle Cross: crossing toward +normal runs Actions (ON). " +
                "Crossing the opposite way runs Toggle OFF Actions. Reverse interrupts mid-blend.",
                MessageType.None);
            toggleOffList.DoLayoutList();
        }

        var runner = (EventRunner)target;
        if (Application.isPlaying)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(
                $"Running={runner.IsRunning}  Index={runner.CurrentActionIndex}  " +
                $"CompletedOnce={runner.HasCompletedOnce}\n" +
                $"{GameplayLock.DebugSummary()}\n{EventScheduler.DebugSummary()}\n" +
                $"{WorldState.DebugSummary()}",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(runner.IsRunning))
            {
                if (GUILayout.Button("Try Start"))
                    runner.TryStart();
            }

            using (new EditorGUI.DisabledScope(!runner.IsRunning))
            {
                if (GUILayout.Button("Cancel"))
                    runner.Cancel("Inspector");
            }
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.HelpBox(
            "Completion = successful full run only. Cancel does not mark Once / WorldState. " +
            "SetFlag before cancel is NOT rolled back. Flag changes do not auto-save to disk.\n" +
            "Parallel Start Delay uses DelayedStartAction under the hood — set the delay on each child row.\n" +
            "Start Mode: trigger modes use this object's Collider. Interact still adds WorldInteractable.",
            MessageType.None);

        serializedObject.ApplyModifiedProperties();
    }

    void DrawStartModeSection()
    {
        var runner = (EventRunner)target;
        bool mixed = HasMixedStartSources(runner);

        EditorGUILayout.LabelField("How It Starts", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Start Mode = what fires the event (walk in, interact, toggle…).  " +
            "Execution Mode (above) = whether it can complete more than once.",
            MessageType.None);
        if (mixed)
        {
            EditorGUILayout.HelpBox(
                "This object still has a legacy EventSourceTrigger or Interact conflict. Pick one Start Mode to clean it up.",
                MessageType.Warning);
        }

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(
            startMode,
            new GUIContent(
                "Start Mode",
                "What triggers a start attempt.\n" +
                "Manual = Inspector Try Start / Kill Gate / code only (NOT proximity).\n" +
                "Interact = press Interact + show ?/! prompt.\n" +
                "Interact Silent = press Interact in radius, NO prompt.\n" +
                "Trigger On Enter/Exit = Collider volume.\n" +
                "Toggle Cross = plane cross ON/OFF.\n" +
                "Not the same as Execution Mode (Once vs Repeat)."));
        if (EditorGUI.EndChangeCheck())
        {
            serializedObject.ApplyModifiedProperties();
            ApplyStartMode(runner, (EventStartMode)startMode.enumValueIndex);
            serializedObject.Update();
        }

        switch ((EventStartMode)startMode.enumValueIndex)
        {
            case EventStartMode.ManualOnly:
                EditorGUILayout.HelpBox(
                    "Manual does NOT listen to the player standing nearby.\n" +
                    "Want Interact without the ?/! bubble → use Start Mode = Interact Silent.",
                    MessageType.Info);
                break;
            case EventStartMode.OnSceneStart:
                EditorGUILayout.HelpBox(
                    "Runs by itself when the level has loaded and the party is ready.\n" +
                    "The screen is black until then: set up the first shot and use Fade From Black.\n" +
                    "To skip it while testing, turn this GameObject off.",
                    MessageType.Info);
                break;
            case EventStartMode.TriggerOnEnter:
            case EventStartMode.TriggerOnExit:
                DrawTriggerExtras(runner);
                break;
            case EventStartMode.Interact:
            case EventStartMode.InteractSilent:
                DrawInteractExtras(runner);
                break;
            case EventStartMode.ToggleCross:
                DrawToggleCrossExtras(runner);
                break;
        }
    }

    void DrawToggleCrossExtras(EventRunner runner)
    {
        EditorGUILayout.PropertyField(
            toggleCrossCooldownSeconds,
            new GUIContent(
                "Cross Cooldown",
                "Debounce for the same direction only. Reverse crosses ignore this and interrupt immediately."));

        EditorGUILayout.PropertyField(
            toggleCrossNormalAxis,
            new GUIContent(
                "Cross Normal",
                "Axis of the crossing plane. Auto Thin uses the BoxCollider's shortest axis. " +
                "Crossing toward +normal → ON (unless Invert)."));

        EditorGUILayout.PropertyField(
            toggleCrossInvert,
            new GUIContent(
                "Invert Direction",
                "Swap which travel direction is ON vs OFF without rotating the trigger."));

        var box = runner.GetComponent<BoxCollider>();
        if (box != null)
        {
            Vector3 lossy = runner.transform.lossyScale;
            Vector3 worldSize = new Vector3(
                Mathf.Abs(box.size.x * lossy.x),
                Mathf.Abs(box.size.y * lossy.y),
                Mathf.Abs(box.size.z * lossy.z));
            float thin = Mathf.Min(worldSize.x, worldSize.y, worldSize.z);
            if (thin > 1.01f)
            {
                EditorGUILayout.HelpBox(
                    $"Trigger thickness is {thin:0.##} (min world axis). Prefer ≤ 1 (plane-like) so direction reads cleanly.",
                    MessageType.Warning);
                if (GUILayout.Button("Make Thin (set smallest world axis to 0.25)"))
                {
                    Undo.RecordObject(box, "Thin Toggle Trigger");
                    Vector3 size = box.size;
                    float sx = Mathf.Max(0.0001f, Mathf.Abs(lossy.x));
                    float sy = Mathf.Max(0.0001f, Mathf.Abs(lossy.y));
                    float sz = Mathf.Max(0.0001f, Mathf.Abs(lossy.z));
                    if (worldSize.x <= worldSize.y && worldSize.x <= worldSize.z)
                        size.x = 0.25f / sx;
                    else if (worldSize.y <= worldSize.z)
                        size.y = 0.25f / sy;
                    else
                        size.z = 0.25f / sz;
                    box.size = size;
                    EditorUtility.SetDirty(box);
                }
            }
            else
            {
                EditorGUILayout.HelpBox(
                    $"Thin trigger OK (min axis {thin:0.##}). Cooldown handles the rest.",
                    MessageType.Info);
            }
        }
    }

    void DrawTriggerExtras(EventRunner runner)
    {
        var col = runner.GetComponent<Collider>();
        if (col == null)
        {
            EditorGUILayout.HelpBox("Missing Collider — click Start Mode again or add a Box Collider.", MessageType.Warning);
            if (GUILayout.Button("Add Box Collider (trigger)"))
            {
                Undo.AddComponent<BoxCollider>(runner.gameObject);
                EnsureTriggerCollider(runner.gameObject);
            }

            return;
        }

        if (!col.enabled || !col.isTrigger)
        {
            EditorGUILayout.HelpBox("Collider must be enabled and Is Trigger.", MessageType.Warning);
            if (GUILayout.Button("Fix Collider (enable + Is Trigger)"))
                EnsureTriggerCollider(runner.gameObject);
        }

        EditorGUILayout.PropertyField(triggerRequirePlayerTag, new GUIContent("Require Player Tag"));
        if (triggerRequirePlayerTag.boolValue)
            EditorGUILayout.PropertyField(triggerPlayerTag, new GUIContent("Player Tag"));
        EditorGUILayout.PropertyField(triggerPlayerLayers, new GUIContent("Player Layers"));
    }

    void DrawInteractExtras(EventRunner runner)
    {
        bool silent = runner.startMode == EventStartMode.InteractSilent;
        EditorGUILayout.HelpBox(
            silent
                ? "Interact Silent: press Interact inside the green radius — no ?/! prompt. " +
                  "Assign Interaction Point to a child near the object/NPC."
                : "Interact: shows ?/! via InteractionDetector. Assign Interaction Point to a child " +
                  "near the character so the radius is measured from the body, not an empty parent.",
            MessageType.None);

        EditorGUI.BeginChangeCheck();
        Transform point = (Transform)EditorGUILayout.ObjectField(
            new GUIContent(
                "Interaction Point",
                "Distance origin for discovery/interact. Empty = this EventRunner transform."),
            runner.interactionPoint,
            typeof(Transform),
            true);
        var shape = (InteractionShape)EditorGUILayout.EnumPopup(
            new GUIContent("Shape", "Cylinder = radius on the ground plus a limited height. " +
                                    "Sphere = radius in every direction, height included."),
            runner.interactShape);
        float height = runner.interactHeight;
        if (shape == InteractionShape.Cylinder)
            height = EditorGUILayout.FloatField(
                new GUIContent("Height", "Total height, half above and half below the interaction point."),
                height);
        float discovery = EditorGUILayout.FloatField(
            new GUIContent("Discovery Radius", "Range of the ? prompt. 0 = no discovery, only the ! inside Interaction Radius."),
            runner.interactDiscoveryRadius);
        float interaction = EditorGUILayout.FloatField("Interaction Radius", runner.interactInteractionRadius);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(runner, "Edit EventRunner Interact");
            runner.interactionPoint = point;
            runner.interactShape = shape;
            runner.interactHeight = Mathf.Max(0.1f, height);
            runner.interactDiscoveryRadius = Mathf.Max(0f, discovery);
            runner.interactInteractionRadius = Mathf.Max(0.05f, interaction);
            if (runner.interactDiscoveryRadius > 0f && runner.interactDiscoveryRadius < runner.interactInteractionRadius)
                runner.interactDiscoveryRadius = runner.interactInteractionRadius;
            EditorUtility.SetDirty(runner);
            runner.SyncInteractableFromStartMode(createIfMissing: true);
        }

        var interactable = runner.GetComponent<WorldInteractable>();
        if (interactable == null)
        {
            EditorGUILayout.HelpBox("WorldInteractable missing — created on Play, or click below.", MessageType.Warning);
            if (GUILayout.Button("Add WorldInteractable Now"))
            {
                runner.SyncInteractableFromStartMode(createIfMissing: true);
                EditorUtility.SetDirty(runner.gameObject);
            }
        }
    }

    static EventStartMode DetectStartMode(EventRunner runner)
    {
        if (runner == null)
            return EventStartMode.ManualOnly;
        return runner.startMode;
    }

    static bool HasMixedStartSources(EventRunner runner)
    {
        var interactable = runner.GetComponent<WorldInteractable>();
        var legacy = runner.GetComponent<EventSourceTrigger>();
        bool interact = interactable != null && interactable.enabled;
        bool usesVolume =
            runner.startMode == EventStartMode.TriggerOnEnter ||
            runner.startMode == EventStartMode.TriggerOnExit ||
            runner.startMode == EventStartMode.ToggleCross;
        return interact && (usesVolume || (legacy != null && legacy.enabled));
    }

    /// <summary>
    /// One-shot editor migrate: copy obsolete EventSourceTrigger into EventRunner.startMode and remove it.
    /// </summary>
    static void MigrateLegacyStartSources(EventRunner runner)
    {
        if (runner == null)
            return;

        var legacy = runner.GetComponent<EventSourceTrigger>();
        if (legacy == null)
            return;

        Undo.RecordObject(runner, "Migrate EventSourceTrigger → EventRunner");
        legacy.MigrateIntoRunner(runner);
        EditorUtility.SetDirty(runner);
        Undo.DestroyObjectImmediate(legacy);
    }

    static void ApplyStartMode(EventRunner runner, EventStartMode mode)
    {
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Set Event Start Mode");

        Undo.RecordObject(runner, "Set Event Start Mode");
        runner.startMode = mode;
        EditorUtility.SetDirty(runner);

        RemoveComponent<EventSourceTrigger>(runner.gameObject);

        switch (mode)
        {
            case EventStartMode.ManualOnly:
            case EventStartMode.OnSceneStart:
                RemoveComponent<WorldInteractable>(runner.gameObject);
                break;

            case EventStartMode.TriggerOnEnter:
            case EventStartMode.TriggerOnExit:
                RemoveComponent<WorldInteractable>(runner.gameObject);
                EnsureTriggerCollider(runner.gameObject);
                break;

            case EventStartMode.Interact:
            case EventStartMode.InteractSilent:
                if (runner.interactInteractionRadius < 0.05f)
                    runner.interactInteractionRadius = 1.6f;
                runner.SyncInteractableFromStartMode(createIfMissing: true);
                EditorUtility.SetDirty(runner);
                break;

            case EventStartMode.ToggleCross:
                RemoveComponent<WorldInteractable>(runner.gameObject);
                EnsureTriggerCollider(runner.gameObject);
                EnsureThinToggleCollider(runner.gameObject);
                if (runner.toggleCrossCooldownSeconds < 0.05f)
                    runner.toggleCrossCooldownSeconds = 0.45f;
                runner.executionMode = EventExecutionMode.Repeat;
                runner.persistOnce = false;
                runner.seizesPlayerControl = false;
                EditorUtility.SetDirty(runner);
                break;
        }

        EditorUtility.SetDirty(runner.gameObject);
        Undo.CollapseUndoOperations(group);
    }

    static void EnsureThinToggleCollider(GameObject go)
    {
        var box = go.GetComponent<BoxCollider>();
        if (box == null)
            return;

        Vector3 size = box.size;
        float thin = Mathf.Min(size.x, size.y, size.z);
        if (thin <= 1.01f)
            return;

        Undo.RecordObject(box, "Thin Toggle Trigger");
        if (size.x <= size.y && size.x <= size.z) size.x = 0.25f;
        else if (size.y <= size.z) size.y = 0.25f;
        else size.z = 0.25f;
        box.size = size;
        EditorUtility.SetDirty(box);
    }

    static void EnsureTriggerCollider(GameObject go)
    {
        var col = go.GetComponent<Collider>();
        if (col == null)
            col = Undo.AddComponent<BoxCollider>(go);

        Undo.RecordObject(col, "Configure trigger collider");
        col.enabled = true;
        col.isTrigger = true;
        EditorUtility.SetDirty(col);
    }

    static void RemoveComponent<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c != null)
            Undo.DestroyObjectImmediate(c);
    }

    void DrawActionWarnings()
    {
        warningBuffer.Clear();
        var runner = (EventRunner)target;
        if (runner.actions != null)
            EventActionEditorUtility.CollectWarnings(runner.actions, warningBuffer, insideParallel: false);

        string text = EventActionEditorUtility.FormatWarnings(warningBuffer);
        if (!string.IsNullOrEmpty(text))
            EditorGUILayout.HelpBox(text, MessageType.Warning);
    }

    float GetManagedHeight(SerializedProperty listProp, int index)
    {
        if (index < 0 || index >= listProp.arraySize)
            return EditorGUIUtility.singleLineHeight;

        var element = listProp.GetArrayElementAtIndex(index);
        if (element.managedReferenceValue == null)
            return EditorGUIUtility.singleLineHeight + 4f;

        return EditorGUI.GetPropertyHeight(element, true) + 8f;
    }

    void DrawRootActionElement(Rect rect, int index, bool isActive, bool isFocused)
    {
        DrawRootActionElementForList(actions, rect, index);
    }

    /// <summary>
    /// ReorderableList drag handle sits on the left; SerializeReference foldouts
    /// draw their triangle slightly into that zone. Pad content so they don't overlap.
    /// </summary>
    internal const float ReorderFoldoutPad = 14f;

    void DrawRootActionElementForList(SerializedProperty listProp, Rect rect, int index)
    {
        if (index < 0 || index >= listProp.arraySize)
            return;

        var element = listProp.GetArrayElementAtIndex(index);
        rect.y += 2f;
        rect.xMin += ReorderFoldoutPad;

        float pingW = 36f;
        float moveW = 48f;
        float gap = 2f;
        bool canMoveIntoParallel =
            element.managedReferenceValue != null &&
            !(element.managedReferenceValue is ParallelActions) &&
            EventActionListMove.IsAllowedParallelChild(element.managedReferenceValue.GetType());

        float rightTools = pingW + (canMoveIntoParallel ? moveW + gap : 0f);
        var body = new Rect(rect.x, rect.y, rect.width - rightTools - gap, rect.height);
        float toolX = body.xMax + gap;
        Rect moveBtn = default;
        if (canMoveIntoParallel)
        {
            moveBtn = new Rect(toolX, rect.y, moveW, EditorGUIUtility.singleLineHeight);
            toolX = moveBtn.xMax + gap;
        }

        var ping = new Rect(toolX, rect.y, pingW, EditorGUIUtility.singleLineHeight);

        string label = $"{index + 1}. Null";
        if (element.managedReferenceValue is EventAction action)
            label = $"{index + 1}. {EventActionEditorUtility.Summary(action)}";
        else if (element.managedReferenceValue != null)
            label = $"{index + 1}. {element.managedReferenceValue.GetType().Name}";

        body.height = EditorGUI.GetPropertyHeight(element, true);
        EditorGUI.PropertyField(body, element, new GUIContent(label), true);

        // Alt-drag the row into a Parallel drop zone, or use ‖→ / right-click.
        HandleRootActionDragSource(body, listProp, index, element.managedReferenceValue);

        if (canMoveIntoParallel)
        {
            if (GUI.Button(moveBtn, new GUIContent("‖→", "Move into a Parallel group (or Alt-drag onto Parallel)")))
                EventActionListMove.ShowMoveIntoParallelMenu(listProp, index, moveBtn);

            if (Event.current.type == EventType.ContextClick &&
                (body.Contains(Event.current.mousePosition) || moveBtn.Contains(Event.current.mousePosition)))
            {
                EventActionListMove.ShowMoveIntoParallelMenu(listProp, index, moveBtn);
                Event.current.Use();
            }
        }

        if (GUI.Button(ping, "Ping") && element.managedReferenceValue is EventAction pingAction)
            EventActionEditorUtility.PingActionRefs(pingAction);
    }

    static void HandleRootActionDragSource(
        Rect body,
        SerializedProperty listProp,
        int index,
        object value)
    {
        if (value == null || value is ParallelActions)
            return;
        if (!EventActionListMove.IsAllowedParallelChild(value.GetType()))
            return;

        var e = Event.current;
        if (e.type != EventType.MouseDrag || e.button != 0 || !e.alt)
            return;
        if (!body.Contains(e.mousePosition))
            return;

        EventActionListMove.BeginDrag(listProp, index);
        e.Use();
    }

    void DrawManagedElement(SerializedProperty listProp, Rect rect, int index, string prefix)
    {
        if (index < 0 || index >= listProp.arraySize)
            return;

        var element = listProp.GetArrayElementAtIndex(index);
        rect.y += 2f;
        rect.xMin += ReorderFoldoutPad;
        rect.height = EditorGUI.GetPropertyHeight(element, true);

        string label = $"{prefix}[{index}] Null";
        if (element.managedReferenceValue is EventCondition condition)
            label = $"{prefix}[{index}] {condition.DisplayName}";
        else if (element.managedReferenceValue is EventAction action)
            label = $"{prefix}[{index}] {action.DisplayName}";
        else if (element.managedReferenceValue != null)
            label = $"{prefix}[{index}] {element.managedReferenceValue.GetType().Name}";

        EditorGUI.PropertyField(rect, element, new GUIContent(label), true);
    }

    internal static void ShowCategorizedAddMenu(
        Rect buttonRect,
        SerializedProperty listProp,
        EventActionRegistry.AuthorContext context)
    {
        var menu = new GenericMenu();
        foreach (var entry in EventActionRegistry.ForContext(context))
        {
            Type type = entry.Type;
            string path = $"{entry.Category}/{entry.MenuName}";
            menu.AddItem(new GUIContent(path), false, () => AddManaged(listProp, type));
        }

        menu.DropDown(buttonRect);
    }

    static void ShowTypeMenu(Rect buttonRect, SerializedProperty listProp, Type[] types)
    {
        var menu = new GenericMenu();
        for (int i = 0; i < types.Length; i++)
        {
            Type type = types[i];
            menu.AddItem(new GUIContent(type.Name), false, () => AddManaged(listProp, type));
        }

        menu.DropDown(buttonRect);
    }

    internal static void AddManaged(SerializedProperty listProp, Type type)
    {
        var serializedObject = listProp.serializedObject;
        serializedObject.Update();
        int index = listProp.arraySize;
        listProp.arraySize++;
        var element = listProp.GetArrayElementAtIndex(index);
        element.managedReferenceValue = Activator.CreateInstance(type);
        serializedObject.ApplyModifiedProperties();
    }
}

[CustomPropertyDrawer(typeof(ParallelActions))]
public class ParallelActionsDrawer : PropertyDrawer
{
    const float DelayWidth = 70f;
    const float PingWidth = 36f;
    const float Gap = 2f;
    const string DelayPrefKey = "TOM.Event.Parallel.Fold.";

    readonly Dictionary<string, ReorderableList> lists = new Dictionary<string, ReorderableList>();
    readonly List<string> warningBuffer = new List<string>(8);

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (!IsPropertyAlive(property))
            return EditorGUIUtility.singleLineHeight;

        var actions = property.FindPropertyRelative("actions");
        if (actions == null)
            return EditorGUIUtility.singleLineHeight;

        var list = GetList(property, actions);
        if (list == null)
            return EditorGUIUtility.singleLineHeight;

        float h = list.GetHeight();
        warningBuffer.Clear();
        if (property.managedReferenceValue is ParallelActions parallel)
            EventActionEditorUtility.CollectWarnings(parallel.actions, warningBuffer, insideParallel: true);
        if (warningBuffer.Count > 0)
            h += EditorGUIUtility.singleLineHeight * Mathf.Min(warningBuffer.Count + 1, 5) + 8f;
        return h;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (!IsPropertyAlive(property))
        {
            EditorGUI.LabelField(position, label.text, "(stale — reselect object)");
            return;
        }

        var actions = property.FindPropertyRelative("actions");
        if (actions == null)
        {
            EditorGUI.LabelField(position, label);
            return;
        }

        warningBuffer.Clear();
        if (property.managedReferenceValue is ParallelActions parallel)
            EventActionEditorUtility.CollectWarnings(parallel.actions, warningBuffer, insideParallel: true);

        string warn = EventActionEditorUtility.FormatWarnings(warningBuffer);
        if (!string.IsNullOrEmpty(warn))
        {
            float warnH = EditorGUIUtility.singleLineHeight * Mathf.Min(warningBuffer.Count + 1, 5) + 4f;
            var warnRect = new Rect(position.x, position.y, position.width, warnH);
            EditorGUI.HelpBox(warnRect, warn, MessageType.Warning);
            position.y += warnH + 4f;
            position.height -= warnH + 4f;
        }

        // Drop zone: Alt-drag a root action onto this Parallel to nest it.
        if (EventActionListMove.HandleDropZone(position, actions))
            GUI.changed = true;

        var list = GetList(property, actions);
        if (list != null)
            list.DoList(position);

        // Re-find after DoList — mutations can dispose the previous iterator.
        actions = property.FindPropertyRelative("actions");
        if (actions != null && EventActionListMove.HandleDropZone(position, actions))
            GUI.changed = true;
    }

    /// <summary>
    /// Cache ReorderableList chrome, but never keep a stale SerializedProperty.
    /// Closures resolve <c>actions</c> by path each callback so root-list edits
    /// (reorder / type change) cannot throw ObjectDisposedException.
    /// </summary>
    ReorderableList GetList(SerializedProperty parallelProp, SerializedProperty actions)
    {
        if (!IsPropertyAlive(parallelProp) || !IsPropertyAlive(actions))
            return null;

        string parallelPath = parallelProp.propertyPath;
        SerializedObject so = parallelProp.serializedObject;

        if (!lists.TryGetValue(parallelPath, out var list) || list == null)
        {
            list = new ReorderableList(so, actions, true, true, true, true)
            {
                drawHeaderCallback = rect =>
                {
                    var live = FindActions(so, parallelPath);
                    if (live == null)
                        return;
                    int count = live.arraySize;
                    string title = EventActionListMove.IsDraggingInto(so)
                        ? $"Parallel children ({count}) — drop here"
                        : $"Parallel children ({count}) — Start Delay per row · Alt-drag root actions here";
                    EditorGUI.LabelField(rect, title);
                    EventActionListMove.HandleDropZone(rect, live);
                },
                elementHeightCallback = index =>
                {
                    var live = FindActions(so, parallelPath);
                    return live != null
                        ? ElementHeight(live, index)
                        : EditorGUIUtility.singleLineHeight + 4f;
                },
                drawElementCallback = (rect, index, active, focused) =>
                {
                    var live = FindActions(so, parallelPath);
                    if (live != null)
                        DrawChild(live, rect, index);
                },
                onAddDropdownCallback = (rect, _) =>
                {
                    var live = FindActions(so, parallelPath);
                    if (live != null)
                    {
                        EventRunnerEditor.ShowCategorizedAddMenu(
                            rect,
                            live,
                            EventActionRegistry.AuthorContext.ParallelChild);
                    }
                },
            };
            lists[parallelPath] = list;
        }

        // Always point at this frame's valid iterator.
        list.serializedProperty = actions;
        return list;
    }

    static SerializedProperty FindActions(SerializedObject so, string parallelPath)
    {
        if (so == null || string.IsNullOrEmpty(parallelPath))
            return null;
        var parallel = so.FindProperty(parallelPath);
        return parallel != null ? parallel.FindPropertyRelative("actions") : null;
    }

    static bool IsPropertyAlive(SerializedProperty prop)
    {
        if (prop == null)
            return false;
        try
        {
            _ = prop.propertyPath;
            return prop.serializedObject != null;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch (NullReferenceException)
        {
            return false;
        }
    }

    static float ElementHeight(SerializedProperty actions, int index)
    {
        if (index < 0 || index >= actions.arraySize)
            return EditorGUIUtility.singleLineHeight + 4f;

        var element = actions.GetArrayElementAtIndex(index);
        var leafProp = GetLeafProperty(element, out _);
        float line = EditorGUIUtility.singleLineHeight;
        float height = line + Gap; // header: name + delay + ping

        bool fold = IsFoldedOut(element);
        if (fold && leafProp != null)
        {
            // Draw leaf without its root foldout label overhead via PropertyField includeChildren.
            height += EditorGUI.GetPropertyHeight(leafProp, true) + Gap;
        }
        else if (fold && element.managedReferenceValue == null)
        {
            height += line + Gap;
        }

        return height + 4f;
    }

    void DrawChild(SerializedProperty actions, Rect rect, int index)
    {
        if (index < 0 || index >= actions.arraySize)
            return;

        var element = actions.GetArrayElementAtIndex(index);
        rect.y += 1f;
        rect.xMin += EventRunnerEditor.ReorderFoldoutPad;

        float line = EditorGUIUtility.singleLineHeight;
        var delayLabel = new Rect(rect.x, rect.y, 70f, line);
        var delayField = new Rect(delayLabel.xMax + Gap, rect.y, DelayWidth, line);
        var pingRect = new Rect(rect.xMax - PingWidth, rect.y, PingWidth, line);
        var cutRect = new Rect(delayField.xMax + Gap, rect.y, 46f, line);
        var foldRect = new Rect(
            cutRect.xMax + Gap,
            rect.y,
            pingRect.x - (cutRect.xMax + Gap) - Gap,
            line);

        float delay = EventActionEditorUtility.GetStartDelay(element.managedReferenceValue as EventAction);
        EditorGUI.LabelField(delayLabel, "Delay (s)");
        EditorGUI.BeginChangeCheck();
        float newDelay = EditorGUI.FloatField(delayField, delay);
        if (EditorGUI.EndChangeCheck())
            ApplyDelay(element, Mathf.Max(0f, newDelay));

        bool onCut = element.managedReferenceValue is DelayedStartAction wrapped && wrapped.onCameraCut;
        EditorGUI.BeginChangeCheck();
        bool newOnCut = EditorGUI.ToggleLeft(
            cutRect,
            new GUIContent("Cut", "Start on the exact frame the camera shot of this group cuts. Delay is ignored."),
            onCut);
        if (EditorGUI.EndChangeCheck())
            ApplyOnCut(element, newOnCut);

        string summary = "Null";
        if (element.managedReferenceValue is EventAction action)
            summary = $"{index}. {EventActionEditorUtility.Summary(action)}";

        bool fold = IsFoldedOut(element);
        fold = EditorGUI.Foldout(foldRect, fold, summary, true);
        SetFoldedOut(element, fold);

        if (GUI.Button(pingRect, "Ping") && element.managedReferenceValue is EventAction pingAction)
            EventActionEditorUtility.PingActionRefs(pingAction);

        if (!fold)
            return;

        var leafProp = GetLeafProperty(element, out bool isWrapped);
        float y = rect.y + line + Gap;
        if (leafProp == null)
        {
            EditorGUI.LabelField(new Rect(rect.x + 12f, y, rect.width - 12f, line), "(empty child)");
            return;
        }

        // Indent leaf fields; hide DelayedStart's own startDelay/action list by drawing leaf only.
        var leafRect = new Rect(rect.x + 12f, y, rect.width - 12f, EditorGUI.GetPropertyHeight(leafProp, true));
        EditorGUI.PropertyField(leafRect, leafProp, new GUIContent(isWrapped ? "Action" : " "), true);
    }

    static SerializedProperty GetLeafProperty(SerializedProperty element, out bool isWrapped)
    {
        isWrapped = false;
        if (element.managedReferenceValue is DelayedStartAction)
        {
            isWrapped = true;
            return element.FindPropertyRelative("action");
        }

        return element;
    }

    static void ApplyDelay(SerializedProperty element, float delay)
    {
        var so = element.serializedObject;
        so.Update();

        if (element.managedReferenceValue is DelayedStartAction)
        {
            bool onCut = element.FindPropertyRelative("onCameraCut").boolValue;
            if (delay <= 0.0001f && !onCut)
            {
                var actionProp = element.FindPropertyRelative("action");
                object child = actionProp != null ? actionProp.managedReferenceValue : null;
                element.managedReferenceValue = child;
            }
            else
            {
                var delayProp = element.FindPropertyRelative("startDelay");
                if (delayProp != null)
                    delayProp.floatValue = delay;
            }
        }
        else if (delay > 0.0001f)
        {
            var child = element.managedReferenceValue as EventAction;
            element.managedReferenceValue = new DelayedStartAction
            {
                startDelay = delay,
                action = child,
            };
        }

        so.ApplyModifiedProperties();
    }

    static void ApplyOnCut(SerializedProperty element, bool onCut)
    {
        var so = element.serializedObject;
        so.Update();

        if (element.managedReferenceValue is DelayedStartAction delayed)
        {
            if (!onCut && delayed.startDelay <= 0.0001f)
                element.managedReferenceValue = delayed.action;
            else
                element.FindPropertyRelative("onCameraCut").boolValue = onCut;
        }
        else if (onCut)
        {
            var child = element.managedReferenceValue as EventAction;
            element.managedReferenceValue = new DelayedStartAction { onCameraCut = true, action = child };
        }

        so.ApplyModifiedProperties();
    }

    static bool IsFoldedOut(SerializedProperty element)
    {
        return SessionState.GetBool(DelayPrefKey + element.propertyPath, true);
    }

    static void SetFoldedOut(SerializedProperty element, bool value)
    {
        SessionState.SetBool(DelayPrefKey + element.propertyPath, value);
    }
}
