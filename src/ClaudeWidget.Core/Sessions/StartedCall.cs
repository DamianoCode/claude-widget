using System.Text.Json;
using ClaudeWidget.Core.Hook;

namespace ClaudeWidget.Core.Sessions;

/// <summary>
/// Czy narzędzie, o które była prośba o zgodę, już ruszyło. Hook PermissionRequest działa równolegle
/// z hostem sesji (np. czatem Orca), a host potrafi zgodzić się sam w ułamku sekundy — żadne zdarzenie
/// hooka o tym nie mówi, następne przychodzi dopiero po końcu narzędzia. W chwili startu Claude Code
/// dopisuje jednak do transkryptu wpis <c>call-started</c> z nazwą i argumentami narzędzia.
/// Transkrypt to format wewnętrzny Claude Code: bez tego wpisu (starsza wersja, podagent) rozstrzyga
/// lista agentów (<see cref="SessionVerdict"/>).
/// </summary>
public sealed class StartedCall
{
    /// <summary>
    /// Host zgadza się czasem szybciej, niż hook zdąży zapisać prośbę — wpis o starcie bywa wtedy
    /// wcześniejszy od niej o kilkadziesiąt milisekund.
    /// </summary>
    private const long ToleranceMs = 3000;

    private static readonly string Marker = "\"type\":\"call-started\"";

    private readonly Dictionary<string, (long Length, DateTime WrittenUtc, long Since, bool Started)> _cache = [];

    /// <summary>Plik czyta się tylko po zmianie, a raz znaleziony start prośby z <paramref name="since"/> się pamięta.</summary>
    public bool Check(string transcriptPath, JsonElement pendingTool, long since)
    {
        if (!transcriptPath.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var file = new FileInfo(transcriptPath);
            if (!file.Exists) return false;
            if (_cache.TryGetValue(transcriptPath, out var cached) && cached.Since == since
                && (cached.Started || (cached.Length == file.Length && cached.WrittenUtc == file.LastWriteTimeUtc)))
            {
                return cached.Started;
            }
            var started = Find(InterruptedTurn.ReadTail(file), pendingTool, since);
            _cache[transcriptPath] = (file.Length, file.LastWriteTimeUtc, since, started);
            return started;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Zapomina transkrypty sesji, których już nie ma na liście.</summary>
    public void Retain(IReadOnlySet<string> transcriptPaths)
    {
        foreach (var path in _cache.Keys.Where(path => !transcriptPaths.Contains(path)).ToList()) _cache.Remove(path);
    }

    public static bool Find(IReadOnlyList<string> lines, JsonElement pendingTool, long since)
    {
        // Prośba bez nazwy narzędzia (z powiadomienia) pasuje do każdego, więc liczy się tylko start po niej.
        var named = pendingTool.ValueKind == JsonValueKind.Object
            && pendingTool.TryGetProperty("name", out var pendingName) && pendingName.ValueKind == JsonValueKind.String
            && pendingName.GetString() != "*";
        var earliest = named ? since - ToleranceMs : since;
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (!lines[i].Contains(Marker, StringComparison.Ordinal)) continue;
            try
            {
                using var document = JsonDocument.Parse(lines[i]);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "call-started")
                {
                    continue;
                }
                if (InterruptedTurn.Timestamp(root) is not long at || at < earliest) continue;
                var name = root.TryGetProperty("name", out var nameValue) && nameValue.ValueKind == JsonValueKind.String ? nameValue.GetString() : null;
                JsonElement? input = root.TryGetProperty("input", out var inputValue) ? inputValue : null;
                if (HookEngine.IsPendingTool(pendingTool, name, input)) return true;
            }
            catch (JsonException)
            {
                // Urwana linia albo coś nowego w formacie.
            }
        }
        return false;
    }
}
