using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using HumanTyper.Core;

namespace HumanTyper;

/// <summary>
/// Command-line mode used for automated testing: types a file into a given window, then exits.
/// It only types if that window really has focus, and stops as soon as focus moves away.
/// Exit codes: 0 done, 1 bad arguments, 2 could not focus the window, 3 stopped/failed.
/// </summary>
internal static class CliTyper
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (!long.TryParse(args[1], out long handle) || !File.Exists(args[2])) return 1;
        double wpm = 300;
        if (args.Length > 3 && !double.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out wpm)) return 1;

        var hwnd = new IntPtr(handle);
        NativeMethods.SetForegroundWindow(hwnd);
        await Task.Delay(400);
        if (NativeMethods.GetForegroundWindow() != hwnd) return 2;

        double typos = 0.04;
        if (args.Length > 4 && !double.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out typos)) return 1;

        var plan = TypingPlanner.Build(File.ReadAllText(args[2]), new TypingOptions { TypoRate = typos });
        if (args.Length > 5)
        {
            // Debug: write the planned keystrokes so a run can be compared with what arrived.
            using var w = new StreamWriter(args[5]);
            foreach (var a in plan.Actions)
                w.WriteLine($"{a.Kind}\t{(a.Kind == ActionKind.Text ? a.Text : "")}\t{a.DelayFactor:0.000}");
        }
        using var session = new TypingSession(plan, new KeySender(), () => wpm)
        {
            TargetWindow = hwnd,
            StopOnFocusChange = true,
        };
        session.FocusLost += session.Stop;
        var result = await session.RunAsync();
        return result == SessionResult.Completed ? 0 : 3;
    }
}
