using ChatApi;

// Real API by default. ANTHROPIC_BASE_URL points it at another server.
var options = new ChatOptions
{
    BaseUrl = Environment.GetEnvironmentVariable("ANTHROPIC_BASE_URL")
        ?? "https://api.anthropic.com",
    ApiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"),
};
ChatApp.Build("http://localhost:5100", options).Run();
