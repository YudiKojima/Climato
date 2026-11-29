# Roteiro de testes — Climato

Roteiro **manual** que cobre tudo o que o Climato faz hoje (Fases 01 a 08, incluindo a demo publicada), com os passos de cada teste e o resultado esperado. Complementa os testes automatizados (seção 0): eles cobrem regras e lógica isoladas; este roteiro confere o sistema montado — telas, API, integração entre serviços, infraestrutura.

**Quando usar**
- Antes de fechar uma fase ou abrir um PR que mexe em comportamento visível: rodar as seções afetadas.
- Antes de publicar a demo (Fase 08b) e depois de cada deploy: rodar o **roteiro rápido** (seção R).
- Mudou um comportamento ou entrou funcionalidade nova → atualizar o caso aqui no mesmo PR.

**Como ler:** cada caso tem um ID (`AUT-03`), passos numerados e o resultado esperado (**→**). Casos marcados com 🖥️ são pela tela; 🔌 pela API (curl); 🐳 precisam do compose; 📱 precisam de um segundo aparelho em outra rede.

---

## Preparação

### Ambientes

| | A — `dotnet run` | B — Docker Compose |
|---|---|---|
| Como subir | [runbook §4](runbook.md#4-subir-a-aplicação) | [runbook — Docker](runbook.md#docker-recomendado) |
| Web | `http://localhost:5173` | `http://localhost:8080` |
| Gateway | `https://localhost:7001` | `http://localhost:5001` |
| Provider | `https://localhost:7002` (Scalar em `/scalar`) | só na rede interna do compose |
| Ambiente | `Development` (logs em texto) | `Production` (logs JSON) |
| Demo | desligada por padrão (ver [runbook §4](runbook.md#4-subir-a-aplicação)) | ligada |

Casos sem 🐳 valem nos dois ambientes; troque a URL base. Se a porta 8080 estiver ocupada na sua máquina, use o ambiente A para as telas.

### Atalhos de terminal (Git Bash)

```bash
API=https://localhost:7001          # compose: http://localhost:5001
login() { curl -sk -X POST $API/auth/login -H "Content-Type: application/json" \
  -d "{\"email\":\"$1\",\"password\":\"$2\"}" | sed -E 's/.*"token":"([^"]+)".*/\1/'; }
TOKEN=$(login teste1@climato.dev 'Senha123!')
AUTH="Authorization: Bearer $TOKEN"
```

- `-k` aceita o certificado de desenvolvimento; no compose (HTTP) não faz diferença.
- **Acentos no Windows:** o curl do Git Bash pode estragar UTF-8 passado em `-d '...'` (a API responde "JSON inválido."). Para nomes com acento, grave o corpo num arquivo e use `--data-binary @corpo.json`, ou use o escape JSON `São Paulo`.
- `-w " -> %{http_code} em %{time_total}s\n"` no fim do curl mostra status e tempo.

### Dados de teste

| Usuário | Senha | Uso |
|---|---|---|
| `teste1@climato.dev` | `Senha123!` | usuário principal |
| `teste2@climato.dev` | `Senha123!` | isolamento entre usuários |
| `demo@climato.dev` | — (sem senha; só pelo botão) | demonstração |

Criar os dois primeiros pela tela de cadastro (AUT-01) ou por `POST /auth/register`. Cidades boas para teste: **Lima** (sem acento), **São Paulo** (acento, nome em português), **Tóquio** (nome traduzido), **Springfield** (homônimos), **Xyzabc** (inexistente).

---

## 0. Testes automatizados

| ID | Passos | Resultado esperado |
|---|---|---|
| AUTO-01 | `dotnet build Climato.slnx` | 0 erros, 0 avisos |
| AUTO-02 | `dotnet test --solution Climato.slnx` | todos aprovados (unitários do Gateway e do Provider; sem banco, Docker nem chave) |
| AUTO-03 | `npm --prefix web run lint` | sem erros |
| AUTO-04 | `npm --prefix web test` | todos aprovados (Vitest: serviços, hooks, tema, utils) |
| AUTO-05 | `npm --prefix web run build` | `✓ built` (aviso de tamanho de chunk é esperado) |
| AUTO-06 🐳 | `docker compose build` (precisa de um `.env`; para só compilar, valores fictícios bastam) | três imagens `Built` |
| AUTO-07 | Abrir um PR | CI (`.github/workflows/ci.yml`) roda backend, web e imagens; tudo verde |

---

## 1. Subida e saúde

**SAU-01 — Health live e ready** 🔌
1. Com tudo no ar: `curl -sk $API/health/live -w " -> %{http_code}\n"` e o mesmo para `/health/ready`.
2. Provider (ambiente A): `curl -sk https://localhost:7002/health/ready`.
- **→** `Healthy` 200 nos três. Health não exige token.

**SAU-02 — Migrations na subida**
1. Ambiente A com o banco `climato` apagado (ou B com `docker compose down -v` e `up`).
2. Subir o Gateway.
- **→** o banco é criado e migrado sozinho; o log mostra as migrations e o Gateway fica `Healthy`. Um `fail: ...Database.Connection` no primeiro startup do ambiente A é esperado.

**SAU-03 — Configuração faltando**
1. Remover temporariamente um segredo (ex.: `dotnet user-secrets remove "OpenWeather:ApiKey" --project src/Provider/Climato.Provider.Api`) e subir o serviço.
- **→** o serviço não sobe e a mensagem diz qual chave falta, em português. Restaurar o segredo depois.

**SAU-04 — Provider fora derruba o ready do Gateway** 🔌
1. Parar o Provider.
2. `curl -sk $API/health/ready -w " -> %{http_code} em %{time_total}s\n"`.
- **→** `Unhealthy` 503 em ~2 s; `/health/live` continua 200.

**SAU-05 — Redis fora não derruba o Gateway** 🐳
1. `docker compose pause redis`; esperar ~15 s.
2. `curl -s http://localhost:5001/health/ready -w " -> %{http_code} em %{time_total}s\n"` (repetir 3×).
3. `docker compose unpause redis`.
- **→** `Healthy` 200 em ~3 s (o Provider reporta Redis `Degraded`). Nos primeiros segundos logo após a pausa pode sair `Unhealthy` — limitação conhecida, no backlog do `project-overview.md`.

---

## 2. Autenticação

**AUT-01 — Cadastro** 🖥️
1. `/signup` → nome, e-mail novo, senha com 8+ caracteres → **Criar conta**.
- **→** entra direto na Home (`/p`) com o nome no menu do usuário e o estado vazio "Pesquise uma cidade para começar.".

**AUT-02 — Validações do cadastro** 🖥️🔌
1. Tela: enviar com campos vazios, e-mail sem `@` e senha de 5 caracteres.
2. API: `curl -sk -X POST $API/auth/register -H "Content-Type: application/json" -d '{"email":"x","name":"","password":"123"}'`.
- **→** tela: mensagens em português embaixo de cada campo, sem chamar a API. API: 400 "Dados inválidos." com `errors` em português ("E-mail inválido.", "Informe o nome.", "A senha deve ter entre 8 e 128 caracteres.").

**AUT-03 — E-mail já cadastrado** 🖥️
1. Cadastrar de novo `teste1@climato.dev` (também com maiúsculas/espaços: ` Teste1@Climato.dev`).
- **→** mensagem "E-mail já cadastrado." (409); o e-mail é comparado normalizado.

**AUT-04 — E-mail da demonstração é reservado** 🔌
1. `POST /auth/register` com `"email":"demo@climato.dev"`.
- **→** 409 "E-mail já cadastrado.", com a demo ligada ou não.

**AUT-05 — Login** 🖥️
1. `/signin` com `teste1@climato.dev` / `Senha123!`.
- **→** Home do usuário. Recarregar a página mantém a sessão.

**AUT-06 — Login inválido** 🖥️🔌
1. Senha errada; depois e-mail inexistente.
- **→** "E-mail ou senha inválidos." nos dois casos (401, sem revelar qual campo errou).

**AUT-07 — Rotas protegidas e de visitante** 🖥️
1. Sem sessão, abrir `/p` e `/p/favorites`.
2. Com sessão, abrir `/signin`.
- **→** sem sessão vai para `/signin`; com sessão, `/signin` e `/signup` mandam para `/p`.

**AUT-08 — Sair** 🖥️
1. Menu do usuário → **Sair**.
- **→** volta para `/signin`; voltar no navegador não reabre a Home.

**AUT-09 — Token inválido ou expirado** 🖥️🔌
1. API: `curl -sk $API/cities -H "Authorization: Bearer abc"`.
2. Tela: logado, no DevTools → Application → Local Storage, alterar o token salvo; recarregar.
- **→** API: 401. Tela: a sessão é limpa e o app vai para `/signin`.

---

## 3. Usuário de demonstração

Pré-requisito: demo ligada (`Demo__Enabled=true` no Gateway e `VITE_DEMO_ENABLED=true` no web — ver runbook).

**DEM-01 — Entrar como demonstração** 🖥️
1. `/signin` → **Entrar como demonstração**.
- **→** Home com São Paulo, Cuiabá, Lisboa e Tóquio (na primeira vez) e o nome "Visitante".

**DEM-02 — Botão escondido com a demo desligada** 🖥️🔌
1. Web sem `VITE_DEMO_ENABLED=true` → abrir `/signin`.
2. Gateway sem `Demo__Enabled`: `curl -sk -X POST $API/auth/demo -w " -> %{http_code}\n"`.
- **→** sem botão; API 404 "Demonstração desativada.".

**DEM-03 — Demo recriada depois de excluída** 🔌
1. `T=$(curl -sk -X POST $API/auth/demo | sed -E 's/.*"token":"([^"]+)".*/\1/')`.
2. `curl -sk -X DELETE $API/users/me -H "Authorization: Bearer $T" -w " -> %{http_code}\n"`.
3. Repetir o passo 1 e listar `GET /cities` com o token novo.
- **→** 204 na exclusão; o novo acesso recria o usuário com as 4 cidades iniciais.

---

## 4. Busca de cidades

**BUS-01 — Busca com lista de resultados** 🖥️
1. Home → digitar `São Paulo` → Enter.
- **→** skeleton e depois até 5 resultados com cidade, estado e país (nome em português quando existe).

**BUS-02 — Teclado** 🖥️
1. Com a lista aberta: ↓/↑ para navegar, Enter para abrir, Esc para fechar.
- **→** a seleção acompanha as setas; Enter abre o detalhe da cidade marcada; Esc fecha a lista.

**BUS-03 — Termo curto e sem resultado** 🖥️🔌
1. Buscar `a` (1 caractere); depois `Xyzabc`.
2. API: `curl -sk "$API/locations?query=a" -H "$AUTH"`.
- **→** com 1 caractere a tela ignora o Enter (nenhuma chamada no DevTools → Rede); `Xyzabc` mostra "Nenhuma cidade encontrada para "Xyzabc".". API: 400 "Parâmetro 'query' deve ter entre 2 e 100 caracteres.".

**BUS-04 — Homônimos** 🖥️
1. Buscar `Springfield`.
- **→** vários resultados com estados diferentes. Ao abrir qualquer um, o clima mostrado é o do primeiro resultado do geocoding — limitação conhecida (backlog "Homônimos").

---

## 5. Clima atual (detalhe)

**CLI-01 — Detalhe completo** 🖥️
1. Abrir `São Paulo` pela busca.
- **→** foto da cidade ao fundo, temperatura, descrição, ícone, "São Paulo, BR" e 9 métricas (mín., máx., sensação, umidade, pressão, vento em km/h, direção, nascer e pôr do sol no fuso da cidade). **Voltar** leva à Home.

**CLI-02 — Nome traduzido** 🖥️
1. Buscar `Tokyo` e abrir.
- **→** o detalhe mostra "Tóquio, JP".

**CLI-03 — Cidade inexistente** 🖥️🔌
1. Abrir `/p/weather/Xyzabc` direto na barra de endereço.
2. API: `curl -sk $API/weathers/Xyzabc -H "$AUTH" -w " -> %{http_code}\n"`.
- **→** tela: "Cidade "Xyzabc" não encontrada." com botão Voltar. API: 404 "Cidade não encontrada.". Nada entra no histórico.

**CLI-04 — Sem foto da Pexels** 🖥️
1. Ambiente A: trocar `Pexels:ApiKey` por um valor inválido e reiniciar o Provider; abrir uma cidade ainda não consultada (o cache dura 10 min).
- **→** a tela abre normalmente, sem foto (fundo padrão); o log do Provider tem um `Warning`. Restaurar a chave.

**CLI-05 — Consultar não grava; abrir o detalhe grava** 🖥️🔌
1. Com `teste1`, anotar `GET /cities`.
2. `curl -sk $API/weathers/Lima -H "$AUTH"` (só consulta).
3. `GET /cities` de novo → igual ao passo 1.
4. Na tela, abrir o detalhe de Lima e voltar para a Home.
- **→** o GET não grava; abrir o detalhe dispara `POST /cities` (DevTools → Rede: 201 na primeira vez, 200 nas seguintes) e Lima aparece na Home.

---

## 6. Previsão de 5 dias

**PRE-01 — Previsão no detalhe** 🖥️
1. Abrir o detalhe de uma cidade e rolar até a previsão.
- **→** skeleton enquanto carrega; até 5 dias com dia da semana, ícone, descrição, máx./mín. e chance de chuva; gráfico de temperaturas nas cores do tema.

**PRE-02 — Falha da previsão não derruba o detalhe** 🖥️
1. No DevTools → Rede, bloquear a URL `*/forecasts/*` e recarregar o detalhe.
- **→** o clima atual aparece; só a seção da previsão mostra "Não foi possível carregar a previsão agora.".

**PRE-03 — API** 🔌
1. `curl -sk $API/forecasts/Lima -H "$AUTH"`; depois `Xyzabc`.
- **→** 200 com `days` (até 5); `Xyzabc` → 404. A previsão nunca grava no histórico.

---

## 7. Histórico e favoritos

**HIS-01 — Cards da Home** 🖥️
1. Home com algumas cidades no histórico.
- **→** um card por cidade com nome, país, botão Favoritar e temperatura com ícone. No DevTools → Rede, os cards chamam `/weathers/{nome}?image=false` (sem foto).

**HIS-02 — Favoritar e desfavoritar** 🖥️
1. **Favoritar** num card → abrir **Favoritos** no menu.
2. **Favorita** (desfavoritar) no mesmo card.
- **→** mensagens "Adicionada aos favoritos." / "Removida dos favoritos."; a cidade aparece e some da página Favoritos. Sem favoritas: "Nenhuma cidade favoritada ainda.".

**HIS-03 — Remover do histórico** 🖥️
1. Ícone de lixeira num card não favorito → **Cancelar**; repetir → **Remover**.
- **→** confirmação "Remover {cidade} do histórico?"; cancelar não muda nada; remover tira o card.

**HIS-04 — Favorita não pode ser removida** 🖥️🔌
1. Tela: um card favorito não tem lixeira.
2. API: `curl -sk -X DELETE $API/cities/{id-da-favorita} -H "$AUTH" -w " -> %{http_code}\n"`.
- **→** API: 409 "Não é possível remover uma cidade favorita.".

**HIS-05 — `POST /cities` idempotente e validado** 🔌
1. `curl -sk -X POST $API/cities -H "$AUTH" -H "Content-Type: application/json" -d '{"name":"lima"}'` (2×).
2. `-d '{"name":"Compre agora em spam.example"}'`.
3. `-d '{"name":""}'`.
- **→** 201 com `"name":"Lima","country":"PE"` e depois 200 com o mesmo id; texto inventado → 404 "Cidade não encontrada." (nada gravado); vazio → 400 "Informe o nome da cidade.".

**HIS-06 — Isolamento entre usuários** 🔌
1. Com `teste1`, pegar o `id` de uma cidade em `GET /cities`.
2. Com o token de `teste2`: `PATCH /cities/{id}/favorite` e `DELETE /cities/{id}`.
3. `GET /cities` de `teste2`.
- **→** 404 nas duas operações (nunca 403); `teste2` não vê as cidades de `teste1`.

**HIS-07 — Excluir a conta** 🔌
1. Com um usuário descartável: `curl -sk -X DELETE $API/users/me -H "$AUTH" -w " -> %{http_code}\n"`; repetir.
2. Com o mesmo token: `GET /cities` e `POST /cities` com `{"name":"Lima"}`.
- **→** 204 e depois 404; `GET /cities` devolve `[]` (as cidades foram junto); o `POST` dá 401 "Sessão inválida." (o usuário do token não existe mais) e o web volta para o login. Não há botão na tela.

---

## 8. Tema, layout e estados

**UI-01 — Tema claro/escuro** 🖥️
1. Botão de tema no topo → alternar; recarregar a página.
2. Limpar a chave `climato.theme` do Local Storage e mudar o tema do sistema operacional.
- **→** o tema troca na hora e persiste ao recarregar; sem escolha salva, segue o do sistema.

**UI-02 — Responsivo** 🖥️
1. DevTools → modo dispositivo, largura 375 px: login, Home, detalhe, Favoritos.
- **→** sem rolagem horizontal; cards e métricas empilham; menu utilizável.

**UI-03 — Skeletons** 🖥️
1. DevTools → Rede → "Slow 3G"; abrir Home e detalhe.
- **→** skeletons no lugar dos cards, da temperatura, do detalhe e da previsão; nada de tela em branco.

**UI-04 — Erro inesperado com código** 🖥️
1. Parar o Provider; abrir o detalhe de uma cidade fora do cache.
- **→** "Não foi possível carregar o clima agora." com o **código do erro** (correlation ID) copiável e botão de tentar de novo; o mesmo código aparece no header `X-Correlation-ID` e no log do Gateway.

---

## 9. Erros e resiliência

**ERR-01 — Provider fora: 503 rápido** 🔌
1. Parar o Provider.
2. `curl -sk "$API/weathers/Belem?image=false" -H "$AUTH" -w " -> %{http_code} em %{time_total}s\n"`.
- **→** 503 "Serviço de clima indisponível. Tente novamente em instantes." em **≤ 5 s**.

**ERR-02 — OpenWeather indisponível** 🔌
1. Trocar `OpenWeather:ApiKey` por valor inválido, reiniciar o Provider e consultar uma cidade fora do cache.
- **→** 503 no Gateway (não 404 nem 500); log `Warning` no Provider. Restaurar a chave.

**ERR-03 — 400 em português** 🔌
1. JSON malformado: `curl -sk -X POST $API/auth/login -H "Content-Type: application/json" -d '{"email": 1'`.
2. Tipo errado: `-d '{"email": 1, "password": "x"}'`.
3. Corpo vazio: `-d ''`.
4. Id inválido na rota: `curl -sk -X PATCH $API/cities/abc/favorite -H "$AUTH"`.
- **→** 1–3: 400 com `errors` só `{"body":["JSON inválido."]}`; 4: `{"id":["Valor inválido."]}`. Nenhuma mensagem em inglês nem nome de tipo .NET.

**ERR-04 — Formato dos erros** 🔌
1. Qualquer erro acima com `-i`.
- **→** `Content-Type: application/problem+json`, com `title`, `status` e `traceId`; header `X-Correlation-ID` igual ao `traceId`.

---

## 10. Rate limiting

**LIM-01 — Login por IP** 🔌
1. `for i in $(seq 1 11); do curl -sk -o /dev/null -w "%{http_code} " -X POST $API/auth/login -H "Content-Type: application/json" -d '{"email":"x@x.dev","password":"x"}'; done; echo`
2. Mais uma com `-i`.
- **→** 10× 401 e depois 429; resposta com `Retry-After` e título "Muitas requisições. Tente novamente em instantes.". Libera depois de 1 min. `/health/*` nunca é limitado.

**LIM-02 — API por usuário** 🔌
1. `for i in $(seq 1 121); do curl -sk -o /dev/null -w "%{http_code}\n" $API/cities -H "$AUTH"; done | sort | uniq -c`
2. Logo depois, `GET /cities` com o token de `teste2`.
- **→** 120× 200 e 1× 429 para `teste1`; `teste2` continua com 200 (limite por usuário).

**LIM-03 — Demo por usuário + IP** 🔌
1. Esgotar o limite com o token da demo (como no LIM-02).
- **→** 429 só para quem esgotou; outro visitante da demo (outro IP) segue normal. No ambiente local todos têm o mesmo IP — conferir de verdade no deploy (Fase 08b).

**LIM-04 — Tela com 429** 🖥️
1. Esgotar o limite (LIM-02) e navegar no web.
- **→** ações mostram a mensagem do 429; os cards de temperatura mostram "—" sem notificação.

---

## 11. Observabilidade

**OBS-01 — Correlation ID** 🔌
1. `curl -sk -i $API/weathers/Lima -H "$AUTH" | grep -i x-correlation-id`.
2. Procurar o valor nos logs do Gateway e do Provider.
- **→** o mesmo TraceId aparece nos dois serviços (ambiente A: no início de cada linha; ambiente B: campo `@tr` do JSON).

**OBS-02 — `traceparent` do cliente é ignorado** 🔌
1. `curl -sk -i $API/weathers/Lima -H "$AUTH" -H "traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-00" | grep -i x-correlation-id`
- **→** `X-Correlation-ID` **diferente** de `0af7651916cd43dd8448eb211c80319c`.

**OBS-03 — Logs JSON** 🐳
1. `docker compose logs -f gateway provider` e fazer algumas consultas pela tela.
- **→** uma linha JSON por evento, com `Service`, `Environment` e `@tr`; `/health/*` não aparece no log de requisições; erros 5xx saem como `Error`.

**OBS-04 — Traces no Jaeger** 🐳
1. Descomentar `OTEL_EXPORTER_OTLP_ENDPOINT` no `.env`, `docker compose --profile observability up --build`.
2. Fazer uma consulta de clima e buscar o TraceId em `http://localhost:16686`.
- **→** trace com Gateway → Provider → OpenWeather/Pexels (e Npgsql no Gateway).

---

## 12. Cache

**CAC-01 — Segunda consulta vem do cache** 🔌
1. Consultar uma cidade nova duas vezes seguidas com `-w "%{time_total}s"`.
- **→** a segunda é bem mais rápida; o log do Provider não mostra nova chamada à OpenWeather na segunda.

**CAC-02 — Card e detalhe têm caches separados** 🔌
1. `GET /weathers/Recife?image=false` e depois `GET /weathers/Recife`.
- **→** a primeira tem `"imageUrl":null`; a segunda traz a foto (não reaproveita o cache sem imagem).

**CAC-03 — Redis fora não quebra o clima** 🐳
1. `docker compose stop redis`; consultar uma cidade; `docker compose start redis`.
- **→** o clima responde normalmente; o log do Provider tem `Warning` de falha no cache.

---

## 13. Segurança

**SEG-01 — Sem token, sem dado** 🔌
1. `curl -sk $API/cities`, `$API/weathers/Lima`, `$API/locations?query=Lima` sem header.
- **→** 401 em todos.

**SEG-02 — `userId` nunca vem do cliente** 🔌
1. `curl -sk "$API/cities?userId=<id de outro usuário>" -H "$AUTH"`.
- **→** devolve só as cidades do dono do token (o parâmetro é ignorado).

**SEG-03 — CORS** 🔌
1. `curl -sk -i -X OPTIONS $API/cities -H "Origin: https://malicioso.example" -H "Access-Control-Request-Method: GET"`.
2. O mesmo com `Origin: http://localhost:5173`.
- **→** o primeiro não tem `Access-Control-Allow-Origin`; o segundo tem, e expõe `X-Correlation-ID`.

**SEG-04 — Senha guardada com hash** 🔌
1. `psql`/pgAdmin: `select email, passwordhash from "user" limit 3;`.
- **→** hashes PBKDF2 (`AQAAAA...`), nunca a senha em texto. Nenhuma resposta da API traz senha ou hash.

**SEG-05 — Nenhum segredo no repositório**
1. `git grep -n -i -E "apikey|secretkey|password=" -- ':!*.md' ':!*.example'`.
- **→** só nomes de chave e placeholders; valores reais vivem em user-secrets e `.env` (ignorados).

---

## R. Roteiro rápido (smoke test)

Para depois de um deploy ou antes de uma demonstração — ~5 minutos, só pela tela e um curl:

1. SAU-01 (`/health/ready` 200).
2. DEM-01 (entrar como demonstração).
3. BUS-01 + CLI-01 (buscar e abrir São Paulo com foto).
4. PRE-01 (previsão aparece).
5. HIS-02 (favoritar e ver em Favoritos).
6. UI-01 (alternar tema).
7. AUT-08 (sair).
8. LIM-01 (11º login → 429).

---

## 14. Deploy (demo publicada)

URLs: web `https://climato-web-2p5g.onrender.com`, Gateway `https://climato-gateway-2p5g.onrender.com`, Provider `https://climato-provider-2p5g.onrender.com`. Use `API=https://climato-gateway-2p5g.onrender.com` nos atalhos (sem `-k`). Depois de cada deploy, rode também o roteiro rápido (seção R) na URL do web.

**DEP-01 — Serviços no ar** 🔌
1. `curl -s $API/health/ready -w " -> %{http_code}\n"`.
- **→** `Healthy` 200 (Neon e Provider respondendo). Primeira chamada depois de um sono pode levar até ~1 min.

**DEP-02 — Provider só aceita o Gateway** 🔌
1. `curl -s "https://climato-provider-2p5g.onrender.com/weathers?cityName=Lima" -w " -> %{http_code}\n"`.
2. `curl -s https://climato-provider-2p5g.onrender.com/health/live -w " -> %{http_code}\n"`.
- **→** 401 "Chave interna inválida." no clima; 200 no health.

**DEP-03 — Rate limit pelo IP real** 🔌📱
1. LIM-01 contra `$API` (11 logins seguidos).
2. Logo depois, entrar na demo pelo celular em outra rede (4G).
- **→** 10× 401 e o 11º 429; o celular entra normalmente (outro IP, outro limite). Se nenhum 429 aparecer, o Gateway não está lendo o `CF-Connecting-IP` (runbook, seção Deploy).

**DEP-04 — CORS do domínio publicado** 🔌
1. `curl -s -i -X OPTIONS $API/cities -H "Origin: https://climato-web-2p5g.onrender.com" -H "Access-Control-Request-Method: GET" | grep -i access-control-allow-origin`.
2. O mesmo com `Origin: https://malicioso.example`.
- **→** o primeiro devolve a origem do web; o segundo, nada.

**DEP-05 — Web aponta para o Gateway certo** 🖥️
1. Abrir o web, DevTools → Rede, entrar como demonstração.
- **→** chamadas vão para `climato-gateway-2p5g.onrender.com`; rotas diretas (`/p/favorites`) abrem sem 404 (rewrite do Static Site).

**DEP-06 — Foto da Pexels** 🔌
1. Com o token da demo, `GET $API/weathers/{cidade ainda não consultada}` com `-w "%{time_total}s"`; repetir com outra cidade.
- **→** `imageUrl` preenchida; a primeira consulta pode levar alguns segundos (handshake lento Render → Pexels), as seguintes < 1 s. Sem foto em todas → log "Falha ao buscar a imagem de … no Pexels" no Provider (runbook).

**DEP-07 — Cold start** 🖥️
1. Deixar a demo sem nenhum acesso por mais de 15 min.
2. Abrir `/signin`.
- **→** em ~3 s aparece "Acordando o servidor… pode levar até um minuto."; o aviso some quando o Gateway responde; entrar como demonstração funciona e a primeira consulta de clima responde (o Gateway acordou o Provider ao subir).
