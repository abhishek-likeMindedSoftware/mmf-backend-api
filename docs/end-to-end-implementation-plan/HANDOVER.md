# Handover: run it, build it, and the rules

Written for: a developer or Claude session picking this up cold.

## The three codebases (all under `AXCCES/MyMassFuture/`)

| Folder | What | Stack | Notes |
|---|---|---|---|
| `mmf-backend-api` | The one backend for both apps | .NET 10, EF Core, SQL Server, JWT plus refresh cookie | Solution `MyMassFuture.sln`. Projects: `Api`, `Application`, `Core`, `Infrastructure`, `Seed`, `Shared`, `tests/` |
| `mmf-admin-console` | DHE and college console | React 18, Vite, TypeScript, RTK Query, Bootstrap | Live mode by default (see `.env.development`); has its own `src/mocks` (reuse for the "mock-built" pages only) |
| `mymassfuture-studentportal` | Student and guardian portal | React 18, Vite, TypeScript, RTK Query, MSW mock API, i18next EN and ES | Contract types in `src/shared`; API slices in `src/api`; mock in `src/mocks` |

The two front ends **share no code**. Each has its own copy of the types it needs.

## Run it (verify in step E01 and correct this file if anything differs)

Backend (from `mmf-backend-api`):
- Build and test: `dotnet test MyMassFuture.sln --nologo -v q`
- Database: SQL Server. The connection string is the setting `ConnectionStrings:Default`; put the local value in **user secrets or `appsettings.Development.json`, never commit it**. For this project use a local SQL Express instance with a new database.
- Migrations apply on start or via the Seed project (check `Program.cs` and `Infrastructure/DependencyInjection.cs`).
- Seed (loads the demo data): set `Seed:Enabled` to true, then `dotnet run --project MyMassFuture.Seed` (or `-- --Seed:Enabled=true`).
- Run the API: `dotnet run --project MyMassFuture.Api` (launch profile: https `7101`, http `5101`).
- Demo sign-in needs `Demo:Enabled=true`.

Console (from `mmf-admin-console`): `npm install`, `npm run dev` (port 5174; Vite forwards `/api` to the API so the refresh cookie is same-origin), `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`.
Console personas: erin.walsh (Program Administrator), luis.ortega (Operations Analyst), dana.kim (Institution User, Salem State), readonly.demo.

Portal (from `mymassfuture-studentportal`): `npm install`, `npm run dev` (port 5173), `npm run typecheck`, `npm run lint`, `npm test`, `npm run build`. Mock or live is set by `VITE_API_MODE` (and, from step E03, per area).
Portal personas: maya (claimed), maya-fresh, maya-new, ana (guardian), jordan (not linked), lin (locked), taylor.

## Conventions in the backend (copy them)

- Layering: controller (`Api/Controllers`) calls a service (`Application/Services`) that uses repository interfaces (`Application/Interfaces`) implemented in `Infrastructure/Repositories`. DTOs in `Shared/DTOs`. Entities in `Core/Entities`.
- **Warnings are errors** (`Directory.Build.props`). Nullable is on.
- Results return a `ServiceResult<T>` with error codes from `Shared/Constants/*ErrorCodes.cs`. Add codes there; the portal's `ErrorCode` list in `src/shared` must match.
- Console list pages use the shared **grid services** (list, column values, export).
- Every write that matters writes an **audit row** with actor and reason (`IAuditContext`, `AuditLog`).
- Institution users see only their college: use `ConsoleCaller.InstitutionScope`; another college's record is **404**.
- File storage goes through `IFileStorage` (`LocalFileStorage` exists); never write files directly.
- Tests: `tests/MyMassFuture.Application.Tests` (service tests on SQLite via `TestSupport`) and `tests/MyMassFuture.Api.Tests` (endpoint tests). Copy `OperationsTestHost`.
- One EF migration per feature; read the model snapshot diff before keeping it.

## Pattern map: new backend code copies Gurlal's existing code

**Rule (Abhishek, 2026-12-15): follow the same backend structure and practice Gurlal used.** Before writing a new feature, open the example below and mirror it: same folders, naming, result handling, test host. Do not invent a new style.

| You are adding | Copy this | Where |
|---|---|---|
| A controller | `LinkController`, `OfferFilesController`, `WorkItemsController`: `[Route("api/...")]`, `[Authorize(Policy = PolicyConstants.X)]` per action, thin methods returning `FromResult(await _service.XAsync(...))`, base class `ApiControllerBase`, responses `ApiResponse<T>` | `Api/Controllers` |
| A service | `LinkingService`, `WorkItemService`, `OfferFileService` behind an interface `ILinkingService` etc.; returns `ServiceResult<T>`; registered in `Application/DependencyInjection.cs` | `Application/Services/<Area>`, `Application/Interfaces/Services` |
| Data access | `ILinkingRepository` + `LinkingRepository`, `IWorkItemRepository` + `WorkItemRepository`; no `DbContext` in services; unit of work `IUnitOfWork`; registered in `Infrastructure/DependencyInjection.cs` | `Application/Interfaces/Repositories`, `Infrastructure/Repositories` |
| Models inside the app | `Application/Models/<Area>/*Models.cs` (internal shapes) vs DTOs sent to clients in `Shared/DTOs/<Area>` (records) | |
| Error codes | `LinkErrorCodes`, `OfferFileErrorCodes`, `WorkItemErrorCodes` in `Shared/Constants` | |
| Policies | `PolicyConstants` (`StudentAccount`, `Student`, `LinkedStudent`, `Guardian`, `ConsoleUser`, `Staff`, `StaffOperator`, `ProgramAdministrator`, `InstitutionUser`, `DeliveryReader`); the signed-in user comes from `ICurrentUser` (`StudentId`, `GuardianId`, `InstitutionId`, `IsPreview`) | `Shared/Constants`, `Application/Interfaces/Services/ICurrentUser.cs` |
| A grid (console list) | `OfferFileGrids`, `StudentGridService`: the shared grid service with values and export endpoints | `Application/Services/Grid`, `.../OfferFiles` |
| Seeds | `OfferSeed`, `WorkItemSeed`, `StudentSeed`: one class per area, called from `DatabaseSeeder`, idempotent, CSV from the seed folder | `Infrastructure/Seeding` |
| A migration | `20261215074451_OfferFilesAndWorkItems` (one per feature) | `Infrastructure/Migrations` |
| Files | `IFileStorage` and `LocalFileStorage`, settings in `Shared/DTOs/FileStorageSettings.cs`; tests use `TestSupport/InMemoryFileStorage` | |
| Service tests | `tests/MyMassFuture.Application.Tests/Operations/*Tests.cs` with `OperationsTestHost` | |
| Endpoint tests | `tests/MyMassFuture.Api.Tests/Operations/OperationsEndpointTests.cs` with `AuthApiFactory` | |

A guardian here is reached by a **secure link**, not an account. The existing `Guardian` policy and the guardian role path are for accounts; the link flow (E21) adds a separate authentication scheme and policy beside them. Do not extend the account path.

## The seed folder (important)

The seed loads CSV files from a folder named `Documents/seed` found by walking up from the API folder (marker file `institutions.csv`) or from `Seed:DataDirectory`. **That folder is not in the repository.** Without it the seed fails and many tests fail. The four files in `_requirements/build-pack/seed` (`institutions.csv`, `high_schools.csv`, `terms.csv`, `offer_file_FA2027_v1.csv`) are the same names; the v2 offer file (`offer_file_FA2027_v2.csv`) is also needed. Ask Gurlal to commit his `Documents/seed` and `Documents/docs/mymassfuture/profile-rule-cases.json`, or see step E01.

## Conventions in the front ends

- All server calls go through RTK Query slices in `src/api`. No `fetch` in components.
- Loading, empty and error states on every page. Money with `MoneyText`, dates with `DateText` (Eastern Time).
- Portal text goes through `t('key', 'English default')`; add Spanish keys in `src/i18n/es.json`.
- Console changes that alter data ask for a reason (except college form edits, which take an optional note).

## Git and safety rules

- Work on your own branch. **Never push to main or master.** Do not commit unless asked. The owner raises pull requests and manages branches.
- Never commit `appsettings*.json` local edits, `.env` files with values, user secrets, or database files.
- Never print or paste secret values; refer to setting **names** only.
- Do not run tests against any production system.
- The AI assistant stays a mock until told otherwise.

## Step protocol

See `README.md` in this folder. Short version: first non-Done step in `PROGRESS.md`, mark Doing, do it, verify with real numbers, mark Done with next step.
