# Task board

> **Change 2026-12-15 (DECISIONS.md D-06):** one session builds both the console and the portal, so the owner codes PS and CS no longer separate work and the Asks table is not used. The tasks, dependencies and done-when below are still the master list. **The order to build in, as pairs of console and portal screens, is `BUILD-ORDER.md`.** All X decisions except X8 are taken (D-07).

Owner codes: **PS** = portal session (Abhishek), **CS** = console session (Gurlal), **Both** = agree first.
Status: `Todo`, `Doing`, `Blocked`, `Done`. When you change a status, add a short note at the end of the row: who, when, evidence.
"Needs" lists task IDs that must be `Done` first. Endpoint paths are in `BINDING-MATRIX.md`; rules to port are in `PORT-FROM-MOCK.md`.
Today's state when this board was written (2026-12-15): backend has sign-in, users, students grid, profile library and templates; console has shell, sign-in, users, roles, students list, templates pages, two hubs. **Everything below is Todo** unless marked.

---

## X: decisions that unblock work (both sessions)

| ID | Decision | Owner | Done when | Status |
|---|---|---|---|---|
| X1 | **Rule logic.** Settled: server only, no shared code, existing `ProfileRuleSet` format (see `DECISIONS.md` D-01) | Done | Decision recorded 2026-12-15. Remaining work moved to B6.7 (evaluate endpoint) and P-DF | Done |
| X2 | **Template resolution**: which published template applies (college and term, college, term default, global); the version is frozen on the claim when it starts. Colleges and DHE edit the same college form (D-02) | Both | Written in `DECISIONS.md` and agreed; test cases listed | Open |
| X3 | **Guardian by secure link** (replaces "sign in with MyMassGov"): DHE sign-off, plus the extra emailed code before a consent | Abhishek | Written yes or no from DHE; if no, B11 changes | Todo |
| X4 | **Migration owner per week** and the integration branch name | Both | Line added to Asks below | Todo |
| X5 | **Who owns reference data seeds** (29 institutions, programs, high schools, terms, lookups, content, acknowledgments, consents): portal mock data moves into backend seeds | Both | One owner named; PS ports the portal fixtures (`PORT-FROM-MOCK.md` section 3) into `Seeding/` | Todo |
| X6 | **Production email sender** (invites are the first critical email) and document storage location | Abhishek | Chosen and named (setting names only) | Todo |
| X8 | **Tell DHE** colleges can configure their own forms and additional-step requirements (requirement change on record, `DECISIONS.md` D-02, D-04). Non-blocking | Abhishek | Message sent; reply filed | Todo |
| X9 | **Extra `institutionAnswers` in the delivery payload** (D-03): DHE and colleges confirm the channel accepts it. Non-blocking | Abhishek | Confirmed or answers kept console-only | Todo |
| X7 | **Real AI assistant**: build, buy or leave as mock for launch | Abhishek | Decision recorded; if build, task P14 gets a design | Todo |

---

## B: portal-facing backend (PS). All in `mmf-backend-api`.

### Wave 0: foundations

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| B0.1 | **Baseline.** Restore, build, run all tests; record the numbers here | PS | none | Build ok; test counts written in the note; failures listed with causes | Todo |
| B0.2 | **Student authorization.** `ICurrentStudent` (student id from the signed-in user), policy `Student`, repository helpers that always filter by student; wrong student gets 404 | PS | B0.1 | Tests: Maya cannot read Jordan's offer, claim, document, thread by id | Todo |
| B0.3 | **Error contract.** One problem-details shape with the portal's `ErrorCode` list (`CLAIM_WINDOW_CLOSED`, `CLAIM_ACTIVE_EXISTS`, `CLAIM_STEP_INCOMPLETE`, `CLAIM_GUARDIAN_CONSENT_REQUIRED`, `CLAIM_NO_GUARDIAN`, `CLAIM_OFFER_UNAVAILABLE`, and the rest in `@shared`) and per-field validation errors | PS | B0.1 | Test per code; portal shows field errors from the server unchanged | Todo |
| B0.4 | **OpenAPI and types.** Swagger document is stable; portal gets `npm run gen:api` and a diff report against `@shared` | PS | B0.1 | Report lists every difference between `@shared` and Swagger | Todo |
| B0.5 | **Seed the portal cast and data.** Port `mocks/seed.ts` and fixtures: personas `maya`, `maya-fresh`, `maya-new`, `ana`, `jordan`, `lin` (locked), `taylor`; offers, term and claim window, claim for Maya, tasks, documents, threads | PS | X5 | `Seed` run produces the same cast; a test signs in as each | Todo |
| B0.6 | **Outbox and email.** Notification outbox, email template codes seeded, dev sender (pickup folder) | PS | B0.1 | Sending a test email writes a file in dev; failed send retries and is audited | Todo |

### Wave 1: sign-in, content, linking, home, profile

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| B1 | **Public and content.** `GET /public/landing`, `/public/support`, `GET /content/{key}?lang=` from `ContentBlock` (published version, language, fallback to English) | PS | B0.2, B0.5 | Tests: language fallback, unpublished not served; no auth needed | Todo |
| B2 | **Linking.** `POST /portal/link/find`, `/link/questions`, `/link/verify`, `GET /link/summary`. Uses `IdentityQuestion` and `LinkAttempt`. After 3 failed sets the account locks and a `WorkQueueItem` is created. Unlock is the console's job (C3) | PS | B0.2, B0.5 | Tests: success, wrong answers three sets, locked response, work item created, no hint about which answer was wrong | Todo |
| B3 | **Me, home, welcome, onboarding, nav counts, lookups.** Extend `/auth/me` (student name, linked flag, onboarding step, language, preview flag); `GET /portal/home`, `/nav-counts`, `/welcome`; `PUT /onboarding`, `POST /onboarding/skip`, `/complete`; `GET /portal/lookups` | PS | B2, B7.1 | Home shape equals the portal's `HomeDto`; counts match real rows | Todo |
| B4.1 | **Profile read and save** from the published **Profile** template (`GET /portal/profile`, the form as `ProfileFormBuilder` produces it, with answers). Answers into `ProfileAnswer` under a `ProfileSubmission`. Reuse the builder; do not re-implement rules | PS | B3 | Test: answers round-trip; completion percent; template version recorded | Todo |
| B4.2 | **Contact, address, corrections, preferences.** `PUT /profile/contact`, `POST /profile/address`, `POST /profile/corrections`, `GET/PUT /preferences`. `FieldPolicy` decides direct edit or correction request; a request creates a `ProfileChangeRequest` and a work item | PS | B4.1 | Tests: editable field saves, locked field becomes request, audit rows | Todo |

### Wave 2: offers, planning, tasks, documents, messages, activity

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| B5.1 | **Offers.** `GET /portal/offers` (filters, sort), `/offers/{slug}`, save, note, `POST /offers/{slug}/questions` (creates a thread). Offer detail includes claimability from rules in `PORT-FROM-MOCK.md` 1.1 | PS | B0.5, B6.2 | Test per claimability reason | Todo |
| B5.2 | **Compare and institutions.** `GET /portal/compare?o=`, `/institutions` (map list, filters), `/institutions/{slug}` | PS | B5.1, X5 | Matches the portal's compare and explore data | Todo |
| B5.3 | **Plans.** `GET/PUT /portal/plans/{slug}` on `AffordabilityPlan`; server returns computed totals using the same formulas as `features/planner/calc.ts` | PS | B5.1 | Test: formulas against the portal's calc test values | Todo |
| B7.1 | **Tasks.** Generate and complete checklist tasks per `PORT-FROM-MOCK.md` 1.3; `GET /portal/tasks`, `POST /tasks/{id}/done`; document requests become tasks | PS | B0.5 | Tests: each rule condition, due-date rules, sort stage order | Todo |
| B8 | **Documents.** `GET /portal/documents`, `POST` multipart upload, `DELETE`, file download. Type and size limits from `PORT-FROM-MOCK.md` 1.4. Storage behind an interface | PS | X6, B0.2 | Tests: allowed and rejected types, size cap, another student's file 404, audit | Todo |
| B9.1 | **Threads.** `GET/POST /portal/threads`, `/threads/{id}`, `/threads/{id}/messages`, `/threads/{id}/read` | PS | B0.2 | Student sees only own threads; unread count feeds nav counts | Todo |
| B9.2 | **Notifications.** list (paged), read, read-all, `GET/PUT /notification-preferences` | PS | B0.6 | Quiet channels respected; counts feed nav | Todo |
| B10 | **Activity.** `GET /portal/activity?filter=&page=` from `ClaimEvent` and student events | PS | B6.1 | Filters work; wording matches mock events | Todo |

### Wave 3: claim engine

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| B6.1 | **Claim lifecycle.** `GET /portal/claims/current`, `POST /claims` (start or resume, discard draft), `PUT /claims/{n}/steps/{1..5}`, `GET /claims/{n}/review`, `DELETE /claims/{n}` (draft). Claim number sequence | PS | B5.1, B0.5 | Tests: one draft per student, resume, step validation | Todo |
| B6.2 | **Claim rules.** Port `claimability`, `windowIsOpen`, `stepChecks`, `blockers` (`PORT-FROM-MOCK.md` 1.1 and 1.2) as server rules, all reading **settings** (window, guardian-consent flag) not constants | PS | B6.1 | One test per rule and per error code | Todo |
| B6.3 | **Dynamic claim questions.** `GET /portal/claims/{n}/form` returns the published `ClaimQuestions` template for the offer's institution (X2), frozen on the claim; saving validates server-side | PS | X2, B6.1, C8a | Two institutions return different forms; republish mid-claim does not change an open claim | Todo |
| B6.4 | **Submit and confirmation.** `POST /claims/{n}/submit` (re-runs every blocker, writes acknowledgments and consents with template versions), `GET /confirmation`, `/email`, receipt PDF | PS | B6.2, B0.6 | Tests: each blocker blocks; acknowledgments stored with version; email written | Todo |
| B6.5 | **Withdraw and change selection.** `POST /claims/{n}/withdraw`, `/change-selection` | PS | B6.4 | Tests: reason required; old claim withdrawn, delivery cancelled or noted; audit | Todo |
| B6.6 | **Delivery handoff and tracker.** Submit creates a `Delivery` (Pending) for the institution channel; the student tracker shows Submitted, Sent, Received, and **never shows "failed"** (shows "still sending"). The worker that sends is **C6.3** | PS | B6.4, C6.3 | Tracker states match `trackerFor`; failed delivery shown as queued | Todo |
| B6.7 | **Evaluate endpoint.** `POST /portal/claims/{n}/form/evaluate` (and the same for the profile form) takes the answers typed so far and returns the form state from `ProfileFormBuilder`: what is visible, what is required, calculated values, per-field errors, completeness. Nothing is saved. The server is also the check on step save and submit (D-01) | PS | B6.3 | Tests: show-when hides and un-requires; require-when requires; calculation updates; unknown fact is blank; another student's claim 404 | Todo |
| B6.8 | **Delivery payload for college answers.** Questions marked "include in delivery" go into a separate `institutionAnswers` section of the stored payload; standard fields unchanged (D-03, X9) | PS | B6.6, C6.3 | Payload viewer shows the section; unflagged questions never appear | Todo |
| B6.9 | **Additional-step requirements for students.** Offer detail and checklist show the college's requirements (D-04 stage A); the offer-file note wins when present. Stage B (questions and uploads delivered to the college) only after DHE confirms | PS | B5.1, C8c | Student sees the college's text in EN and ES; deadline shown in Eastern Time | Todo |

### Wave 4: guardians, family secure link, consent

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| B11.1 | **Student side.** `GET/POST /portal/guardians`, `PUT /guardians/{id}` (permissions), `POST /{id}/resend` (new token, old dies), `DELETE /{id}` (revoke). Token random, only the hash stored; expiry from setting "Guardian Invite Expiry Days"; invite email | PS | B0.6, X3 | Tests: hash only stored; resend invalidates old; revoke ends access; cap on invites | Todo |
| B11.2 | **Family link and session.** `GET /family/open/{token}` exchanges the token for a short family session (cookie, scoped to one student, separate scheme from student and staff); marks Active on first open; `GET /family/me`, `/family/students/{id}/plan` filtered by the three permissions. Every request re-checks the access row | PS | B11.1 | Tests: expired, revoked, wrong token (generic response), cookie cannot reach `/portal` or console, revoke ends next request, scanner prefetch does not burn the link | Todo |
| B11.3 | **Consent request.** New `ConsentRequest` entity and migration. `POST /portal/claims/{n}/consent-requests`, resend, cancel; guardian: `GET /family/consents/{rid}`, `POST .../code`, `POST .../grant`, `POST .../decline`. Writes `ClaimConsent` with template and version, typed name, IP, browser; notifies student; submit gate re-checks | PS | B11.2, B6.2 | Tests: grant unblocks submit; decline does not; one open request per claim and guardian; code limits (10 minutes, 5 tries); consent is for one claim only; audit | Todo |
| B11.4 | **Reminders and expiry job.** One reminder after 3 days; mark Expired at the end of the claim window or on invite expiry | PS | B11.3 | Job test with a fake clock | Todo |
| B11.5 | **Staff preview.** `GET /preview?token=` and the staff "View as student" token (read only, 1 hour, audited). Console issues the token (C4.2) | PS | B0.2, C4.2 | Test: every write refused in preview; audit names the staff user | Todo |
| B11.6 | **Retire the old guardian account path.** Remove portal use of `/auth/family/register`, the guardian role sign-in, and `/auth/family/mymassgov` | PS | B11.2, X3 | Endpoints removed or console-only; tests updated | Todo |

### Wave 5: close-out

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| B12.1 | **Security review** of both link flows, uploads, portal authorization (use the security review skill); rate limits; headers | PS | B11.x | Findings fixed or listed | Todo |
| B12.2 | **Audit coverage check**: every write in `/portal` and `/family` leaves an audit row with actor | PS | all B | Test enumerates the write endpoints | Todo |
| B12.3 | **Deploy notes**: settings names, jobs, storage, email; no values | PS | X6 | `docs` page for the DevOps owner | Todo |

---

## P: student portal UI binding (PS). Repo `mymassfuture-studentportal`.

Each P task: bind the page(s) to the live API, delete nothing yet, test with `VITE_API_MODE=live` as the persona named, and tick the page row in `BINDING-MATRIX.md`. The area's mock goes in **P12**.

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| P0.1 | **Per-area live switch.** `VITE_LIVE_AREAS` (list) so MSW passes through for live areas and still mocks the rest | PS | none | Mixed mode works; documented in the portal README | Todo |
| P0.2 | **`gen:api`**: generate types from Swagger, diff against `@shared`, fix compile errors | PS | B0.4 | Zero type errors; diff recorded | Todo |
| P1 | **Landing, support, login, help content** live (`/public/*`, `/content/*`). Persona sign-in kept behind `Demo:Enabled`; the "I'm a parent" button goes away | PS | B1 | Landing in EN and ES from the API | Todo |
| P2 | **Linking** pages live (find, verify, locked, done) | PS | B2 | Jordan links; Lin ends locked | Todo |
| P3 | **Home, welcome, onboarding, nav badges** live | PS | B3 | Maya and `maya-new` | Todo |
| P4 | **Profile** page and Welcome profile step live: template-driven form, contact, address, correction, preferences | PS | B4.1, B4.2, P-DF | Edit and request flows work | Todo |
| P5 | **Offers, offer detail, compare, explore, institution page, cost planner** live | PS | B5.1, B5.2, B5.3 | Compare add and remove; planner saves | Todo |
| P6 | **Checklist** live | PS | B7.1 | Mark done persists | Todo |
| P7 | **Documents** live (upload, delete, open) | PS | B8 | Real upload and download | Todo |
| P8 | **Messages and notifications** live | PS | B9.1, B9.2 | Ask-a-question from an offer lands in Messages | Todo |
| P9 | **Activity** live | PS | B10 | Filters | Todo |
| P-DF | **`DynamicForm`**: a **pure renderer** of the form the server returns for all question types. No rule logic in the portal (D-01): it sends answers to the evaluate endpoint (about 300 ms after typing stops and on blur), shows what the server says is visible, required and invalid, per-field errors, works in Spanish, dark and high contrast, keyboard and screen reader | PS | B6.7 | Two colleges render different forms from the API with no code change; show-when and calculation work through the server; replaces hard-coded profile and institution-question fields | Todo |
| P10 | **Claim wizard, review, confirmation, withdraw, change selection** live; step 4 questions from the claim form | PS | B6.1 to B6.6, P-DF | Maya's full claim end to end | Todo |
| P11 | **Family**: student Family Access page live; guardian **secure-link pages** (`/family/open/:token`, family view, consent page with code step); "Ask to consent" and status on the claim | PS | B11.1 to B11.3 | Ana opens the emailed link, sees the plan, consents; Maya's submit unblocks | Todo |
| P12 | **Retire mocks** area by area (see `PORT-FROM-MOCK.md` 3). Final: remove MSW from the app bundle; keep a small test-only mock folder | PS | the area's P task | App runs with no `VITE_API_MODE`; `src/mocks` gone from the app | Todo |
| P13 | **Playwright live suite** for the demo script: sign in, link, claim, guardian consent, withdraw | PS | P10, P11 | Passes against the dev API | Todo |
| P14 | **AI assistant**: keep mock, or bind to a chat endpoint with the `Reply` shape | PS | X7 | Per decision | Todo |

---

## C: console and console APIs (CS). Repos `mmf-admin-console`, `mmf-backend-api`.

Console milestones keep the numbering from `DHE_CONSOLE_PLAN.md` section 12. Each milestone is **backend first (controller, service, tests), then the page**, on the live API, with persona checks from the console plan section 13. Done means the milestone's page rows in `BINDING-MATRIX.md` part B are ticked. Tasks the portal depends on are marked **PS needs**.

| ID | Task | Owner | Needs | Done when | Status |
|---|---|---|---|---|---|
| C-0.1 | **Baseline** the console: install, lint, test, build; record numbers | CS | none | Numbers in the note | Todo |
| C-0.2 | **Confirm what is on the live API** versus still mocked in the console (`VITE_API_MODE`, per area); list in `BINDING-MATRIX.md` part B | CS | C-0.1 | Part B "Live?" column filled | Todo |
| C8a | **Template verification** (**PS needs**, for B4.1 and B6.3): the builder can create and publish a `ClaimQuestions` template for one college, a term default, a `Profile` template and a `Guardian`-audience template; resolution order per X2; the builder's preview equals what `ProfileFormBuilder` returns to the portal | CS | X2 | Demo: two colleges with different claim questions published | Todo |
| C3 | **Work queue** and item detail; unlock a locked student with a reason; resolve | CS | B2 (PS creates items) | Luis unlocks Lin; audit row | Todo |
| C4.1 | **Student 360** all tabs (Profile, Offers, Claims, Linking, Guardians, Tasks and Documents, Messages, Corrections, History) | CS | B0.5 | Matches the console plan 10.2 for Maya | Todo |
| C4.2 | **View as student**: issues the preview token (**PS needs**, B11.5) | CS | C4.1 | Opens the portal as Maya read-only, one hour, audited | Todo |
| C4.3 | **Profile corrections** list, approve, reject with note | CS | B4.2 | Approving updates the student's field and notifies | Todo |
| C4.4 | **Guardians tab detail**: invite status, last opened, consent requests and outcome; staff resend and revoke with reason | CS | B11.3 | Ana's consent shows for Maya's claim | Todo |
| C5 | **Offer files**: upload, parse, row errors, fix, reprocess, preview publish, publish | CS | none | Row 214 fixed and published; counts shown | Todo |
| C6.1 | **Offers** list and detail (staff and institution views) | CS | C5 | Dana sees only Salem State | Todo |
| C6.2 | **Claims** list and detail, withdraw for a student | CS | B6.4 | Dana 404 on another college's claim | Todo |
| C6.3 | **Deliveries** and the **sending worker** (**PS needs**, B6.6): sends the payload to the institution channel, retries, institution acknowledge, staff resend, export | CS | B6.4 | A submitted claim becomes Delivered then Acknowledged | Todo |
| C7.1 | **Data sources**: list, run now, history | CS | none | Run writes rows | Todo |
| C7.2 | **Field mappings** | CS | C7.1 | Edit and save with a reason | Todo |
| C7.3 | **Document requests** (**PS needs**, B7.1, B8): institution requests, accepts, returns | CS | B8 | Dana requests; Maya sees a task and uploads | Todo |
| C8.1 | **Content blocks** editor, preview, publish, languages (**PS needs**, B1) | CS | none | Erin publishes a block; the portal shows it | Todo |
| C8.2 | **Acknowledgments** and **Consents** editors, versioned (**PS needs**, B6.4, B11.3) | CS | C8.1 | Consent v2 published; new claims use it | Todo |
| C8.3 | **Email templates** (guardian_invite, consent_requested, consent_code, consent_granted, consent_declined, claim confirmation) (**PS needs**, B0.6, B11.1) | CS | C8.1 | Each renders with merge fields | Todo |
| C8.4 | **Document templates**, **program settings** (claim window, guardian consent required, invite expiry days) (**PS needs**, B6.2, B11.1), **rules grids**, **reference sets** (institutions, programs, lookups) | CS | none | Settings change needs a reason; the portal reads them | Todo |
| C8b | **College-side form configuration** (D-02). A new institution-user permission (for example `institutionForms.manage`) and a console page "Our claim questions". The college user edits **only their own college's** `ClaimQuestions` form with the same builder, with a draft, publish and restore, **no approval step**. DHE administrators can edit any college's form. Needs: owner on questions and sections (`OwnerInstitutionId`) so a college never edits a global question (it can reuse it or copy it); draft base-version check so two editors cannot overwrite each other; **an audit row for every change by anyone** (who, role, college, form, version, action, before and after, optional note); a "Form changes" filter in the Audit Log; another college's form returns 404; the menu for institution users gets the new item | CS | C8a, C9.2 | Dana changes a question and publishes with no approval; Erin changes the same form afterwards; the audit shows both with before and after; Dana gets 404 on a UMass Lowell form; a student's open claim keeps its old version | Todo |
| C8c | **Additional-step requirements** (D-04 stage A): per college, a title, EN and ES description, deadline and optional required documents, editable by the college and by DHE with the same logging; the offer-file note still wins when present. Stage B (new template purpose `AdditionalStep`, student answers delivered to the college) only after DHE confirms | CS | C8b | Dana edits the requirements; Maya's offer detail shows them | Todo |
| C9.1 | **Users and roles** confirm on the live API | CS | none | Create, edit, reset password, roles list | Todo |
| C9.2 | **Audit log** page, **Outbox** page, **Reset demo** | CS | none | Audit shows the unlock and the consent | Todo |
| C10.1 | **Overview** dashboard | CS | C6 | Figures match seed | Todo |
| C10.2 | **Reports** (6 standard), **report builder**, **saved views** | CS | C10.1 | Saved report opens for another user | Todo |
| C11 | **Accessibility and keyboard pass** with axe at 1280 and 1024 | CS | pages built | No serious or critical issues | Todo |
| C12 | **Retire the console mocks** area by area, like P12 | CS | the area's C task | Console runs with no mock handlers | Todo |

---

## Asks (the two sessions talk here)

Add a line: `date | from -> to | ask | status`. Resolve by editing the status.

| Date | From to | Ask | Status |
|---|---|---|---|
| 2026-12-15 | PS to CS | Please confirm C8a: does the builder already create `ClaimQuestions` per institution and `Guardian` audience templates? (Rule storage is answered: `ProfileRuleSet`.) | Open |
| 2026-12-15 | PS to CS | Please send the shared rule test cases file the evaluator comment names (`profile-rule-cases.json`); it is not in the cloned repos | Open |
| 2026-12-15 | PS to CS | Product decisions in `DECISIONS.md` D-01 to D-04 are settled: colleges and DHE edit the same college form directly with full change logging, no approval. Please read them before C8a and C8b | Open |
| 2026-12-15 | PS to CS | Which milestone will you start first, and which migration do you have in flight? | Open |
| 2026-12-15 | PS to CS | `ConsentRequest` (B11.3) will add one table later in Wave 4; no migration from PS before then | Info |
