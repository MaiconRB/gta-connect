# GTA Connect

[![CI](https://github.com/MaiconRB/gta-connect/actions/workflows/ci.yml/badge.svg)](https://github.com/MaiconRB/gta-connect/actions/workflows/ci.yml)

**Rede social em tempo real para jogadores de GTA Online encontrarem parceiros confiáveis, não só disponíveis.**

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031?logo=angular&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-18-4169E1?logo=postgresql&logoColor=white)
![SignalR](https://img.shields.io/badge/SignalR-tempo_real-0A7EA4)
![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-v4-06B6D4?logo=tailwindcss&logoColor=white)

![Busca por compatibilidade com nota e afinidades em comum](docs/busca.png)

<!-- TODO: colocar aqui um GIF curto (10 a 15 s) da busca por compatibilidade ou do chat em tempo real.
![Demonstração do GTA Connect](docs/demo.gif)
-->

## O problema

Comunidades no Discord e no Reddit ajudam a achar jogadores, mas não dizem em quem confiar. Você só descobre que alguém abandona a missão no meio depois que isso acontece, e na próxima vez começa do zero.

O GTA Connect registra as sessões jogadas entre conexões aceitas e transforma cada avaliação em sinais de confiabilidade: terminou a sessão? Sabia jogar? Foi tóxico? A taxa de sessões concluídas já pesa na ordem da busca.

## Destaques técnicos

- **Score de compatibilidade calculado no banco:** combina confiabilidade, estilo de jogo, disponibilidade e região em SQL. Conferi o SQL gerado pelo EF Core para garantir que nada é avaliado em memória.
- **Um hub SignalR para três recursos:** chat 1:1, notificações e presença usam a mesma conexão, autenticada por JWT.
- **Reputação por sessão:** só avalia quem participou de uma sessão registrada entre conexões aceitas. Reavaliar atualiza o registro em vez de duplicar.
- **Domínio rico:** entidades com factory methods e invariantes protegidas, sem dependência de infraestrutura.
- **Tradução ponta a ponta:** até os erros de validação do back-end chegam no idioma do usuário, via `Accept-Language`.
- **Moderação com roles:** painel de denúncias protegido pelo ASP.NET Identity, com acesso só para e-mail confirmado.
- **Sessão que o servidor encerra na hora:** cada requisição confere o JWT com o estado da conta. Trocar a senha, ser banido ou excluir a conta derruba as sessões abertas.

## Arquitetura

```mermaid
flowchart LR
    UI["Angular 22"] -->|REST| API["Api"]
    UI <-->|"SignalR"| API
    API --> APP["Application"]
    API --> INF["Infrastructure"]
    APP --> DOM["Domain"]
    INF --> APP
    INF --> DB[("PostgreSQL")]
```

| Camada | Tecnologia |
|---|---|
| Back-end | .NET 10, ASP.NET Core Identity, JWT, EF Core |
| Front-end | Angular 22 (standalone components e signals), Tailwind CSS v4, ngx-translate, Angular CDK |
| Tempo real | SignalR |
| Banco | PostgreSQL 18 em Docker |
| E-mail (dev) | MailKit e Mailpit |

### Decisões e trade-offs

| Decisão | Por quê | Custo aceito |
|---|---|---|
| Services em vez de MediatR/CQRS | O tamanho do projeto não justifica a camada extra | Menos isolamento por caso de uso se o projeto crescer |
| Score em SQL, não em memória | A ordenação acontece antes de trazer os dados | Consulta mais complexa de manter |
| Um único hub SignalR | Uma conexão e uma autenticação por usuário | O hub concentra mais responsabilidades |
| PostgreSQL em vez de SQL Server | Hospedagem mais barata e data com fuso nativa (`timestamptz`) | Migrations recriadas do zero |
| Avaliação ligada à sessão | Mede comportamento real, não impressão geral | Exige registrar a sessão antes de avaliar |

O contexto completo do produto e o histórico de decisões estão no [PROJETO.md](PROJETO.md).

## Funcionalidades

- **Perfil e busca:** tags de estilo de jogo, disponibilidade e região, com busca por compatibilidade que mostra o motivo do match
- **Conexões e reputação:** pedido e aceite mútuo, registro de sessão e avaliação
- **Social:** chat 1:1 em tempo real, feed com fotos e curtidas, notificações e presença
- **Segurança:** verificação de e-mail, recuperação de senha, limite de tentativas, exclusão de conta, bloqueio, denúncia e moderação
- **Experiência:** onboarding guiado, barra de completude do perfil, português e inglês

| Chat | Reputação |
|---|---|
| ![Chat](docs/chat.png) | ![Reputação](docs/reputacao.png) |

## Testes

247 testes automatizados, executados no GitHub Actions a cada push na `main` e a cada pull request:

- **209 unitários** (xUnit): entidades, validators e services
- **32 de integração** (xUnit): API real contra um PostgreSQL descartável, com Testcontainers, incluindo SignalR
- **6 no front-end**

Os testes de integração precisam do Docker aberto.

```bash
# Back-end
cd backend && dotnet test

# Front-end
cd frontend && npx ng test --watch=false
```

## Como o projeto foi feito

Projeto solo, com desenvolvimento assistido por IA. As decisões de arquitetura, a revisão do código e a validação por testes são minhas.

## Rodando localmente

**Pré-requisitos:** .NET SDK 10+, Node.js 26+, Docker Desktop e `dotnet-ef` (`dotnet tool install --global dotnet-ef`).

### 1. Banco de dados

```bash
cp .env.example .env   # ajuste a senha se quiser
docker compose up -d   # PostgreSQL 18 e Mailpit (localhost:8025)
```

### 2. Back-end

```bash
cd backend/src/GtaConnect.Api
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=gtaconnect;Username=gtaconnect;Password=<definida-no-seu-env>"
dotnet user-secrets set "Jwt:SecretKey" "<gere-uma-chave-aleatoria-de-32-mais-caracteres>"

# Aplicar as migrations
cd ../..
dotnet ef database update --project src/GtaConnect.Infrastructure --startup-project src/GtaConnect.Api

# Rodar a API
cd src/GtaConnect.Api
dotnet run --urls "http://localhost:5080"
```

- Swagger: http://localhost:5080/swagger
- Health check: http://localhost:5080/health

As demais chaves (`Email:*`, `FrontendUrl`, `ModeratorEmails`) ficam em `appsettings.Development.json`. Em produção, todas precisam vir de configuração ou segredo.

### 3. Front-end

```bash
cd frontend
npm install
npx ng serve
```

App em http://localhost:4200. As chamadas a `/api/*` vão para a API pelo `proxy.conf.json`.

### 4. Dados de teste (opcional)

Com a API rodando em Development:

```bash
curl -X POST http://localhost:5080/api/dev/seed
```

Cria cerca de 24 perfis de teste, com e-mail no padrão `seed.*@gtaconnect.local` e senha `Seed123!@#`. Pode rodar de novo sem duplicar. Fora de Development, a rota responde 404.

## Status

MVP completo e funcional em ambiente local.

**Próximos passos:** evolução da reputação, páginas de termos e privacidade (LGPD) e deploy. Detalhes na seção 13 do [PROJETO.md](PROJETO.md).

---

Projeto pessoal de portfólio, sem vínculo com a Rockstar Games ou a Take-Two Interactive. GTA é marca de seus respectivos donos.

Código público para estudo e avaliação técnica. Todos os direitos reservados: uso, cópia, modificação ou redistribuição exigem autorização do autor. © 2026 Maicon Rodrigues.
