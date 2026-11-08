using Anthropic;

namespace ChatApi;

public static class ChatApp
{
    public static WebApplication Build(
        string url, ChatOptions options,
        Action<WebApplicationBuilder>? services = null,
        Action<WebApplication>? pipeline = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);

        // One client for the whole app, reusing connections.
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(_ => new AnthropicClient
        {
            BaseUrl = options.BaseUrl,
            ApiKey = options.ApiKey,
        });
        builder.Services.AddSingleton<ClaudeChat>();
        builder.Services.AddSingleton<AgentLoop>();
        services?.Invoke(builder);

        var app = builder.Build();
        if (options.LogBodies) app.UseBodyLogging();
        pipeline?.Invoke(app);
        app.MapChat();
        return app;
    }
}
