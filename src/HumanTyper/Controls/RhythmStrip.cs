using System;
using System.Windows;
using System.Windows.Media;
using HumanTyper.Core;

namespace HumanTyper.Controls;

/// <summary>
/// Draws the planned key presses over time: one mark per key, gaps where the typing pauses,
/// red marks for a typo and its correction. While typing it scrolls past a fixed playhead,
/// and the line along the bottom shows how much of the text is done.
/// </summary>
public sealed class RhythmStrip : FrameworkElement
{
    private const double PixelsPerMs = 0.035;

    private static readonly Brush Ribbon = Frozen("#14262A");
    private static readonly Brush Key = Frozen("#EEF4F2");
    private static readonly Brush KeyAhead = Frozen("#7E9995");
    private static readonly Brush Fix = Frozen("#FF6A5E");
    private static readonly Brush FixAhead = Frozen("#C4493F");

    private TypingPlan? _plan;
    private double[] _times = Array.Empty<double>();
    private bool[] _isFix = Array.Empty<bool>();
    private bool _running;
    private bool _sample;
    private double _position;
    private double _progress;
    private double _wpm = 60;

    /// <summary>Shows a plan that isn't running. <paramref name="sample"/> dims it.</summary>
    public void Preview(TypingPlan plan, double wpm, bool sample)
    {
        Load(plan);
        _running = false;
        _sample = sample;
        _position = 0;
        _progress = 0;
        _wpm = wpm;
        InvalidateVisual();
    }

    /// <summary>Follows a running plan; call often for smooth movement.</summary>
    public void Follow(TypingPlan plan, int index, double progress, double wpm)
    {
        if (!ReferenceEquals(plan, _plan)) { Load(plan); _position = 0; }
        _running = true;
        _sample = false;
        _progress = progress;
        _wpm = wpm;

        double target = index <= 0 || _times.Length == 0 ? 0 : _times[Math.Min(index, _times.Length) - 1];
        _position = SystemParameters.ClientAreaAnimation ? _position + (target - _position) * 0.45 : target;
        InvalidateVisual();
    }

    private void Load(TypingPlan plan)
    {
        _plan = plan;
        var actions = plan.Actions;
        _times = new double[actions.Length];
        _isFix = new bool[actions.Length];

        double t = 0;
        for (int i = 0; i < actions.Length; i++)
        {
            t += actions[i].DelayFactor;
            _times[i] = t;
        }

        // A run of n backspaces removes the n keys before it, so those are the mistake.
        for (int i = 0; i < actions.Length; i++)
        {
            if (actions[i].Kind != ActionKind.Backspace) continue;
            int start = i;
            while (i < actions.Length && actions[i].Kind == ActionKind.Backspace) i++;
            for (int k = Math.Max(0, 2 * start - i); k < i; k++) _isFix[k] = true;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawRectangle(Ribbon, null, new Rect(0, 0, w, h));

        if (_plan is { Count: > 0 })
        {
            double scale = Math.Clamp(TypingPlan.BaseMs(_wpm) * PixelsPerMs, 1.6, 26);
            double origin = _running ? Math.Round(w * 0.35) : 8;
            double markWidth = scale < 3 ? 1 : 2;
            double baseline = h - 8;

            int first = Array.BinarySearch(_times, _position - origin / scale);
            if (first < 0) first = ~first;
            for (int i = first; i < _times.Length; i++)
            {
                double x = Math.Round(origin + (_times[i] - _position) * scale);
                if (x > w) break;

                var action = _plan.Actions[i];
                double height = action.Kind switch
                {
                    ActionKind.Enter => baseline - 4,
                    ActionKind.Text when action.Text == " " => 5,
                    _ => (baseline - 4) * 0.68,
                };
                bool done = _running ? _times[i] <= _position + 0.01 : !_sample;
                Brush brush = _isFix[i] ? (done ? Fix : FixAhead) : (done ? Key : KeyAhead);
                dc.DrawRectangle(brush, null, new Rect(x, baseline - height, markWidth, height));
            }

            if (_running)
            {
                dc.DrawRectangle(Key, null, new Rect(origin, 0, 1, h));
                dc.DrawRectangle(Key, null, new Rect(0, h - 3, w * Math.Clamp(_progress, 0, 1), 3));
            }
        }
        dc.Pop();
    }

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
