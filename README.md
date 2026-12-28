# Simple Review App

Rate and review products, restaurants and, later, anything else. A learning project built with Angular, ASP.NET Core and Azure.

The design and build plan are in [docs/design.md](docs/design.md).

## Run it

You need .NET SDK 11, Node.js 26, and a trusted development certificate (`dotnet dev-certs https --trust`, once).

```powershell
npm ci --prefix simplereviewapp.client
```

```powershell
dotnet run --project SimpleReviewApp.Server
```

Then open <https://localhost:61287>. In Visual Studio, set `SimpleReviewApp.Server` as the startup project and press F5.

To try the API, open Swagger UI at <https://localhost:7090/swagger>. It exists only in development. The `https (Swagger)` launch profile opens it for you.

## Check it

| Check | Command |
|---|---|
| .NET tests | `dotnet test --solution SimpleReviewApp.slnx` |
| Angular tests | `npm test --prefix simplereviewapp.client -- --watch=false` |
| Angular lint | `npm run lint --prefix simplereviewapp.client` |
| Angular formatting | `npm run format:check --prefix simplereviewapp.client` |

The same checks run on every pull request through [GitHub Actions](.github/workflows/ci.yml).

## Projects

| Project | Holds | May depend on |
|---|---|---|
| `SimpleReviewApp.Domain` | Entities and rules | Nothing |
| `SimpleReviewApp.Application` | Use cases and interfaces | Domain |
| `SimpleReviewApp.Infrastructure` | EF Core, storage, messaging | Application |
| `SimpleReviewApp.Server` | API endpoints, sign-in, hosting | Application, Infrastructure (registration only) |
| `simplereviewapp.client` | Angular app | The API, over HTTP |

`ArchitectureTests` fails if a dependency points the wrong way.

## Local database

From phase 1 the app uses its own SQL Server LocalDB 2025 instance:

```powershell
sqllocaldb create SimpleReviewApp 17.0 -s
```
