# Design — Fase 08b: Deploy e vitrine

**Data:** 2026-11-29
**Fase:** 08 (bloco **b** de 2; a **08a**, endurecimento, foi concluída em 2026-11-08)
**Status:** Aprovado
**Base:** [roteiro](../00-roteiro-portfolio/design.md#08--vitrine-e-deploy) · [ADR 0003](../../architecture/decisions/0003-deploy-gratuito.md) · [`endurecimento-design.md`](endurecimento-design.md) · pendência `[Fase 08] ForwardedHeaders` do [`project-overview.md`](../../project-overview.md#pendências-futuras) · auditoria A26
**Branch:** `dev/vitrine-deploy`

---

## Objetivo

Publicar uma demo de custo zero com link no README e transformar o README na vitrine do portfólio (A26). Fecha a Fase 08 e o roteiro.

**Fora do escopo (backlog):** domínio próprio, monitoramento externo, Redis gerenciado, itens já listados no backlog do `project-overview.md`.

## Decisões

| Tema | Decisão | Alternativa descartada |
|---|---|---|
| APIs | Gateway e Provider como web services Docker no **Render free** | Fly.io (sem plano gratuito para contas novas desde 2024); Cloud Run e Azure Container Apps (exigem cartão e cuidado com billing) |
| Banco | **Neon free** (Postgres serverless) | Postgres do Render free (expira em 30 dias) |
| Cache | Cache **em memória** do Provider (fallback que já existe) | Upstash Redis (mais uma conta e um segredo; o Redis continua no compose para mostrar a integração) |
| Web | **Static Site do Render**, no mesmo `render.yaml` | Vercel (segunda plataforma e segunda configuração) |
| Deploy | Blueprint `render.yaml` versionado; deploy automático no `master` **só com o CI verde** (`autoDeployTrigger: checksPass`) | Deploy manual; GitHub Action chamando deploy hook |
| Cold start | **Aquecimento em cadeia**: o login acorda o Gateway e o Gateway acorda o Provider | Ping externo a cada 14 min (2 serviços 24/7 ≈ 1.440 h > 750 h gratuitas por mês); só avisar no README |
| GIF | Gravado pela extensão Claude in Chrome com a demo no ar | Gravação manual; só screenshots |

## Componentes

### 1. Infraestrutura (`render.yaml`)
- `climato-gateway` e `climato-provider`: `runtime: docker`, plano `free`, `dockerfilePath`/`dockerContext` dos Dockerfiles atuais, `healthCheckPath: /health/live`, `PORT=8080`, `ASPNETCORE_ENVIRONMENT=Production`.
- `climato-web`: Static Site, `buildCommand: npm ci && npm run build` em `web/`, `rootDir: web` + `staticPublishPath: dist`, rewrite `/* → /index.html`, build vars `VITE_API_URL` (URL pública do Gateway) e `VITE_DEMO_ENABLED=true`.
- Gateway: `Database__MigrateOnStartup=true`, `Demo__Enabled=true`, `Cors__AllowedOrigins__0` (URL do web), `Provider__BaseUrl` (URL pública do Provider), `ForwardedHeaders__Enabled=true`.
- Segredos: `Jwt__SecretKey` com `generateValue: true`; a chave interna é gerada no Provider (`InternalApi__Key`, `generateValue: true`) e copiada para o Gateway (`Provider__ApiKey`, `fromService` + `envVarKey`); `ConnectionStrings__Climato` (Neon), `OpenWeather__ApiKey` e `Pexels__ApiKey` com `sync: false`, preenchidos no painel. Nada disso entra no repositório.
- Provider sem `ConnectionStrings__Redis` → cache em memória.
- Criar as contas no Render e no Neon, conectar o Blueprint e preencher os segredos é feito pelo dono do repositório; a implementação entrega o arquivo e confere a demo no ar.

### 2. Borda e segurança
- **`ForwardedHeaders` no Gateway** (`ForwardedHeaders:Enabled`, padrão `false`; ligado no Render): `X-Forwarded-For` + `X-Forwarded-Proto`, `ForwardLimit = 1`, sem lista de proxies/redes conhecidas (o proxy do Render não tem IP fixo). O middleware usa a entrada mais à direita, que o proxy do Render acrescenta; um `X-Forwarded-For` forjado pelo cliente fica à esquerda e é ignorado. Primeiro middleware do pipeline, antes do rate limiter e do `UseHttpsRedirection`.
- **Chave interna Gateway → Provider** (o Render free não tem rede privada, o Provider fica com URL pública):
  - Gateway: `Provider:ApiKey` (opcional) → header `X-Internal-Key` em toda chamada do client tipado e do health check.
  - Provider: `InternalApi:Key` (opcional) → middleware que responde 401 `ProblemDetails` sem a chave certa (comparação em tempo constante); `/health/*` fica livre.
  - Sem chave configurada (desenvolvimento e compose), nada muda.
- **CORS:** origem do Static Site em `Cors__AllowedOrigins__0`.

### 3. Cold start
- **Web:** ao abrir `/signin`, chama `GET /health/live` do Gateway; se não responder em ~3 s, mostra "Acordando o servidor… pode levar até um minuto." acima do formulário, e some quando a resposta chega. Falha do ping não bloqueia o login.
- **Gateway:** `IHostedService` que, na subida, faz em segundo plano um `GET health/live` no Provider (client do health check, com retentativas espaçadas até ~90 s); falha só gera log `Warning` e nunca derruba a subida.

### 4. Vitrine (A26)
- **README:** pitch, link da demo + botão "Entrar como demonstração" + aviso de dados compartilhados e de primeira visita lenta, GIF, diagrama Mermaid do deploy (web estático → Gateway → Provider → OpenWeather/Pexels; Gateway → Neon), destaques técnicos com links (ADRs, `backend.md`, roteiro de testes), stack, como rodar (compose e runbook), testes e CI, próximos passos (backlog).
- **GIF:** login demo → busca → detalhe com previsão, em `docs/assets/`.
- **Docs:** ADR 0003 substituído por um novo ADR com as escolhas finais (Render + Neon, sem Fly.io/Upstash/Vercel, e por quê); `runbook.md` com a seção "Deploy (Render)"; `backend.md`, `frontend.md`, `system-design.md` (arquitetura de deploy); seção "Deploy" do roteiro de testes; `project-overview.md` com a Fase 08 ✅; auditoria com A26 resolvida; pendência das duplicatas antigas removida (o banco de produção nasce vazio).

## Erros

| Situação | Resposta |
|---|---|
| Chamada direta ao Provider sem chave ou com chave errada | 401 `ProblemDetails` |
| Gateway com a chave errada | Provider 401 → Gateway 503 (falha do Provider) |
| Gateway dormindo | Login mostra o aviso e funciona quando o Gateway responde |
| Provider ainda acordando na primeira consulta | 503 com "Tente novamente em instantes."; o aquecimento reduz esse caso |

## Testes (TDD)

- **Gateway (unit):** `WeatherProviderClient` envia `X-Internal-Key` quando configurada e não envia sem ela; hosted service de aquecimento chama `health/live` e não lança exceção em falha; `ForwardedHeaders` usa o último hop do `X-Forwarded-For` (teste do middleware configurado).
- **Provider (unit):** middleware da chave: sem chave configurada passa; chave certa passa; ausente ou errada → 401; `/health/*` sempre passa.
- **Web (Vitest):** hook de aquecimento — aviso só depois do atraso, some quando o ping responde, falha não mostra aviso eterno.
- **Manual:** compose com a chave ligada nos dois serviços; demo publicada: casos do roteiro rápido, `curl` direto no Provider → 401, 11 logins → 429 pelo IP real, cold start depois de 15 min parado, CORS do domínio publicado.
