English | [Português](README.pt-BR.md)

# Claude API in ASP.NET Core: streaming and tool use in C#

An ASP.NET Core 10 API that talks to Claude with the official
`Anthropic` NuGet package (13.1.0): one endpoint that returns the whole
answer, one that streams it as Server-Sent Events, and an agent loop
that calls a C# tool (order lookup) with a round limit.

Everything in the tests, the traps and `outputs` runs against
`FakeClaude`, a SIMULATED Anthropic API (no model, no network, no
cost). The `ChatApi` itself calls the real API by default.

Article: https://ceseidl.com.br/en/artigos/api-claude-aspnet-core-streaming/

## Layout

- `ChatApi`: `POST /chat`, `GET /chat/stream`, `GET /agent/stream`,
  the agent loop and the order tool.
- `FakeClaude`: fake `POST /v1/messages` with streaming and tool use.
- `Chat.Tests`: 6 xUnit tests (first token arrives while the model is
  writing, client hang-up cancels the model stream, tool loop stops at
  the round limit, tool result reaches the answer, and more).
- `Probe`: shows when each piece of the answer reaches the client.
- `Gotchas`: three traps with "before" and "after": body logging that
  buffers the stream, a stream that ignores cancellation, a loop with
  no limit.
- `outputs`: the real outputs used in the article.

## Run

```bash
dotnet test
dotnet run --project FakeClaude
```

In another terminal, point the API at the fake server:

```bash
ANTHROPIC_BASE_URL=http://localhost:5199 ANTHROPIC_API_KEY=local-demo dotnet run --project ChatApi
dotnet run --project Probe -- sse "http://localhost:5100/chat/stream?q=What%20is%20streaming"
```

Traps: `dotnet run --project Gotchas -- buffering|cancel|loop before|after`.

To use the real API, set `ANTHROPIC_API_KEY` and leave
`ANTHROPIC_BASE_URL` unset. The real API was not called when this
repository was created.
