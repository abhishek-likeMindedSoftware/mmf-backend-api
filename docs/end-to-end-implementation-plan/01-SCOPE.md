# Scope

Settled by Abhishek on 2026-12-15. If a step seems to conflict with this file, this file wins.

## A. Wired live to the real backend (main flows)

| Area | Portal | Console |
|---|---|---|
| Sign-in | Demo personas (Maya, Ana, Jordan, Lin, Taylor) and email and password | Staff personas (Erin, Luis, Dana, read-only) |
| Content text | Landing, help, support text from the API | Content blocks editor (English and Spanish) |
| Profile | Server-driven profile form, contact, address, preferences | Profile template builder (exists) |
| Linking | Find record, identity questions, lock | Work queue, unlock (exists) |
| Home | Home, welcome, onboarding, nav counts | none |
| Offers | My offers, detail, compare, explore, planner | Offer files (exists), offers list |
| **College claim questions** | Step "Questions from {college}" in the claim | **"Our claim questions"**: the college and DHE edit the same form, every change logged |
| Claim | Wizard, review, submit, confirmation, withdraw, change selection | Claims list and detail |
| Delivery | Tracker | Deliveries (payload, attempts), acknowledge, resend; fake college endpoint |
| Guardians | Family Access, secure link pages, consent (Copy link buttons) | Student 360 Guardians tab |
| **Documents** | Upload, list, delete, open (stored on local disk) | Document requests: create, accept, return |
| **Checklist** | Tasks from rules, done, due dates | Task templates (basic) |
| **Messages** | Two-way **live** messaging over **SignalR** | Staff inbox and reply, live |
| **Notifications** | In-app list, mark read, preferences | none |
| **Activity** | Activity feed with filters | Audit log page |

## B. Frontend only, fed by live data

- **AI assistant:** stays a mock engine, but after the offers API is live (step E13), it reads the **signed-in student's real name and real offers from the API** instead of fixtures. No backend assistant service.

## C. Pages built on mock data (UI only, shown as "preview, not connected")

Built so the demo shows the intent; **not functional**:
- Reports (standard reports and report builder, saved views)
- Data sources and field mappings (the console's offer-file **import** itself is already live; keep it)
- Overview dashboard
- Email templates and any email sending (nothing is sent)
- View as student (staff preview)

Each of these pages shows a small "Preview: sample data" label and is fed by local sample data inside the console only.

## D. Not built now

Additional-step requirements, real AI assistant, real email, cloud storage, MyMassGov sign-in, virus scanning, term-specific forms, emailed consent code. See `../plan/BUILD-ORDER.md` "Before production".

## E. Data

The database is preloaded at the start from the seed (the demo cast, 29 colleges, programs, lookups, content, acknowledgments, consents, the term and claim window, offers via the real offer file, work items, guardian access, and the records the new flows need: claims, tasks, threads, documents, notifications, activity). Re-running the seed must be safe.
