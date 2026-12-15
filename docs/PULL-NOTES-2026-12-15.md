# Pull notes: student portal on the real API (2026-12-15)

What changed, and what to run after you pull. Written for whoever picks this up next (Gurlal).

## What is new

- **Backend:** offers, claims (with the college's own questions), guardian secure link and consent, home, checklist,
  documents, messages (live over SignalR at `/hubs/messages`), notifications, activity, My Profile and the Student Profile
  form, college campus photos.
- **Console:** Claims, Our Claim Questions, Messages inbox, Document Requests.
- **Student portal:** runs only on the real API (the mock and its service worker are gone), email and password sign-in,
  guardian pages, phone header collapsed into one menu.

## Run after pulling

1. `dotnet ef database update` (new migrations: ClaimFormOwnership, ClaimLifecycle, GuardianLinkAndConsent,
   StudentRecords, InstitutionImages).
2. `dotnet user-secrets set "Seed:DemoPassword" "MmfDemo!2027" --project MyMassFuture.Api`, then start the API once with
   `Seed__Enabled=true`. The seed adds only what is missing (claim questions, Maya's sample documents and messages, college
   photos) and gives the nine demo accounts the current password. It never overwrites edits made in the console.
3. `npm install` in the portal (mock package removed, SignalR added) and in the console (SignalR added).
4. Dev servers proxy `/api` and `/hubs` (WebSocket) to the API on port 5101.

Demo logins (password `MmfDemo!2027`): portal `maya.santos`, `jordan.pierre`, `lin.chen`; console `luis.ortega`,
`erin.walsh`, `dana.kim`, `superadmin`, `readonly.demo`.

## Things to know

- Fixed a bug in `WorkItemRepository.NextNumberAsync`: `SingleAsync` over `NEXT VALUE FOR` fails on SQL Server (student
  questions and profile corrections crashed).
- `DatabaseSeederTests` still expects the old row counts, and the new service tests (checklist, documents, messages, staff
  inbox, document review) were written but the full suite has not been run.
- Not built yet: Profile Corrections review, Task Templates and the other Content & Rules editors, Deliveries (E19), Overview,
  Reports, "forgot password" and "create account" pages in the portal.
- Nothing is emailed. The student copies the guardian's secure link and sends it themselves.
