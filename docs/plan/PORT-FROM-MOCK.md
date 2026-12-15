# Port from the mock, and clear the mock

The portal mock (`mymassfuture-studentportal/src/mocks`) is not only fake data. It also holds **business rules** the backend does not have yet. If these are not ported, binding the UI to the API silently loses behaviour. This file lists every rule, with the file to read, and then the removal list.
"Read" paths are relative to `mymassfuture-studentportal/src/mocks`. Where a number is a setting (claim window, consent required, expiry days), the backend reads it from `ProgramSetting`, never from a constant.

## 1. Rules to implement on the server

### 1.1 Claimability and the claim window (task B6.2) — read `rules/claims.ts`

- Statuses that count as an **active** claim: `Submitted`, `Delivered`, `Acknowledged`. A `Draft` is not active. A student has at most one active claim and at most one draft.
- **Window open** = claim window not force-closed, and now is between the term's `claimWindowOpensAt` and `claimDeadlineAt`. FA2027: opens 2026-12-01 09:00 ET, closes 2027-05-01 23:59 ET (stored in UTC in the mock: `2026-12-01T14:00:00Z`, `2027-05-02T03:59:00Z`). Change-selection deadline is the same instant. All dates shown in Eastern Time.
- **Can this offer be claimed?** First match wins, each with a reason code and a plain message:
  1. Student already has an active claim at this offer → `CLAIM_ACTIVE_EXISTS` ("You claimed your spot here (number).")
  2. Offer `Expired` → `OFFER_NOT_AVAILABLE`
  3. Offer not `Available` → `OFFER_NOT_AVAILABLE`
  4. Offer type `AdditionalStepRequired` → `OFFER_ADDITIONAL_STEP` (message from the offer's note)
  5. Window closed → `CLAIM_WINDOW_CLOSED`
  6. Student has an active claim elsewhere → `CLAIM_ACTIVE_EXISTS` ("Change your selection from Activity to claim a spot here.")
  7. Otherwise claimable.
- **Claim number** format `DA-2027-000123` (prefix by term, six digits, sequence in the database, never reused).

### 1.2 Steps, blockers and submit (B6.1, B6.2, B6.4) — read `rules/claims.ts`

- Six steps: 1 Confirm your profile, 2 Choose your program, 3 Start term and housing, 4 Contact and communication, 5 Acknowledgments and consent, 6 Review and submit.
- Step is **valid** when: 1 profile confirmed; 2 a program chosen or "not sure yet"; 3 housing interest chosen; 4 contact confirmed; 5 every **required** acknowledgment accepted, the student consent (`SHARE_WITH_INSTITUTION`) granted, and a typed name present.
  - **Change for configurable forms:** step 4 also requires every required question of the institution's frozen `ClaimQuestions` template (B6.3).
- **Submit blockers**, all re-checked on the server at submit, each returned as its own error code (the portal shows all of them): window closed `CLAIM_WINDOW_CLOSED`; offer changed `CLAIM_OFFER_UNAVAILABLE`; another active claim `CLAIM_ACTIVE_EXISTS`; any step invalid `CLAIM_STEP_INCOMPLETE`; **guardian consent needed** (student under 18, the setting "Guardian Consent Required" is yes, and no guardian consent yet): `CLAIM_GUARDIAN_CONSENT_REQUIRED` if an Active guardian exists, else `CLAIM_NO_GUARDIAN` (tell the student to invite one or contact DHE).
- **Under 18** is computed from date of birth at the moment of the check: under 18 until the 18th birthday.
- Acknowledgments and consents are stored with the **template code and version** the student saw. Consent text and acknowledgment text merge `{graduation_year}` and `{institution}`.
- The confirmation email merges `{name}`, `{institution}`, `{claim}`, `{term}`, `{program}`, `{deadline}` into the `claim confirmation` email template (C8.3).

### 1.3 Delivery and the student tracker (B6.6, C6.3) — read `rules/claims.ts`

- Mock timing (5 s sent, 10 s delivered) is a demo shortcut. Real rule: submit creates a `Delivery` as Pending; the worker (C6.3) sends it, retries after **1, 5, 15 and 60 minutes**, marks it Failed after the configured attempts (default 5) with a Delivery failure work item, stores the exact record sent, and the **institution acknowledges** (requirements 71 to 75, `DECISIONS.md` D-03).
- The student's **tracker** has three steps: Submitted, Sent to college, Received by college. Acknowledged = Received. **The student never sees "Failed"**: a failed delivery shows as "still sending" (queued). Failures go to the DHE work queue.
- Events written for the Activity page: `Delivered` ("{college} received your claim."), `Acknowledged` ("{college} confirmed it has your claim.").

### 1.4 Tasks (checklist) (B7.1) — read `rules/tasks.ts`

Tasks are generated from **task templates** (console rules page "task templates", C8.4). The generator is idempotent: it never duplicates a task and never reopens a `Done` one. Conditions: `HasOffers`, `Under18`, `NoActiveClaim`, `ClaimSubmitted`, `HousingOnCampus`. Stages in order: ReviewOffers, Claim, AfterClaim, GetReady. Current templates (move to the database):

| Code | Title | Stage | When | Mode | Due |
|---|---|---|---|---|---|
| REVIEW_OFFERS | Review your offers | ReviewOffers | HasOffers | Student | |
| COMPARE | Compare your top choices | ReviewOffers | HasOffers | Student | |
| COST_PLAN | Make a cost plan | ReviewOffers | HasOffers | Student | |
| INVITE_GUARDIAN | Invite a parent or guardian | ReviewOffers | Under18 | Student | deadline minus 14 days |
| CLAIM_SPOT | Claim your spot | Claim | HasOffers | System (done when a claim is submitted) | deadline |
| WELCOME_EMAIL | Watch for your welcome email from {institution} | AfterClaim | ClaimSubmitted | Student | submitted plus 7 days |
| FINAL_TRANSCRIPT | Submit your final transcript to {institution} | AfterClaim | ClaimSubmitted | Student | term start minus 60 days |
| HOUSING | Apply for housing at {institution} | GetReady | HousingOnCampus | Student | term start minus 120 days |
| FAFSA | Complete the FAFSA or MASFA | GetReady | ClaimSubmitted | Student | term start minus 120 days |
| ORIENTATION | Sign up for orientation at {institution} | GetReady | ClaimSubmitted | Student | term start minus 45 days |

A **document request** (from DHE or a college) becomes a task of its own, completes when the document is `Accepted`, and reopens if it is `Returned`. A task with `{institution}` is created only once the student has an active claim.

### 1.5 Documents (B8) — read `handlers/documents.ts`

- Allowed extensions: pdf, jpg, jpeg, png. Maximum 10 MB. The first bytes must match the type (a renamed file fails: `DOC_SIGNATURE_MISMATCH`). Error codes: `DOC_TYPE_NOT_ALLOWED`, `DOC_TOO_LARGE`, `DOC_SIGNATURE_MISMATCH`, `DOC_LOCKED` (a request already `Accepted` cannot be replaced).
- Category `Requested` when it answers a document request, else `Other`. A student sees only their own files. Deletion is a soft remove. Downloads stream with the right content type. Every upload and delete is audited.
- Receipts and letters are PDFs from `DocumentTemplate` (the mock's `samplePdf` is a placeholder).

### 1.6 Linking (B2) — read `handlers/linking.ts`

- Find a record: at most **2** misses (`MAX_FIND_MISSES`), then `HelpRequired`; do not reveal which field did not match.
- Identity questions: a set mixes the true answer with distractors; at most **3 failed sets** (`MAX_FAILED_SETS`), then the account is **Locked** and a work item is created. Counts and limits come from settings.
- Result codes the portal expects: `Matched`, `NoMatch`, `HelpRequired`; `Passed`, `Failed`, `Locked`; with `attemptsLeft` and `setsLeft`.

### 1.7 Profile corrections (B4.2) — read `handlers/profile.ts`

Each profile field is returned with its **source** (You, Your account, School record (DESE)), whether it is **editable**, whether a change **requires review** (the address does: it goes to DHE), and help text. `FieldPolicy` decides these. Direct edit writes and audits. A change that needs review, or a correction of a school-record field, creates a `ProfileChangeRequest` and a console correction item. Only **one open correction per field** (`PROFILE_CORRECTION_OPEN`, 409). Approve applies it; reject returns the staff note to the student. The mock's field list is in `handlers/profile.ts` (preferred name, address, email, mobile phone, text opt-in, preferred language, priorities, interest areas, regions, housing).

### 1.8 Guardian rules (B11) — read `handlers/guardians.ts`, `handlers/family.ts`, then `../implementation-plan-student-apis.md` section 6

The mock models a guardian **account**. **Do not port that.** The new rule: secure link, no account, student-requested consent, revoke at once. Port only the permission filtering (`CanSeeOffers`, `CanSeeClaimStatus`, `CanGetReminders`) and the read-only family plan shape.

### 1.9 Cost planner (B5.3) — read `../features/planner/calc.ts`

The totals formula is in the portal. The server must produce identical totals for the same inputs; use the portal's calc test values as the first backend tests. After B5.3 the portal displays the server numbers.

### 1.10 Computed fields on offers (B5.1)

Net cost, estimated aid, deadline, saved flag, claimability (1.1), and the per-offer "Needs an additional step" note are server-computed. Check `fixtures/offers.ts` and `handlers/offers.ts` for the exact fields.

## 2. Data that lives only in the mock (move to backend seeds, X5)

| Mock file | Content | Goes to |
|---|---|---|
| `fixtures/institutions.ts` (626 lines) | 29 campuses: names, slugs, location, type, costs, programs, photos, links | `Institution` plus reference seed (`ReferenceDataSeed`); photos to storage or a URL field |
| `fixtures/programs.ts` | Programs per institution | `Program` seed |
| `fixtures/lookups.ts` | Priorities, interest areas, regions, languages, guardian relationships, withdraw reasons, correction reasons | `LookupValue` seed |
| `fixtures/content.ts` | Landing and help text, FAQ, support block (EN and ES) | `ContentBlock` seed (`ContentSeed`), editable in C8.1 |
| `fixtures/templates.ts` | Acknowledgments (GRADUATE, ENROLL_INTENT, FINANCIAL_AID, ONE_CLAIM, NEXT_STEPS), consents (SHARE_WITH_INSTITUTION, GUARDIAN_CONSENT), confirmation email | `AcknowledgmentTemplate`, `ConsentTemplate`, `EmailTemplate` seeds |
| `fixtures/term.ts` | FA2027 term and the claim window | `Term` and `ProgramSetting` seed |
| `fixtures/people.ts`, `seed.ts` | The cast: Maya, Ana, Jordan, Lin, Taylor and their offers, claim, tasks, documents, threads | Demo seed behind `Demo:Enabled` (B0.5) |
| Spanish text in `src/i18n/es.json` | Interface strings | Stays in the portal (interface text is not content) |

## 3. Mock retirement (task P12 for the portal, C12 for the console)

Do it **per area, only after that area is live and its tests pass**. Order: public, linking, home, profile, offers and planning, tasks, documents, messages and notifications, activity, claims, family.

For each area:
1. Confirm the matrix rows are ticked (`BINDING-MATRIX.md`).
2. Delete `mocks/handlers/<area>.ts`, its rule file, and the fixtures only that area used; drop its entry in `handlers/index.ts`.
3. Remove the area from `VITE_LIVE_AREAS` (it is now the only mode).
4. Run `tsc`, lint, tests, and open the pages as the persona.
5. Update `TASKS.md`.

Final cleanup when every area is gone:
- Delete `src/mocks` from the app bundle, `DevPanel`, `VITE_API_MODE`, the `msw` service worker file in `public/`, and the mock section of the README.
- Keep **one** small test-only folder for unit tests (for example `src/test/msw`) with a few handlers for component tests. It must not be imported by app code.
- The contract test (`contract.test.ts`) is replaced by a generated-types check: `gen:api` produces no diff.
- The AI assistant (`features/assistant`) is its own decision (X7). If it stays a mock, label it clearly in code and in the README as the only remaining mock.
