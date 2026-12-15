> **Superseded 2026-12-15 (DECISIONS.md D-06):** Gurlal stopped and one session now builds both sides. Kept for reference only; follow `BUILD-ORDER.md`.

# Briefing: console session (Gurlal's Claude)

Paste the **first prompt** at the end of this file to start a session. Work from the repos `mmf-admin-console` and `mmf-backend-api`.

## Your job

1. Finish the DHE console, milestone by milestone (C3 to C11), **on the live API**: for each page, build the backend endpoints with tests, then bind the page, then check the personas.
2. Let **colleges and DHE edit the same college form directly, with every change logged** (C8b), and let colleges configure their additional-step requirements (C8c). Make the configuration pages that drive the portal work end to end: profile templates (including claim questions per institution and the guardian form), content blocks, acknowledgments, consents, email templates, program settings, rules, reference sets.
3. Build the **delivery worker** (sends a submitted claim to the college, retries, college acknowledges).
4. Give staff full sight of what the portal does: Student 360 with Guardians and consent requests, work queue (including locked accounts), corrections, document requests, audit.
5. Retire the console mocks area by area (task C12).

You do **not** build `/portal/*`, `/family/*`, `/public/*`, `/content/*` or the student portal UI. The portal session owns those. If you need something from them, add a line to **Asks** in `TASKS.md` and continue with another task.

## Read first, in this order

1. `README.md` (protocol), then `TASKS.md` (your tasks are owner `CS`).
2. `BINDING-MATRIX.md` part B and B.1.
3. `reference/DHE_CONSOLE_PLAN.md`: section 7 (roles and menu), section 8 (the API contract, 8.3 endpoints), the page specs near the end, section 12 (milestones) and 13 (definition of done).
4. `../implementation-plan-student-apis.md` sections 5 and 6, so you know what the portal needs from the console.
5. The backend as it is (`Application/Services/Grid`, `Profiles`, `Users`, `Students`, controllers, tests) and the console's `src/api`, `src/features`, `src/app/featureRoutes.ts`.

## What already exists (do not rebuild)

Backend: console and portal sign-in, demo personas, users CRUD and reset password, the grid services (list, column values, export), console lookups, the profile question bank, section library, profile templates (new version, validate, publish, retire, history, preview), the entity model, seed.
Console: shell, navigation by role, sign-in, change, forgot and reset password, users and roles pages, students list, template builder with rules and translations, section library, question bank, and the Reference and Content & Rules hub pages. Everything else shows "coming in Cn" (`featureRoutes.ts`).

## What the portal session needs from you, in order

| When | What | Task |
|---|---|---|
| Wave 0 | Read `DECISIONS.md`. Rule format is settled (your `ProfileRuleSet`); send the shared rule test cases file and confirm the builder covers claim questions per college | X1, C8a |
| Wave 1 | Template verification: `ClaimQuestions` per institution, `Profile`, `Guardian` audience; resolution order | C8a, X2 |
| Wave 1 | Work queue shows the lock item the portal creates; unlock with a reason | C3 |
| Wave 2 | Offer files, offers, claims, deliveries (and the worker); document requests | C5, C6, C7.3 |
| Wave 2 to 3 | Content blocks, acknowledgments, consents (versioned), email templates, program settings (claim window, guardian consent required, invite expiry days), task templates | C8 |
| Wave 3 | Student 360 and View-as-student preview token | C4 |
| Wave 4 | Guardians tab with consent requests; email templates for invite and consent | C4.4, C8.3 |

## Guardrails specific to you

- The contract is `reference/DHE_CONSOLE_PLAN.md` section 8. If a page needs a change, change the plan file, the types and the mock handler together, and add an **Ask** for the portal session.
- Every action that changes student data, settings, reference data, users or deliveries asks for a **reason** and writes an audit row.
- Institution users see only their college; another college's record is a 404. Check as Dana.
- Guardians have no account anywhere in the system. Do not add a guardian sign-in, guardian role sign-in or guardian user management to the console. Staff only **view** guardian invites and consents, resend and revoke with a reason.
- Keep the backend layering and the "warnings are errors" build. Tests for each endpoint: happy path, wrong role (403), wrong college (404), validation, audit row.
- Migrations: one per feature, check **Asks** first; the portal session adds one table (`ConsentRequest`) in Wave 4.
- Git: own branch, no pushes to main, no commits unless the developer asks, never commit `appsettings`, never print setting values.
- `_requirements/build-pack/CLAUDE.md` and parts of `_requirements/build-pack/docs` describe an **earlier XAF build that was removed**. The business rules (`03-business-rules.md`) and data model still guide you; the stack and layout in them do not.

## First prompt to paste

> You are the console session for MyMassFuture. Read `docs/plan/README.md`, then `docs/plan/AGENT-CONSOLE.md`, then `docs/plan/TASKS.md`. First do C-0.1 and C-0.2 and report the real numbers and what is live versus mocked. Then take the first `CS` task whose Needs are Done, mark it Doing with today's date, build the backend with tests, then the page, check the personas, and update `TASKS.md` and `BINDING-MATRIX.md`. Work on your own branch; do not push to main; do not commit unless I ask. If you are blocked on the portal session, write an Ask and take the next task.
