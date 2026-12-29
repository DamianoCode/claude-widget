using System.Text.RegularExpressions;
using ClaudeWidget.Core.Agents;

namespace ClaudeWidget.Core.Sessions;

/// <summary>
/// Czyta pliki stanu z katalogu widżetu, sprząta po sesjach, które zamknęły się bez SessionEnd,
/// i dokłada sesje z listy agentów. Port <c>Get-Sessions</c>/<c>Merge-AgentSessions</c>/
/// <c>Remove-ClosedSession</c>/<c>Remove-OrphanFiles</c> z widget.ps1.
/// </summary>
public sealed partial class SessionAggregator(WidgetPaths paths, IProcessProbe probe)
{
    private readonly InterruptedTurn _interrupted = new();
    private readonly StartedCall _started = new();
    private readonly TranscriptContext _context = new();

    // Na czas jednego GetSessions: okna modeli ze statusline i transkrypty, z których czytano kontekst.
    private ContextWindowMap? _windows;
    private readonly HashSet<string> _contextTranscripts = new(StringComparer.Ordinal);

    /// <summary>Katalog konfiguracji Claude Code — stąd ścieżki transkryptów sesji z listy agentów.</summary>
    public string ClaudeConfigDir { get; init; } = Limits.OAuthUsage.ConfigDir(
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    // Sesja bez PID (sprzed wersji hooka z PID) i bez zdarzeń od 12 h najpewniej już nie istnieje.
    private const long StaleMs = 12 * 3_600_000L;
    private const long AgentsStaleMs = 60_000L;

    /// <summary>PID sesji, której pliki właśnie usunięto — wywołujący może zapomnieć cache okna hosta.</summary>
    public event Action<int>? SessionClosed;

    /// <summary>
    /// Czy po ostatnim <see cref="GetSessions"/> jakaś prośba o zgodę czeka na potwierdzenie z listy
    /// agentów — wtedy warto odczytać ją od razu, a nie w zwykłym rytmie.
    /// </summary>
    public bool NeedsConfirmation { get; private set; }

    /// <summary>
    /// Sesje gotowe do pokazania: pilniejsze pierwsze, przy remisie ta, która zmieniła stan
    /// najpóźniej. Przy okazji usuwa pliki sesji, których proces już nie żyje.
    /// <paramref name="orcaLabels"/> — nazwy z Orca według identyfikatora agenta: sesja z Orca
    /// nazywa się w widżecie tak jak w Orca. <paramref name="orcaMissing"/> — czaty, których Orca już nie ma
    /// (<see cref="Ide.OrcaPresence"/>).
    /// </summary>
    public IReadOnlyList<SessionInfo> GetSessions(
        long nowMs,
        AgentsSnapshot? agents = null,
        IReadOnlyDictionary<string, Ide.OrcaLabel>? orcaLabels = null,
        IReadOnlySet<string>? orcaMissing = null)
    {
        NeedsConfirmation = false;
        var sessions = new List<SessionInfo>();
        if (!Directory.Exists(paths.StateDir)) return sessions;
        var transcripts = new HashSet<string>(StringComparer.Ordinal);
        var dismissed = new HashSet<string>(StringComparer.Ordinal);
        var live = new Dictionary<string, AgentSession>(StringComparer.Ordinal);
        if (IsUsable(agents, nowMs))
        {
            foreach (var entry in agents.Sessions.Where(entry => entry.Kind == "interactive")) live[entry.SessionId] = entry;
        }
        _contextTranscripts.Clear();
        _windows = JsonStore.Read(paths.ContextWindowsFile, ContextWindowJson.Default.ContextWindowMap);

        foreach (var file in Directory.EnumerateFiles(paths.StateDir, "*.state.json"))
        {
            var id = Path.GetFileName(file)[..^".state.json".Length];
            var state = JsonStore.Read(file, StateJson.Default.SessionState);
            if (state is null || !SessionStates.IsKnown(state.State)) continue;

            if (state.Pid is int pid)
            {
                if (!IsSessionProcessAlive(pid, state.UpdatedAt))
                {
                    RemoveClosedSession(id, state);
                    continue;
                }
            }
            else if (nowMs - state.UpdatedAt > StaleMs)
            {
                RemoveClosedSession(id, state);
                continue;
            }

            var usage = JsonStore.Read(paths.SessionFile(id, SessionFileKind.Usage)!, StateJson.Default.SessionUsage);
            var seen = JsonStore.Read(paths.SessionFile(id, SessionFileKind.Seen)!, StateJson.Default.SeenMarker);
            if (seen?.DismissedAt >= state.UpdatedAt)
            {
                dismissed.Add(id);
                continue;
            }
            var seenAt = seen?.SeenAt ?? 0;
            var since = state.Since;
            var kind = state.State == SessionStates.Done
                ? state.Fresh == true && seenAt < since ? SessionKinds.New : SessionKinds.Idle
                : state.State;
            var detail = state.Detail ?? "";
            // Tura przerwana Esc — w trakcie pracy albo odmową w oknie zgody: sesja stoi, a nowego
            // wyniku nie ma, bo przerwałeś ją sam. Czerwone z błędu API (bez narzędzia) zostaje.
            var working = state.State == SessionStates.Working && state.Background is null or 0;
            var askingPermission = state.State == SessionStates.Waiting && state.PendingTool.HasValue;
            var interrupted = false;
            if ((working || askingPermission) && state.TranscriptPath is { } transcript)
            {
                transcripts.Add(transcript);
                var turnStart = working ? state.TurnStartedAt ?? since : since;
                if (_interrupted.Check(transcript, turnStart) is long interruptedAt)
                {
                    kind = SessionKinds.Idle;
                    since = interruptedAt;
                    detail = "";
                    interrupted = true;
                }
            }
            if (!interrupted)
            {
                var entry = live.GetValueOrDefault(id);
                if (entry?.Pid != state.Pid) entry = null;
                var callStarted = askingPermission && state.TranscriptPath is { } path && _started.Check(path, state.PendingTool!.Value, since);
                switch (SessionVerdict.Judge(state, entry, agents?.UpdatedAt ?? 0, callStarted, nowMs))
                {
                    case Verdict.Unconfirmed:
                        NeedsConfirmation = true;
                        goto case Verdict.Working;
                    case Verdict.Working:
                        kind = SessionKinds.Working;
                        since = state.TurnStartedAt ?? since;
                        detail = "";
                        break;
                    case Verdict.Waiting:
                        kind = SessionKinds.Waiting;
                        since = entry!.StatusSince;
                        detail = entry.WaitingFor;
                        break;
                    case Verdict.Idle:
                        kind = SessionKinds.Idle;
                        since = entry!.StatusSince;
                        detail = "";
                        break;
                }
            }
            var parent = ChatParent(state);
            var isOrcaChat = parent?.Name?.Equals("Orca", StringComparison.OrdinalIgnoreCase) == true;
            // Proces czatu bez okna: nie ma już Orca, która go prowadziła, albo ona nie ma już tego czatu.
            if (parent is { Name: null } || (isOrcaChat && orcaMissing?.Contains(state.OrcaSessionId!) == true)) kind = SessionKinds.Lost;
            var project = ProjectOf(usage?.Project, state.Cwd);
            var name = !string.IsNullOrEmpty(usage?.Name) ? usage.Name : project;
            if (state.OrcaSessionId is { } orcaId && orcaLabels?.GetValueOrDefault(orcaId) is { } label)
            {
                name = label.Title;
                if (label.Workspace.Length > 0) project = label.Workspace;
            }

            var context = ContextOf(usage, state.TranscriptPath);
            sessions.Add(new SessionInfo
            {
                Id = id,
                Kind = kind,
                Since = since,
                Detail = detail,
                Summary = state.Summary ?? "",
                Background = state.Background ?? 0,
                Pid = state.Pid ?? 0,
                Project = project,
                Cwd = state.Cwd ?? "",
                Name = name,
                ContextPct = context.Pct,
                ContextTokens = context.Tokens,
                ContextSize = context.Size,
                ContextEstimated = context.Estimated,
                Orca = Ide.OrcaPlace.From(state.OrcaSessionId, state.OrcaTerminal),
                IsOrcaChat = isOrcaChat,
                Question = kind == SessionKinds.Waiting ? QuestionOf(id, state) : null,
            });
        }

        MergeAgentSessions(sessions, agents, dismissed, nowMs);
        _interrupted.Retain(transcripts);
        _started.Retain(transcripts);
        _context.Retain(_contextTranscripts);

        return Sort(sessions);
    }

    /// <summary>Pilniejsze pierwsze, przy remisie ta, która zmieniła stan najpóźniej.</summary>
    public static IReadOnlyList<SessionInfo> Sort(IEnumerable<SessionInfo> sessions) => sessions
        .OrderByDescending(session => SessionKindCatalog.Kinds[session.Kind].Rank)
        .ThenByDescending(session => session.Since)
        .ToList();

    /// <summary>
    /// Dokłada sesje z listy `claude agents --json`: sesje w tle, których hooki widżet pomija,
    /// i sesje w terminalu, które nie wysłały jeszcze żadnego zdarzenia. Nieaktualna lista
    /// (np. brak claude w PATH) jest pomijana — widżet działa wtedy na samych hookach.
    /// </summary>
    private void MergeAgentSessions(List<SessionInfo> sessions, AgentsSnapshot? agents, IReadOnlySet<string> dismissed, long nowMs)
    {
        if (!IsUsable(agents, nowMs)) return;

        var known = new Dictionary<string, SessionInfo>();
        foreach (var session in sessions) known[session.Id] = session;

        foreach (var entry in agents.Sessions)
        {
            var id = entry.SessionId;
            if (string.IsNullOrEmpty(id)) continue;
            var project = ProjectOf(null, entry.Cwd);

            if (entry.Kind == "background")
            {
                // Po /bg rozmową zarządza proces nadzorczy, a hooki tej sesji są już pomijane,
                // więc jej dawny stan z hooka jest nieaktualny.
                if (known.TryGetValue(id, out var stale)) sessions.Remove(stale);
                var seen = JsonStore.Read(paths.SessionFile(id, SessionFileKind.Seen)!, StateJson.Default.SeenMarker);
                if (seen?.DismissedAt >= entry.Since) continue;
                var seenAt = seen?.SeenAt ?? 0;
                var kind = entry.State switch
                {
                    "blocked" => SessionKinds.Waiting,
                    "failed" => SessionKinds.Waiting,
                    "done" => entry.Fresh && seenAt < entry.Since ? SessionKinds.New : SessionKinds.Idle,
                    _ => SessionKinds.Working,
                };
                var detail = entry.State switch
                {
                    "blocked" => !string.IsNullOrEmpty(entry.WaitingFor) ? entry.WaitingFor : "Czeka na Twoją odpowiedź",
                    "failed" => "Zakończona błędem",
                    _ => "",
                };
                sessions.Add(new SessionInfo
                {
                    Id = id,
                    Kind = kind,
                    Since = entry.Since,
                    Detail = detail,
                    Summary = "",
                    Background = 0,
                    Pid = 0,
                    Project = project,
                    Cwd = entry.Cwd ?? "",
                    Name = !string.IsNullOrEmpty(entry.Name) ? entry.Name : entry.Id,
                    IsBackground = true,
                    ShortId = entry.Id,
                }.WithContext(ContextOf(null, TranscriptContext.GuessPath(ClaudeConfigDir, entry.Cwd, id))));
            }
            else if (!known.ContainsKey(id) && !dismissed.Contains(id) && entry.Pid is int entryPid && probe.Get(entryPid) is not null)
            {
                // Bez zdarzeń z hooka nie wiadomo, kiedy sesja się odezwała: ukryta wraca, gdy zmieni status.
                var seen = JsonStore.Read(paths.SessionFile(id, SessionFileKind.Seen)!, StateJson.Default.SeenMarker);
                if (seen?.DismissedAt >= entry.StatusSince) continue;
                // Sesja w terminalu bez zdarzeń z hooka, np. otwarta przed instalacją widżetu.
                var usage = JsonStore.Read(paths.SessionFile(id, SessionFileKind.Usage)!, StateJson.Default.SessionUsage);
                if (!string.IsNullOrEmpty(usage?.Project)) project = usage.Project;
                sessions.Add(new SessionInfo
                {
                    Id = id,
                    Kind = entry.Status switch
                    {
                        "busy" => SessionKinds.Working,
                        "waiting" when entry.WaitingFor != AgentsTracker.DialogOpen => SessionKinds.Waiting,
                        _ => SessionKinds.Idle,
                    },
                    Since = entry.Status == "waiting" ? entry.StatusSince : entry.StartedAt ?? nowMs,
                    Detail = entry.Status == "waiting" ? entry.WaitingFor : "",
                    Background = 0,
                    Pid = entryPid,
                    Project = project,
                    Cwd = entry.Cwd ?? "",
                    Name = !string.IsNullOrEmpty(usage?.Name) ? usage.Name : project,
                }.WithContext(ContextOf(usage, TranscriptContext.GuessPath(ClaudeConfigDir, entry.Cwd, id))));
            }
        }
    }

    /// <summary>
    /// Statusline odświeża się zaraz po każdej odpowiedzi; odpowiedź w transkrypcie późniejsza od jej
    /// odczytu o więcej niż tyle znaczy, że statusline tej sesji już nie działa (np. wznowiona w Orce).
    /// </summary>
    private const long StatusLineGraceMs = 30_000;

    /// <summary>
    /// Kontekst sesji: ze statusline, gdy go podała i nie ucichła (dokładny), a inaczej z transkryptu —
    /// tak widać go też w sesjach z Orki, IDE i w tle, gdzie statusline się nie uruchamia.
    /// </summary>
    private SessionContext ContextOf(SessionUsage? usage, string? transcriptPath)
    {
        TranscriptReading? read = null;
        if (!string.IsNullOrEmpty(transcriptPath))
        {
            _contextTranscripts.Add(transcriptPath);
            read = _context.Read(transcriptPath);
        }
        var transcriptNewer = read?.At is long at && usage is not null && at > usage.UpdatedAt + StatusLineGraceMs;
        if (usage?.ContextPct is double pct && !transcriptNewer)
        {
            return new SessionContext(pct, usage.ContextTokens, usage.ContextSize, false);
        }
        // Rozmowę streszczono po ostatniej odpowiedzi — nowego rozmiaru jeszcze nie znamy.
        if (read?.Tokens is not double tokens) return SessionContext.None;
        var (size, estimated) = ContextWindows.Resolve(read.Model, tokens, _windows);
        return new SessionContext(Math.Min(100, tokens * 100 / size), tokens, size, estimated);
    }

    /// <summary>Lista agentów udana i świeża — bez niej sesji w tle po prostu nie widać.</summary>
    public static bool IsUsable([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] AgentsSnapshot? agents, long nowMs) =>
        agents is { Ok: true } && nowMs - agents.UpdatedAt <= AgentsStaleMs;

    // Po zamknięciu sesji jej PID może dostać inny proces. Nazwa odsiewa inne programy, a czas
    // startu — inny proces claude albo node: ten, który ruszył po ostatnim zapisie hooka, nie jest
    // tą sesją.
    private bool IsSessionProcessAlive(int pid, long updatedAt)
    {
        var snapshot = probe.Get(pid);
        if (snapshot is null || !ClaudeOrNodeProcessName().IsMatch(snapshot.Name)) return false;
        return snapshot.StartTimeMs is not long startMs || startMs <= updatedAt;
    }

    // Odpowiedź odbiera czekający proces hooka — bez niego (np. zabity) nie miałaby dokąd trafić.
    private Hook.PendingQuestion? QuestionOf(string id, SessionState state)
    {
        if (JsonStore.Read(paths.SessionFile(id, SessionFileKind.Question)!, Hook.QuestionJson.Default.PendingQuestion) is not { } question) return null;
        // Pytanie i stan zapisują dwa hooki naraz, więc ich czasy nieco się różnią; starsze pytanie jest nieaktualne.
        if (question.AskedAt < state.Since - 5000) return null;
        return probe.Get(question.HookPid) is { } process && process.Name.StartsWith("ClaudeWidget", StringComparison.OrdinalIgnoreCase)
            && !(process.StartTimeMs > question.AskedAt) ? question : null;
    }

    // Rodzic procesu sesji, która może być czatem Orca; null, gdy na pewno nim nie jest albo nie wiadomo.
    private ParentSnapshot? ChatParent(SessionState state) =>
        state is { OrcaSessionId: not null, OrcaTerminal: null, Pid: int pid } ? probe.GetParent(pid) : null;

    /// <summary>
    /// PID procesu sesji, sprawdzony tuż przed użyciem (np. zakończeniem procesu), albo null, gdy sesja
    /// się zamknęła lub jej numer ma już inny proces.
    /// </summary>
    public int? VerifiedPid(string id)
    {
        if (paths.SessionFile(id, SessionFileKind.State) is not { } path) return null;
        var state = JsonStore.Read(path, StateJson.Default.SessionState);
        return state?.Pid is int pid && IsSessionProcessAlive(pid, state.UpdatedAt) ? pid : null;
    }

    /// <summary>
    /// Usuwa stan i dane statusline sesji zamkniętej bez SessionEnd (zamknięte okno, awaria).
    /// Znacznik przejrzenia zostaje, bo sesja mogła przejść do tła; stare znaczniki zbiera
    /// <see cref="CleanupOrphans"/>.
    /// </summary>
    private void RemoveClosedSession(string id, SessionState state)
    {
        // Wznowiona sesja (ten sam id, nowy proces) mogła właśnie zapisać swój stan — ten zostaje.
        var currentPath = paths.SessionFile(id, SessionFileKind.State)!;
        var current = JsonStore.Read(currentPath, StateJson.Default.SessionState);
        if (current is not null && current.Pid != state.Pid) return;

        JsonStore.Remove(currentPath);
        JsonStore.Remove(paths.SessionFile(id, SessionFileKind.Usage));
        JsonStore.Remove(paths.SessionFile(id, SessionFileKind.Question));
        JsonStore.Remove(paths.SessionFile(id, SessionFileKind.Answer));
        if (state.Pid is int pid) SessionClosed?.Invoke(pid);
    }

    /// <summary>
    /// Pliki bez sesji: znaczniki przejrzenia i dane statusline po sesjach, których stanu już nie
    /// ma, oraz pliki tymczasowe po przerwanym zapisie. Doba zapasu, bo skończona sesja w tle
    /// zostaje na liście 12 h i do tego czasu jej znacznik przejrzenia jest potrzebny.
    /// </summary>
    public void CleanupOrphans(DateTime? nowUtc = null)
    {
        if (!Directory.Exists(paths.StateDir)) return;
        var cutoff = (nowUtc ?? DateTime.UtcNow).AddHours(-24);
        foreach (var file in Directory.EnumerateFiles(paths.StateDir))
        {
            DateTime lastWrite;
            try { lastWrite = File.GetLastWriteTimeUtc(file); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            if (lastWrite > cutoff) continue;

            var name = Path.GetFileName(file);
            var match = OrphanMarkerFile().Match(name);
            var orphan = match.Success
                ? !File.Exists(Path.Combine(paths.StateDir, $"{match.Groups[1].Value}.state.json"))
                : name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
            if (orphan) JsonStore.Remove(file);
        }
    }

    private static string ProjectOf(string? usageProject, string? cwd)
    {
        if (!string.IsNullOrEmpty(usageProject)) return usageProject;
        if (!string.IsNullOrEmpty(cwd))
        {
            var trimmed = cwd.TrimEnd('\\', '/');
            var name = Path.GetFileName(trimmed);
            if (!string.IsNullOrEmpty(name)) return name;
        }
        return "sesja";
    }

    [GeneratedRegex("^(claude|node)", RegexOptions.IgnoreCase)]
    private static partial Regex ClaudeOrNodeProcessName();

    [GeneratedRegex(@"^(.+)\.(seen|usage|question|answer)\.json$")]
    private static partial Regex OrphanMarkerFile();
}
