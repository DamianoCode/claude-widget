using ClaudeWidget.Core.Ide;

namespace ClaudeWidget.Tests.Ide;

/// <summary>Odpowiedzi skopiowane z Orca 29.12.2026 (skrócone).</summary>
public sealed class OrcaChatTests
{
    private sealed class OneReply(OrcaReply reply) : IOrcaCli
    {
        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public Task<OrcaReply> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Arguments = arguments;
            return Task.FromResult(reply);
        }
    }

    private static async Task<OrcaSendResult> Send(string stdout, string? retry = null) =>
        await OrcaChat.SendAsync(new OneReply(OrcaCli.Parse(stdout)), "a1", "ok", retry, CancellationToken.None);

    [Theory]
    [InlineData("admitted_submitted", OrcaDelivery.Submitted)]
    [InlineData("admitted_queued", OrcaDelivery.Queued)]
    public async Task An_accepted_message_is_submitted_or_queued(string delivery, OrcaDelivery expected)
    {
        var result = await Send($$$$"""{"ok":true,"result":{"status":"accepted","receipt":{"requestId":"r1","delivery":"{{{{delivery}}}}"}}}""");
        Assert.Equal(expected, result.Delivery);
    }

    [Theory]
    [InlineData("--now zrób to teraz")]
    [InlineData("--help")]
    [InlineData("- punkt\n\"cudzysłów\" & 100%")]
    public async Task Any_text_is_a_message_and_never_an_option(string text)
    {
        var cli = new OneReply(OrcaCli.Parse("""{"ok":true,"result":{}}"""));
        await OrcaChat.SendAsync(cli, "a1", text, null, CancellationToken.None);
        Assert.Equal(["agent", "send", "--id", "a1", $"--text={text}", "--json"], cli.Arguments);
    }

    [Theory]
    [InlineData("""{"ok":false,"error":{"code":"runtime_unavailable","data":{"requestSent":false}}}""")]
    [InlineData("""{"ok":false,"error":{"code":"agent_unknown","data":{"effectsApplied":false}}}""")]
    [InlineData("""{"ok":false,"error":{"code":"invalid_argument","data":{"validFlags":[]}}}""")]
    public async Task A_refused_message_certainly_did_not_go(string stdout) =>
        Assert.Equal(OrcaDelivery.Failed, (await Send(stdout)).Delivery);

    [Fact]
    public async Task A_lost_reply_is_unknown_and_repeated_only_under_the_same_number()
    {
        var lost = await Send("""{"ok":false,"error":{"code":"connection_lost","data":{"requestId":"r1"}}}""");
        Assert.Equal(new OrcaSendResult(OrcaDelivery.Unknown, "r1", "connection_lost"), lost);

        var garbled = await Send("");
        Assert.Equal(OrcaDelivery.Unknown, garbled.Delivery);
        Assert.Null(garbled.RequestId);

        var cli = new OneReply(OrcaCli.Parse("""{"ok":true,"result":{}}"""));
        await OrcaChat.SendAsync(cli, "a1", "ok", "r1", CancellationToken.None);
        Assert.Equal(["--retry-request", "r1", "--json"], cli.Arguments.Skip(5));
    }

    [Fact]
    public async Task The_last_reply_is_the_newest_assistant_message_without_markdown()
    {
        var cli = new OneReply(OrcaCli.Parse("""
            {"ok":true,"result":{"entries":[
            {"kind":"message","role":"assistant","text":"stara"},
            {"kind":"message","role":"user","text":"pytanie"},
            {"kind":"message","role":"assistant","text":"## Wynik\n\n**Gotowe**, patrz [PR](https://x.pl/1).\n\n\n- `a_b`\n```\nkod\n```"},
            {"kind":"tool","name":"Bash","state":"completed"}]}}
            """));
        Assert.Equal("Wynik\n\nGotowe, patrz PR.\n\n• a_b\nkod", await OrcaChat.LastReplyAsync(cli, "a1", CancellationToken.None));
        Assert.Null(await OrcaChat.LastReplyAsync(new OneReply(OrcaCli.Parse("{}")), "a1", CancellationToken.None));
    }
}
