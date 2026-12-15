# MyMassFuture: implementation plan for the student and guardian APIs

Written for: Abhishek and Gurlal, to agree who builds what from here.
Date: 2026-12-15. Status: **draft for review. Nothing in this plan is built yet.**
Sources read: `mmf-backend-api` (entities, services, controllers, tests), `mmf-admin-console` (README, routes, features), `mymassfuture-studentportal` (our code), `_requirements/functional-requirements-v1.0.txt`, `DHE_CONSOLE_PLAN.md`, `STUDENT_GUARDIAN_PORTAL_PLAN.md` (endpoint contract in section 8.3).
Not run: I read the code only. I did not build either repo or run their tests, so "done" below means "the code is there", not "tested today".

**Task board and binding matrix for both Claude sessions: `plan/README.md`.**

---

## 1. Where we are

### 1.1 Gurlal's side (admin console and the shared backend)

| Area | Backend | Admin console |
|---|---|---|
| Sign-in (email and password, JWT plus refresh cookie, forgot and reset, change password, demo personas) | Done | Done (C0, C1) |
| Users and roles | Done (CRUD, reset password) | Done |
| Students grid (list, values, export) | Done | Done (list page only) |
| Profile question bank, section library | Done | Done |
| **Profile templates**: versioned (new version, validate, publish, retire, history, preview), per term, per institution, audience Student or Guardian, purpose Profile or ClaimQuestions | Done | Done (builder, rules, translations) |
| Full data model (about 60 entities: offers, claims, consents, guardians, deliveries, tasks, threads, notifications, offer files, data sources, work queue, content templates, audit) and one migration | Done | n/a |
| Seed (reference data, content, students, accounts, profile templates) | Done | n/a |
| Everything else in the console: Overview, Work Queue, Student 360, Offer Files, Offers, Claims, Deliveries, Data Sources, Field Mappings, Document Requests, Corrections, Content editors, Rules grids, Reference sets, Audit, Outbox, Reports | **Not built** | **Not built.** Routes exist and show "coming in Cn" |

Reading: Gurlal built the console foundation and, ahead of the plan, the whole configurable-form engine (templates). Console milestones C0 and C1 are done; C2 (shared grid components) is partly done because the grid exists; C3 to C10 are open.

### 1.2 Our side (student portal frontend)

Done, running against MSW mocks: all signed-in pages, Spanish, dark mode, high contrast, mobile, guardian pages, AI assistant mock, cost planner, compare. Pushed to `mmf-student-portal`.

### 1.3 The gap that matters

The backend has **no student or guardian endpoints at all**: no `/portal/*`, `/family/*`, `/public/*`, `/content/*`. The student portal cannot talk to a real server except for sign-in. Closing this gap is our work, and it is also what makes the product usable end to end.

---

## 2. Decisions this plan rests on

| # | Decision | Why |
|---|---|---|
| D1 | **Guardians do not log in or register.** They open a secure link from the invite email. The link opens their Family view. | Your instruction. Differs from requirement 48 and flow step 2 ("Signs in with MyMassGov and accepts"). **DHE must accept this change.** See section 6. |
| D2 | **The student requests consent.** From the claim (step 5) or the Family tab the student presses "Ask my guardian to consent". The guardian gets an email link straight to that consent. | Your instruction. Requirement 42.1 says submission is blocked until an active guardian consents; this is how the student unblocks it. |
| D3 | Forms are **configured, not coded**: profile and claim questions come from published profile templates, per term and per institution. The portal renders what the API returns. | Your instruction and the plan. Gurlal's template engine is the base. |
| D4 | We own **portal-facing** code; Gurlal owns the **console-facing** code. Shared domain, entities and migrations are changed by agreement (section 4). | Two people in one repo. |
| D5 | The portal stays runnable on mocks. Each area switches to live when its endpoints pass the checks in section 8. | Keeps Thursday's demo safe. |

---

## 3. Split of work

### 3.1 Gurlal: console and console APIs (his milestones, unchanged)

| Milestone | What | We need it for |
|---|---|---|
| C3 | Work queue and work item detail, unlock, resolve | Our linking lockout creates a work item (we create it, he shows it) |
| C4 | Student 360, **View as student** (preview link), profile corrections | Student 360 shows our guardians, consents, tasks. Preview link uses our `/preview?token=` |
| C5 | Offer files: upload, parse, fix, reprocess, publish | Real offers for students. Until then the seed's offers are enough |
| C6 | Offers, claims, deliveries (institution view, acknowledge, resend) | Our claim submit creates the delivery he sends |
| C7 | Data sources, document requests | Tasks and documents the student sees |
| C8 | **Content editor**, acknowledgments, **consents**, email templates, rules grids, reference sets | The portal's text, the consent wording the guardian signs, the invite email |
| C9 | Audit log, outbox, users | We write to both |
| C10 | Overview and reports | Independent |
| C11 | Accessibility pass | Independent |

Also his, because it is the console half of configurable forms: confirm the template builder can create a `ClaimQuestions` template for one institution and a `Guardian`-audience template (consent form). The code references `ClaimQuestions` already; verify it end to end.

### 3.2 Us: student and guardian APIs (new stream "S")

Controllers go under `Api/Controllers/Portal`, `Family`, `Public`. Services under `Application/Services/Portal`, `Family`. Contract is section 8.3 of the student plan; any change is made in that file, the mock handlers and the generated types together.

| Milestone | Scope | Size | Depends on |
|---|---|---|---|
| **S0** Foundations | Branches and rules (section 4), portal authorization (student sees only their own rows; `CurrentStudent` resolver), error format check, Swagger and `gen:api` in the portal, demo personas for the portal, outbox plus email sender wired to the existing `INotificationSender` | 1 d | none |
| **S1** Public, content, linking | `/public/*`, `/content/*` (ContentBlock by key and language), identity-question linking (`find`, `questions`, `verify`, `summary`), lock after 3 failed sets and create a work item | 2 d | seed content |
| **S2** Home and profile | `/portal/me`, `nav-counts`, `home`, `welcome`, `onboarding`, profile read and save from the **Profile template**, contact, address, preferences, lookups, **profile corrections** (FieldPolicy decides direct edit or request) | 3 d | S1 |
| **S3** Offers and planning | Offers list and detail, save, note, questions to threads, compare, institutions list and profile, affordability plan get and put | 2.5 d | S2 |
| **S4** Claim engine | See section 5. Create, steps 1 to 5 from template, review, submit rules, confirmation, receipt PDF, email, withdraw, change selection, delivery handoff | 5 d | S3, templates, C6 delivery |
| **S5** Guardians, family link, consent | See section 6 | 4 d | S4 for the consent gate; invite part can start after S2 |
| **S6** Tasks, documents, messages | Checklist, document upload and file download (`StudentDocument`), threads and messages, notifications and preferences, activity feed | 3 d | S2 |
| **S7** Bind the frontend | Per area: regenerate types, set live, fix differences, delete the area's mock handlers only when done, Playwright live run | 0.5 d per area, about 5 d | each area |
| **S8** Hardening | Security review of both link flows, rate limits, audit coverage, accessibility, load check, deploy notes | 2 d | all |

About **28 working days** of our own work, in this order: S0, S1, S2, S3, S6, S4, S5, S7 area by area, S8. S5's invite half and S6 can run alongside S3 if two people work.

---

## 4. Working in one repo without colliding

1. Each of us works on our own branches off the team's integration branch. **Nobody pushes to main or master.** A branch never tracks main.
2. **Migrations:** one migration per feature, merged quickly, the other rebases. If both of us need schema changes the same week, one of us owns migrations that week. Check the model snapshot diff before every merge.
3. **Shared files** (entities, `DbContext`, `DependencyInjection`, `Program.cs`): small, early pull requests, and tell the other person in the message.
4. **Folders:** portal code stays in the folders in 3.2, so a merge conflict is rare.
5. **Contract changes** go in the plan file, the mock handlers, the generated types and a message to the other person together (the console plan's own rule 8).
6. Never commit `appsettings` with local values; secrets only by name, never printed.

---

## 5. Configurable forms by university

What exists: `ProfileTemplate` has Purpose (Profile or ClaimQuestions), Audience (Student or Guardian), TermId, InstitutionId, versioning with publish and retire. Answers live in `ProfileAnswer` under a `ProfileSubmission` that records the template version. This is the right shape.

How the portal uses it:

1. **Profile** (S2): `GET /portal/profile/form` returns the published `Profile` template for the student's term, with the student's saved answers. `PUT` saves answers and recalculates `CompletionPercent`.
2. **Claim questions** (S4): `GET /portal/claims/{id}/form` returns the published `ClaimQuestions` template for the **offer's institution**. If that institution has none, fall back to the term default. Different universities therefore ask different questions with no code change.
3. **Resolution rule** (to confirm with Gurlal): institution plus term, else institution only, else term default, else the global default. The newest published version is chosen when the claim starts and then **frozen on the claim**, so a mid-claim publish does not change the student's form.
4. **What the API returns:** sections, questions, types, options (inline or from a lookup), required flag, help and placeholder in the student's language, show-when and validation rules, and the saved values. Nothing is rendered from code that names a field.
5. **Portal work (S4):** one `DynamicForm` component that renders the 22 question types in the candidate list of `questionnaire-config-and-axcces-mapping.md`, evaluates show-when and validation, and shows server errors per field. The six-step claim wizard keeps its fixed shell (identity, contacts, plan, institution questions, acknowledgments and consent) with the **institution questions step** coming from the template.
6. **Server is the only rule engine** (settled, `plan/DECISIONS.md` D-01): the portal has no rule logic. It sends answers to an evaluate endpoint and renders the visible, required and invalid state the server returns. The server also checks on save and submit.
7. **Preview parity:** the console preview and the portal both get their form from the same `ProfileFormBuilder`, so they cannot disagree. No code is shared between the two front ends.

**Rule format: already exists** in the backend (`ProfileRuleSet` with showWhen and requireWhen groups and 12 operators, `ProfileRuleEvaluator`, `ProfileFormBuilder`). **Correction to an earlier draft of this plan:** it said nothing evaluates rules and called this the largest hidden task. That was wrong. What remains is an evaluate endpoint for the portal (task B6.7) and the portal renderer (P-DF).

**Who edits the forms** is settled in `plan/DECISIONS.md` D-02: colleges and DHE edit the same college form directly, no approval, every change logged. Colleges also configure additional-step requirements (D-04).

---

## 6. Guardian access by secure link, and student-requested consent

### 6.1 What the data model already gives us

`GuardianAccess` already has `InviteEmail`, `InviteTokenHash`, `InvitedAt`, `ExpiresAt`, `AcceptedAt`, `RevokedAt`, Status (Invited, Active, Revoked, Expired) and the three permissions. `Guardian.UserId` is **nullable**, so a guardian without an account is already possible. `ClaimConsent` records template, version, who (`ConsentParty`), guardian and time. `SecureToken` exists in `Application/Common`. So most of this is wiring, not new design.

### 6.2 Flow

```
Student                      Server                            Guardian (email only)
-------                      ------                            ---------------------
Invite guardian  ------->    create GuardianAccess (Invited),
(email, relationship,        store token HASH, email link  --->  receives "Maya invited you"
 3 permissions)              expires in N days (setting)
                                                               opens /family/open/{token}
                             check hash, status, expiry <-------
                             mark Active, set AcceptedAt,
                             start a family session (cookie)
                             -> Family view (read only) ------>  sees what the student allowed

Press "Ask guardian to       create ConsentRequest (new),
consent" on the claim ---->  email link to that request   --->  opens link, reads consent text
                                                               and version, types full name,
                                                               ticks "I consent", submits
                             write ClaimConsent (Guardian),
                             audit, notify student,
                             re-check the submit gate  <-------
Submit unblocked
```

### 6.3 Rules

- **The link is the credential.** Token is random (at least 32 bytes), shown once in the email, stored hashed only (requirement 47.2). Never put it in logs, referrers or analytics; the open page swaps it for a session and removes it from the address bar.
- **Session:** opening the link issues a short family session (HttpOnly, Secure, SameSite cookie, around 30 minutes sliding, scoped to that one student). It is a separate scheme from student and staff JWT, with its own policy, so a guardian token can never reach a `/portal` or console route.
- **Revoke is immediate:** every family request checks the `GuardianAccess` row (Active, not expired, not revoked), not just the cookie. A student removing a guardian ends access on the next request (requirement 50.1).
- **Expiry:** from the program setting "Guardian Invite Expiry Days" (default 14). An expired link shows a plain page with a "ask the student to resend" message; the student's Resend creates a **new** token and invalidates the old one.
- **Link forwarding and email scanners:** the open step must not burn the link. Mail security scanners fetch links, so do not make it one-time; do make it reusable until expiry or revoke.
- **Consent needs more than a link.** Recommended: before signing, send a six-digit code to the same invited email and require it (valid 10 minutes, 5 tries). A forwarded email then cannot sign by itself. See open decision O2.
- **Consent record:** which `ConsentTemplate` and `TemplateVersion`, claim, guardian, typed name, time, IP and browser, on `ClaimConsent` plus an audit row. Consent is for **one claim**; it is not reusable and a withdrawn claim does not carry it over.
- **Read-only view:** offers and claim status shown only as the permission flags allow; nothing editable except consenting (requirement 48.1). Student switcher if the same email has several invites: group by `InviteEmail`, with one family session per link, so a switcher means opening another link or a "my students" list after a code check (O3).
- **Audit every guardian action** with `GuardianAccessId`, never a user id (requirement 49.1).
- **Abuse limits:** rate limit by IP and by token, a generic response for unknown tokens (no "valid but expired" leak to guessers beyond what the real guardian needs), invite cap per student per day.

### 6.4 New backend pieces (migration needed: one, owned by us)

| Piece | Note |
|---|---|
| `ConsentRequest` entity | ClaimId, GuardianAccessId, ConsentTemplateId and version, Status (Requested, Granted, Declined, Expired, Cancelled), RequestedAt, ExpiresAt, RespondedAt, TypedName, Ip, UserAgent, ReminderCount. One open request per claim and guardian |
| Family session | cookie or short JWT with a `family` claim and `GuardianAccessId` |
| Email templates | `guardian_invite`, `consent_requested`, `consent_code`, `consent_granted`, `consent_declined` (content editor C8 owns the wording) |
| Endpoints | `POST /portal/guardians` (invite), `PUT /portal/guardians/{id}` (permissions), `POST /portal/guardians/{id}/resend`, `DELETE /portal/guardians/{id}` (revoke), `POST /portal/claims/{id}/consent-requests`, `POST .../resend`, `DELETE .../{rid}` (cancel); `GET /family/open/{token}`, `GET /family/me`, `GET /family/students/{id}/plan`, `GET /family/consents/{rid}`, `POST /family/consents/{rid}/code`, `POST /family/consents/{rid}/grant`, `POST /family/consents/{rid}/decline` |
| Reminders | the outbox sends one reminder after 3 days, then marks the request Expired at the end of the claim window |
| Retire | `POST /auth/family/register` and the guardian role on `AppUser` for portal use. Keep them out of the live portal; delete later once DHE signs off |

### 6.5 Portal frontend changes (small, our side)

The Family pages already exist in the portal. Change: they open from `/family/open/{token}` with no sign-in, the sign-in page stops offering "I'm a parent", the student's Family tab gets "Ask to consent" with the request status (Requested, Seen, Consented, Declined, Expired) and the claim submit gate shows "Waiting for your guardian's consent". The guardian consent screen is new (text, version, name, code, consent or decline).

### 6.6 Console implication for Gurlal

Student 360, tab Guardians, must show invitation status, last opened, consent requests and their outcome, and allow staff to resend or revoke with a reason. He needs `ConsentRequest` in his student detail query once S5 lands. Add to C4's scope.

---

## 7. Sign-in

Today the backend has email and password with a demo persona list. The requirements say students sign in with **MyMassGov**; the real connection is not available. Plan: keep email and password and demo personas behind a `Demo:Enabled` flag for development and the demo; build the student API against `ICurrentUser` only, so swapping the identity source later does not touch portal code. Student self-registration and email verification stay as the stop-gap until DHE confirms the MyMassGov details (O4).

---

## 8. Definition of done for an area going live (S7)

1. Endpoints deployed to the dev API, in Swagger, matching the contract file.
2. `gen:api` run; differences settled and written down.
3. Backend tests for the area: happy path, wrong student gets 404, wrong role gets 403, validation errors, audit row written.
4. Portal: `VITE_API_MODE=live` for that area passes its Playwright steps as Maya, Jordan (needs linking), Lin (locked) and Ana (guardian link).
5. Loading, empty and error states shown for real failures (API down, 401, 409, 422).
6. Money in `MoneyText`, times in Eastern Time (`DateText`), Spanish keys present for any new text.
7. Mock handlers for the area kept; they stay as offline mode and for tests.

---

## 9. Order, with Thursday (2026-12-17) in view

Honest scope: 28 days of work does not fit in two days. For Thursday:

- **Demo as planned on the mock portal** and Gurlal's live console pieces (sign-in, users, students grid, profile templates). The demo story lives in `THURSDAY.md`.
- **If there is time before Thursday:** S0 and the start of S1 only, so sign-in plus the landing page content run live. Do not start S4 or S5 before the demo; they change the database and are the easiest way to break a working demo.
- **After Thursday**, week by week: week 1 S0 to S2; week 2 S3 and S6; week 3 S4; week 4 S5 and S7 begins; week 5 S7 finishes and S8. Gurlal's C3 to C8 should land in the same five weeks so each portal area has its console half when it goes live: C5 and C6 before S4 goes live; C8 content and consents before S5 goes live.

---

## 10. Risks

| Risk | Effect | Handling |
|---|---|---|
| Colleges and DHE both edit the same form with no approval step | Conflicting edits, a college changing a shared question, a bad change going live | Draft base-version check, global questions never edited by colleges (reuse or copy), frozen version on open claims, restore, full change log (`DECISIONS.md` D-02) |
| Guardian secure link replaces MyMassGov sign-in | DHE may refuse; legal weight of a consent signed from an email link | Raise now (O1, O2). The email-code step is cheap insurance |
| Two developers, one repo, one migration chain | Snapshot conflicts, broken builds | Section 4 |
| Claim submit depends on delivery (Gurlal's C6) | S4 cannot show "delivered" | Submit writes the `Delivery` row as Pending; his worker sends later |
| Offers need real data | Empty portal | Seed has about 400 students and offers; C5 import comes after |
| Email in production | Invite links never arrive | Pickup-directory sender works for dev; choose the real sender before S5 goes live (O5) |
| Student portal text is hard-coded in places | Content editor changes would not show | S1 binds the portal text keys to `ContentBlock`; keep the English defaults as fallback |

---

## 11. Decisions I need from you (and DHE)

| # | Question | My recommendation |
|---|---|---|
| O1 | May guardians skip MyMassGov and use the email link? (changes requirement 48 and flow step 2) | Yes for viewing; get DHE to confirm in writing before S5 |
| O2 | Should signing a consent need an extra emailed code? | Yes |
| O3 | A guardian with several students: one link per student or a combined list? | One link per student for now; combined list later |
| O4 | Keep email and password student accounts until MyMassGov details arrive? | Yes, behind a flag |
| O5 | Which real email service for production (invites are the first critical email)? | Decide before S5 |
| O6 | Where does this plan live for Gurlal: this `docs` folder, the backend repo, or the console repo? | Backend repo `docs/` on its own branch, raised as a pull request by you |
| O7 | Who owns migrations in a given week? | Whoever has the larger schema change; the other waits |

---

## 12. What I did not check

- Whether the backend builds and all its tests pass today.
- The admin console's behaviour in a browser; I read its route table and file list only.
- How `ProfileFormBuilder` validates answers in detail (I read the rule evaluator and the builder's outline, not every line).
- The delivery worker and email sending beyond the interface names.
- `docs/build-progress.md` in this folder describes an earlier build that was removed; it is out of date and should not be given to Gurlal.
