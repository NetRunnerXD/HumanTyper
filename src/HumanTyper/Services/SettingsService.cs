using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using HumanTyper.Core;

namespace HumanTyper.Services;

public sealed class AppSettings
{
    public double Wpm { get; set; } = 60;
    public double SpeedStep { get; set; } = 10;
    public double Humanize { get; set; } = 0.6;
    public double SpeedVariation { get; set; } = 0.15;
    public double TypoRate { get; set; } = 0.015;
    public bool ThinkingPauses { get; set; } = true;
    public int CountdownSeconds { get; set; } = 2;
    public InputMode InputMode { get; set; } = InputMode.Unicode;
    public NewlineMode NewlineMode { get; set; } = NewlineMode.Enter;
    public bool StripIndentation { get; set; }
    public bool StopOnFocusChange { get; set; } = true;
    public double Opacity { get; set; } = 0.97;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 390;
    public double Height { get; set; } = 470;

    public const double MinWpm = 10;
    public const double MaxWpm = 1500;

    /// <summary>The slider covers 10–250; typed speeds above that stretch the slider.</summary>
    public const double SliderMaxWpm = 250;

    public AppSettings Sanitize()
    {
        Wpm = Math.Clamp(Wpm, MinWpm, MaxWpm);
        SpeedStep = Math.Clamp(SpeedStep, 1, 100);
        Humanize = Math.Clamp(Humanize, 0, 1);
        SpeedVariation = Math.Clamp(SpeedVariation, 0, 0.5);
        TypoRate = Math.Clamp(TypoRate, 0, 0.08);
        CountdownSeconds = Math.Clamp(CountdownSeconds, 0, 10);
        Opacity = Math.Clamp(Opacity, 0.4, 1);
        Width = Math.Clamp(Width, 330, 1600);
        Height = Math.Clamp(Height, 300, 1400);
        return this;
    }

    public TypingOptions ToTypingOptions() => new()
    {
        Humanize = Humanize,
        SpeedVariation = SpeedVariation,
        TypoRate = TypoRate,
        ThinkingPauses = ThinkingPauses,
        StripIndentation = StripIndentation,
    };
}

public static class SettingsService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HumanTyper");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings()).Sanitize();
        }
        catch
        {
            // Corrupt file: fall back to defaults.
        }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
        }
        catch
        {
            // Not critical.
        }
    }
}
