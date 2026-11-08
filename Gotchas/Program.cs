using System.Globalization;
using Anthropic;
using ChatApi;
using FakeClaude;
using Gotchas;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// usage: Gotchas <buffering|cancel|loop> <before|after>
var (trap, version) = (args[0], args[1]);
var before = version == "before";
const string Url = "http://localhost:5602";

var fake = FakeServer.Build("http://localhost:5601");
await fake.StartAsync();
var options = new ChatOptions
{
    BaseUrl = "http://localhost:5601",
    ApiKey = "local-demo",
    LogBodies = !(before && trap == "buffering"),
};
var api = ChatApp.Build(Url, options, null, app =>
{
    if (before && trap == "buffering") Variants.BufferedLogging(app);
    if (before && trap == "cancel")
    {
        var client = app.Services.GetRequiredService<AnthropicClient>();
        app.MapGet("/chat/stream-old", (string q) =>
            TypedResults.ServerSentEvents(Variants.StreamNoToken(client, q)));
    }
});
await api.StartAsync();
await Harness.WarmUp(Url);

switch (trap)
{
    case "buffering":
        await Harness.Buffering(Url);
        break;
    case "cancel":
        await Harness.Cancel(Url, before);
        break;
    case "loop":
        await Harness.Loop(api.Services.GetRequiredService<AnthropicClient>(),
            api.Services.GetRequiredService<AgentLoop>(), before);
        break;
}
await api.StopAsync();
await fake.StopAsync();
