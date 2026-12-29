using ClaudeWidget.Core.Sessions;

namespace ClaudeWidget.Tests.Sessions;

public sealed class AwayTests
{
    private const long Min = 60_000;
    private static readonly long Noon = new DateTimeOffset(new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();

    private readonly AwayTracker _tracker = new();
    private readonly List<SessionInfo> _sessions = [];
    private long _now = Noon;
    private long _input = Noon;
    private bool _locked;

    private static SessionInfo Session(string id, string kind, long since, string summary = "") =>
        new() { Id = id, Kind = kind, Since = since, Project = "api", Name = id, Summary = summary };

    private void Set(string id, string kind, string summary = "")
    {
        _sessions.RemoveAll(s => s.Id == id);
        _sessions.Add(Session(id, kind, _now, summary));
    }

    // Widżet odzywa się co sekundę; w testach co 10 s.
    private AwaySummary? Pass(long ms, bool active = false)
    {
        AwaySummary? summary = null;
        for (var end = _now + ms; _now < end;)
        {
            _now += 10_000;
            if (active) _input = _now;
            summary = Tick() ?? summary;
        }
        return summary;
    }

    private AwaySummary? Tick() => _tracker.Tick(_now, _now - _input, _locked, _sessions);

    private AwaySummary? ComeBack()
    {
        _locked = false;
        _input = _now;
        return Tick();
    }

    [Fact]
    public void Coming_back_sums_up_what_finished_and_what_waits_since_the_last_move()
    {
        Pass(Min, active: true);
        var left = _now;
        Pass(3 * Min);
        Set("a", SessionKinds.New, "pierwszy"); // zanim minęło 10 minut bezczynności
        Pass(20 * Min);
        Set("a", SessionKinds.New, "drugi");
        Set("b", SessionKinds.Waiting);
        Assert.Null(Pass(Min));
        Assert.True(_tracker.IsAway);

        var away = ComeBack();

        Assert.Equal((left, _now), (away!.Since, away.Until));
        Assert.Equal(("drugi", 2), (Assert.Single(away.Finished).Session.Summary, away.Finished[0].Count));
        Assert.Equal("b", Assert.Single(away.Waiting).Id);
        Assert.False(_tracker.IsAway);
    }

    [Fact]
    public void Nothing_new_means_no_summary()
    {
        Set("old", SessionKinds.New);
        Set("asks", SessionKinds.Waiting);
        Pass(2 * Min, active: true);
        Pass(30 * Min);
        Assert.Null(ComeBack());
    }

    [Fact]
    public void A_locked_screen_counts_at_once_but_a_very_short_break_does_not()
    {
        _tracker.IdleMs = null;
        Pass(Min, active: true);
        _locked = true;
        Pass(20_000);
        Set("a", SessionKinds.New);
        Pass(10_000);
        Assert.Null(ComeBack());

        Pass(Min, active: true);
        _locked = true;
        Pass(Min);
        Set("a", SessionKinds.New);
        Pass(Min);
        Assert.Single(ComeBack()!.Finished);
    }

    [Fact]
    public void Without_a_time_limit_sitting_still_is_not_leaving()
    {
        _tracker.IdleMs = null;
        Pass(Min, active: true);
        Set("a", SessionKinds.New);
        Pass(60 * Min);
        Assert.False(_tracker.IsAway);
        Assert.Null(ComeBack());
    }

    [Fact]
    public void Sleep_is_noticed_by_the_gap_even_when_the_password_was_already_typed()
    {
        _tracker.IdleMs = null;
        Pass(Min, active: true);
        var left = _now;
        _now += 8 * 60 * Min;
        Set("a", SessionKinds.New);

        Assert.Equal(left, ComeBack()!.Since);
    }

    [Fact]
    public void A_bumped_mouse_does_not_lose_the_summary()
    {
        Pass(Min, active: true);
        var left = _now;
        Pass(20 * Min);
        Set("a", SessionKinds.New);
        Pass(Min);
        Assert.NotNull(ComeBack());

        Pass(40 * Min); // nikt nie usiadł
        var away = ComeBack();
        Assert.Equal(left, away!.Since);
        Assert.Equal("a", Assert.Single(away.Finished).Session.Id);

        Pass(5 * Min, active: true); // teraz już tak
        Pass(20 * Min);
        Assert.Null(ComeBack());
    }

    [Fact]
    public void Work_that_moved_on_is_not_finished_and_a_closed_session_is_still_listed()
    {
        Pass(Min, active: true);
        Pass(20 * Min);
        Set("closed", SessionKinds.New, "zrobione");
        Set("again", SessionKinds.New);
        Pass(Min);
        Set("again", SessionKinds.Working);
        _sessions.RemoveAll(s => s.Id == "closed");
        Pass(Min);
        var away = ComeBack()!;

        Assert.Equal("closed", Assert.Single(away.Finished).Session.Id);
        var row = Assert.Single(AwayCard.Rows(away, _sessions));
        Assert.True(row.Inert);
        Assert.EndsWith("sesja już zamknięta", row.Meta);
        Assert.Equal("1 sesja pracuje dalej", AwayCard.StillWorking(away, _sessions));
    }

    [Fact]
    public void The_card_follows_sessions_after_the_return()
    {
        var until = Noon + 84 * Min;
        var asks = Session("ask", SessionKinds.Waiting, Noon + 21 * Min);
        var done = Session("done", SessionKinds.New, Noon + 70 * Min, "Gotowe.");
        var away = new AwaySummary(Noon, until, [asks], [new FinishedWork(done, done.Since, 3)]);

        Assert.Equal("Nie było Cię 1 h 24 min", AwayCard.Title(away));
        Assert.Equal("12:00–13:24 · czeka 1 · skończone 1", AwayCard.Subtitle(away));
        // Przejrzany wynik zostaje na karcie, dopóki sesja nie ruszy dalej.
        Assert.Equal(["api · czeka od 12:21", "api · 13:10 · 3 wyniki, to ostatni"],
            AwayCard.Rows(away, [asks, done with { Kind = SessionKinds.Idle, Summary = "" }]).Select(row => row.Meta));
        var moved = AwayCard.Rows(away, [done with { Kind = SessionKinds.Working, Since = until + 1, Sent = "scal" }]);
        Assert.Equal((SessionKinds.Working, null, false), (Assert.Single(moved).Session.Kind, moved[0].Meta, moved[0].Inert));
        Assert.StartsWith("28.12 12:00–", AwayCard.Subtitle(away with { Since = Noon - 24 * 60 * Min }));
        Assert.Equal("2 sesje pracują dalej", AwayCard.StillWorking(away, [Session("x", SessionKinds.Working, 1), Session("y", SessionKinds.Working, 1)]));
    }
}
