namespace ClaudeWidget.Core;

public enum SessionFileKind { State, Usage, Seen, Question, Answer }

/// <summary>
/// Gdzie leży stan widżetu. Te same ścieżki co w wersji z Node i PowerShellem, więc znaczniki
/// przejrzenia, pozycja okna i stan otwartych sesji przechodzą przez aktualizację.
/// Każda sesja ma osobny plik na piszącego (hook: state, statusline: usage, widżet: seen),
/// więc nikt nikomu nie nadpisuje pól. Wyjątkiem jest limits.json (statusline i widżet) — patrz AccountLimits; limits-server.json pisze sam widżet.
/// </summary>
public sealed class WidgetPaths
{
    public const string StateDirVariable = "CLAUDE_WIDGET_STATE_DIR";

    public WidgetPaths(string stateDir)
    {
        // Bez końcowego ukośnika: katalog nadrzędny (widżetu) musi wyjść ten sam, który liczy
        // rozszerzenie VS Code, a nazwa muteksu — ta sama dla każdej pisowni ścieżki.
        StateDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stateDir));
    }

    /// <summary>Katalog stanu z CLAUDE_WIDGET_STATE_DIR, a domyślnie ~/.claude/widget/state.</summary>
    public static WidgetPaths FromEnvironment()
    {
        var custom = Environment.GetEnvironmentVariable(StateDirVariable);
        return new WidgetPaths(string.IsNullOrWhiteSpace(custom)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "widget", "state")
            : custom);
    }

    public string StateDir { get; }

    public string WidgetDir => Path.GetDirectoryName(StateDir) ?? StateDir;

    public string LimitsFile => Path.Combine(StateDir, "limits.json");

    /// <summary>Pełny odczyt limitów z serwera (patrz <see cref="ServerLimits"/>); pisze go tylko widżet.</summary>
    public string ServerLimitsFile => Path.Combine(StateDir, "limits-server.json");

    /// <summary>Okno kontekstu według modelu, podpatrzone ze statusline (patrz <see cref="Sessions.ContextWindowMap"/>).</summary>
    public string ContextWindowsFile => Path.Combine(StateDir, "context-windows.json");

    public string ConfigFile => Path.Combine(WidgetDir, "widget-config.json");

    public string LogFile => Path.Combine(WidgetDir, "widget.log");

    /// <summary>
    /// Plik sesji danego rodzaju. Id sesji staje się nazwą pliku, więc zostają w nim tylko litery
    /// i cyfry ASCII, '_' i '-'; id bez żadnego z nich daje null.
    /// </summary>
    public string? SessionFile(string? sessionId, SessionFileKind kind)
    {
        var safe = new string((sessionId ?? string.Empty).Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-').ToArray());
        if (safe.Length == 0) return null;
        var suffix = kind switch
        {
            SessionFileKind.State => "state",
            SessionFileKind.Usage => "usage",
            SessionFileKind.Question => "question",
            SessionFileKind.Answer => "answer",
            _ => "seen",
        };
        return Path.Combine(StateDir, $"{safe}.{suffix}.json");
    }
}
