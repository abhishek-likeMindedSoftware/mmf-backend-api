# MyMassFuture DHE Console plan

**Version 1.0 · December 14, 2026 · For the console front-end developer (and the backend developers who build its API)**

This file covers everything needed to build the **DHE Console** (`web/dhe-console`), and you can start **today, before the API exists**. The console is the app that DHE staff use to run the Direct Admissions program, and that institution users (college staff) use to receive the students who claimed a spot at their college. You build against a mock API (Mock Service Worker) that follows the contract in section 8. When the real endpoints arrive, you change one setting and the same screens talk to the real API.

- The rest of the system (API architecture, auth internals, data, jobs) is in [`MASTER_PLAN.md`](MASTER_PLAN.md).
- The student and guardian app is in [`STUDENT_GUARDIAN_PORTAL_PLAN.md`](STUDENT_GUARDIAN_PORTAL_PLAN.md).
- Section 8 of this file is the **source of truth for every console endpoint** (`/api/console/*` and the console sign-in). Backend developers implement it exactly: same routes, same field names, same error codes. Any change to the contract is made here first, then in the mocks and the API in the same change.
- Section 7.2 (navigation by role) is the **source of truth for who sees what** in the console.

---

## Contents
1. [What the console does](#1-what-the-console-does)
2. [Scope](#2-scope)
3. [Tech stack and setup](#3-tech-stack-and-setup)
4. [Project structure](#4-project-structure)
5. [Design system](#5-design-system)
6. [Accessibility](#6-accessibility)
7. [Sign-in, roles, routing and guards](#7-sign-in-roles-routing-and-guards)
8. [API contract](#8-api-contract)
9. [Mock API](#9-mock-api)
10. [Fixture data](#10-fixture-data)
11. [Pages](#11-pages)
12. [Milestones](#12-milestones)
13. [Definition of done](#13-definition-of-done)
14. [Switching to the live API](#14-switching-to-the-live-api)

---

## 1. What the console does

Massachusetts public colleges pre-admit high school seniors. Students sign in to the portal, link to their school record, review offers and claim one spot. The console is where the program is run:

- **DHE staff** load the yearly **offer file** from the colleges, fix its errors and publish it. They work the **work queue** (locked records, unmatched students, failed deliveries, profile corrections, student questions), look up any student in **Student 360**, and manage **content, settings and reference data**. They also watch the program through the **overview dashboard and reports**.
- **Institution users** (college admissions staff) see **only their own college**: the claims delivered to them (the **enrollment intent records**), which they **acknowledge** and export, plus document requests and reports.

There are four console roles:

| Role | In one line |
|---|---|
| Program Administrator | Can do everything, including publishing content, settings, users, unlinking a student and withdrawing for a student |
| Operations Analyst | Runs day-to-day operations: work queue, students (contact edits with a reason), offer files, data sources, resending deliveries. Cannot publish content, manage users or unlink |
| Read-only | Can read all program data and reports. Can take no actions |
| Institution User | Overview, Deliveries, Document requests and Reports for **their own college only**. Can acknowledge and export |

Writing rules for every screen: plain language, sentence case, no em dashes. Money is whole dollars and always labeled "estimate" or "sample figure". All times are shown in Eastern Time with "ET".

---

## 2. Scope

| In this plan | Not in this plan |
|---|---|
| Every console route, for all four roles | The student portal and Family view (`STUDENT_GUARDIAN_PORTAL_PLAN.md`) |
| Console sign-in, first-sign-in password change, forgot and reset password, demo persona buttons | MyMassGov business tenant sign-in (later; the sign-in page will gain one button) |
| The console API contract and the mock API | Backend implementation (`MASTER_PLAN.md` sections 3 to 10) |
| WCAG 2.1 AA, English only | Translating the console (the portal has 5 languages; the console is English) |
| | Editing DOCX templates in the browser (staff download, edit in Word, upload) |

---

## 3. Tech stack and setup

| Concern | Choice |
|---|---|
| Framework | React 18, Vite, TypeScript (strict) |
| Routing | React Router 6 (data routers) |
| State | Redux Toolkit for session and UI state; **RTK Query** for server data |
| HTTP | axios inside a single `baseQuery` with the token and refresh interceptor (from `@mmf/shared`) |
| Forms | react-hook-form with zod schemas |
| UI | Bootstrap 5.3 and Bootstrap Icons |
| Grids | **TanStack Table v8** (headless), wrapped in our `DataGrid` component, server-side paging, sorting and filtering |
| Charts | **Recharts** |
| JSON and code | A small read-only `JsonViewer` (our own; no editor library) |
| Mocks | MSW 2 (Mock Service Worker), with `@faker-js/faker` for generated rows (fixed seed 2027) |
| Tests | Vitest, React Testing Library, Playwright with axe-core |
| Lint | ESLint, Prettier, `eslint-plugin-jsx-a11y` |

These follow the `axcces-hub` front end (`e:\Official\Axxcess\axcces-hub`) wherever it has a convention. Read it before you invent one. Do not add Syncfusion or DevExpress front-end packages; grids are TanStack Table.

### Getting started
```bash
# from the repo root (npm workspaces: web/shared, web/student-portal, web/dhe-console, web/e2e)
npm install
cp web/dhe-console/.env.example web/dhe-console/.env.local
npm run dev -w dhe-console            # http://localhost:5174, mock mode by default
```

`.env.example`:
```
VITE_API_MODE=mock                      # mock | live
VITE_API_BASE_URL=https://localhost:7101/api
VITE_PORTAL_URL=http://localhost:5173   # where "View as student" opens the portal
VITE_DEMO=true                          # shows persona buttons and the Demo menu
VITE_MOCK_LATENCY_MS=300
```

---

## 4. Project structure

```
web/
  shared/                          @mmf/shared (used by the portal and the console)
    src/theme/                     theme.css (tokens), bootstrap overrides
    src/api/                       axios instance, baseQuery, refresh interceptor, ApiResponse types
    src/api/types.ts               portal contract types (portal plan section 8)
    src/api/console-types.ts       console contract types from section 8.2 of this file
    src/auth/                      token store (memory), session slice, useAuth
    src/components/                PageHeader, SectionCard, StatCard, StatusBadge, MoneyText, DateText,
                                   EditOffcanvas, EmptyState, LoadingPlaceholder, ErrorState
    src/format/                    money, Eastern Time dates, SASID masking
  dhe-console/
    src/main.tsx                   starts MSW when VITE_API_MODE=mock, then renders
    src/app/                       store, router, providers
    src/auth/                      permissions.ts (section 7.3), RequireRole, useCan
    src/layout/                    ConsoleLayout, SideNav, TopBar, EnvironmentBadge, UserMenu, SkipLink
    src/components/
      grid/                        DataGrid, FilterRow, ColumnValuesMenu, GroupByBar, StackedCell,
                                   SavedViewsMenu, ExportMenu, BulkActionBar
      ReasonModal.tsx, ConfirmDialog.tsx, ActionButton.tsx, DetailPage.tsx, DetailTabs.tsx,
      JsonViewer.tsx, Timeline.tsx, ChartCard.tsx, FilterChips.tsx, KeyValueList.tsx,
      StudentPicker.tsx, UserPicker.tsx, FileDropZone.tsx
    src/features/
      auth/                        Login, ChangePassword, ForgotPassword, ResetPassword, PersonaButtons
      overview/                    Overview
      work-queue/                  WorkQueue, WorkItemDetail, related/ (one panel per related type)
      students/                    Students, Student360, tabs/ (one file per tab)
      corrections/                 Corrections
      offer-files/                 OfferFiles, OfferFileDetail, UploadOfferFile, FixRecordOffcanvas, PublishDialog
      offers/                      Offers, OfferDetail
      claims/                      Claims, ClaimDetail
      deliveries/                  Deliveries, DeliveryDetail
      data-sources/                DataSources, DataSourceDetail, MappingsEditor
      document-requests/           DocumentRequests, DocumentRequestDetail, NewDocumentRequest
      content/                     ContentList, ContentEditor, ContentPreview
      document-templates/          DocumentTemplates, UploadTemplate, MergeFieldsPanel
      rules/                       ProgramSettings, FieldPolicies, IdentityQuestions, TaskTemplates
      reference/                   ReferenceList, ReferenceForm, InstitutionDetail
      reports/                     Reports, StandardReport, ReportBuilder
      admin/                       Users, UserForm, AuditLog
      demo/                        Outbox, ResetDemo
      errors/                      Forbidden, NotFound
    src/api/                       RTK Query endpoint slices, one file per feature, using section 8 routes
    src/mocks/
      browser.ts                   setupWorker(...handlers)
      db.ts                        in-memory state seeded from fixtures, saved to sessionStorage
      fixtures/                    staff, named students, generate.ts (faker, seed 2027), offer files,
                                   work items, deliveries, content, templates, reference data
      handlers/                    one file per contract area
      policy.ts                    role and institution checks (section 9.4)
      grid.ts                      shared paging, sort, filter, groupBy, values and export helpers
      DevPanel.tsx                 mock control panel (section 9.5)
    public/mockServiceWorker.js    generated by `npx msw init public`
```

`PageHeader`, `SectionCard`, `StatCard`, `EditOffcanvas` and `ErrorState` live in `@mmf/shared`, so the portal and the console use the same ones.

---

## 5. Design system

The console uses the same theme as the portal (`@mmf/shared/theme`), so the two apps look like one product.

### 5.1 Tokens
| Token | Value |
|---|---|
| primary | #1A4785 |
| secondary | #5B6770 |
| info | #337AB7 |
| success | #2E7D22 |
| warning | #FFC107 (always dark text) |
| danger | #C8100D |
| light | #EDF7FD |
| dark (nav) | #153E5A |
| body text | #1B2733 |
| border | #D9E1E8 |
| radius | 0.5rem |
| accent | #F88F00, only as a 4px left border on the single most important call-to-action card on a page |
| focus | 3px solid #FFC107 outline |

### 5.2 Layout
- **Desktop first.** It is designed for 1280px and must work down to 1024px. Below 1024px the side navigation becomes an offcanvas opened from a menu button. Pages reflow at 400% zoom. A wide grid may scroll sideways **inside its own region** (allowed for data tables), but the page itself never does.
- **Left navigation**: 264px wide in #153E5A, collapsing to a 72px icon rail (the state is remembered per browser). Items are grouped as in section 7.2, and a role only sees the groups and items it can use. Badges show open work items for me (`GET /console/work-items/counts`).
- **Top bar** (64px, white): page title, a global search box (staff only: name, SASID, email or claim number; opens Students with `q`), an **environment badge** ("Development" or "Demo" in warning yellow with dark text; nothing in Production), the institution name for institution users, and the user menu (Change password, Sign out, and in Demo the persona switcher).
- **Content**: `container-fluid`. Every page starts with `PageHeader`, and everything below it sits in `SectionCard`s in a `row g-4` grid. List pages are one full-width `SectionCard` holding the `DataGrid`. Detail pages use `DetailPage`.

### 5.3 Shared components (from `@mmf/shared`)
| Component | Notes |
|---|---|
| `PageHeader` | `title`, `subtitle?`, `breadcrumbs?`, `actions?`. The page's only h1 |
| `SectionCard` | `title`, `description?`, `headerActions?`, `footer?`, `nested?`, `accent?` |
| `StatCard` | `label`, `value`, `supporting?`, `to?` (makes the card a link). Tabular numbers |
| `StatusBadge` | `status`. Color map in 5.5. Always an icon plus text |
| `MoneyText` | `amount`, `label: 'estimate' \| 'sample figure'`. Never decimals |
| `DateText` | `value`, `format?`. Eastern Time: "Mar 14, 2027, 11:22 AM ET"; dates only: "Mar 14, 2027" |
| `EditOffcanvas` | The only add and edit container. 560px wide in the console, sticky header and footer, focus trapped, Escape closes and returns focus |
| `EmptyState`, `LoadingPlaceholder`, `ErrorState` | `ErrorState` maps `errorCode` to the message in section 8.5 |

### 5.4 Console components
| Component | Props | Notes |
|---|---|---|
| `ConsoleLayout` | | Skip link first, landmarks (`header`, `nav`, `main`), role-filtered navigation |
| `DataGrid<T>` | `grid` (resource key), `columns`, `query`, `onQueryChange`, `selectable?`, `bulkActions?`, `systemViews?`, `exportable?`, `rowHref?` | TanStack Table wrapper. Server-side paging (50 rows), sorting (click a header; Shift-click adds a second sort), filtering, quick search (`q`). A **filter row** under the headers (text, select or date range per column). A **column values menu** on each filterable header: a checklist of values with counts from `GET /console/{grid}/values`. **Group by**: drag a column header into the group bar above the grid (or choose "Group by this column" from the header menu, which is the keyboard path); calls with `groupBy`. **Frozen first column**. **Stacked cells** ("A over B"). **Saved views** (7.4). **Export** CSV or Excel of the current query. Selection checkboxes with a bulk action bar. Rows are links when `rowHref` is set. The grid state lives in the URL query string, so a filtered view can be bookmarked and shared |
| `StackedCell` | `top`, `bottom`, `topHref?` | Top line in body text, bottom line smaller in secondary |
| `FilterChips` | `chips: { key, label, count, query }[]`, `active` | Toggle chips above a grid, for example the work queue types |
| `ReasonModal` | `title`, `actionLabel`, `onConfirm(reason)`, `extraFields?` | Asked before **every action that changes student data, settings, reference data, users or deliveries**. A textarea of 10 to 500 characters with a live counter, an error announced with `aria-live`, and the reason sent with the request (the API rejects a missing reason with `REASON_REQUIRED`) |
| `ConfirmDialog` | `title`, `body`, `confirmLabel`, `danger?` | For publish, deactivate and reset. Focus starts on Cancel |
| `ActionButton` | `action: ActionStateDto`, `onClick` | If `allowed` is false it renders disabled, with the `reason` as visible helper text and `aria-describedby` (not a hover-only tooltip) |
| `DetailPage` | `title`, `badges`, `meta`, `actions`, `tabs` | Header with status badges, key facts and actions, then `DetailTabs` in the order section 11 gives. The tab is in the URL (`/students/:id/claims`) |
| `JsonViewer` | `value` | Read-only, collapsible, monospace, with a Copy button. Used for delivery payloads and offer file raw rows |
| `Timeline` | `steps: { label, at, by?, state }[]` | Offer file Received → Validated → Published; claim events |
| `ChartCard` | `title`, `chart`, `table` | A Recharts chart **plus** a "Show as table" toggle, so every chart has an accessible data table |
| `KeyValueList` | `items: { label, value }[]` | A description list (`dl`) for detail fields |
| `StudentPicker`, `UserPicker` | | Async search comboboxes (ARIA combobox pattern) |
| `FileDropZone` | `accept`, `maxMegabytes`, `onFile` | Has a real file input as the keyboard path |

### 5.5 Status badge colors
These are the same map as the portal (`02-data-model.md`), extended with the console statuses:

| Color | Statuses |
|---|---|
| primary | Available, Linked (either), Active |
| success | Claimed, Done, Delivered, Acknowledged, Accepted, Received, Published, Resolved, Validated, Valid, Loaded, Succeeded, Approved |
| secondary | Draft, Not started, Not linked, Superseded, Retired, Withdrawn, Inactive |
| warning (dark text) | Due soon, Waiting, Additional step required, Uploaded, In review, In progress, Partial, Duplicate, Fixed |
| danger | Failed, Overdue, Locked, Expired, Returned, Error, Rejected |
| info | Updated, New, Queued, Sent, Submitted, Validating, Requested |

Priority uses its own badge: High (danger, plus the row is bold), Normal (secondary), Low (light with dark text).

---

## 6. Accessibility

Checklist for every page (WCAG 2.1 AA; the console must meet it too):
- [ ] "Skip to main content" is the first focusable element.
- [ ] Landmarks and exactly one h1 (from `PageHeader`).
- [ ] A visible label on every input, filter and grid search; fieldsets with legends for radio and checkbox groups.
- [ ] An accessible name on every icon button (collapse rail, column menu, row actions, Copy).
- [ ] Visible 3px #FFC107 focus outline.
- [ ] Works with the keyboard only. That covers grid sorting (Enter on a header), the column values menu, group by (through the header menu, not only drag), row selection (Space), tabs (arrow keys), the offcanvas and modals. Escape closes menus, offcanvases and modals, and focus returns to the control that opened them.
- [ ] Grids are real `<table>` elements with `<th scope="col">`, `aria-sort` on sorted headers, and a caption (visually hidden) naming the grid and the row count. Paging changes are announced (`aria-live="polite"`: "Page 2 of 9, 50 rows").
- [ ] Every chart has a "Show as table" alternative and a text summary.
- [ ] Errors are announced (`aria-live="polite"`) and linked to their fields (`aria-describedby`).
- [ ] Contrast at least 4.5 to 1; status is never shown by color alone (badges always have an icon and text).
- [ ] Reflows at 400% zoom and at 1024px; only grid regions may scroll sideways.

---

## 7. Sign-in, roles, routing and guards

### 7.1 Session handling
- `POST /auth/console/login` returns an access token and the user (`ConsoleMeDto`). The token is kept **in memory** (Redux), never in `localStorage`.
- The API sets the refresh token as an HttpOnly cookie (`mmf_rt_console`, 12 hours). On app start, and after any 401, the client calls `POST /auth/refresh` with body `{ "app": "console" }` once. If that fails, the user goes to `/login` with the current path saved.
- If `mustChangePassword` is true, every route except `/change-password` redirects there until the password is changed.
- Sign out calls `POST /auth/logout` with `{ "app": "console" }`.
- A portal account (student or guardian) cannot sign in here; the API answers `AUTH_INVALID_CREDENTIALS`.
- In mock mode the same calls are answered by MSW (section 9).

### 7.2 Navigation by role
This table is the source of truth for console visibility. The API enforces the same rules (policies in 8.3); hiding a menu item is only a convenience.

| Group | Page | Route | Admin | Analyst | Read-only | Institution |
|---|---|---|---|---|---|---|
| Overview | Program overview | `/` | ✔ | ✔ | ✔ | ✔ own college |
| Operations | Work queue | `/work-queue` | ✔ | ✔ | | |
| Operations | Students and Student 360 | `/students` | ✔ | ✔ | ✔ read | |
| Operations | Profile corrections | `/corrections` | ✔ | ✔ | | |
| Offers and claims | Offer files | `/offer-files` | ✔ | ✔ | | |
| Offers and claims | Offers | `/offers` | ✔ | ✔ | ✔ read | |
| Offers and claims | Claims | `/claims` | ✔ | ✔ | ✔ read | |
| Offers and claims | Deliveries | `/deliveries` | ✔ | ✔ | ✔ read | ✔ own college |
| Data | Data sources | `/data-sources` | ✔ | ✔ | | |
| Data | Document requests | `/document-requests` | ✔ | ✔ | | ✔ own college |
| Content and rules | Content blocks, Acknowledgments, Consents, Email templates | `/content/:type` | ✔ edit, publish | ✔ read | ✔ read | |
| Content and rules | Document templates | `/document-templates` | ✔ edit, publish | ✔ read | ✔ read | |
| Content and rules | Program settings, Field policies, Identity questions, Task templates | `/rules/...` | ✔ | | | |
| Reference data | Institutions, Programs, Terms, High schools, Interest areas, Lookups, Channels | `/reference/:set` | ✔ edit | ✔ read | ✔ read | |
| Reports | Standard reports, Report builder | `/reports`, `/report-builder` | ✔ | ✔ | ✔ | ✔ own college |
| Administration | Users | `/admin/users` | ✔ | | | |
| Administration | Audit log | `/admin/audit` | ✔ | | ✔ read | |
| Demo (Demo only) | Outbox | `/demo/outbox` | ✔ | ✔ | | |
| Demo (Demo only) | Reset demo | `/demo/reset` | ✔ | | | |

### 7.3 Permissions in the front end
`src/auth/permissions.ts` holds one map from permission to roles, mirroring 7.2 and the policies in 8.3. Components ask `useCan('students.unlock')`, never compare role names.

```ts
export const permissions = {
  'overview.view':            ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly', 'InstitutionUser'],
  'workQueue.view':           ['ProgramAdministrator', 'OperationsAnalyst'],
  'students.view':            ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly'],
  'students.editContact':     ['ProgramAdministrator', 'OperationsAnalyst'],
  'students.unlock':          ['ProgramAdministrator', 'OperationsAnalyst'],
  'students.link':            ['ProgramAdministrator', 'OperationsAnalyst'],
  'students.unlink':          ['ProgramAdministrator'],
  'students.preview':         ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly'],
  'claims.withdrawOnBehalf':  ['ProgramAdministrator'],
  'offers.withdraw':          ['ProgramAdministrator'],
  'offerFiles.manage':        ['ProgramAdministrator', 'OperationsAnalyst'],
  'deliveries.view':          ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly', 'InstitutionUser'],
  'deliveries.resend':        ['ProgramAdministrator', 'OperationsAnalyst'],
  'deliveries.acknowledge':   ['InstitutionUser'],
  'documentRequests.manage':  ['ProgramAdministrator', 'OperationsAnalyst', 'InstitutionUser'],
  'content.view':             ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly'],
  'content.edit':             ['ProgramAdministrator'],
  'rules.manage':             ['ProgramAdministrator'],
  'reference.view':           ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly'],
  'reference.edit':           ['ProgramAdministrator'],
  'reports.view':             ['ProgramAdministrator', 'OperationsAnalyst', 'ReadOnly', 'InstitutionUser'],
  'users.manage':             ['ProgramAdministrator'],
  'audit.view':               ['ProgramAdministrator', 'ReadOnly'],
  'demo.outbox':              ['ProgramAdministrator', 'OperationsAnalyst'],
  'demo.reset':               ['ProgramAdministrator'],
} as const;
```

On top of the role, detail responses carry `actions: ActionStateDto[]` (section 8.2). This lists only the actions the caller's role could ever take, each with `allowed` and a `reason` for the current state (for example "Only locked records can be unlocked"). Show the buttons from `actions`; use `useCan` for navigation and page guards.

### 7.4 Saved views
- **System views** are fixed filter presets defined in the front end for each grid (listed per page in section 11), for example Students: Not linked, Locked, Linked with no claim, Claimed.
- **My views**: a user can save the current grid query under a name. In the first release these are kept in the browser (`localStorage` key `mmf-console-views:{userId}:{grid}`). They hold only filter settings, never data or tokens. Server-side shared views can come later.

### 7.5 Routes
| Route | Page | Permission |
|---|---|---|
| `/login`, `/forgot-password`, `/reset-password` | Auth pages | Public only |
| `/change-password` | Change password (forced at first sign-in) | Signed in |
| `/` | Program overview | overview.view |
| `/work-queue`, `/work-queue/:id` | Work queue, item detail | workQueue.view |
| `/students`, `/students/:id/:tab?` | Students, Student 360 | students.view |
| `/corrections` | Profile corrections | workQueue.view |
| `/offer-files`, `/offer-files/:id/:tab?` | Offer files | offerFiles.manage |
| `/offers`, `/offers/:id` | Offers | students.view |
| `/claims`, `/claims/:id` | Claims | students.view |
| `/deliveries`, `/deliveries/:id/:tab?` | Deliveries | deliveries.view |
| `/data-sources`, `/data-sources/:id/:tab?` | Data sources | offerFiles.manage |
| `/document-requests`, `/document-requests/:id` | Document requests | documentRequests.manage |
| `/content/:type`, `/content/:type/:id` | Content (`blocks`, `acknowledgments`, `consents`, `email-templates`) | content.view |
| `/document-templates` | Document templates | content.view |
| `/rules/settings`, `/rules/field-policies`, `/rules/identity-questions`, `/rules/task-templates` | Content and rules | rules.manage |
| `/reference/:set`, `/reference/:set/:id` | Reference data | reference.view |
| `/reports`, `/reports/:code` | Standard reports | reports.view |
| `/report-builder`, `/report-builder/:savedReportId` | Report builder | reports.view |
| `/admin/users`, `/admin/users/:id` | Users | users.manage |
| `/admin/audit` | Audit log | audit.view |
| `/demo/outbox`, `/demo/reset` | Demo (only when `demoEnabled`) | demo.outbox, demo.reset |
| `/forbidden`, `*` | Forbidden, Not found | |

A route the role cannot use shows `/forbidden` ("You do not have access to this page.") with a link to the overview. A record that is out of scope comes back from the API as 404 and shows Not found. Never say it exists.

---

## 8. API contract

### 8.1 Conventions
These are the same as the portal contract (portal plan 8.1), plus grid rules.
- Base URL: `VITE_API_BASE_URL`. Routes below are relative to it.
- Auth: `Authorization: Bearer <accessToken>` on every call except those marked public.
- **Envelope** on every response: `{ timestamp, status, statusText, message, data, errorCode }`.
- Status codes: 400 rule or validation (`errorCode` set; validation adds `data.errors: { field: [messages] }`), 401 signed out or expired, 403 wrong role (`FORBIDDEN`), 404 not found **or outside your college** (`NOT_FOUND`), 409 conflict, 429 too many requests.
- Dates: ISO 8601 UTC with `Z`; date-only fields `YYYY-MM-DD`. Show Eastern Time.
- Money: whole dollars as integers.
- Enums: strings, exactly as in 8.2.
- **Reasons**: requests that change student data, settings, reference data, users or deliveries carry `reason` (10 to 500 characters). Missing or too short → 400 `REASON_REQUIRED`.
- **Grid queries** (every list endpoint marked "grid"):

  | Parameter | Format | Example |
  |---|---|---|
  | `page`, `pageSize` | integers; `pageSize` default 50, max 200 | `page=2&pageSize=50` |
  | `sort` | comma list of `field:asc` or `field:desc` | `sort=dueDate:asc,priority:desc` |
  | `q` | quick search text | `q=santos` |
  | `filter` | repeatable `field:op:value`. Ops: `eq`, `ne`, `in` (values joined by `\|`), `contains`, `gte`, `lte`, `isnull`, `notnull` | `filter=status:in:New\|InProgress&filter=dueDate:lte:2027-03-14` |
  | `groupBy` | one field name | `groupBy=type` |

  Field names are the row DTO property names (camelCase). Dotted paths reach nested values (`institution.code`). A stacked column sorts and filters on its top field.
- **Grid result**: `GridResult<T>` = `{ items, page, pageSize, totalCount, groups }`. With `groupBy`, items are sorted by the group field first, and `groups` lists every group value with its total count, so the grid can draw group header rows across pages.
- **Column values**: `GET /console/{grid}/values?field=status&<the current filters>` → `ColumnValueDto[]` (at most 200). This feeds the column values checklist.
- **Export**: `GET /console/{grid}/export?format=csv|xlsx&<the current query>` → a file download (at most 50,000 rows). Every export is audited. Grids with values and export: `work-items`, `students`, `corrections`, `offer-files`, `offers`, `claims`, `deliveries`, `document-requests`, `audit`.
- Backend: name the C# DTO classes the same as the TypeScript types below, so the generated types line up.

### 8.2 Types
```ts
// imported from the portal contract (@mmf/shared/api/types.ts):
// ApiResponse, Paged, IsoDateTime, IsoDate, Money, LinkStatus, Segment, Region, Credential, OfferType,
// AidType, HousingInterest, ClaimStatus, DeliveryStatus, ClaimEventType, ActorType, TaskStage,
// DocumentRequestStatus, DocumentCategory, Language, LookupItem, OfferCostDto, AidItemDto, ClaimEventDto

// ---------- common ----------
export type ConsoleRole = 'ProgramAdministrator' | 'OperationsAnalyst' | 'ReadOnly' | 'InstitutionUser';
export interface GridResult<T> extends Paged<T> { groups: { value: string; label: string; count: number }[] | null; }
export interface ColumnValueDto { value: string; label: string; count: number; }
export interface ReasonRequest { reason: string; }                         // 10 to 500 characters
export interface ActionStateDto { action: string; allowed: boolean; reason: string | null; }
export interface UserRef { userId: string; displayName: string; }
export interface StudentRef { studentId: string; displayName: string; lastName: string; firstName: string; sasidLast4: string; }
export interface InstitutionRef { code: string; shortName: string; slug: string; segment: Segment; }
export interface TermRef { code: string; name: string; }
export interface AuditEntryDto { id: string; occurredAt: IsoDateTime; actorType: ActorType; actorId: string; action: string;
  entityName: string; entityId: string; fieldName: string | null; oldValue: string | null; newValue: string | null;
  reason: string | null; correlationId: string; }
export interface ConsoleDocumentDto { id: string; category: DocumentCategory; fileName: string; contentType: string; sizeBytes: number;
  uploadedAt: IsoDateTime; source: ActorType; isRemoved: boolean; }

// ---------- auth ----------
export interface ConsoleMeDto { userId: string; email: string; displayName: string; roles: ConsoleRole[];
  institution: InstitutionRef | null; mustChangePassword: boolean;
  environment: 'Development' | 'Demo' | 'Test' | 'Production'; demoEnabled: boolean; }
export interface ConsoleLoginResponse { accessToken: string; accessTokenExpiresAt: IsoDateTime; user: ConsoleMeDto; }
export interface ChangePasswordRequest { currentPassword: string; newPassword: string; }
export interface ConsolePersonaDto { key: 'erin' | 'luis' | 'dana' | 'readonly'; displayName: string; description: string; role: ConsoleRole; }

// ---------- lookups ----------
export interface ConsoleLookupsDto {
  currentTerm: TermRef; terms: TermRef[]; institutions: InstitutionRef[];
  assignableUsers: UserRef[];                       // Admins and Analysts, for Assign to
  withdrawReasons: LookupItem[]; relationships: LookupItem[]; languages: LookupItem[];
}

// ---------- overview ----------
export interface OverviewDto {
  term: TermRef; institution: InstitutionRef | null;   // set for institution users
  tiles: { studentsWithOffers: number; linked: number; linkedPercent: number; claimsSubmitted: number;
           delivered: number; acknowledged: number; openWorkItems: number | null };   // openWorkItems null for institution users
  claimsPerDay: { date: IsoDate; count: number }[];                                   // last 30 days
  claimsBySegment: { segment: Segment; count: number }[];                             // one bar for institution users
  funnel: { stage: 'Offers' | 'Linked' | 'ClaimStarted' | 'Submitted'; count: number }[];
  actionsWaiting: { key: string; label: string; count: number; overdue: number; route: string }[];
}

// ---------- work queue ----------
export type WorkItemType = 'UnmatchedStudent' | 'LockedAccount' | 'OfferFileError' | 'DeliveryFailure' | 'ProfileCorrection' | 'StudentQuestion';
export type Priority = 'Low' | 'Normal' | 'High';
export type WorkItemStatus = 'New' | 'InProgress' | 'Resolved';
export interface WorkItemRowDto { id: string; number: string; type: WorkItemType; priority: Priority; status: WorkItemStatus;
  student: StudentRef | null; summary: string; assignedTo: UserRef | null; dueDate: IsoDate; isOverdue: boolean; createdAt: IsoDateTime; }
export interface WorkItemCountsDto { allOpen: number; byType: Record<WorkItemType, number>; assignedToMe: number; overdue: number; }
export type WorkItemRelated =
  | { kind: 'LinkAttempts'; attempts: LinkAttemptDto[] }                 // LockedAccount, UnmatchedStudent
  | { kind: 'OfferFileRecord'; offerFileId: string; fileVersion: number; record: OfferFileRecordDto }
  | { kind: 'Delivery'; delivery: DeliveryRowDto }
  | { kind: 'ProfileChangeRequest'; correction: CorrectionDto }
  | { kind: 'MessageThread'; thread: ConsoleThreadDto };
export interface WorkItemDetailDto extends WorkItemRowDto {
  related: WorkItemRelated | null; studentSummary: StudentSummaryDto | null; history: AuditEntryDto[];
  resolutionNote: string | null; resolvedAt: IsoDateTime | null; resolvedBy: string | null;
  actions: ActionStateDto[];   // Unlock, LinkToStudent, SearchStudents, FixRow, ResendDelivery, ApproveCorrection, RejectCorrection, Reply, Resolve
}
export interface AssignWorkItemsRequest { ids: string[]; assignToUserId: string | null; }   // null = me
export interface ResolveWorkItemRequest { note: string; }                                  // 10 to 1000 characters

// ---------- students ----------
export interface StudentRowDto { id: string; lastName: string; firstName: string; preferredName: string | null; sasidLast4: string;
  highSchool: string; district: string; classYear: number; linkStatus: LinkStatus; offerCount: number;
  claim: { claimNumber: string; status: ClaimStatus } | null; lastActivityAt: IsoDateTime | null; }
export interface StudentSummaryDto { id: string; displayName: string; sasidLast4: string; highSchool: string; classYear: number;
  linkStatus: LinkStatus; isUnder18: boolean; offerCount: number; claim: { claimNumber: string; status: ClaimStatus } | null; }
export interface Student360Dto {
  id: string; firstName: string; middleName: string | null; lastName: string; preferredName: string | null;
  sasidLast4: string; dateOfBirth: IsoDate; age: number; isUnder18: boolean;
  highSchool: string; district: string; classYear: number;
  linkStatus: LinkStatus; linkedAccountEmail: string | null; linkedAt: IsoDateTime | null;
  completenessPercent: number;
  counts: { offers: number; claims: number; openTasks: number; documents: number; openThreads: number; openCorrections: number };
  actions: ActionStateDto[];   // EditContact, Unlock, LinkToStudent, Unlink, WithdrawClaim, ResendConfirmation, ViewAsStudent
}
export interface ConsoleProfileFieldDto { fieldName: string; label: string; value: string | null; displayValue: string | null;
  sourceLabel: string; staffEditable: boolean; }
export interface StudentProfileTabDto { sasid: string;   // full SASID, staff only
  sections: { section: 'Identity' | 'School' | 'Contact' | 'Preferences'; fields: ConsoleProfileFieldDto[] }[]; }
export interface LinkAttemptDto { id: string; occurredAt: IsoDateTime; accountEmail: string; step: 'FindRecord' | 'VerifyIdentity';
  enteredFirstName: string | null; enteredLastName: string | null; enteredDateOfBirth: IsoDate | null;
  candidate: StudentRef | null; questionCodesAsked: string[]; result: 'NoMatch' | 'MultipleMatches' | 'Matched' | 'Passed' | 'Failed' | 'Locked';
  failedSetCount: number; }
export interface StudentLinkingTabDto { linkStatus: LinkStatus; linkedAccountEmail: string | null; failedSetCount: number; attempts: LinkAttemptDto[]; }
export interface ConsoleGuardianAccessDto { id: string; guardianName: string | null; inviteEmail: string; relationship: string;
  status: 'Invited' | 'Active' | 'Revoked' | 'Expired'; canSeeOffers: boolean; canSeeClaimStatus: boolean; canGetReminders: boolean;
  invitedAt: IsoDateTime; acceptedAt: IsoDateTime | null; revokedAt: IsoDateTime | null; }
export interface ConsoleTaskDto { id: string; title: string; stage: TaskStage; dueDate: IsoDate | null; status: 'NotStarted' | 'Done';
  isOverdue: boolean; completionMode: 'System' | 'Student'; completedAt: IsoDateTime | null; }
export interface StudentTasksDocumentsTabDto { tasks: ConsoleTaskDto[]; documents: ConsoleDocumentDto[]; requests: ConsoleDocumentRequestDto[]; }
export interface ConsoleMessageDto { id: string; senderType: ActorType; senderLabel: string; body: string; sentAt: IsoDateTime;
  attachments: ConsoleDocumentDto[]; readByStudentAt: IsoDateTime | null; }
export interface ConsoleThreadDto { id: string; subject: string; withLabel: string; category: 'Question' | 'General' | 'DocumentRequest';
  status: 'Open' | 'Closed'; lastMessageAt: IsoDateTime; messages: ConsoleMessageDto[]; }
export interface UpdateStudentContactRequest { preferredName?: string | null; email?: string; mobilePhone?: string | null;
  smsOptIn?: boolean; preferredLanguage?: Language; reason: string; }
export interface LinkStudentRequest { linkAttemptId: string; reason: string; }
export interface PreviewTokenDto { token: string; expiresAt: IsoDateTime; }   // console opens `${VITE_PORTAL_URL}/preview?token=...`
export interface ReplyRequest { body: string; }                              // 1 to 4000 characters

// ---------- profile corrections ----------
export type ChangeRequestStatus = 'Submitted' | 'InReview' | 'Approved' | 'Rejected';
export interface CorrectionDto { id: string; student: StudentRef; fieldName: string; fieldLabel: string; currentValue: string;
  requestedValue: string; reason: string; supportingDocument: ConsoleDocumentDto | null; status: ChangeRequestStatus;
  submittedAt: IsoDateTime; reviewedBy: string | null; reviewedAt: IsoDateTime | null; resolutionNote: string | null;
  workItemNumber: string | null; actions: ActionStateDto[]; }   // Approve, Reject
export interface ResolveCorrectionRequest { resolutionNote: string; }   // 10 to 500 characters

// ---------- offer files ----------
export type OfferFileStatus = 'Received' | 'Validating' | 'Validated' | 'Published' | 'Superseded' | 'Failed';
export type RecordStatus = 'Valid' | 'Error' | 'Duplicate' | 'Fixed' | 'Loaded';
export interface OfferFileRowDto { id: string; fileName: string; version: number; term: TermRef; status: OfferFileStatus; isCurrent: boolean;
  totalRows: number; validRows: number; errorRows: number; duplicateRows: number;
  uploadedBy: string; receivedAt: IsoDateTime; validatedAt: IsoDateTime | null; publishedAt: IsoDateTime | null; }
export interface OfferFileDetailDto extends OfferFileRowDto {
  timeline: { step: 'Received' | 'Validated' | 'Published'; at: IsoDateTime | null; by: string | null }[];
  offersCreated: number; offersUpdated: number; offersSuperseded: number;
  actions: ActionStateDto[];   // Validate, Reprocess, Publish
}
export interface OfferFileRecordDto { id: string; rowNumber: number; status: RecordStatus; sasid: string | null; studentName: string | null;
  institutionCode: string | null; programCode: string | null; offerType: string | null; errorMessages: string[];
  rawData: Record<string, string>;    // keys are the offer file columns (03-business-rules section 5)
  offerId: string | null; }
export interface FixRecordRequest { rawData: Record<string, string>; }
export interface PublishPreviewDto { toCreate: number; toUpdate: number; toSupersede: number; claimedUnchanged: number;
  errorRowsRemaining: number; supersedesVersion: number | null; }

// ---------- offers ----------
export type ConsoleOfferStatus = 'Available' | 'Claimed' | 'Withdrawn' | 'Expired' | 'Superseded';
export interface ConsoleOfferRowDto { id: string; student: StudentRef; institution: InstitutionRef; programName: string | null; term: TermRef;
  offerType: OfferType; status: ConsoleOfferStatus; estimatedNetCost: Money; fileVersion: number; issuedAt: IsoDateTime; }
export interface ConsoleOfferDetailDto extends ConsoleOfferRowDto { additionalStepNote: string | null; costs: OfferCostDto; aid: AidItemDto[];
  claimNumber: string | null; actions: ActionStateDto[]; }   // Withdraw

// ---------- claims ----------
export interface ConsoleClaimRowDto { id: string; claimNumber: string; student: StudentRef; institution: InstitutionRef; programName: string | null;
  status: ClaimStatus; housingInterest: HousingInterest | null; submittedAt: IsoDateTime | null; deliveryStatus: DeliveryStatus | null; }
export interface ConsoleClaimDetailDto extends ConsoleClaimRowDto {
  term: TermRef; currentStep: number; lastSavedAt: IsoDateTime; withdrawnAt: IsoDateTime | null; withdrawReason: string | null; withdrawnBy: string | null;
  requiresGuardianConsent: boolean; events: ClaimEventDto[];
  acknowledgments: { code: string; version: number; acceptedAt: IsoDateTime }[];
  consents: { code: string; version: number; grantedBy: 'Student' | 'Guardian'; guardianName: string | null; grantedAt: IsoDateTime }[];
  deliveries: DeliveryRowDto[]; latestPayload: unknown | null;
  actions: ActionStateDto[];   // WithdrawOnBehalf, ResendDelivery
}
export interface WithdrawOnBehalfRequest { reasonCode: string; reason: string; }

// ---------- deliveries ----------
export type ChannelType = 'RestApi' | 'Sftp' | 'Crm';
export interface DeliveryRowDto { id: string; claimNumber: string; action: 'claim' | 'withdraw';
  student: { studentId: string; displayName: string };                // institution users get only these student fields
  institution: InstitutionRef; channelType: ChannelType; status: DeliveryStatus;
  attemptCount: number; lastAttemptAt: IsoDateTime | null; lastError: string | null;
  programName: string | null; housingInterest: HousingInterest | null;
  acknowledgedAt: IsoDateTime | null; acknowledgedBy: string | null; createdAt: IsoDateTime; }
export interface DeliveryAttemptDto { attemptNumber: number; attemptedAt: IsoDateTime; succeeded: boolean; httpStatus: number | null;
  error: string | null; durationMs: number; triggeredBy: string; resendReason: string | null; }
export interface DeliveryDetailDto extends DeliveryRowDto { payloadVersion: string; payload: unknown; attempts: DeliveryAttemptDto[];
  history: AuditEntryDto[]; actions: ActionStateDto[]; }   // Resend, Acknowledge
export interface AcknowledgeRequest { ids: string[]; }
export interface AcknowledgeResultDto { acknowledged: number; skipped: { id: string; claimNumber: string; reason: string }[]; }

// ---------- data sources ----------
export type RunStatus = 'Succeeded' | 'Failed' | 'Partial';
export type FieldTransform = 'None' | 'Trim' | 'Upper' | 'ParseDate' | 'LookupCode' | 'Digits';
export interface DataSourceRowDto { id: string; name: string; direction: 'Inbound' | 'Outbound'; sourceType: 'FileUpload' | 'Sftp' | 'Api' | 'IdentityProvider';
  schedule: string | null; isActive: boolean; lastRunAt: IsoDateTime | null; lastRunStatus: RunStatus | null; }
export interface DataSourceRunDto { id: string; startedAt: IsoDateTime; endedAt: IsoDateTime | null; status: RunStatus | 'Running';
  recordsRead: number; recordsLoaded: number; recordsFailed: number; message: string | null; triggeredBy: string | null; }
export interface FieldMappingDto { id: string | null; sourceField: string; targetEntity: string; targetField: string; transform: FieldTransform;
  isRequired: boolean; sortOrder: number; }
export interface DataSourceDetailDto extends DataSourceRowDto { runs: DataSourceRunDto[]; mappings: FieldMappingDto[]; actions: ActionStateDto[]; }  // RunNow, EditMappings
export interface UpdateMappingsRequest { mappings: FieldMappingDto[]; reason: string; }

// ---------- document requests ----------
export interface ConsoleDocumentRequestDto { id: string; student: StudentRef; institution: InstitutionRef | null;   // null = DHE
  title: string; instructions: string | null; dueDate: IsoDate | null; status: DocumentRequestStatus;
  requestedAt: IsoDateTime; reviewedAt: IsoDateTime | null; reviewedBy: string | null; returnReason: string | null;
  uploads: ConsoleDocumentDto[]; actions: ActionStateDto[]; }   // Accept, Return
export interface CreateDocumentRequestRequest { studentId: string; title: string; instructions: string | null; dueDate: IsoDate | null; }
export interface ReturnDocumentRequest { reason: string; }   // 10 to 300 characters

// ---------- content ----------
export type ContentType = 'blocks' | 'acknowledgments' | 'consents' | 'email-templates';
export type PublishStatus = 'Draft' | 'Published' | 'Retired';
export interface ContentRowDto { id: string; key: string; language: Language; version: number; status: PublishStatus; title: string | null;
  publishedAt: IsoDateTime | null; publishedBy: string | null; updatedAt: IsoDateTime; }
export interface ContentDetailDto extends ContentRowDto {
  format: 'markdown' | 'html' | 'text'; body: string; subject: string | null;     // subject: email templates only
  page: string | null; isRequired: boolean | null; appliesTo: 'Student' | 'Guardian' | null; under18Only: boolean | null;
  mergeFields: string[]; otherLanguages: Language[]; actions: ActionStateDto[];   // Edit, NewVersion, Publish, Translate
}
export interface UpdateContentRequest { title?: string | null; subject?: string | null; body: string; page?: string | null;
  isRequired?: boolean; appliesTo?: 'Student' | 'Guardian'; under18Only?: boolean; }
export interface TranslateContentRequest { language: Language; }
export interface ContentPreviewRequest { type: ContentType; body: string; subject?: string | null; language: Language; }
export interface ContentPreviewDto { subject: string | null; html: string; }      // rendered with Maya's data

// ---------- document templates (DevExpress DOCX) ----------
export type DocumentTemplateCode = 'claim_receipt' | 'offer_letter' | 'withdrawal_confirmation';
export interface DocumentTemplateDto { id: string; code: DocumentTemplateCode; language: Language; title: string; fileName: string;
  version: number; status: PublishStatus; uploadedAt: IsoDateTime; uploadedBy: string; publishedAt: IsoDateTime | null;
  publishedBy: string | null; unknownPlaceholders: string[]; actions: ActionStateDto[]; }   // Download, Preview, Publish
export interface MergeFieldsDto { code: DocumentTemplateCode; fields: { placeholder: string; description: string; sample: string }[]; }

// ---------- program settings and rules ----------
export interface ProgramSettingsDto {
  maxActiveClaims: number; allowChangeSelection: boolean; guardianConsentRequiredUnder18: boolean;
  reminderDaysBeforeDeadline: number[]; findRecordMaxAttempts: number; identityQuestionsPerSet: number; identityMaxFailedSets: number;
  inviteExpiryDays: number; deliveryMaxAttempts: number; uploadMaxMegabytes: number; allowedUploadTypes: string[];
  supportPhone: string; supportEmail: string; assumptionFields: string[]; updatedAt: IsoDateTime; updatedBy: string;
}
export type UpdateSettingsRequest = { settings: Omit<ProgramSettingsDto, 'updatedAt' | 'updatedBy'>; reason: string };

// ---------- reference data ----------
export type ReferenceSet = 'institutions' | 'programs' | 'terms' | 'high-schools' | 'interest-areas' | 'lookups' | 'channels'
  | 'field-policies' | 'identity-questions' | 'task-templates';
export interface InstitutionDto { id: string; code: string; name: string; shortName: string; slug: string; segment: Segment; region: Region; city: string;
  latitude: number; longitude: number; housingAvailable: boolean; isParticipating: boolean; isActive: boolean;
  websiteUrl: string | null; admissionsEmail: string | null; admissionsPhone: string | null; overview: string | null;
  highlights: string | null; undergraduateEnrollment: number | null; }
export interface ProgramRefDto { id: string; institutionCode: string; code: string; name: string; credential: Credential; interestAreaCode: string;
  directAdmissionEligible: boolean; isActive: boolean; }
export interface TermDetailDto { id: string; code: string; name: string; startDate: IsoDate; claimWindowOpensAt: IsoDateTime; claimDeadlineAt: IsoDateTime;
  changeSelectionDeadlineAt: IsoDateTime | null; isCurrent: boolean; }
export interface HighSchoolDto { id: string; deseOrgCode: string; name: string; district: string; city: string; isActive: boolean; }
export interface InterestAreaDto { id: string; code: string; name: string; sortOrder: number; }
export interface LookupValueDto { id: string; category: 'Relationship' | 'Language' | 'Priority' | 'WithdrawReason' | 'CorrectionReason';
  code: string; label: string; sortOrder: number; isActive: boolean; }
export interface ChannelDto { id: string; institutionCode: string; channelType: ChannelType; endpointUrl: string | null;
  secretName: string | null;   // a key vault name only, never a secret
  payloadVersion: string; isActive: boolean; }
export interface FieldPolicyDto { id: string; entityName: string; fieldName: string; section: string; displayLabel: string; sourceLabel: string;
  studentEditable: boolean; requiresDheReview: boolean; helpText: string | null; sortOrder: number; }
export interface IdentityQuestionDto { id: string; code: string; prompt: string; sourceField: string; isSchoolHistory: boolean;
  distractorRule: string; choiceCount: number; isActive: boolean; }
export interface TaskTemplateDto { id: string; code: string; title: string; description: string | null; stage: TaskStage;
  appliesWhen: string; dueRule: string; dueDays: number | null; completionMode: 'System' | 'Student'; systemEventCode: string | null;
  sortOrder: number; isActive: boolean; }
export interface SaveReferenceRequest<T> { item: Omit<T, 'id'>; reason: string; }

// ---------- reports ----------
export type ReportCode = 'participation' | 'offers-by-institution' | 'claims-activity' | 'institution-activity' | 'offer-file-status' | 'exceptions-aging';
export interface ReportFilterDef { key: string; label: string; type: 'dateRange' | 'select' | 'multiSelect'; options: LookupItem[] | null; }
export interface ReportColumn { key: string; label: string; type: 'text' | 'number' | 'money' | 'percent' | 'date'; }
export interface ChartSpec { type: 'line' | 'bar' | 'stackedBar' | 'funnel'; xKey: string; series: { key: string; label: string }[]; }
export interface ReportResultDto { code: ReportCode | null; name: string; generatedAt: IsoDateTime; filters: ReportFilterDef[];
  appliedFilters: Record<string, string>; chart: ChartSpec | null; columns: ReportColumn[];
  rows: Record<string, string | number | null>[]; totals: Record<string, number> | null; }
export interface ReportListDto { standard: { code: ReportCode; name: string; description: string }[]; saved: SavedReportDto[]; }
export type ReportDataset = 'Students' | 'Offers' | 'Claims' | 'Deliveries' | 'WorkItems';
export interface DatasetDto { dataset: ReportDataset; fields: { key: string; label: string; type: 'text' | 'number' | 'money' | 'date' | 'enum';
  groupable: boolean; aggregatable: boolean }[]; }
export interface ReportBuilderQuery { dataset: ReportDataset; rows: string[]; columns: string[];
  values: { field: string; aggregate: 'count' | 'sum' | 'avg' | 'min' | 'max' }[];
  filters: { field: string; op: 'eq' | 'in' | 'gte' | 'lte' | 'between'; value: string | string[] }[];
  chartType: 'bar' | 'line' | 'stackedBar' | 'none'; }
export interface ReportBuilderResultDto extends ReportResultDto { rowCount: number; truncated: boolean; }   // max 5,000 result rows
export interface SavedReportDto { id: string; name: string; dataset: ReportDataset; definition: ReportBuilderQuery; owner: UserRef;
  sharedWithRoles: ConsoleRole[]; canEdit: boolean; updatedAt: IsoDateTime; }
export interface SaveReportRequest { name: string; definition: ReportBuilderQuery; sharedWithRoles: ConsoleRole[]; }

// ---------- users ----------
export interface ConsoleUserDto { id: string; email: string; displayName: string; roles: ConsoleRole[]; institution: InstitutionRef | null;
  isActive: boolean; mustChangePassword: boolean; lastLoginAt: IsoDateTime | null; lockedOutUntil: IsoDateTime | null; createdAt: IsoDateTime; }
export interface CreateUserRequest { email: string; displayName: string; roles: ConsoleRole[]; institutionCode: string | null; reason: string; }
export interface UpdateUserRequest { displayName: string; roles: ConsoleRole[]; institutionCode: string | null; isActive: boolean; reason: string; }
export interface TemporaryPasswordDto { user: ConsoleUserDto; temporaryPassword: string; }   // shown once

// ---------- demo ----------
export interface OutboxItemDto { id: string; channel: 'Email' | 'Sms'; to: string; subject: string | null; bodyPreview: string;
  html: string | null; templateCode: string | null; student: StudentRef | null; sentAt: IsoDateTime; }
export interface ResetDemoRequest { mayaState: 'fresh' | 'claimed'; }
```

### 8.3 Endpoints

Policies are from `MASTER_PLAN.md` section 5.3. "Inst" means the institution filter applies: an institution user sees only their college, and anything else returns 404. "grid" means the list takes the grid query and returns `GridResult<T>`, and that the resource also has `/values` and `/export` with the same policy.

**Auth** (console side; public unless noted)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| POST | `/auth/console/login` | `{ email, password }` | `ConsoleLoginResponse` (+ `mmf_rt_console` cookie) | AUTH_INVALID_CREDENTIALS, AUTH_LOCKED_OUT |
| POST | `/auth/refresh` | `{ app: 'console' }` (cookie) | `ConsoleLoginResponse` | 401 |
| POST | `/auth/logout` | `{ app: 'console' }` | `{}` | |
| GET | `/auth/console/me` | signed in (console) | `ConsoleMeDto` | 401 |
| POST | `/auth/change-password` | `ChangePasswordRequest` | `ConsoleMeDto` | AUTH_INVALID_CREDENTIALS, AUTH_WEAK_PASSWORD, AUTH_PASSWORD_REUSED |
| POST | `/auth/forgot-password` | `{ email }` | `{}` (always 200) | |
| POST | `/auth/reset-password` | `{ token, newPassword }` | `{}` | AUTH_TOKEN_INVALID, AUTH_WEAK_PASSWORD |
| GET | `/auth/demo/personas?app=console` | demo only | `ConsolePersonaDto[]` | 404 outside demo |
| POST | `/auth/demo/{key}` | demo only; keys `erin`, `luis`, `dana`, `readonly` | `ConsoleLoginResponse` | 404 outside demo |

**Lookups and overview**
| Method | Route | Policy | Returns |
|---|---|---|---|
| GET | `/console/lookups` | ConsoleUser | `ConsoleLookupsDto` (institution users get only their college in `institutions` and an empty `assignableUsers`) |
| GET | `/console/overview?term=` | ConsoleUser (Inst) | `OverviewDto` |

**Work queue**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/work-items` | StaffOperator, grid | | `GridResult<WorkItemRowDto>` | |
| GET | `/console/work-items/counts` | StaffOperator | | `WorkItemCountsDto` | |
| GET | `/console/work-items/{id}` | StaffOperator | | `WorkItemDetailDto` | NOT_FOUND |
| POST | `/console/work-items/assign` | StaffOperator | `AssignWorkItemsRequest` | `WorkItemRowDto[]` | WORK_ITEM_RESOLVED, USER_NOT_ASSIGNABLE |
| POST | `/console/work-items/{id}/resolve` | StaffOperator | `ResolveWorkItemRequest` | `WorkItemDetailDto` | WORK_ITEM_RESOLVED, NOTE_REQUIRED |

**Students and Student 360**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/students` | Staff, grid (`q` searches name, SASID, email, claim number) | | `GridResult<StudentRowDto>` | |
| GET | `/console/students/{id}` | Staff | | `Student360Dto` | NOT_FOUND |
| GET | `/console/students/{id}/profile` | Staff | | `StudentProfileTabDto` | |
| GET | `/console/students/{id}/offers` | Staff | | `ConsoleOfferRowDto[]` | |
| GET | `/console/students/{id}/claims` | Staff | | `ConsoleClaimRowDto[]` | |
| GET | `/console/students/{id}/linking` | Staff | | `StudentLinkingTabDto` | |
| GET | `/console/students/{id}/guardians` | Staff | | `ConsoleGuardianAccessDto[]` | |
| GET | `/console/students/{id}/tasks-documents` | Staff | | `StudentTasksDocumentsTabDto` | |
| GET | `/console/students/{id}/messages` | Staff | | `ConsoleThreadDto[]` | |
| GET | `/console/students/{id}/corrections` | Staff | | `CorrectionDto[]` | |
| GET | `/console/students/{id}/history?page=` | Staff | | `Paged<AuditEntryDto>` (audit entries and claim events, newest first) | |
| PUT | `/console/students/{id}/contact` | StaffOperator | `UpdateStudentContactRequest` | `StudentProfileTabDto` | REASON_REQUIRED, VALIDATION_FAILED |
| POST | `/console/students/{id}/unlock` | StaffOperator | `ReasonRequest` | `Student360Dto` | STUDENT_NOT_LOCKED, REASON_REQUIRED |
| POST | `/console/students/{id}/link` | StaffOperator | `LinkStudentRequest` | `Student360Dto` | STUDENT_ALREADY_LINKED, LINK_ATTEMPT_INVALID, ACCOUNT_ALREADY_LINKED, REASON_REQUIRED |
| POST | `/console/students/{id}/unlink` | ProgramAdministrator | `ReasonRequest` | `Student360Dto` | STUDENT_NOT_LINKED, REASON_REQUIRED |
| POST | `/console/students/{id}/resend-confirmation` | StaffOperator | `ReasonRequest` | `{ sentAt }` | NO_SUBMITTED_CLAIM, REASON_REQUIRED |
| POST | `/console/students/{id}/preview-token` | Staff | | `PreviewTokenDto` (audited) | STUDENT_NOT_LINKED |
| POST | `/console/threads/{id}/messages` | StaffOperator | `ReplyRequest` | `ConsoleThreadDto` | THREAD_CLOSED |
| GET | `/console/documents/{id}/file` | DeliveryReader (Inst) | | file (audited) | NOT_FOUND |

**Profile corrections**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/corrections` | StaffOperator, grid | | `GridResult<CorrectionDto>` | |
| POST | `/console/corrections/{id}/approve` | StaffOperator | `ResolveCorrectionRequest` | `CorrectionDto` | CORRECTION_ALREADY_RESOLVED, NOTE_REQUIRED |
| POST | `/console/corrections/{id}/reject` | StaffOperator | `ResolveCorrectionRequest` | `CorrectionDto` | CORRECTION_ALREADY_RESOLVED, NOTE_REQUIRED |

**Offer files**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/offer-files` | StaffOperator, grid | | `GridResult<OfferFileRowDto>` | |
| POST | `/console/offer-files` | StaffOperator | multipart: `file` (.csv, max 20 MB), `termCode` | `OfferFileRowDto` (Received) | OFFER_FILE_NOT_CSV, OFFER_FILE_TOO_LARGE, OFFER_FILE_HEADER_MISMATCH |
| GET | `/console/offer-files/{id}` | StaffOperator | | `OfferFileDetailDto` | NOT_FOUND |
| GET | `/console/offer-files/{id}/records?status=` | StaffOperator, grid | | `GridResult<OfferFileRecordDto>` (`status=Error` for the Errors tab) | |
| GET | `/console/offer-files/{id}/offers` | StaffOperator, grid | | `GridResult<ConsoleOfferRowDto>` | |
| GET | `/console/offer-files/{id}/history` | StaffOperator | | `AuditEntryDto[]` | |
| PUT | `/console/offer-file-records/{id}` | StaffOperator | `FixRecordRequest` | `OfferFileRecordDto` (revalidated: Fixed or still Error) | OFFER_FILE_RECORD_NOT_FIXABLE, OFFER_FILE_PUBLISHED |
| POST | `/console/offer-files/{id}/validate` | StaffOperator | | `OfferFileDetailDto` | OFFER_FILE_PUBLISHED |
| POST | `/console/offer-files/{id}/reprocess` | StaffOperator | | `OfferFileDetailDto` (failed rows revalidated) | OFFER_FILE_PUBLISHED |
| GET | `/console/offer-files/{id}/publish-preview` | StaffOperator | | `PublishPreviewDto` | OFFER_FILE_NOT_VALIDATED |
| POST | `/console/offer-files/{id}/publish` | StaffOperator | | `OfferFileDetailDto` (Published) | OFFER_FILE_NOT_VALIDATED, OFFER_FILE_PUBLISHED |

**Offers and claims**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/offers` | Staff, grid | | `GridResult<ConsoleOfferRowDto>` | |
| GET | `/console/offers/{id}` | Staff | | `ConsoleOfferDetailDto` | NOT_FOUND |
| POST | `/console/offers/{id}/withdraw` | ProgramAdministrator | `ReasonRequest` | `ConsoleOfferDetailDto` | OFFER_CLAIMED, OFFER_NOT_WITHDRAWABLE, REASON_REQUIRED |
| GET | `/console/claims` | Staff, grid | | `GridResult<ConsoleClaimRowDto>` | |
| GET | `/console/claims/{id}` | Staff | | `ConsoleClaimDetailDto` | NOT_FOUND |
| POST | `/console/claims/{id}/withdraw` | ProgramAdministrator | `WithdrawOnBehalfRequest` | `ConsoleClaimDetailDto` | CLAIM_NOT_WITHDRAWABLE, CLAIM_CHANGE_DEADLINE_PASSED, REASON_REQUIRED |

**Deliveries**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/deliveries` | DeliveryReader (Inst), grid | | `GridResult<DeliveryRowDto>` | |
| GET | `/console/deliveries/{id}` | DeliveryReader (Inst) | | `DeliveryDetailDto` | NOT_FOUND |
| POST | `/console/deliveries/{id}/resend` | StaffOperator | `ReasonRequest` | `DeliveryDetailDto` | DELIVERY_NOT_RESENDABLE, REASON_REQUIRED |
| POST | `/console/deliveries/acknowledge` | InstitutionUser (Inst) | `AcknowledgeRequest` | `AcknowledgeResultDto` | (per row in `skipped`: DELIVERY_NOT_DELIVERED, already acknowledged) |
| GET | `/console/deliveries/export?format=csv\|xlsx` | DeliveryReader (Inst) | | file | |

**Data sources**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/data-sources` | StaffOperator | | `DataSourceRowDto[]` | |
| GET | `/console/data-sources/{id}` | StaffOperator | | `DataSourceDetailDto` | NOT_FOUND |
| POST | `/console/data-sources/{id}/run` | StaffOperator | | `DataSourceRunDto` (Running) | DATA_SOURCE_RUNNING, DATA_SOURCE_INACTIVE, DATA_SOURCE_UPLOAD_ONLY |
| PUT | `/console/data-sources/{id}/mappings` | ProgramAdministrator | `UpdateMappingsRequest` | `DataSourceDetailDto` | VALIDATION_FAILED, REASON_REQUIRED |

**Document requests**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/document-requests` | DeliveryReader (Inst), grid | | `GridResult<ConsoleDocumentRequestDto>` | |
| GET | `/console/document-requests/{id}` | DeliveryReader (Inst) | | `ConsoleDocumentRequestDto` | NOT_FOUND |
| POST | `/console/document-requests` | StaffOperator or InstitutionUser (Inst) | `CreateDocumentRequestRequest` | `ConsoleDocumentRequestDto` | NOT_FOUND (an institution user may only ask students who claimed their college) |
| POST | `/console/document-requests/{id}/accept` | StaffOperator or InstitutionUser (Inst) | | `ConsoleDocumentRequestDto` | DOC_REQUEST_NOT_UPLOADED |
| POST | `/console/document-requests/{id}/return` | StaffOperator or InstitutionUser (Inst) | `ReturnDocumentRequest` | `ConsoleDocumentRequestDto` | DOC_REQUEST_NOT_UPLOADED, REASON_REQUIRED |

Read-only users can open document requests through Student 360 (Tasks and documents tab) but have no menu item.

**Content and document templates**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/content/{type}` | Staff, grid | | `GridResult<ContentRowDto>` | |
| GET | `/console/content/{type}/{id}` | Staff | | `ContentDetailDto` | NOT_FOUND |
| PUT | `/console/content/{type}/{id}` | ProgramAdministrator | `UpdateContentRequest` | `ContentDetailDto` | CONTENT_NOT_DRAFT, CONTENT_MERGE_FIELD_UNKNOWN |
| POST | `/console/content/{type}/{id}/new-version` | ProgramAdministrator | | `ContentDetailDto` (new Draft) | CONTENT_DRAFT_EXISTS |
| POST | `/console/content/{type}/{id}/publish` | ProgramAdministrator | | `ContentDetailDto` (Published; the previous version is Retired) | CONTENT_NOT_DRAFT, CONTENT_MERGE_FIELD_UNKNOWN |
| POST | `/console/content/{type}/{id}/translate` | ProgramAdministrator | `TranslateContentRequest` | `ContentDetailDto` (Draft in the new language) | CONTENT_TRANSLATION_EXISTS |
| POST | `/console/content/preview` | Staff | `ContentPreviewRequest` | `ContentPreviewDto` | CONTENT_MERGE_FIELD_UNKNOWN |
| GET | `/console/document-templates` | Staff | | `DocumentTemplateDto[]` | |
| POST | `/console/document-templates` | ProgramAdministrator | multipart: `file` (.docx, max 10 MB), `code`, `language`, `title` | `DocumentTemplateDto` (Draft) | TEMPLATE_NOT_DOCX, TEMPLATE_TOO_LARGE |
| GET | `/console/document-templates/{id}/file` | Staff | | the DOCX | |
| GET | `/console/document-templates/{id}/preview` | Staff | | a PDF generated with Maya's data | TEMPLATE_RENDER_FAILED |
| POST | `/console/document-templates/{id}/publish` | ProgramAdministrator | | `DocumentTemplateDto` (Published) | TEMPLATE_NOT_DRAFT, TEMPLATE_UNKNOWN_PLACEHOLDER |
| GET | `/console/document-templates/merge-fields` | Staff | | `MergeFieldsDto[]` | |

**Settings and reference data**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/settings` | ProgramAdministrator | | `ProgramSettingsDto` | |
| PUT | `/console/settings` | ProgramAdministrator | `UpdateSettingsRequest` | `ProgramSettingsDto` | VALIDATION_FAILED, REASON_REQUIRED |
| GET | `/console/reference/{set}` | Staff (field-policies, identity-questions, task-templates: ProgramAdministrator), grid | | `GridResult<T>` | |
| GET | `/console/reference/{set}/{id}` | same as above | | `T` | NOT_FOUND |
| POST | `/console/reference/{set}` | ProgramAdministrator | `SaveReferenceRequest<T>` | `T` | VALIDATION_FAILED, REFERENCE_DUPLICATE_CODE, REASON_REQUIRED |
| PUT | `/console/reference/{set}/{id}` | ProgramAdministrator | `SaveReferenceRequest<T>` | `T` | VALIDATION_FAILED, REFERENCE_IN_USE, REASON_REQUIRED |

`T` per set: institutions `InstitutionDto`, programs `ProgramRefDto`, terms `TermDetailDto`, high-schools `HighSchoolDto`, interest-areas `InterestAreaDto`, lookups `LookupValueDto`, channels `ChannelDto`, field-policies `FieldPolicyDto`, identity-questions `IdentityQuestionDto`, task-templates `TaskTemplateDto`. There is no delete; set `isActive` false instead (`REFERENCE_IN_USE` when deactivating something still used, for example the current term).

**Reports**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/reports` | ConsoleUser | | `ReportListDto` (saved reports the caller owns or that are shared with their role) | |
| GET | `/console/reports/{code}?format=json\|csv\|xlsx&from=&to=&institution=&segment=&status=` | ConsoleUser (Inst) | | `ReportResultDto` or a file | NOT_FOUND |
| GET | `/console/report-builder/datasets` | ConsoleUser | | `DatasetDto[]` | |
| POST | `/console/report-builder/query?format=json\|csv\|xlsx` | ConsoleUser (Inst) | `ReportBuilderQuery` | `ReportBuilderResultDto` or a file | REPORT_FIELD_UNKNOWN, REPORT_TOO_MANY_GROUPS |
| GET | `/console/saved-reports/{id}` | ConsoleUser | | `SavedReportDto` | NOT_FOUND |
| POST | `/console/saved-reports` | ConsoleUser | `SaveReportRequest` | `SavedReportDto` | VALIDATION_FAILED |
| PUT | `/console/saved-reports/{id}` | ConsoleUser (owner) | `SaveReportRequest` | `SavedReportDto` | FORBIDDEN |
| DELETE | `/console/saved-reports/{id}` | ConsoleUser (owner) | | `{}` | FORBIDDEN |

**Administration**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/console/users` | ProgramAdministrator, grid | | `GridResult<ConsoleUserDto>` | |
| GET | `/console/users/{id}` | ProgramAdministrator | | `ConsoleUserDto` | NOT_FOUND |
| POST | `/console/users` | ProgramAdministrator | `CreateUserRequest` | `TemporaryPasswordDto` | USER_EMAIL_TAKEN, USER_INSTITUTION_REQUIRED, USER_ROLE_CONFLICT, REASON_REQUIRED |
| PUT | `/console/users/{id}` | ProgramAdministrator | `UpdateUserRequest` | `ConsoleUserDto` | USER_INSTITUTION_REQUIRED, USER_ROLE_CONFLICT, USER_CANNOT_CHANGE_SELF, USER_LAST_ADMIN, REASON_REQUIRED |
| POST | `/console/users/{id}/reset-password` | ProgramAdministrator | `ReasonRequest` | `TemporaryPasswordDto` | REASON_REQUIRED |
| GET | `/console/audit?user=&action=&entityName=&entityId=&from=&to=` | ProgramAdministrator, ReadOnly, grid | | `GridResult<AuditEntryDto>` | |

User rules: an Institution User has exactly the InstitutionUser role and an institution; staff roles never have an institution (`USER_ROLE_CONFLICT`, `USER_INSTITUTION_REQUIRED`). You cannot remove your own Admin role or deactivate yourself (`USER_CANNOT_CHANGE_SELF`), and the last active Program Administrator cannot be removed (`USER_LAST_ADMIN`).

**Demo only** (404 outside Development and Demo)
| Method | Route | Policy | Body | Returns |
|---|---|---|---|---|
| GET | `/console/outbox?channel=&q=` | StaffOperator, grid | | `GridResult<OutboxItemDto>` |
| GET | `/console/outbox/{id}` | StaffOperator | | `OutboxItemDto` |
| POST | `/console/demo/reset` | ProgramAdministrator | `ResetDemoRequest` | `{ resetAt }` |

### 8.4 Sample responses

`GET /console/work-items/{id}` for WQ-1042 (Luis):
```json
{
  "status": 200, "statusText": "OK", "message": "OK", "timestamp": "2027-03-10T14:00:00Z", "errorCode": null,
  "data": {
    "id": "8f1c...", "number": "WQ-1042", "type": "LockedAccount", "priority": "High", "status": "New",
    "student": { "studentId": "3b7e...", "displayName": "Lin", "lastName": "Chen", "firstName": "Lin", "sasidLast4": "7890" },
    "summary": "Record locked after 3 failed identity question sets",
    "assignedTo": { "userId": "a12...", "displayName": "Luis Ortega" },
    "dueDate": "2027-03-11", "isOverdue": false, "createdAt": "2027-03-10T13:12:00Z",
    "related": { "kind": "LinkAttempts", "attempts": [
      { "id": "la1", "occurredAt": "2027-03-10T13:02:00Z", "accountEmail": "lin.chen@example.org", "step": "FindRecord",
        "enteredFirstName": "Lin", "enteredLastName": "Chen", "enteredDateOfBirth": "2009-02-20",
        "candidate": { "studentId": "3b7e...", "displayName": "Lin", "lastName": "Chen", "firstName": "Lin", "sasidLast4": "7890" },
        "questionCodesAsked": [], "result": "Matched", "failedSetCount": 0 },
      { "id": "la4", "occurredAt": "2027-03-10T13:11:00Z", "accountEmail": "lin.chen@example.org", "step": "VerifyIdentity",
        "enteredFirstName": null, "enteredLastName": null, "enteredDateOfBirth": null,
        "candidate": { "studentId": "3b7e...", "displayName": "Lin", "lastName": "Chen", "firstName": "Lin", "sasidLast4": "7890" },
        "questionCodesAsked": ["HIGH_SCHOOL", "STREET", "PHONE_LAST4"], "result": "Locked", "failedSetCount": 3 }
    ] },
    "studentSummary": { "id": "3b7e...", "displayName": "Lin", "sasidLast4": "7890", "highSchool": "North Quincy High School",
                        "classYear": 2027, "linkStatus": "Locked", "isUnder18": true, "offerCount": 2, "claim": null },
    "history": [],
    "resolutionNote": null, "resolvedAt": null, "resolvedBy": null,
    "actions": [
      { "action": "Unlock", "allowed": true, "reason": null },
      { "action": "LinkToStudent", "allowed": true, "reason": null },
      { "action": "Resolve", "allowed": true, "reason": null }
    ]
  }
}
```

`GET /console/deliveries?filter=status:in:Delivered|Failed&sort=createdAt:desc` (Dana, Salem State only):
```json
{
  "status": 200, "statusText": "OK", "message": "OK", "timestamp": "2027-03-14T15:30:00Z", "errorCode": null,
  "data": {
    "page": 1, "pageSize": 50, "totalCount": 32, "groups": null,
    "items": [
      { "id": "d-123", "claimNumber": "DA-2027-000123", "action": "claim",
        "student": { "studentId": "9a0f...", "displayName": "Maya Santos" },
        "institution": { "code": "SSU", "shortName": "Salem State", "slug": "salem-state", "segment": "StateUniversity" },
        "channelType": "RestApi", "status": "Delivered", "attemptCount": 1, "lastAttemptAt": "2027-03-14T15:23:01Z",
        "lastError": null, "programName": "Biology (BS)", "housingInterest": "OnCampus",
        "acknowledgedAt": null, "acknowledgedBy": null, "createdAt": "2027-03-14T15:22:08Z" }
    ]
  }
}
```

`POST /console/deliveries/{id}/resend` with no reason:
```json
{ "status": 400, "statusText": "BadRequest", "timestamp": "2027-03-14T15:31:00Z",
  "message": "Enter a reason of 10 to 500 characters.", "errorCode": "REASON_REQUIRED", "data": null }
```

`GET /console/deliveries/{id}` by Dana for a UMass Lowell delivery:
```json
{ "status": 404, "statusText": "NotFound", "timestamp": "2027-03-14T15:32:00Z",
  "message": "We could not find that record.", "errorCode": "NOT_FOUND", "data": null }
```

### 8.5 Error codes and what the console says

| Code | Message |
|---|---|
| AUTH_INVALID_CREDENTIALS | The email or password is not right. |
| AUTH_LOCKED_OUT | Too many tries. Wait 15 minutes, then try again. |
| AUTH_WEAK_PASSWORD | Use at least 10 characters with a letter and a number. |
| AUTH_PASSWORD_REUSED | Choose a password you have not used here before. |
| AUTH_TOKEN_INVALID | This link has expired or was already used. |
| REASON_REQUIRED | Enter a reason of 10 to 500 characters. |
| NOTE_REQUIRED | Enter a note of at least 10 characters. |
| VALIDATION_FAILED | Check the highlighted fields. |
| WORK_ITEM_RESOLVED | This item is already resolved. |
| USER_NOT_ASSIGNABLE | Items can only be assigned to Program Administrators and Operations Analysts. |
| STUDENT_NOT_LOCKED | Only locked records can be unlocked. |
| STUDENT_ALREADY_LINKED | This record is already linked to an account. |
| STUDENT_NOT_LINKED | This record is not linked to an account. |
| ACCOUNT_ALREADY_LINKED | That account is already linked to another record. |
| LINK_ATTEMPT_INVALID | Choose a sign-in attempt for this student. |
| NO_SUBMITTED_CLAIM | This student has no submitted claim to confirm. |
| THREAD_CLOSED | This conversation is closed. |
| CORRECTION_ALREADY_RESOLVED | This request was already approved or rejected. |
| OFFER_FILE_NOT_CSV | Upload a CSV file. |
| OFFER_FILE_TOO_LARGE | The file is larger than 20 MB. |
| OFFER_FILE_HEADER_MISMATCH | The column headings do not match the offer file layout. |
| OFFER_FILE_NOT_VALIDATED | Validate the file before you publish it. |
| OFFER_FILE_PUBLISHED | This file is already published and cannot change. |
| OFFER_FILE_RECORD_NOT_FIXABLE | Only rows with errors can be fixed. |
| OFFER_CLAIMED | This offer is claimed. Withdraw the claim first. |
| OFFER_NOT_WITHDRAWABLE | This offer cannot be withdrawn. |
| CLAIM_NOT_WITHDRAWABLE | This claim cannot be withdrawn. |
| CLAIM_CHANGE_DEADLINE_PASSED | The deadline to change a selection has passed. |
| DELIVERY_NOT_RESENDABLE | Only failed or delivered records can be sent again. |
| DELIVERY_NOT_DELIVERED | Only delivered records can be acknowledged. |
| DATA_SOURCE_RUNNING | This data source is already running. |
| DATA_SOURCE_INACTIVE | This data source is turned off. |
| DATA_SOURCE_UPLOAD_ONLY | This source loads by file upload. Use Offer files. |
| DOC_REQUEST_NOT_UPLOADED | The student has not uploaded a document for this request yet. |
| CONTENT_NOT_DRAFT | Only a draft can be changed. Create a new version first. |
| CONTENT_DRAFT_EXISTS | A draft of this item already exists. |
| CONTENT_TRANSLATION_EXISTS | This item already exists in that language. |
| CONTENT_MERGE_FIELD_UNKNOWN | The text uses a merge field that does not exist. |
| TEMPLATE_NOT_DOCX | Upload a Word file (.docx). |
| TEMPLATE_TOO_LARGE | The file is larger than 10 MB. |
| TEMPLATE_NOT_DRAFT | Only a draft can be published. |
| TEMPLATE_UNKNOWN_PLACEHOLDER | The template has placeholders that do not exist. Fix them in Word and upload again. |
| TEMPLATE_RENDER_FAILED | We could not create the PDF preview. |
| REFERENCE_DUPLICATE_CODE | That code is already used. |
| REFERENCE_IN_USE | This item is in use and cannot be turned off. |
| REPORT_FIELD_UNKNOWN | One of the chosen fields does not exist in this dataset. |
| REPORT_TOO_MANY_GROUPS | Too many groups. Add a filter or choose fewer fields. |
| USER_EMAIL_TAKEN | There is already a user with this email. |
| USER_INSTITUTION_REQUIRED | Institution users need a college; staff users cannot have one. |
| USER_ROLE_CONFLICT | The Institution User role cannot be combined with staff roles. |
| USER_CANNOT_CHANGE_SELF | You cannot remove your own administrator role or deactivate yourself. |
| USER_LAST_ADMIN | There must be at least one active Program Administrator. |
| PREVIEW_READ_ONLY | This is a read-only preview. |
| FORBIDDEN | You do not have access to this page. |
| NOT_FOUND | We could not find that record. |

---

## 9. Mock API

### 9.1 How it works
This works the same way as the portal mocks (portal plan 9.1).
- `VITE_API_MODE=mock` makes `main.tsx` start MSW **before** rendering, with `onUnhandledRequest: 'error'`.
- `VITE_API_MODE=live` never loads MSW (dynamic import, so mocks are not in the production bundle).
- Handlers return the exact envelope and the types from `@mmf/shared/api/console-types.ts`, after a `VITE_MOCK_LATENCY_MS` delay.

```ts
// src/mocks/handlers/deliveries.ts (pattern)
export const deliveryHandlers = [
  http.get(`${API}/console/deliveries`, async ({ request }) => {
    await delay(LATENCY);
    const me = requirePolicy(request, 'DeliveryReader');            // 401 or 403 envelope when not allowed
    const rows = scopeToInstitution(me, db.deliveries);              // Dana sees Salem State only
    return ok(applyGridQuery(rows.map(toDeliveryRow(me)), new URL(request.url)));   // paging, sort, filter, groupBy
  }),
  http.post(`${API}/console/deliveries/:id/resend`, async ({ request, params }) => {
    await delay(LATENCY);
    const me = requirePolicy(request, 'StaffOperator');
    const { reason } = await request.json();
    if (!validReason(reason)) return fail(400, 'REASON_REQUIRED', 'Enter a reason of 10 to 500 characters.');
    const d = db.deliveries.find(x => x.id === params.id);
    if (!d) return fail(404, 'NOT_FOUND', 'We could not find that record.');
    return ok(toDeliveryDetail(db.resend(d, me, reason), me));
  }),
];
```

### 9.2 Mock database
- `src/mocks/db.ts` holds typed state: users, students, link attempts, offers, claims, deliveries and attempts, work items, corrections, offer files and records, data sources and runs, document requests, content, document templates, settings, reference data, saved reports, audit entries and the outbox.
- It is seeded from `src/mocks/fixtures`, with `fixtures/generate.ts` creating the 400 students and their records with `@faker-js/faker` (`faker.seed(2027)`), so every developer sees the same rows.
- State is saved to `sessionStorage` (`mmf-console-mock-db`), so a refresh or a persona switch keeps the story going. The 400-student database is about 2 MB; if `sessionStorage` is full, keep the generated rows in memory and save only the changes.
- Every mock action that changes data also adds an audit entry, so the History tabs and the Audit log fill up as you click.
- Mock tokens are `mock.<userId>`. The mock refresh reads the current session from `sessionStorage`.
- The portal and console mocks run on different ports, so **they do not share data**. Dana acknowledging a delivery in the console mock does not move Maya's tracker in the portal mock; the portal's dev panel has its own "College acknowledges" button. In live mode both apps share the real API.

### 9.3 Mock sign-in
- Persona buttons call `POST /auth/demo/{key}`. Keys: `erin`, `luis`, `dana`, `readonly`.
- Email and password sign-in accepts the persona emails with the password `Demo!2027` (mock only). The mock user `new.analyst@example.org` with the same password has `mustChangePassword: true`, for testing the forced change.
- **View as student**: the mock returns the token `mock.preview.<personaKey>` for Maya, Jordan and Lin, and the console opens `${VITE_PORTAL_URL}/preview?token=...`. The portal mock accepts it as a read-only session for that persona. For generated students the console shows the message "In mock mode, preview works for Maya, Jordan and Lin."

### 9.4 Rules the mocks simulate
Keep these small; the real rules live in the API.

| Area | Mock behavior |
|---|---|
| Roles | `policy.ts` holds the policy map from `MASTER_PLAN.md` 5.3. A call outside the caller's policy returns 403 `FORBIDDEN`, so you can see what happens when a button is wrongly shown |
| Institution scope | For Dana, every list, detail, export, report and overview is filtered to SSU. A detail for another college returns 404 `NOT_FOUND` |
| Reasons and notes | Reasons must be 10 to 500 characters and notes at least 10, or the mock returns `REASON_REQUIRED` or `NOTE_REQUIRED` |
| Grids | `grid.ts` applies `page`, `pageSize`, `sort`, `q`, `filter` and `groupBy` to arrays, and serves `/values` (distinct values with counts) and `/export` (a CSV built in the browser; xlsx returns the same CSV with a `.xlsx` name in mock mode) |
| Work queue | Assign sets `assignedTo` and status InProgress. Resolve sets Resolved. Counts update |
| Unlock and link | Unlock: Locked → NotLinked, failed count reset, outbox gets "Your record is unlocked". Link: NotLinked → LinkedByDhe with the attempt's account. Unlink: → NotLinked |
| Corrections | Approve writes the new value into the student's profile; Reject leaves it. Both add an outbox notice |
| Offer files | v2 has the 9 error rows from 10.4. Fix with valid values → Fixed; still invalid → Error with new messages (the mock checks: SASID in the student list, institution code in the 28 colleges and participating, tuition a whole number, a note when AdditionalStepRequired). Reprocess revalidates Error rows. Publish preview counts; Publish → Published, v1 → Superseded |
| Deliveries | Resend adds a successful attempt and sets Delivered. Acknowledge (Dana) sets Acknowledged, skips rows that are not Delivered with a reason. The 2 failed SSU rows show 5 attempts with errors |
| Content | New version copies to a Draft; Publish retires the previous Published version of the same key and language; Preview replaces merge fields with Maya's values and renders Markdown |
| Document templates | Upload stores only the name and makes a Draft (any `.docx`); Preview returns the sample PDF in `fixtures/sample-claim-receipt.pdf`; a file named with `bad` in it returns `unknownPlaceholders: ["[Student Nickname]"]` |
| Reports | Standard reports and the report builder aggregate the mock database (count and sum over the chosen fields) |
| Users | Create returns `temporaryPassword: "Temp!" + 6 random digits`; role and institution rules from 8.3 |
| Demo reset | Reloads the fixtures |

### 9.5 Mock control panel
A small floating panel (only in mock mode) with:
- Reset mock data.
- Toggle: claim window closed (affects Claims and Offers actions).
- Button: a delivery fails now (adds a failed SSU delivery and a DeliveryFailure work item).
- Button: a new student question arrives (adds a StudentQuestion work item).
- Toggle: slow network (2 seconds), and "next request fails with 500", to test loading and error states.

### 9.6 Keeping mocks honest
- Handlers import the types from `@mmf/shared/api/console-types.ts`, so TypeScript fails if a mock drifts from the contract.
- When the backend publishes Swagger, run `npm run gen:api` and make `console-types.ts` re-export the generated types. Each compile error is a real contract difference to agree with the backend.
- Playwright runs the console part of the demo script in both modes.

---

## 10. Fixture data

All data is synthetic. The backend seed (`docs/mymassfuture/06-seed-data.md`) uses the same values. Dates in fixtures are relative to "now" (for example `daysAgo(3)`), so overdue and due-soon states stay true whenever you run the mocks.

### 10.1 Console personas
| Key | Name | Email | Role | Notes |
|---|---|---|---|---|
| `erin` | Erin Walsh | erin.walsh@example.org | ProgramAdministrator | Owns 2 saved reports ("Claims by segment, weekly", shared with all staff roles; "My UMass view", private) |
| `luis` | Luis Ortega | luis.ortega@example.org | OperationsAnalyst | Assigned 6 open work items, including WQ-1042 |
| `dana` | Dana Kim | dana.kim@example.org | InstitutionUser, Salem State (SSU) | Sees 38 Salem State deliveries |
| `readonly` | Read-only demo | readonly.demo@example.org | ReadOnly | |
| | New Analyst | new.analyst@example.org | OperationsAnalyst | `mustChangePassword: true` (mock only) |

Plus 6 more generated staff users (2 Admins, 3 Analysts, 1 Read-only) and one institution user per participating college (`admissions.<slug>@example.org`).

### 10.2 Named students (console view)
| Student | SASID | DOB | High school | Link status | Offers | Claim |
|---|---|---|---|---|---|---|
| Maya Santos | 1012345678 | 2009-06-02 | Lawrence High School (DEMO0001) | LinkedByVerification (maya.santos@example.org) | 5 (portal plan 10.3) | DA-2027-000123, Salem State, Biology (BS), On campus, **Delivered**, Ana's consent given, delivery `d-123` attempt 1 succeeded |
| Jordan Pierre | 1023456789 | 2008-11-14 | Brockton High School (DEMO0002) | NotLinked | 3 | none |
| Lin Chen | 1034567890 | 2009-02-20 | North Quincy High School (DEMO0003) | **Locked** (1 find, 3 verify attempts by lin.chen@example.org) | 2 | none |

Maya's guardian tab: Ana Santos (Mother), Active, all three permissions on. Maya's Documents: 5 offer letters and the claim receipt (From DHE).

### 10.3 Generated volume (from `generate.ts`)
These match the backend seed targets:
- 400 students across the 8 demo high schools: 310 linked, 70 not linked, 6 locked (including Lin), 14 unmatched sign-in attempts.
- About 1,100 offers (8% Additional step required), each with costs and aid built the same way as Maya's.
- 180 claims: 12 Draft, 20 Submitted, 120 Delivered, 25 Acknowledged, 3 Withdrawn. 38 of the non-draft claims are at Salem State: 30 Delivered, 6 Acknowledged, 2 with Failed deliveries.
- Deliveries: one per submitted claim. **4 Failed**: 2 at Salem State (RestApi), 1 at a college on Sftp (Westfield State), 1 at a college on Crm (Bunker Hill). Channels: Westfield State Sftp, Bunker Hill Crm, every other college RestApi.
- Overview figures this gives (program): students with offers 400, linked 310 (78%), claims submitted 165, delivered 145, acknowledged 25, open work items 24.

### 10.4 Offer files
| Version | File name | Status | Rows | Valid | Errors | Duplicates | Uploaded |
|---|---|---|---|---|---|---|---|
| 1 | `offer_file_FA2027_v1.csv` | Published, current | 1,104 | 1,102 | 2 | 0 | Erin Walsh, 12 days ago |
| 2 | `offer_file_FA2027_v2.csv` | Validated, not published | 1,120 | 1,108 | 9 | 3 | Luis Ortega, 1 day ago |

v1's 2 remaining error rows produced work item WQ-1039 (OfferFileError). v2 errors (the demo fixes row 214):

| Row | SASID | Institution | Program | Error |
|---|---|---|---|---|
| 37 | 1099000101 | SSU | | Student not found in DESE enrollment |
| 214 | 1099000214 | UML | | Student not found in DESE enrollment |
| 388 | 1099000388 | BSU | | Student not found in DESE enrollment |
| 502 | 1099000502 | MCC | | Student not found in DESE enrollment |
| 611 | 1045112233 | XYZ | | Unknown or non-participating institution |
| 640 | 1045667788 | ABC | | Unknown or non-participating institution |
| 777 | 1051234567 | WSU | | Tuition is missing |
| 903 | 1053456789 | FSU | | Tuition is missing |
| 1015 | 1057654321 | UMA | | Additional step required needs a note |

To fix row 214 in the demo, change the SASID to an existing generated student who has no UML offer (the fixture marks one: `1060000214`).

### 10.5 Work queue (24 open, numbers WQ-1037 to WQ-1060)
| Type | Open | Priority | Notes |
|---|---|---|---|
| LockedAccount | 6 | High | WQ-1042 Lin Chen, assigned to Luis, due tomorrow |
| UnmatchedStudent | 5 | Normal (1 High: account tried a record already linked to someone else) | |
| DeliveryFailure | 4 | High | One per failed delivery |
| ProfileCorrection | 5 | Normal | Each with a `CorrectionDto` (last name spelling, middle name, date of birth, graduation year, high school) |
| StudentQuestion | 3 | Normal | Each with a message thread |
| OfferFileError | 1 | Normal | WQ-1039, from v1 |

5 are overdue (2 LockedAccount, 1 UnmatchedStudent, 2 ProfileCorrection). Luis has 6 assigned (WQ-1042 and 5 others), Erin has 3, and 15 are unassigned. There are also 40 Resolved items from the past three weeks, for the aging report.

### 10.6 Data sources
| Name | Direction | Type | Schedule | Last run |
|---|---|---|---|---|
| DESE student file | Inbound | Sftp | Nightly 02:00 ET | Succeeded, 400 read, 400 loaded |
| DHE offer file | Inbound | FileUpload | Manual | Partial (v2 validation: 1,120 read, 1,108 loaded, 12 failed) |
| Institution delivery | Outbound | Api | Every minute | Succeeded |

Each has 14 days of runs. The DESE source's field mappings are 18 rows (SASID → Student.Sasid with Digits, DOB → Student.DateOfBirth with ParseDate, and so on). The offer file's mappings are the v1 columns in `03-business-rules.md` section 5.

### 10.7 Content, templates, settings, reference data
- Content and acknowledgments, consents, email templates: as in portal plan 10.6 and `06-seed-data.md`, all Published v1 (ENROLL_INTENT v3, SHARE_WITH_INSTITUTION v2), English, plus Spanish for `landing_faq` and `help_faq`. `claim_next_steps` has a Retired v1 and a Published v2, to show the history.
- Document templates: `claim_receipt`, `offer_letter`, `withdrawal_confirmation`, each Published v1 in English and Spanish. Merge fields as in `MASTER_PLAN.md` section 10.1, with Maya's values as samples.
- Program settings: the defaults in `02-data-model.md` (ProgramSetting), every field in `assumptionFields`, support phone (617) 555-0100 and email directadmissions@example.org.
- Reference data: the 28 colleges from `seed/institutions.csv`, programs as in portal plan 10.5 (6 to 12 per college), the term from portal plan 10.1, the 8 high schools from `seed/high_schools.csv`, interest areas and lookups from portal plan 10.6, the 6 identity questions and 10 task templates from `06-seed-data.md`, and field policies for every Student field.

---

## 11. Pages

Each page lists its route, roles, endpoints, what it shows, its rules and how to check it. Every page handles **loading** (`LoadingPlaceholder` or grid skeleton rows), **empty** (`EmptyState`) and **error** (`ErrorState` with retry). Every grid has the `DataGrid` features (5.4) unless noted.

### Sign-in
**`/login`**: email, password, Show password, Forgot password? A neutral title, "DHE Console", with no state seal or official logos. In demo mode, persona buttons (Erin, Luis, Dana, Read-only) from `GET /auth/demo/personas?app=console`. After sign-in: `/change-password` if `mustChangePassword`, otherwise the saved path or `/`. *Check*: a student email gets "The email or password is not right."

**`/change-password`**: current password, new password, confirm, with the rule shown. Required at first sign-in; also in the user menu. **`/forgot-password`**, **`/reset-password?token=`**: single-purpose forms.

### Overview
**`/` Program overview** (all roles): `GET /console/overview`.
- `StatCard`s (each links to the filtered list): Students with offers, Linked (with % of students with offers), Claims submitted, Delivered, Acknowledged, Open work items (staff only).
- `ChartCard`s: claims per day (line, last 30 days), claims by segment (bar), linking funnel (Offers → Linked → Claim started → Submitted).
- **Actions waiting on you** (the accent card): rows from `actionsWaiting` with counts and overdue counts, each linking to its `route`. Staff get one row per work item type. Dana gets "Delivered, not yet acknowledged" (→ `/deliveries?filter=status:eq:Delivered`) and "Documents to review" (→ `/document-requests?filter=status:eq:Uploaded`).
- A term selector when there is more than one term.
- *Check*: Erin sees 400 / 310 (78%) / 165 / 145 / 25 / 24. Dana sees Salem State figures only and the title "Salem State overview".

### Operations
**`/work-queue` Work queue** (Admin, Analyst): `GET /console/work-items`, `/counts`, `POST /assign`.
- `FilterChips` with counts: All open, Unmatched student, Locked account, Offer file error, Delivery failure, Profile correction, Student question, Assigned to me, Overdue.
- Columns: **Item** (Number over Type, frozen), Priority, Student (name over SASID last 4), Summary, Assigned to, **Due** (red with an icon and "Overdue" when overdue), Status. High priority rows are bold.
- System views: Open (default), My items, Overdue, Resolved this week.
- Bulk: Assign to me, Assign to (UserPicker).
- *Check*: 24 open; "Assigned to me" for Luis shows 6.

**`/work-queue/:id` Work item**: `GET /console/work-items/{id}`, plus the type's action endpoints.
- `DetailPage` header: number, type, priority and status badges, due date, assigned to, with Assign to me and **Resolve** (note of at least 10 characters).
- Body: the item fields, then the **related record inline**, by `related.kind`:
  - `LinkAttempts`: a table of attempts (time, account, step, entered values, result, failed sets). Actions: **Unlock** (ReasonModal), **Link to this student** (pick the attempt, ReasonModal). Unmatched items also have **Search students**, which opens a StudentPicker prefilled with the entered name and date of birth.
  - `OfferFileRecord`: the row's raw values and errors, with **Fix** (opens the same FixRecordOffcanvas as Offer files).
  - `Delivery`: status, attempts, last error, with **Resend** (ReasonModal).
  - `ProfileChangeRequest`: current and requested values, reason, document, with **Approve** and **Reject** (note).
  - `MessageThread`: the conversation and a **Reply** box.
- An embedded student summary card (link to Student 360) and the history.
- After Unlock, Link, Approve, Reject or Resend succeeds, offer "Resolve this item too" with the reason prefilled as the note.
- *Check*: Luis opens WQ-1042, unlocks Lin with a reason, and resolves; the outbox shows the unlock notice; WQ-1042 leaves the open list.

**`/students` Students** (Admin, Analyst, Read-only): `GET /console/students`.
- A large search box (name, SASID, email or claim number) bound to `q`. The top bar search lands here.
- Columns: **Student** (Last, First over Preferred name, frozen), SASID (last 4), **School** (High school over District), Class year, Link status, Offers, **Claim** (Status over Claim number), Last activity.
- System views: All, Not linked, Locked, Linked with no claim, Claimed.
- *Check*: searching "1012345678" or "DA-2027-000123" finds Maya.

**`/students/:id/:tab?` Student 360**: `GET /console/students/{id}` and the tab endpoint.
- Header: name, preferred name, SASID last 4, high school, class year, link status badge, under 18 badge, completeness bar. Actions from `actions`, each through `ReasonModal`: **Edit contact** (EditOffcanvas with the contact fields and a reason field), **Unlock**, **Link to this student**, **Unlink** (Admin), **Withdraw claim** (Admin; withdraw reason select plus reason text), **Resend confirmation email**, **View as student** (no reason; calls `/preview-token` and opens `${VITE_PORTAL_URL}/preview?token=` in a new tab, with a notice that the view is read-only, lasts 5 minutes and is audited).
- Tabs in this order:
  1. **Profile**: sections Identity, School, Contact, Preferences; source label beside each value; full SASID here.
  2. **Offers**: grid of the student's offers, with links to Offer detail.
  3. **Claims**: claims with status, link to Claim detail.
  4. **Linking**: link status, linked account, failed sets, the attempts table.
  5. **Guardians**: guardian access rows with permissions and status.
  6. **Tasks and documents**: checklist with status and due dates; documents (download); document requests.
  7. **Messages**: threads with messages; Reply for Admin and Analyst.
  8. **Corrections**: the student's correction requests.
  9. **History**: audit entries and claim events, newest first, with actor, action, field, old and new values (masked), and reason.
- Read-only users see every tab and no actions except View as student.
- *Check*: Maya's 360 shows 5 offers, claim DA-2027-000123 Delivered, Ana Active. View as student opens the portal read-only.

**`/corrections` Profile corrections** (Admin, Analyst): `GET /console/corrections`, approve, reject.
- Columns: **Student** (name over SASID last 4, frozen), Field, Current value, Requested value, Reason (shortened, full text on the row's detail), Document, Status, Submitted.
- System views: Open (default), Approved, Rejected.
- Row action opens an EditOffcanvas showing the full request with **Approve** and **Reject**, each needing a resolution note.

### Offers and claims
**`/offer-files` Offer files** (Admin, Analyst): `GET /console/offer-files`, `POST` (upload).
- Columns: **File** (Version over File name, frozen), Term, **Rows** (Valid over Total), **Errors and duplicates** (red when any), **Uploaded** (By over On), Status (current file marked).
- **Upload offer file**: EditOffcanvas with term and a FileDropZone (.csv); after upload, go to the new file's detail and offer **Validate**.

**`/offer-files/:id/:tab?` Offer file detail**: `GET /console/offer-files/{id}`, records, offers, history, fix, validate, reprocess, publish-preview, publish.
- Header actions: **Validate**, **Reprocess failed rows**, **Publish**. Publish opens a `ConfirmDialog` with the preview counts: "Create 12 offers, update 932, supersede 6. 165 claimed offers will not change. 8 rows still have errors and will not load."
- Tabs in this order:
  1. **Overview**: `Timeline` Received → Validated → Published with who and when, plus counts.
  2. **Rows**: grid of every row (Row, SASID, Student, Institution, Program, Offer type, Status).
  3. **Errors**: grid filtered to Error and Duplicate (Row, SASID, Institution code, Program code, Status, Reasons). **Fix** opens `FixRecordOffcanvas`: every raw column as a labeled input, the current errors at the top, Save revalidates and shows Fixed or the new errors.
  4. **Offers created**: offers linked to this file.
  5. **History**.
- *Check*: Luis opens v2, fixes row 214 (it becomes Fixed and the error count drops to 8), then Reprocess.

**`/offers` Offers** (Admin, Analyst, Read-only): `GET /console/offers`.
- Columns: **Student** (name over SASID last 4, frozen), **Institution** (Short name over Segment), Program, Term, Type, Status, Estimated net cost (`MoneyText`, "sample figure"), File version, Issued.
- System views: Available, Claimed, Additional step required, Superseded.
- **`/offers/:id`**: read-only detail with the cost table line by line, aid items, the additional step note, the file version link, the claim link. **Withdraw offer** (Admin, ReasonModal).

**`/claims` Claims** (Admin, Analyst, Read-only): `GET /console/claims`.
- Columns: **Claim** (Claim number over Student, frozen), Institution, Program, Status, Housing, Submitted, Delivery status.
- System views: Submitted, Delivered, Acknowledged, Withdrawn, Drafts.
- **`/claims/:id`**: fields; `Timeline` of claim events; acknowledgments and consents with versions and who gave them; deliveries table; the latest payload in `JsonViewer`. Actions: **Withdraw on behalf** (Admin; reason code and reason), **Resend delivery** (Admin, Analyst; reason).

**`/deliveries` Deliveries** (all four roles; institution users see their college only): `GET /console/deliveries`, `POST /acknowledge`, `GET /export`.
- Columns: **Claim** (Claim number over Student, frozen), **Institution** (Name over Channel), **Attempts** (Count over Last attempt), Last error (shortened), Acknowledged (date and by), Status.
- Institution users: the Institution column is hidden (it is always theirs); add Program and Housing columns instead; no Resend.
- System views: Needs acknowledgment (Delivered), Failed, Acknowledged, All.
- Bulk: **Acknowledge** (institution users; the result says how many were acknowledged and lists skipped rows with reasons). **Export** CSV or Excel.
- *Check*: Dana sees 38 rows, all Salem State; she acknowledges DA-2027-000123 and it shows Acknowledged with her name.

**`/deliveries/:id/:tab?` Delivery detail**: tabs in this order: **Overview** (status, claim, institution, channel, attempts summary, acknowledged), **Payload** (`JsonViewer` of the enrollment intent record), **Attempts** (number, time, outcome, HTTP status, error, duration, triggered by, resend reason), **History**. Actions: **Resend** (Admin, Analyst; ReasonModal), **Acknowledge** (institution user).

### Data
**`/data-sources` Data sources** (Admin, Analyst): a simple table (3 rows, no paging): Name, Direction, Type, Schedule, Last run, Last status. **`/data-sources/:id/:tab?`**: tabs **Runs** (grid of runs with counts and message) and **Field mappings** (an editable table for Admins: source field, target entity, target field, transform, required, order; Save asks for a reason). Action: **Run now** (disabled with a reason for upload-only sources).

**`/document-requests` Document requests** (Admin, Analyst, Institution user own college): `GET /console/document-requests`.
- Columns: **Student** (name over SASID last 4, frozen; institution users see the name only), Requested by (DHE or college), Title, Due, Status, Uploads.
- System views: Waiting for student (Requested), To review (Uploaded), Returned, Accepted.
- **New request**: EditOffcanvas with StudentPicker (institution users can only find students with a claim at their college), title, instructions, due date.
- **`/document-requests/:id`**: request details, uploaded files (download through `/console/documents/{id}/file`), **Accept**, **Return** (reason).

### Content and rules
**`/content/:type`** (Admin edits; Analyst and Read-only read): `GET /console/content/{type}`. Tabs across the top for the four types: Content blocks, Acknowledgments, Consents, Email templates. Columns: Key or Code, Language, Version, Status, Title, Published (on, by). System views: Published, Drafts, All versions.

**`/content/:type/:id` Content editor**:
- Left: the form. Content blocks: title, page, Markdown body. Acknowledgments: text, required. Consents: text, applies to, under 18 only. Email templates: subject and HTML body. A list of allowed merge fields that inserts the field at the cursor.
- Right: a live **Preview** (`POST /console/content/preview`, debounced 600 ms) rendered with Maya's data in a sandboxed iframe.
- Actions: **Save draft**, **New version** (from Published), **Publish** (ConfirmDialog: "Publishing replaces version 2. Students see it at once."), **Add translation** (language picker). Read-only for Analyst and Read-only.
- A note under acknowledgments and consents: "Claims record the version each student accepted. Publishing a new version does not change past claims."
- *Check*: Erin edits `claim_next_steps`, previews, publishes; v3 is Published and v2 Retired.

**`/document-templates` Document templates** (Admin edits; Analyst and Read-only read): `GET /console/document-templates`, upload, file, preview, publish, merge-fields.
- Grid: Code, Language, Version, Status, Published, with row actions **Download DOCX**, **Preview PDF** (opens the PDF in a new tab), **Publish** (Admin; blocked with the list when `unknownPlaceholders` is not empty).
- **Upload new version** (Admin): EditOffcanvas with code, language, title and a `.docx` FileDropZone. Creates a Draft.
- A side panel lists the allowed `[placeholders]` per template code with descriptions and Maya's sample values, and a Copy button for each.
- Help text: "Download the template, edit it in Word, keep the [square bracket] placeholders, then upload it as a new version."

**`/rules/settings` Program settings** (Admin): one form in sections (Claims, Linking and identity, Guardians, Delivery, Uploads, Support). Fields that are still working assumptions show an "Assumption" badge (from `assumptionFields`). Save opens ReasonModal. Shows "Last changed by ... on ...".

**`/rules/field-policies`, `/rules/identity-questions`, `/rules/task-templates`** (Admin): `GET` and `POST`/`PUT /console/reference/{set}`. Grids with an EditOffcanvas form per row; Save asks for a reason. Identity questions show a warning when fewer than 3 active questions would remain, or none with `isSchoolHistory`.

### Reference data
**`/reference/:set`** (Admin edits; Analyst and Read-only read): a left list of the seven sets (Institutions, Programs, Terms, High schools, Interest areas, Lookups, Channels) and a grid of the chosen set. Add and Edit open an EditOffcanvas (Admin); Save asks for a reason. No delete; an Active switch instead.
- **`/reference/institutions/:id`**: tabs **Profile**, **Programs**, **Channels**, **Map preview** (a static Leaflet map with the point; the coordinates are also shown as text).
- Channels show `secretName` with the help text "The name of the secret in the key vault. Never paste a password or key here."

### Reports
**`/reports` Standard reports** (all roles; institution users see their college only): `GET /console/reports`. Cards for the six standard reports and a list of saved reports (mine and shared with my role).

| Code | Report | Chart | Filters |
|---|---|---|---|
| `participation` | Student participation and portal activity | Funnel (with offers → linked → onboarding done → claim started → submitted) and sign-ins per week | Date range, high school, segment |
| `offers-by-institution` | Direct Admissions offers by institution and segment | Stacked bar by segment | Term, segment, offer type |
| `claims-activity` | Enrollment intent activity (claims) by status and date | Line per status | Date range, institution, status |
| `institution-activity` | Direct Admissions activity by participating institution (offers versus claims) | Grouped bar | Term, segment |
| `offer-file-status` | Offer file processing status and errors | Bar of error types per version | Term, file version |
| `exceptions-aging` | Exceptions: work queue aging by type | Stacked bar (0 to 1, 2 to 3, 4 to 7, 8 or more days) | Type, priority, status |

**`/reports/:code`**: filters in a row, then a `ChartCard`, then the table with totals. Export CSV or Excel uses `format=`. Institution users get no institution filter (it is fixed to their college), and the title says so.

**`/report-builder` and `/report-builder/:savedReportId`**: `GET /console/report-builder/datasets`, `POST /console/report-builder/query`, saved reports.
- Step 1: choose a dataset. Step 2: choose fields for **Rows**, **Columns** and **Values** (with count, sum, average, minimum, maximum), and **Filters**. Fields are chosen with lists and Add and Remove buttons; drag and drop is optional on top of that (the keyboard path is required). Step 3: Run. Results show as a table (pivot) and a chart (bar, line, stacked bar or none).
- **Save** (name, share with roles), **Save as**, **Delete** (owner only), **Export**.
- Results over 5,000 rows show the first 5,000 and a "Narrow your filters" note.
- *Check*: Erin builds "Claims by segment by status" (dataset Claims, rows `institution.segment`, columns `status`, value count), saves it shared with Analysts, and Luis can open it.

### Administration
**`/admin/users` Users** (Admin): `GET /console/users`. Columns: **User** (Name over Email, frozen), Roles, Institution, Status (Active, Inactive, Locked out until), Last sign-in, Must change password. **Add user** and **Edit** open an EditOffcanvas: email (create only), name, roles (checkboxes; choosing Institution User clears the staff roles and requires a college), institution, active. Save asks for a reason. After create or **Reset password**, a dialog shows the temporary password once, with Copy and the note "Share this securely. It will not be shown again."

**`/admin/audit` Audit log** (Admin, Read-only): `GET /console/audit`. Filters: user, action, entity, entity id, date range. Columns: Time, Actor (type over id), Action, Entity (name over id), Field, Old value, New value, Reason. Masked values stay masked. Export.

### Demo (Demo environment only)
**`/demo/outbox` Outbox** (Admin, Analyst): grid of captured email and SMS (Channel, To, Subject or text, Template, Student, Sent). Selecting a row shows the rendered email in a sandboxed iframe.

**`/demo/reset` Reset demo** (Admin): choose Maya's state (fresh or claimed), then a ConfirmDialog ("This resets demo data for everyone using this environment.").

---

## 12. Milestones

All milestones can be built now against the mocks. "Thursday" marks what the December 17 demo needs. These are the **C** stream in `MASTER_PLAN.md` section 14.

| # | Milestone | Size | Thursday | Done when |
|---|---|---|---|---|
| **C0** | Workspace hookup: `dhe-console` Vite app, `@mmf/shared` (theme, `console-types.ts`, API client), ESLint, MSW with auth handlers, policy map, `generate.ts` fixtures, persona sign-in | 1 d | ✔ | `npm run dev -w dhe-console` in mock mode signs in as each persona |
| **C1** | Shell: layout, role-filtered navigation, top bar with environment badge and search, skip link, guards, Forbidden and Not found, login, change password, forgot and reset | 1 d | ✔ | Each persona sees exactly the 7.2 menu; a forbidden route shows Forbidden |
| **C2** | Console components: `DataGrid` (paging, sort, filter row, values menu, group by, stacked cells, frozen column, saved views, export, selection), `FilterChips`, `ReasonModal`, `ConfirmDialog`, `ActionButton`, `DetailPage`, `JsonViewer`, `Timeline`, `ChartCard`, with Vitest tests | 2 d | ✔ (grid without group by) | A gallery page shows each; keyboard check passes; tests pass |
| **C3** | Work queue and work item detail with all related panels and actions | 1.5 d | ✔ | Luis unlocks Lin from WQ-1042 and resolves it |
| **C4** | Students, Student 360 (all tabs and actions, View as student), Profile corrections | 2 d | ✔ | Maya's 360 matches 10.2; View as student opens the portal preview |
| **C5** | Offer files: list, upload, detail tabs, fix, reprocess, publish | 1.5 d | ✔ | Row 214 fixed and reprocessed; publish dialog shows counts |
| **C6** | Offers, Claims, Deliveries (institution view, acknowledge, resend, export) | 1.5 d | ✔ | Dana sees 38 SSU rows and acknowledges Maya's claim; Dana gets 404 on a UML delivery |
| **C7** | Data sources and Document requests | 1 d | | Run now works; Dana can request, accept and return a document |
| **C8** | Content editor with preview and publish, Document templates, Program settings, rules grids, Reference data | 2 d | | Erin publishes `claim_next_steps` v3; settings save asks for a reason |
| **C9** | Users, Audit log, Outbox, Reset demo | 1 d | | A new institution user needs a college; audit shows the unlock with its reason |
| **C10** | Overview dashboard, 6 standard reports, report builder, saved reports | 2 d | | Overview figures match 10.3; Erin's saved report opens for Luis |
| **C11** | Accessibility pass with axe, keyboard pass, Playwright console part of the demo script | 1 d | | No serious or critical axe issues at 1280px and 1024px |
| **C12** | Switch each area to the live API as the backend delivers it (section 14) | 0.5 d per area | | Playwright passes in live mode |

Total: about 17.5 days for one developer, plus C12. For Thursday (the story in `THURSDAY.md`): C0 to C6, on the live API where the backend is ready and in mock mode otherwise.

---

## 13. Definition of done

For every page or milestone:
1. `npm run lint`, `npm run build` and `npm test` pass for `dhe-console` and `shared`.
2. The page uses only the section 8 contract, through RTK Query and `@mmf/shared`. No hard-coded data outside `src/mocks`.
3. Loading, empty and error states exist.
4. Opened as Erin (Admin), Luis (Analyst), Read-only and Dana (Institution). Each sees only what 7.2 allows. Dana sees only Salem State data, and a hidden action called directly gets 403 from the mock.
5. Checked at 1280px and 1024px, at 400% zoom, and with the keyboard only.
6. Every money value uses `MoneyText`, and every time uses `DateText` (Eastern Time).
7. Every action that changes student data, settings, reference data, users or deliveries goes through `ReasonModal`.
8. If the page needed a contract change, this file's section 8, `console-types.ts` and the mock handlers changed together, and the backend developer was told.

---

## 14. Switching to the live API

Do this per area as the backend finishes it (backend tasks B3, B5, B6, B11, B13 and B14 in `MASTER_PLAN.md`):
1. The backend confirms the endpoints in that area are deployed to the dev API and match section 8.
2. Run `npm run gen:api` to regenerate types from Swagger. Fix any compile errors and agree each difference with the backend; update section 8.
3. Set `VITE_API_MODE=live` and `VITE_API_BASE_URL`, and sign in with a seeded persona (persona buttons need `Demo:Enabled=true` on the API).
4. Repeat the role check from section 13 item 4 against the real API, including Dana's 404 on another college.
5. Run the Playwright console script in live mode.
6. Keep the mock handlers. They stay the offline mode for demos, tests and new features.
