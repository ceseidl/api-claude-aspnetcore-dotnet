using System.Runtime.CompilerServices;
using System.Net.ServerSentEvents;

namespace ChatApi;

public record AskRequest(string Question);

public static class ChatEndpoints
{
    public static void MapChat(this WebApplication app)
    {
        // The whole answer in one response (the first version).
        app.MapPost("/chat", async (AskRequest r, ClaudeChat chat,
            CancellationToken ct) =>
            new { answer = await chat.AskAsync(r.Question, ct) });

        // Token by token, as Server-Sent Events.
        app.MapGet("/chat/stream", (string q, ClaudeChat chat,
            CancellationToken ct) =>
            TypedResults.ServerSentEvents(chat.StreamAsync(q, ct), "token"));

        // Tool loop on the server, text and status streamed to the user.
        app.MapGet("/agent/stream", (string q, AgentLoop agent,
            CancellationToken ct) =>
            TypedResults.ServerSentEvents(Items(agent, q, ct)));
    }

    static async IAsyncEnumerable<SseItem<string>> Items(AgentLoop agent,
        string q, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var e in agent.RunAsync(q, "dana", ct))
            yield return new SseItem<string>(e.Text, e.Kind);
    }
}
