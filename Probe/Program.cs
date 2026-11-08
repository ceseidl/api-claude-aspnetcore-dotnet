using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Shows WHEN the answer reaches the client.
//   Probe whole <url> "<question>"   one POST, one JSON answer
//   Probe sse <url>                  an SSE stream, event by event
using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
var clock = Stopwatch.StartNew();

if (args[0] == "whole")
{
    var reply = await http.PostAsJsonAsync(args[1],
        new { question = args[2] });
    var body = await reply.Content.ReadAsStringAsync();
    Console.WriteLine($"+{clock.Elapsed.TotalSeconds:0.0} s  whole answer");
    Console.WriteLine(body);
    return;
}

using var response = await http.GetAsync(args[1],
    HttpCompletionOption.ResponseHeadersRead);
using var reader = new StreamReader(
    await response.Content.ReadAsStreamAsync());

int count = 0, run = 0;
double first = 0, last = 0;
string kind = "";
while (await reader.ReadLineAsync() is { } line)
{
    if (line.StartsWith("event: ")) kind = line[7..];
    if (!line.StartsWith("data: ")) continue;
    count++;
    last = clock.Elapsed.TotalSeconds;
    if (count == 1) first = last;
    var data = line[6..].Trim();
    run = kind == "token" ? run + 1 : 0;     // consecutive tokens
    if (run > 2)
    {
        if (run == 3) Console.WriteLine("...");
        continue;
    }
    Console.WriteLine($"+{last:0.0} s  {kind,-6} {data}");
}
Console.WriteLine(
    $"events: {count} | first: {first:0.0} s | last: {last:0.0} s");
