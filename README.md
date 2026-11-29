# Climato

[![CI](https://github.com/YudiKojima/Climato/actions/workflows/ci.yml/badge.svg)](https://github.com/YudiKojima/Climato/actions/workflows/ci.yml)

App de clima em **microsserviços .NET 10 + React 19**: pesquise uma cidade, veja o clima atual com uma foto dela ao fundo e a previsão de 5 dias, e guarde as suas favoritas.

Projeto criado na faculdade para praticar microsserviços e evoluído, fase a fase, como **portfólio de backend .NET**: segurança, resiliência, cache, testes, observabilidade, containers, CI e deploy.

## 🔗 Demo

**[climato-web-2p5g.onrender.com](https://climato-web-2p5g.onrender.com)** → clique em **Entrar como demonstração** (sem cadastro).

- Roda no plano gratuito do Render: depois de ~15 min sem uso os serviços dormem, e a **primeira visita pode levar até 1 minuto** (a tela avisa "Acordando o servidor…").
- Os dados da conta de demonstração são **compartilhados** entre visitantes.

![Entrar como demonstração, buscar Florianópolis, ver o clima com foto e a previsão de 5 dias e trocar para o tema claro](docs/assets/screenshots/01-demo-fluxo.gif)

## Arquitetura

```mermaid
flowchart LR
    user(["Visitante"]) --> web["Web<br/>React 19 + Ant Design"]
    web -- "HTTPS + JWT" --> gw
    subgraph Gateway["Climato.Gateway · BFF"]
        gw["Auth · histórico · favoritos<br/>rate limit · ProblemDetails"]
    end
    gw --> db[("PostgreSQL<br/>Neon")]
    gw -- "HTTP + resiliência<br/>chave interna · traceparent" --> pv
    subgraph Provider["Climato.Provider · anticorrupção"]
        pv["Clima · previsão · geocoding<br/>cache"]
    end
    pv --> ow["OpenWeather"]
    pv -- "opcional" --> px["Pexels"]
```

- **Gateway (BFF):** o único serviço que o front conhece. Usuários e JWT, histórico de cidades e favoritos por usuário (EF Core + PostgreSQL), rate limiting e erros em `ProblemDetails`.
- **Provider (camada anticorrupção):** o único que conhece OpenWeather e Pexels; devolve contratos próprios e cacheia as respostas (Redis no compose, memória na demo).
- **Web:** SPA React com tema próprio claro/escuro, skeletons, estados de erro com código de correlação.

Detalhes em [`system-design.md`](docs/architecture/system-design.md) · deploy em [ADR 0007](docs/architecture/decisions/0007-deploy-render-neon.md).

## Destaques técnicos

| Tema | O que tem | Onde ler |
|---|---|---|
| **Segurança** | Senha com PBKDF2, JWT, recurso de outro usuário responde 404, rate limit por IP (login) e por usuário (API), chave interna entre serviços, `traceparent` do cliente ignorado | [`backend.md`](docs/architecture/backend.md#rate-limiting-gateway) · [ADR 0006](docs/architecture/decisions/0006-jwt-localstorage-sem-refresh.md) |
| **Resiliência** | `Microsoft.Extensions.Http.Resilience` com timeouts escalonados, retentativa só de falha de transporte, circuit breaker; dependência fora vira **503 em até 5 s**; foto opcional não derruba a resposta | [`backend.md` — Comunicação HTTP](docs/architecture/backend.md#comunicação-http) |
| **Cache** | `IDistributedCache` (Redis ou memória) com chave normalizada e TTL por uso; cards da Home sem foto para poupar a cota da Pexels | [`backend.md` — Cache](docs/architecture/backend.md#cache-provider) |
| **Erros** | `ProblemDetails` em português em todo erro, 400 sem mensagens internas do .NET, `X-Correlation-ID` = TraceId | [`backend.md` — Erros](docs/architecture/backend.md#erros) |
| **Observabilidade** | Serilog em JSON, OpenTelemetry (ASP.NET Core, HttpClient, Npgsql) com Jaeger no compose, mesmo TraceId nos dois serviços | [`backend.md` — Observabilidade](docs/architecture/backend.md#observabilidade) |
| **Testes** | TDD desde a Fase 04: ~146 testes unitários (.NET, xUnit v3 + NSubstitute + Shouldly) e ~56 no web (Vitest), mais um roteiro manual com ~65 casos | [roteiro de testes](docs/roteiro-de-testes.md) |
| **Containers e CI/CD** | Dockerfiles multi-stage, `docker compose` com 5 serviços, GitHub Actions em todo PR, deploy automático no Render só com CI verde | [runbook](docs/runbook.md) · [`render.yaml`](render.yaml) |
| **Processo** | Cada fase com design, plano, revisão de padrões e code review; decisões em ADRs | [`project-overview.md`](docs/project-overview.md) · [ADRs](docs/architecture/decisions/) |

## Stack

**Backend:** .NET 10 · ASP.NET Core Web API · EF Core 10 + Npgsql · Mapster · FluentValidation · Microsoft.Extensions.Http.Resilience · Serilog · OpenTelemetry
**Frontend:** React 19 · Vite · Ant Design 5 · Recharts · axios
**Infra:** Docker · Docker Compose · PostgreSQL · Redis · Jaeger · GitHub Actions · Render · Neon
**Testes:** xUnit v3 · Shouldly · NSubstitute · Vitest · Testing Library

## Como rodar

Com Docker (precisa das chaves gratuitas da [OpenWeather](https://openweathermap.org/api) e da [Pexels](https://www.pexels.com/api/)):

```bash
cp .env.example .env   # preencher as chaves, JWT_SECRET_KEY e POSTGRES_PASSWORD
docker compose up --build
```

Web em `http://localhost:8080`, Gateway em `http://localhost:5001`. Sem Docker (`dotnet run` + `npm run dev`) e detalhes: [runbook](docs/runbook.md).

## Testes

```bash
dotnet test --solution Climato.slnx
npm --prefix web test
```

Os mesmos comandos, mais lint e builds, rodam no CI em todo PR. Para conferir o sistema montado: [roteiro de testes](docs/roteiro-de-testes.md).

## Próximos passos

Testes de integração (WebApplicationFactory + Testcontainers + WireMock, [plano pronto](docs/features/04-testes/integracao-plan.md)), índice único no histórico de cidades, homônimos por coordenadas e as demais [pendências](docs/project-overview.md#pendências-futuras).

## Documentação

[`docs/README.md`](docs/README.md) — arquitetura, decisões (ADRs), fases e roteiro.
