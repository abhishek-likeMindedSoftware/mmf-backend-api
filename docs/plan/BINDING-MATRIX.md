# Binding matrix

Every screen and every form, the endpoint it uses, which task builds the backend, which task binds the UI, and whether it is live.
Tick `[x]` in the **Live** column only when the page works with the mock off, as the persona named in the task, with the backend tests passing.
Endpoint paths for the portal are exactly what `mymassfuture-studentportal/src/api/*.api.ts` calls today (the contract the mock honours). If the backend must differ, change this table, the portal API file and the mock together (`README.md` rule 7).
`BE` column: `none` = no endpoint in `mmf-backend-api` yet (checked 2026-12-15).

---

## Part A. Student and guardian portal

### A.1 Public and sign-in (no navigation, `/`, `/login`, `/link/*`)

| Page or form | Endpoints | BE | Backend task | UI task | Live |
|---|---|---|---|---|---|
| Landing `/` (text, how it works, FAQ teaser, language) | `GET /public/landing?lang=` | none | B1 | P1 | [ ] |
| Support block (footer, help) | `GET /public/support` | none | B1 | P1 | [ ] |
| Any page text from the content editor | `GET /content/{key}?lang=` | none | B1 | P1 | [ ] |
| Sign in `/login` (persona buttons in dev; email and password stop-gap; MyMassGov later) | `POST /auth/portal/login` (exists), `GET /auth/demo/personas`, `POST /auth/demo/{key}` (exist), `GET /auth/me`, `POST /auth/logout` | **partial** (me needs portal fields) | B3 | P1 | [ ] |
| Student registration and email verification (stop-gap) | `POST /auth/portal/register`, `POST /auth/verify-email` (exist) | exists | none | P1 | [ ] |
| Find my record `/link` (form: names, DOB, school, ZIP) | `POST /portal/link/find` | none | B2 | P2 | [ ] |
| Verify identity `/link/verify` (form: identity questions) | `POST /portal/link/questions`, `POST /portal/link/verify` | none | B2 | P2 | [ ] |
| Locked `/link/locked` | `GET /portal/link/summary` | none | B2 | P2 | [ ] |
| Record linked `/link/done` | `GET /portal/link/summary` | none | B2 | P2 | [ ] |

### A.2 My plan

| Page or form | Endpoints | BE | Backend task | UI task | Live |
|---|---|---|---|---|---|
| Home `/portal` (next step, claim card, tracker, tasks, deadline) | `GET /portal/home` | none | B3 | P3 | [ ] |
| Navigation badges (checklist, documents, messages, notifications) | `GET /portal/nav-counts` | none | B3 | P3 | [ ] |
| Welcome `/portal/welcome` (3 steps) and skip | `GET /portal/welcome`, `PUT /portal/onboarding`, `POST /portal/onboarding/skip`, `POST /portal/onboarding/complete` | none | B3 | P3 | [ ] |
| Welcome profile step `/portal/welcome/profile` (form) | `GET /portal/profile`, `PUT /portal/profile/contact` | none | B4.1, B4.2 | P4 | [ ] |
| Priorities `/portal/welcome/priorities` (ranking form) | `GET/PUT /portal/preferences` | none | B4.2 | P4 | [ ] |
| Checklist `/portal/checklist` (mark done) | `GET /portal/tasks`, `POST /portal/tasks/{id}/done` | none | B7.1 | P6 | [ ] |

### A.3 Choose

| Page or form | Endpoints | BE | Backend task | UI task | Live |
|---|---|---|---|---|---|
| My Offers `/portal/offers` (filters, sort, save) | `GET /portal/offers`, `POST /portal/offers/{slug}/save` | none | B5.1 | P5 | [ ] |
| Offer detail `/portal/offers/:slug` (note form, **Ask a question** form, claim button) | `GET /portal/offers/{slug}`, `PUT /portal/offers/{slug}/note`, `POST /portal/offers/{slug}/questions` | none | B5.1, B9.1 | P5, P8 | [ ] |
| Compare `/portal/compare` (add and remove colleges) | `GET /portal/compare?o=` | none | B5.2 | P5 | [ ] |
| Explore `/portal/explore` (map, filters) | `GET /portal/institutions` | none | B5.2 | P5 | [ ] |
| Institution `/portal/explore/:slug` | `GET /portal/institutions/{slug}` | none | B5.2 | P5 | [ ] |
| Cost planner `/portal/planner/:slug?` (inputs form, college picker) | `GET /portal/plans/{slug}`, `PUT /portal/plans/{slug}` | none | B5.3 | P5 | [ ] |
| Claim my spot `/portal/claim` step 1 profile, 2 program, 3 term and housing, 4 contact | `GET /portal/claims/current`, `POST /portal/claims`, `PUT /portal/claims/{n}/steps/{1-4}` | none | B6.1, B6.3 | P10, P-DF | [ ] |
| Claim step 4 live form state as the student types (visible, required, calculated, errors) | `POST /portal/claims/{n}/form/evaluate`, `GET /portal/claims/{n}/form` | none | B6.7, B6.3 | P-DF | [ ] |
| Offer detail: college's additional-step requirements (and the offer-file note) | part of `GET /portal/offers/{slug}` | none | B6.9 | P5 | [ ] |
| Claim step 5 acknowledgments and consent (checkboxes, typed name, **Ask guardian to consent**) | `PUT /portal/claims/{n}/steps/5`, `POST /portal/claims/{n}/consent-requests` | none | B6.1, B11.3 | P10, P11 | [ ] |
| Claim review `/portal/claim/review` and submit | `GET /portal/claims/{n}/review`, `POST /portal/claims/{n}/submit`, `DELETE /portal/claims/{n}` | none | B6.2, B6.4 | P10 | [ ] |
| Confirmation `/portal/claim/:n/confirmation` (email preview, receipt PDF) | `GET /portal/claims/{n}/confirmation`, `/email`, receipt (new, add to contract) | none | B6.4 | P10 | [ ] |
| Withdraw and change selection (dialogs, reason form) | `POST /portal/claims/{n}/withdraw`, `/change-selection` | none | B6.5 | P10 | [ ] |

### A.4 My records

| Page or form | Endpoints | BE | Backend task | UI task | Live |
|---|---|---|---|---|---|
| Documents `/portal/documents` (upload form, delete, open) | `GET/POST /portal/documents`, `DELETE /portal/documents/{id}`, file download (add to contract) | none | B8 | P7 | [ ] |
| Messages `/portal/messages/:id?` (new message form, reply form) | `GET/POST /portal/threads`, `GET /threads/{id}`, `POST /threads/{id}/messages`, `POST /threads/{id}/read` | none | B9.1 | P8 | [ ] |
| Activity `/portal/activity` (filters, paging) | `GET /portal/activity?filter=&page=` | none | B10 | P9 | [ ] |

### A.5 Account

| Page or form | Endpoints | BE | Backend task | UI task | Live |
|---|---|---|---|---|---|
| My Profile `/portal/profile` (view, edit contact form, change address form, request correction form, preferences) | `GET /portal/profile`, `PUT /profile/contact`, `POST /profile/address`, `POST /profile/corrections`, `GET/PUT /portal/preferences`, `GET /portal/lookups` | none | B4.1, B4.2 | P4, P-DF | [ ] |
| Family Access `/portal/family` (invite form, permissions, resend, remove, **consent requests with status**) | `GET/POST /portal/guardians`, `PUT/DELETE /portal/guardians/{id}`, `POST /portal/guardians/{id}/resend`, consent requests (below) | none | B11.1, B11.3 | P11 | [ ] |
| Notifications `/portal/notifications` (list, mark read, preferences form) | `GET /portal/notifications?page=`, `POST /notifications/{id}/read`, `POST /notifications/read-all`, `GET/PUT /portal/notification-preferences` | none | B9.2 | P8 | [ ] |
| Help `/portal/help` (FAQ, contact) | `GET /public/support`, `GET /content/{key}` | none | B1 | P1 | [ ] |
| AI assistant (drawer, every page) | mock engine only | n/a | X7 | P14 | [ ] |

### A.6 Guardian secure link (no sign-in) and preview

**Changed by the secure-link decision (X3).** The mock currently does `POST /auth/family/mymassgov`, `GET /family/invites/{token}` and `POST /family/invites/{token}/accept`; these are replaced.

| Page or form | Endpoints | BE | Backend task | UI task | Live |
|---|---|---|---|---|---|
| Open invite `/family/open/:token` (no sign-in; shows student name and what will be shared; swaps token for a session) | `GET /family/open/{token}` | none | B11.2 | P11 | [ ] |
| Family view `/family` (student switcher if several; read-only plan filtered by permissions) | `GET /family/me`, `GET /family/students/{id}/plan` | none | B11.2 | P11 | [ ] |
| **Consent page** `/family/consent/:requestId` (text and version, email code, typed name, consent or decline) | `GET /family/consents/{rid}`, `POST .../code`, `POST .../grant`, `POST .../decline` | none | B11.3 | P11 | [ ] |
| Staff preview `/preview?token=` | `GET /preview?token=` (and every portal endpoint in read-only mode) | none | B11.5 | P3 | [ ] |

### A.7 Forms inventory (react-hook-form forms in the portal today, plus wizard forms)

All must end up server-validated, with errors shown per field from the server response.

| Form | Where | Source of fields after binding |
|---|---|---|
| Find my record | `features/linking/FindRecordPage` | Fixed (identity rules, not template) |
| Identity questions | `VerifyIdentityPage` | `IdentityQuestion` rows from the server |
| Contact edit | `profile/ContactOffcanvas` | Profile template + `FieldPolicy` |
| Address change | `profile/AddressOffcanvas` | Profile template + `FieldPolicy` |
| Correction request | `profile/CorrectionOffcanvas` | `FieldPolicy` list of correctable fields |
| Preferences, priorities | `profile/PreferencesForm`, `welcome/PrioritiesPage` | Template or fixed list from server |
| Ask a question | `offers/AskQuestionOffcanvas` | Fixed |
| Offer note | `offers/OfferDetailPage` | Fixed |
| Cost planner inputs | `planner/PlannerPage` | Fixed; totals computed by server |
| Claim steps 1 to 5 | `claim/StepPanels` | **Step 4 questions: published `ClaimQuestions` template for the institution** (`P-DF`); steps 1, 2, 3, 5 fixed shell with server data |
| Guardian invite and permissions | `family/FamilyAccessPage` | Fixed |
| Consent (guardian) | new | `ConsentTemplate` text and version |
| Document upload | `documents/UploadButton` | Fixed (type and size rules from server) |
| New message, reply | `messages` | Fixed |
| Notification preferences | `notifications` | Fixed |

---

## Part B. DHE console

Contract: `reference/DHE_CONSOLE_PLAN.md` section 8.3 (endpoints) and the page specs near the end of that file. Today only the rows marked **exists** have a backend.
Owner for all of Part B: console session. `Live?` is for CS to fill in C-0.2.

| Route | Page | Built in UI? | Backend | Milestone task | Live |
|---|---|---|---|---|---|
| `/login`, `/forgot-password`, `/reset-password`, `/change-password` | Auth | built | exists | C1 | [ ] |
| `/forbidden`, not found | Errors | built | n/a | C1 | [ ] |
| `/` | Overview | placeholder | none | C10.1 | [ ] |
| `/work-queue`, `/work-queue/:id` | Work queue | placeholder | none | C3 | [ ] |
| `/data-sources`, `/data-sources/:id/:tab?` | Data sources | placeholder | none | C7.1 | [ ] |
| `/offer-files`, `/offer-files/:id/:tab?` | Offer files | placeholder | none | C5 | [ ] |
| `/field-mappings` | Field mappings | placeholder | none | C7.2 | [ ] |
| `/offers`, `/offers/:id` | Offers | placeholder | none | C6.1 | [ ] |
| `/claims`, `/claims/:id` | Claims | placeholder | none | C6.2 | [ ] |
| `/students` | Students and profiles list | built | exists (grid) | C4.1 | [ ] |
| `/students/:id/:tab?` | Student 360 | placeholder | none | C4.1, C4.4 | [ ] |
| `/corrections` | Profile corrections | placeholder | none | C4.3 | [ ] |
| `/deliveries`, `/deliveries/:id/:tab?` | Deliveries | placeholder | none | C6.3 | [ ] |
| `/document-requests`, `/document-requests/:id` | Document requests | placeholder | none | C7.3 | [ ] |
| `/reference` | Reference hub | built (hub only) | n/a | C8.4 | [ ] |
| `/reference/:set`, `/:set/:id` | Reference sets | placeholder | partly (lookups) | C8.4 | [ ] |
| `/content-rules` | Content and rules hub | built (hub only) | n/a | C8.1 | [ ] |
| `/content/:type`, `/content/:type/:id` | Content blocks, acknowledgments, consents, email templates | placeholder | none | C8.1 to C8.3 | [ ] |
| `/document-templates` | Document templates | placeholder | none | C8.4 | [ ] |
| `/rules/settings` | Program settings | placeholder | none | C8.4 | [ ] |
| `/rules/:page` | Field policies, identity questions, task templates | placeholder | none | C8.4 | [ ] |
| `/profile-templates`, `/profile-templates/:id/:tab?` | Template list and builder (DHE) | built | exists | C8a | [ ] |
| `/institution/forms` (new, college users and DHE) | Our claim questions: edit, publish, restore, history, no approval, every change logged | not built | none | C8b | [ ] |
| `/institution/additional-steps` (new) | Additional-step requirements per college | not built | none | C8c | [ ] |
| `/profile-sections`, `/profile-questions` | Section library, question bank | built | exists | C8a | [ ] |
| `/reports`, `/reports/:code` | Standard reports | placeholder | none | C10.2 | [ ] |
| `/report-builder`, `/report-builder/:id` | Report builder | placeholder | none | C10.2 | [ ] |
| `/saved-views` | Saved views | placeholder | none | C10.2 | [ ] |
| `/admin/users` | Users | built | exists | C9.1 | [ ] |
| `/admin/roles` | Roles | built | not confirmed | C9.1 | [ ] |
| `/admin/audit` | Audit log | placeholder | none | C9.2 | [ ] |
| `/demo/outbox`, `/demo/reset` | Outbox, reset demo | placeholder | none | C9.2 | [ ] |

### B.1 Console forms to bind (the ones that change data)

All use the reason dialog (console plan section 13, rule 7).

Unlock student, resolve and assign work item, fix an offer-file row, reprocess, publish offer file, withdraw claim for student, approve and reject correction, resend and acknowledge delivery, request, accept and return a document, edit and publish content, acknowledgment, consent and email template versions, save program settings, edit rules and reference sets, create and edit users and roles, reset password, build and save a report, template builder forms (exist), reset demo.

---

## Part C. The mock inventory to remove (portal)

`mymassfuture-studentportal/src/mocks`: `handlers/*` (17 handler files, one per area above), `rules/*` (business rules to port, see `PORT-FROM-MOCK.md`), `fixtures/*` (institutions 626 lines, programs, content, templates, lookups, people, offers, term, photos), `seed.ts`, `db.ts`, `db.types.ts`, `DevPanel.tsx`, `browser.ts`, `config.ts`, `contract.test.ts`, `documents.test.ts`.
Removal is per area in task P12, in the order: public, linking, home, profile, offers and planning, tasks, documents, messages and notifications, activity, claims, family. Console equivalent: `mmf-admin-console/src/mocks` (`db.ts`, `handlers/*`, `fixtures/*`, `grid.ts`, `policy.ts`, `audit.ts`, `DevPanel.tsx`) in task C12.
