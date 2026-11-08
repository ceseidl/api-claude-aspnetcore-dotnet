using System.Diagnostics;
using ChatApi;
using Microsoft.AspNetCore.Builder;
using FakeClaude;

namespace Chat.Tests;

// Real HTTP between the test, ChatApi and the SIMULATED Anthropic server.
public class ChatFixture : IAsyncLifetime
{
    public const string Url = "http://localhost:5702";
    WebApplication? fake, api;

    public async Task InitializeAsync()
    {
        fake = FakeServer.Build("http://localhost:5701");
        await fake.StartAsync();
        api = ChatApp.Build(Url, new ChatOptions
        {
            BaseUrl = "http://localhost:5701",
            ApiKey = "local-demo",
        });
        await api.StartAsync();
        using var http = new HttpClient();         // warm up the JIT
        FakeServer.TokenDelayMs = 1;
        await http.GetStringAsync($"{Url}/chat/stream?q=warm");
        await http.GetStringAsync($"{Url}/agent/stream?q=order%20A-1042");
    }

    public async Task DisposeAsync()
    {
        await api!.StopAsync();
        await fake!.StopAsync();
    }
}

public class ChatTests : IClassFixture<ChatFixture>
{
    const string Url = ChatFixture.Url;

    public ChatTests(ChatFixture _) => FakeServer.Reset();

    static async Task<List<string>> ReadAll(string path)
    {
        using var http = new HttpClient();
        var body = await http.GetStringAsync(Url + path);
        return body.Split('\n').Where(l => l.StartsWith("data: "))
            .Select(l => l[6..]).ToList();
    }

    [Fact]
    public async Task First_token_arrives_while_the_model_is_writing()
    {
        FakeServer.TokenDelayMs = 100;
        var clock = Stopwatch.StartNew();
        using var http = new HttpClient();
        using var response = await http.GetAsync($"{Url}/chat/stream?q=hi",
            HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(
            await response.Content.ReadAsStreamAsync());
        TimeSpan? first = null;
        while (await reader.ReadLineAsync() is { } line)
            if (line.StartsWith("data: ")) first ??= clock.Elapsed;

        Assert.True(first < clock.Elapsed / 2,
            $"first token at {first}, stream ended at {clock.Elapsed}");
    }

    [Fact]
    public async Task Client_hangup_cancels_the_model_stream()
    {
        FakeServer.TokenDelayMs = 100;
        var total = FakeServer.Pieces(FakeServer.Answer).Count();
        using var http = new HttpClient(
            new SocketsHttpHandler { MaxResponseDrainSize = 0 });
        using var response = await http.GetAsync($"{Url}/chat/stream?q=hi",
            HttpCompletionOption.ResponseHeadersRead);
        using (var reader = new StreamReader(
            await response.Content.ReadAsStreamAsync()))
            for (var seen = 0; seen < 3;)
                if ((await reader.ReadLineAsync())!.StartsWith("data: "))
                    seen++;
        response.Dispose();

        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.Equal(1, FakeServer.Aborted);
        Assert.True(FakeServer.Deltas < total / 2);
    }

    [Fact]
    public async Task Tool_loop_stops_at_the_round_limit()
    {
        FakeServer.TokenDelayMs = 5;
        var events = await ReadAll("/agent/stream?q=order%20X-9999");

        Assert.Equal(5, FakeServer.Requests);
        Assert.Contains("stopped after 5 tool rounds", events.Last());
    }

    [Fact]
    public async Task Tool_result_reaches_the_answer()
    {
        FakeServer.TokenDelayMs = 5;
        var events = await ReadAll("/agent/stream?q=order%20A-1042");

        Assert.Contains("calling get_order...", events);
        Assert.Contains(events, e => e.StartsWith("shipped"));
        Assert.Equal(2, FakeServer.Requests);
    }

    [Fact]
    public void Order_of_another_user_is_not_found()
    {
        var e = Assert.Throws<ToolInputException>(
            () => OrderTool.Run("{\"order_id\":\"B-2001\"}", "dana"));

        Assert.Equal("order B-2001 not found", e.Message);
    }

    [Fact]
    public void Malformed_order_id_is_rejected()
    {
        Assert.Throws<ToolInputException>(
            () => OrderTool.Run("{\"order_id\":\"A-1042; x\"}", "dana"));
    }
}
