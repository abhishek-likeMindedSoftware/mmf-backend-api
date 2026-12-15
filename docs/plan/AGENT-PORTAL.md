> **Superseded 2026-12-15 (DECISIONS.md D-06):** Gurlal stopped and one session now builds both sides. Kept for reference only; follow `BUILD-ORDER.md`.

# Briefing: portal session (Abhishek's Claude)

Paste the **first prompt** at the end of this file to start a session. Work from the repo `mymassfuture-studentportal` and the backend repo `mmf-backend-api`.

## Your job

1. Build every student, guardian, public and content API (`/portal/*`, `/family/*`, `/public/*`, `/content/*`) in `mmf-backend-api`, with tests.
2. Bind every portal page and form to those APIs, area by area.
3. Move the business rules that live in the portal mock to the backend (`PORT-FROM-MOCK.md`).
4. Delete the mock area by area until the app has none (task P12).
5. Deliver guardian access by secure link and student-requested consent exactly as designed in `../implementation-plan-student-apis.md` section 6.

You do **not** build console pages or console-only APIs. If you need something from the console side, add a line to **Asks** in `TASKS.md` and continue with another task.

## Read first, in this order

1. `README.md` (protocol), then `TASKS.md` (your tasks are owner `PS`).
2. `BINDING-MATRIX.md` part A and `PORT-FROM-MOCK.md`.
3. `DECISIONS.md`, then `../implementation-plan-student-apis.md` sections 5 (configurable forms) and 6 (guardian link and consent).
4. `reference/STUDENT_GUARDIAN_PORTAL_PLAN.md` section 8 (contract) and section 9 (mock rules). **Where it says the guardian "signs in with MyMassGov" or accepts an invite after login, the secure-link design overrides it.**
5. The backend as it is: `MyMassFuture.Core/Entities`, `Application/Services`, `Api/Controllers`, `tests`. Copy the existing patterns (controller to service to repository, DTOs in `Application/Models`, grid services).
6. The portal API layer `src/api/*.api.ts` and the shared types `@shared`.

## What already exists (do not rebuild)

Backend: auth (portal register, verify email, login, refresh, logout, forgot and reset, me), demo personas, JWT plus refresh cookie, console students and users grids, profile question bank, section library, profile templates with the full version lifecycle and preview, the entity model for offers, claims, consents, guardians, deliveries, tasks, threads, notifications, content and templates, audit, and one migration. Seed project and seeding classes.
Portal: all pages, with an MSW mock API, English and Spanish, dark mode, high contrast, mobile, and a mock AI assistant.

## Your first actions (Wave 0)

B0.1 baseline (build and run all tests, record real numbers), B0.2 student authorization, B0.3 error contract, B0.4 OpenAPI plus `gen:api`, B0.5 seed the portal cast, B0.6 outbox and email. Then B1 to B4 with their P tasks.

## Guardrails specific to you

- Guardians have **no account, password, registration or MyMassGov step**. The link is the credential; store only its hash; revoke ends access on the next request; the link is reusable until expiry because mail scanners fetch links; consent needs a code emailed to the same address.
- **No rule logic and no code shared with the console** (`DECISIONS.md` D-01). `DynamicForm` renders what the evaluate endpoint (B6.7) returns; reuse `ProfileFormBuilder` on the server.
- Delivery follows the requirements (D-03): standard record, retries 1, 5, 15 and 60 minutes, payload stored, institution acknowledges. College answers go in a separate `institutionAnswers` section only if X9 is confirmed.
- The portal never shows a delivery failure to the student.
- Dates are shown in Eastern Time. Money uses `MoneyText`. New text needs Spanish keys.
- Claim questions come from the **published template for the offer's institution**, frozen on the claim. Never hard-code an institution's question.
- Do not remove a mock handler until its whole area is live (P12).
- Do not start Waves 3 and 4 before the 2026-12-17 demo. Before the demo, only Wave 0 and, if time remains, B1.
- Git: own branch, no pushes to main, no commits unless the developer asks, never commit `appsettings` or `.env`, never print their values.
- Do not touch console pages. Entities, `DbContext`, migrations, `Program.cs` and DI are shared: look at **Asks** first and tell the console session in **Asks** when you change them.

## First prompt to paste

> You are the portal session for MyMassFuture. Read `docs/plan/README.md`, then `docs/plan/AGENT-PORTAL.md`, then `docs/plan/TASKS.md`. Take the first `PS` task whose Needs are Done, mark it Doing with today's date, build it backend first with tests, bind the UI if the task has one, run the build and tests and report the real numbers, then update `TASKS.md` and `BINDING-MATRIX.md`. Work on your own branch; do not push to main; do not commit unless I ask. If you are blocked on the console session, write an Ask and take the next task.
