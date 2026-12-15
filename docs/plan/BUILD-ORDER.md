# Build order: console and portal, side by side

Written for: Abhishek, and the one Claude session that builds both sides.
Status: **plan only. Nothing starts until Abhishek says "start".** Decisions are in `DECISIONS.md` (D-06, D-07). Task details (tasks, done-when, endpoints) are in `TASKS.md`, `BINDING-MATRIX.md`, `PORT-FROM-MOCK.md`.

## Scope rule (Abhishek, 2026-12-15): main flows live, everything else stays mock

Do **not** go deep into extra features. Wire only the main flows to the real backend; anything outside them keeps running on the mock through the per-area live switch, and is not touched.

**Wired live (the main flows):**
- Sign-in and the demo cast.
- Content text (console edit, portal shows).
- Profile form (console template, portal fills it, server-driven).
- Linking and the work-queue unlock.
- Offers (list, detail, compare, planner totals) with offers in the database.
- Claim wizard, including the college's own questions step, edited by the college or DHE with every change logged.
- Submit, delivery to the (fake) college endpoint, the college acknowledging in Deliveries, the student's tracker.
- Guardian secure link and student-requested consent, with the Copy link buttons.
- Console pages these flows need: students, Student 360 (basic), work queue, offers, claims, deliveries, content, profile templates, college forms, audit log.

**Stays mock (not built now):** AI assistant, documents and document requests, messages and notifications, activity feed depth, checklist rules beyond the basics, additional-step requirements, reports and the report builder, overview dashboard depth, saved views, data sources and field mappings, offer-file import (offers come from the seed), emails, View as student, Spanish for server text.

Slices 8 and 9 below are therefore **not planned for now**; slices 0 to 7 are the target.

## Rule for the whole build: wire the flow first, then deepen

When Gurlal has committed and taken his break, and Abhishek says start: (1) pull his commit and list what changed against this plan, fixing the plan where it differs; (2) build slice 0; (3) for each slice, first wire the **logical happy path end to end** (console screen, backend, portal screen, all live), with the simplest working version of each part; (4) only then add the depth (filters, edge cases, extra tests, polish). The order of the slices is the order of the user's story: content, profile, linking, offers, college questions, submit and deliver, guardian consent, tasks and documents, overview.

## How a slice works

Each slice is a **pair**: something DHE (or a college) configures or acts on in the **console**, and the **portal** screen that uses it. Build the backend once, then the console screen, then the portal screen, then check both with the live API and **no mock for that area**. A slice is done only when you can do it in the console, switch to the portal, and see the effect.

Checks for every slice (short, from `README.md` definition of done): backend tests pass with real counts reported; the console screen checked as the right persona (Erin admin, Luis analyst, Dana college, read-only); the portal screen checked as the right student at mobile width and in dark mode; Spanish keys present for new portal text; the area's mock handler removed only when the slice is done.

## Slice 0. Start: Gurlal's commit, baseline, ground rules

| Do | Tasks |
|---|---|
| Pull Gurlal's commit into both clones (read-only first: what changed since the clone). Build and test the backend and the console; report real numbers. Note what is live and what is mocked in the console. | B0.1, C-0.1, C-0.2 |
| Student authorization (a student sees only their own rows), error contract, OpenAPI plus type generation, outbox and email sender | B0.2, B0.3, B0.4, B0.6 |
| Seed the demo cast and the portal fixtures into the backend (29 colleges, programs, lookups, content, acknowledgments, consents, term, Maya, Ana, Jordan, Lin, Taylor, offers, a claim) | B0.5, X5 |
| Per-area live switch in the portal so unfinished areas keep working on the mock | P0.1, P0.2 |
| **Done when:** both build and tests pass; signing in as Maya through the portal works against the live API for sign-in only; everything else still mock. | |

## Slice 1. Text and content: DHE edits the words, the portal shows them

- Console: content blocks editor with preview, publish, English and Spanish (C8.1).
- Portal: landing, support, help text from the API (B1, P1).
- **Demo beat:** Erin changes the landing headline and publishes; the landing page shows it.

## Slice 2. The profile form: DHE configures, the student fills

- Console: the existing template builder (confirm it, C8a).
- Backend: profile form from `ProfileFormBuilder`, the **evaluate endpoint** (B6.7 for the profile form), save answers, completion (B4.1).
- Portal: `DynamicForm` as a pure renderer (P-DF); My Profile and the Welcome profile step on it; contact, address, corrections, preferences (B4.2, P4); home, welcome, onboarding, nav counts (B3, P3).
- **Demo beat:** Erin adds a question or a show-when rule to the Profile template and publishes; Maya sees it, answers it, and hidden fields appear and vanish by the rule.

## Slice 3. Linking and the work queue

- Portal: find my record, verify identity, lock after three failed sets (B2, P2).
- Console: work queue, work item, unlock with a reason (C3); student list stays.
- **Demo beat:** Jordan links; Lin fails and is locked; Luis unlocks Lin from the work queue; Lin continues.

## Slice 4. Offers and planning

- Console: offer file upload, row errors, fix, publish (C5); offers list and detail, college view (C6.1); reference sets for colleges and programs (C8.4, minimal).
- Portal: My Offers, offer detail with the claimability rules, compare, explore, institution page, cost planner with server totals (B5.1, B5.2, B5.3, B6.2 rules, P5).
- **Demo beat:** Erin publishes an offer file; Maya's offers update; compare and planner use server numbers.

## Slice 5. College claim questions: the centre of the configuration story

- Console: **"Our claim questions"**: a college user (Dana) and DHE (Erin) edit the same college form directly, **no approval, every change logged with before and after**; global questions are reused or copied, never edited; restore an old version; "Form changes" in the audit log; Dana sees only Salem State (C8b, C9.2).
- Backend: resolve the form for a claim (D-07 X2: college and term, college, DHE term default, global default; replace, not merge; frozen when the claim starts) (B6.3).
- Portal: claim steps 1 to 6 with the conditional step **"Questions from {college}"** rendered by `DynamicForm` (B6.1, B6.2, B6.7, P10).
- **Demo beat:** Dana adds a question for Salem State and publishes; Erin edits it after; the audit shows both; Maya starts a claim at Salem State and answers it; a UMass Lowell student does not see it.

## Slice 6. Submit, deliver, acknowledge

- Backend: submit with every blocker, acknowledgments and consents stored with versions, confirmation, email, receipt, withdraw and change selection (B6.4, B6.5); delivery created at submit (B6.6).
- Console: claims list and detail, deliveries with payload viewer, the **sending worker** with the requirements' retries (1, 5, 15, 60 minutes, 5 attempts), a fake college endpoint for the demo, institution acknowledge, staff resend (C6.2, C6.3); college answers under `institutionAnswers` (B6.8).
- Portal: review, confirmation, tracker (never shows a failure), activity (B10, P9).
- **Demo beat:** Maya submits; the delivery goes out; Dana acknowledges in the console; Maya's tracker shows "Received by college".

## Slice 7. Guardian secure link and consent

- Backend: invite with hashed token and expiry, family session from the link, permission-filtered read-only view, revoke at once, **consent request by the student**, consent by typed name and tick, submit gate (B11.1 to B11.4).
- Portal: Family Access (invite, permissions, resend, remove, ask to consent, status); guardian pages with no sign-in: open link, family view, consent page (P11); the "Waiting for your guardian's consent" gate on submit.
- Console: Student 360 Guardians tab with invitation and consent status (C4.1, C4.4). **No email and no Outbox page in the demo:** the portal shows the invite and consent links with a Copy link button.
- **Demo beat:** under-18 Maya cannot submit; she invites Ana and asks her to consent; the demo opens the copied link as Ana; Ana sees the plan and consents; Maya submits.

## Slice 8. Checklist, documents, messages

- Console: document requests (C7.3), Student 360 tabs for tasks, documents, messages (C4.1), profile corrections (C4.3), task templates and program settings (C8.4).
- Portal: checklist from rules, documents upload and download, messages and notifications, activity (B7.1, B8, B9, P6 to P9).
- **Demo beat:** Dana requests a document; Maya sees a task, uploads; Dana accepts; the task completes.

## Slice 9. Overview, reports, additional steps, close-out

- Console: overview and standard reports (C10.1, C10.2 minimal); **additional-step requirements** stage A for colleges (C8c, B6.9); audit log page (C9.2); Student 360 and View as student preview (C4.2, B11.5).
- Close-out: retire the mocks area by area (P12, C12), the live Playwright script for the demo (P13), accessibility pass, short security review of the two link flows (B12).

## What fits before Thursday

Honest view: the Thursday demo (2026-12-17) is two days away. Slices 0 to 3 are the realistic target; slices 4 to 9 follow. Because of the per-area live switch, **unfinished areas keep running on the mock**, so the demo is never worse than today. Slice 5 (college claim questions) and slice 7 (guardian link) are the two most visible stories; if only one more is possible after slice 3, I recommend slice 5.

## Before production (not for the demo)

Taken as the easy path for now; each must be revisited:
1. **Consent needs more than the link:** add the emailed code before a guardian signs, and get DHE's written approval of link access instead of MyMassGov sign-in (X3).
2. **Stale drafts:** freezing the form when a claim starts can leave a student on an old college form for months. Follow the newest version until the first saved answer.
3. **Real email sender and document storage** (X6), virus scanning on uploads.
4. **Rule evaluation round trip:** if the evaluate call feels slow, add instant show-hide in the portal later; the rules are already in the response.
5. **Additional steps stage B** (student questions and uploads delivered to the college) once DHE confirms.
6. **Tell DHE** colleges edit their own forms and that some claims have a seventh step (X8); confirm the extra delivery section with each college channel (X9).
7. **MyMassGov** student sign-in replaces email and password.
8. **Security and audit pass** (B12), load check, deployment notes, removal of the demo personas and demo reset in production.
9. The AI assistant becomes real or stays labelled (X7).
