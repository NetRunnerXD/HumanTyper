using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace HumanTyper.Core;

public enum SessionResult { Completed, Stopped, Failed }

/// <summary>
/// Plays a <see cref="TypingPlan"/> on a background thread. Speed is read live from a
/// callback, so speeding up or slowing down takes effect right away — even mid-pause.
/// </summary>
public sealed class TypingSession : IDisposable
{
    private readonly TypingPlan _plan;
    private readonly KeySender _sender;
    private readonly Func<double> _wpm;
    private readonly ManualResetEventSlim _running = new(true);
    private readonly CancellationTokenSource _cts = new();
    private readonly Stopwatch _active = new();
    private readonly object _clock = new();
    private readonly Random _rng = new();
    private int _index;
    private int _net;
    private long _target;

    public TypingSession(TypingPlan plan, KeySender sender, Func<double> wpm)
    {
        _plan = plan;
        _sender = sender;
        _wpm = wpm;
    }

    /// <summary>Raised (on the worker thread) when typing auto-paused because the target lost focus.</summary>
    public event Action? FocusLost;

    public IntPtr TargetWindow
    {
        get => (IntPtr)Interlocked.Read(ref _target);
        set => Interlocked.Exchange(ref _target, (long)value);
    }

    public bool StopOnFocusChange { get; init; } = true;

    public TypingPlan Plan => _plan;

    public int Index => Volatile.Read(ref _index);

    public int NetChars => Volatile.Read(ref _net);

    public bool IsPaused => !_running.IsSet;

    public string? Error { get; private set; }

    public TimeSpan ActiveTime
    {
        get { lock (_clock) return _active.Elapsed; }
    }

    public double MeasuredWpm
    {
        get
        {
            double minutes = ActiveTime.TotalMinutes;
            return minutes > 0.03 ? NetChars / 5.0 / minutes : 0;
        }
    }

    public double Progress => _plan.TotalFactor <= 0 ? 1 : 1 - _plan.RemainingFactor(Index) / _plan.TotalFactor;

    public TimeSpan Remaining => TimeSpan.FromMilliseconds(_plan.RemainingFactor(Index) * BaseMs());

    public Task<SessionResult> RunAsync()
        => Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public void Pause()
    {
        lock (_clock)
        {
            _running.Reset();
            _active.Stop();
        }
    }

    public void Resume()
    {
        lock (_clock)
        {
            _active.Start();
            _running.Set();
        }
    }

    public void Stop() => _cts.Cancel();

    public void Dispose()
    {
        _cts.Dispose();
        _running.Dispose();
    }

    private double BaseMs() => TypingPlan.BaseMs(_wpm());

    private SessionResult Run()
    {
        var ct = _cts.Token;
        NativeMethods.timeBeginPeriod(1);
        lock (_clock) _active.Start();
        try
        {
            var actions = _plan.Actions;
            for (int i = 0; i < actions.Length; i++)
            {
                var a = actions[i];
                double baseMs = BaseMs();
                double hold = Math.Min(HoldMs(baseMs), Math.Max(4, a.DelayFactor * baseMs * 0.7));

                WaitFactor(Math.Max(0, a.DelayFactor - hold / baseMs), ct);
                WaitUntilReady(ct);

                var (down, up) = _sender.Build(a, LayoutFor(TargetWindow));
                _sender.Send(down);
                try { SleepPrecise(hold); }
                finally { _sender.Send(up); }

                Interlocked.Add(ref _net, a.Kind == ActionKind.Backspace ? -1 : 1);
                Volatile.Write(ref _index, i + 1);
            }
            return SessionResult.Completed;
        }
        catch (OperationCanceledException)
        {
            return SessionResult.Stopped;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return SessionResult.Failed;
        }
        finally
        {
            lock (_clock) _active.Stop();
            NativeMethods.timeEndPeriod(1);
        }
    }

    /// <summary>How long a key is held down: about 30% of a keystroke, 12–85 ms, with jitter.</summary>
    private double HoldMs(double baseMs) => Math.Clamp(baseMs * 0.3, 12, 85) * (0.75 + 0.5 * _rng.NextDouble());

    /// <summary>
    /// Waits for <paramref name="factor"/> keystrokes' worth of time. The current speed is
    /// re-read every few ms, so speed changes apply immediately. Pausing stops the clock.
    /// </summary>
    private void WaitFactor(double factor, CancellationToken ct)
    {
        if (factor <= 0) return;
        double done = 0;
        var sw = Stopwatch.StartNew();
        double last = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!_running.IsSet)
            {
                _running.Wait(ct);
                last = sw.Elapsed.TotalMilliseconds;
                continue;
            }

            double now = sw.Elapsed.TotalMilliseconds;
            double baseMs = BaseMs();
            done += (now - last) / baseMs;
            last = now;

            double remainingMs = (factor - done) * baseMs;
            if (remainingMs <= 0) return;
            if (remainingMs > 25) Thread.Sleep((int)Math.Min(remainingMs - 10, 40));
            else if (remainingMs > 2) Thread.Sleep(1);
            else Thread.SpinWait(200);
        }
    }

    private static void SleepPrecise(double ms)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            double remaining = ms - sw.Elapsed.TotalMilliseconds;
            if (remaining <= 0) return;
            if (remaining > 2) Thread.Sleep(1);
            else Thread.SpinWait(200);
        }
    }

    /// <summary>
    /// Blocks while paused, while the user holds Ctrl/Alt/Shift/Win (e.g. pressing a speed
    /// hotkey — otherwise they would mix with typed keys), and pauses if focus left the target.
    /// </summary>
    private void WaitUntilReady(CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!_running.IsSet)
            {
                _running.Wait(ct);
                continue;
            }

            var target = TargetWindow;
            if (StopOnFocusChange && target != IntPtr.Zero)
            {
                var fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero)
                {
                    Thread.Sleep(20); // window switch in progress
                    continue;
                }
                if (fg != target)
                {
                    Pause();
                    FocusLost?.Invoke();
                    continue;
                }
            }

            if (UserModifiersDown())
            {
                Thread.Sleep(10);
                continue;
            }
            return;
        }
    }

    private static bool UserModifiersDown() =>
        NativeMethods.IsKeyDown(NativeMethods.VK_SHIFT) ||
        NativeMethods.IsKeyDown(NativeMethods.VK_CONTROL) ||
        NativeMethods.IsKeyDown(NativeMethods.VK_MENU) ||
        NativeMethods.IsKeyDown(NativeMethods.VK_LWIN) ||
        NativeMethods.IsKeyDown(NativeMethods.VK_RWIN);

    private static IntPtr LayoutFor(IntPtr hwnd)
    {
        uint thread = hwnd == IntPtr.Zero ? 0 : NativeMethods.GetWindowThreadProcessId(hwnd, out _);
        return NativeMethods.GetKeyboardLayout(thread);
    }
}
