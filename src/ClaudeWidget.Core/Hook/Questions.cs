using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ClaudeWidget.Core.Hook;

public sealed record QuestionOption(string Label, string Description);

/// <summary>Jedno pytanie z AskUserQuestion: jeden wybór albo kilka.</summary>
public sealed record Question(string Text, bool MultiSelect, IReadOnlyList<QuestionOption> Options);

/// <summary>
/// <c>&lt;sesja&gt;.question.json</c> — pytania, na które czeka Claude. Pisze go hook <c>ask</c> i dopóki
/// jego proces (<see cref="HookPid"/>) działa, można odpowiedzieć z widżetu.
/// </summary>
public sealed record PendingQuestion
{
    public required string Id { get; init; }

    public required IReadOnlyList<Question> Questions { get; init; }

    public long AskedAt { get; init; }

    public int HookPid { get; init; }
}

/// <summary><c>&lt;sesja&gt;.answer.json</c> — odpowiedzi z widżetu, według treści pytania.</summary>
public sealed record QuestionAnswer
{
    public required string Id { get; init; }

    public required Dictionary<string, string> Answers { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PendingQuestion))]
[JsonSerializable(typeof(QuestionAnswer))]
public sealed partial class QuestionJson : JsonSerializerContext;

/// <summary>
/// Hook <c>ask</c>: wystawia pytania Claude widżetowi i czeka na odpowiedź. Claude Code pokazuje je
/// równocześnie u siebie (Orca, terminal) i liczy się ta odpowiedź, która przyjdzie pierwsza. Gdy
/// odpowiesz tam, nikt tego procesu nie zamyka, więc kończy się sam: gdy pytanie zniknie (sprząta je
/// <see cref="HookEngine"/> po następnym zdarzeniu sesji) albo zamknie się Claude Code.
/// </summary>
public static class AskHook
{
    public const string ToolName = "AskUserQuestion";

    /// <param name="wait">Przerwa między sprawdzeniami; false — koniec czekania (Claude Code już nie działa).</param>
    /// <returns>Decyzja dla Claude Code z odpowiedziami albo null, gdy odpowiedziano gdzie indziej.</returns>
    public static byte[]? Run(WidgetPaths paths, JsonElement input, int hookPid, long nowMs, Func<bool> wait)
    {
        var sessionId = Text(input, "session_id");
        var questionPath = paths.SessionFile(sessionId, SessionFileKind.Question);
        var answerPath = paths.SessionFile(sessionId, SessionFileKind.Answer);
        if (questionPath is null || answerPath is null || Text(input, "tool_name") != ToolName) return null;
        if (!input.TryGetProperty("tool_input", out var toolInput) || Parse(toolInput) is not { } questions) return null;

        var id = $"{hookPid}-{nowMs}";
        JsonStore.Remove(answerPath);
        JsonStore.Write(questionPath, new PendingQuestion { Id = id, Questions = questions, AskedAt = nowMs, HookPid = hookPid }, QuestionJson.Default.PendingQuestion);
        while (wait())
        {
            if (JsonStore.Read(answerPath, QuestionJson.Default.QuestionAnswer) is { } answer && answer.Id == id)
            {
                JsonStore.Remove(questionPath);
                JsonStore.Remove(answerPath);
                return Decision(toolInput, answer.Answers);
            }
            if (!File.Exists(questionPath)) return null;
            // Plik chwilowo zajęty niczego nie znaczy; inny identyfikator — sesja zadała już następne pytanie.
            if (JsonStore.Read(questionPath, QuestionJson.Default.PendingQuestion) is { } current && current.Id != id) return null;
        }
        JsonStore.Remove(questionPath);
        return null;
    }

    /// <summary>Pytania z argumentów narzędzia albo null, gdy czegoś brakuje — wtedy odpowiada się tylko w Claude Code.</summary>
    public static IReadOnlyList<Question>? Parse(JsonElement toolInput)
    {
        if (toolInput.ValueKind != JsonValueKind.Object || !toolInput.TryGetProperty("questions", out var list) || list.ValueKind != JsonValueKind.Array) return null;
        var questions = new List<Question>();
        foreach (var item in list.EnumerateArray())
        {
            if (Text(item, "question") is not { Length: > 0 } text) return null;
            if (!item.TryGetProperty("options", out var rawOptions) || rawOptions.ValueKind != JsonValueKind.Array) return null;
            var options = new List<QuestionOption>();
            foreach (var option in rawOptions.EnumerateArray())
            {
                if (Text(option, "label") is not { Length: > 0 } label) return null;
                options.Add(new QuestionOption(label, Text(option, "description") ?? ""));
            }
            questions.Add(new Question(text, item.TryGetProperty("multiSelect", out var many) && many.ValueKind == JsonValueKind.True, options));
        }
        // Odpowiedzi łączy z pytaniami ich treść, więc dwa jednakowe pytania są nie do rozróżnienia.
        return questions.Count > 0 && questions.Select(question => question.Text).Distinct().Count() == questions.Count ? questions : null;
    }

    // Argumenty wracają w całości, z dopisanymi odpowiedziami — tego wymaga Claude Code.
    private static byte[] Decision(JsonElement toolInput, IReadOnlyDictionary<string, string> answers)
    {
        var updated = JsonNode.Parse(toolInput.GetRawText())!.AsObject();
        var given = new JsonObject();
        foreach (var (question, answer) in answers) given[question] = answer;
        updated["answers"] = given;
        var output = new JsonObject
        {
            ["hookSpecificOutput"] = new JsonObject
            {
                ["hookEventName"] = "PermissionRequest",
                ["decision"] = new JsonObject { ["behavior"] = "allow", ["updatedInput"] = updated },
            },
        };
        return System.Text.Encoding.UTF8.GetBytes(output.ToJsonString());
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
