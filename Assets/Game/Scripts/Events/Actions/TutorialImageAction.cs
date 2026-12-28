using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shows a card with one row per move (picture, name, buttons) and waits for Confirm.
/// The world is paused while it is open. See <see cref="TutorialImagePanel"/>.
/// </summary>
[Serializable]
public class TutorialImageAction : EventAction
{
    [Serializable]
    public class Entry
    {
        [Tooltip("One sprite = still picture. Several = they play in a loop.")]
        public Sprite[] frames;

        [Min(1f)]
        public float framesPerSecond = 12f;

        public string label = "";

        [Tooltip("Keyboard key, for example J.")]
        public string keyboard = "";

        [Tooltip("Gamepad button, for example □ or X.")]
        public string gamepad = "";
    }

    public string title = "";
    public List<Entry> entries = new List<Entry>();

    TutorialImagePanel panel;

    public override string DisplayName => $"Tutorial Image '{title}' (×{entries.Count})";

    public override IEnumerator Execute(EventContext ctx)
    {
        panel = TutorialImagePanel.Open(title, entries);
        while (panel != null && !panel.IsDone)
        {
            if (ctx != null && ctx.IsCancelled)
                break;
            yield return null;
        }

        Close();
    }

    public override void Cancel(EventContext ctx) => Close();

    void Close()
    {
        if (panel != null)
            panel.Close();
        panel = null;
    }
}
