using System;

namespace HumanTyper.Core;

public enum InputMode
{
    /// <summary>Send each character as a Unicode key event. Works with any keyboard layout.</summary>
    Unicode,
    /// <summary>Press real virtual keys (with Shift etc.). For apps that ignore Unicode events.</summary>
    VirtualKey,
}

public enum NewlineMode
{
    Enter,
    /// <summary>Shift+Enter, for chat apps where Enter sends the message.</summary>
    ShiftEnter,
}

public enum ActionKind { Text, Enter, Tab, Backspace }

/// <summary>
/// One key press. <see cref="DelayFactor"/> is the wait before the key, measured in
/// "average keystrokes" — the real time is DelayFactor × TypingPlan.BaseMs(currentWpm).
/// That way the speed can change live while typing.
/// </summary>
public readonly record struct TypeAction(ActionKind Kind, string Text, double DelayFactor);

public sealed class TypingOptions
{
    /// <summary>0 = robotic, evenly spaced keys. 1 = very human (jitter, pauses).</summary>
    public double Humanize { get; set; } = 0.6;

    /// <summary>How far the speed drifts up and down over time (0 to 0.6 = ±60%).</summary>
    public double SpeedVariation { get; set; } = 0.15;

    /// <summary>Chance of a typo on an eligible letter (0 to 0.5).</summary>
    public double TypoRate { get; set; } = 0.015;

    public bool ThinkingPauses { get; set; } = true;

    public bool StripIndentation { get; set; }
}

public sealed class TypingPlan
{
    private readonly double[] _suffix;

    public TypingPlan(TypeAction[] actions, int netChars)
    {
        Actions = actions;
        NetChars = netChars;
        _suffix = new double[actions.Length + 1];
        for (int i = actions.Length - 1; i >= 0; i--)
            _suffix[i] = _suffix[i + 1] + actions[i].DelayFactor;
    }

    public TypeAction[] Actions { get; }

    /// <summary>Number of characters in the final text.</summary>
    public int NetChars { get; }

    public int Count => Actions.Length;

    public double TotalFactor => _suffix[0];

    public double RemainingFactor(int index) => _suffix[Math.Clamp(index, 0, Actions.Length)];

    /// <summary>Average time per keystroke at a given WPM (1 word = 5 characters).</summary>
    public static double BaseMs(double wpm) => 60000.0 / (Math.Clamp(wpm, 1, 2000) * 5.0);

    public TimeSpan Estimate(double wpm) => TimeSpan.FromMilliseconds(TotalFactor * BaseMs(wpm));
}
