namespace ClaudeWidget.Core.Sessions;

/// <summary>Ostatni wynik sesji spod Twojej nieobecności i ile ich było.</summary>
public sealed record FinishedWork(SessionInfo Session, long At, int Count);

/// <summary>Co wydarzyło się między odejściem od komputera a powrotem.</summary>
public sealed record AwaySummary(long Since, long Until, IReadOnlyList<SessionInfo> Waiting, IReadOnlyList<FinishedWork> Finished);

/// <summary>
/// Rozpoznaje, że odszedłeś od komputera (blokada, uśpienie, długo bez myszy i klawiatury), i po powrocie
/// podaje, co Cię ominęło. Wyniki zapamiętuje sam: sesja mogła się w międzyczasie zamknąć i zniknąć z listy.
/// </summary>
public sealed class AwayTracker
{
    /// <summary>Krótszej nieobecności nie ma co podsumowywać.</summary>
    public const long MinAwayMs = 60_000;

    /// <summary>
    /// Powrót krótszy niż tyle to trącona mysz albo rzut oka: następne odejście jest dalszym ciągiem
    /// poprzedniego, więc nic z podsumowania nie przepada.
    /// </summary>
    public const long GlanceMs = 30_000;

    /// <summary>Widżet odzywa się co sekundę; taka przerwa znaczy, że komputer spał.</summary>
    public const long SleepGapMs = 90_000;

    private const long BackMs = 5000;

    private readonly Dictionary<string, FinishedWork> _finished = [];
    private readonly Dictionary<string, long> _lastResult = [];
    private long _lastTick;
    private long? _awaySince;
    private long? _previousSince;
    private long _returnedAt = long.MinValue / 2;

    /// <summary>Po jakim czasie bez ruchu uznać, że Cię nie ma; null — tylko po zablokowaniu albo uśpieniu.</summary>
    public long? IdleMs { get; set; } = 10 * 60_000;

    public bool IsAway => _awaySince is not null;

    /// <param name="idleMs">Ile czasu minęło od ostatniego ruchu myszy albo klawiatury.</param>
    /// <returns>Podsumowanie w chwili powrotu, jeśli coś się wydarzyło; poza tym null.</returns>
    public AwaySummary? Tick(long nowMs, long idleMs, bool locked, IReadOnlyList<SessionInfo> sessions)
    {
        var previousTick = _lastTick;
        var slept = previousTick > 0 && nowMs - previousTick > SleepGapMs;
        _lastTick = nowMs;
        Remember(sessions);

        var lastInput = nowMs - idleMs;
        if (_awaySince is null)
        {
            if (!locked && !slept && !(IdleMs is long limit && idleMs >= limit))
            {
                // Ruch po powrocie, a nie sam upływ czasu: po trąceniu myszy nikt mógł nie usiąść.
                if (lastInput - _returnedAt >= GlanceMs)
                {
                    _previousSince = null;
                    Forget(lastInput);
                }
                return null;
            }
            // Liczy się ostatni ruch, a nie chwila, w której widżet to zauważył: komputer mógł
            // zablokować się sam po kilku minutach. Po uśpieniu ostatnim ruchem bywa już wpisane hasło.
            var start = slept ? Math.Min(lastInput, previousTick) : lastInput;
            if (_previousSince is long earlier && start - _returnedAt < GlanceMs) start = earlier;
            else Forget(start);
            _awaySince = start;
        }
        if (locked || idleMs > BackMs) return null;

        var since = _awaySince.Value;
        _awaySince = null;
        _previousSince = since;
        _returnedAt = nowMs;
        if (nowMs - since < MinAwayMs) return null;

        var waiting = sessions.Where(session => session.Kind == SessionKinds.Waiting).OrderBy(session => session.Since).ToList();
        // Sesja, która po wyniku znowu pracuje albo o coś pyta, nie jest skończona.
        var busy = sessions.Where(session => session.Kind is SessionKinds.Waiting or SessionKinds.Working).Select(session => session.Id).ToHashSet();
        var finished = _finished.Values.Where(work => work.At >= since && !busy.Contains(work.Session.Id)).OrderByDescending(work => work.At).ToList();
        return finished.Count > 0 || waiting.Exists(session => session.Since >= since)
            ? new AwaySummary(since, nowMs, waiting, finished)
            : null;
    }

    private void Remember(IReadOnlyList<SessionInfo> sessions)
    {
        foreach (var session in sessions)
        {
            if (session.Kind != SessionKinds.New || (_lastResult.TryGetValue(session.Id, out var last) && last == session.Since)) continue;
            _lastResult[session.Id] = session.Since;
            _finished[session.Id] = new FinishedWork(session, session.Since, _finished.TryGetValue(session.Id, out var before) ? before.Count + 1 : 1);
        }
    }

    private void Forget(long before)
    {
        foreach (var id in _finished.Where(entry => entry.Value.At < before).Select(entry => entry.Key).ToList()) _finished.Remove(id);
        // Znacznik ostatniego wyniku zostaje dłużej: bez niego stary wynik policzyłby się jako nowy.
        foreach (var id in _lastResult.Where(entry => _lastTick - entry.Value > 7 * 86_400_000L).Select(entry => entry.Key).ToList()) _lastResult.Remove(id);
    }
}
