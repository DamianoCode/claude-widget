using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using ClaudeWidget.Core.Hook;

namespace ClaudeWidget;

/// <summary>
/// Pytania Claude z opcjami: po jednym na ekranie, wysyłane razem. Obok opcji zawsze jest pole na własną
/// odpowiedź, tak jak w Claude Code.
/// </summary>
public sealed class QuestionBox : ExpandedRow
{
    // Jeden wygląd dla wyboru pojedynczego i wielokrotnego; różnią się tylko znaczkiem.
    private static readonly ControlTemplate ChoiceTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ToggleButton">
          <Border x:Name="Back" Background="#0DFFFFFF" BorderBrush="Transparent" BorderThickness="1" CornerRadius="7" Padding="8,6,9,7" Margin="0,0,0,3">
            <DockPanel>
              <TextBlock x:Name="Mark" DockPanel.Dock="Left" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="14" Foreground="#C2BCBA" Margin="0,2,9,0" Text="{TemplateBinding Tag}"/>
              <ContentPresenter/>
            </DockPanel>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Back" Property="Background" Value="#1AFFFFFF"/></Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="Back" Property="Background" Value="#2BFFFFFF"/>
              <Setter TargetName="Mark" Property="Foreground" Value="#FFFFFF"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Back" Property="BorderBrush" Value="#B0FFFFFF"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private const string RadioOff = "\uECCA", RadioOn = "\uECCB", CheckOff = "\uE739", CheckOn = "\uE73A";

    private readonly PendingQuestion _pending;
    private readonly HashSet<string>[] _chosen;
    private readonly string[] _own;
    private readonly bool _sendsWithCtrlEnter;
    private readonly Action<PendingQuestion, Dictionary<string, string>> _send;
    private readonly Action _open;
    private readonly string _openLabel;
    private readonly TextBlock _question = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, LineHeight = 19, Foreground = Brushes.Brush("#F3F3F3"), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _hint = new() { FontSize = 12, Foreground = Brushes.Brush("#C2BCBA"), Margin = new Thickness(0, 2, 0, 8) };
    private readonly StackPanel _options = new();
    private readonly ScrollViewer _scroll;
    private readonly TextBox _text = new() { FontSize = 13, Foreground = Brushes.Brush("#F3F3F3"), CaretBrush = Brushes.Brush("#F3F3F3"), Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), FocusVisualStyle = null, MaxLength = 2000, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _placeholder = new() { Text = "Inna odpowiedź…", FontSize = 13, Foreground = Brushes.Brush("#A19B99"), IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _link = new() { FontSize = 12, Foreground = Brushes.Brush("#D8D4D2"), TextDecorations = TextDecorations.Underline, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Background = System.Windows.Media.Brushes.Transparent };
    private readonly TextBlock _nextText = new() { FontSize = 13, FontWeight = FontWeights.SemiBold };
    private readonly Border _next = new() { CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 4, 14, 6), HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _error = new() { FontSize = 12, Foreground = Brushes.Brush("#FF9B92"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private int _step;
    private bool _filling;

    public QuestionBox(string sessionId, PendingQuestion pending, bool sendsWithCtrlEnter, string openLabel, Action<PendingQuestion, Dictionary<string, string>> send, Action collapse, Action open)
        : base(sessionId)
    {
        _pending = pending;
        _chosen = pending.Questions.Select(_ => new HashSet<string>()).ToArray();
        _own = pending.Questions.Select(_ => "").ToArray();
        _sendsWithCtrlEnter = sendsWithCtrlEnter;
        _send = send;
        _open = open;
        _openLabel = openLabel;
        System.Windows.Automation.AutomationProperties.SetName(_text, "Inna odpowiedź");

        _text.TextChanged += (_, _) =>
        {
            _placeholder.Visibility = _text.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_filling) return;
            _own[_step] = _text.Text;
            // Przy jednym wyborze własna odpowiedź zastępuje opcję, a opcja — własną odpowiedź.
            if (!Current.MultiSelect && _text.Text.Trim().Length > 0) SetChosen(null);
            UpdateNext();
        };
        _next.Child = _nextText;
        _next.MouseLeftButtonUp += (_, e) => { e.Handled = true; Next(); };
        _link.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_step == 0) _open();
            else Show(_step - 1);
        };

        var field = new Grid();
        field.Children.Add(_placeholder);
        field.Children.Add(_text);
        var frame = new Border { Background = Brushes.Brush("#1C1C1C"), BorderBrush = Brushes.Brush("#57504E"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 5, 8, 6), Child = field, Cursor = Cursors.IBeam };
        frame.MouseLeftButtonDown += (_, _) => Keyboard.Focus(_text);
        _text.GotKeyboardFocus += (_, _) => frame.BorderBrush = Brushes.Brush("#B3AEAC");
        _text.LostKeyboardFocus += (_, _) => frame.BorderBrush = Brushes.Brush("#57504E");

        var foot = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        foot.Children.Add(_link);
        foot.Children.Add(_next);

        var top = new StackPanel();
        top.Children.Add(_question);
        top.Children.Add(_hint);
        top.Children.Add(_options);
        _scroll = new ScrollViewer { Content = top, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

        var body = new StackPanel { Margin = new Thickness(10, 2, 10, 10) };
        body.Children.Add(_scroll);
        body.Children.Add(frame);
        body.Children.Add(foot);
        body.Children.Add(_error);
        body.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                collapse();
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                if (!IsLast || !_sendsWithCtrlEnter || ctrl) Next();
            }
        };
        SetBody(body, "#1FFF5A4E");
        Show(0);
    }

    public string QuestionId => _pending.Id;

    public override bool HasInput => _chosen.Any(labels => labels.Count > 0) || _own.Any(text => text.Trim().Length > 0);

    private Question Current => _pending.Questions[_step];

    private bool IsLast => _step == _pending.Questions.Count - 1;

    public override void Focus()
    {
        var target = _options.Children.OfType<ToggleButton>().FirstOrDefault(option => option.IsChecked == true) ?? _options.Children.OfType<ToggleButton>().FirstOrDefault();
        Keyboard.Focus(target is null ? _text : target);
    }

    public void SetError(string message)
    {
        _error.Text = message;
        _error.Visibility = Visibility.Visible;
    }

    private void Show(int step)
    {
        _step = step;
        _filling = true;
        var question = Current;
        _question.Text = question.Text;
        var count = _pending.Questions.Count;
        _hint.Text = (question.MultiSelect ? "Możesz wybrać kilka" : "Wybierz jedną") + (count > 1 ? $" · pytanie {step + 1} z {count}" : "");
        _options.Children.Clear();
        foreach (var option in question.Options) _options.Children.Add(Choice(option, question.MultiSelect));
        _text.Text = _own[step];
        _link.Text = step == 0 ? _openLabel : "Wstecz";
        _nextText.Text = IsLast ? "Wyślij" : "Dalej";
        _scroll.ScrollToTop();
        _filling = false;
        UpdateNext();
    }

    private ToggleButton Choice(QuestionOption option, bool many)
    {
        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = option.Label, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Brush("#F3F3F3"), TextWrapping = TextWrapping.Wrap });
        if (option.Description.Length > 0)
        {
            texts.Children.Add(new TextBlock { Text = option.Description, FontSize = 12, Foreground = Brushes.Brush("#C2BCBA"), TextWrapping = TextWrapping.Wrap });
        }
        var chosen = _chosen[_step].Contains(option.Label);
        ToggleButton choice = many ? new CheckBox() : new RadioButton { GroupName = $"{_pending.Id}-{_step}" };
        choice.Template = ChoiceTemplate;
        choice.Content = texts;
        choice.IsChecked = chosen;
        choice.Tag = Mark(many, chosen);
        choice.FocusVisualStyle = null;
        choice.Cursor = Cursors.Hand;
        choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        System.Windows.Automation.AutomationProperties.SetName(choice, option.Label);
        choice.DataContext = option.Label;
        choice.Click += (_, _) => SetChosen(option.Label, choice.IsChecked == true);
        return choice;
    }

    private static string Mark(bool many, bool chosen) => many ? (chosen ? CheckOn : CheckOff) : chosen ? RadioOn : RadioOff;

    // label null — żadna opcja (wpisano własną odpowiedź).
    private void SetChosen(string? label, bool on = true)
    {
        var chosen = _chosen[_step];
        if (!Current.MultiSelect)
        {
            chosen.Clear();
            if (label is not null && _text.Text.Length > 0)
            {
                _own[_step] = "";
                _filling = true;
                _text.Text = "";
                _filling = false;
            }
        }
        if (label is not null)
        {
            if (on) chosen.Add(label);
            else chosen.Remove(label);
        }
        foreach (var choice in _options.Children.OfType<ToggleButton>())
        {
            var active = chosen.Contains((string)choice.DataContext);
            choice.IsChecked = active;
            choice.Tag = Mark(Current.MultiSelect, active);
        }
        UpdateNext();
    }

    // Odpowiedź w zapisie Claude Code: kilka opcji łączy przecinek, w kolejności z pytania.
    private string Answer(int step)
    {
        var question = _pending.Questions[step];
        var parts = question.Options.Select(option => option.Label).Where(_chosen[step].Contains).ToList();
        if (_own[step].Trim() is { Length: > 0 } own) parts.Add(own);
        return string.Join(", ", parts);
    }

    private void Next()
    {
        if (Answer(_step).Length == 0) return;
        if (!IsLast)
        {
            Show(_step + 1);
            Dispatcher.CurrentDispatcher.BeginInvoke(Focus);
            return;
        }
        var answers = new Dictionary<string, string>();
        for (var i = 0; i < _pending.Questions.Count; i++) answers[_pending.Questions[i].Text] = Answer(i);
        _send(_pending, answers);
    }

    private void UpdateNext()
    {
        var ready = Answer(_step).Length > 0;
        _next.Background = Brushes.Brush(ready ? "#F3F3F3" : "#544846");
        _nextText.Foreground = Brushes.Brush(ready ? "#1C1C1C" : "#B3AEAC");
        _next.Cursor = ready ? Cursors.Hand : Cursors.Arrow;
    }
}
