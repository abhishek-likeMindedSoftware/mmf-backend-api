# Console pages: live, built on mock data, or later

Status after Gurlal's commit `888be81` (2026-12-15). "Verify" means confirm in step E01 by opening the page.
Roles: Erin (Program Administrator), Luis (Operations Analyst), Dana (Institution User, own college), read-only. An institution user sees only the menu items marked **college**.

| Page and route | Status now | Target | Step |
|---|---|---|---|
| Sign-in, forgot, reset, change password | Live | Live | done |
| Users `/admin/users`, Roles `/admin/roles` | Live (verify roles endpoint) | Live | done |
| Students `/students` (grid) | Live | Live | done |
| Student 360 `/students/:id/:tab?` | Backend header, linking, unlock exist; page not built | Live: Profile, Offers, Linking, Claims, Guardians, Tasks and Documents, Messages, History | E11, E23, E31 |
| Work Queue, Work Item | **Live** | Live | done |
| Offer Files list and detail | **Live** | Live | done |
| Profile Templates, Template Builder, Section Library, Question Bank | Live | Live | done |
| Content blocks `/content/:type` | Placeholder | Live (blocks first) | E06 |
| **Our claim questions** (college and DHE) `/institution/forms` | Not built | Live, college | E14, E15 |
| Profile corrections `/corrections` | Placeholder | Live | E11 |
| Offers `/offers` | Placeholder | Live, college | E20 |
| Claims `/claims` | Placeholder | Live, college | E20 |
| Deliveries `/deliveries` | Placeholder | Live, college | E20 |
| Document Requests `/document-requests` | Placeholder | Live, college | E25 |
| Messages inbox (new) | Not built | Live with SignalR | E28 |
| Task templates `/rules/task-templates` | Placeholder | Live, basic | E26 |
| Audit Log `/admin/audit` | Placeholder | Live, with Form changes filter | E31 |
| Reference Data hub and sets | Hub only | Hub only (sets: basic read) | later |
| Program Settings `/rules/settings` | Placeholder | Read and edit the few settings the flows use (claim window, guardian consent required, invite days, delivery attempts) | E04 seeds them; E31 or later page |
| Overview `/` | Placeholder | **Mock-built** preview | E30 |
| Reports, Report Builder, Saved Views | Placeholder (Saved Views route exists) | **Mock-built** preview | E30 |
| Data Sources, Field Mappings | Placeholder | **Mock-built** preview (offer-file import stays live) | E30 |
| Email Templates | Placeholder | **Mock-built** preview, nothing sent | E30 |
| View as student | Not built | **Mock-built** preview | E30 |
| Outbox, Reset demo | Placeholder | Not built | later |

**Mock-built page rule:** each carries a visible "Preview: sample data" label, uses sample data local to the console (its `src/mocks` and existing grid components), has no calls to the backend, and replaces the "coming in Cn" placeholder so the menu has no dead ends.
