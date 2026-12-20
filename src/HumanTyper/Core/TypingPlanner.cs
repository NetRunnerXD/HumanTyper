using System;
using System.Collections.Generic;

namespace HumanTyper.Core;

/// <summary>
/// Turns text into a list of key presses with human-like timing and (optional) typos that
/// get corrected. Replaying the plan always produces exactly the input text.
/// </summary>
public static class TypingPlanner
{
    private const string SentenceEnd = ".!?";
    private const string ClauseEnd = ",;:";

    private static readonly HashSet<string> FastBigrams = new(StringComparer.Ordinal)
    {
        "th", "he", "in", "er", "an", "re", "on", "at", "en", "nd", "ti", "es", "or", "te",
        "of", "ed", "is", "it", "al", "ar", "st", "to", "nt", "ng", "se", "ha", "as", "ou",
        "io", "le", "ve", "co", "me", "de", "hi", "ri", "ro", "ic", "ne", "ea", "ra", "ce",
    };

    private static readonly Dictionary<char, string> QwertyNeighbors = new()
    {
        ['q'] = "wa", ['w'] = "qeas", ['e'] = "wrsd", ['r'] = "etdf", ['t'] = "ryfg",
        ['y'] = "tugh", ['u'] = "yihj", ['i'] = "uojk", ['o'] = "ipkl", ['p'] = "ol",
        ['a'] = "qwsz", ['s'] = "awedxz", ['d'] = "serfcx", ['f'] = "drtgvc", ['g'] = "ftyhbv",
        ['h'] = "gyujnb", ['j'] = "huikmn", ['k'] = "jiolm", ['l'] = "kop",
        ['z'] = "asx", ['x'] = "zsdc", ['c'] = "xdfv", ['v'] = "cfgb", ['b'] = "vghn",
        ['n'] = "bhjm", ['m'] = "njk",
    };

    /// <summary>Converts CRLF/CR to LF and optionally removes leading spaces/tabs on each line.</summary>
    public static string Normalize(string text, bool stripIndentation)
    {
        string s = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        if (!stripIndentation) return s;
        var lines = s.Split('\n');
        for (int i = 0; i < lines.Length; i++) lines[i] = lines[i].TrimStart(' ', '\t');
        return string.Join('\n', lines);
    }

    /// <summary>Splits into keystroke units; a surrogate pair (emoji etc.) is one unit.</summary>
    public static List<string> SplitUnits(string s)
    {
        var list = new List<string>(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                list.Add(s.Substring(i, 2));
                i++;
            }
            else
            {
                list.Add(s[i].ToString());
            }
        }
        return list;
    }

    public static TypingPlan Build(string text, TypingOptions options, int? seed = null)
    {
        var rng = seed is int sd ? new Random(sd) : new Random();
        var units = SplitUnits(Normalize(text, options.StripIndentation));
        var actions = new List<TypeAction>(units.Count + units.Count / 16 + 8);

        double h = Math.Clamp(options.Humanize, 0, 1);
        double sigma = 0.06 + 0.34 * h;
        double typoRate = Math.Clamp(options.TypoRate, 0, 0.5);
        var drift = new SpeedDrift(rng, Math.Clamp(options.SpeedVariation, 0, 0.6));
        int cooldown = 0;

        for (int i = 0; i < units.Count; i++)
        {
            double speed = drift.Next();
            double factor = KeyFactor(units, i, rng, sigma, h, options.ThinkingPauses) / speed;

            if (cooldown > 0)
            {
                cooldown--;
            }
            else if (typoRate > 0 && IsTypoEligible(units, i) && rng.NextDouble() < typoRate)
            {
                EmitTypo(units, i, factor, speed, sigma, h, rng, actions);
                cooldown = 3 + rng.Next(4);
                continue;
            }

            actions.Add(ToAction(units[i], factor));
        }

        // Scale so the whole run averages exactly the chosen WPM (pauses and typos included).
        double sum = 0;
        foreach (var a in actions) sum += a.DelayFactor;
        if (sum > 0 && units.Count > 0)
        {
            double scale = units.Count / sum;
            for (int k = 0; k < actions.Count; k++)
                actions[k] = actions[k] with { DelayFactor = actions[k].DelayFactor * scale };
        }

        return new TypingPlan(actions.ToArray(), units.Count);
    }

    private static double KeyFactor(List<string> units, int i, Random rng, double sigma, double h, bool thinking)
    {
        if (i == 0) return 0.6;

        string u = units[i];
        string prev = units[i - 1];
        char c = u[0];
        char p = prev[0];

        double f = Jitter(rng, sigma);

        if (FastBigrams.Contains((prev + u).ToLowerInvariant())) f *= 1 - 0.3 * h;

        if (char.IsDigit(c)) f *= 1 + 0.25 * h;
        else if (char.IsUpper(c)) f *= 1 + 0.2 * h;
        else if (c == ' ') f *= 1 - 0.1 * h;
        else if (!char.IsLetter(c) && !char.IsWhiteSpace(c)) f *= 1 + 0.4 * h;

        if (p == '\n') f += h * Uniform(rng, 2.5, 7);
        else if (SentenceEnd.IndexOf(p) >= 0 && (c == ' ' || c == '\n')) f += h * Uniform(rng, 1.5, 3.5);
        else if (ClauseEnd.IndexOf(p) >= 0 && c == ' ') f += h * Uniform(rng, 0.6, 1.8);
        else if (p == ' ' && c != ' ') f += h * Uniform(rng, 0.15, 0.8);

        if (thinking && (p == ' ' || p == '\n') && c != ' ' && rng.NextDouble() < 0.02 * h)
            f += Uniform(rng, 5, 15);

        return f;
    }

    /// <summary>
    /// Types a mistake (wrong neighbor key, doubled letter or swapped letters), maybe a couple
    /// more letters, then a "noticing" pause, backspaces, and the correct letter.
    /// </summary>
    private static void EmitTypo(List<string> units, int i, double firstFactor, double speed,
        double sigma, double h, Random rng, List<TypeAction> actions)
    {
        string u = units[i];
        var wrong = new List<string>(5);
        int resumeFrom;

        double roll = rng.NextDouble();
        bool canSwap = i + 1 < units.Count && IsAsciiLetter(units[i + 1])
                       && !string.Equals(units[i + 1], u, StringComparison.OrdinalIgnoreCase);
        string? neighbor = NeighborOf(u, rng);

        if (roll < 0.2 && canSwap)
        {
            wrong.Add(units[i + 1]);
            wrong.Add(u);
            resumeFrom = i + 2;
        }
        else if (roll < 0.4 || neighbor == null)
        {
            wrong.Add(u);
            wrong.Add(u);
            resumeFrom = i + 1;
        }
        else
        {
            wrong.Add(neighbor);
            resumeFrom = i + 1;
        }

        // Keep going for 0–2 more letters before noticing the mistake.
        int extra = rng.Next(0, 3);
        for (int j = resumeFrom; j < units.Count && extra > 0 && IsAsciiLetter(units[j]); j++, extra--)
            wrong.Add(units[j]);

        for (int k = 0; k < wrong.Count; k++)
            actions.Add(new TypeAction(ActionKind.Text, wrong[k], k == 0 ? firstFactor : Jitter(rng, sigma) / speed));

        for (int k = 0; k < wrong.Count; k++)
        {
            double f = k == 0
                ? Uniform(rng, 1.5, 4.0) * (0.5 + h)      // noticing the mistake
                : 0.45 * Jitter(rng, sigma * 0.5);        // quick backspaces
            actions.Add(new TypeAction(ActionKind.Backspace, string.Empty, f));
        }

        actions.Add(ToAction(u, Uniform(rng, 0.8, 1.5) / speed));
    }

    /// <summary>Typos only go on letters inside plain words — never in numbers, URLs, code, etc.</summary>
    internal static bool IsTypoEligible(List<string> units, int i)
    {
        if (!IsAsciiLetter(units[i])) return false;

        int start = i, end = i;
        while (start > 0 && !IsSpace(units[start - 1])) start--;
        while (end < units.Count - 1 && !IsSpace(units[end + 1])) end++;

        while (start <= end && "\"'([{".Contains(units[start][0]) && units[start].Length == 1) start++;
        while (end >= start && ".,;:!?)]}\"'".Contains(units[end][0]) && units[end].Length == 1) end--;

        if (end - start + 1 < 2 || i < start || i > end) return false;

        for (int k = start; k <= end; k++)
        {
            string w = units[k];
            if (w.Length != 1) return false;
            char ch = w[0];
            if (!(IsAsciiLetter(w) || ch == '-' || ch == '\'')) return false;
        }
        return true;
    }

    private static bool IsSpace(string u) => u.Length == 1 && char.IsWhiteSpace(u[0]);

    private static bool IsAsciiLetter(string u) => u.Length == 1 && u[0] < 128 && char.IsLetter(u[0]);

    private static string? NeighborOf(string u, Random rng)
    {
        char c = u[0];
        if (!QwertyNeighbors.TryGetValue(char.ToLowerInvariant(c), out var options)) return null;
        char n = options[rng.Next(options.Length)];
        return (char.IsUpper(c) ? char.ToUpperInvariant(n) : n).ToString();
    }

    private static TypeAction ToAction(string u, double factor) => u switch
    {
        "\n" => new TypeAction(ActionKind.Enter, u, factor),
        "\t" => new TypeAction(ActionKind.Tab, u, factor),
        _ => new TypeAction(ActionKind.Text, u, factor),
    };

    private static double Uniform(Random rng, double min, double max) => min + rng.NextDouble() * (max - min);

    /// <summary>Log-normal multiplier with mean 1.</summary>
    private static double Jitter(Random rng, double sigma)
        => Math.Exp(-sigma * sigma / 2 + sigma * Gaussian(rng));

    internal static double Gaussian(Random rng)
    {
        double u1 = 1.0 - rng.NextDouble();
        double u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>Slow wave plus random walk, so the speed drifts up and down over a long text.</summary>
    private sealed class SpeedDrift
    {
        private readonly Random _rng;
        private readonly double _amp;
        private double _angle;
        private double _period;
        private double _walk;

        public SpeedDrift(Random rng, double amplitude)
        {
            _rng = rng;
            _amp = amplitude;
            _angle = rng.NextDouble() * 2 * Math.PI;
            _period = 120 + rng.Next(220);
        }

        public double Next()
        {
            if (_amp <= 0) return 1;
            _angle += 2 * Math.PI / _period;
            if (_rng.NextDouble() < 0.004) _period = 120 + _rng.Next(220);
            _walk = Math.Clamp(_walk * 0.98 + Gaussian(_rng) * 0.12, -1, 1);
            return Math.Max(0.25, 1 + _amp * (0.65 * Math.Sin(_angle) + 0.35 * _walk));
        }
    }
}
