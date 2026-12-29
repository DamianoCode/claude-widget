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
}
