using System.Text.Json;
using ClaudeWidget.Core;
using ClaudeWidget.Core.Hook;
using ClaudeWidget.Core.Sessions;
using ClaudeWidget.Tests.Sessions;

namespace ClaudeWidget.Tests.Hook;

public sealed class AskHookTests
{
    private const string Input = """
        {"hook_event_name":"PermissionRequest","session_id":"s1","tool_name":"AskUserQuestion","tool_input":{"questions":[
        {"question":"Jaki kolor?","header":"Kolor","options":[{"label":"Czerwony","description":"Ciepły"},{"label":"Zielony"}],"multiSelect":false},
        {"question":"Które owoce?","header":"Owoce","options":[{"label":"Jabłko","description":""},{"label":"Śliwka","description":""}],"multiSelect":true}],"metadata":{"x":1}}}
        """;

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static PendingQuestion? Asked(WidgetPaths paths) =>
        JsonStore.Read(paths.SessionFile("s1", SessionFileKind.Question)!, QuestionJson.Default.PendingQuestion);

    private static void Answer(WidgetPaths paths, string id) =>
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.Answer)!, new QuestionAnswer { Id = id, Answers = new() { ["Jaki kolor?"] = "Zielony", ["Które owoce?"] = "Jabłko, \"moje\"" } }, QuestionJson.Default.QuestionAnswer);

    [Fact]
    public void An_answer_from_the_widget_goes_back_with_the_whole_original_input()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        PendingQuestion? shown = null;

        var output = AskHook.Run(paths, Json(Input), 42, 1000, () =>
        {
            shown ??= Asked(paths);
            Answer(paths, shown!.Id);
            return true;
        });

        Assert.Equal([("Jaki kolor?", false, 2), ("Które owoce?", true, 2)], shown!.Questions.Select(q => (q.Text, q.MultiSelect, q.Options.Count)));
        Assert.Equal(new QuestionOption("Czerwony", "Ciepły"), shown.Questions[0].Options[0]);
        var decision = JsonDocument.Parse(output!).RootElement.GetProperty("hookSpecificOutput");
        Assert.Equal("PermissionRequest", decision.GetProperty("hookEventName").GetString());
        Assert.Equal("allow", decision.GetProperty("decision").GetProperty("behavior").GetString());
        var updated = decision.GetProperty("decision").GetProperty("updatedInput");
        Assert.Equal("Zielony", updated.GetProperty("answers").GetProperty("Jaki kolor?").GetString());
        Assert.Equal("Jabłko, \"moje\"", updated.GetProperty("answers").GetProperty("Które owoce?").GetString());
        Assert.Equal(2, updated.GetProperty("questions").GetArrayLength());
        Assert.Equal(1, updated.GetProperty("metadata").GetProperty("x").GetInt32());
        Assert.False(File.Exists(paths.SessionFile("s1", SessionFileKind.Question)));
        Assert.False(File.Exists(paths.SessionFile("s1", SessionFileKind.Answer)));
    }

    [Theory]
    [InlineData("""{"hook_event_name":"PostToolUse","session_id":"s1","tool_name":"AskUserQuestion"}""", true)]
    [InlineData("""{"hook_event_name":"PostToolBatch","session_id":"s1"}""", true)]
    [InlineData("""{"hook_event_name":"UserPromptSubmit","session_id":"s1"}""", true)]
    [InlineData("""{"hook_event_name":"SessionEnd","session_id":"s1"}""", true)]
    [InlineData("""{"hook_event_name":"PostToolUse","session_id":"s1","tool_name":"Bash"}""", false)]
    [InlineData("""{"hook_event_name":"PostToolBatch","session_id":"s1","agent_id":"a1"}""", false)]
    [InlineData("""{"hook_event_name":"Notification","session_id":"s1","notification_type":"permission_prompt"}""", false)]
    public void The_hook_stops_waiting_once_the_session_moved_on(string nextEvent, bool stops)
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        var rounds = 0;

        var output = AskHook.Run(paths, Json(Input), 42, 1000, () =>
        {
            if (rounds == 0) HookEngine.Handle(paths, Json(nextEvent), pid: 7, nowMs: 2000);
            return ++rounds < 5;
        });

        Assert.Null(output);
        Assert.Equal(stops ? 1 : 5, rounds);
        Assert.False(File.Exists(paths.SessionFile("s1", SessionFileKind.Question)));
    }

    [Fact]
    public void An_answer_to_an_earlier_question_is_ignored_and_a_newer_question_replaces_this_one()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        var rounds = 0;
        Assert.Null(AskHook.Run(paths, Json(Input), 42, 1000, () => { Answer(paths, "stare"); return ++rounds < 3; }));
        Assert.Equal(3, rounds);

        Assert.Null(AskHook.Run(paths, Json(Input), 42, 1000, () =>
        {
            JsonStore.Write(paths.SessionFile("s1", SessionFileKind.Question)!, Asked(paths)! with { Id = "nowsze" }, QuestionJson.Default.PendingQuestion);
            return true;
        }));
        Assert.Equal("nowsze", Asked(paths)!.Id);
    }

    [Theory]
    [InlineData("""{"questions":[]}""")]
    [InlineData("""{"questions":[{"question":"A?","options":[{"description":"bez nazwy"}]}]}""")]
    [InlineData("""{"questions":[{"question":"A?","options":[]},{"question":"A?","options":[]}]}""")]
    [InlineData("""{"questions":"A?"}""")]
    [InlineData("[]")]
    public void Questions_the_widget_cannot_show_are_left_to_claude_code(string toolInput) => Assert.Null(AskHook.Parse(Json(toolInput)));

    [Fact]
    public void A_question_is_answerable_only_while_its_hook_waits()
    {
        using var dir = new TempDir();
        var paths = new WidgetPaths(dir.Path);
        HookEngine.Handle(paths, Json(Input), pid: 7, nowMs: 1100);
        JsonStore.Write(paths.SessionFile("s1", SessionFileKind.Question)!, new PendingQuestion { Id = "q", Questions = AskHook.Parse(Json(Input).GetProperty("tool_input"))!, AskedAt = 1000, HookPid = 42 }, QuestionJson.Default.PendingQuestion);
        SessionInfo Session(FakeProcessProbe probe) => Assert.Single(new SessionAggregator(paths, probe.Alive(7)).GetSessions(9000));

        var waiting = Session(new FakeProcessProbe().Alive(42, "ClaudeWidgetHook", 900));
        Assert.Equal("q", waiting.Question!.Id);
        Assert.Contains("2 pytania", SessionFormatting.GetSessionMeta(waiting, 9000));
        Assert.Null(Session(new FakeProcessProbe()).Question);
        Assert.Null(Session(new FakeProcessProbe().Alive(42, "notepad", 900)).Question);
        Assert.Null(Session(new FakeProcessProbe().Alive(42, "ClaudeWidgetHook", 5000)).Question);
    }
}
