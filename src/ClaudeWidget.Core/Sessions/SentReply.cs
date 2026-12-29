namespace ClaudeWidget.Core.Sessions;

/// <summary>
/// Odpowiedź wysłana z widżetu, dopóki sesja się nią zajmuje. Między przyjęciem wiadomości a zdarzeniem
/// hooka mija chwila, w której sesja wyglądałaby na bezczynną, a przy kolejce — na skończoną z nowym
/// wynikiem; widżet pokazuje wtedy, że praca już idzie dalej.
/// </summary>
/// <param name="SentAt">Czas sprzed wysłania: hook potrafi zapisać nową turę, zanim Orca odpowie widżetowi.</param>
/// <param name="Started">Czy tura z tą wiadomością już ruszyła.</param>
public sealed record SentReply(string Text, long SentAt, bool Started = false)
{
    /// <summary>Tyle najwyżej czeka się na początek tury; potem wierzy się temu, co mówi sesja.</summary>
    public const long GraceMs = 20_000;

    /// <summary>Sesja z dopisaną wiadomością i dalszy ciąg śledzenia — null, gdy nie ma już czego śledzić.</summary>
    public (SessionInfo Session, SentReply? Next) Apply(SessionInfo session, long nowMs)
    {
        // Since pracującej sesji to początek tury.
        var started = Started || (session.Kind == SessionKinds.Working && session.Since >= SentAt);
        if (session.Kind is SessionKinds.Working or SessionKinds.Waiting)
        {
            return (session with { Sent = Text, SentQueued = !started }, this with { Started = started });
        }
        if (started || session.Kind == SessionKinds.Lost) return (session, null);
        var from = Math.Max(SentAt, session.Since);
        if (nowMs - from >= GraceMs) return (session, null);
        return (session with { Kind = SessionKinds.Working, Since = SentAt, Detail = "", Summary = "", Background = 0, Sent = Text }, this);
    }
}
