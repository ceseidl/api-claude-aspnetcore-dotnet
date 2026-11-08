using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace ChatApi;

public record ChatEvent(string Kind, string Text);

public class AgentLoop(AnthropicClient client, ChatOptions options)
{
    class Call(string id, string name)
    {
        public string Id = id, Name = name;
        public StringBuilder Json = new();
    }

    public async IAsyncEnumerable<ChatEvent> RunAsync(string question,
        string user, [EnumeratorCancellation] CancellationToken ct)
    {
        List<MessageParam> history =
            [new UserMessageParam(question)];

        for (var round = 1; round <= options.MaxToolRounds; round++)
        {
            var calls = new Dictionary<long, Call>();
            var said = new StringBuilder();

            await foreach (var ev in client.Messages.CreateStreaming(
                Request(history), ct))
            {
                if (ev.TryPickContentBlockStart(out var start) &&
                    start.ContentBlock.TryPickToolUse(out var use))
                    calls[start.Index] = new(use.ID, use.Name);
                else if (ev.TryPickContentBlockDelta(out var delta))
                {
                    if (delta.Delta.TryPickText(out var text))
                    {
                        said.Append(text.Text);
                        yield return new("token", text.Text);
                    }
                    else if (delta.Delta.TryPickInputJson(out var json))
                        calls[delta.Index].Json.Append(json.PartialJson);
                }
            }

            if (calls.Count == 0)
            {
                yield return new("done", "");
                yield break;
            }

            List<ContentBlockParam> assistant = [], results = [];
            if (said.Length > 0)
                assistant.Add(new TextBlockParam { Text = said.ToString() });
            foreach (var call in calls.Values)
            {
                var input = call.Json.ToString();
                yield return new("status", $"calling {call.Name}...");
                assistant.Add(new ToolUseBlockParam
                {
                    ID = call.Id,
                    Name = call.Name,
                    Input = JsonSerializer
                        .Deserialize<Dictionary<string, JsonElement>>(input)!,
                });
                results.Add(Execute(call, input, user));
            }
            history.Add(new AssistantMessageParam(assistant));
            history.Add(new UserMessageParam(results));
        }

        yield return new("error",
            $"stopped after {options.MaxToolRounds} tool rounds");
    }

    // A failing tool becomes a tool_result with is_error, never silence.
    static ToolResultBlockParam Execute(Call call, string input, string user)
    {
        try
        {
            return new()
            {
                ToolUseID = call.Id,
                Content = OrderTool.Run(input, user),
            };
        }
        catch (Exception e) when (e is ToolInputException or JsonException)
        {
            return new()
            {
                ToolUseID = call.Id,
                Content = e.Message,
                IsError = true,
            };
        }
    }

    MessageCreateParams Request(List<MessageParam> history) => new()
    {
        Model = options.Model,
        MaxTokens = 1024,
        Tools = [OrderTool.Definition],
        Messages = history,
    };
}
