using System.Text.Json;
using System.Text.RegularExpressions;

namespace FakeClaude;

// SIMULATED Anthropic API. Same SSE events as the docs, canned content.
public static class FakeServer
{
    public static int TokenDelayMs = 150;
    public static int Requests;     // calls to POST /v1/messages
    public static int Deltas;       // text deltas written to clients
    public static int Aborted;      // streams the client cut short

    public const string Answer =
        "Streaming sends the answer in small pieces while the model " +
        "is still writing it, so the user sees the first words after " +
        "a fraction of a second.";

    public static void Reset() => Requests = Deltas = Aborted = 0;

    public static WebApplication Build(string url)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);
        var app = builder.Build();
        app.MapPost("/v1/messages", Messages);
        app.MapGet("/_stats", () => new { Requests, Deltas, Aborted });
        return app;
    }

    record Plan(string Text, string? Tool, string? ToolInput);

    static async Task Messages(HttpContext ctx)
    {
        using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
        Interlocked.Increment(ref Requests);
        var plan = Decide(doc.RootElement);
        var stream = doc.RootElement.TryGetProperty("stream", out var s)
            && s.GetBoolean();
        try
        {
            if (stream) await WriteStream(ctx, plan);
            else await WriteWhole(ctx, plan);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref Aborted);
        }
    }

    // The "model": canned decisions, never a real answer.
    static Plan Decide(JsonElement body)
    {
        var msgs = body.GetProperty("messages");
        var last = msgs[msgs.GetArrayLength() - 1];
        var toolName = body.TryGetProperty("tools", out var t)
            && t.GetArrayLength() > 0
            ? t[0].GetProperty("name").GetString() : null;
        if (last.GetProperty("content").ValueKind == JsonValueKind.Array)
        {
            foreach (var b in last.GetProperty("content").EnumerateArray())
            {
                if (b.GetProperty("type").GetString() != "tool_result")
                    continue;
                var error = b.TryGetProperty("is_error", out var e)
                    && e.GetBoolean();
                var text = b.GetProperty("content").ToString();
                if (error)   // simulated: this "model" retries forever
                    return new("The lookup failed. Trying again.",
                        toolName, PreviousInput(msgs));
                return new(Summarize(text), null, null);
            }
        }
        var ask = UserText(last);
        if (toolName is not null &&
            ask.Contains("order", StringComparison.OrdinalIgnoreCase))
        {
            var id = Regex.Match(ask, @"[A-Z]-\d+").Value;
            if (id == "") id = "A-1042";
            return new("Let me check that order.", toolName,
                $"{{\"order_id\": \"{id}\"}}");
        }
        return new(Answer, null, null);
    }

    static string UserText(JsonElement m)
    {
        var c = m.GetProperty("content");
        if (c.ValueKind == JsonValueKind.String) return c.GetString()!;
        return string.Join(" ", c.EnumerateArray()
            .Where(b => b.GetProperty("type").GetString() == "text")
            .Select(b => b.GetProperty("text").GetString()));
    }

    static string PreviousInput(JsonElement msgs)
    {
        for (var i = msgs.GetArrayLength() - 1; i >= 0; i--)
            if (msgs[i].GetProperty("role").GetString() == "assistant")
                foreach (var b in msgs[i].GetProperty("content")
                             .EnumerateArray())
                    if (b.GetProperty("type").GetString() == "tool_use")
                        return b.GetProperty("input").GetRawText();
        return "{}";
    }

    static string Summarize(string toolResult)
    {
        try
        {
            using var d = JsonDocument.Parse(toolResult);
            var r = d.RootElement;
            return $"Order {r.GetProperty("orderId").GetString()} is " +
                   $"{r.GetProperty("status").GetString()}. " +
                   $"Expected delivery: {r.GetProperty("eta").GetString()}.";
        }
        catch (Exception) { return "Here is what the tool returned."; }
    }

    public static IEnumerable<string> Pieces(string text) =>
        Regex.Matches(text, @"\S+\s*").Select(m => m.Value);

    static string J(string s) => JsonSerializer.Serialize(s, Plain);

    static readonly JsonSerializerOptions Plain = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder
            .UnsafeRelaxedJsonEscaping,
    };

    const string Usage = "{\"input_tokens\":25,\"output_tokens\":1}";

    static async Task WriteWhole(HttpContext ctx, Plan p)
    {
        var n = Pieces(p.Text).Count();
        await Task.Delay(n * TokenDelayMs, ctx.RequestAborted);
        var tool = p.Tool is null ? "" :
            $",{{\"type\":\"tool_use\",\"id\":\"toolu_fake_01\"," +
            $"\"name\":{J(p.Tool)},\"input\":{p.ToolInput}}}";
        var stop = p.Tool is null ? "end_turn" : "tool_use";
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsync(
            "{\"id\":\"msg_fake_01\",\"type\":\"message\"," +
            "\"role\":\"assistant\",\"model\":\"claude-sonnet-5-5\"," +
            $"\"content\":[{{\"type\":\"text\",\"text\":{J(p.Text)}}}" +
            $"{tool}],\"stop_reason\":\"{stop}\"," +
            $"\"stop_sequence\":null,\"usage\":{Usage}}}");
    }

    static async Task Send(HttpContext ctx, string name, string json)
    {
        await ctx.Response.WriteAsync(
            $"event: {name}\ndata: {json}\n\n", ctx.RequestAborted);
        await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
    }

    static async Task WriteStream(HttpContext ctx, Plan p)
    {
        ctx.Response.ContentType = "text/event-stream";
        ctx.Response.Headers.CacheControl = "no-cache";
        await Send(ctx, "message_start",
            "{\"type\":\"message_start\",\"message\":" +
            "{\"id\":\"msg_fake_01\"," +
            "\"type\":\"message\",\"role\":\"assistant\",\"content\":[]," +
            "\"model\":\"claude-sonnet-5-5\",\"stop_reason\":null," +
            $"\"stop_sequence\":null,\"usage\":{Usage}}}}}");
        await Send(ctx, "content_block_start",
            "{\"type\":\"content_block_start\",\"index\":0," +
            "\"content_block\":{\"type\":\"text\",\"text\":\"\"}}");
        await Send(ctx, "ping", "{\"type\":\"ping\"}");
        foreach (var piece in Pieces(p.Text))
        {
            await Task.Delay(TokenDelayMs, ctx.RequestAborted);
            await Send(ctx, "content_block_delta",
                "{\"type\":\"content_block_delta\",\"index\":0," +
                "\"delta\":{\"type\":\"text_delta\"," +
                $"\"text\":{J(piece)}}}}}");
            Interlocked.Increment(ref Deltas);
        }
        await Send(ctx, "content_block_stop",
            "{\"type\":\"content_block_stop\",\"index\":0}");
        if (p.Tool is not null)
        {
            await Send(ctx, "content_block_start",
                "{\"type\":\"content_block_start\",\"index\":1," +
                "\"content_block\":{\"type\":\"tool_use\"," +
                "\"id\":\"toolu_fake_01\"," +
                $"\"name\":{J(p.Tool)},\"input\":{{}}}}}}");
            var json = p.ToolInput!;
            var cut = json.Length / 2;
            foreach (var part in new[] { json[..cut], json[cut..] })
                await Send(ctx, "content_block_delta",
                    "{\"type\":\"content_block_delta\",\"index\":1," +
                    "\"delta\":{\"type\":\"input_json_delta\"," +
                    $"\"partial_json\":{J(part)}}}}}");
            await Send(ctx, "content_block_stop",
                "{\"type\":\"content_block_stop\",\"index\":1}");
        }
        var stop = p.Tool is null ? "end_turn" : "tool_use";
        await Send(ctx, "message_delta",
            "{\"type\":\"message_delta\",\"delta\":{\"stop_reason\":" +
            $"\"{stop}\",\"stop_sequence\":null}},\"usage\":" +
            "{\"output_tokens\":15}}");
        await Send(ctx, "message_stop", "{\"type\":\"message_stop\"}");
    }
}
