namespace ClaudeWidget.Core.Sessions;

/// <summary>Jedna sesja widoczna w widżecie — z hooka/statusline albo z listy agentów.</summary>
public sealed record SessionInfo
{
    public required string Id { get; init; }

    public required string Kind { get; init; }

    public long Since { get; init; }

    public string Detail { get; init; } = "";

    /// <summary>Pierwsze zdanie ostatniej odpowiedzi — podgląd nowego wyniku.</summary>
    public string Summary { get; init; } = "";

    public int Background { get; init; }

    /// <summary>PID procesu Claude Code; 0, gdy sesja pochodzi wyłącznie z listy agentów w tle.</summary>
    public int Pid { get; init; }

    public required string Project { get; init; }

    /// <summary>Katalog roboczy sesji; pusty, gdy nieznany. Po nim szuka się okna IDE z tym workspace.</summary>
    public string Cwd { get; init; } = "";

    public required string Name { get; init; }

    public double? ContextPct { get; init; }

    public double? ContextTokens { get; init; }

    public double? ContextSize { get; init; }

    /// <summary>
    /// Kontekst z transkryptu przy nieznanym oknie modelu — procent jest szacunkiem (okno 200 tys.
    /// albo 1 mln). Ze statusline albo z podpatrzonym oknem: false.
    /// </summary>
    public bool ContextEstimated { get; init; }

    /// <summary>Sesja w tle (`/bg`, `claude --bg`) — nie ma okna, otwiera się przez `claude attach`.</summary>
    public bool IsBackground { get; init; }

    /// <summary>Krótkie id do `claude attach <id>`; puste dla sesji, które nie są w tle.</summary>
    public string ShortId { get; init; } = "";

    /// <summary>Miejsce sesji w Orca (terminal albo czat); null, gdy sesji nie uruchomiła Orca.</summary>
    public Ide.OrcaPlace? Orca { get; init; }

    /// <summary>
    /// Czat uruchomiony wprost przez Orca, więc można do niego napisać. Sam identyfikator w
    /// <see cref="Orca"/> nie wystarcza: dziedziczy go też np. terminal w VS Code otwartym z czatu,
    /// a wiadomość trafiłaby wtedy do cudzej rozmowy.
    /// </summary>
    public bool IsOrcaChat { get; init; }

    /// <summary>Pytania, na które da się teraz odpowiedzieć z widżetu; null, gdy żadnych.</summary>
    public Hook.PendingQuestion? Question { get; init; }

    /// <summary>Odpowiedź wysłana z widżetu, którą sesja się zajmuje (<see cref="SentReply"/>).</summary>
    public string? Sent { get; init; }

    /// <summary>Wysłana odpowiedź czeka jeszcze na koniec bieżącej tury.</summary>
    public bool SentQueued { get; init; }
}
