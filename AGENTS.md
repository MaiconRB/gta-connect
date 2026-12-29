# Regras do projeto

Rede social para jogadores de GTA Online. Contexto de produto e decisões já tomadas: [PROJETO.md](PROJETO.md). Como rodar localmente: [README.md](README.md). Responda sempre em português do Brasil.

## Como trabalhar

**Pedido.** Toda mudança parte de um pedido com cinco partes. Se faltar alguma, pergunte antes de começar.
- **Agora:** como está hoje.
- **Quero:** o resultado esperado.
- **Prova:** como saber que funcionou.
- **Não faça:** o que fica de fora.
- **Tamanho:** o limite da mudança.

**Tamanho.** Um pedido por PR, em branch própria criada a partir da `main` atualizada, de preferência com menos de 100 linhas de código de produção. Testes, documentação e arquivos gerados (migrations, lockfile) não contam, mas informe o total. Se for passar, sugira como dividir antes de continuar.

**Bug.** Escreva o teste primeiro e mostre que ele falha no código atual pelo motivo certo. Só depois corrija e rode todos os testes.

**Testes.** Nunca apague, pule ou afrouxe um teste para passar.

**Quando parar.** Pare e pergunte se a mesma falha ocorrer 2 vezes ou após 3 tentativas, o que vier primeiro.

**PR.** Explique: por quê, prova antes e depois, risco e como desfazer. O merge é sempre do dono do projeto.

## Camadas e dependências

Back-end em `backend/src`. As setas apontam para quem é referenciado:

- `Domain` → nada. Entidades e regras de negócio.
- `Application` → `Domain`. Services por funcionalidade em `Features/`, interfaces em `Common/Interfaces`. Sem EF Core nem ASP.NET Core.
- `Infrastructure` → `Application` e `Domain`. EF Core, Identity, JWT, e-mail e arquivos.
- `Api` → `Application` e `Infrastructure`. Controllers, hub do SignalR e configuração.

Front-end em `frontend/src/app`: `features` usa `core` e `shared`; `core` e `shared` nunca importam de `features`.

## Comandos

```bash
# Back-end, em backend/ (os testes de integração precisam do Docker aberto)
dotnet build
dotnet test
dotnet test tests/GtaConnect.Domain.Tests   # uma suíte só

# Front-end, em frontend/
npm ci
npx ng build
npx ng test --watch=false

# Linhas de produção do PR, na raiz
git diff --shortstat origin/main...HEAD -- backend/src frontend/src ':!*/Migrations/*' ':!*.spec.ts'
```

Nova migration, em `backend/` (compile antes):

```bash
dotnet ef migrations add <Nome> --project src/GtaConnect.Infrastructure --startup-project src/GtaConnect.Api
```

## Padrões

- **Domínio:** entidades com setters privados, criadas por factory method. A regra fica na entidade, não no controller.
- **Application:** services diretos, sem MediatR e sem repositório genérico.
- **EF Core:** não chame `.Update()` em entidade já rastreada. Filtro, ordenação e paginação rodam no banco.
- **Exclusão de conta:** entidade nova ligada a um perfil precisa entrar no `AccountDeletionRepository`, porque as tabelas do domínio não têm chave estrangeira entre si.
- **Textos:** sempre em português e inglês, em `frontend/public/i18n` e nos `.resx` de `Application/Resources`.
- **Datas:** em UTC no back-end, com nomes terminados em `Utc`.
- **Front-end:** standalone components, signals e Tailwind. Sem NgModule nem Angular Material.
- **Nomes de teste:** no back-end, `Metodo_Cenario_Resultado`.
- **Segredos:** só em `.env` e `user-secrets`, nunca no Git.
- **Marca:** nada de logo, fonte ou arte oficial da Rockstar.
