using System.Diagnostics;
using Anthropic;
using ChatApi;
using FakeClaude;

namespace Gotchas;

// Measures what the viewer sees. Real HTTP, simulated model.
public static class Harness
{
    // The first request pays for JIT and startup. Do it before measuring.
    public static async Task WarmUp(string api)
    {
        FakeServer.TokenDelayMs = 1;
        using var http = new HttpClient();
        await http.GetStringAsync($"{api}/chat/stream?q=warm");
        await http.GetStringAsync($"{api}/agent/stream?q=order%20A-1042");
        FakeServer.TokenDelayMs = 150;
        FakeServer.Reset();
    }

    public static async Task Buffering(string api)
    {
        Console.WriteLine("GET /chat/stream");
        var clock = Stopwatch.StartNew();
        using var http = new HttpClient();
        using var response = await http.GetAsync($"{api}/chat/stream?q=hi",
            HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(
            await response.Content.ReadAsStreamAsync());
        int count = 0;
        double first = 0, last = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            if (!line.StartsWith("data: ")) continue;
            last = clock.Elapsed.TotalSeconds;
            if (++count == 1) first = last;
        }
        Console.WriteLine(
            $"events: {count} | first: {first:0.0} s | last: {last:0.0} s");
    }

    public static async Task Cancel(string api, bool before)
    {
        var total = FakeServer.Pieces(FakeServer.Answer).Count();
        var path = before ? "stream-old" : "stream";
        // A browser tab just closes the socket: do not drain the response.
        using var http = new HttpClient(
            new SocketsHttpHandler { MaxResponseDrainSize = 0 });
        using var response = await http.GetAsync($"{api}/chat/{path}?q=hi",
            HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(
            await response.Content.ReadAsStreamAsync());
        for (var seen = 0; seen < 3;)
            if ((await reader.ReadLineAsync())!.StartsWith("data: ")) seen++;
        Console.WriteLine("client hangs up after 3 events");
        reader.Dispose();
        response.Dispose();
        await Task.Delay(TimeSpan.FromSeconds(6));
        Console.WriteLine(
            $"model deltas generated: {FakeServer.Deltas} of {total}");
        Console.WriteLine($"model streams cancelled: {FakeServer.Aborted}");
    }

    public static async Task Loop(AnthropicClient client, AgentLoop agent,
        bool before)
    {
        FakeServer.TokenDelayMs = 2;
        Console.WriteLine("tool keeps failing (order X-9999)");
        var question = "Where is my order X-9999?";
        if (before)
        {
            using var cts = new CancellationTokenSource(
                TimeSpan.FromSeconds(2));
            try { await Variants.UnlimitedLoop(client, question, cts.Token); }
            catch (OperationCanceledException) { }
            Console.WriteLine("loop still running after 2 s: stopped");
            Console.WriteLine($"model calls: {FakeServer.Requests}");
            return;
        }
        string kind = "", text = "";
        await foreach (var e in agent.RunAsync(question, "dana", default))
            (kind, text) = (e.Kind, e.Text);
        Console.WriteLine($"model calls: {FakeServer.Requests}");
        Console.WriteLine($"last event: {kind} - {text}");
    }
}
