using FakeClaude;

// SIMULATED Anthropic API: no model, no network, no cost.
var url = args.Length > 0 ? args[0] : "http://localhost:5199";
var app = FakeServer.Build(url);
Console.WriteLine("SIMULATED Anthropic API (fake server, no real model)");
Console.WriteLine($"Listening on {url}  POST /v1/messages");
app.Run();
