namespace ChatApi;

public class ChatOptions
{
    public string BaseUrl { get; set; } = "https://api.anthropic.com";
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "claude-sonnet-5-5";
    public int MaxToolRounds { get; set; } = 5;
    public bool LogBodies { get; set; } = true;
}
