using System.Windows;
using ClaudeWidget.Core;
using ClaudeWidget.Core.Ide;
using ClaudeWidget.Core.Sessions;
using ClaudeWidget.Core.Settings;

namespace ClaudeWidget;

// Odpowiadanie czatom Orca z panelu: rozwinięty wiersz, wysyłanie i to, co widać po wysłaniu.
public partial class MainWindow
{
    private readonly Dictionary<string, SentReply> _sentReplies = [];
    private readonly Dictionary<string, string> _drafts = [];

    // Wiadomość, o której nie wiadomo, czy doszła: ten sam tekst idzie z numerem poprzedniej próby.
    private readonly Dictionary<string, (string Text, string RequestId)> _uncertain = [];
    private ReplyBox? _reply;

    private IReadOnlyList<SessionInfo> ApplySentReplies(IReadOnlyList<SessionInfo> sessions, long nowMs)
    {
        if (_sentReplies.Count == 0) return sessions;
        var shown = new List<SessionInfo>(sessions.Count);
        foreach (var session in sessions)
        {
            if (!_sentReplies.TryGetValue(session.Id, out var sent))
            {
                shown.Add(session);
                continue;
            }
            var (applied, next) = sent.Apply(session, nowMs);
            shown.Add(applied);
            if (next is null) _sentReplies.Remove(session.Id);
            else _sentReplies[session.Id] = next;
        }
        foreach (var id in _sentReplies.Keys.Where(id => !shown.Exists(session => session.Id == id)).ToList()) _sentReplies.Remove(id);
        return SessionAggregator.Sort(shown);
    }

    private bool CanReply(SessionInfo session) =>
        _config.RepliesOn && session is { IsOrcaChat: true, Kind: SessionKinds.New or SessionKinds.Idle or SessionKinds.Working };

    private bool ClickReplies(SessionInfo session) => _config.ClickOpensReply && session.Kind == SessionKinds.New && CanReply(session);

    // Po zmianie ustawień wiersze i otwarte pole od razu robią to, co wybrano.
    private void ApplyReplyConfig(WidgetConfig config)
    {
        if (_reply is { } reply)
        {
            if (config.RepliesOn) reply.SendsWithCtrlEnter = config.SendsWithCtrlEnter;
            else DropReply();
        }
        _panelSignature = "";
    }

    // Klik w zielony czat rozwija odpowiedź; każda inna sesja dalej przenosi do swojego okna.
    private void OnRowClicked(SessionInfo session)
    {
        if (_reply?.SessionId == session.Id) CollapseReply();
        else if (ClickReplies(session)) ExpandReply(session);
        else OnSessionRowClicked(session);
    }

    private void ExpandReply(SessionInfo session) => Safely("odpowiadanie", () =>
    {
        CollapseReply();
        var reply = new ReplyBox(
            session.Id,
            _drafts.GetValueOrDefault(session.Id, ""),
            session.Summary.Length > 0 ? session.Summary : "Wczytuję ostatnią odpowiedź…",
            text => _ = Safely2("wysyłanie odpowiedzi", () => SendReplyAsync(session, text)),
            CollapseReply,
            () => OnSessionRowClicked(session))
        {
            SendsWithCtrlEnter = _config.SendsWithCtrlEnter,
        };
        _reply = reply;
        _panelSignature = "";
        UpdateView();
        // Panel to Popup, który sam nie bierze fokusu — bez aktywnego okna klawiatura pisałaby gdzie indziej.
        Activate();
        Dispatcher.BeginInvoke(reply.Focus, System.Windows.Threading.DispatcherPriority.Input);
        _ = Safely2("ostatnia odpowiedź", () => LoadLastReplyAsync(reply, session));
    });

    private void CollapseReply()
    {
        if (_reply is null) return;
        DropReply();
        _panelSignature = "";
        Safely("odświeżanie", UpdateView);
    }

    private void DropReply()
    {
        if (_reply is { } reply) KeepDraft(reply);
        _reply = null;
    }

    // Niewysłany tekst czeka na następne rozwinięcie.
    private void KeepDraft(ReplyBox reply)
    {
        if (reply.Draft.Trim().Length > 0) _drafts[reply.SessionId] = reply.Draft;
        else _drafts.Remove(reply.SessionId);
    }

    private async Task LoadLastReplyAsync(ReplyBox reply, SessionInfo session)
    {
        var text = FindOrcaCli() is { } cli
            ? await Task.Run(() => OrcaChat.LastReplyAsync(cli, session.Orca!.AgentSessionId!, CancellationToken.None))
            : null;
        if (text is not null) reply.SetLastReply(text);
        else if (session.Summary.Length == 0) reply.SetLastReply("Nie udało się wczytać ostatniej odpowiedzi.");
    }

    private async Task SendReplyAsync(SessionInfo session, string text)
    {
        if (_reply is not { } reply || reply.SessionId != session.Id) return;
        if (FindOrcaCli() is not { } cli)
        {
            reply.SetError("Nie wysłano: nie znaleziono Orki.");
            return;
        }
        var retry = _uncertain.TryGetValue(session.Id, out var before) && before.Text == text ? before.RequestId : null;
        reply.SetError(null);
        reply.SetBusy(true);
        var sentAt = NowMs();
        OrcaSendResult result;
        try
        {
            result = await Task.Run(() => OrcaChat.SendAsync(cli, session.Orca!.AgentSessionId!, text, retry, CancellationToken.None));
        }
        finally
        {
            reply.SetBusy(false);
        }
        if (result.Delivery is OrcaDelivery.Failed or OrcaDelivery.Unknown)
        {
            WidgetLog.Write(_paths, $"odpowiedź do {session.Id}: {result.Delivery} ({result.Error})");
            if (result.RequestId is { } requestId) _uncertain[session.Id] = (text, requestId);
            else _uncertain.Remove(session.Id);
            reply.SetError(result switch
            {
                { Delivery: OrcaDelivery.Failed, Error: "agent_unknown" } => "Nie wysłano: tego czatu nie ma już w Orce.",
                { Delivery: OrcaDelivery.Failed } => "Nie wysłano: Orca nie odpowiada. Tekst został, spróbuj ponownie.",
                { RequestId: not null } => "Nie wiadomo, czy wiadomość doszła. Wyślij ponownie — nie pójdzie drugi raz.",
                _ => "Nie wiadomo, czy wiadomość doszła. Sprawdź w Orce, zanim wyślesz ją ponownie.",
            });
            KeepDraft(reply);
            return;
        }
        _uncertain.Remove(session.Id);
        _drafts.Remove(session.Id);
        _sentReplies[session.Id] = new SentReply(text, sentAt);
        SetSeen(session.Id);
        if (_reply == reply) _reply = null;
        _panelSignature = "";
        UpdateView();
    }

    // Wiersze buduje się od nowa tylko, gdy zmieni się to, co pokazują — inaczej podświetlenie pod kursorem
    // migałoby co sekundę. Panel i karta po powrocie nie bywają otwarte naraz, więc podpis mają wspólny.
    private void ShowRows(System.Windows.Controls.UIElementCollection children, IReadOnlyList<SessionRow> rows, long nowMs)
    {
        var signature = string.Join('\n', rows.Select(row =>
        {
            var s = row.Session;
            return $"{s.Id}|{s.Kind}|{row.Meta ?? SessionFormatting.GetSessionMeta(s, nowMs)}|{row.Inert}|{s.Name}|{s.ContextPct:0}|{s.ContextPct >= 80}|{s.ContextEstimated}|{SessionFormatting.GetContextNote(s)}|{s.Summary}|{s.IsOrcaChat}|{s.Sent}|{s.SentQueued}";
        }));
        if (signature == _panelSignature) return;
        _panelSignature = signature;
        RebuildRows(children, rows, nowMs);
        if (rows.Count == 0) children.Add(new System.Windows.Controls.TextBlock { Text = "Brak otwartych sesji", FontSize = 12, Foreground = Brushes.Brush("#A6A6A6") });
    }

    // Lista wierszy. Rozwinięty zostaje w drzewie przez całą przebudowę — wyjęty choć na chwilę straciłby
    // fokus w połowie pisania — a pozostałe układa się wokół niego.
    private void RebuildRows(System.Windows.Controls.UIElementCollection children, IReadOnlyList<SessionRow> rows, long nowMs)
    {
        if (_reply is { } gone && !rows.Any(r => r.Session.Id == gone.SessionId && !r.Inert && r.Session.Kind != SessionKinds.Lost)) DropReply();
        for (var i = children.Count - 1; i >= 0; i--)
        {
            if (children[i] != _reply?.Root) children.RemoveAt(i);
        }
        var placed = _reply is null || children.Count == 0;
        var before = 0;
        foreach (var (session, meta, inert) in rows)
        {
            var row = SessionRowFactory.Create(session, nowMs, _rowStyle, _waitingRowStyle, _rowActions, expanded: _reply?.SessionId == session.Id, meta, inert);
            if (_reply?.SessionId == session.Id)
            {
                _reply.SetHeader(row);
                if (placed) children.Add(_reply.Root);
                placed = true;
            }
            else if (placed) children.Add(row);
            else children.Insert(before++, row);
        }
    }

    // Klik poza widżetem zwija puste pole; z tekstem zostaje, żeby dało się coś sprawdzić i dokończyć.
    private void OnWindowDeactivated(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (_reply is { } reply && reply.Draft.Trim().Length == 0 && ForegroundNow().Pid != Environment.ProcessId) CollapseReply();
    });
}
