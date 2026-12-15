> **Out of date.** This describes the earlier build with a .NET back end and the DHE console. Those were removed from this folder; only the front end remains. See `README.md` for what is here now.

# MyMassFuture: what is built so far

Written for: the project owner, ahead of the Thursday 2026-12-17 demo.
Date of this status: 2026-12-14. Nothing is committed to git yet.

MyMassFuture is the Massachusetts DHE Direct Admissions student portal, built on the same pattern as Axcces 2025 (XAF) and Axcces Grants.

## What runs where

| Part | What it is | Address |
|---|---|---|
| Student portal | React app for students and parents | http://localhost:5274 |
| Portal API | .NET 10 minimal API with JWT sign-in and the delivery worker | http://localhost:5290 |
| DHE console | DevExpress XAF Blazor app for DHE and college staff | http://localhost:5291 |
| Database | SQL Server `MyMassFutureDB` (EF Core, one migration set) | `DESKTOP-PRJIU9I\SQLEXPRESS` |

All business rules live in one shared library (`MyMassFuture.Services`). The API and the console both call it, so both apply the same rules and write the same audit trail.

## Sign in

- **Student portal:** the page shows "Continue with MyMassGov". It opens a simple demo form (user name and password) because the real MyMassGov is not connected. A "Demo accounts" box fills the form for Maya, Ana, Jordan, Lin and Taylor. The demo password is shown there.
- **Console:** staff sign in with a user name and the staff password (the user secret `Seed:StaffPassword`).

## Student portal (done)

Landing, sign-in, record linking (three identity questions, lock after three failed sets), welcome steps, Home, My Checklist, My Offers, offer detail, Compare, Explore Colleges, Cost Planner, Claim My Spot (six-step wizard with guardian consent for under 18), review, confirmation with the delivery tracker, Documents, Messages, Activity, My Profile (with correction requests), Family Access, Notifications, Help. English and Spanish, text size and contrast controls.

**New look:** the Mass.gov family design copied from the OCABR Lemon Law project: the green "official website" banner, the header with the Massachusetts seal, the grey footer, the blue `#0265A3` and the Noto Sans font. It is applied to the public pages and the signed-in portal.

All 16 signed-in pages were loaded in a headless browser as Maya after the restyle with no page errors.

## DHE console (done)

Staff accounts and what each sees:

| User | Role | Sees |
|---|---|---|
| erin.walsh | Program Administrator | everything |
| luis.ortega | Operations Analyst | everything except accounts and roles |
| readonly.demo | Read-only | every screen, no actions |
| dana.kim | Institution User (Salem State) | only Salem State claims, offers, deliveries, reports and overview |

Custom Blazor panels (instead of plain forms):

- **Student 360:** contact, linking, offers, claims with delivery, open work items, corrections, timeline, and a **View as student** button.
- **Work item card:** guidance for a locked account, student card, linking attempts.
- **Offer file errors:** counts, the rows that need attention, and a Fix form for each row.
- **Delivery payload:** the attempts and the exact JSON sent to the college.
- **Report builder:** see below.
- **Program overview:** see below.

Actions (each writes to the audit trail with who and why):

- Work queue: Assign to me, Unlock account (reason required), Resolve.
- Offer files: Fix row, Reprocess failed rows, Preview publish, Publish.
- Deliveries: Resend (staff), Acknowledge (college users, their own only).
- Claims: Withdraw for student. Corrections: Approve and Reject with a note.
- Content and rules: New draft version and Publish, which retires the earlier version.
- Data exchange (ODS): connections, inbound syncs, outbound exports with field mapping, run history. **Run now** really writes to a local table `ods_dhe_portal.claim`. **Test connection** is simulated.
- **Read-only users** have all action buttons hidden and blocked.

### View as student

On a student's page, the button opens the portal in a new tab exactly as that student sees it. It is read-only: every change is refused, no "viewed" events are recorded, and the audit trail names the staff member. The link works for one hour.

### Report builder and standard reports

Pick the records (claims, offers, deliveries, work queue, profile corrections, students), what goes down the side (one or two fields), what goes across, and an optional filter ("is" or "is not"). The result shows as a table and bars, and exports to CSV. Save it, and tick "Shared with everyone" to share it. Six standard reports come ready: claims by institution and segment, linking funnel by district, offers versus claims, deliveries by status and channel, work queue aging, and profile corrections by field. College users can only report on claims, offers and deliveries, and only for their college.

### Program overview

Tiles (students with offers, linked, claims submitted, delivered, acknowledged, open work items), claims per day for the last 14 days, a process funnel, claims by segment, and a "needs attention" list. A college user gets the same screen for their own college.

## Data

400 students, about 1,100 offers, 180 claims, 24 open work items, 29 public campuses, with the demo cast: Maya Santos, Ana Santos (parent), Jordan Pierre, Lin Chen (locked), Taylor Brooks. The seed runs through the same services as the app.

## Checked in a browser

Demo sign-in, all 16 portal pages, unlock, offer file fix, preview and publish, content draft and publish, the ODS run (168 rows written), the delivery panel and resend dialog, View as student, college scoping (Dana), the Read-only role, the overview and the reports.

## Not checked yet, or not done

- Withdraw for student, approving and rejecting a profile correction, and Reprocess failed rows have not been run in a browser.
- The Jordan linking steps and the full Maya claim flow were not re-run after the restyle.
- The console still uses the default DevExpress theme with only the brand blue changed. It has no Mass.gov banner or footer.
- No accessibility or mobile pass on the new pages, and no automated tests.
- Question-type mapping to Axcces is candidates only, see `questionnaire-config-and-axcces-mapping.md`.
- The test data is dirty. Before the demo, re-seed: see `demo-runbook.md`.

## Where things are

- `mymassfuture-backend/` Core (entities), Infrastructure (database, audit), Services (rules, seed, reports, ODS), Portal.Api, Module (XAF roles, actions, security), Console.Blazor.Server (console and panels), `docs/`.
- `mymassfuture-frontend/` the React portal.
- `_requirements/` the client requirements and build pack.
