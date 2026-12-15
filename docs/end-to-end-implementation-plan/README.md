# End-to-end implementation plan

Written for: whoever builds next (Abhishek's Claude session today, Gurlal or any other developer or Claude session if limits stop us), so work can be picked up at any step without asking anyone.
Date: 2026-12-15. Project: MyMassFuture, Massachusetts DHE Direct Admissions.

## What this folder is

One ordered list of **small, self-contained steps** that takes the product from today's state to: every main flow wired through the real backend, the DHE console and the student portal built side by side, and the remaining pieces shown as clearly labelled pages on mock data.

Read in this order:

| File | Read it to learn |
|---|---|
| `README.md` | This protocol |
| `HANDOVER.md` | How to run everything, the conventions, the git and safety rules. **Start here if you are new.** |
| `00-STATE-OF-PLAY.md` | What exists today (backend, console, portal) after Gurlal's latest commit, and the baseline numbers |
| `01-SCOPE.md` | What is built live, what is functional with local storage, what is a mock-built page, what stays mock |
| `02-STEPS.md` | **The step list.** Every step: goal, backend, console, portal, how to verify, done-when |
| `03-CONSOLE-PAGES.md` | Every console page and whether it is live, built on mock data, or later |
| `PROGRESS.md` | The log. **Update it after every step.** It says what is done, what is half done, and what is next |

Related older material (still valid for reasoning and contracts): `../plan/DECISIONS.md` (settled product decisions), `../plan/BINDING-MATRIX.md` (endpoint per page), `../plan/PORT-FROM-MOCK.md` (rules to port from the portal mock), `../plan/reference/` (console and portal contracts), `../implementation-plan-student-apis.md` (guardian link and consent design).
Where `../plan/` talks about two sessions (portal and console) or about Gurlal's separate stream, this folder replaces it: **one builder, in order, step by step**.

## The working protocol (the part that keeps us from getting stuck)

1. Open `PROGRESS.md`. Find the first step that is not `Done`. If a step is `Doing` or `Half`, finish it first; its note says what is already in place.
2. Mark it `Doing` (date, who) in `PROGRESS.md` **before you start**.
3. Do only that step. Backend first with tests, then console, then portal. Wire the logical happy path first; add depth only if time allows.
4. Verify exactly as the step says (commands are in `HANDOVER.md`). Record **real numbers** (built, passed, failed). Never write "passed" for something you did not run.
5. Mark it `Done` and write: what changed (files), what was verified, anything left over, and the **next step**. If you must stop mid-step, mark it `Half` and list exactly what is finished and what is not, so the next person starts from there.
6. Keep each step small. If a step is turning out too big, split it in `02-STEPS.md` (add `E12a`, `E12b`) and say so in `PROGRESS.md`.
7. If a decision is needed, decide by the requirements first (`_requirements/functional-requirements/functional-requirements-v1.0.txt`), then by the settled decisions, then by the simplest option, and write the decision into `../plan/DECISIONS.md`.

## Principles

- **Main flows live; everything else mock or mock-built.** Do not go deep into extras.
- **Server owns the rules.** Forms, rules, validation, claimability, and blockers live on the server. The portal and console share no code.
- **Configuration drives the portal.** One screen in the console configures; the portal screen uses it.
- **Preloaded data.** The database starts with the demo data already loaded (seed), so every flow can be shown from the first minute.
- **Submitted is final.** A submitted claim cannot be edited; only withdraw or change selection.
- **No email in the demo.** Links are shown with a Copy link button.
- **Documents live on local disk behind a storage interface.**
