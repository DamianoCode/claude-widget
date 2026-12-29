using ClaudeWidget.Core;
using ClaudeWidget.Core.Sessions;

namespace ClaudeWidget.Tests.Sessions;

public sealed class SentReplyTests
{
    private const long Sent = 100_000;

    private static SessionInfo Session(string kind, long since) => new() { Id = "s1", Kind = kind, Since = since, Project = "p", Name = "n", Summary = "stary wynik" };

    [Fact]
    public void A_finished_chat_shows_work_at_once_and_forgets_the_reply_when_the_turn_ends()
    {
        var (waitingForHook, first) = new SentReply("scal", Sent).Apply(Session(SessionKinds.Idle, Sent - 5000), Sent + 200);
        Assert.Equal((SessionKinds.Working, "scal", false), (waitingForHook.Kind, waitingForHook.Sent, waitingForHook.SentQueued));

        var (working, second) = first!.Apply(Session(SessionKinds.Working, Sent + 300), Sent + 1000);
        Assert.Equal(("scal", false), (working.Sent, working.SentQueued));

        var (done, third) = second!.Apply(Session(SessionKinds.New, Sent + 9000), Sent + 9100);
        Assert.Equal(SessionKinds.New, done.Kind);
        Assert.Null(done.Sent);
        Assert.Null(third);
    }

    [Fact]
    public void A_queued_reply_waits_for_the_current_turn_and_hides_its_short_lived_result()
    {
        var (busy, first) = new SentReply("potem", Sent).Apply(Session(SessionKinds.Working, Sent - 60_000), Sent + 50_000);
        Assert.True(busy.SentQueued);

        var (between, second) = first!.Apply(Session(SessionKinds.New, Sent + 60_000), Sent + 60_100);
        Assert.Equal(SessionKinds.Working, between.Kind);

        var (next, _) = second!.Apply(Session(SessionKinds.Working, Sent + 60_500), Sent + 61_000);
        Assert.False(next.SentQueued);
    }

    [Fact]
    public void A_turn_that_never_starts_does_not_look_like_work_forever()
    {
        var (session, next) = new SentReply("x", Sent).Apply(Session(SessionKinds.Idle, Sent - 1), Sent + SentReply.GraceMs);
        Assert.Equal(SessionKinds.Idle, session.Kind);
        Assert.Null(next);
    }

    [Theory]
    [InlineData("Orca", null, true)]
    [InlineData("Code", null, false)]
    [InlineData("Orca", "term_1", false)]
    public void Only_a_chat_started_by_orca_itself_can_be_answered(string parent, string? terminal, bool expected)
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.State)!, new SessionState { State = SessionStates.Done, Since = 1, Pid = 111, UpdatedAt = 1, OrcaSessionId = "a1", OrcaTerminal = terminal }, StateJson.Default.SessionState);

        var session = Assert.Single(new SessionAggregator(paths, new FakeProcessProbe().Alive(111).Parent(111, parent)).GetSessions(2));

        Assert.Equal(expected, session.IsOrcaChat);
    }
}
