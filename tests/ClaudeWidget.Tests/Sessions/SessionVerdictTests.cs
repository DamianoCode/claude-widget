using System.Text.Json;
using ClaudeWidget.Core;
using ClaudeWidget.Core.Agents;
using ClaudeWidget.Core.Hook;
using ClaudeWidget.Core.Sessions;

namespace ClaudeWidget.Tests.Sessions;

/// <summary>Stan z hooka kontra to, co sesja naprawdę robi. Czasy i wpisy z odtworzonego błędu (Orca, 29.12.2026).</summary>
public sealed class SessionVerdictTests
{
    private const long Asked = 1798550597351;
    private const string Command = "rm -rf /tmp/cw-probe; sleep 240";

    // Host zgodził się, zanim hook zapisał prośbę: start jest 47 ms wcześniejszy.
    private static string Started(long at, string command = Command) =>
        $$$"""{"type":"call-started","sessionId":"s1","timestamp":"{{{DateTimeOffset.FromUnixTimeMilliseconds(at).UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'}}}","toolUseId":"toolu_1","name":"Bash","input":{"command":"{{{command}}}","description":"Sprzątanie"}}""";

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static readonly JsonElement PendingBash = Json($$$"""{"name":"Bash","input":{"command":"{{{Command}}}","description":"Sprzątanie"}}""");

    private static SessionState Asking(bool? subagent = null, string? transcript = null) => new()
    {
        State = SessionStates.Waiting,
        Since = Asked,
        TurnStartedAt = Asked - 60_000,
        Detail = "Zgoda: Bash",
        PendingTool = PendingBash,
        Subagent = subagent,
        Pid = 111,
        TranscriptPath = transcript,
        UpdatedAt = Asked,
    };

    private static AgentSession Live(string status, long since = Asked, string waitingFor = "") => new()
    {
        SessionId = "s1", Id = "s1", Kind = "interactive", Pid = 111, Status = status, StatusSince = since, WaitingFor = waitingFor,
    };

    private static Verdict Judge(SessionState state, AgentSession? live = null, long listedAfter = 2000, bool started = false, long after = 3000) =>
        SessionVerdict.Judge(state, live, state.UpdatedAt + listedAfter, started, state.UpdatedAt + after);

    [Fact]
    public void A_call_that_started_answers_the_permission_request_even_if_logged_just_before_it()
    {
        Assert.True(StartedCall.Find([Started(Asked - 47)], PendingBash, Asked));
        Assert.True(StartedCall.Find([Started(Asked + 90_000), """{"type":"pr-link"}"""], PendingBash, Asked));
    }

    [Fact]
    public void Another_tool_or_an_earlier_identical_call_is_not_an_answer()
    {
        Assert.False(StartedCall.Find([Started(Asked + 10, "ls")], PendingBash, Asked));
        Assert.False(StartedCall.Find([Started(Asked - 60_000)], PendingBash, Asked));
        Assert.False(StartedCall.Find(["{\"type\":\"call-started\",", """{"type":"call-started"}"""], PendingBash, Asked));
    }

    [Fact]
    public void An_unnamed_request_is_answered_only_by_a_call_after_it()
    {
        var any = Json("""{"name":"*","input":null}""");
        Assert.False(StartedCall.Find([Started(Asked - 47)], any, Asked));
        Assert.True(StartedCall.Find([Started(Asked + 47)], any, Asked));
    }

    [Fact]
    public void A_busy_session_is_not_waiting_whatever_the_hook_said()
    {
        Assert.Equal(Verdict.Working, Judge(Asking(), Live("busy")));
        Assert.Equal(Verdict.Working, Judge(Asking(subagent: true), Live("busy")));
        // Po błędzie API Claude ruszył dalej sam: UserPromptSubmit nie przyszło.
        var apiError = Asking() with { PendingTool = null };
        Assert.Equal(Verdict.Working, Judge(apiError, Live("busy")));
        Assert.Equal(Verdict.Keep, Judge(apiError, Live("idle"), after: 60_000));
    }

    [Fact]
    public void A_listing_started_before_the_request_proves_nothing()
    {
        Assert.Equal(Verdict.Keep, Judge(Asking(), Live("busy"), listedAfter: 100, after: 5000));
    }

    [Fact]
    public void A_real_request_is_red_at_once_when_confirmed_and_soon_without_any_listing()
    {
        Assert.Equal(Verdict.Keep, Judge(Asking(), Live("waiting"), listedAfter: 600, after: 800));
        Assert.Equal(Verdict.Unconfirmed, Judge(Asking(), after: 800));
        Assert.Equal(Verdict.Keep, Judge(Asking(), after: SessionVerdict.SettleMs));
        Assert.Equal(Verdict.Unconfirmed, Judge(Asking(subagent: true), after: SessionVerdict.SettleMs));
        Assert.Equal(Verdict.Keep, Judge(Asking(subagent: true), after: SessionVerdict.SubagentSettleMs));
    }

    [Fact]
    public void A_working_session_that_waits_or_went_quiet_is_corrected()
    {
        var working = new SessionState { State = SessionStates.Working, Since = Asked, TurnStartedAt = Asked, Pid = 111, UpdatedAt = Asked };

        Assert.Equal(Verdict.Waiting, Judge(working, Live("waiting", waitingFor: "Czeka na Twoją zgodę")));
        Assert.Equal(Verdict.Keep, Judge(working, Live("waiting", waitingFor: AgentsTracker.DialogOpen)));
        Assert.Equal(Verdict.Keep, Judge(working, Live("idle", since: Asked + 2000), after: 3000));
        Assert.Equal(Verdict.Idle, Judge(working, Live("idle", since: Asked + 2000), after: 2000 + SessionVerdict.IdleConfirmMs));
        Assert.Equal(Verdict.Keep, Judge(working with { Background = 1 }, Live("idle", since: Asked), after: 60_000));
    }

    [Fact]
    public void The_hook_marks_requests_of_subagents()
    {
        var request = """{"hook_event_name":"PermissionRequest","tool_name":"Bash","tool_input":{"command":"x"}""";
        Assert.Null(HookEngine.Transition("PermissionRequest", Json(request + "}"), null, 1)!.Subagent);
        Assert.True(HookEngine.Transition("PermissionRequest", Json(request + ""","agent_id":"a1"}"""), null, 1)!.Subagent);
    }

    [Fact]
    public void An_auto_approved_command_never_turns_red_or_raises_an_alert()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        var transcript = Path.Combine(dir.Path, "s1.jsonl");
        File.WriteAllText(transcript, "");
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.State)!, Asking(transcript: transcript), StateJson.Default.SessionState);
        var aggregator = new SessionAggregator(paths, new FakeProcessProbe().Alive(111));
        var alerts = new AlertPlanner();
        alerts.Next([], Asked);

        // Transkrypt bywa dopisany chwilę po hooku.
        var first = aggregator.GetSessions(Asked + 150);
        Assert.True(aggregator.NeedsConfirmation);
        File.WriteAllText(transcript, Started(Asked - 47) + "\n");
        var later = aggregator.GetSessions(Asked + 120_000);

        Assert.Equal(SessionKinds.Working, Assert.Single(first).Kind);
        Assert.Equal(SessionKinds.Working, Assert.Single(later).Kind);
        Assert.Equal(Asked - 60_000, later[0].Since);
        Assert.False(aggregator.NeedsConfirmation);
        Assert.Empty(alerts.Next(first, Asked + 150).Raised);
        Assert.Empty(alerts.Next(later, Asked + 120_000).Raised);
    }

    [Fact]
    public void A_listing_of_another_process_with_the_same_session_is_ignored()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.State)!, Asking(), StateJson.Default.SessionState);
        var agents = new AgentsSnapshot(true, Asked + 2000, [Live("busy") with { Pid = 999 }]);

        var session = Assert.Single(new SessionAggregator(paths, new FakeProcessProbe().Alive(111)).GetSessions(Asked + 3000, agents));

        Assert.Equal(SessionKinds.Waiting, session.Kind);
    }

    [Fact]
    public void A_chat_gone_from_orca_or_left_by_a_dead_orca_is_lost()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        var state = Asking() with { OrcaSessionId = "chat" };
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.State)!, state, StateJson.Default.SessionState);
        IReadOnlySet<string> missing = new HashSet<string> { "chat" };
        string Kind(string? parent, IReadOnlySet<string>? gone) =>
            Assert.Single(new SessionAggregator(paths, new FakeProcessProbe().Alive(111).Parent(111, parent)).GetSessions(Asked + 5000, orcaMissing: gone)).Kind;

        Assert.Equal(SessionKinds.Lost, Kind("Orca", missing));
        Assert.Equal(SessionKinds.Lost, Kind(null, null));
        Assert.Equal(SessionKinds.Waiting, Kind("Orca", null));
        // Terminal w VS Code otwartym z czatu dziedziczy zmienne Orca, ale czatem nie jest.
        Assert.Equal(SessionKinds.Waiting, Kind("pwsh", missing));
    }

    [Fact]
    public void A_hidden_session_comes_back_with_its_next_event()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.State)!, Asking(), StateJson.Default.SessionState);
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.Seen)!, new SeenMarker { SeenAt = Asked + 10, DismissedAt = Asked + 10 }, StateJson.Default.SeenMarker);
        var aggregator = new SessionAggregator(paths, new FakeProcessProbe().Alive(111));
        // Lista agentów dalej ją zna — nie może jej przywrócić.
        var agents = new AgentsSnapshot(true, Asked + 2000, [Live("busy", since: Asked + 1000)]);

        Assert.Empty(aggregator.GetSessions(Asked + 3000, agents));

        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.State)!, Asking() with { UpdatedAt = Asked + 4000 }, StateJson.Default.SessionState);
        Assert.Single(aggregator.GetSessions(Asked + 5000));
    }

    [Fact]
    public void The_system_probe_knows_a_live_parent()
    {
        Assert.NotNull(new SystemProcessProbe().GetParent(Environment.ProcessId)?.Name);
        Assert.Null(new SystemProcessProbe().GetParent(int.MaxValue - 3));
    }
}
