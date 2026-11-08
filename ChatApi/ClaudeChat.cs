using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Models.Messages;

namespace ChatApi;

public class ClaudeChat(AnthropicClient client, ChatOptions options)
{
    MessageCreateParams Request(string question) => new()
    {
        Model = options.Model,
        MaxTokens = 1024,
        Messages = [new UserMessageParam(question)],
    };

    public async Task<string> AskAsync(string question, CancellationToken ct)
    {
        var message = await client.Messages.Create(Request(question), ct);
        return string.Concat(message.Content
            .Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
    }

    public async IAsyncEnumerable<string> StreamAsync(string question,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var ev in client.Messages
            .CreateStreaming(Request(question), ct))
        {
            if (ev.TryPickContentBlockDelta(out var delta) &&
                delta.Delta.TryPickText(out var text))
                yield return text.Text;
        }
    }
}
