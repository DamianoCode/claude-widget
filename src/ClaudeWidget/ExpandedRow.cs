using System.Windows;
using System.Windows.Controls;

namespace ClaudeWidget;

/// <summary>
/// Rozwinięty wiersz sesji. Nagłówek podmienia się przy każdej zmianie sesji, a reszta zostaje w miejscu —
/// przebudowa zabrałaby w połowie zdania kursor, tekst i zaznaczenia.
/// </summary>
public abstract class ExpandedRow(string sessionId)
{
    private readonly ContentControl _header = new() { Focusable = false };

    public string SessionId { get; } = sessionId;

    public Border Root { get; } = new() { CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 2) };

    /// <summary>Czy jest w nim coś, czego szkoda zgubić przez kliknięcie obok.</summary>
    public abstract bool HasInput { get; }

    public abstract void Focus();

    public void SetHeader(FrameworkElement header) => _header.Content = header;

    protected void SetBody(FrameworkElement body, string background)
    {
        var content = new StackPanel();
        content.Children.Add(_header);
        content.Children.Add(body);
        Root.Background = Brushes.Brush(background);
        Root.Child = content;
        Root.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), ReplyBox.ThinScrollBar);
        if (SystemParameters.ClientAreaAnimation)
        {
            body.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }
    }
}
