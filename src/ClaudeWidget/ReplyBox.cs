using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using ClaudeWidget.Core.Ide;

namespace ClaudeWidget;

/// <summary>
/// Rozwinięty wiersz czatu Orca: nagłówek sesji, ostatnia odpowiedź Claude i pole na Twoją.
/// </summary>
public sealed class ReplyBox : ExpandedRow
{
    private readonly TextBlock _last = new() { FontSize = 12.5, LineHeight = 18.5, Foreground = Brushes.Brush("#DCDCDC"), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _error = new() { FontSize = 12, Foreground = Brushes.Brush("#FF9B92"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _placeholder = new() { Text = "Odpowiedz…", FontSize = 13, Foreground = Brushes.Brush("#9A9A9A"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) };
    private readonly TextBlock _hint = new() { Text = "Enter wysyła · Esc zwija", FontSize = 11, Foreground = Brushes.Brush("#A6A6A6") };
    private readonly Border _send;
    private readonly TextBlock _arrow = new() { Text = "\uE74A", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _input = new()
    {
        FontSize = 13,
        Foreground = Brushes.Brush("#F3F3F3"),
        CaretBrush = Brushes.Brush("#F3F3F3"),
        SelectionBrush = Brushes.Brush("#8A8A8A"),
        Background = System.Windows.Media.Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(0, 4, 0, 4),
        FocusVisualStyle = null,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalContentAlignment = VerticalAlignment.Center,
        MaxHeight = 88,
        MaxLength = OrcaChat.MaxLength,
    };

    // Systemowy pasek przewijania jest jasny i szeroki — w ciemnym panelu zostaje sam cienki uchwyt.
    internal static readonly Style ThinScrollBar = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
          <Setter Property="Width" Value="8"/>
          <Setter Property="MinWidth" Value="8"/>
          <Setter Property="Cursor" Value="Arrow"/>
          <Setter Property="Template"><Setter.Value>
            <ControlTemplate TargetType="ScrollBar">
              <Grid Background="Transparent">
                <Track x:Name="PART_Track" IsDirectionReversed="True">
                  <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb">
                    <Border x:Name="Grip" Background="#40FFFFFF" CornerRadius="2" Margin="4,0,0,0"/>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Grip" Property="Background" Value="#80FFFFFF"/></Trigger></ControlTemplate.Triggers>
                  </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
          </Setter.Value></Setter>
        </Style>
        """);

    private bool _busy;

    public ReplyBox(string sessionId, string draft, string preview, IReadOnlyList<string> hints, Action<string> send, Action collapse, Action openInOrca)
        : base(sessionId)
    {
        _last.Text = preview;
        _input.Text = draft;
        _input.CaretIndex = draft.Length;
        System.Windows.Automation.AutomationProperties.SetName(_input, "Odpowiedź");

        _send = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), Child = _arrow, VerticalAlignment = VerticalAlignment.Bottom, ToolTip = "Wyślij" };
        _send.MouseLeftButtonUp += (_, e) => { e.Handled = true; Submit(); };

        void Submit()
        {
            var text = _input.Text.Trim();
            if (!_busy && text.Length > 0) send(text);
        }

        _input.TextChanged += (_, _) => { SetError(null); UpdateSend(); };
        _input.PreviewKeyDown += (_, e) =>
        {
            var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Key == Key.Enter && (SendsWithCtrlEnter ? ctrl : !shift))
            {
                e.Handled = true;
                Submit();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                collapse();
            }
        };

        var field = new Grid();
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_send, 1);
        field.Children.Add(_placeholder);
        field.Children.Add(_input);
        field.Children.Add(_send);
        var frame = new Border { Background = Brushes.Brush("#1C1C1C"), BorderBrush = Brushes.Brush("#4A4A4A"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 5, 5, 5), Child = field, Cursor = Cursors.IBeam };
        frame.MouseLeftButtonDown += (_, _) => Focus();
        _send.Cursor = Cursors.Hand;
        _input.GotKeyboardFocus += (_, _) => frame.BorderBrush = Brushes.Brush("#9A9A9A");
        _input.LostKeyboardFocus += (_, _) => frame.BorderBrush = Brushes.Brush("#4A4A4A");

        var open = new TextBlock { Text = "Otwórz w Orce", FontSize = 11, Foreground = Brushes.Brush("#D0D0D0"), TextDecorations = TextDecorations.Underline, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, Background = System.Windows.Media.Brushes.Transparent };
        open.MouseLeftButtonUp += (_, e) => { e.Handled = true; openInOrca(); };
        var foot = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        foot.Children.Add(_hint);
        foot.Children.Add(open);

        var body = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
        body.Children.Add(new ScrollViewer { Content = _last, MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 2, 0, 10), Focusable = false });
        if (hints.Count > 0) body.Children.Add(Hints(hints));
        body.Children.Add(frame);
        body.Children.Add(_error);
        body.Children.Add(foot);

        SetBody(body, "#14FFFFFF");
        UpdateSend();
    }

    public override bool HasInput => Draft.Trim().Length > 0;

    /// <summary>Wysyła Ctrl+Enter, a sam Enter dodaje linię; bez tego odwrotnie, a linię dodaje Shift+Enter.</summary>
    public bool SendsWithCtrlEnter
    {
        get;
        set
        {
            field = value;
            _hint.Text = value ? "Ctrl+Enter wysyła · Esc zwija" : "Enter wysyła · Esc zwija";
        }
    }

    public string Draft => _input.Text;

    public void SetLastReply(string text) => _last.Text = text;

    public void SetError(string? message)
    {
        _error.Text = message ?? "";
        _error.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        _input.IsReadOnly = busy;
        UpdateSend();
    }

    public override void Focus() => Keyboard.Focus(_input);

    // Podpowiedź tylko wpisuje tekst: „Scal” wysłane przypadkowym kliknięciem trudno cofnąć.
    private WrapPanel Hints(IReadOnlyList<string> hints)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
        foreach (var hint in hints)
        {
            var chip = new Border
            {
                Background = Brushes.Brush("#1FFFFFFF"),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 1, 10, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = hint.Trim(), FontSize = 12, Foreground = Brushes.Brush("#E6E6E6"), MaxWidth = 240, TextTrimming = TextTrimming.CharacterEllipsis },
            };
            chip.MouseEnter += (_, _) => chip.Background = Brushes.Brush("#38FFFFFF");
            chip.MouseLeave += (_, _) => chip.Background = Brushes.Brush("#1FFFFFFF");
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_busy) return;
                var before = _input.Text.TrimEnd();
                _input.Text = before.Length == 0 ? hint : $"{before} {hint}";
                _input.CaretIndex = _input.Text.Length;
                Focus();
            };
            panel.Children.Add(chip);
        }
        return panel;
    }

    private void UpdateSend()
    {
        _placeholder.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var ready = !_busy && _input.Text.Trim().Length > 0;
        _send.Background = Brushes.Brush(ready ? "#F3F3F3" : "#3D3D3D");
        _arrow.Foreground = Brushes.Brush(ready ? "#1C1C1C" : "#8A8A8A");
    }
}
