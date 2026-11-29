# Fase 08b — Deploy e vitrine: Plano de Implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans para executar este plano tarefa a tarefa. Passos com checkbox (`- [ ]`).

**Goal:** publicar a demo de custo zero no Render + Neon e fazer do README a vitrine do portfólio, fechando a Fase 08.

**Architecture:** três mudanças de código pequenas e testáveis (`ForwardedHeaders` no Gateway, chave interna Gateway → Provider, aquecimento contra cold start), um Blueprint `render.yaml`, a publicação feita pelo dono das contas e a documentação de vitrine.

**Tech Stack:** .NET 10 (ASP.NET Core `ForwardedHeadersMiddleware`, `BackgroundService`), React 19 + Vitest, Render (web services Docker + Static Site), Neon (Postgres).

**Design:** [`deploy-design.md`](deploy-design.md)

## Global Constraints

- Ler [`backend.md`](../../architecture/backend.md) e [`frontend.md`](../../architecture/frontend.md) antes de cada tarefa da camada.
- TDD: toda regra nova nasce com teste vermelho → verde.
- Um commit por tarefa, em português, no imperativo, com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; `/revisar-padrao` antes de cada commit.
- Nenhum segredo no repositório: `render.yaml` só tem nomes de variável, valores gerados (`generateValue`) ou `sync: false`.
- Criar contas (Render, Neon), conectar o Blueprint e digitar chaves é feito **pelo usuário**; a implementação não cria conta nem digita segredo.
- Não subir o serviço `web` do compose na porta 8080 desta máquina.
- **Dois PRs:** PR 1 = Tasks 1–4 (código + `render.yaml`), mergeado antes do deploy, porque o Blueprint publica a partir do `master`; PR 2 = Tasks 5–6 (publicação conferida + vitrine), que fecha a Fase 08.

---

### Task 1: `ForwardedHeaders` no Gateway

**Files:**
- Create: `src/Gateway/Climato.Gateway.Api/Edge/ForwardedHeadersSetup.cs`
- Modify: `src/Gateway/Climato.Gateway.Api/DependencyInjection.cs`, `Program.cs`, `appsettings.json`
- Create test: `tests/Climato.Gateway.UnitTests/Api/Edge/ForwardedHeadersSetupTests.cs`

**Interfaces:**
- Produces: `ForwardedHeadersSetup.EnabledKey = "ForwardedHeaders:Enabled"`, `ForwardedHeadersSetup.Configure(ForwardedHeadersOptions)`.

- [x] **Step 1: Teste vermelho**

```csharp
using System.Net;
using Climato.Gateway.Api.Edge;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Climato.Gateway.UnitTests.Api.Edge;

public class ForwardedHeadersSetupTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("1.2.3.4, 203.0.113.7", "203.0.113.7")]
    public async Task Configure_IpDoProxy_UsaOUltimoHopEOProtocolo(string forwardedFor, string expectedIp)
    {
        var options = new ForwardedHeadersOptions();
        ForwardedHeadersSetup.Configure(options);
        HttpContext? seen = null;
        var middleware = new ForwardedHeadersMiddleware(
            context => { seen = context; return Task.CompletedTask; },
            NullLoggerFactory.Instance,
            Options.Create(options));
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        await middleware.Invoke(context);

        seen!.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(expectedIp));
        seen.Request.Scheme.ShouldBe("https");
    }
}
```

(O segundo caso é o cliente forjando `X-Forwarded-For: 1.2.3.4`: o proxy acrescenta o IP real à direita e só ele é usado.)

- [x] **Step 2: Rodar e ver falhar** — `dotnet test --solution Climato.slnx` → erro de compilação (`ForwardedHeadersSetup`). Depois de criar a classe vazia, o teste falha porque o padrão só confia em loopback (`10.0.0.1` é ignorado).

- [x] **Step 3: Implementação**

```csharp
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace Climato.Gateway.Api.Edge;

public static class ForwardedHeadersSetup
{
    public const string EnabledKey = "ForwardedHeaders:Enabled";

    public static void Configure(ForwardedHeadersOptions options)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    }
}
```

(No .NET 10 a lista de redes é `KnownIPNetworks`; se o SDK fixado ainda expuser só `KnownNetworks`, usar essa.)

`AddGatewayApi`: `services.Configure<ForwardedHeadersOptions>(ForwardedHeadersSetup.Configure);`.
`Program.cs`, **antes** de `UseSerilogRequestLogging` (o log e o rate limit precisam do IP já corrigido):

```csharp
if (app.Configuration.GetValue<bool>(ForwardedHeadersSetup.EnabledKey))
{
    app.UseForwardedHeaders();
}
```

`appsettings.json`: `"ForwardedHeaders": { "Enabled": false }`.

- [x] **Step 4: Rodar e ver passar** — `dotnet test --solution Climato.slnx`.

- [x] **Step 5: Conferência manual** — Gateway com `ForwardedHeaders__Enabled=true`: 11 logins com `-H "X-Forwarded-For: 198.51.100.1"` → 429 no 11º; mais um com `198.51.100.2` → 401 (outro IP, outro limite). Sem a flag, o header é ignorado (429 nos dois).

- [x] **Step 6: `/revisar-padrao` e commit** — `git commit -m "Usa o IP real do proxy no Gateway com ForwardedHeaders"`.

---

### Task 2: Chave interna Gateway → Provider

**Files:**
- Create: `src/Provider/Climato.Provider.Api/Security/InternalApiOptions.cs`, `Security/InternalApiKeyMiddleware.cs`
- Modify: `src/Provider/Climato.Provider.Api/DependencyInjection.cs`, `Program.cs`
- Create test: `tests/Climato.Provider.UnitTests/Api/Security/InternalApiKeyMiddlewareTests.cs`
- Modify: `src/Gateway/Climato.Gateway.Application/Options/ProviderOptions.cs`
- Create: `src/Gateway/Climato.Gateway.Infrastructure/Http/ProviderHttpClientSetup.cs`
- Modify: `src/Gateway/Climato.Gateway.Infrastructure/DependencyInjection.cs`
- Create test: `tests/Climato.Gateway.UnitTests/Infrastructure/Http/ProviderHttpClientSetupTests.cs`
- Modify: `docker-compose.yml`, `.env.example`

**Interfaces:**
- Produces: header `X-Internal-Key`; Provider `InternalApiOptions { string? Key }` (seção `InternalApi`); Gateway `ProviderOptions.ApiKey` (`Provider:ApiKey`), `ProviderOptions.ApiKeyHeader = "X-Internal-Key"`, `ProviderHttpClientSetup.Configure(HttpClient, ProviderOptions)`.

- [x] **Step 1: Testes vermelhos do Provider**

```csharp
using Climato.Provider.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Climato.Provider.UnitTests.Api.Security;

public class InternalApiKeyMiddlewareTests
{
    private const string Key = "chave-interna-de-teste-com-32-caracteres";
    private bool nextCalled;

    [Theory]
    [InlineData(null, "/weathers", null)]
    [InlineData(Key, "/weathers", Key)]
    [InlineData(Key, "/health/ready", null)]
    public async Task InvokeAsync_LiberaARequisicao(string? configuredKey, string path, string? sentKey)
    {
        var context = await InvokeAsync(configuredKey, path, sentKey);

        nextCalled.ShouldBeTrue();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("chave-errada")]
    public async Task InvokeAsync_ChaveAusenteOuErrada_Devolve401(string? sentKey)
    {
        var context = await InvokeAsync(Key, "/weathers", sentKey);

        nextCalled.ShouldBeFalse();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    private async Task<HttpContext> InvokeAsync(string? configuredKey, string path, string? sentKey)
    {
        var middleware = new InternalApiKeyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            Options.Create(new InternalApiOptions { Key = configuredKey }));
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider()
        };
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();

        if (sentKey != null)
        {
            context.Request.Headers[InternalApiOptions.HeaderName] = sentKey;
        }

        await middleware.InvokeAsync(context, context.RequestServices.GetRequiredService<IProblemDetailsService>());
        return context;
    }
}
```

- [x] **Step 2: Rodar e ver falhar** — erro de compilação.

- [x] **Step 3: Implementação do Provider**

`InternalApiOptions.cs`:

```csharp
namespace Climato.Provider.Api.Security;

public sealed class InternalApiOptions
{
    public const string SectionName = "InternalApi";
    public const string HeaderName = "X-Internal-Key";

    public string? Key { get; init; }
}
```

`InternalApiKeyMiddleware.cs`:

```csharp
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Climato.Provider.Api.Security;

public sealed class InternalApiKeyMiddleware
{
    private readonly RequestDelegate next;
    private readonly byte[]? expectedKey;

    public InternalApiKeyMiddleware(RequestDelegate next, IOptions<InternalApiOptions> options)
    {
        this.next = next;
        var key = options.Value.Key;
        expectedKey = string.IsNullOrEmpty(key) ? null : Encoding.UTF8.GetBytes(key);
    }

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetailsService)
    {
        if (expectedKey == null || context.Request.Path.StartsWithSegments("/health") || HasValidKey(context))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Chave interna inválida."
            }
        });
    }

    private bool HasValidKey(HttpContext context)
    {
        var received = Encoding.UTF8.GetBytes(context.Request.Headers[InternalApiOptions.HeaderName].ToString());
        return CryptographicOperations.FixedTimeEquals(received, expectedKey);
    }
}
```

`AddProviderApi`:

```csharp
services.AddOptions<InternalApiOptions>()
    .BindConfiguration(InternalApiOptions.SectionName)
    .Validate(options => string.IsNullOrEmpty(options.Key) || options.Key.Length >= 32,
        "InternalApi:Key deve ter pelo menos 32 caracteres.")
    .ValidateOnStart();
```

(Vazio = desligado: o compose passa `""` quando a variável não está no `.env`, por isso `Validate` em vez de `[MinLength]`.)

`Program.cs` do Provider: `app.UseMiddleware<InternalApiKeyMiddleware>();` depois de `UseHttpsRedirection`, antes de `MapControllers`.

- [x] **Step 4: Testes vermelhos do Gateway**

```csharp
using Climato.Gateway.Application.Options;
using Climato.Gateway.Infrastructure.Http;

namespace Climato.Gateway.UnitTests.Infrastructure.Http;

public class ProviderHttpClientSetupTests
{
    [Fact]
    public void Configure_ComChave_DefineABaseEOHeaderInterno()
    {
        var key = new string('k', 32);
        using var client = new HttpClient();

        ProviderHttpClientSetup.Configure(client, new ProviderOptions { BaseUrl = "http://provider/", ApiKey = key });

        client.BaseAddress.ShouldBe(new Uri("http://provider/"));
        client.DefaultRequestHeaders.GetValues(ProviderOptions.ApiKeyHeader).Single().ShouldBe(key);
    }

    [Fact]
    public void Configure_SemChave_NaoEnviaOHeader()
    {
        using var client = new HttpClient();

        ProviderHttpClientSetup.Configure(client, new ProviderOptions { BaseUrl = "http://provider/" });

        client.DefaultRequestHeaders.Contains(ProviderOptions.ApiKeyHeader).ShouldBeFalse();
    }
}
```

- [x] **Step 5: Rodar e ver falhar** — erro de compilação.

- [x] **Step 6: Implementação do Gateway**

`ProviderOptions`: `public const string ApiKeyHeader = "X-Internal-Key";` e `public string? ApiKey { get; init; }`; no registro, `.Validate(o => string.IsNullOrEmpty(o.ApiKey) || o.ApiKey.Length >= 32, "Provider:ApiKey deve ter pelo menos 32 caracteres.")`.

`ProviderHttpClientSetup.cs`:

```csharp
using Climato.Gateway.Application.Options;

namespace Climato.Gateway.Infrastructure.Http;

public static class ProviderHttpClientSetup
{
    public static void Configure(HttpClient client, ProviderOptions options)
    {
        client.BaseAddress = new Uri(options.BaseUrl);

        if (!string.IsNullOrEmpty(options.ApiKey))
        {
            client.DefaultRequestHeaders.Add(ProviderOptions.ApiKeyHeader, options.ApiKey);
        }
    }
}
```

`ConfigureProviderClient` passa a ser `ProviderHttpClientSetup.Configure(client, serviceProvider.GetRequiredService<IOptions<ProviderOptions>>().Value)` (vale para o client tipado e para o do health check).

`docker-compose.yml`: provider `InternalApi__Key: ${INTERNAL_API_KEY:-}`; gateway `Provider__ApiKey: ${INTERNAL_API_KEY:-}`. `.env.example`: `# Chave entre Gateway e Provider (≥ 32 caracteres). Vazio = desligada.` + `INTERNAL_API_KEY=`.

Run: `dotnet test --solution Climato.slnx` → verdes.

- [x] **Step 7: Conferência manual**
  - Ambiente `dotnet run` com `InternalApi__Key` no Provider e `Provider__ApiKey` igual no Gateway: Home e detalhe funcionam; `curl -sk "https://localhost:7002/weathers?cityName=Lima"` → 401 "Chave interna inválida."; `/health/ready` do Provider → 200.
  - Gateway com chave diferente: consulta de clima → 503.
  - Sem chave nos dois: tudo como antes.

- [x] **Step 8: `/revisar-padrao` e commit** — `git commit -m "Exige chave interna nas chamadas do Gateway ao Provider"`.

---

### Task 3: Aquecimento contra cold start

**Files:**
- Create: `src/Gateway/Climato.Gateway.Api/Startup/ProviderWarmup.cs`
- Modify: `src/Gateway/Climato.Gateway.Api/DependencyInjection.cs`
- Create test: `tests/Climato.Gateway.UnitTests/Api/Startup/ProviderWarmupTests.cs`
- Create: `web/src/services/health.js`, `web/src/services/health.test.js`, `web/src/hooks/useServerWarmup.js`, `web/src/hooks/useServerWarmup.test.js`
- Modify: `web/src/pages/SignIn.jsx`

**Interfaces:**
- Consumes: client nomeado `ProviderHealthCheck.HttpClientName` (já com a chave interna da Task 2).
- Produces: `ProviderWarmup.WarmUpAsync(int attempts, TimeSpan delay, CancellationToken) → Task<bool>`; web `pingServer()`, `useServerWarmup(delayMs = 3000) → boolean`.

(`BackgroundService` fica na Api: a Infrastructure não referencia `Microsoft.Extensions.Hosting`.)

- [x] **Step 1: Testes vermelhos do Gateway**

```csharp
using System.Net;
using Climato.Gateway.Api.Startup;
using Climato.Gateway.Infrastructure.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Climato.Gateway.UnitTests.Api.Startup;

public class ProviderWarmupTests
{
    private readonly CancellationToken cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WarmUpAsync_ProviderAcordaNaTerceira_DevolveTrueDepoisDeTresChamadas()
    {
        var handler = new SequenceHandler(
            new HttpRequestException("acordando"),
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            new HttpResponseMessage(HttpStatusCode.OK));
        var warmup = CreateWarmup(handler);

        var result = await warmup.WarmUpAsync(5, TimeSpan.Zero, cancellationToken);

        result.ShouldBeTrue();
        handler.Calls.ShouldBe(3);
        handler.LastPath.ShouldBe("/health/live");
    }

    [Fact]
    public async Task WarmUpAsync_ProviderNaoResponde_DevolveFalseSemLancar()
    {
        var handler = new SequenceHandler(new HttpRequestException("fora"));
        var warmup = CreateWarmup(handler);

        var result = await warmup.WarmUpAsync(3, TimeSpan.Zero, cancellationToken);

        result.ShouldBeFalse();
        handler.Calls.ShouldBe(3);
    }

    private static ProviderWarmup CreateWarmup(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ProviderHealthCheck.HttpClientName)
            .Returns(_ => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://provider/") });
        return new ProviderWarmup(factory, NullLogger<ProviderWarmup>.Instance);
    }

    private sealed class SequenceHandler(params object[] outcomes) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? LastPath { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var outcome = outcomes[Math.Min(Calls, outcomes.Length - 1)];
            Calls++;
            LastPath = request.RequestUri!.AbsolutePath;

            return outcome is Exception exception
                ? Task.FromException<HttpResponseMessage>(exception)
                : Task.FromResult((HttpResponseMessage)outcome);
        }
    }
}
```

- [x] **Step 2: Rodar e ver falhar** — erro de compilação.

- [x] **Step 3: Implementação do Gateway**

```csharp
using Climato.Gateway.Infrastructure.Http;

namespace Climato.Gateway.Api.Startup;

public sealed class ProviderWarmup : BackgroundService
{
    private const int Attempts = 6;
    private static readonly TimeSpan delayBetweenAttempts = TimeSpan.FromSeconds(15);

    private readonly IHttpClientFactory httpClientFactory;
    private readonly ILogger<ProviderWarmup> logger;

    public ProviderWarmup(IHttpClientFactory httpClientFactory, ILogger<ProviderWarmup> logger)
    {
        this.httpClientFactory = httpClientFactory;
        this.logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return WarmUpAsync(Attempts, delayBetweenAttempts, stoppingToken);
    }

    public async Task<bool> WarmUpAsync(int attempts, TimeSpan delay, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ProviderHealthCheck.HttpClientName);

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                using var response = await client.GetAsync("health/live", cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    logger.LogInformation("Provider respondeu ao aquecimento na tentativa {Attempt}.", attempt);
                    return true;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogDebug("Provider ainda não respondeu ao aquecimento (tentativa {Attempt}).", attempt);
            }

            if (attempt < attempts)
            {
                await Task.Delay(delay, cancellationToken);
            }
        }

        logger.LogWarning("Provider não respondeu ao aquecimento depois de {Attempts} tentativas.", attempts);
        return false;
    }
}
```

`AddGatewayApi`: `services.AddHostedService<ProviderWarmup>();`. Run: `dotnet test --solution Climato.slnx` → verdes.

- [x] **Step 4: Web — testes vermelhos**

`web/src/services/health.test.js`:

```js
import { describe, expect, it, vi } from "vitest";
import client from "./client";
import { pingServer } from "./health";

vi.mock("./client", () => ({ default: { get: vi.fn() } }));

describe("pingServer", () => {
  it("chama o health live do Gateway", async () => {
    client.get.mockResolvedValue({ data: "Healthy" });

    await pingServer();

    expect(client.get).toHaveBeenCalledWith("/health/live");
  });
});
```

`web/src/hooks/useServerWarmup.test.js`:

```js
import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { pingServer } from "../services/health";
import useServerWarmup from "./useServerWarmup";

vi.mock("../services/health", () => ({ pingServer: vi.fn() }));

describe("useServerWarmup", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("não avisa quando o servidor responde rápido", async () => {
    pingServer.mockResolvedValue();
    const { result } = renderHook(() => useServerWarmup(3000));

    await act(async () => vi.advanceTimersByTimeAsync(5000));

    expect(result.current).toBe(false);
  });

  it("avisa depois do atraso e some quando o servidor responde", async () => {
    let respond;
    pingServer.mockReturnValue(new Promise((resolve) => { respond = resolve; }));
    const { result } = renderHook(() => useServerWarmup(3000));

    await act(async () => vi.advanceTimersByTimeAsync(3000));
    expect(result.current).toBe(true);

    await act(async () => respond());
    expect(result.current).toBe(false);
  });

  it("some o aviso quando o ping falha", async () => {
    let fail;
    pingServer.mockReturnValue(new Promise((_, reject) => { fail = reject; }));
    const { result } = renderHook(() => useServerWarmup(3000));

    await act(async () => vi.advanceTimersByTimeAsync(3000));
    await act(async () => fail(new Error("fora")));

    expect(result.current).toBe(false);
  });
});
```

Run: `npm --prefix web test` → FAIL.

- [x] **Step 5: Web — implementação**

`services/health.js`:

```js
import client from "./client";

export const pingServer = async () => {
  await client.get("/health/live");
};
```

`hooks/useServerWarmup.js`:

```js
import { useEffect, useState } from "react";
import { pingServer } from "../services/health";

export default function useServerWarmup(delayMs = 3000) {
  const [isWaking, setIsWaking] = useState(false);

  useEffect(() => {
    let active = true;
    const timer = setTimeout(() => {
      if (active) {
        setIsWaking(true);
      }
    }, delayMs);

    pingServer()
      .catch(() => {})
      .finally(() => {
        clearTimeout(timer);
        if (active) {
          setIsWaking(false);
        }
      });

    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [delayMs]);

  return isWaking;
}
```

`SignIn.jsx`: `const isWaking = useServerWarmup();` e, entre o título e o `Form`:

```jsx
{isWaking && (
  <Alert type="info" showIcon message="Acordando o servidor… pode levar até um minuto." />
)}
```

Run: `npm --prefix web test`, `npm --prefix web run lint` → verdes.

- [x] **Step 6: Conferência manual**
  - Web com o Gateway parado: o aviso aparece em ~3 s; subir o Gateway → o aviso some sozinho.
  - Gateway subindo com o Provider parado: log `Warning` do aquecimento depois das tentativas, sem derrubar o Gateway; com o Provider no ar: `Information` na primeira tentativa.

- [x] **Step 7: `/revisar-padrao` e commit** — `git commit -m "Acorda o Gateway no login e o Provider na subida do Gateway"`.

---

### Task 4: Blueprint do Render e documentação de deploy

**Files:**
- Create: `render.yaml`
- Modify: `docs/runbook.md` (seção "Deploy (Render)"), `docs/architecture/backend.md`, `docs/architecture/frontend.md`, `docs/architecture/review-checklist.md` (se surgir regra nova), este plano

- [x] **Step 1: `render.yaml`**

```yaml
services:
  - type: web
    name: climato-provider
    runtime: docker
    plan: free
    region: oregon
    dockerfilePath: ./src/Provider/Climato.Provider.Api/Dockerfile
    dockerContext: .
    healthCheckPath: /health/live
    autoDeployTrigger: checksPass
    envVars:
      - key: PORT
        value: "8080"
      - key: ASPNETCORE_ENVIRONMENT
        value: Production
      - key: InternalApi__Key
        generateValue: true
      - key: OpenWeather__ApiKey
        sync: false
      - key: Pexels__ApiKey
        sync: false

  - type: web
    name: climato-gateway
    runtime: docker
    plan: free
    region: oregon
    dockerfilePath: ./src/Gateway/Climato.Gateway.Api/Dockerfile
    dockerContext: .
    healthCheckPath: /health/live
    autoDeployTrigger: checksPass
    envVars:
      - key: PORT
        value: "8080"
      - key: ASPNETCORE_ENVIRONMENT
        value: Production
      - key: ConnectionStrings__Climato
        sync: false
      - key: Jwt__SecretKey
        generateValue: true
      - key: Provider__BaseUrl
        value: https://climato-provider.onrender.com/
      - key: Provider__ApiKey
        fromService:
          type: web
          name: climato-provider
          envVarKey: InternalApi__Key
      - key: Cors__AllowedOrigins__0
        value: https://climato-web.onrender.com
      - key: Database__MigrateOnStartup
        value: "true"
      - key: Demo__Enabled
        value: "true"
      - key: ForwardedHeaders__Enabled
        value: "true"

  - type: web
    name: climato-web
    runtime: static
    rootDir: web
    buildCommand: npm ci && npm run build
    staticPublishPath: dist
    autoDeployTrigger: checksPass
    routes:
      - type: rewrite
        source: /*
        destination: /index.html
    envVars:
      - key: VITE_API_URL
        value: https://climato-gateway.onrender.com
      - key: VITE_DEMO_ENABLED
        value: "true"
```

(As URLs `*.onrender.com` dependem de os nomes estarem livres; se o Render acrescentar sufixo, a Task 5 corrige as três URLs e commita. O Neon fica na mesma região: AWS `us-west-2`.)

- [x] **Step 2: `runbook.md` — seção "Deploy (Render)"**: contas (Render com login do GitHub, Neon), criação do projeto Neon em `us-west-2`, conversão da connection string do Neon (URI `postgresql://user:senha@host/db?sslmode=require`) para o formato Npgsql (`Host=...;Database=...;Username=...;Password=...;SSL Mode=Require`, endpoint **direto**, sem `-pooler`, por causa das migrations), New → Blueprint, variáveis `sync: false` a preencher, limites do plano grátis (sono após 15 min, 750 h/mês, cold start), como ver logs e redeployar, onde fica cada URL.
- [x] **Step 3: `backend.md`** — `ForwardedHeaders` (quando ligar, por que `ForwardLimit = 1` e listas vazias), chave interna (`X-Internal-Key`, `/health` livre, desligada sem configuração), `ProviderWarmup`. **`frontend.md`** — aviso de cold start no login (`useServerWarmup`).
- [x] **Step 4: Verificação completa** — os comandos da seção Verificação do `CLAUDE.md` (`docker compose build` com `.env` temporário de build, apagado em seguida).
- [x] **Step 5: `/revisar-padrao`, commit e PR 1**

```bash
git add render.yaml docs
git commit -m "Adiciona o Blueprint do Render e documenta o deploy"
```

PR 1 (Tasks 1–4) → CI verde → merge no `master` (o usuário). A Fase 08 **não** é marcada ✅ neste PR.

---

### Task 5: Publicação e conferência da demo

Feita junto com o usuário; nenhuma conta ou chave é criada ou digitada pela implementação.

- [x] **Step 1 (usuário):** Neon — criar o projeto em AWS `us-west-2` (feito em `us-east-2`, ver notas de execução) e copiar a connection string **direta**.
- [x] **Step 2 (usuário):** Render — New → Blueprint → repositório `YudiKojima/Climato`, branch `master` → preencher `ConnectionStrings__Climato` (formato Npgsql, runbook), `OpenWeather__ApiKey` e `Pexels__ApiKey` → Apply.
- [x] **Step 3:** conferir as URLs que o Render deu aos três serviços; se diferirem das do `render.yaml`, corrigir as três (`Provider__BaseUrl`, `Cors__AllowedOrigins__0`, `VITE_API_URL`), commitar `Corrige as URLs do Render no Blueprint` e redeployar.
- [x] **Step 4: Conferência** (registrar resultados nas notas de execução):
  - `curl https://climato-gateway-2p5g.onrender.com/health/ready` → 200 `Healthy`.
  - `curl "https://climato-provider-2p5g.onrender.com/weathers?cityName=Lima"` → 401 "Chave interna inválida.".
  - Roteiro rápido do [roteiro de testes](../../roteiro-de-testes.md#r-roteiro-rápido-smoke-test) na URL do web.
  - IP real: esgotar o LIM-01 (11 logins → 429) a partir desta máquina e, em seguida, logar de outra rede (ex.: celular no 4G). Se o celular também receber 429, a entrada mais à direita do `X-Forwarded-For` é um nó de borda do Render, não o cliente: ajustar `ForwardedHeaders__ForwardLimit` no painel (2, depois conferir de novo) e registrar o valor final nas notas e no `backend.md`.
  - Cold start: deixar tudo parado > 15 min, abrir o login → aviso "Acordando o servidor…", login funciona e a primeira consulta de clima responde.
  - CORS: `curl -i -X OPTIONS https://climato-gateway-2p5g.onrender.com/cities -H "Origin: https://malicioso.example" -H "Access-Control-Request-Method: GET"` sem `Access-Control-Allow-Origin`.

---

### Task 6: Vitrine e fechamento da Fase 08

**Files:**
- Create: `docs/assets/screenshots/01-demo-fluxo.gif`, `docs/architecture/decisions/0007-deploy-render-neon.md`
- Modify: `README.md`, `docs/architecture/decisions/0003-deploy-gratuito.md` (só o status), `docs/architecture/decisions/README.md`, `docs/architecture/system-design.md`, `docs/roteiro-de-testes.md`, `docs/project-overview.md`, `docs/features/00-roteiro-portfolio/auditoria-inicial.md`, este plano

- [x] **Step 1: GIF** — com a demo no ar e a extensão Claude in Chrome conectada: gravar (gif_creator) login com "Entrar como demonstração" → busca "Lisboa" → detalhe com foto e previsão → alternar tema; salvar em `docs/assets/screenshots/01-demo-fluxo.gif` (alvo < 5 MB); o usuário aprova antes do commit.
- [x] **Step 2: ADR 0007** — "Deploy da demo no Render free + Neon": contexto (ADR 0003 deixava a escolha para a Fase 08), decisão (tabela de decisões do design), alternativas (Fly.io sem plano grátis, Cloud Run/Azure com cartão, Upstash, Vercel, ping externo), consequências (cold start e aquecimento, Provider público com chave interna, 750 h/mês). ADR 0003 → `Status: Substituído por 0007` (único campo alterado); índice do README dos ADRs atualizado.
- [x] **Step 3: README** — pitch; badge do CI; **link da demo** + "Entrar como demonstração" + avisos (dados compartilhados, primeira visita lenta); GIF; diagrama Mermaid do deploy; destaques técnicos com links (BFF + anticorrupção, resiliência e 503 rápido, cache, rate limit, JWT, observabilidade, testes + roteiro de testes, CI/CD); stack; como rodar (compose e runbook); próximos passos (backlog).
- [x] **Step 4: Demais docs** — `system-design.md` com a arquitetura publicada (Render + Neon, chave interna, aquecimento); seção "Deploy" do `roteiro-de-testes.md` com os casos da Task 5 (DEP-01…); `project-overview.md`: Fase 08 `✅ Concluída (AAAA-MM-DD)` com a 08b, Estado Atual com a demo, remover as pendências `[Fase 08] ForwardedHeaders` e a das duplicatas antigas (banco de produção nasce vazio); auditoria com A26 resolvida; nova pendência `[Backlog]`: aviso de cold start só no `SignIn` (o `SignUp` e quem já tem sessão abrindo `/p` não veem o aviso).
- [x] **Step 5: Verificação completa** (seção Verificação do `CLAUDE.md`) e notas de execução no fim deste plano.
- [x] **Step 6: `/revisar-padrao`, `/requesting-code-review` e commit final**

```bash
git add README.md docs
git commit -m "Publica a vitrine do Climato e fecha a Fase 08"
```

PR 2 → CI verde → merge.

---

## Notas de execução (2026-11-29)

**Desvios e correções durante a publicação** (cada um num PR curto, mergeado antes do seguinte)
- **Região (#20):** o projeto do Neon ficou em AWS us-east-2; os serviços foram para `region: ohio` no `render.yaml`, antes do Apply (a região não muda depois de criado).
- **Connection string do Neon:** formato Npgsql (`Host=…;Database=…;Username=…;Password=…;SSL Mode=Require;GSS Encryption Mode=Disable`), host sem `-pooler`. O `GSS Encryption Mode=Disable` evita a tentativa de Kerberos (a imagem `aspnet` não tem `libgssapi_krb5`). Documentado no runbook.
- **URLs com sufixo (#21):** os nomes `climato-*` já existiam no Render; as URLs reais têm `-2p5g` e foram corrigidas nas três referências do `render.yaml`.
- **IP real (#22):** com `X-Forwarded-For` + `ForwardLimit = 1`, 11 logins seguidos não deram 429 — o Render fica atrás da Cloudflare e só acrescenta entradas ao `X-Forwarded-For`, a última é um IP de borda que muda a cada requisição. O Gateway passou a ler o header configurável `ForwardedHeaders:ForwardedForHeaderName`, `CF-Connecting-IP` no Render.
- **Pexels (#23):** a foto não vinha — o handshake TLS com a Pexels a partir do Render passava de 2 s (chave correta; localmente < 1 s). Timeouts da Pexels configuráveis (`Pexels:AttemptTimeoutSeconds`/`TotalTimeoutSeconds`, 1–6 s, padrão 2/5) e 6 s/6 s no Render, dentro do orçamento (2 × 9 s + 6 s < 25 s). Depois do deploy: primeira consulta ~4 s, seguintes < 1 s.
- **ADR:** o 0003 ficou `Substituído por 0007` (só o status mudou); o 0007 registra as escolhas finais.

**Conferido na demo publicada** (`https://climato-web-2p5g.onrender.com`)
- Gateway `ready` 200; Provider direto sem chave → 401 "Chave interna inválida."; `health/live` do Provider 200.
- CORS: só a origem do web; web chamando o Gateway `-2p5g`; rota direta `/p/favorites` 200.
- Roteiro rápido: entrar como demonstração (4 cidades, temperatura nos cards), busca "Recife" (5 resultados com estado), detalhe de Porto com foto, 9 métricas e previsão de 5 dias, favoritar e ver em Favoritos, tema claro salvo, sair → `/signin`.
- Rate limit: 10× 401 e o 11º 429 (depois do #22); `traceparent` do cliente ignorado.
- Pendentes de conferência humana: login de outra rede logo após esgotar o limite (DEP-03) e cold start real após 15 min (DEP-07).

**Verificação final:** `dotnet test` 146/146, `npm test` 56/56 (o restante da verificação no PR).
