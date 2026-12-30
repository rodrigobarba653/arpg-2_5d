using System;
using System.Collections.Generic;

/// <summary>
/// Single catalog of EventAction types + categories for Inspector Add menus.
/// Context filters keep dialogue consequences free of EventRunner-only actions.
/// </summary>
public static class EventActionRegistry
{
    public enum AuthorContext
    {
        EventRunner = 0,
        ParallelChild = 1,
        DialogueConsequence = 2,
    }

    public readonly struct Entry
    {
        public readonly Type Type;
        public readonly string Category;
        public readonly string MenuName;
        public readonly bool EventRunnerOnly;
        public readonly bool ParallelForbidden;

        public Entry(Type type, string category, string menuName, bool eventRunnerOnly, bool parallelForbidden)
        {
            Type = type;
            Category = category;
            MenuName = menuName;
            EventRunnerOnly = eventRunnerOnly;
            ParallelForbidden = parallelForbidden;
        }
    }

    static readonly Entry[] All =
    {
        // Flow
        new Entry(typeof(WaitAction), "Flow", "Wait", false, false),
        new Entry(typeof(EndEventAction), "Flow", "End Event", true, true),
        new Entry(typeof(DebugLogAction), "Flow", "Debug Log", false, false),
        new Entry(typeof(UnityEventAction), "Flow", "Unity Event", false, false),
        new Entry(typeof(PlayAudioAction), "Audio", "Play Audio", false, false),
        new Entry(typeof(StopAudioAction), "Audio", "Stop Audio", false, false),
        new Entry(typeof(PlayMusicAction), "Audio", "Play Music", false, false),
        new Entry(typeof(PlayVfxAction), "World", "Play VFX", false, false),
        new Entry(typeof(ParallelActions), "Flow", "Parallel", true, true),
        // DelayedStart is created by Parallel delay UX — not listed in Add menus.

        // Camera (EventRunner / Parallel only)
        new Entry(typeof(CameraFocusAction), "Camera", "Camera Focus", true, false),
        new Entry(typeof(CameraRestoreAction), "Camera", "Camera Restore", true, false),
        new Entry(typeof(CameraShotAction), "Camera", "Camera Shot", true, false),
        new Entry(typeof(CameraMoveAction), "Camera", "Camera Move", true, false),
        new Entry(typeof(CameraShakeAction), "Camera", "Camera Shake", true, false),
        new Entry(typeof(GameplayFollowOffsetAction), "Camera", "Gameplay Follow Offset", true, false),
        new Entry(typeof(CameraFarClipAction), "Camera", "Camera Far Clip", true, false),

        // Screen
        new Entry(typeof(FadeToBlackAction), "Screen", "Fade To Black", true, false),
        new Entry(typeof(FadeFromBlackAction), "Screen", "Fade From Black", true, false),
        new Entry(typeof(HideHudAction), "Screen", "Hide HUD", true, false),
        new Entry(typeof(ShowImageAction), "Screen", "Show Image", true, false),
        new Entry(typeof(HideImageAction), "Screen", "Hide Image", true, false),

        // Characters
        new Entry(typeof(MoveCharacterAction), "Characters", "Move Character", false, false),
        new Entry(typeof(TeleportAction), "Characters", "Teleport", false, false),
        new Entry(typeof(FaceCharacterAction), "Characters", "Face Character", false, false),
        new Entry(typeof(PlayCharacterAnimationAction), "Characters", "Play Animation", false, false),
        new Entry(typeof(TintCharacterAction), "Characters", "Tint Character", true, false),
        new Entry(typeof(DissolveCharacterAction), "Characters", "Dissolve Character", true, false),
        new Entry(typeof(SetActiveCharacterAction), "Characters", "Set Active Character", false, false),

        // Dialogue
        new Entry(typeof(StartDialogueAction), "Dialogue", "Start Dialogue", true, false),

        // Timeline (EventRunner only — needs runner cancel + camera lease policy)
        // Not a Parallel child: lease Abort would fight CameraShot / other pose writers.
        new Entry(typeof(PlayTimelineAction), "Timeline", "Play Timeline", true, true),

        // World / doors / flags
        new Entry(typeof(LoadSceneAction), "World", "Load Scene", true, true),
        new Entry(typeof(SetFlagAction), "World", "Set Flag", false, false),
        new Entry(typeof(ClearFlagAction), "World", "Clear Flag", false, false),
        new Entry(typeof(MarkEventCompletedAction), "World", "Mark Event Completed", false, false),
        new Entry(typeof(OpenDoorAction), "World", "Open Door", false, false),
        new Entry(typeof(CloseDoorAction), "World", "Close Door", false, false),
        new Entry(typeof(SetDoorStateAction), "World", "Set Door State", false, false),
        new Entry(typeof(UnlockDoorAction), "World", "Unlock Door", false, false),
        new Entry(typeof(LockDoorAction), "World", "Lock Door (event)", false, false),
        new Entry(typeof(OpenCyberChestAction), "World", "Open Cyber Chest", false, false),
        new Entry(typeof(CloseCyberChestAction), "World", "Close Cyber Chest", false, false),
        new Entry(typeof(SetCyberChestStateAction), "World", "Set Cyber Chest State", false, false),
        new Entry(typeof(MoveObjectAction), "World", "Move Object", false, false),
        new Entry(typeof(SetGameObjectActiveAction), "World", "Set GameObject Active", false, false),
        new Entry(typeof(RevealObjectAction), "World", "Reveal Object", false, false),
        new Entry(typeof(HideObjectAction), "World", "Hide Object", false, false),
        new Entry(typeof(DropPickupAction), "World", "Drop Pickup", false, false),

        // Enemies
        new Entry(typeof(EnemyAlertAction), "Enemies", "Enemy Alert (!)", true, false),
        new Entry(typeof(EngageEnemiesAction), "Enemies", "Engage Enemies", false, false),

        // Rewards / inventory
        new Entry(typeof(GrantRewardsAction), "Rewards", "Grant Rewards", false, false),
        new Entry(typeof(ClaimChestAction), "Rewards", "Claim Chest", true, false),
        new Entry(typeof(GrantSpellAction), "Rewards", "Grant Spell", false, false),
        new Entry(typeof(EquipItemAction), "Rewards", "Equip Item", false, false),
        new Entry(typeof(RemoveItemAction), "Rewards", "Remove Item", false, false),

        // Tutorials (own the pause menu, so never next to another action)
        new Entry(typeof(MenuTutorialAction), "Tutorial", "Menu Tutorial", true, true),
        new Entry(typeof(TutorialImageAction), "Tutorial", "Tutorial Image", true, true),
    };

    public static IEnumerable<Entry> ForContext(AuthorContext context)
    {
        for (int i = 0; i < All.Length; i++)
        {
            var e = All[i];
            if (context == AuthorContext.DialogueConsequence && e.EventRunnerOnly)
                continue;
            if (context == AuthorContext.ParallelChild && e.ParallelForbidden)
                continue;
            yield return e;
        }
    }

    public static Type[] TypesForContext(AuthorContext context)
    {
        var list = new List<Type>(All.Length);
        foreach (var e in ForContext(context))
            list.Add(e.Type);
        return list.ToArray();
    }
}
