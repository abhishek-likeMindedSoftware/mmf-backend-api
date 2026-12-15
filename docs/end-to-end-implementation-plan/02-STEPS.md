# The steps

Do them in order. Each step is small enough for one sitting. For every step: backend first with tests, then console, then portal, then verify. "Verify" lists what to run and what to see; record real results in `PROGRESS.md`.
Contract sources: the portal's `src/api/*.api.ts` (paths and shapes the portal already calls), `../plan/BINDING-MATRIX.md` (page to endpoint), `../plan/PORT-FROM-MOCK.md` (rules to port, with file names), `../plan/reference/DHE_CONSOLE_PLAN.md` section 8.3 (console contract), `../plan/DECISIONS.md` (settled decisions).
Where a step says "per `PORT-FROM-MOCK` 1.x" read that section first.

Phases: **A** foundation (E01 to E04) · **B** entry flow (E05 to E08) · **C** profile (E09 to E11) · **D** offers (E12 to E13) · **E** claim and college questions (E14 to E18) · **F** delivery (E19 to E20) · **G** guardians (E21 to E23) · **H** records (E24 to E29) · **I** mock-built pages and close-out (E30 to E32).

---

## Phase A: foundation

### E01. Baseline and run
- **Do:** pull the latest (done 2026-12-15, see `00-STATE-OF-PLAY.md`). Build and run all backend tests. In the console: `npm install`, lint, typecheck, test, build. In the portal: typecheck, lint, test, build. Create the local SQL Express database, set the connection and `Seed:Enabled` in local secrets, run the seed, start the API, sign in to the console as Erin.
- **Verify:** record counts for each. Correct `HANDOVER.md` where its run instructions were wrong.
- **Done when:** the API runs against a seeded local database and the console signs in as Erin and opens Work Queue and Offer Files with data.

### E02. Student authorization: confirm and extend (backend)
- **Already there (Gurlal):** policies `StudentAccount`, `Student`, `LinkedStudent`, `Guardian`; `ICurrentUser.StudentId` and `GuardianId`; the linking endpoints use them. Read how they are issued (after verify the portal calls refresh to get a token with `student_id`).
- **Do:** (1) confirm `GET /api/auth/me` for a portal user returns the student block the portal expects (`studentId`, `linkStatus`, `preferredName`, `isUnder18`, `onboardingCompleted`, `onboardingSkipped`, `preferredLanguage`, `isPreview`) and add what is missing; (2) add a small helper so every portal repository query is scoped by `ICurrentUser.StudentId` and another student's record returns **404**; (3) add the portal's error codes to `Shared/Constants` if missing.
- **Tests:** Maya cannot read Jordan's data by id (404); a staff token on a portal route is 403; an unlinked student reaches only linking and home.
- **Done when:** tests pass and `/auth/me` for Maya matches the portal's `MeDto` field for field.

### E03. Portal live switch and live sign-in
- **Do (portal):** per-area live switch `VITE_LIVE_AREAS` (comma list: `auth,public,link,home,profile,offers,claims,delivery,family,documents,tasks,threads,notifications,activity`) so MSW passes through unhandled areas to the real API and keeps mocking the rest. Vite dev proxy for `/api` to the API (same-origin cookie), CORS check on the API. Bind sign-in (`/auth/demo/personas`, `/auth/demo/{key}`, `/auth/portal/login`, `/auth/refresh`, `/auth/logout`, `/auth/me`). Replace the guardian "MyMassGov" sign-in path with the secure-link path later (E23); leave it mocked for now.
- **Verify:** sign in as maya, jordan, lin through the live API; refresh the page and stay signed in; sign out. Other areas still work on the mock.
- **Done when:** mixed mode works and the persona picker uses the live API.

### E04. Seed completeness
- **Do:** compare what the seed loads with what the portal fixtures hold (`src/mocks/fixtures`, `seed.ts`) and add what is missing, **idempotently**, through the seed classes: term FA2027 and claim window settings (opens 2026-12-01 09:00 ET, closes 2027-05-01 23:59 ET), program settings (guardian consent required yes, invite expiry 14 days, delivery attempts 5, max active claims 1), 29 colleges and their programs and housing flags, lookups (priorities, interest areas, regions, languages, relationships, withdraw reasons, correction reasons), acknowledgments and consents (versions per `PORT-FROM-MOCK` section 2), email template codes, the global claim-questions form and the profile template, task templates (the 10 in `PORT-FROM-MOCK` 1.4), Maya's claim at Salem State (and Maya's pre-claim state via a demo reset), Ana's guardian access, a few threads, notifications, documents, activity events, document requests. Offers already come from the real offer file seed.
- **Verify:** drop and recreate the local database, run the seed twice; counts are identical; sign in as the personas in the console where possible.
- **Done when:** a fresh database plus one seed run gives every flow its starting data.

---

## Phase B: entry flow

### E05. Public and content API; portal landing and help live
- **Backend:** `GET /api/public/landing?lang=`, `GET /api/public/support`, `GET /api/content/{key}?lang=` from `ContentBlock` (published version, requested language, fall back to English; unpublished never served). No auth.
- **Portal:** bind `public.api.ts`; landing, help and footer text come from the API.
- **Tests:** language fallback; unpublished not served.
- **Done when:** landing page in English and Spanish comes from the database.

### E06. Console content blocks editor
- **Backend:** console endpoints to list blocks (grid), open one, **new draft version**, edit EN and ES text, preview, publish (retires the previous), history. Permission `content.view` to read, Program Administrator to edit. Audit with reason.
- **Console:** page `/content/blocks` (and `/content/:type/:id`) live: grid, editor with preview, publish dialog.
- **Verify:** Erin changes the landing headline and publishes; reload the portal landing; it shows. Luis can read but not publish.
- **Done when:** that demo works.

### E07. Linking bound live (backend exists)
- **Portal:** bind `linking.api.ts` (`/portal/link/find`, `/questions`, `/verify`, `/summary`) and pages `/link`, `/link/verify`, `/link/locked`, `/link/done`. The backend DTOs already match the portal types; confirm field names and result codes.
- **Verify:** Jordan links with the demo answers; Lin ends locked (WQ-1042 exists in the console work queue); Luis unlocks Lin in the console; Lin can continue.
- **Done when:** the linking story runs with both screens live.

### E08. Home, welcome, onboarding, nav counts, lookups
- **Backend:** `GET /api/portal/home` (next step, claim card, tracker, tasks, deadline), `/nav-counts`, `/welcome`, `PUT /onboarding`, `POST /onboarding/skip`, `/onboarding/complete`, `GET /lookups`. Shapes: portal `home.api.ts` and `@shared` `HomeDto`, `NavCountsDto`, `WelcomeDto`. Counts come from real rows (tasks, documents, messages, notifications; start with zero where the area is not live yet).
- **Portal:** bind `home.api.ts` and `profile.api.ts` `lookups`.
- **Tests:** home for Maya, Maya before claiming, and a new account.
- **Done when:** Home and the nav badges show live values.

---

## Phase C: profile

### E09. Profile form API with the evaluate endpoint
- **Backend:** reuse `ProfileFormBuilder`. `GET /api/portal/profile` returns the published Student **Profile** template form with the student's answers, field sources and editable flags; `POST /api/portal/profile/evaluate` takes the answers typed so far and returns visibility, required, calculated values, per-field errors and completeness, saving nothing; `PUT /api/portal/profile` saves answers into `ProfileAnswer` under a `ProfileSubmission` with the template version, re-validating on the server. Contact, address, corrections, preferences per `PORT-FROM-MOCK` 1.7: `PUT /profile/contact`, `POST /profile/address`, `POST /profile/corrections` (one open correction per field, 409 `PROFILE_CORRECTION_OPEN`), `GET/PUT /preferences`; a change that needs review creates a `ProfileChangeRequest` and a work item.
- **Tests:** show-when hides and un-requires; require-when requires; calculation updates; another student 404; correction flow and audit.
- **Done when:** the endpoints return the same form the console preview shows.

### E10. Portal `DynamicForm` and profile pages live
- **Portal:** a pure renderer for every question type the builder returns, no rule logic; debounced call to evaluate (about 300 ms after typing stops and on blur); server errors per field; Spanish, dark mode, high contrast, keyboard and screen reader. Bind My Profile (view, edit contact, change address, request correction, preferences) and the Welcome profile and priorities steps.
- **Verify:** Erin adds a question and a show-when rule to the Profile template and publishes (console, exists); Maya sees and answers it; hidden fields appear and vanish by the rule.
- **Done when:** that demo works with the mock off for profile.

### E11. Console corrections and Student 360 basics (small)
- **Backend and console:** list profile corrections, approve (applies the value) and reject with a note, with reason; Student 360 tabs Profile, Offers and Linking live (the student record endpoints exist).
- **Done when:** Maya's correction request appears for Luis; approving it changes her profile.

---

## Phase D: offers

### E12. Offers API
- **Backend:** `GET /api/portal/offers` (filters, sort), `/offers/{slug}` (with claimability and reason, per `PORT-FROM-MOCK` 1.1), `POST /offers/{slug}/save`, `PUT /offers/{slug}/note`, `POST /offers/{slug}/questions` (creates a thread), `GET /compare?o=`, `/institutions` (map list and filters), `/institutions/{slug}`, `GET/PUT /plans/{slug}` (server totals from the formulas in `features/planner/calc.ts`, first backend tests use its test values). Offers come from the published offer file. Shapes: portal `offers.api.ts` and `@shared`.
- **Tests:** one test per claimability reason; student sees only own offers; plan totals.
- **Done when:** endpoints return data for Maya and Jordan.

### E13. Portal offers bound; assistant fed by live data
- **Portal:** bind My Offers, offer detail (note, ask a question), compare (add and remove), explore, institution page, cost planner. Then change `features/assistant/useAssistantContext.ts` and the engine inputs so the assistant uses the **signed-in student's real name and real offers from the API** (no fixtures); the engine itself stays a mock. Remove assistant dependence on `mocks/fixtures`.
- **Verify:** assistant greets Maya by name and ranks her real offers; Jordan's differ.
- **Done when:** offers area is live and the assistant shows live data.

---

## Phase E: claim and college questions

### E14. College claim forms: data model and resolution
- **Backend:** per `../plan/DECISIONS.md` D-02 and D-07. Seed one **global** `ClaimQuestions` template (published, no institution). Resolution: the college's own published form if it has one, else the global form (term not used). **Copy on first edit:** the first edit by a college user or DHE copies the global form into a draft for that college; later edits use that draft; publish creates the next version; **Reset to DHE standard** retires the college form (logged). Add ownership so a college never edits a global question: `OwnerInstitutionId` on questions and sections (migration), reuse or copy only. Draft carries its base version; saving an out-of-date draft is refused with a clear message. **Every change by anyone writes an audit row**: who, role, college, form, version, action, before and after, optional note. Permission for Institution Users to edit only their own college's form (another college 404); Program Administrator can edit any.
- **Tests:** resolution order; copy on first edit; college cannot edit a global question; Dana cannot touch UMass Lowell's form; out-of-date draft refused; audit rows for Dana and Erin; reset to standard.
- **Done when:** the rules are enforced by tests.

### E15. Console: "Our claim questions"
- **Console:** a menu item for Institution Users and for DHE: page that shows the college's form (or "Using DHE's standard form" with a Customize button), edits it with the existing builder components, shows history (who changed what and when, before and after), publish, restore a version, Reset to DHE standard. The audit log gets a "Form changes" filter.
- **Verify:** Dana adds a question for Salem State and publishes with no approval; Erin edits the same form afterwards; the history lists both; Dana gets 404 on a UMass Lowell form.
- **Done when:** that demo works.

### E16. Claim API: lifecycle, steps, review, rules
- **Backend:** `GET /portal/claims/current`, `POST /claims` (start or resume; discard an old draft), `PUT /claims/{n}/steps/{1..5}`, `GET /claims/{n}/review`, `DELETE /claims/{n}` (draft only), claim number `DA-2027-000123` from a database sequence. Rules per `PORT-FROM-MOCK` 1.1 and 1.2 reading the settings from E04: claimability and reasons, window open, one active claim, step validity, submit blockers with their error codes. The claim stores the template id and version **when started** (frozen). `GET /claims/{n}/form` returns the college step's form from `ProfileFormBuilder`; `POST /claims/{n}/form/evaluate` as in E09. Seven steps appear only when the college form has visible questions.
- **Tests:** each claimability reason; each blocker; draft resume; frozen version unaffected by a later publish; another student's claim 404.
- **Done when:** the whole lifecycle works up to review.

### E17. Portal claim wizard bound
- **Portal:** bind `claims.api.ts` for current, start, steps, review, discard. Step "Questions from {college}" uses `DynamicForm`. Stepper adapts to six or seven steps. Review groups answers by step.
- **Verify:** Maya starts a claim at Salem State and answers the college question Dana added; a UMass Lowell claim shows no college step.
- **Done when:** Maya reaches the review page with live data.

### E18. Submit, confirmation, withdraw, change selection
- **Backend:** `POST /claims/{n}/submit` re-runs every blocker, stores acknowledgments and consents with template code and version, marks the claim Submitted and the offer Claimed, writes events, **locks the claim** (no edit after), creates the delivery (E19); `GET /confirmation`, `/email` (rendered preview; nothing sent), a simple receipt PDF; `POST /withdraw` (reason required), `POST /change-selection` (withdraws and starts a new draft). Guardian-consent blockers (`CLAIM_GUARDIAN_CONSENT_REQUIRED`, `CLAIM_NO_GUARDIAN`) are in place now and satisfied in E22.
- **Portal:** bind confirmation, withdraw, change selection.
- **Tests:** each blocker blocks; submitted claim rejects any step save; withdraw and change selection paths.
- **Done when:** a student under 18 is blocked at submit; an 18-year-old can submit.

---

## Phase F: delivery

### E19. Delivery backend
- **Do:** submit creates a `Delivery` (Pending) for the institution's channel. A background worker (hosted service) picks up queued deliveries and sends the standard versioned enrollment intent record (per requirement 71: version and action, claim number, term, institution and program codes, student identity and contact, housing and language, acknowledgments and consents with versions) plus an `institutionAnswers` section for the college's questions flagged "include in delivery". It stores the **exact payload**, records each attempt, retries after **1, 5, 15 and 60 minutes**, marks Failed after the configured attempts (default 5) and creates a Delivery failure work item (`WorkItemFactory`). A **fake college endpoint** inside the API (demo only, behind `Demo:Enabled`) accepts the record. Student-facing status: Queued or Sent shown as "Sent to college", failure shown as "still sending", never "failed". Acknowledge (institution user, own college only) sets Delivery and Claim to Acknowledged, adds the event and notifies the student; resend is staff only.
- **Tests:** payload contents and `institutionAnswers`; retry schedule with a fake clock; failure creates a work item; acknowledge scoping (Dana 404 on another college); institution user cannot resend.
- **Done when:** a submitted claim becomes Delivered by itself and Acknowledged on Dana's action.

### E20. Console claims, deliveries, offers; portal tracker
- **Console:** pages Claims (list and detail), Deliveries (list; detail tabs Overview, Payload, Attempts, History), Offers (list, detail), with acknowledge (Dana), resend (staff, with reason), export. Institution users see only their college everywhere.
- **Portal:** the tracker on Home, the claim card and Activity reads the live delivery status.
- **Verify:** Maya submits; the tracker moves Submitted, Sent, Received once Dana acknowledges; Dana gets 404 on a UMass Lowell delivery.
- **Done when:** that demo works.

---

## Phase G: guardians

### E21. Guardian access backend
- **Backend:** per `../implementation-plan-student-apis.md` section 6 and `../plan/DECISIONS.md` D-02/D-07. Student side: `GET/POST /portal/guardians` (invite: email, relationship, three permissions; random token, **only the hash stored**, expiry from the setting), `PUT /guardians/{id}`, `POST /guardians/{id}/resend` (new token, old one dies), `DELETE /guardians/{id}` (revoke). The invite response includes the link for the **Copy link button** (demo only; nothing is emailed). Guardian side: `GET /family/open/{token}` swaps the token for a short family session (HttpOnly cookie scoped to that one student, a separate authentication scheme from student and staff), marks Active on first open; `GET /family/me`, `GET /family/students/{id}/plan` filtered by the three permissions. Every family request re-checks the access row (Active, not expired, not revoked). Unknown or bad tokens get one generic response. The link is reusable until expiry.
- **Tests:** hash only; resend invalidates; expired and revoked refused on the next request; the family cookie cannot reach `/portal` or console routes; permissions filter the plan; rate limit on the open endpoint; every guardian action audited with the access id.
- **Done when:** the link opens a read-only family session.

### E22. Consent request backend and the submit gate
- **Backend:** new entity `ConsentRequest` (claim, guardian access, consent template and version, status Requested, Granted, Declined, Expired, Cancelled, timestamps, typed name, IP, browser) and one migration. `POST /portal/claims/{n}/consent-requests` (student), resend, cancel; one open request per claim and guardian; the response includes the link for Copy link. Guardian: `GET /family/consents/{rid}`, `POST /family/consents/{rid}/grant` (typed name and explicit tick), `POST .../decline`. Grant writes `ClaimConsent` (Guardian) with template version, audits, notifies the student, and clears the submit blocker. Consent covers **one claim only**. No emailed code for now.
- **Tests:** grant unblocks submit; decline does not; one open request; wrong claim refused; consent not reusable on another claim; audit.
- **Done when:** an under-18 student can submit after a guardian consents.

### E23. Portal and console for guardians
- **Portal:** Family Access page bound (invite form, permissions, resend, remove, **Ask to consent** with status, Copy link buttons); guardian pages with **no sign-in**: `/family/open/:token`, family view, consent page; remove the guardian "sign in with MyMassGov" path and the "I'm a parent" button; the claim page shows "Waiting for your guardian's consent".
- **Console:** Student 360 Guardians tab: invitation status, last opened, consent requests and outcome; staff resend or revoke with a reason.
- **Verify:** under-18 Maya cannot submit; she invites Ana and asks her to consent; copy the link and open it as Ana (no sign-in); Ana sees the plan and consents; Maya submits.
- **Done when:** that demo works end to end.

---

## Phase H: records

### E24. Documents (functional, local storage)
- **Backend:** `GET /portal/documents`, `POST /portal/documents` (multipart, optional `requestId`), `DELETE /portal/documents/{id}` (soft), file download with the right content type. Rules per `PORT-FROM-MOCK` 1.5: pdf, jpg, jpeg, png; 10 MB; signature check; codes `DOC_TYPE_NOT_ALLOWED`, `DOC_TOO_LARGE`, `DOC_SIGNATURE_MISMATCH`, `DOC_LOCKED`. Store through `IFileStorage` (`LocalFileStorage`); rows in `StudentDocument`; audit every upload and delete. Student sees only their own files.
- **Portal:** bind Documents (upload, delete, open).
- **Tests:** allowed and rejected types, size, renamed file rejected, another student's file 404.
- **Done when:** a real file uploaded by Maya is stored on disk and downloads back.

### E25. Document requests (console) and tasks link
- **Backend and console:** page Document Requests: staff and the college (own students only) create a request, accept or return an upload, with reason on return; status Requested, Uploaded, Accepted, Returned. The student's upload attaches to the request. A request becomes a checklist task (E26).
- **Verify:** Dana requests a document; Maya sees it, uploads; Dana accepts; the task completes.
- **Done when:** that demo works.

### E26. Checklist (tasks)
- **Backend:** task templates seeded (E04) and an idempotent generator per `PORT-FROM-MOCK` 1.4 (conditions, stages, due-date rules; never duplicate, never reopen Done); `GET /portal/tasks`, `POST /tasks/{id}/done`; document requests become tasks and follow the request status. Run the generator on the events that change conditions (offers published, claim submitted, document request changes) and on read.
- **Portal:** bind Checklist and the Home tasks card.
- **Console:** task templates grid (basic, edit with reason).
- **Tests:** each condition, due dates, stage order, idempotence.
- **Done when:** the checklist changes after Maya submits her claim.

### E27. Messages backend with SignalR
- **Backend:** REST: `GET/POST /portal/threads`, `GET /threads/{id}`, `POST /threads/{id}/messages`, `POST /threads/{id}/read`; staff side: list threads, open, reply, mark resolved (console endpoints with scope). A SignalR hub `/hubs/messages`: students join `student:{id}` and staff join `staff`; sending a message saves it, then pushes to the other side live; the hub authorizes with the same JWT (access token on the connection query string for WebSockets), each group checked server-side so a student only receives their own threads. A student's "Ask a question" creates a thread and a "Student Question" work item.
- **Tests:** hub rejects another student's group; message persists and is delivered to the group; unread counts.
- **Done when:** two test clients exchange messages in real time.

### E28. Messages bound (two-way live)
- **Portal:** add `@microsoft/signalr`; connect after sign-in; Messages page shows incoming staff replies live and updates nav badge counts; falls back to refetch if the socket drops.
- **Console:** staff Messages inbox and the Student 360 Messages tab: list, open, reply, live updates.
- **Verify:** Maya sends a message; Luis sees it appear in the console immediately and replies; Maya sees the reply appear without refreshing.
- **Done when:** that demo works.

### E29. Notifications and activity
- **Backend:** `GET /portal/notifications?page=`, read, read-all, `GET/PUT /notification-preferences` (in-app only; no email); notifications created by events (delivery acknowledged, consent granted, correction decided, document accepted or returned, message reply). `GET /portal/activity?filter=&page=` from claim and student events (wording per the mock's events).
- **Portal:** bind Notifications (with preferences) and Activity.
- **Done when:** acknowledging Maya's claim in the console creates a notification and an activity entry she sees.

---

## Phase I: mock-built pages and close-out

### E30. Console pages built on mock data (not functional)
- **Console:** build or finish these pages with local sample data and a visible "Preview: sample data" label (use `src/mocks` and the existing grid components): Reports and Report Builder and Saved Views, Data Sources and Field Mappings, Overview dashboard, Email Templates, View as student. Routes in `featureRoutes.ts` point to real pages instead of "coming in Cn".
- **Done when:** none of those routes shows a placeholder; each says preview.

### E31. Student 360 completion and audit log
- **Console:** Student 360 tabs Claims, Guardians, Tasks and Documents, Messages, History live from the endpoints built above; Audit Log page live with filters (user, action, entity, date) and the Form changes filter.
- **Done when:** Maya's 360 matches what the portal shows.

### E32. Retire mocks, demo script, final checks
- **Portal:** remove the MSW handlers, rules and fixtures only for areas that are live (`PORT-FROM-MOCK` section 3), keep mocks for nothing live; keep the AI assistant engine. Update the README. Add a Playwright script for the demo story (sign in, link, profile, offers, claim with college question, guardian consent, submit, deliver, acknowledge, message, document).
- **Console:** retire handlers for live areas; keep sample data only for the mock-built pages.
- **Final:** full backend tests, console and portal lint, typecheck, tests, build; quick accessibility and mobile pass on the main pages; update `HANDOVER.md`; list remaining items.
- **Done when:** the demo story runs start to finish with the mock off for every live area.
