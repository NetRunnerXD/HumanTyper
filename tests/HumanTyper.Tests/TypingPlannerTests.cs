using System.Text;
using HumanTyper.Core;
using Xunit;

namespace HumanTyper.Tests;

public class TypingPlannerTests
{
    private const string Sample =
        "Hello there! This is a test of the human typing engine.\n" +
        "It has punctuation, numbers like 42 and 3.14, a URL https://example.com/a_b?x=1,\n" +
        "\tcode such as foo(bar) { return x == y; } and an emoji 🙂 too.\r\n" +
        "Quick brown foxes jump over lazy dogs; QWERTY keyboards are everywhere.";

    /// <summary>Replays a plan the way the target app would see it.</summary>
    private static string Replay(TypingPlan plan)
    {
        var sb = new StringBuilder();
        foreach (var a in plan.Actions)
        {
            switch (a.Kind)
            {
                case ActionKind.Text: sb.Append(a.Text); break;
                case ActionKind.Enter: sb.Append('\n'); break;
                case ActionKind.Tab: sb.Append('\t'); break;
                case ActionKind.Backspace:
                    Assert.True(sb.Length > 0, "Backspace with nothing typed");
                    sb.Length--;
                    break;
            }
        }
        return sb.ToString();
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0)]
    [InlineData(0.6, 0.15, 0.015)]
    [InlineData(1.0, 0.5, 0.08)]
    [InlineData(1.0, 0.6, 0.5)]
    public void Replaying_the_plan_gives_exactly_the_input(double humanize, double variation, double typos)
    {
        var options = new TypingOptions { Humanize = humanize, SpeedVariation = variation, TypoRate = typos };
        string expected = TypingPlanner.Normalize(Sample, false);
        for (int seed = 0; seed < 300; seed++)
        {
            var plan = TypingPlanner.Build(Sample, options, seed);
            Assert.Equal(expected, Replay(plan));
        }
    }

    [Fact]
    public void Typos_actually_happen_at_high_rate()
    {
        var plan = TypingPlanner.Build(Sample, new TypingOptions { TypoRate = 0.5 }, seed: 1);
        Assert.Contains(plan.Actions, a => a.Kind == ActionKind.Backspace);
    }

    [Fact]
    public void Average_speed_matches_chosen_wpm()
    {
        // Factors are scaled so total time = characters × base keystroke time.
        foreach (var typos in new[] { 0.0, 0.05 })
        {
            var plan = TypingPlanner.Build(Sample, new TypingOptions { TypoRate = typos, SpeedVariation = 0.4 }, seed: 7);
            Assert.Equal(plan.NetChars, plan.TotalFactor, precision: 6);
            var expected = TimeSpan.FromMinutes(plan.NetChars / 5.0 / 60);
            Assert.Equal(expected.TotalMilliseconds, plan.Estimate(60).TotalMilliseconds, precision: 3);
        }
    }

    [Fact]
    public void No_typos_means_one_action_per_character()
    {
        var plan = TypingPlanner.Build(Sample, new TypingOptions { TypoRate = 0 }, seed: 3);
        Assert.Equal(plan.NetChars, plan.Count);
        Assert.DoesNotContain(plan.Actions, a => a.Kind == ActionKind.Backspace);
    }

    [Fact]
    public void Robotic_mode_has_even_timing()
    {
        var plan = TypingPlanner.Build("abcdefghij klmnop", new TypingOptions { Humanize = 0, SpeedVariation = 0, TypoRate = 0 }, seed: 3);
        foreach (var a in plan.Actions.Skip(1))
            Assert.InRange(a.DelayFactor, 0.75, 1.35);
    }

    [Fact]
    public void Never_typos_inside_urls_numbers_or_code()
    {
        const string text = "https://example.com/path_1 x9 foo(bar) a=b 12345 snake_case";
        for (int seed = 0; seed < 200; seed++)
        {
            var plan = TypingPlanner.Build(text, new TypingOptions { TypoRate = 0.5 }, seed);
            Assert.DoesNotContain(plan.Actions, a => a.Kind == ActionKind.Backspace);
        }
    }

    [Fact]
    public void Emoji_is_one_keystroke()
    {
        var plan = TypingPlanner.Build("a🙂b", new TypingOptions { TypoRate = 0 }, seed: 1);
        Assert.Equal(3, plan.Count);
        Assert.Equal("🙂", plan.Actions[1].Text);
    }

    [Fact]
    public void Newlines_and_indentation_are_normalized()
    {
        Assert.Equal("a\nb\nc", TypingPlanner.Normalize("a\r\nb\rc", false));
        Assert.Equal("if x:\nreturn 1\nend", TypingPlanner.Normalize("if x:\r\n    return 1\n\tend", true));

        var plan = TypingPlanner.Build("a\r\n\tb", new TypingOptions { TypoRate = 0 }, seed: 1);
        Assert.Equal(new[] { ActionKind.Text, ActionKind.Enter, ActionKind.Tab, ActionKind.Text },
            plan.Actions.Select(a => a.Kind).ToArray());
    }

    [Fact]
    public void Empty_text_gives_empty_plan()
    {
        var plan = TypingPlanner.Build("", new TypingOptions(), seed: 1);
        Assert.Equal(0, plan.Count);
        Assert.Equal(0, plan.TotalFactor);
    }

    [Fact]
    public void Remaining_time_shrinks_as_typing_progresses()
    {
        var plan = TypingPlanner.Build(Sample, new TypingOptions(), seed: 5);
        Assert.Equal(plan.TotalFactor, plan.RemainingFactor(0));
        Assert.Equal(0, plan.RemainingFactor(plan.Count));
        Assert.True(plan.RemainingFactor(plan.Count / 2) < plan.TotalFactor);
    }
}
