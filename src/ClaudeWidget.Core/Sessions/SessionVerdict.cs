using ClaudeWidget.Core.Agents;

namespace ClaudeWidget.Core.Sessions;

/// <summary>Co naprawdę robi sesja, gdy stan z hooka porówna się z innymi źródłami.</summary>
public enum Verdict
{
    /// <summary>Stan z hooka jest prawdziwy albo nie ma czym go podważyć.</summary>
    Keep,

    /// <summary>Prośba o zgodę jest świeża i niepotwierdzona — jeszcze nie wiadomo, czy ktoś czeka.</summary>
    Unconfirmed,

    Working,
    Waiting,
    Idle,
}

/// <summary>
/// Hooki mówią, co się zdarzyło, a nie co trwa: prośbę o zgodę zgłaszają także wtedy, gdy host
/// (czat Orca) zaraz zgodzi się sam, a o samej zgodzie, o wznowieniu po błędzie API i o turze, która
/// urwała się bez Stop, nie mówią nic. Dlatego stan z hooka rozstrzygają dwa dowody: start narzędzia
/// w transkrypcie (<see cref="StartedCall"/>, od razu) i <c>status</c> z <c>claude agents --json</c>
/// (co kilka sekund, ale dla każdej sesji — także gdy prosi podagent).
/// </summary>
public static class SessionVerdict
{
    /// <summary>
    /// Odczyt listy zaczęty wcześniej niż tyle po zapisie hooka mógł jeszcze nie widzieć zmiany.
    /// </summary>
    public const long ListingLagMs = 500;

    /// <summary>Tyle prośba może wisieć bez potwierdzenia, zanim zapali czerwone sama z siebie.</summary>
    public const long SettleMs = 1500;

    /// <summary>Prośby podagenta nie potwierdzi transkrypt, tylko lista agentów — dostaje na to więcej czasu.</summary>
    public const long SubagentSettleMs = 8000;

    /// <summary>Tak długo „idle” musi trwać, żeby uznać, że tura skończyła się bez zdarzenia hooka.</summary>
    public const long IdleConfirmMs = 10_000;

    /// <param name="live">Wpis tej sesji (ten sam proces) z listy agentów albo null, gdy lista jest niedostępna.</param>
    /// <param name="listedAt">Kiedy zaczęto odczyt listy.</param>
    /// <param name="callStarted">Czy narzędzie, o które była prośba, już ruszyło.</param>
    public static Verdict Judge(SessionState state, AgentSession? live, long listedAt, bool callStarted, long nowMs)
    {
        var status = live is not null && listedAt >= state.UpdatedAt + ListingLagMs ? live.Status : "";
        var idle = status == "idle" && nowMs - live!.StatusSince >= IdleConfirmMs;

        if (state.State == SessionStates.Waiting)
        {
            if (callStarted || status == "busy") return Verdict.Working;
            // Czerwone z błędu API nie ma narzędzia i zostaje, dopóki sesja sama nie ruszy dalej.
            if (!state.PendingTool.HasValue || status == "waiting") return Verdict.Keep;
            if (idle) return Verdict.Idle;
            return nowMs - state.Since < (state.Subagent == true ? SubagentSettleMs : SettleMs) ? Verdict.Unconfirmed : Verdict.Keep;
        }
        if (state.State == SessionStates.Working)
        {
            if (status == "waiting" && live!.WaitingFor != AgentsTracker.DialogOpen) return Verdict.Waiting;
            // Praca w tle trwa mimo ciszy w samej sesji.
            if (idle && state.Background is null or 0) return Verdict.Idle;
        }
        return Verdict.Keep;
    }
}
