using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClaudeWidget.Core.Ide;

/// <summary>Co stało się z wiadomością wysłaną do czatu.</summary>
public enum OrcaDelivery
{
    /// <summary>Czat przyjął ją i zaczyna turę.</summary>
    Submitted,

    /// <summary>Czat jeszcze pracuje — wiadomość czeka za bieżącą turą.</summary>
    Queued,

    /// <summary>Na pewno nie doszła; można wysłać jeszcze raz.</summary>
    Failed,

    /// <summary>Odpowiedź Orca przepadła i nie wiadomo, czy wiadomość doszła.</summary>
    Unknown,
}

/// <summary>
/// Wynik wysyłania. <see cref="RequestId"/> przy <see cref="OrcaDelivery.Unknown"/> — numer, z którym
/// ponowienie nie wyśle tej samej wiadomości drugi raz; null, gdy Orca nie zdążyła go podać.
/// </summary>
public sealed record OrcaSendResult(OrcaDelivery Delivery, string? RequestId = null, string? Error = null);

/// <summary>Rozmowa z czatem Orca przez jej CLI: ostatnia odpowiedź i wysłanie wiadomości.</summary>
public static partial class OrcaChat
{
    /// <summary>Dłuższy tekst nie zmieściłby się pewnie w wierszu polecenia Windows (32 tys. znaków z cytowaniem).</summary>
    public const int MaxLength = 8000;

    public static async Task<OrcaSendResult> SendAsync(IOrcaCli cli, string chat, string text, string? retryRequestId, CancellationToken cancellationToken)
    {
        // Tekst jako jeden argument „--text=…”: podany osobno i zaczynający się od „--” (np. „--now …”)
        // zostałby wzięty za opcję CLI.
        List<string> arguments = ["agent", "send", "--id", chat, $"--text={text}"];
        if (retryRequestId is not null) arguments.AddRange(["--retry-request", retryRequestId]);
        arguments.Add("--json");
        var reply = await cli.RunAsync(arguments, cancellationToken).ConfigureAwait(false);
        if (reply.Ok)
        {
            var delivery = reply.Result is { ValueKind: JsonValueKind.Object } result
                && result.TryGetProperty("receipt", out var receipt) && receipt.ValueKind == JsonValueKind.Object
                && receipt.TryGetProperty("delivery", out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
            return new OrcaSendResult(delivery == "admitted_queued" ? OrcaDelivery.Queued : OrcaDelivery.Submitted);
        }
        return reply.MayHaveTakenEffect
            ? new OrcaSendResult(OrcaDelivery.Unknown, reply.RequestId ?? retryRequestId, reply.Error)
            : new OrcaSendResult(OrcaDelivery.Failed, null, reply.Error);
    }

    /// <summary>Ostatnia wiadomość Claude w czacie jako zwykły tekst albo null.</summary>
    public static async Task<string?> LastReplyAsync(IOrcaCli cli, string chat, CancellationToken cancellationToken)
    {
        var reply = await cli.RunAsync(["agent", "read", chat, "--limit", "40", "--json"], cancellationToken).ConfigureAwait(false);
        if (reply.Result is not { ValueKind: JsonValueKind.Object } result
            || !result.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        string? last = null;
        foreach (var entry in entries.EnumerateArray())
        {
            if (Text(entry, "kind") == "message" && Text(entry, "role") == "assistant" && Text(entry, "text") is { } text && text.Trim().Length > 0) last = text;
        }
        return last is null ? null : PlainText(last);
    }

    /// <summary>Markdown bez znaczników, które w zwykłym polu tekstowym tylko przeszkadzają.</summary>
    public static string PlainText(string markdown)
    {
        var text = markdown.Replace("\r\n", "\n");
        text = FenceRegex().Replace(text, "");
        text = HeadingRegex().Replace(text, "");
        text = BulletRegex().Replace(text, "$1• ");
        text = LinkRegex().Replace(text, "$1");
        text = text.Replace("**", "").Replace("`", "");
        return BlankLinesRegex().Replace(text, "\n\n").Trim();
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    [GeneratedRegex(@"^[ \t]*```[^\n]*\n?", RegexOptions.Multiline)]
    private static partial Regex FenceRegex();

    [GeneratedRegex(@"^#{1,6}[ \t]+", RegexOptions.Multiline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^([ \t]*)[-*+][ \t]+", RegexOptions.Multiline)]
    private static partial Regex BulletRegex();

    [GeneratedRegex(@"\[([^\]\n]+)\]\([^)\s]+\)")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLinesRegex();
}
