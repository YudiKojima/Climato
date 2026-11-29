# 0007 — Demo pública no Render free + Neon

**Data:** 2026-11-29
**Status:** Aceito
**Fase:** 08-vitrine-deploy
**Substitui:** [0003](0003-deploy-gratuito.md) (parte do deploy público)

## Contexto
O [ADR 0003](0003-deploy-gratuito.md) decidiu ter uma demo pública de custo zero e deixou a escolha das plataformas para a Fase 08, conforme as ofertas vigentes. Na Fase 08b o cenário era: Fly.io sem plano gratuito para contas novas (desde 2024); Cloud Run e Azure Container Apps com cota gratuita, mas exigindo cartão e cuidado com billing; Render com web services Docker gratuitos (dormem após 15 min, 750 h/mês somadas); Neon com Postgres serverless gratuito; Upstash Redis gratuito.

## Decisão
Gateway e Provider rodam como web services Docker no **Render free**, o web como **Static Site** do Render, tudo descrito num Blueprint versionado (`render.yaml`) com deploy automático no `master` só depois do CI verde; o banco é o **Neon free**, na mesma região dos serviços (AWS us-east-2 / Render Ohio); o cache do Provider fica em memória.

## Alternativas consideradas
- **Fly.io** — sem plano gratuito para contas novas.
- **Cloud Run / Azure Container Apps** — cold start menor, mas pedem cartão; o ADR 0003 descartou risco de cobrança.
- **Postgres do Render** — o gratuito expira em 30 dias.
- **Upstash Redis** — mais uma conta e um segredo para um único Provider; o cache em memória basta e o Redis segue no compose.
- **Vercel para o web** — segunda plataforma e segunda configuração; o Static Site do Render não dorme e fica no mesmo Blueprint.
- **Ping externo para não dormir** — dois serviços 24/7 gastam ~1.440 h e a cota gratuita é 750 h/mês.

## Consequências
- **Cold start:** cada serviço dorme após 15 min e leva até ~1 min para acordar. Mitigado com aquecimento em cadeia: o login chama `/health/live` do Gateway e avisa "Acordando o servidor…"; o Gateway, ao subir, chama o Provider (`ProviderWarmup`).
- **Sem rede privada no plano gratuito:** o Provider tem URL pública; o Gateway envia uma chave interna (`X-Internal-Key`) e o Provider recusa chamadas sem ela (401).
- **IP real do visitante:** o Render fica atrás da Cloudflare e só acrescenta entradas ao `X-Forwarded-For` (a última é um IP de borda que muda a cada requisição); o rate limit lê o `CF-Connecting-IP`.
- **Pexels lenta a partir do Render:** o handshake TLS com a Pexels passa de 2 s vindo do Render; no Render a chamada da Pexels usa uma tentativa de 6 s (configurável, dentro do orçamento de timeouts).
- **URLs com sufixo:** os nomes `climato-*` já existiam no Render; as URLs reais têm `-2p5g` e estão fixas no `render.yaml`.
- **Segredos** só no painel do Render (`sync: false`) ou gerados por ele (`generateValue`, `fromService`); regra BE-33.
- Dados da demo são compartilhados entre visitantes (aceito).
