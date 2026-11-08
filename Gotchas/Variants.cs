using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ChatApi;

namespace Gotchas;

// The first versions I wrote. Each one has a real problem.
public static class Variants
{
    // Trap 1: body logging that captures EVERY response, streams too.
    public static void BufferedLogging(WebApplication app) =>
        app.Use(async (ctx, next) =>
        {
            var original = ctx.Response.Body;
            await using var buffer = new MemoryStream();
            ctx.Response.Body = buffer;
            await next();
            buffer.Position = 0;
            await buffer.CopyToAsync(original);
            ctx.Response.Body = original;
        });

    // Trap 2: the request token never reaches the call to the model.
    public static async IAsyncEnumerable<string> StreamNoToken(
        AnthropicClient client, string question)
    {
        MessageCreateParams request = new()
        {
            Model = "claude-sonnet-5-5",
            MaxTokens = 1024,
            Messages = [new UserMessageParam(question)],
        };
        await foreach (var ev in client.Messages.CreateStreaming(request))
        {
            if (ev.TryPickContentBlockDelta(out var delta) &&
                delta.Delta.TryPickText(out var text))
                yield return text.Text;
        }
    }

    // Trap 3: keep going while the model asks for a tool. No limit.
    public static async Task UnlimitedLoop(AnthropicClient client,
        string question, CancellationToken ct)
    {
        List<MessageParam> history = [new UserMessageParam(question)];
        while (true)
        {
            var message = await client.Messages.Create(new MessageCreateParams
            {
                Model = "claude-sonnet-5-5",
                MaxTokens = 1024,
                Tools = [OrderTool.Definition],
                Messages = history,
            }, ct);

            var uses = message.Content.Select(b => b.Value)
                .OfType<ToolUseBlock>().ToList();
            if (uses.Count == 0) return;

            List<ContentBlockParam> assistant = [], results = [];
            foreach (var use in uses)
            {
                assistant.Add(new ToolUseBlockParam
                {
                    ID = use.ID, Name = use.Name, Input = use.Input,
                });
                results.Add(Run(use));
            }
            history.Add(new AssistantMessageParam(assistant));
            history.Add(new UserMessageParam(results));
        }
    }

    static ToolResultBlockParam Run(ToolUseBlock use)
    {
        try
        {
            var json = JsonSerializer.Serialize(use.Input);
            return new()
            {
                ToolUseID = use.ID,
                Content = OrderTool.Run(json, "dana"),
            };
        }
        catch (ToolInputException e)
        {
            return new()
            {
                ToolUseID = use.ID,
                Content = e.Message,
                IsError = true,
            };
        }
    }
}
