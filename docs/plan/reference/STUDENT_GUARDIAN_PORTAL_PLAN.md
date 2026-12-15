# MyMassFuture student and guardian portal plan

**Version 1.0 · December 14, 2026 · For the portal front-end developer (and the backend developers who build its API)**

This file is everything needed to build the **student and guardian portal** (`web/student-portal`), starting **today, before the API exists**. You build against a mock API (Mock Service Worker) that follows the contract in section 8. When the real endpoints arrive, you flip one setting and the same screens talk to the real API.

- The rest of the system (API, DHE Console, data, jobs) is in [`MASTER_PLAN.md`](MASTER_PLAN.md).
- Section 8 of this file is the **source of truth for every portal and family endpoint**. Backend developers implement it exactly: same routes, same field names, same error codes. A change to the contract is made here first, then in the mocks and the API in the same change.

---

## Contents
1. [What the portal does](#1-what-the-portal-does)
2. [Scope](#2-scope)
3. [Tech stack and setup](#3-tech-stack-and-setup)
4. [Project structure](#4-project-structure)
5. [Design system](#5-design-system)
6. [Accessibility, mobile and languages](#6-accessibility-mobile-and-languages)
7. [Sign-in, routing and guards](#7-sign-in-routing-and-guards)
8. [API contract](#8-api-contract)
9. [Mock API](#9-mock-api)
10. [Fixture data](#10-fixture-data)
11. [Pages](#11-pages)
12. [Milestones](#12-milestones)
13. [Definition of done](#13-definition-of-done)
14. [Switching to the live API](#14-switching-to-the-live-api)

---

## 1. What the portal does

High school seniors in Massachusetts are pre-admitted to public colleges. In the portal a **student**:
1. Creates an account (email and password) and signs in.
2. Links the account to their school record: **Find your record**, then answers **3 identity questions**.
3. Sees a short **welcome** and confirms the pre-loaded **profile**.
4. Reviews **offers** from the colleges that admitted them, **compares** up to 3, explores colleges on a **map** and plans the **cost** of one offer.
5. **Claims one spot** in a 6-step form that saves as they go, then reviews and submits.
6. Follows the claim on a **tracker** (Submitted → Sent to college → Received by college), and keeps a checklist, documents and messages.

A **guardian** (parent) is invited by the student. They see a **read-only Family view** limited to what the student allows, and give **consent** when the student is under 18.

Writing rules for every screen: plain language, sentence case, no em dashes. Money is whole dollars and always labeled "estimate" or "sample figure". **Never tell a student they are or are not eligible for aid.**

---

## 2. Scope

| In this plan | Not in this plan |
|---|---|
| Every student route, the Family view and the read-only staff preview | The DHE Console (`MASTER_PLAN.md` section 11) |
| Auth screens: sign in, register, verify email, forgot and reset password, demo persona buttons | MyMassGov or OIDC (later; the sign-in page will gain one button) |
| The portal API contract and the mock API | Backend implementation |
| Display preferences, 5 languages, WCAG 2.1 AA | |

---

## 3. Tech stack and setup

| Concern | Choice |
|---|---|
| Framework | React 18, Vite, TypeScript (strict) |
| Routing | React Router 6 (data routers) |
| State | Redux Toolkit for session and UI state; **RTK Query** for server data (caching, loading and error states, invalidation) |
| HTTP | axios inside a single `baseQuery` with the token and refresh interceptor (from `@mmf/shared`) |
| Forms | react-hook-form with zod schemas |
| UI | Bootstrap 5.3 and Bootstrap Icons only (no other component library) |
| Map | Leaflet with react-leaflet and OpenStreetMap tiles |
| i18n | react-i18next (en, es, zh, ar with right to left, ru) |
| Mocks | MSW 2 (Mock Service Worker) |
| Tests | Vitest, React Testing Library, Playwright with axe-core |
| Lint | ESLint, Prettier, `eslint-plugin-jsx-a11y` |

These follow the `axcces-hub` front end (`e:\Official\Axxcess\axcces-hub`) where it has a convention; read it before inventing one.

### Getting started
```bash
# from the repo root (npm workspaces: web/shared, web/student-portal, web/dhe-console, web/e2e)
npm install
cp web/student-portal/.env.example web/student-portal/.env.local
npm run dev -w student-portal          # http://localhost:5173, mock mode by default
```

`.env.example`:
```
VITE_API_MODE=mock                      # mock | live
VITE_API_BASE_URL=https://localhost:7101/api
VITE_DEMO=true                          # shows persona buttons and the Demo view switcher
VITE_MOCK_LATENCY_MS=300
```

---

## 4. Project structure

```
web/
  shared/                        @mmf/shared (used by the portal and the console)
    src/theme/                   theme.css (tokens), bootstrap overrides
    src/api/                     axios instance, baseQuery, refresh interceptor, ApiResponse types
    src/api/types.ts             contract types from section 8 (hand-written now, generated later)
    src/auth/                    token store (memory), session slice, useAuth
    src/components/              StatusBadge, MoneyText, DateText, EmptyState, LoadingPlaceholder
    src/format/                  money, Eastern Time dates, SASID masking
  student-portal/
    src/main.tsx                 starts MSW when VITE_API_MODE=mock, then renders
    src/app/                     store, router, providers, i18n
    src/layout/                  PortalLayout, NavMenu, TopBar, BottomTabBar, MoreOffcanvas, SkipLink
    src/components/              PageHeader, SectionCard, StatCard, EditOffcanvas, DataTable, Stepper,
                                 OfferCard, CompareTray, ClaimTracker, CountdownBadge, ReasonSelect, ...
    src/features/
      auth/                      Login, Register, VerifyEmail, ForgotPassword, ResetPassword, PersonaButtons
      linking/                   FindRecord, VerifyIdentity, Locked, RecordLinked
      welcome/                   Welcome, ProfileCheck, Priorities
      home/                      Home
      offers/                    MyOffers, OfferDetail, Compare
      explore/                   ExploreColleges, InstitutionProfile
      planner/                   CostPlanner
      claim/                     ClaimWizard (steps 1 to 6), ClaimReview, ClaimConfirmation
      activity/                  Activity
      checklist/                 Checklist
      documents/                 Documents
      messages/                  Messages
      profile/                   MyProfile
      family-access/             FamilyAccess (student side)
      notifications/             Notifications
      help/                      Help
      family/                    GuardianHome, GuardianConsent, AcceptInvite (guardian side)
      preview/                   PreviewEntry (staff read-only view)
    src/api/                     RTK Query endpoint slices, one file per feature, using section 8 routes
    src/mocks/
      browser.ts                 setupWorker(...handlers)
      db.ts                      in-memory state seeded from fixtures, saved to sessionStorage
      fixtures/                  personas, offers, institutions, programs, lookups, content, term
      handlers/                  one file per contract area (auth, linking, profile, offers, ...)
      rules.ts                   the few rules the mocks simulate (section 9.4)
      DevPanel.tsx               mock control panel (section 9.5)
    src/i18n/                    en.json, es.json, zh.json, ar.json, ru.json
    public/mockServiceWorker.js  generated by `npx msw init public`
```

---

## 5. Design system

The prototype at `../mymassfuture-prototype` is React and Vite already. Copy its components and CSS, then replace its mock data with RTK Query hooks.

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
- Desktop: a 264px left navigation (#153E5A) that collapses to a 72px rail, a 64px white top bar, and a white `container-fluid` content area.
- Navigation groups: **My plan** (Home, Checklist), **Choose** (My Offers, Compare, Explore Colleges, Cost Planner, Claim My Spot), **My records** (Documents, Messages, Activity), **Account** (My Profile, Family Access, Notifications, Help). Badges show counts from `GET /portal/nav-counts`.
- Top bar: page title, Language menu, Accessibility menu, Help, notification bell, avatar menu (profile, sign out, and **Demo view** persona switcher when `VITE_DEMO=true`).
- Phones (below 768px): the left navigation is replaced by a **bottom tab bar** (Home, My Offers, Claim, Checklist, More). More opens an offcanvas with the remaining items.
- Every page starts with `PageHeader`. Everything below sits in `SectionCard`s in a `row g-4` grid. Cards nest at most two deep. Grids drop to one column on phones and two on tablets.

### 5.3 Shared components
| Component | Props | Notes |
|---|---|---|
| `PortalLayout` | | Skip link first, landmarks (`header`, `nav`, `main`), bottom tabs on phones |
| `PageHeader` | `title`, `subtitle?`, `breadcrumbs?`, `actions?` | The page's only h1 |
| `SectionCard` | `title`, `description?`, `headerActions?`, `footer?`, `nested?`, `accent?` | `accent` adds the orange border; one per page |
| `StatusBadge` | `status` | Colors: primary = Available, Linked; success = Claimed, Done, Delivered, Acknowledged, Accepted, Received, Published; secondary = Draft, Not started, Not linked; warning = Due soon, Waiting, Additional step required, Uploaded, In review; danger = Failed, Overdue, Locked, Expired, Returned, Error; info = Updated, New. Always an icon plus text |
| `StatCard` | `label`, `value`, `supporting?` | Tabular numbers |
| `MoneyText` | `amount`, `label: 'estimate' \| 'sample figure'` | `$9,860 sample figure`. Never decimals |
| `DateText` | `value`, `format?` | Shows Eastern Time, for example "Mar 14, 2027, 11:22 AM ET" |
| `CountdownBadge` | `deadline` | "138 days left to claim" |
| `EditOffcanvas` | `title`, `open`, `onSave`, `onCancel`, `saving`, `children` | The only add and edit container. 480px on desktop, full screen on phones, sticky header and footer, focus trapped, Escape closes and returns focus |
| `DataTable<T>` | `items`, `columns`, `searchable?`, `pageSize?` | Rows become stacked cards on phones |
| `EmptyState` | `icon`, `message`, `action?` | |
| `LoadingPlaceholder` | `lines` | Bootstrap `placeholder-glow` |
| `ErrorState` | `error`, `onRetry?` | Maps `errorCode` to a translated message (section 8.5) |
| `ClaimTracker` | `tracker` | Submitted → Sent to college → Received by college |
| `OfferCard` | `offer`, `compareChecked`, `onToggleCompare` | |
| `CompareTray` | | Sticky bar, up to 3 offers, "Compare" button |
| `Stepper` | `steps`, `current` | Desktop stepper; phones show "Step 2 of 6" and a progress bar |
| `SavedIndicator` | `lastSavedAt`, `saving` | "Saved at 3:42 PM" with `aria-live="polite"` |
| `PreviewBanner` | | Shown in staff preview mode: "Read-only preview. Changes are turned off." |

---

## 6. Accessibility, mobile and languages

Checklist for every page (FR 56 to 58, WCAG 2.1 AA):
- [ ] "Skip to main content" is the first focusable element.
- [ ] Landmarks and exactly one h1.
- [ ] A visible label on every input; fieldsets with legends for radio groups.
- [ ] An accessible name on every icon button.
- [ ] Visible 3px #FFC107 focus outline.
- [ ] Works with the keyboard only. Escape closes menus, offcanvases and modals, and focus returns to the control that opened them.
- [ ] Errors are announced (`aria-live="polite"`) and linked to their fields (`aria-describedby`).
- [ ] Contrast at least 4.5 to 1 (also in high contrast mode).
- [ ] 360px wide with no sideways scroll; tap targets at least 44px; inputs at least 16px.
- [ ] Reflows at 400% browser zoom.

**Display preferences** (per device, cookie `mmf_display`): text size Default, Large, Larger (root font 100%, 112.5%, 125%), high contrast (adds `hc` to `<html>`), underline links, reduce motion.

**Languages**: English, Spanish, Chinese, Arabic (sets `dir="rtl"`), Russian. UI text from `src/i18n/*.json`. Page content (FAQ, welcome, next steps, disclaimers) from `GET /content/{key}?lang=`. When signed in, changing language also calls `PUT /portal/profile/contact` with `preferredLanguage`.

---

## 7. Sign-in, routing and guards

### 7.1 Session handling
- `POST /auth/portal/login` returns an access token and the user (`MeDto`). The token is kept **in memory** (Redux), never in `localStorage`.
- The API sets the refresh token as an HttpOnly cookie. On app start, and after any 401, the client calls `POST /auth/refresh` once. If it fails, the user goes to `/login` with the current path saved.
- `GET /auth/me` decides where the user goes (7.3).
- In mock mode the same calls are answered by MSW (section 9).

### 7.2 Routes
| Route | Page | Guard |
|---|---|---|
| `/` | Landing | Public |
| `/login`, `/register`, `/verify-email`, `/forgot-password`, `/reset-password` | Auth pages | Public only (signed-in users are sent on) |
| `/link`, `/link/verify`, `/link/locked` | Linking | Student, not linked |
| `/link/done` | Record linked | Student, linked |
| `/portal/welcome`, `/portal/welcome/profile`, `/portal/welcome/priorities` | Welcome | Linked student |
| `/portal` | Home | Linked student |
| `/portal/checklist` | Checklist | Linked student |
| `/portal/offers`, `/portal/offers/:slug`, `/portal/compare` | Offers | Linked student |
| `/portal/explore`, `/portal/explore/:slug` | Explore | Linked student |
| `/portal/planner`, `/portal/planner/:slug` | Cost Planner | Linked student |
| `/portal/claim`, `/portal/claim/review`, `/portal/claim/:claimNumber/confirmation` | Claim My Spot | Linked student |
| `/portal/documents`, `/portal/messages`, `/portal/messages/:id`, `/portal/activity` | My records | Linked student |
| `/portal/profile`, `/portal/family`, `/portal/notifications`, `/portal/help` | Account | Linked student |
| `/family`, `/family/consent/:claimNumber` | Family view | Guardian |
| `/family/invite/:token` | Accept invite | Public (asks to register or sign in) |
| `/preview` | Staff preview entry (`?token=`) | Preview token |

### 7.3 Where a signed-in user lands
```
GET /auth/me
  roles has Guardian (and not Student) ............................ /family
  roles has Student:
     student.linkStatus = NotLinked ................................ /link
     student.linkStatus = Locked ................................... /link/locked
     linked, onboarding not completed and not skipped .............. /portal/welcome
     otherwise ..................................................... /portal (or the saved return path)
```

---

## 8. API contract

### 8.1 Conventions
- Base URL: `VITE_API_BASE_URL` (for example `https://localhost:7101/api`). Routes below are relative to it.
- Auth: `Authorization: Bearer <accessToken>` on every call except those marked public.
- **Envelope**: every response, success or failure:
  ```json
  { "timestamp": "2027-03-14T15:22:08Z", "status": 200, "statusText": "OK",
    "message": "OK", "data": { }, "errorCode": null }
  ```
- Errors: 400 rule or validation (`errorCode` set; validation also has `data.errors: { field: [messages] }`), 401 signed out or expired, 403 wrong role, 404 not found or not yours, 409 conflict, 429 too many requests.
- Dates and times: ISO 8601 UTC strings with `Z`. Date-only fields: `YYYY-MM-DD`. Show all times in Eastern Time.
- Money: whole dollars as integers.
- Enums: strings, exactly as listed in 8.2.
- Paged lists: `{ items, page, pageSize, totalCount }` with `?page=&pageSize=`.
- Backend: name the C# DTO classes the same as the TypeScript types below, so the generated types line up.

### 8.2 Types
```ts
// ---------- common ----------
export interface ApiResponse<T> { timestamp: string; status: number; statusText: string; message: string; data: T | null; errorCode?: ErrorCode | null; }
export interface Paged<T> { items: T[]; page: number; pageSize: number; totalCount: number; }
export type IsoDateTime = string;   // "2027-03-14T15:22:08Z"
export type IsoDate = string;       // "2009-06-02"
export type Money = number;         // whole dollars

export type LinkStatus = 'NotLinked' | 'LinkedByVerification' | 'LinkedByDhe' | 'Locked';
export type Segment = 'CommunityCollege' | 'StateUniversity' | 'UMass';
export type Region = 'Western' | 'Central' | 'Northeast' | 'MetroBoston' | 'Southeast';
export type Credential = 'Certificate' | 'Associate' | 'Bachelor';
export type OfferType = 'DirectAdmission' | 'AdditionalStepRequired';
export type OfferStatus = 'Available' | 'Claimed' | 'Expired';
export type AidType = 'FederalPell' | 'MassGrantPlus' | 'StateGrant' | 'Institutional' | 'Scholarship' | 'Other';
export type HousingInterest = 'OnCampus' | 'Commute' | 'Undecided';
export type ClaimStatus = 'Draft' | 'Submitted' | 'Delivered' | 'Acknowledged' | 'Withdrawn';
export type DeliveryStatus = 'Queued' | 'Sent' | 'Delivered' | 'Failed' | 'Acknowledged';
export type ClaimEventType = 'OfferViewed' | 'OfferSaved' | 'ClaimStarted' | 'StepSaved' | 'ClaimSubmitted' | 'DeliveryQueued'
  | 'Delivered' | 'Acknowledged' | 'ClaimWithdrawn' | 'SelectionChanged' | 'ProfileUpdated' | 'DocumentUploaded';
export type ActorType = 'Student' | 'Guardian' | 'Staff' | 'Institution' | 'System';
export type TaskStage = 'ReviewOffers' | 'Claim' | 'AfterClaim' | 'GetReady';
export type DocumentRequestStatus = 'Requested' | 'Uploaded' | 'Accepted' | 'Returned';
export type DocumentCategory = 'OfferLetter' | 'ClaimReceipt' | 'Requested' | 'Other';
export type NotificationType = 'Deadline' | 'Offer' | 'Claim' | 'Document' | 'Message' | 'Profile' | 'System';
export type GuardianAccessStatus = 'Invited' | 'Active' | 'Revoked' | 'Expired';
export type Language = 'en' | 'es' | 'zh' | 'ar' | 'ru';

// ---------- auth ----------
export interface LoginRequest { email: string; password: string; }
export interface RegisterRequest { email: string; password: string; }
export interface GuardianRegisterRequest { email: string; password: string; firstName: string; lastName: string; inviteToken: string; }
export interface LoginResponse { accessToken: string; accessTokenExpiresAt: IsoDateTime; user: MeDto; }
export interface MeDto {
  userId: string; email: string; displayName: string; roles: ('Student' | 'Guardian')[]; emailVerified: boolean;
  student?: { studentId: string | null; linkStatus: LinkStatus; preferredName: string | null; isUnder18: boolean | null;
              onboardingCompleted: boolean; onboardingSkipped: boolean; preferredLanguage: Language };
  guardian?: { guardianId: string; students: { studentId: string; displayName: string }[] };
  isPreview: boolean;
}
export interface DemoPersonaDto { key: string; displayName: string; description: string; role: 'Student' | 'Guardian'; }

// ---------- public and content ----------
export interface ContentBlockDto { key: string; language: Language; title: string | null; bodyMarkdown: string; version: number; }
export interface TermDto { code: string; name: string; startDate: IsoDate; claimWindowOpensAt: IsoDateTime; claimDeadlineAt: IsoDateTime; changeSelectionDeadlineAt: IsoDateTime | null; }
export interface LandingDto { term: TermDto; faq: ContentBlockDto; segments: { segment: Segment; institutions: { slug: string; shortName: string; city: string }[] }[]; }
export interface SupportDto { supportPhone: string; supportEmail: string; }

// ---------- linking ----------
export interface FindRecordRequest { firstName: string; lastName: string; dateOfBirth: IsoDate; email: string; }
export interface FindRecordResponse {
  result: 'Matched' | 'NoMatch' | 'HelpRequired';
  match: { maskedName: string; highSchool: string; classYear: number; sasidLast4: string } | null;
  attemptsLeft: number;
}
export interface IdentityQuestionSetDto { attemptId: string; questions: { code: string; prompt: string; choices: string[] }[]; } // choices: 4 + "None of these"
export interface VerifyIdentityRequest { attemptId: string; answers: { code: string; choice: string }[]; }
export interface VerifyIdentityResponse { result: 'Passed' | 'Failed' | 'Locked'; setsLeft: number; }
export interface LinkSummaryDto { displayName: string; offerCount: number; claimDeadlineAt: IsoDateTime; isUnder18: boolean; }

// ---------- home, nav, welcome ----------
export interface NavCountsDto { tasks: number; documents: number; messages: number; notifications: number; }
export type NextStep = 'FinishWelcome' | 'ReviewOffers' | 'ResumeDraft' | 'WaitingForConsent' | 'Submitted' | 'Received' | 'Withdrawn';
export interface HomeDto {
  displayName: string; term: TermDto; daysLeft: number; offerCount: number; collegeCount: number;
  lowestNetCost: { amount: Money; institutionShortName: string; slug: string } | null;
  nextStep: NextStep; claim: ClaimSummaryDto | null; tracker: TrackerDto | null;
  tasks: TaskDto[]; recentActivity: ClaimEventDto[]; showOnboardingReminder: boolean;
}
export interface WelcomeDto { intro: ContentBlockDto; offerCount: number; collegeCount: number; daysLeft: number; }

// ---------- profile and preferences ----------
export interface ProfileFieldDto {
  fieldName: string; label: string; value: string | null; displayValue: string | null; sourceLabel: string;
  editable: boolean; requiresReview: boolean; helpText: string | null;
  pendingCorrection: { requestedValue: string; submittedAt: IsoDateTime; status: 'Submitted' | 'InReview' } | null;
}
export interface ProfileDto { completenessPercent: number; completenessHints: string[];
  sections: { section: 'Identity' | 'School' | 'Contact' | 'Preferences'; fields: ProfileFieldDto[] }[]; }
export interface UpdateContactRequest { preferredName?: string | null; email?: string; mobilePhone?: string | null; smsOptIn?: boolean; preferredLanguage?: Language; }
export interface AddressChangeRequest { line1: string; line2?: string | null; city: string; state: string; postalCode: string; }
export interface CorrectionRequest { fieldName: string; requestedValue: string; reason: string; documentId?: string | null; } // reason 10 to 500 characters
export interface PreferencesDto { priorities: string[]; interestAreaCodes: string[]; housingInterest: HousingInterest | null; } // priorities: up to 3 codes in rank order
export interface LookupsDto { priorities: LookupItem[]; interestAreas: LookupItem[]; languages: LookupItem[]; relationships: LookupItem[]; withdrawReasons: LookupItem[]; correctionReasons: LookupItem[]; }
export interface LookupItem { code: string; label: string; }

// ---------- offers ----------
export interface InstitutionSummaryDto { slug: string; name: string; shortName: string; segment: Segment; region: Region; city: string; housingAvailable: boolean; }
export interface OfferCardDto { slug: string; institution: InstitutionSummaryDto; programName: string | null; offerType: OfferType; status: OfferStatus;
  estimatedNetCost: Money; isSaved: boolean; isSampleFigure: boolean; }
export interface OfferListDto { term: TermDto; items: OfferCardDto[]; }
export interface OfferCostDto { tuition: Money; mandatoryFees: Money; housing: Money | null; meals: Money | null; booksAndSupplies: Money;
  transportation: Money; personal: Money; totalCost: Money; totalGrants: Money; estimatedNetCost: Money; isSampleFigure: boolean; }
export interface AidItemDto { aidType: AidType; name: string; amount: Money; isGrant: boolean; isEstimate: boolean; }
export type ClaimBlockReason = 'OFFER_ADDITIONAL_STEP' | 'OFFER_NOT_AVAILABLE' | 'CLAIM_WINDOW_CLOSED' | 'CLAIM_ACTIVE_EXISTS';
export interface OfferDetailDto extends OfferCardDto {
  term: TermDto; costs: OfferCostDto; aid: AidItemDto[]; additionalStepNote: string | null;
  claimability: { canClaim: boolean; reasonCode: ClaimBlockReason | null; reasonText: string | null };
  privateNote: string | null; credential: Credential | null;
}
export interface CompareDto { columns: OfferDetailDto[]; lowestSlugs: string[]; }

// ---------- explore ----------
export interface InstitutionMapItemDto extends InstitutionSummaryDto { latitude: number; longitude: number; hasOffer: boolean; offerSlug: string | null; }
export interface ProgramDto { code: string; name: string; credential: Credential; interestArea: string; directAdmissionEligible: boolean; }
export interface InstitutionProfileDto extends InstitutionMapItemDto { overview: string | null; highlights: string[]; programs: ProgramDto[];
  websiteUrl: string | null; admissionsEmail: string | null; admissionsPhone: string | null; undergraduateEnrollment: number | null; }

// ---------- planner ----------
export interface PlanInputs { scholarshipsOutside: Money; familyContributionPerYear: Money; savingsPerYear: Money;
  workHoursPerWeek: number; hourlyWage: Money; otherResources: Money; }
export interface PlanDto { offer: OfferCardDto; costs: OfferCostDto; aid: AidItemDto[]; inputs: PlanInputs;
  computed: { workEarnings: Money; covered: Money; gapPerYear: Money; gapPerMonth: Money; programYears: number; gapProgramLength: Money };
  disclaimer: ContentBlockDto; lastSavedAt: IsoDateTime | null; }

// ---------- claims ----------
export interface ClaimSummaryDto { claimNumber: string; status: ClaimStatus; institutionShortName: string; offerSlug: string; currentStep: number; lastSavedAt: IsoDateTime; submittedAt: IsoDateTime | null; }
export interface TemplateItemDto { code: string; version: number; text: string; isRequired: boolean; accepted: boolean; }
export interface ClaimDto {
  claimNumber: string; status: ClaimStatus; currentStep: number; lastSavedAt: IsoDateTime; submittedAt: IsoDateTime | null;
  offer: OfferCardDto; term: TermDto;
  programs: ProgramDto[];                      // DirectAdmissionEligible programs at the college, for step 2
  programCode: string | null; programUndecided: boolean;
  housingInterest: HousingInterest | null; housingAllowed: boolean;
  profileConfirmed: boolean;
  contact: { email: string | null; mobilePhone: string | null; smsOptIn: boolean; communicationLanguage: Language | null };
  acknowledgments: TemplateItemDto[]; consents: TemplateItemDto[];
  requiresGuardianConsent: boolean;
  guardianConsent: { status: 'NotNeeded' | 'NeedGuardian' | 'Requested' | 'Given'; guardianName: string | null; givenAt: IsoDateTime | null };
}
export interface SaveStep1Request { profileConfirmed: boolean; }
export interface SaveStep2Request { programCode: string | null; undecided: boolean; }
export interface SaveStep3Request { housingInterest: HousingInterest; }
export interface SaveStep4Request { email: string; mobilePhone: string | null; smsOptIn: boolean; communicationLanguage: Language; }
export interface SaveStep5Request { acceptedAcknowledgmentCodes: string[]; grantedConsentCodes: string[]; }
export interface ClaimReviewDto { claim: ClaimDto; steps: { step: number; title: string; valid: boolean; message: string | null }[];
  blockers: { code: ErrorCode; message: string }[]; }
export interface TrackerDto { deliveryStatus: DeliveryStatus | null;
  steps: { key: 'Submitted' | 'SentToCollege' | 'ReceivedByCollege'; label: string; state: 'done' | 'current' | 'upcoming'; at: IsoDateTime | null }[]; }
export interface ConfirmationDto { claim: ClaimDto; nextSteps: ContentBlockDto; tracker: TrackerDto; emailSentAt: IsoDateTime | null; }
export interface EmailPreviewDto { subject: string; html: string; sentAt: IsoDateTime; }
export interface WithdrawRequest { reasonCode: string; }
export interface ChangeSelectionRequest { reasonCode: string; newOfferSlug: string; }
export interface ClaimEventDto { id: string; eventType: ClaimEventType; summary: string; actorType: ActorType; occurredAt: IsoDateTime; }

// ---------- checklist, documents, messages, notifications ----------
export interface TaskDto { id: string; title: string; stage: TaskStage; dueDate: IsoDate | null; status: 'NotStarted' | 'Done';
  isOverdue: boolean; completionMode: 'System' | 'Student'; institutionShortName: string | null; linkUrl: string | null; }
export interface StudentDocumentDto { id: string; category: DocumentCategory; fileName: string; contentType: string; sizeBytes: number;
  uploadedAt: IsoDateTime; source: ActorType; canRemove: boolean; }
export interface DocumentRequestDto { id: string; requestedBy: string; title: string; instructions: string | null; dueDate: IsoDate | null;
  status: DocumentRequestStatus; returnReason: string | null; uploads: StudentDocumentDto[]; }
export interface DocumentsDto { fromDhe: StudentDocumentDto[]; requested: DocumentRequestDto[]; uploads: StudentDocumentDto[];
  rules: { maxMegabytes: number; allowedTypes: string[] }; }
export interface ThreadSummaryDto { id: string; subject: string; withLabel: string; category: 'Question' | 'General' | 'DocumentRequest';
  status: 'Open' | 'Closed'; lastMessageAt: IsoDateTime; unreadCount: number; }
export interface MessageDto { id: string; senderType: ActorType; senderLabel: string; body: string; sentAt: IsoDateTime; attachments: StudentDocumentDto[]; }
export interface ThreadDto extends ThreadSummaryDto { messages: MessageDto[]; }
export interface NewThreadRequest { institutionSlug: string | null; offerSlug: string | null; subject: string; body: string; }
export interface NotificationDto { id: string; type: NotificationType; title: string; body: string; linkUrl: string | null; createdAt: IsoDateTime; readAt: IsoDateTime | null; }
export interface NotificationPreferencesDto { items: { type: NotificationType; inApp: boolean; email: boolean; sms: boolean; inAppLocked: boolean }[];
  reminderDays: number[]; smsAvailable: boolean; }

// ---------- family access (student side) ----------
export interface GuardianAccessDto { id: string; inviteEmail: string; guardianName: string | null; relationshipCode: string; status: GuardianAccessStatus;
  canSeeOffers: boolean; canSeeClaimStatus: boolean; canGetReminders: boolean; invitedAt: IsoDateTime; expiresAt: IsoDateTime | null; }
export interface InviteGuardianRequest { inviteEmail: string; relationshipCode: string; canSeeOffers: boolean; canSeeClaimStatus: boolean; canGetReminders: boolean; }
export interface UpdateGuardianPermissionsRequest { canSeeOffers: boolean; canSeeClaimStatus: boolean; canGetReminders: boolean; }

// ---------- family view (guardian side) ----------
export interface InvitePreviewDto { studentFirstName: string; relationshipLabel: string; inviteEmailMasked: string; status: GuardianAccessStatus; expiresAt: IsoDateTime; }
export interface FamilyStudentDto { studentId: string; displayName: string; canSeeOffers: boolean; canSeeClaimStatus: boolean; canGetReminders: boolean; }
export interface FamilyPlanDto { student: FamilyStudentDto; term: TermDto; daysLeft: number;
  offers: OfferCardDto[] | null;                   // null when canSeeOffers is false
  claim: ClaimSummaryDto | null; tracker: TrackerDto | null;  // null when canSeeClaimStatus is false
  consentRequests: { claimNumber: string; institutionShortName: string; status: 'Requested' | 'Given' }[]; }
export interface ConsentDto { claimNumber: string; studentName: string; institutionName: string; programName: string | null; termName: string;
  consent: { code: string; version: number; text: string }; status: 'Requested' | 'Given'; givenAt: IsoDateTime | null; }
export interface GiveConsentRequest { code: string; version: number; agree: true; }
```

### 8.3 Endpoints

**Auth** (public unless noted)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| POST | `/auth/portal/register` | `RegisterRequest` | `{ userId, emailVerificationRequired }` | AUTH_EMAIL_TAKEN, AUTH_WEAK_PASSWORD |
| POST | `/auth/family/register` | `GuardianRegisterRequest` | `LoginResponse` | AUTH_EMAIL_TAKEN, GUARDIAN_INVITE_EXPIRED, GUARDIAN_INVITE_EMAIL_MISMATCH |
| POST | `/auth/verify-email` | `{ token }` | `{ verified: true }` | AUTH_TOKEN_INVALID |
| POST | `/auth/portal/login` | `LoginRequest` | `LoginResponse` (+ refresh cookie) | AUTH_INVALID_CREDENTIALS, AUTH_LOCKED_OUT, AUTH_EMAIL_NOT_VERIFIED |
| POST | `/auth/refresh` | none (cookie) | `LoginResponse` | 401 |
| POST | `/auth/logout` | none | `{}` | |
| POST | `/auth/forgot-password` | `{ email }` | `{}` (always 200) | |
| POST | `/auth/reset-password` | `{ token, newPassword }` | `{}` | AUTH_TOKEN_INVALID, AUTH_WEAK_PASSWORD |
| GET | `/auth/me` | signed in | `MeDto` | 401 |
| GET | `/auth/demo/personas` | demo only | `DemoPersonaDto[]` | 404 outside demo |
| POST | `/auth/demo/{key}` | demo only | `LoginResponse` | 404 outside demo |

**Public and content**
| Method | Route | Returns |
|---|---|---|
| GET | `/public/landing?lang=` | `LandingDto` |
| GET | `/public/support` | `SupportDto` |
| GET | `/content/{key}?lang=` | `ContentBlockDto` (keys: `landing_faq`, `welcome_intro`, `claim_next_steps`, `planner_disclaimer`, `help_faq`) |

**Linking** (Student, not linked)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| POST | `/portal/link/find` | `FindRecordRequest` | `FindRecordResponse` | LINK_ALREADY_LINKED |
| POST | `/portal/link/questions` | none | `IdentityQuestionSetDto` | LINK_NO_CANDIDATE, LINK_LOCKED |
| POST | `/portal/link/verify` | `VerifyIdentityRequest` | `VerifyIdentityResponse` | LINK_LOCKED |
| GET | `/portal/link/summary` | | `LinkSummaryDto` (linked students) | |

**Home, navigation, welcome, profile** (linked student)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| GET | `/portal/home` | | `HomeDto` | |
| GET | `/portal/nav-counts` | | `NavCountsDto` | |
| GET | `/portal/welcome` | | `WelcomeDto` | |
| PUT | `/portal/onboarding` | `{ step: 1 \| 2 \| 3 }` | `{}` | |
| POST | `/portal/onboarding/skip` | | `{}` | |
| POST | `/portal/onboarding/complete` | | `{}` | |
| GET | `/portal/profile` | | `ProfileDto` | |
| PUT | `/portal/profile/contact` | `UpdateContactRequest` | `ProfileDto` | PROFILE_FIELD_NOT_EDITABLE, VALIDATION_FAILED |
| POST | `/portal/profile/address` | `AddressChangeRequest` | `ProfileDto` (pending notice) | PROFILE_CORRECTION_OPEN |
| POST | `/portal/profile/corrections` | `CorrectionRequest` | `ProfileDto` | PROFILE_CORRECTION_OPEN, PROFILE_REASON_LENGTH |
| GET | `/portal/preferences` | | `PreferencesDto` | |
| PUT | `/portal/preferences` | `PreferencesDto` | `PreferencesDto` | VALIDATION_FAILED |
| GET | `/portal/lookups` | | `LookupsDto` | |

**Offers, compare, explore, planner** (linked student)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| GET | `/portal/offers?type=&segment=&housing=&sort=forYou\|cost\|name` | | `OfferListDto` | |
| GET | `/portal/offers/{slug}` | | `OfferDetailDto` (also logs the view) | OFFER_NOT_FOUND |
| PUT | `/portal/offers/{slug}/saved` | `{ isSaved }` | `{ isSaved }` | |
| PUT | `/portal/offers/{slug}/note` | `{ note }` (max 1000) | `{ note }` | |
| POST | `/portal/offers/{slug}/questions` | `{ subject, body }` | `{ threadId }` | |
| GET | `/portal/compare?o=slug1,slug2,slug3` | | `CompareDto` | OFFER_NOT_FOUND |
| GET | `/portal/institutions?segment=&region=&housing=&interestArea=&q=` | | `InstitutionMapItemDto[]` | |
| GET | `/portal/institutions/{slug}` | | `InstitutionProfileDto` | NOT_FOUND |
| GET | `/portal/plans/{slug}` | | `PlanDto` | OFFER_NOT_FOUND |
| PUT | `/portal/plans/{slug}` | `PlanInputs` | `PlanDto` | VALIDATION_FAILED |

**Claims and activity** (linked student)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| GET | `/portal/claims/current` | | `ClaimDto \| null` (the active claim) | |
| POST | `/portal/claims` | `{ offerSlug, discardDraft?: boolean }` | `ClaimDto` (Draft) | OFFER_NOT_CLAIMABLE, CLAIM_ACTIVE_EXISTS, CLAIM_DRAFT_EXISTS (409), CLAIM_WINDOW_CLOSED |
| GET | `/portal/claims/{claimNumber}` | | `ClaimDto` | NOT_FOUND |
| PUT | `/portal/claims/{claimNumber}/steps/1` | `SaveStep1Request` | `ClaimDto` | |
| PUT | `/portal/claims/{claimNumber}/steps/2` | `SaveStep2Request` | `ClaimDto` | VALIDATION_FAILED |
| PUT | `/portal/claims/{claimNumber}/steps/3` | `SaveStep3Request` | `ClaimDto` | CLAIM_HOUSING_NOT_AVAILABLE |
| PUT | `/portal/claims/{claimNumber}/steps/4` | `SaveStep4Request` | `ClaimDto` (also updates the profile) | VALIDATION_FAILED, NOTIFY_SMS_NEEDS_MOBILE |
| PUT | `/portal/claims/{claimNumber}/steps/5` | `SaveStep5Request` | `ClaimDto` | |
| GET | `/portal/claims/{claimNumber}/review` | | `ClaimReviewDto` | |
| POST | `/portal/claims/{claimNumber}/submit` | none | `ClaimDto` (Submitted) | CLAIM_WINDOW_CLOSED, CLAIM_ACTIVE_EXISTS, CLAIM_STEP_INCOMPLETE, CLAIM_GUARDIAN_CONSENT_REQUIRED, CLAIM_NO_GUARDIAN, CLAIM_OFFER_UNAVAILABLE |
| DELETE | `/portal/claims/{claimNumber}` | | `{}` (discard a Draft) | CLAIM_NOT_DRAFT |
| GET | `/portal/claims/{claimNumber}/confirmation` | | `ConfirmationDto` | |
| GET | `/portal/claims/{claimNumber}/email` | | `EmailPreviewDto` | |
| GET | `/portal/claims/{claimNumber}/receipt` | | PDF file | |
| POST | `/portal/claims/{claimNumber}/withdraw` | `WithdrawRequest` | `ClaimDto` (Withdrawn) | CLAIM_NOT_WITHDRAWABLE, CLAIM_CHANGE_DEADLINE_PASSED |
| POST | `/portal/claims/{claimNumber}/change-selection` | `ChangeSelectionRequest` | `ClaimDto` (new Draft) | CLAIM_NOT_WITHDRAWABLE, CLAIM_CHANGE_DEADLINE_PASSED, OFFER_NOT_CLAIMABLE |
| GET | `/portal/activity?filter=claims\|offers\|profile&page=` | | `Paged<ClaimEventDto>` with `tracker: TrackerDto \| null` | |

**Checklist, documents, messages, notifications** (linked student)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| GET | `/portal/tasks` | | `TaskDto[]` | |
| POST | `/portal/tasks/{id}/done` | | `TaskDto` | TASK_SYSTEM_COMPLETES |
| GET | `/portal/documents` | | `DocumentsDto` | |
| POST | `/portal/documents` | multipart: `file`, `requestId?` | `StudentDocumentDto` | DOC_TYPE_NOT_ALLOWED, DOC_TOO_LARGE, DOC_SIGNATURE_MISMATCH |
| DELETE | `/portal/documents/{id}` | | `{}` | DOC_LOCKED |
| GET | `/portal/documents/{id}/file` | | file | |
| GET | `/portal/threads` | | `ThreadSummaryDto[]` | |
| GET | `/portal/threads/{id}` | | `ThreadDto` | |
| POST | `/portal/threads` | `NewThreadRequest` | `ThreadDto` | |
| POST | `/portal/threads/{id}/messages` | `{ body, documentIds: string[] }` | `ThreadDto` | THREAD_CLOSED |
| POST | `/portal/threads/{id}/read` | | `{}` | |
| GET | `/portal/notifications?page=` | | `Paged<NotificationDto>` | |
| POST | `/portal/notifications/{id}/read` | | `{}` | |
| POST | `/portal/notifications/read-all` | | `{}` | |
| GET | `/portal/notification-preferences` | | `NotificationPreferencesDto` | |
| PUT | `/portal/notification-preferences` | `NotificationPreferencesDto` | same | NOTIFY_DEADLINE_INAPP_LOCKED, NOTIFY_SMS_NEEDS_MOBILE |

**Family Access, student side** (linked student)
| Method | Route | Body | Returns | Errors |
|---|---|---|---|---|
| GET | `/portal/guardians` | | `GuardianAccessDto[]` | |
| POST | `/portal/guardians` | `InviteGuardianRequest` | `GuardianAccessDto` (Invited) | GUARDIAN_ALREADY_INVITED |
| PUT | `/portal/guardians/{id}` | `UpdateGuardianPermissionsRequest` | `GuardianAccessDto` | |
| POST | `/portal/guardians/{id}/resend` | | `GuardianAccessDto` | |
| DELETE | `/portal/guardians/{id}` | | `GuardianAccessDto` (Revoked) | |

**Family view, guardian side**
| Method | Route | Policy | Body | Returns | Errors |
|---|---|---|---|---|---|
| GET | `/family/invites/{token}` | public | | `InvitePreviewDto` | GUARDIAN_INVITE_EXPIRED, NOT_FOUND |
| POST | `/family/invites/{token}/accept` | Guardian | | `FamilyStudentDto` | GUARDIAN_INVITE_EXPIRED, GUARDIAN_INVITE_EMAIL_MISMATCH |
| GET | `/family/students` | Guardian | | `FamilyStudentDto[]` | |
| GET | `/family/students/{studentId}` | Guardian | | `FamilyPlanDto` | GUARDIAN_ACCESS_REVOKED (403) |
| GET | `/family/consents/{claimNumber}` | Guardian | | `ConsentDto` | GUARDIAN_ACCESS_REVOKED |
| POST | `/family/consents/{claimNumber}` | Guardian | `GiveConsentRequest` | `ConsentDto` | GUARDIAN_ACCESS_REVOKED |

**Staff preview**: the console opens `/preview?token=...`. The portal stores that token as the access token (no refresh), calls `GET /auth/me` (`isPreview: true`), shows `PreviewBanner`, and disables every control that writes. The API rejects any non-GET call from a preview token with 403 `PREVIEW_READ_ONLY`.

### 8.4 Sample responses

`GET /portal/offers/salem-state` (Maya):
```json
{
  "status": 200, "statusText": "OK", "message": "OK", "timestamp": "2027-03-10T14:00:00Z",
  "data": {
    "slug": "salem-state",
    "institution": { "slug": "salem-state", "name": "Salem State University", "shortName": "Salem State",
                     "segment": "StateUniversity", "region": "Northeast", "city": "Salem", "housingAvailable": true },
    "programName": null, "credential": null, "offerType": "DirectAdmission", "status": "Available",
    "estimatedNetCost": 9860, "isSaved": true, "isSampleFigure": true,
    "term": { "code": "FA2027", "name": "Fall 2027", "startDate": "2027-09-02",
              "claimWindowOpensAt": "2026-12-01T14:00:00Z", "claimDeadlineAt": "2027-05-02T03:59:00Z",
              "changeSelectionDeadlineAt": "2027-05-02T03:59:00Z" },
    "costs": { "tuition": 910, "mandatoryFees": 11500, "housing": 10200, "meals": 5600, "booksAndSupplies": 1000,
               "transportation": 900, "personal": 1500, "totalCost": 31610, "totalGrants": 21750,
               "estimatedNetCost": 9860, "isSampleFigure": true },
    "aid": [
      { "aidType": "FederalPell", "name": "Federal Pell Grant", "amount": 7395, "isGrant": true, "isEstimate": true },
      { "aidType": "MassGrantPlus", "name": "MASSGrant Plus", "amount": 11355, "isGrant": true, "isEstimate": true },
      { "aidType": "Institutional", "name": "Salem State grant", "amount": 3000, "isGrant": true, "isEstimate": true }
    ],
    "additionalStepNote": null,
    "claimability": { "canClaim": true, "reasonCode": null, "reasonText": null },
    "privateNote": null
  }
}
```

`POST /portal/claims/DA-2027-000123/submit` blocked for consent:
```json
{ "status": 400, "statusText": "BadRequest", "timestamp": "2027-03-14T15:20:00Z",
  "message": "Ask a parent or guardian to give consent before you submit.",
  "errorCode": "CLAIM_GUARDIAN_CONSENT_REQUIRED", "data": null }
```

`GET /portal/link/summary` after Jordan links:
```json
{ "status": 200, "statusText": "OK", "message": "OK", "timestamp": "2027-03-10T14:05:00Z",
  "data": { "displayName": "Jordan", "offerCount": 3, "claimDeadlineAt": "2027-05-02T03:59:00Z", "isUnder18": false } }
```

### 8.5 Error codes and what the portal says

| Code | Message (English; translate all) |
|---|---|
| AUTH_INVALID_CREDENTIALS | The email or password is not right. |
| AUTH_LOCKED_OUT | Too many tries. Wait 15 minutes, then try again. |
| AUTH_EMAIL_NOT_VERIFIED | Check your email for the link to confirm your account. |
| AUTH_EMAIL_TAKEN | There is already an account with this email. Sign in instead. |
| AUTH_WEAK_PASSWORD | Use at least 10 characters with a letter and a number. |
| AUTH_TOKEN_INVALID | This link has expired or was already used. |
| LINK_ALREADY_LINKED | This account is already linked. |
| LINK_NO_CANDIDATE | Find your record first. |
| LINK_LOCKED | For your security, we locked your record. Contact DHE to unlock it. |
| PROFILE_FIELD_NOT_EDITABLE | You cannot change this field here. Request a correction instead. |
| PROFILE_CORRECTION_OPEN | You already asked to change this. We will tell you when DHE decides. |
| PROFILE_REASON_LENGTH | Tell us why in 10 to 500 characters. |
| OFFER_NOT_FOUND | We could not find that offer. |
| OFFER_NOT_CLAIMABLE / OFFER_ADDITIONAL_STEP | This college needs one more step before you can claim this offer. |
| OFFER_NOT_AVAILABLE | This offer can no longer be claimed. |
| CLAIM_WINDOW_CLOSED | The claim window is closed. |
| CLAIM_ACTIVE_EXISTS | You already have a claimed spot. You can change your selection from Activity. |
| CLAIM_DRAFT_EXISTS | You have a claim in progress for another college. Discard it to start this one. |
| CLAIM_STEP_INCOMPLETE | Finish every step before you submit. |
| CLAIM_GUARDIAN_CONSENT_REQUIRED | Ask a parent or guardian to give consent before you submit. |
| CLAIM_NO_GUARDIAN | You need a parent or guardian to give consent. Invite one in Family Access, or contact DHE for help. |
| CLAIM_OFFER_UNAVAILABLE | This offer changed and can no longer be claimed. |
| CLAIM_HOUSING_NOT_AVAILABLE | This college does not offer campus housing. |
| CLAIM_NOT_DRAFT | Only a claim in progress can be discarded. |
| CLAIM_NOT_WITHDRAWABLE | This claim cannot be withdrawn. |
| CLAIM_CHANGE_DEADLINE_PASSED | The deadline to change your selection has passed. |
| TASK_SYSTEM_COMPLETES | This task completes on its own. |
| DOC_TYPE_NOT_ALLOWED | Upload a PDF, JPG or PNG file. |
| DOC_TOO_LARGE | The file is larger than 10 MB. |
| DOC_SIGNATURE_MISMATCH | This file's contents do not match its type. |
| DOC_LOCKED | This document was accepted and cannot be removed. |
| THREAD_CLOSED | This conversation is closed. Start a new message. |
| GUARDIAN_ALREADY_INVITED | You already invited this person. |
| GUARDIAN_INVITE_EXPIRED | This invitation has expired. Ask the student to send a new one. |
| GUARDIAN_INVITE_EMAIL_MISMATCH | Sign in with the email address the invitation was sent to. |
| GUARDIAN_ACCESS_REVOKED | You no longer have access to this student's plan. |
| NOTIFY_DEADLINE_INAPP_LOCKED | Deadline reminders in the portal cannot be turned off. |
| NOTIFY_SMS_NEEDS_MOBILE | Add a mobile number and turn on text messages first. |
| PREVIEW_READ_ONLY | This is a read-only preview. |
| VALIDATION_FAILED | Check the highlighted fields. |
| NOT_FOUND | We could not find that page. |
| FORBIDDEN | You do not have access to this page. |

---

## 9. Mock API

### 9.1 How it works
- `VITE_API_MODE=mock` makes `main.tsx` start MSW (`setupWorker`) **before** rendering. Every call to `VITE_API_BASE_URL` is answered by handlers in `src/mocks/handlers`. Unhandled API calls fail loudly (`onUnhandledRequest: 'error'`), so a missing handler is noticed at once.
- `VITE_API_MODE=live` does not load MSW at all (dynamic import, so mocks are not in the production bundle).
- Handlers return the **exact envelope and types** from section 8 and use `VITE_MOCK_LATENCY_MS` delay.

```ts
// src/main.tsx
async function start() {
  if (import.meta.env.VITE_API_MODE === 'mock') {
    const { worker } = await import('./mocks/browser');
    await worker.start({ onUnhandledRequest: 'error' });
  }
  ReactDOM.createRoot(document.getElementById('root')!).render(<App />);
}
start();

// src/mocks/handlers/offers.ts (pattern)
export const offerHandlers = [
  http.get(`${API}/portal/offers/:slug`, async ({ params, request }) => {
    await delay(LATENCY);
    const me = requireStudent(request);                 // reads "Bearer mock.<userId>", else 401 envelope
    const offer = db.offersFor(me.studentId).find(o => o.slug === params.slug);
    if (!offer) return fail(404, 'NOT_FOUND', 'We could not find that offer.');
    db.logView(me.studentId, offer.slug);
    return ok(toOfferDetail(offer, me));
  }),
];
```

### 9.2 Mock database
- `src/mocks/db.ts` holds typed state (users, students, offers, claims, deliveries, guardians, tasks, documents, threads, notifications, events) seeded from `src/mocks/fixtures`.
- State is saved to `sessionStorage` (`mmf-mock-db`), so a page refresh and a **persona switch keep the story going** (Maya asks for consent, you switch to Ana, Ana consents, you switch back to Maya and submit).
- Mock tokens are `mock.<userId>`. The mock refresh call reads the current session from `sessionStorage`, standing in for the HttpOnly cookie.

### 9.3 Mock sign-in
- Persona buttons call `POST /auth/demo/{key}`. Keys: `maya`, `maya-fresh`, `jordan`, `lin`, `ana`.
- Email and password sign-in accepts the persona emails with the password `Demo!2027` (mock only).
- Register creates a new unlinked student account in the mock database; email verification is skipped in mock mode (the response says `emailVerificationRequired: false`).

### 9.4 Rules the mocks simulate
Keep these small; the real rules live in the API.

| Area | Mock behavior |
|---|---|
| Find your record | Matches a fixture student by first name, last name (case and accent insensitive) and date of birth, when not linked. Two misses return `HelpRequired` |
| Identity questions | Jordan always gets HIGH_SCHOOL, GRAD_YEAR, CITY with the fixture choices. All right → `Passed` (links). Wrong → `Failed`; the third failed set → `Locked` |
| Claimability | Not claimable when the offer is AdditionalStepRequired, not Available, the window is closed (dev panel), or another claim is active |
| Claim steps | Each save returns the claim with `lastSavedAt = now` |
| Submit | Blocks with the codes in 8.3. Under 18 without consent → `CLAIM_GUARDIAN_CONSENT_REQUIRED`. Success: claim Submitted, offer Claimed, receipt document added, confirmation email stored, AfterClaim tasks added |
| Delivery tracker | After submit: SentToCollege after 5 seconds, Delivered after 10 seconds (computed from timestamps). ReceivedByCollege when the dev panel's "College acknowledges" is pressed |
| Guardian consent | Ana's `POST /family/consents/{n}` sets the claim's consent to Given |
| Planner | Computes the gap exactly as section 11 (P7) says |
| Uploads | Rejects extensions other than pdf, jpg, jpeg, png and files over 10 MB; stores only the name and size |

### 9.5 Mock control panel
A small floating panel (only in mock mode) with:
- Reset mock data, and choose Maya's state (fresh or claimed).
- Toggle: claim window closed.
- Toggle: delivery fails (the tracker shows a delay, not an error, to the student).
- Button: college acknowledges the current claim.
- Toggle: slow network (2 seconds) and "next request fails with 500", to test loading and error states.

### 9.6 Keeping mocks honest
- Handlers import the types from `@mmf/shared/api/types.ts`; TypeScript fails if a mock drifts from the contract.
- When the backend publishes Swagger, run `npm run gen:api` and switch the types file to re-export the generated types. Fix any compile errors in the handlers and screens; those are real contract differences to raise with the backend.
- Playwright runs the demo script in both modes (`VITE_API_MODE=mock` and `live`).

---

## 10. Fixture data

All data is synthetic. Use these values in `src/mocks/fixtures`; the backend seed uses the same values.

### 10.1 Term
FA2027 "Fall 2027", start `2027-09-02`, claim window opens `2026-12-01T14:00:00Z` (9:00 AM ET), claim deadline and change-selection deadline `2027-05-02T03:59:00Z` (May 1, 2027, 11:59 PM ET).

### 10.2 Personas
| Key | Email | Role | Record |
|---|---|---|---|
| `maya` | maya.santos@example.org | Student | SASID 1012345678, DOB 2009-06-02 (under 18), Lawrence High School (DEMO0001), class of 2027, 12 Example St, Lawrence MA 01841, mobile +19785550142, language en. Linked, onboarding complete, priorities Cost then Housing, interest STEM, housing On campus. State **claimed**: claim DA-2027-000123 to Salem State, Biology (BS), On campus, Delivered, Ana's consent given |
| `maya-fresh` | (same account) | Student | Same Maya with no claim and Ana's consent not yet given |
| `jordan` | jordan.pierre@example.org | Student | SASID 1023456789, DOB **2008-11-14** (18), Brockton High School (DEMO0002), class of 2027, 45 Sample Ave, Brockton MA 02301. **Not linked**. Identity answers: HIGH_SCHOOL = Brockton High School, GRAD_YEAR = 2027, CITY = Brockton |
| `lin` | lin.chen@example.org | Student | SASID 1034567890, DOB 2009-02-20, North Quincy High School (DEMO0003). **Locked** |
| `ana` | ana.santos@example.org | Guardian | Maya's mother. Active access: offers on, claim status on, reminders on |

Jordan's question choices (shuffle the order):
- HIGH_SCHOOL "Which high school do you attend?": Brockton High School, North Quincy High School, New Bedford High School, Lowell High School, None of these
- GRAD_YEAR "What year will you graduate from high school?": 2025, 2026, 2027, 2028, None of these
- CITY "Which city do you live in?": Brockton, Quincy, Taunton, Stoughton, None of these

### 10.3 Maya's offers (per year, sample figures)
| Slug | College | Type | Tuition | Fees | Housing | Meals | Books | Transport | Personal | Total | Pell | MASSGrant Plus | Institutional | Grants | **Net** |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| salem-state | Salem State | Direct | 910 | 11,500 | 10,200 | 5,600 | 1,000 | 900 | 1,500 | 31,610 | 7,395 | 11,355 | 3,000 | 21,750 | **9,860** |
| umass-lowell | UMass Lowell | Direct | 15,450 | 2,100 | 11,300 | 6,100 | 1,000 | 900 | 1,500 | 38,350 | 7,395 | 10,155 | 6,480 | 24,030 | **14,320** |
| northern-essex | Northern Essex | Direct | 720 | 6,500 | none | none | 1,200 | 1,500 | 1,500 | 11,420 | 7,395 | 1,885 | 0 | 9,280 | **2,140** |
| middlesex | Middlesex | Direct | 720 | 6,840 | none | none | 1,200 | 1,500 | 1,500 | 11,760 | 7,395 | 1,885 | 0 | 9,280 | **2,480** |
| umass-amherst | UMass Amherst | Additional step | 16,600 | 1,500 | 10,900 | 7,000 | 1,000 | 900 | 1,600 | 39,500 | 7,395 | 9,355 | 4,000 | 20,750 | **18,750** |

UMass Amherst note: "The admissions office needs your first-semester senior grades before you can claim this offer. Upload them in Documents." Skip aid items with an amount of 0.

Jordan's offers: bridgewater-state (net 13,770), massasoit (net 3,520), umass-dartmouth (net 17,600). Lin's offers: umass-boston (net 19,005), quinsigamond (net 1,825). Line items are in `seed/offer_file_FA2027_v1.csv`.

### 10.4 Institutions
All 28 rows of `seed/institutions.csv` (slug, names, segment, region, city, latitude, longitude, housing). Import the CSV into a fixture at build time, or copy it into `fixtures/institutions.ts`.

### 10.5 Salem State programs (claim step 2)
| Code | Name | Credential | Interest area | Direct admission eligible |
|---|---|---|---|---|
| BIO-BS | Biology (BS) | Bachelor | STEM | yes |
| BUS-BS | Business Administration (BS) | Bachelor | Business | yes |
| PSY-BA | Psychology (BA) | Bachelor | Social sciences | yes |
| CS-BS | Computer Science (BS) | Bachelor | STEM | yes |
| EDU-BS | Elementary Education (BS) | Bachelor | Education | yes |
| ART-BFA | Art and Design (BFA) | Bachelor | Arts | yes |
| NUR-BSN | Nursing (BSN) | Bachelor | Health | **no** (never listed in step 2) |

Give other colleges 4 to 6 similar programs.

### 10.6 Lookups and templates
- Priorities: Cost, DistanceFromHome, Housing, ProgramFit, Size, Transfer.
- Interest areas: Business, Health, STEM, Education, Arts, Social sciences, Trades and technology, Undecided.
- Relationships: Mother, Father, Guardian, Grandparent, Other.
- Withdraw reasons: ChoseAnotherCollege, NotAttending, Deferring, Other.
- Acknowledgments: ENROLL_INTENT v3 "I understand that claiming my spot tells {institution} I plan to enroll for {term}." (required); ONE_CLAIM v1 "I can hold only one claimed spot at a time." (required); INFO_ACCURATE v1 "The information in my profile is accurate." (required).
- Consents: SHARE_WITH_INSTITUTION v2 (student, required); GUARDIAN_CONSENT v1 (guardian, under 18 only).
- Content: `landing_faq` (6 Q&As starting with "Do I have to apply?"), `welcome_intro`, `claim_next_steps`, `planner_disclaimer`, `help_faq` (10 Q&As). Write short plain-language placeholder text in English and Spanish.

---

## 11. Pages

Each page lists its endpoints, what it shows, its rules and how to check it. Every page handles **loading** (`LoadingPlaceholder`), **empty** (`EmptyState`) and **error** (`ErrorState` with retry).

### Public and sign-in
**`/` Landing**: `GET /public/landing`. A hero with one primary action, "Sign in or create an account". Colleges by segment, and the FAQ accordion. *Check*: works signed out at 360px.

**`/login`**: email, password, "Show password", "Forgot password?", "Create an account". In demo mode, persona buttons (Maya, Maya fresh, Jordan, Lin, Ana) from `GET /auth/demo/personas`. After sign-in, route per 7.3. Neutral styling: no state seal or official logos.

**`/register`**: email, password, confirm password, with the password rule shown. Then a "Check your email" screen (skipped in mock mode). **`/verify-email?token=`**, **`/forgot-password`**, **`/reset-password?token=`**: single-purpose forms with clear success states.

### Linking
**`/link` Find your record**: `POST /portal/link/find`. First name, last name, date of birth, email (prefilled). On `Matched`: a masked confirmation card ("Maya S., Lawrence High School, class of 2027, SASID ending 5678") with "Yes, this is me" (→ `/link/verify`) and "This is not me". On `NoMatch`: "We could not find your record" with tips and attempts left. On `HelpRequired`: the help path with DHE contact details. *Check*: Jordan's details match; wrong details twice show help.

**`/link/verify` Identity questions**: `POST /portal/link/questions`, then `POST /portal/link/verify`. Three radio groups, each a fieldset with a legend. One generic error on failure that never says which answer was wrong, with sets left. `Locked` → `/link/locked`. *Check*: keyboard only; Jordan passes with the fixture answers.

**`/link/locked`**: `GET /public/support`. Calm explanation and DHE phone and email.

**`/link/done` Record linked**: `GET /portal/link/summary`. "You're connected", offer count, claim deadline, and for under-18 students a note that a parent or guardian may need to give consent. Continue → `/portal/welcome`.

### Welcome (first run)
**`/portal/welcome`**: `GET /portal/welcome`. DHE intro, three StatCards (offers, colleges, days left). "Get started" (`PUT /portal/onboarding {step:1}`) or "Skip for now" (`POST /portal/onboarding/skip`, Home shows a reminder card).
**`/portal/welcome/profile`**: `GET /portal/profile`. Read-only DESE fields with source labels; "Something is wrong" opens the correction offcanvas (`POST /portal/profile/corrections`, reason 10 to 500 characters). Contact fields editable.
**`/portal/welcome/priorities`**: `GET /portal/lookups`, `PUT /portal/preferences`. Up to 3 ranked priorities (select or move up and down buttons, keyboard accessible), interest areas (checkboxes), housing interest. Both optional. Finish → `POST /portal/onboarding/complete` → `/portal`.

### My plan
**`/portal` Home**: `GET /portal/home`.
- Next-step banner by `nextStep`: ReviewOffers ("Review your 5 offers"), ResumeDraft ("Continue your claim, step 3 of 6"), WaitingForConsent, Submitted (tracker), Received, Withdrawn. This banner is the accent card.
- StatCards: offers, days left (`CountdownBadge`), lowest estimated net cost (`MoneyText` "sample figure").
- Top 3 tasks, recent activity, and the onboarding reminder when `showOnboardingReminder`.

**`/portal/checklist`**: `GET /portal/tasks`, `POST /portal/tasks/{id}/done`. Grouped by stage. Overdue in red with an icon. System tasks show "Completes automatically" and have no checkbox.

### Choose
**`/portal/offers` My Offers**: `GET /portal/offers`.
- Tabs: Direct Admission, Additional step required (with counts).
- Filters: segment, housing. Sort: Sorted for you, Lowest cost, Name. Sorting never hides an offer.
- `OfferCard`s with name over segment and city, estimated net cost labeled "sample figure", housing badge, status badge, and a Compare checkbox. `CompareTray` holds at most 3; a 4th is refused with a message.
- *Check*: Maya sees 4 and 1 in the two tabs; Salem State shows $9,860 sample figure.

**`/portal/offers/:slug` Offer detail**: `GET /portal/offers/{slug}`, `PUT .../saved`, `PUT .../note`, `POST .../questions`.
- A plain-language summary, the cost table line by line (each cost, total, each grant, total grants, estimated net cost; every figure labeled), and the claim deadline.
- **Claim my spot** (accent card) only when `claimability.canClaim`; otherwise the `reasonText`. Additional step required offers show the college's note instead.
- Save (heart), private note ("Only you can see this"), and Ask a question (offcanvas creating a message thread).
- *Check*: an unknown slug shows Not found; UMass Amherst shows the note and no claim button.

**`/portal/compare?o=a,b,c`**: `GET /portal/compare`. Fixed rows: segment, region, credential, term, housing, each cost line, grants, estimated net cost, deadline. The lowest net cost column is highlighted (all tied columns). Each column has its own Claim my spot (or reason). Phones: swipe between columns with the row labels pinned. *Check*: Northern Essex highlighted among Salem State, UMass Lowell and Northern Essex.

**`/portal/explore` Explore Colleges**: `GET /portal/institutions`. A Leaflet map and a filterable list kept in sync (selecting in one highlights the other). Colleges with an offer for the student get an orange star marker and an "Offer" badge. The list is the accessible alternative. If tiles fail to load, show an outline map of Massachusetts with the markers. Filters: segment, region, housing, interest area, search.

**`/portal/explore/:slug`**: `GET /portal/institutions/{slug}`. Overview, highlights, programs (eligible ones marked), contact, small map. Link to the offer when there is one.

**`/portal/planner` and `/portal/planner/:slug` Cost Planner**: `GET` and `PUT /portal/plans/{slug}`.
- Offer picker (Maya's offers).
- Inputs (whole dollars): outside scholarships, family contribution per year, savings per year, work hours per week, hourly wage, other resources. Autosave after 800 ms with `SavedIndicator`.
- Results:
  - work earnings = hours per week × wage × 30
  - covered = scholarships + family + savings + work earnings + other
  - gap per year = max(0, estimated net cost − covered)
  - gap per month = gap per year ÷ 10
  - gap over the program = gap per year × years (2 for Associate, 4 for Bachelor; community colleges count as 2)
- The DHE disclaimer (`planner_disclaimer`). Never changes offers or aid.

**`/portal/claim` Claim wizard**: `GET /portal/claims/current`, `POST /portal/claims`, `PUT .../steps/{n}`.
- Entry from Claim my spot: `POST /portal/claims {offerSlug}`. On `CLAIM_DRAFT_EXISTS` (409), ask "Discard your claim in progress for {college}?" then resend with `discardDraft: true`.
- Opens at `currentStep`. `Stepper` on desktop; "Step n of 6" and a progress bar on phones; Back and Continue fixed at the bottom on phones. Every change autosaves (800 ms debounce) and shows `SavedIndicator`.

| Step | Title | Content | Continue needs |
|---|---|---|---|
| 1 | Confirm your profile | Profile fields per field policy; DESE fields read-only with "Request a correction" | "My profile is correct" checked |
| 2 | Choose your program | Radio cards of `claim.programs` plus Undecided | One choice |
| 3 | Start term and housing | Term (read-only); housing On campus (only if `housingAllowed`), Commute, Undecided | Housing chosen |
| 4 | Contact and communication | Email, mobile, text opt-in, language (saved back to the profile) | Valid email; mobile when texts are on |
| 5 | Acknowledgments and consent | Each required acknowledgment and the student consent, with template text | All required checked |
| 6 | Review and submit | Goes to `/portal/claim/review` | |

**`/portal/claim/review`**: `GET .../review`, `POST .../submit`.
- Every answer grouped by step with Edit links back to the step.
- `blockers` shown as a clear alert above the Submit button. `CLAIM_GUARDIAN_CONSENT_REQUIRED` shows "Ask a parent or guardian to give consent" with a link to Family Access and the consent status.
- On success → confirmation.

**`/portal/claim/:claimNumber/confirmation`**: `GET .../confirmation`, `GET .../email`, `GET .../receipt`. Claim number, college, program, term, submitted time in ET, next steps (content), `ClaimTracker`, "View the email we sent" (modal with the rendered HTML in a sandboxed iframe), and "Download receipt (PDF)".

### My records
**`/portal/documents`**: `GET /portal/documents`, `POST` (multipart), `DELETE`.
- Three cards: From DHE (offer letters, claim receipts), Requested by colleges (each request with status, due date, instructions, uploads, and Upload), Your uploads.
- Returned requests show the reason and "Upload again".
- Client-side checks match the server: type and 10 MB.
- Remove is allowed until Accepted.

**`/portal/messages` and `/portal/messages/:id`**: `GET /portal/threads`, `GET /portal/threads/{id}`, `POST /portal/threads`, `POST .../messages`, `POST .../read`. Thread list labeled by sender (DHE or the college) with unread counts. Thread view with replies and attachments (from Documents). On phones the list and thread are separate screens.

**`/portal/activity`**: `GET /portal/activity`, `POST .../withdraw`, `POST .../change-selection`.
- `ClaimTracker` on top, then a timeline of events (summary, ET time) with filters Claims, Offers, Profile.
- "Change my selection" and "Withdraw my claim" when allowed. Both need a reason (`withdrawReasons`) and a confirmation modal. Change selection also needs the new offer.

### Account
**`/portal/profile` My Profile**: `GET /portal/profile`, `PUT .../contact`, `POST .../address`, `POST .../corrections`.
- Sections Identity, School, Contact, Preferences, each with one Edit that opens `EditOffcanvas` with only its editable fields.
- Source label beside every read-only field. Pending correction notice per field. Completeness bar with hints.
- Address edits show "DHE will review this change".

**`/portal/family` Family Access**: `GET/POST/PUT/DELETE /portal/guardians`.
- List of guardians with status badges.
- Invite (offcanvas: email, relationship, three permission switches). Permissions as switches that save at once. Resend for Invited. Remove (confirmation modal) takes effect immediately.

**`/portal/notifications`**: `GET /portal/notifications`, `GET/PUT /portal/notification-preferences`. Notification list with read state and "Mark all as read". Preference grid (type × in-app, email, text): Deadline in-app is locked on, and text is disabled without a mobile number and opt-in. The reminder schedule is shown in plain words ("30, 14 and 3 days before the deadline, and on the day").

**`/portal/help`**: `GET /content/help_faq`, `GET /public/support`. Searchable FAQ accordion in the current language and a DHE contact card.

### Family view
**`/family/invite/:token` Accept invite**: `GET /family/invites/{token}`. Shows who invited them and the relationship. If signed out: "Create an account" (`POST /auth/family/register` with the token) or "Sign in". If signed in as a guardian: "Accept" (`POST .../accept`). Expired invites say so.

**`/family` Guardian home**: `GET /family/students`, `GET /family/students/{id}`.
- A student switcher when there is more than one student.
- Read-only: days left; offers (only if allowed); claim status and tracker (only if allowed); consent requests with "Give consent". Hidden sections say "Not shared with you".
- Nothing editable except consent.

**`/family/consent/:claimNumber`**: `GET` and `POST /family/consents/{claimNumber}`. The consent text and version, the claim's college, program and term, and an "I agree" checkbox with Give consent. Shows who gave it and when afterwards.

### Staff preview
**`/preview?token=`**: stores the token, loads `GET /auth/me`, then shows Home with `PreviewBanner`. Every write control is disabled, and the avatar menu shows only "Close preview".

---

## 12. Milestones

All milestones can be built now against the mocks. "Thursday" marks what the December 17 demo needs.

| # | Milestone | Size | Thursday | Done when |
|---|---|---|---|---|
| **P0** | Workspace, `@mmf/shared` (theme, types from section 8, API client), Vite app, ESLint, MSW with the auth handlers and fixtures, persona sign-in | 1 d | ✔ | `npm run dev` in mock mode signs in as each persona |
| **P1** | Shell: layout, navigation with counts, top bar, bottom tabs and More, display preferences, skip link, i18n scaffold | 1.5 d | ✔ | Every route in 7.2 opens a placeholder; keyboard check passes; no sideways scroll at 360px |
| **P2** | Shared components (5.3) with Vitest tests | 1 d | ✔ | Components render in a simple gallery page; tests pass |
| **P3** | Auth pages and route guards (7.3) | 1 d | ✔ | Each persona lands on the right page; Lin lands on Locked |
| **P4** | Linking pages | 1 d | ✔ | Jordan links with the fixture answers; three wrong sets lock |
| **P5** | Welcome and My Profile with corrections | 1.5 d | | Welcome flow and skip work; a correction shows a pending notice |
| **P6** | Home, My Offers, Offer detail, Compare | 2 d | ✔ | Maya's figures match 10.3; Compare highlights the lowest |
| **P7** | Explore (map and list) and Cost Planner | 1.5 d | stub | Map and list stay in sync; planner gap math matches 11 |
| **P8** | Claim wizard, Review, Confirmation, Activity, withdraw and change selection | 2.5 d | ✔ | Maya (fresh) claims Salem State end to end; consent block shows; tracker moves |
| **P9** | Family Access, Family view, Accept invite, consent | 1.5 d | consent | Ana's consent unblocks Maya's submit |
| **P10** | Checklist, Documents, Messages, Notifications, Help | 2 d | stub | Upload checks work; deadline in-app is locked on |
| **P11** | Translations (en, es first), right to left, accessibility pass with axe, Playwright demo script | 1.5 d | | No serious or critical axe issues at 360px and 1280px |
| **P12** | Switch each area to the live API as the backend delivers it (section 14) | 0.5 d per area | | Playwright passes in live mode |

Total about 18 days for one developer. For Thursday: P0 to P4, P6 and P8, plus the consent screen from P9, all in mock mode.

---

## 13. Definition of done

For every page or milestone:
1. `npm run lint`, `npm run build` and `npm test` pass for `student-portal` and `shared`.
2. The page uses only the section 8 contract, through RTK Query and `@mmf/shared`. No hard-coded data outside `src/mocks`.
3. Loading, empty and error states exist.
4. Checked at 360px and 1280px, with the keyboard only, and with high contrast on.
5. Every money value uses `MoneyText`; every time uses `DateText` (Eastern Time).
6. All text goes through i18n keys.
7. If the page needed a contract change, this file's section 8, the shared types and the mock handlers changed together, and the backend developer was told.

---

## 14. Switching to the live API

Do this per area as the backend finishes it (the backend tasks are B3 and B6 to B12 in `MASTER_PLAN.md`):
1. The backend confirms the endpoints in that area are deployed to the dev API and match section 8.
2. Run `npm run gen:api` to regenerate types from Swagger. Fix any compile errors and agree each difference with the backend; update section 8.
3. Set `VITE_API_MODE=live` and `VITE_API_BASE_URL`, and sign in with a seeded persona (persona buttons need `Demo:Enabled=true` on the API).
4. Run the Playwright demo script in live mode.
5. Keep the mock handlers. They stay the offline mode for demos, tests and new features.
