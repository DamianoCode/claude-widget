using ClaudeWidget.Core.Sessions;
using ClaudeWidget.Core.Settings;
using ClaudeWidget.Native;
using Microsoft.Win32;
using Visibility = System.Windows.Visibility;

namespace ClaudeWidget;

// Karta „Co mnie ominęło” po powrocie do komputera.
public partial class MainWindow
{
    private readonly AwayTracker _awayTracker = new();
    private AwaySummary? _away;
    private bool _locked;

    private void StartAway()
    {
        SystemEvents.SessionSwitch += OnSessionSwitch;
        AwayPopup.CustomPopupPlacementCallback = PlacePanel;
        AwayBody.SizeChanged += (_, _) => RepositionAway();
        AwayScroll.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), ReplyBox.ThinScrollBar);
        AwayClose.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseAway(); };
        AwayAgain.MouseLeftButtonUp += (_, e) => { e.Handled = true; Safely("co mnie ominęło", OpenAway); };
    }

    private void StopAway() => SystemEvents.SessionSwitch -= OnSessionSwitch;

    // SystemEvents woła z własnego wątku.
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        _locked = e.Reason switch
        {
            SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect => true,
            SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect => false,
            _ => _locked,
        };
    });

    private void ApplyAwayConfig(WidgetConfig config)
    {
        _awayTracker.IdleMs = config.AwayIdleMinutes is int minutes ? minutes * 60_000L : null;
        if (config.AwaySummaryOn) return;
        CloseAway();
        _away = null;
        AwayAgain.Visibility = Visibility.Collapsed;
    }

    private void TrackAway()
    {
        var wasAway = _awayTracker.IsAway;
        var summary = _awayTracker.Tick(NowMs(), NativeMethods.IdleMs(), _locked, _sessions);
        if (!_config.AwaySummaryOn) return;
        if (summary is not null)
        {
            _away = summary;
            // Schowany widżet (pełny ekran, ukryty z menu) milczy — karta czeka w panelu.
            if (IsVisible) OpenAway();
        }
        AwayAgain.Visibility = _away is null ? Visibility.Collapsed : Visibility.Visible;
        if (_away is { } away) AwayAgainText.Text = $"Co mnie ominęło · {Core.Text.Formatting.FormatSpan(away.Until - away.Since)}";
        if (!wasAway && _awayTracker.IsAway) CloseAway();
    }

    // Karta i panel stoją w tym samym miejscu, więc widać najwyżej jedno z nich. Karta nie bierze fokusu.
    private void OpenAway()
    {
        if (_away is null) return;
        ClosePanel();
        _panelSignature = "";
        AwayPopup.IsOpen = true;
        UpdateView();
    }

    private void CloseAway()
    {
        if (!AwayPopup.IsOpen) return;
        DropReply();
        AwayPopup.IsOpen = false;
        _panelSignature = "";
    }

    // Ukryta sesja znika też z karty, zamiast udawać zamkniętą.
    private void ForgetAway(string id)
    {
        if (_away is not { } away) return;
        _away = away with
        {
            Waiting = away.Waiting.Where(session => session.Id != id).ToList(),
            Finished = away.Finished.Where(work => work.Session.Id != id).ToList(),
        };
    }

    private void UpdateAway(long nowMs)
    {
        if (_away is not { } away) return;
        AwayTitle.Text = AwayCard.Title(away);
        AwaySubtitle.Text = AwayCard.Subtitle(away);
        AwayWorking.Text = AwayCard.StillWorking(away, _sessions);
        ShowRows(AwayList.Children, AwayCard.Rows(away, _sessions), nowMs);
    }

    private void RepositionAway()
    {
        if (!AwayPopup.IsOpen) return;
        AwayPopup.HorizontalOffset += 0.1;
        AwayPopup.HorizontalOffset -= 0.1;
    }
}
