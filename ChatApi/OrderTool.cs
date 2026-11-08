using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic.Models.Messages;

namespace ChatApi;

public class ToolInputException(string message) : Exception(message);

public static partial class OrderTool
{
    public const string Name = "get_order";

    record Order(string Owner, string Status, string Eta);

    static readonly Dictionary<string, Order> Orders = new()
    {
        ["A-1042"] = new("dana", "shipped", "2026-10-25"),
        ["B-2001"] = new("lee", "processing", "2026-10-30"),
    };

    // What the model sees: name, description and the parameter schema.
    public static Tool Definition => new()
    {
        Name = Name,
        Description = "Looks up an order of the current user by its id.",
        InputSchema = new()
        {
            Properties = new Dictionary<string, JsonElement>
            {
                ["order_id"] = JsonSerializer.SerializeToElement(
                    new { type = "string", description = "e.g. A-1042" }),
            },
            Required = ["order_id"],
        },
    };

    [GeneratedRegex(@"^[A-Z]-\d{3,6}$")]
    private static partial Regex IdFormat();

    // The model's arguments are untrusted input, like a public API.
    public static string Run(string inputJson, string user)
    {
        using var doc = JsonDocument.Parse(inputJson);
        if (!doc.RootElement.TryGetProperty("order_id", out var p) ||
            p.ValueKind != JsonValueKind.String ||
            !IdFormat().IsMatch(p.GetString()!))
            throw new ToolInputException("order_id must look like A-1042");

        var id = p.GetString()!;
        if (!Orders.TryGetValue(id, out var order) || order.Owner != user)
            throw new ToolInputException($"order {id} not found");

        return JsonSerializer.Serialize(
            new { orderId = id, status = order.Status, eta = order.Eta });
    }
}
