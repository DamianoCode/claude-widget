using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using ClaudeWidget.Core.Sessions;

namespace ClaudeWidget;

/// <summary>Co da się zrobić z wierszem sesji; <see cref="MenuOpen"/> — otwarto albo zamknięto jego menu.</summary>
public sealed record SessionRowActions(Action<SessionInfo> Open, Action<SessionInfo> Reply, Action<SessionInfo> Hide, Action<SessionInfo> End, Action<bool> MenuOpen)
{
    /// <summary>Czy do sesji można napisać z widżetu.</summary>
    public required Func<SessionInfo, bool> CanReply { get; init; }

    /// <summary>Czy na pytanie sesji da się odpowiedzieć z widżetu.</summary>
    public required Func<SessionInfo, bool> CanAnswer { get; init; }

    /// <summary>Czy klik rozwija odpowiedź, zamiast przenosić do okna sesji.</summary>
    public required Func<SessionInfo, bool> ClickReplies { get; init; }
}

/// <summary>Buduje wiersz sesji w panelu: kropka, nazwa, opis, podgląd wyniku, pasek kontekstu. Port New-SessionRow.</summary>
public static class SessionRowFactory
{
    public static Border Create(SessionInfo session, long nowMs, Style rowStyle, Style waitingRowStyle, SessionRowActions actions, bool expanded = false, string? meta = null, bool inert = false)
    {
        var lost = session.Kind == SessionKinds.Lost;
        var row = new Border
        {
            Style = session.Kind == SessionKinds.Waiting ? waitingRowStyle : rowStyle,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 9, 10, 9),
            Margin = new Thickness(0, 0, 0, 2),
            Tag = session,
            ToolTip = lost
                ? "Tego czatu nie ma już w Orce, a proces sesji nadal działa."
                : session.Kind == SessionKinds.New && session.Summary.Length > 0
                ? $"{session.Summary}\n\nKliknij, aby przejść do terminala tej sesji."
                : session.Kind == SessionKinds.Waiting
                    ? $"{SessionFormatting.GetDetail(session, nowMs)}\n\nKliknij, aby przejść do terminala tej sesji."
                    : "Kliknij, aby przejść do terminala tej sesji.",
        };
        if (actions.ClickReplies(session)) row.ToolTip = expanded ? null : "Kliknij, aby przeczytać i odpowiedzieć.";
        if (actions.CanAnswer(session)) row.ToolTip = expanded ? null : "Kliknij, aby odpowiedzieć.";
        // Rozwinięty wiersz jest nagłówkiem większego pola, które ma już swoje tło.
        if (expanded) row.Background = System.Windows.Media.Brushes.Transparent;
        if (lost || inert) row.Cursor = System.Windows.Input.Cursors.Arrow;
        if (inert)
        {
            row.ToolTip = null;
            row.Background = System.Windows.Media.Brushes.Transparent;
        }
        row.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!lost && !inert) actions.Open(session);
        };
        var hide = new MenuItem { Header = "Ukryj, aż coś się w niej wydarzy" };
        hide.Click += (_, _) => actions.Hide(session);
        row.ContextMenu = inert ? null : new ContextMenu();
        if (row.ContextMenu is null)
        {
            // zamkniętej sesji nie ma już co ukrywać
        }
        else if (!expanded && actions.CanReply(session))
        {
            var reply = new MenuItem { Header = "Odpowiedz…" };
            reply.Click += (_, _) => actions.Reply(session);
            row.ContextMenu.Items.Add(reply);
        }
        if (row.ContextMenu is { } menu)
        {
            menu.Items.Add(hide);
            menu.Opened += (_, _) => actions.MenuOpen(true);
            menu.Closed += (_, _) => actions.MenuOpen(false);
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });

        var dot = new Ellipse
        {
            Width = 10,
            Height = 10,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 10, 0),
            Fill = Brushes.Brush(SessionKindCatalog.Kinds[session.Kind].Color),
        };
        if (session.Kind is not (SessionKinds.Idle or SessionKinds.Lost))
        {
            dot.Effect = Brushes.Glow(Brushes.Color(SessionKindCatalog.Kinds[session.Kind].Color), 10, 0.8);
        }

        var texts = new StackPanel();
        var title = new TextBlock
        {
            Text = session.Name,
            FontSize = 13,
            Foreground = Brushes.Brush(lost ? "#8A8A8A" : session.Kind == SessionKinds.Idle ? "#BDBDBD" : "#F3F3F3"),
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var description = new TextBlock
        {
            Text = meta ?? SessionFormatting.GetSessionMeta(session, nowMs),
            FontSize = 12,
            Foreground = Brushes.Brush("#A6A6A6"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0),
        };
        texts.Children.Add(title);
        texts.Children.Add(description);
        // Klik nie ma dokąd przenieść, więc zamiast niego wiersz ma dwa wyjścia.
        if (lost)
        {
            var choices = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            choices.Children.Add(Choice("Zakończ sesję", () => actions.End(session)));
            choices.Children.Add(Choice("Ukryj", () => actions.Hide(session)));
            texts.Children.Add(choices);
        }
        // Podgląd nowego wyniku: pierwsze zdanie odpowiedzi, żeby ocenić, czy przełączać się od razu.
        if (expanded && session.Question is not null)
        {
            // pytanie stoi niżej, razem z opcjami
        }
        else if (session.Sent is { } sent)
        {
            texts.Children.Add(Note($"{(session.SentQueued ? "W kolejce" : "Ty")}: „{sent.ReplaceLineEndings(" ")}”", "#C8C8C8", 32));
        }
        // Pytanie w całości: po nim widać, czy trzeba przerwać to, co robisz.
        else if (session.Kind == SessionKinds.Waiting && session.Detail.StartsWith("Pytanie: ", StringComparison.Ordinal))
        {
            texts.Children.Add(Note(session.Detail["Pytanie: ".Length..], "#DCDCDC", 80));
        }
        else if ((session.Kind == SessionKinds.New || inert) && session.Summary.Length > 0 && !expanded)
        {
            texts.Children.Add(Note(session.Summary, "#8A8A8A", 32));
        }
        Grid.SetColumn(texts, 1);

        var usage = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        Grid.SetColumn(usage, 2);
        if (session.ContextPct is double contextPct)
        {
            var pct = Math.Max(0, Math.Min(100, contextPct));
            // Kontekst blisko pełnego zapowiada automatyczne streszczanie rozmowy.
            var valueColor = pct >= 80 ? "#FFB224" : "#C8C8C8";
            var value = new TextBlock { Text = session.ContextEstimated ? $"≈{pct:0}%" : $"{pct:0}%", FontSize = 12, Foreground = Brushes.Brush(valueColor), HorizontalAlignment = HorizontalAlignment.Right };
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            var track = new Border { Width = 48, Height = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 4, 0, 0), Background = Brushes.Brush("#14FFFFFF") };
            var fill = new Border { Height = 3, Width = 48 * pct / 100, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Brush(pct >= 80 ? "#FFB224" : "#BDBDBD") };
            track.Child = fill;
            usage.Children.Add(value);
            usage.Children.Add(track);
            var note = SessionFormatting.GetContextNote(session);
            usage.ToolTip = note.Length == 0 ? "Kontekst sesji" : $"Kontekst sesji: {note}";
        }

        grid.Children.Add(dot);
        grid.Children.Add(texts);
        grid.Children.Add(usage);
        row.Child = grid;
        return row;
    }

    private static TextBlock Note(string text, string color, double maxHeight) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Brushes.Brush(color),
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxHeight = maxHeight,
        Margin = new Thickness(0, 3, 0, 0),
    };

    // Zaokrąglona pastylka jak przełącznik limitów w tym samym panelu.
    private static Border Choice(string text, Action onClick)
    {
        var choice = new Border
        {
            Background = Brushes.Brush("#14FFFFFF"),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 1, 8, 2),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = new TextBlock { Text = text, FontSize = 11, Foreground = Brushes.Brush("#C8C8C8") },
        };
        choice.MouseEnter += (_, _) => choice.Background = Brushes.Brush("#29FFFFFF");
        choice.MouseLeave += (_, _) => choice.Background = Brushes.Brush("#14FFFFFF");
        choice.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return choice;
    }
}
