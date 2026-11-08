[English](README.md) | Português

# API do Claude no ASP.NET Core: streaming e tool use em C#

Uma API ASP.NET Core 10 que conversa com o Claude pelo pacote oficial
`Anthropic` (13.1.0): um endpoint que devolve a resposta inteira, um
que faz streaming por Server-Sent Events e um laço de agente que chama
uma ferramenta em C# (consulta de pedido) com limite de rodadas.

Testes, armadilhas e `outputs` rodam contra o `FakeClaude`, uma API da
Anthropic SIMULADA (sem modelo, sem rede, sem custo). O `ChatApi` chama
a API real por padrão.

Artigo: https://ceseidl.com.br/artigos/api-claude-aspnet-core-streaming/

## Estrutura

- `ChatApi`: `POST /chat`, `GET /chat/stream`, `GET /agent/stream`.
- `FakeClaude`: `POST /v1/messages` falso, com streaming e tool use.
- `Chat.Tests`: 6 testes xUnit.
- `Probe`: mostra quando cada pedaço da resposta chega ao cliente.
- `Gotchas`: `buffering`, `cancel`, `loop`, cada uma com `before` e `after`.
- `outputs`: as saídas reais usadas no artigo.

## Rodar

```bash
dotnet test
dotnet run --project FakeClaude
```

Em outro terminal:

```bash
ANTHROPIC_BASE_URL=http://localhost:5199 ANTHROPIC_API_KEY=local-demo dotnet run --project ChatApi
```

A API real não foi chamada na criação deste repositório.
