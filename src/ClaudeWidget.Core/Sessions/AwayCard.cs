using System.Globalization;
using ClaudeWidget.Core.Text;

namespace ClaudeWidget.Core.Sessions;

/// <summary>Wiersz sesji na liście: <see cref="Meta"/> zastępuje zwykły opis, <see cref="Inert"/> — nie ma dokąd przejść.</summary>
public sealed record SessionRow(SessionInfo Session, string? Meta = null, bool Inert = false);

/// <summary>
/// Treść karty „Co mnie ominęło”. Lista sesji jest z chwili powrotu, ale ich stan bieżący: po
/// odpowiedzi z karty wiersz pokazuje, że sesja już pracuje.
/// </summary>
public static class AwayCard
{
    public static string Title(AwaySummary away) => $"Nie było Cię {Formatting.FormatSpan(away.Until - away.Since)}";

    public static string Subtitle(AwaySummary away)
    {
        var parts = new List<string> { $"{Clock(away.Since, away.Until)}–{Clock(away.Until, away.Until)}" };
        if (away.Waiting.Count > 0) parts.Add($"czeka {away.Waiting.Count}");
        if (away.Finished.Count > 0) parts.Add($"skończone {away.Finished.Count}");
        return string.Join(" · ", parts);
    }

    public static IReadOnlyList<SessionRow> Rows(AwaySummary away, IReadOnlyList<SessionInfo> sessions)
    {
        var rows = new List<SessionRow>();
        var now = new Dictionary<string, SessionInfo>();
        foreach (var session in sessions) now.TryAdd(session.Id, session);

        foreach (var asked in away.Waiting)
        {
            if (!now.TryGetValue(asked.Id, out var session)) continue; // zamknięta — nie ma już na co odpowiadać
            rows.Add(session.Kind == SessionKinds.Waiting
                ? new SessionRow(session, $"{session.Project} · czeka od {Clock(session.Since, away.Until)}")
                : new SessionRow(session));
        }
        foreach (var work in away.Finished)
        {
            var when = $"{work.Session.Project} · {Clock(work.At, away.Until)}";
            if (!now.TryGetValue(work.Session.Id, out var session) || session.Kind == SessionKinds.Lost)
            {
                rows.Add(new SessionRow(work.Session with { Kind = SessionKinds.Idle }, $"{when} · sesja już zamknięta", Inert: true));
            }
            else if (session.Kind is SessionKinds.Working or SessionKinds.Waiting || session.Since > away.Until)
            {
                rows.Add(new SessionRow(session));
            }
            else
            {
                var count = work.Count > 1 ? $" · {work.Count} {(work.Count is >= 2 and <= 4 ? "wyniki" : "wyników")}, to ostatni" : "";
                rows.Add(new SessionRow(session with { Kind = SessionKinds.New, Summary = work.Session.Summary }, $"{session.Project} · {Clock(work.At, away.Until)}{count}"));
            }
        }
        return rows;
    }

    /// <summary>Sesje spoza listy, które dalej pracują, np. „2 sesje pracują dalej”; pusty tekst, gdy żadna.</summary>
    public static string StillWorking(AwaySummary away, IReadOnlyList<SessionInfo> sessions)
    {
        var listed = away.Waiting.Select(session => session.Id).Concat(away.Finished.Select(work => work.Session.Id)).ToHashSet();
        var count = sessions.Count(session => session.Kind == SessionKinds.Working && !listed.Contains(session.Id));
        if (count == 0) return "";
        var text = Formatting.FormatSessions(count);
        return $"{text} {(text.EndsWith("sesje", StringComparison.Ordinal) ? "pracują" : "pracuje")} dalej";
    }

    // Godzina, a dla innego dnia także data — nieobecność bywa dłuższa niż noc.
    private static string Clock(long at, long today)
    {
        var time = Formatting.GetLocalTime(at);
        return time.ToString(time.Date == Formatting.GetLocalTime(today).Date ? "HH:mm" : "d.MM HH:mm", CultureInfo.InvariantCulture);
    }
}
