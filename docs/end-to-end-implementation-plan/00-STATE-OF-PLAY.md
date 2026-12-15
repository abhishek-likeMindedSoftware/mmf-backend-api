# State of play (2026-12-15, after Gurlal's latest commit)

Pulled: `mmf-backend-api` main `2ed47b7` "Add offer files, linking and work queue APIs (B5, B6)"; `mmf-admin-console` main `888be81` "Add Work Queue and Offer Files pages on the live API (C3, C5)". Both are fast-forward pulls onto the earlier initial commits, nothing of ours was in them.
The student portal (`mymassfuture-studentportal`) is ours and unchanged by this pull.

## Backend (`mmf-backend-api`): what exists

| Area | Endpoints | Notes |
|---|---|---|
| Auth | `api/auth`: portal register, family register (account-based guardian path, **not used going forward**), verify email, portal login, console login, refresh, logout, forgot and reset password, change password, me, console me; `api/auth/demo`: personas, sign in as a persona | JWT plus refresh cookie; `Demo:Enabled` for personas |
| Console lookups | `api/console/lookups`, `students/lookup` | |
| Users and roles | `api/console/users` CRUD, reset password, grid values and export; `api/console/roles` list | |
| Students (console) | grid, `GET {id}` (Student 360 header, counts, actions), `{id}/linking`, `unlock`, `link`, `unlink` | New |
| **Linking (portal)** | `api/portal/link`: `find`, `questions`, `verify`, `summary` | **New, matches the portal contract.** `LinkingService`, `IdentityQuestionBuilder`; locks after failed sets and creates work items |
| Work queue | `api/console/work-items`: grid, values, export, counts, detail, assign, resolve | New; `WorkItemFactory` creates items from other services |
| Offer files | `api/console/offer-files`: list, upload, detail, records, offers, history, validate, reprocess, preview, publish, fix, export | New; validator and publisher; originals through `IFileStorage` |
| Profile library and templates | sections, questions, templates with new-version, validate, publish, retire, history, preview, preview check | From the first commit; `ProfileFormBuilder`, `ProfileRuleEvaluator` |
| File storage | `IFileStorage`, `LocalFileStorage` | New; reuse for documents |
| Seeds | `ReferenceDataSeed`, `ContentSeed`, `ProfileTemplateSeed`, `AccountSeed`, `StudentSeed` (Maya, Ana's guardian access, Jordan, Lin, generated students), `OfferSeed` (offer file v1 published with 1,104 rows, v2 validated with errors), `WorkItemSeed` (WQ-1042 for Lin) | Needs a `Documents/seed` CSV folder that is **not in the repo** (see below) |
| Migrations | `InitialMigration`, `20261215074451_OfferFilesAndWorkItems` | |

**Not in the backend yet:** `/portal/*` (except linking), `/family/*`, `/public/*`, `/content/*`, claims, deliveries and the sending worker, guardians (student side and link), consent requests, documents, document requests, tasks, messages and SignalR, notifications, activity, content editor endpoints, console claims, offers, deliveries pages' endpoints, audit log page endpoint, reports, overview.
**Not seeded:** claims, tasks, threads, documents, notifications, activity, document requests.

## Console (`mmf-admin-console`): what exists

Built and on the live API: sign-in and password pages, Users, Roles, Students list, Profile templates list and builder, Section library, Question bank, **Work Queue and Work Item pages** (assign, resolve, link, unlock), **Offer Files list and detail** (upload, fix a row, reprocess, publish), Reference and Content and Rules hub pages. Console default mode is live against `https://localhost:7101` via the dev proxy. Everything else still shows "coming in Cn". See `03-CONSOLE-PAGES.md`.

## Portal (`mymassfuture-studentportal`): what exists

All pages on an MSW mock API (English and Spanish, dark mode, high contrast, mobile, guardian pages, mock AI assistant). The linking calls match Gurlal's new `api/portal/link` endpoints.

## Baseline results (2026-12-15)

| Check | Result |
|---|---|
| Backend `dotnet test MyMassFuture.sln` | Build succeeded. **MyMassFuture.Application.Tests: 289 total, 208 passed, 75 failed, 6 skipped.** The Api.Tests result was not captured in the output tail; re-run in E01 |
| Likely cause of the failures | The seed and some tests read CSV files from a `Documents/seed` folder (and `Documents/docs/mymassfuture/profile-rule-cases.json`) that is **not in the repository**. One failing test was inspected: "Sequence contains no elements" (no seeded data). **Not yet confirmed for all 75; confirm in E01** |
| Console and portal checks | Not run yet (E01) |

A folder `MyMassFuture/Documents/seed` was started by a command that was interrupted; it may contain copies of the four CSV files from `_requirements/build-pack/seed` (`institutions.csv`, `high_schools.csv`, `terms.csv`, `offer_file_FA2027_v1.csv`). The v2 offer file (`offer_file_FA2027_v2.csv`) is not among them. **E01 must finish this**: ask Gurlal for his `Documents/seed` and the rule cases file, or generate v2 from `06-seed-data.md`.

## Differences from what the earlier plan assumed

- Linking (B2) is **done by Gurlal**, in the portal's own contract.
- Work queue (C3) and offer files (C5) are **done** in the console.
- Student authorization policies already exist; E02 shrank.
- The console runs on the live API by default; its mock folder is only needed for the "mock-built" pages.
