# Runbook — Ambiente local

Dois jeitos de rodar: **Docker** (tudo de uma vez, recomendado para avaliar) ou **`dotnet run`** (desenvolvimento, seções 1–4).

## Docker (recomendado)

Pré-requisitos: Docker com Compose v2 e as chaves gratuitas da OpenWeather e da Pexels.

```bash
cp .env.example .env
# preencher OPENWEATHER_API_KEY, PEXELS_API_KEY, JWT_SECRET_KEY (≥ 32 caracteres) e POSTGRES_PASSWORD
docker compose up --build
```

| Serviço | URL |
|---|---|
| Web | `http://localhost:8080` |
| Gateway | `http://localhost:5001` (`/health/ready`) |
| Jaeger | `http://localhost:16686` (só com `--profile observability`) |

Provider, Postgres e Redis ficam só na rede interna do compose. As APIs rodam em `Production` (sem Scalar); o Gateway aplica as migrations na subida (`Database__MigrateOnStartup=true`). A primeira subida baixa imagens e compila tudo (alguns minutos).

- Zerar o banco: `docker compose down -v`.
- Faltou variável no `.env`: o compose para com "Defina … no .env".
- A URL do Gateway fica fixada no build do web: mudou a porta 5001, troque também o `VITE_API_URL` no `docker-compose.yml` e rode `docker compose build web`.
- **Logs e traces:** `docker compose logs -f gateway provider` mostra uma linha JSON por evento; `@tr` é o TraceId, o mesmo do header `X-Correlation-ID` da resposta do Gateway e do `traceId` dos erros. Para ver os traces, descomente `OTEL_EXPORTER_OTLP_ENDPOINT=http://jaeger:4317` no `.env` e rode `docker compose --profile observability up --build`; busque o TraceId em `http://localhost:16686`.
- Porta 8080 ocupada: troque o mapeamento do `web` no `docker-compose.yml` e a origem em `Cors__AllowedOrigins__0`.
- **Chave interna:** `INTERNAL_API_KEY` no `.env` (≥ 32 caracteres) liga a chave entre Gateway e Provider no compose, como no Render; vazia, fica desligada.
- **Demonstração:** o compose liga `Demo__Enabled` no Gateway e o build arg `VITE_DEMO_ENABLED` do web; o botão "Entrar como demonstração" aparece no login. Para desligar, troque os dois para `"false"` e rode `docker compose build web`.

## Pré-requisitos (`dotnet run`)

- .NET SDK 10 (versão fixada em `global.json`)
- Node.js 24 LTS
- PostgreSQL rodando em `localhost:5432`
- (Opcional) Redis em `localhost:6379` — sem ele o Provider usa cache em memória
- Certificado HTTPS de desenvolvimento confiável: `dotnet dev-certs https --trust`
- Chaves gratuitas da [OpenWeather](https://openweathermap.org/api) e da [Pexels](https://www.pexels.com/api/)

## 1. Ferramentas

```bash
dotnet tool restore
```

Instala o `dotnet-ef` na versão do `.config/dotnet-tools.json`.

## 2. Segredos (user-secrets)

Nada de segredo vai para o repositório. Configurar uma vez por máquina:

```bash
dotnet user-secrets set "ConnectionStrings:Climato" "Host=localhost;Port=5432;Database=climato;Username=postgres;Password=<sua senha>" --project src/Gateway/Climato.Gateway.Api
dotnet user-secrets set "Jwt:SecretKey" "$(openssl rand -base64 48)" --project src/Gateway/Climato.Gateway.Api
dotnet user-secrets set "OpenWeather:ApiKey" "<sua chave>" --project src/Provider/Climato.Provider.Api
dotnet user-secrets set "Pexels:ApiKey" "<sua chave>" --project src/Provider/Climato.Provider.Api
```

A `Jwt:SecretKey` precisa de pelo menos 32 caracteres; o comando acima gera uma aleatória sem exibi-la. Trocar a chave invalida os tokens emitidos.

Se faltar alguma, a API não sobe e informa qual chave está ausente. `Provider:BaseUrl`, `OpenWeather:BaseUrl` e `Pexels:BaseUrl` precisam terminar com `/` — os clients usam caminhos relativos.

Frontend: copiar `web/.env.example` para `web/.env` — **obrigatório**: sem `VITE_API_URL` as chamadas vão para `undefined/...`.

## 3. Banco de dados

No caminho `dotnet run` (`Development`), o banco `climato` é criado e migrado **automaticamente** quando o Gateway sobe. Fora de `Development` a migration só roda com `Database__MigrateOnStartup=true` (o compose já define). Para aplicar manualmente:

```bash
dotnet ef database update --project src/Gateway/Climato.Gateway.Infrastructure --startup-project src/Gateway/Climato.Gateway.Api
```

> A migration `HashSenhaUsuario` (Fase 02) **apaga os usuários existentes** (e as cidades deles): as senhas antigas estavam em texto puro e não podem ser convertidas. Basta cadastrar-se de novo.

### Criando uma migration

Mudou entidade ou configuration → nova migration no mesmo PR:

```bash
dotnet ef migrations add <NomeEmPascalCase> --project src/Gateway/Climato.Gateway.Infrastructure --startup-project src/Gateway/Climato.Gateway.Api --output-dir Data/Migrations
```

> Bancos `weather-app` criados antes da Fase 01 (script SQL) não são usados mais — podem ser apagados.

## 3a. Redis (opcional)

Sem `ConnectionStrings:Redis`, o Provider usa cache em memória (por processo). Para usar Redis:

```bash
docker run -d --name climato-redis -p 6379:6379 redis:7-alpine
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,abortConnect=false,connectTimeout=1000" --project src/Provider/Climato.Provider.Api
```

`abortConnect=false,connectTimeout=1000` evita que cada requisição espere 5 s quando o Redis cai: o Provider loga um warning e segue sem cache.

## 4. Subir a aplicação

Em três terminais:

```bash
dotnet run --project src/Provider/Climato.Provider.Api --launch-profile https
dotnet run --project src/Gateway/Climato.Gateway.Api --launch-profile https
npm --prefix web install && npm --prefix web run dev
```

| Serviço | URL | Documentação | Health |
|---|---|---|---|
| Provider | `https://localhost:7002` | `https://localhost:7002/scalar` | `/health/live` · `/health/ready` |
| Gateway | `https://localhost:7001` | `https://localhost:7001/scalar` | `/health/live` · `/health/ready` |
| Web | `http://localhost:5173` | — | — |

Visual Studio / Rider: abrir `Climato.slnx` e usar o perfil `https` de cada Api.

**Demonstração no `dotnet run`:** a demo vem desligada. Para testar, suba o Gateway com `Demo__Enabled=true` (variável de ambiente ou `appsettings.Development.json`) e acrescente `VITE_DEMO_ENABLED=true` no `web/.env` (reiniciar o `npm run dev`).

**Rate limiting:** `/auth/*` aceita 10 requisições por minuto por IP e a API, 120 por minuto por usuário (a demonstração, por usuário + IP) (429 depois). Testes manuais repetidos de login batem no limite; para aumentar localmente, `RateLimiting__AuthPermitLimit=100` / `RateLimiting__ApiPermitLimit=600` (ou a seção `RateLimiting` no `appsettings.Development.json`).

Em Development o console sai em texto, com o TraceId em cada linha. O nível vem de `Serilog:MinimumLevel`: uma seção `Logging` num `appsettings.Development.json` local não tem mais efeito.

## 5. Testes

```bash
dotnet test --solution Climato.slnx
npm --prefix web test
```

O primeiro roda os testes unitários de `tests/` (sem banco, Docker ou chaves); o segundo, os testes de lógica do web (Vitest, sem backend). O `global.json` usa o runner Microsoft.Testing.Platform; por isso o comando é `dotnet test --solution`/`--project` (o modo VSTest não é suportado pelo xUnit v3 no SDK 10).

## 6. Problemas comuns

| Sintoma | Causa |
|---|---|
| `OptionsValidationException: OpenWeather:ApiKey não configurada` | Faltou o user-secret do Provider (seção 2) |
| `ConnectionStrings:Climato não configurada` | Faltou o user-secret do Gateway |
| `OptionsValidationException: Jwt:SecretKey não configurada` | Faltou o user-secret do JWT (seção 2) |
| "Muitas requisições. Tente novamente em instantes." (429) | Limite do rate limiting atingido — esperar o `Retry-After` ou aumentar `RateLimiting:*` localmente (seção 4) |
| Botão de demonstração não aparece no login | `VITE_DEMO_ENABLED` diferente de `true` no `web/.env` (ou no build arg da imagem) |
| Front volta para o login logo após entrar | Token expirado ou chave do JWT trocada — entrar de novo |
| Erro de CORS no console do navegador | Origem do web fora de `Cors:AllowedOrigins` no `appsettings.json` do Gateway |
| Busca mostra "Serviço de clima indisponível" | Provider fora do ar, chave da OpenWeather inválida ou cota estourada — ver o log do Provider e `https://localhost:7001/health/ready` |
| Warning `Falha ao ler o cache de clima` no log do Provider | Redis configurado mas fora do ar — subir o container ou remover `ConnectionStrings:Redis` |
| `ERR_CERT_AUTHORITY_INVALID` no navegador | `dotnet dev-certs https --trust` e abrir `https://localhost:7001/scalar` uma vez |
| Render: `28P01: password authentication failed` no Gateway | Senha errada ou antiga em `ConnectionStrings__Climato` — copiar a senha atual do Neon (Roles), salvar a variável no Render e redeployar |
| `fail: Microsoft.EntityFrameworkCore.Database.Connection` no primeiro startup | Esperado: o banco `climato` ainda não existe; o Gateway o cria e aplica as migrations logo em seguida |
| `The SSL connection could not be established` no log do Gateway | Certificado de desenvolvimento não confiável — `dotnet dev-certs https --trust` (seção Pré-requisitos) |

## 7. Verificação antes de PR

Comandos na seção [Verificação do CLAUDE.md](../CLAUDE.md#verificação). Para conferir o comportamento à mão (telas, API, compose), use o [roteiro de testes](roteiro-de-testes.md): as seções afetadas pela mudança ou o roteiro rápido.

## 8. CI e proteção do `master`

O workflow `.github/workflows/ci.yml` roda em todo PR e push no `master`: **Backend (.NET)** (build + testes), **Web** (lint + testes + build) e **Imagens Docker** (`docker compose build`). Para impedir merge com CI ❌ (regra do `CLAUDE.md`), o dono do repositório ativa uma vez no GitHub: *Settings → Branches → Add branch ruleset* (ou *Branch protection rule*) para `master` → *Require status checks to pass* → marcar os três jobs.

## 9. Deploy (Render)

A demo pública roda no plano gratuito do **Render** (Gateway e Provider em Docker, web como Static Site) com o Postgres no **Neon**. Tudo está descrito no [`render.yaml`](../render.yaml) (Blueprint); nenhum segredo fica no repositório. Decisão: [ADR 0007](architecture/decisions/0007-deploy-render-neon.md) e [`deploy-design.md`](features/08-vitrine-deploy/deploy-design.md).

**Primeira publicação (uma vez):**

1. **Neon:** criar conta e um projeto na região **AWS us-east-2 (Ohio)**, a mesma dos serviços (`region: ohio` no `render.yaml`). Em *Connect*, desligar *Connection pooling* (as migrations precisam da conexão direta, sem `-pooler` no host) e copiar a URI, no formato `postgresql://USUARIO:SENHA@HOST/BANCO?sslmode=require`.
2. Converter a URI para o formato do Npgsql: `Host=HOST;Database=BANCO;Username=USUARIO;Password=SENHA;SSL Mode=Require;GSS Encryption Mode=Disable`. O `GSS Encryption Mode=Disable` evita que o Npgsql tente Kerberos (a imagem `aspnet` não tem `libgssapi_krb5`, e a tentativa gera o erro "Cannot load library libgssapi_krb5.so.2"); a senha é a do usuário no Neon (depois de um *Reset password*, atualizar a variável no Render).
3. **Render:** criar conta com o GitHub → *New → Blueprint* → repositório `YudiKojima/Climato`, branch `master`.
4. Preencher as variáveis marcadas como `sync: false`: `ConnectionStrings__Climato` (passo 2) no `climato-gateway`; `OpenWeather__ApiKey` e `Pexels__ApiKey` no `climato-provider`. `Jwt__SecretKey` e a chave interna (`InternalApi__Key` → `Provider__ApiKey`) são geradas pelo Render. *Apply*.
5. Conferir as URLs que o Render deu (`https://climato-*.onrender.com`). Se algum nome já estiver em uso e a URL tiver sufixo, corrigir no `render.yaml` as três referências (`Provider__BaseUrl`, `Cors__AllowedOrigins__0`, `VITE_API_URL`) e fazer merge no `master`.
6. Rodar o roteiro rápido e a seção "Deploy" do [roteiro de testes](roteiro-de-testes.md).

**Dia a dia:**

- Deploy automático a cada merge no `master`, **só depois do CI verde** (`autoDeployTrigger: checksPass`). Deploy manual: painel do serviço → *Manual Deploy*.
- Logs: painel do serviço → *Logs* (JSON, com `@tr` = correlation ID).
- Trocar um segredo: *Environment* do serviço → salvar → o Render redeploya.
- Migrations rodam na subida do Gateway (`Database__MigrateOnStartup=true`).

**Limites do plano gratuito:**

- Cada serviço dorme depois de **15 min sem tráfego** e leva até ~1 min para acordar. O login avisa "Acordando o servidor…" e o Gateway acorda o Provider ao subir.
- **750 horas/mês** somadas entre os serviços web: não manter os dois acordados com ping externo.
- IP real do visitante: o Gateway lê `CF-Connecting-IP` (`ForwardedHeaders__ForwardedForHeaderName` no `render.yaml`), escrito pela Cloudflare que fica na frente do Render. O `X-Forwarded-For` do Render não serve: ele só acrescenta IPs de borda, que mudam a cada requisição. Se o limite de login parar de segurar (11 logins seguidos sem 429), conferir esse header.
- Sem rede privada: o Gateway chama o Provider pela URL pública com o header `X-Internal-Key`; chamada direta ao Provider sem a chave → 401.
- O cache do Provider é em memória (sem Redis) e se perde quando o serviço dorme.
- A Pexels demora a responder ao handshake TLS vindo do Render (no local responde em < 1 s); por isso o `render.yaml` usa `Pexels__AttemptTimeoutSeconds=6` e `Pexels__TotalTimeoutSeconds=6` (uma tentativa de 6 s). Se mesmo assim a foto não vier (log "Falha ao buscar a imagem de … no Pexels"), a Pexels está recusando o IP do Render: o clima segue sem foto.
- Neon free: 100 horas de computação e 1 GB por projeto; o banco também suspende e acorda sozinho.
