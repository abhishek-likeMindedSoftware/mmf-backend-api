# MyMassFuture: shared build plan (read this first)

> **Superseded for the step order by `../end-to-end-implementation-plan/` (2026-12-15).** This folder stays as the reasoning, decisions and contracts; build in the order in `../end-to-end-implementation-plan/02-STEPS.md` and log progress in its `PROGRESS.md`.

> **Update 2026-12-15:** Gurlal has stopped and committed his work. One session builds the console and the portal together, in the order in `BUILD-ORDER.md`, starting only when Abhishek says start (`DECISIONS.md` D-06, D-07). Where this README talks about two sessions, read it as one.

Written for: two Claude sessions (the **portal session**, Abhishek's, and the **console session**, Gurlal's) and the two developers driving them.
Date: 2026-12-15. This folder is the single source of truth for who builds what and what is finished.

## The goal

Every navigation item and every form in the **student/guardian portal** and the **DHE console** reads and writes through the real API. Then the mock layers are **deleted**, not hidden. Done means: both apps run with no mock handlers, a student can go from first sign-in to a claimed spot, a guardian can consent through a secure link, and staff can see and act on all of it.

## Files in this folder

| File | What it is | Who edits it |
|---|---|---|
| `README.md` | This protocol | Either, by agreement |
| `BUILD-ORDER.md` | **The build order**: slices that pair a console configuration screen with the portal screen that uses it, with done-when for each and a Before-production list | Abhishek |
| `DECISIONS.md` | Settled product decisions (rule logic on the server only; colleges and DHE edit the same form with full logging; delivery per requirements; additional-step requirements). Read before any task | Abhishek |
| `PROMPT-FOR-GURLAL.md` | The single prompt to start the console session | Abhishek |
| `TASKS.md` | The task board: every task, owner, dependencies, done-when, status | The task's owner flips the status and adds a one-line note |
| `BINDING-MATRIX.md` | Every portal route and form, and every console page, mapped to its API endpoints, backend status and mock to delete | Whoever finishes a binding |
| `PORT-FROM-MOCK.md` | Business rules that live only in the portal mock today and must move to the backend, and the full mock-retirement list | Portal session |
| `AGENT-PORTAL.md` | Briefing for the portal session | Portal session |
| `AGENT-CONSOLE.md` | Briefing for the console session | Console session |
| `reference/` | Copies of `DHE_CONSOLE_PLAN.md` (console contract, page specs) and `STUDENT_GUARDIAN_PORTAL_PLAN.md` (portal contract, mock rules). Their guardian sign-in parts are **superseded** by the secure-link design | Read only |
| `../implementation-plan-student-apis.md` | The reasoning: decisions, guardian secure-link design, consent flow, risks, open questions | Abhishek |

## What is current and what is stale

- **Current:** `mmf-backend-api` (layered .NET API), `mmf-admin-console` (React), `mymassfuture-studentportal` (React), this folder, `../implementation-plan-student-apis.md`.
- **Stale (earlier XAF/Blazor build, removed):** `../build-progress.md`, `_requirements/build-pack/CLAUDE.md` and the stack and layout parts of `_requirements/build-pack/docs`. The **business rules** (`03-business-rules.md`), data model and requirements text there still apply.
- **Superseded in the reference plans:** guardian sign-in with MyMassGov and invite acceptance after login. Use the secure-link and student-requested consent design instead.

## Ownership

| Area | Owner | Repo |
|---|---|---|
| Console pages and console-only APIs (`/console/*`, grids, templates, users) | **Console session (Gurlal)** | `mmf-admin-console`, `mmf-backend-api` |
| Student/guardian APIs (`/portal/*`, `/family/*`, `/public/*`, `/content/*`) and their services | **Portal session (Abhishek)** | `mmf-backend-api` (folders below) |
| Student portal UI and its binding to the API | **Portal session** | `mymassfuture-studentportal` |
| Entities, `DbContext`, migrations, `Program.cs`, DI | **Shared**: tell the other session before changing | `mmf-backend-api` |

Folder rule in the backend so the two sessions rarely touch the same file:
portal code goes in `Api/Controllers/Portal`, `Api/Controllers/Family`, `Api/Controllers/Public`, `Application/Services/Portal`, `Application/Services/Family`, `Application/Models/Portal`. Console code stays where Gurlal has it.

## How a session picks work

1. Open `TASKS.md`. Pick the first task **owned by you**, whose "Needs" are all `Done`, in the lowest-numbered open wave.
2. Set its status to `Doing` and put your name and the date in the note. Commit that line first, so the other session sees it.
3. Read the task's linked rows in `BINDING-MATRIX.md` and, for claim, tasks and guardians, the rules in `PORT-FROM-MOCK.md`.
4. Build it **backend first, with tests**, then bind the UI.
5. Check it against the **Definition of done** below. Only then set `Done` and fill in the evidence (test names, what you ran).
6. If you are blocked on the other session, set the task `Blocked`, write what you need under **Asks** at the bottom of `TASKS.md`, and take the next task. Do not wait and do not build the other side's work.
7. If you change an API shape, update `BINDING-MATRIX.md`, the portal's `src/api`/`@shared` types, the mock handler and the backend DTO **in the same change**, and add an Ask for the other session.

## Definition of done (every task)

1. Backend: controller, service, repository code follows the layering already in `mmf-backend-api`; DTOs in `Application/Models`; **tests** for the happy path, the wrong user (404 for another student's data, 403 for the wrong role), validation errors, and the audit row where data changes.
2. Backend builds and all tests pass. Report the real numbers (built, passed, failed, skipped). Never claim a pass you did not run.
3. Swagger shows the endpoint and matches `BINDING-MATRIX.md`.
4. UI (when the task has one): uses RTK Query through `src/api` only, shows loading, empty and error states, uses `MoneyText` and `DateText`, has Spanish keys for new text, and is checked at mobile width, dark mode and high contrast.
5. The page works with `VITE_API_MODE=live` as the seeded persona named in the task, with no console errors.
6. The matching mock handler is **kept until the whole area is bound**, then removed in the area's "retire mock" task (see `PORT-FROM-MOCK.md` section 3).
7. `TASKS.md` and `BINDING-MATRIX.md` are updated.

## Rules for both sessions

- **Branches:** work only on your own branch off the team's integration branch. **Never push to main or master**, never leave a branch tracking one. The developer opens pull requests. Never commit unless the developer asked.
- **Migrations:** one migration per feature. Before creating one, read the `Asks` section; if the other session has one in flight, take a different task. Read the model snapshot diff before committing.
- **Secrets:** never print or commit values from `.env` or `appsettings*.json`; name the setting only. Do not commit local `appsettings` edits.
- **Guardians never log in.** There is no guardian account, password or MyMassGov step. See the design in `../implementation-plan-student-apis.md` section 6.
- **Forms are configured, not coded.** Profile and claim questions come from published profile templates; never hard-code a field a university may change. **The portal has no rule logic** (`DECISIONS.md` D-01): the server builds and evaluates every form. Colleges and DHE edit the same college form with no approval, and **every change is logged** (D-02).
- **Honest reporting:** say what was run and what was not. Separate "already existed" from "I added".
- **Small steps:** one task, one change, one status update. Do not refactor beyond the task.

## Order of play (waves)

| Wave | Goal | Portal session | Console session |
|---|---|---|---|
| 0 | Both can build and test; read `DECISIONS.md`; agree X2 | B0.x, X2 | C-0.x, X2 |
| 1 | Sign-in, content, linking, home, profile live | B1 to B4, P1 to P4 | C3 work queue, C4 Student 360 first half |
| 2 | Offers, planning, tasks, documents, messages live | B5, B7 to B9, P5 to P9 | C5 offer files, C6 offers and claims, C7 data sources and document requests |
| 3 | Claim engine and configurable claim questions live | B6, P-DF, P10 | C8 content, consents and rules, template verification, deliveries worker |
| 4 | Guardian secure link and consent live | B11, P11 | C4 Guardians tab, email templates |
| 5 | Close out | B12, P12 retire mocks | C9 to C11, retire console mocks |

Thursday 2026-12-17 demo: nothing in waves 3 and 4 starts before it.
