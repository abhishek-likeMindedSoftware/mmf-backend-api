# Decision log

Decisions made by the product owner (Abhishek). Both sessions treat these as settled. If you disagree, write an **Ask** in `TASKS.md`; do not quietly build something else.
Newest at the bottom of each section. Status: **Settled** (build it), **Proposed** (my recommendation, awaiting a yes), **Open**.

---

## D-01. Rule logic lives only on the server — Settled (2026-12-15)

- The student portal and the console **share no code**. The portal contains **no rule engine**: no show-when, no required-when, no calculation, no validation logic of its own for configurable fields.
- The server decides everything about a configurable form: what is visible, what is required, calculated values, field errors. The portal sends answers and renders what comes back.
- The rule format already exists in `mmf-backend-api` and is the format to use: `ProfileRuleSet { showWhen, requireWhen }`, each a group `{ match: all|any, conditions: [{ fact, op, value }] }` with 12 operators (`isTrue`, `isFalse`, `isFilled`, `isBlank`, `eq`, `neq`, `gt`, `gte`, `lt`, `lte`, `in`, `contains`), evaluated by `ProfileRuleEvaluator`; the form is built by `ProfileFormBuilder` (visibility, required, calculations, references, signatures, completeness). No new format is invented.
- Consequence: the backend needs an **evaluate** endpoint that takes the answers typed so far and returns the form state (task B6.7). The console preview already feeds "values to use instead of the stored ones" into the builder; reuse that.
- Consequence: the portal's `DynamicForm` (P-DF) is a pure renderer. It debounces and calls evaluate (about 300 ms after typing stops, and on blur). The server is also the final check on save and on submit.
- Out of scope now: instant client-side show and hide with no round trip. Can be added later without changing the contract because the server already returns the rules.

## D-02. Who configures the forms — Settled (2026-12-15)

- **Colleges and DHE administrators edit the same configurable form for a college.** There is one claim-questions form per college (per term); both can change it.
- **No approval step and no hard blockers.** A college user can change and publish their own form directly. A DHE administrator can also change any college's form directly.
- **Every change is logged for everyone who makes it**: who (user, role, college), what (form, version, section, question), when, the action (draft created, edited, published, retired, restored), and the **before and after** of what changed. A note is allowed but not required.
- Colleges can also configure their **additional-step requirements** (see D-04).
- DHE alone configures the student **profile** and the **guardian consent** form. Colleges cannot change those.
- A college user can only see and change **their own college's** forms. Another college's form is a 404, as with every other institution-scoped record.
- This **extends the requirements**: the functional requirements limit an institution user to Overview, Deliveries, Document Requests and Reports (requirement 75.1, role table). Mention it to DHE so it is on record (see X8). It does not block building.

How the rules of D-02 are made safe without an approval step:

| Risk | How it is handled |
|---|---|
| Two people edit the same form at once | A published version is never changed; every edit works on a **draft** and publishing makes the **next version**. A draft carries the version it started from; saving a draft that is out of date is refused with a clear message (nothing is lost). |
| A change breaks a student's open claim | The version is **frozen on the claim** when it starts (X2). Only new claims use the new version. |
| A college changes a shared question that other colleges use | The question bank is **global**. A college **never edits a global question**. It can (a) use a global question as it is, changing only how it appears in its own form (required or not, order, show-when rule, its own help text), or (b) **copy** a global question into its own and edit that. Needs an owner on questions and sections (task C8b). |
| A bad change goes live | **Restore**: any earlier published version can be re-published as a new version. Everything stays in the history. |
| DHE wants visibility without a gate | A "Form changes" view in the Audit Log filtered to template changes, newest first; optional email digest later. Non-blocking. |

## D-03. Delivery follows the requirements — Settled (2026-12-15)

- "Do what the requirements say." Delivery is as in requirements 71 to 75: the claim is sent in the **standard enrollment intent record** through the college's channel; retried after **1, 5, 15 and 60 minutes**; marked **Failed** after the configured attempts (default 5) with a **Delivery failure work item**; the **exact record sent is stored** and shown in a payload viewer; the institution **acknowledges**; staff can resend, institution users cannot.
- The student never sees a failure; a failed delivery shows as "still sending".
- **Proposed addition (needs DHE and the colleges to confirm the channel can take it):** answers to a college's own claim questions are **added to the delivery payload in a separate `institutionAnswers` section**, only for questions marked "include in delivery" (the flag already exists). The standard fields do not change. If a college's channel cannot accept extra fields, the answers stay visible to the college user in the console on the claim. Decision for DHE: X9.

## D-04. Additional-step requirements configured by colleges — Settled in intent, details Proposed (2026-12-15)

What the requirements say: an **Additional step required** offer is one "the college will confirm only after the student completes a stated step" (requirement text near offer type and 34.2); it carries an **additional step note**, set today by the offer file. The student cannot claim it in the portal.

What you asked: universities should be able to configure these additional-step requirements.

Proposed design (build in Wave 3, after claim questions; nothing before Thursday):

1. **Stage A: requirements text and checklist.** A college sets, for its institution, the **additional-step requirements** shown on its Additional Step offers: a title, a plain-language description (English and Spanish), a deadline, and optional required documents. The offer file's per-offer note still wins when present. The student sees this on the offer detail and as a checklist task. Editable by the college and by DHE, with the same logging as D-02.
2. **Stage B: student completes the step in the portal (only if DHE confirms).** New template purpose `AdditionalStep`: the college can add questions the student answers and documents the student uploads. The answers and documents are **delivered to the college** through the delivery in D-03. The college confirms by the offer file as today (the offer becomes Direct Admission), not by a button in the portal. Needs a new enum value, a migration and a decision on the student's flow.
3. Stage B is optional until DHE confirms; Stage A is enough to meet the intent in the meantime.

## D-06. One session builds both sides, demo scope — Settled (2026-12-15)

- **Gurlal stops and commits what he has.** From his commit, **one Claude session (with Abhishek) builds both the DHE console and the student portal side by side**, on a **single backend**. The two-session split (PS and CS) and the Asks table are no longer needed. `PROMPT-FOR-GURLAL.md`, `AGENT-CONSOLE.md` and `AGENT-PORTAL.md` are kept for reference only.
- **Scope is the demo:** the main admin workflows and the main student workflows, each built **as a pair**: one screen where DHE (or a college) configures something, and the student portal screen that uses it. Order and pairs are in `BUILD-ORDER.md`.
- **Do not start until Abhishek says "start".** First actions after "start": pull Gurlal's commit, build and test, then slice 0.
- Where a decision below says "easiest for the demo", the stronger version stays on the list in `BUILD-ORDER.md` under "Before production".

## D-07. Decisions taken for the demo (by requirements first, otherwise the easiest approach) — Settled (2026-12-15)

| ID | Decision | Basis |
|---|---|---|
| X2 | **Which form applies (simplified by Abhishek, 2026-12-15):** one **global claim-questions form is seeded in the database** and every college uses it by default. A college (or DHE on its behalf) can change that college's form; the college then has **its own form** and the global one no longer applies to it. Two levels only: the college's own form if it has one, else the global form. Term-specific forms are not used for the demo (the field stays) | Abhishek's instruction; simplest |
| X2 | **Where college questions appear:** a **separate step "Questions from {college}"** between contact and acknowledgments, **shown only when the college's form has visible questions**. Other colleges still see six steps | Cleanest; small change to the "six steps" text, noted under X8 |
| X2 | **When the version freezes:** when the claim is **started** (the draft stores the template id and version). Submitted claims keep it permanently | Easiest. Stale-draft refinement is in "Before production" |
| X2 | **Submitted is final (Abhishek, 2026-12-15):** once a claim is submitted nothing in it can be edited: answers, form version, acknowledgments and consents stay as submitted. Only withdraw, or change selection (which withdraws and starts a new claim), as in the requirements. Only **drafts** can be affected by a later change to a college's form | Abhishek's instruction; requirements 38 to 44 |
| X2 | **Copy on first edit (requirements are silent, so the recommended option):** no per-college copies at the start; the first edit by a college or DHE copies the global form into that college's own form. Until then the college follows the global form. "Reset to DHE standard" drops the copy (logged) | Requirements do not cover it; simplest and keeps DHE fixes flowing |
| X3 | **Guardians use the secure link only (confirmed by Abhishek, 2026-12-15).** No account, no sign-in, no MyMassGov step for guardians. Link reusable until expiry; revoke ends access on the next request. Consent is by typed name and an explicit "I consent" tick. No emailed code for now (kept on the Before-production list). This departs from the requirements text ("signs in with MyMassGov"); noted under X8 | Abhishek's decision |
| X4 | **Migrations and branches:** moot with one session; one migration per feature; you manage branches; nothing pushed to main | One owner |
| X5 | **Seeds:** I move the portal fixtures (29 colleges, programs, lookups, content, acknowledgments, consents, term, demo cast) into the backend seeds | One owner |
| X6 | **No email sending in the demo (Abhishek, 2026-12-15).** Nothing is emailed and there is no Outbox page. The guardian invite link and the consent-request link are **shown to the student in the portal with a Copy link button** (demo only), and the student shares or opens them. The confirmation email stays a preview in the portal (already exists). **Documents are stored on local disk** behind a storage interface. Real email and cloud storage are on the Before-production list | Abhishek's instruction |
| X7 | **AI assistant:** stays the mock; clearly labelled the only mock left | Out of the main workflows |
| X-uni | **There is no separate university portal (confirmed 2026-12-15).** Colleges use the same DHE console; the Institution User role shows a limited view (Overview, Deliveries, Document Requests, Reports, plus our college forms and additional steps) scoped to their own college. Claims reach the college's systems through its channel (REST, file, CRM; a fake endpoint in the demo) and also show in that college's Deliveries page. No college email notification | Requirements 72, 75; Abhishek: build as the requirements have it |
| X9 | **Confirmed:** college answers are included in the delivery record (separate section) and shown on the claim to that college's console users | Abhishek: build per requirements |
| X8 | DHE note about colleges configuring forms and the extra step: written for you to send; not a blocker | Non-blocking |
| D-04 | **Additional steps:** stage A only (text, EN and ES, deadline, optional documents), built last in the demo scope; stage B not built | Matches the requirements' stated-step wording |

## D-05. (superseded by D-07) Items that were open

| ID | Item | Status |
|---|---|---|
| X2 | Which published template applies and when the version freezes | Open |
| X3 | Guardian by secure link and consent code, DHE sign-off | Open |
| X4 | Migration owner per week, integration branch | Open |
| X5 | Who owns the reference-data seeds | Open |
| X6 | Production email sender and document storage | Open |
| X7 | The AI assistant | Open |
| X8 | Tell DHE that colleges can now configure their forms (requirement change on record) | Open, non-blocking |
| X9 | DHE and colleges confirm extra `institutionAnswers` in the delivery payload | Open, non-blocking |
