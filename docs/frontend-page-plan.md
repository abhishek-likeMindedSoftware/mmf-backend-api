# MyMassFuture: frontend page plan (React only, mock data)

Written for: the frontend team, while the backend is being built by a teammate.
Status: plan agreed 2026-12-14. The backend we started (XAF console and .NET API) is dropped. Everything runs in the browser against a mock data layer.

## Two apps in one React project

| App | Who uses it | Entry |
|---|---|---|
| **Student portal** | students, and guardians (same screens, narrowed to what the student allowed) | `/` and `/portal/*`, `/family/*` |
| **Admin portal** | DHE staff (administrator, operations analyst, read-only) and college staff (institution user) | `/admin/*` |

One sign-in page per app. Students use the MyMassGov demo sign-in. Staff use an admin sign-in with user name and password. The admin menu and every list change by role.

## How the mock works (no API)

- A mock "server" in the browser (`src/mock`) answers the same REST calls the real API will answer (`/api/...`). Pages call `api.get/post/put/del` as they do today. They do not know the data is fake.
- The data lives in one in-memory database saved to `localStorage`. The student portal and the admin portal share it, so what happens in one shows in the other: a student submits a claim, a delivery appears for the college, the college acknowledges it, the student's tracker moves.
- A **Reset demo** button (admin menu) and `?reset=1` restore the seed data.
- When the backend is ready, set `VITE_USE_MOCK=false`. The pages do not change. The route list in `src/mock/routes.ts` is the contract to give the backend teammate.

## Student portal pages (built, moving onto the mock)

Landing, sign-in, find record, verify identity, locked, record linked, welcome (3 steps), Home, My Checklist, My Offers, offer detail, Compare, Explore Colleges, college profile, Cost Planner, Claim My Spot (6 steps), review, confirmation, Documents, Messages, Activity, My Profile, Family Access, Notifications, Help, guardian home, guardian invite accept.

## Admin portal pages (to build)

| # | Page | Route | Who | What it does |
|---|---|---|---|---|
| 1 | Admin sign-in | `/admin/signin` | all staff | user name and password, demo accounts listed |
| 2 | Program overview | `/admin` | all (college: own data) | tiles, claims per day, funnel, claims by segment, needs attention |
| 3 | Work queue | `/admin/queue` | admin, analyst | filter chips by type with counts, overdue marked, assign to me, resolve |
| 4 | Work item | `/admin/queue/:number` | admin, analyst | locked-account help, link attempts, unlock with reason, resolve with note |
| 5 | Students | `/admin/students` | admin, analyst, read-only | search, filters, sort, paging, saved views |
| 6 | Student 360 | `/admin/students/:id` | admin, analyst, read-only | profile, tabs for offers, claims, linking, messages, corrections, timeline; View as student; withdraw (admin only) |
| 7 | Profile corrections | `/admin/corrections` | admin, analyst | approve or reject with a note the student sees |
| 8 | Offer files | `/admin/offer-files`, `/admin/offer-files/:version` | admin, analyst | counts, error and duplicate rows, fix a row, reprocess, preview publish, publish |
| 9 | Offers | `/admin/offers` | admin, analyst, read-only | list and filters |
| 10 | Claims | `/admin/claims` | admin, analyst, read-only, college | list, open a claim, withdraw for student (admin) |
| 11 | Deliveries | `/admin/deliveries`, `/admin/deliveries/:id` | all (college: own) | channel, status, attempts, the exact JSON sent, resend (staff), acknowledge (college) |
| 12 | Document requests | `/admin/documents` | admin, analyst, college (own) | accept or return with a reason |
| 13 | Data exchange | `/admin/data-sources` | admin, analyst | feeds, schedules, last run, field mappings, run now, test connection (simulated) |
| 14 | Content and rules | `/admin/content` | admin edit, analyst read | blocks, acknowledgments, consents, emails, program settings; draft, preview with merge fields, publish, translations |
| 15 | Reports | `/admin/reports`, `/admin/reports/:id` | all (college: own) | six standard reports and the report builder, save, share, CSV |
| 16 | Questionnaire | `/admin/questionnaire` | admin | sections, questions, question types (Axcces column left blank) |
| 17 | Reference data | `/admin/reference` | admin edit, analyst read | institutions, programs, terms, high schools |
| 18 | Roles and permissions | `/admin/roles` | admin | the four roles and what each can do (read-only view of the matrix) |
| 19 | Audit log | `/admin/audit` | admin, read-only | who did what, when, with the reason |

College staff see only: Program overview, Claims, Deliveries, Document requests, Reports, scoped to their college.

## Shared building blocks

- **Data table:** search, column filters, sort, paging, row click, export CSV, empty state.
- **Detail page:** header with status badges, tabs, action bar.
- **Reason dialog:** required text of 10 to 500 characters. Every staff change stores it in the audit log.
- **Toasts and confirm dialog**, **status badges**, **tiles and bars**.
- **Mass.gov look:** official banner, header with seal, footer, blue `#0265A3`, Noto Sans (already in the student portal).
- Accessibility: keyboard operation, visible focus, labels on every control, 44 px targets, high contrast.

## Build order

1. Mock data and server, student portal on the mock (so nothing breaks).
2. Admin shell, sign-in, overview, work queue and work item, students and Student 360.
3. Offer files, deliveries, claims, documents, corrections.
4. Content and rules, reports and builder, data exchange.
5. Questionnaire, reference data, roles, audit log, reset demo.
6. Accessibility and mobile pass, demo script walk-through.
