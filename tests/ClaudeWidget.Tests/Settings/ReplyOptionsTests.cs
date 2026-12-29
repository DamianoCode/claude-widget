using System.Text.Json;
using ClaudeWidget.Core.Settings;

namespace ClaudeWidget.Tests.Settings;

public sealed class ReplyOptionsTests
{
    [Theory]
    [InlineData("{}", true, true, false)]
    [InlineData("""{"replyClick":"open","replySend":"CtrlEnter"}""", true, false, true)]
    [InlineData("""{"replyClick":"coś","replySend":"coś"}""", true, true, false)]
    [InlineData("""{"replies":false,"replyClick":"reply"}""", false, false, false)]
    public void Replies_are_on_by_default_and_unknown_values_mean_the_default(string json, bool on, bool clickReplies, bool ctrlEnter)
    {
        var config = JsonSerializer.Deserialize(json, WidgetConfigJson.Default.WidgetConfig)!;

        Assert.Equal((on, clickReplies, ctrlEnter), (config.RepliesOn, config.ClickOpensReply, config.SendsWithCtrlEnter));
    }

    [Theory]
    [InlineData("{}", true, 10)]
    [InlineData("""{"awaySummary":false,"awayMinutes":30}""", false, 30)]
    [InlineData("""{"awayMinutes":0}""", true, null)]
    [InlineData("""{"awayMinutes":-5}""", true, null)]
    public void The_away_card_is_on_by_default_after_ten_minutes_and_zero_means_only_a_locked_screen(string json, bool on, int? minutes)
    {
        var config = JsonSerializer.Deserialize(json, WidgetConfigJson.Default.WidgetConfig)!;

        Assert.Equal((on, minutes), (config.AwaySummaryOn, config.AwayIdleMinutes));
    }

    [Fact]
    public void Hints_are_cleaned_and_survive_a_readable_file()
    {
        using var dir = new TempDir();
        var path = dir.File("widget-config.json");
        var config = new WidgetConfig { ReplyHints = ReplyOptions.CleanHints(["  Tak, ", "", "Zrób PR\r", "Zrób PR", "a", "b", "c", "d"]) };
        Assert.Equal(["Tak, ", "Zrób PR", "a", "b", "c"], config.ReplyHintTexts);

        WidgetConfigStore.Write(path, config);

        Assert.Contains("Zrób PR", File.ReadAllText(path));
        Assert.True(WidgetConfigStore.Read(path)!.SameSettings(config));
        Assert.False(config.SameSettings(config with { ReplyHints = [] }));
        Assert.Equal(ReplyOptions.DefaultHints, new WidgetConfig().ReplyHintTexts);
        Assert.Empty((config with { ReplyHints = [] }).ReplyHintTexts);
        Assert.True(new WidgetConfig().QuestionsOn);
    }
}
