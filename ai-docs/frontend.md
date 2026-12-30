# Frontend

React 19 + TypeScript + Vite. Root: `client/`.

## Structure
| Path | Purpose |
|---|---|
| `src/main.tsx` | Entry; wraps app in `QueryClientProvider`; imports Plus Jakarta Sans (self-hosted) + `styles/theme.css`. |
| `src/App.tsx` | Router, `AuthProvider`, `ProtectedLayout` (auth guard only — chrome lives in `AppShell`), routes. |
| `src/navRoutes.ts` | **Single source for the sidebar items and topbar titles** — path, label, lucide icon, description, role gate. |
| `src/auth/AuthContext.tsx` | Auth state, login/logout, silent session restore. |
| `src/services/api.ts` | Typed Axios layer + auth interceptors (the only HTTP caller). |
| `src/types/index.ts` | Shared types mirroring API DTOs. |
| `src/pages/` | `DashboardPage`, `LoginPage`, `UploadPage`, `CandidatesPage`, `CandidateDetailPage`, `CandidateEvaluationReportPage`, `InterviewPage`, `JobsPage`, `AnalyticsPage`, `ConfigurationPage`, `UsersPage`, `AuditLogPage`, `UserGuidePage`, `ChangePasswordPage`. |
| `src/pages/configuration/` | The Configuration tabs: `JobOpeningsTab`, `OptionChipsTab`, `EmailSettingsTab`, `EmailDeliveryTab`, `SlackSettingsTab`. |
| `src/components/shell/` | App chrome: `AppShell` (layout + sidebar state, skip link, `<main>`), `SidebarNav`, `TopbarTitle`, **`UserMenu`** (topbar avatar → account menu). |
| `src/components/common/` | App-level primitives: **`Page`**, **`SectionCard`**, `PageHeader`, `Pagination`, `EmptyState`, `ConfirmModal`, **`Loading`** (`LoadingPanel`, `Skeleton*`), `Tabs` + `useTabs`, `Avatar`, `RowActions`, `PasswordInput`. |
| `src/components/ui/` | shadcn/Radix primitives, styled for Harbor: `button`, `badge`, `card`, `dialog`, `sheet`, `dropdown-menu`, `select`, `native-select`, `segmented`, `tabs`, `checkbox`, `input`, `textarea`, `tooltip`, `popover`, and the rest of the set. |
| `src/components/` | `BulkUploader`, `JsonImporter`, `drafts/DraftReviewWorkspace`, `CandidateForm`, `StatusTimeline`, `SearchableSelect`, `StatusBadge`, **`ThemeMenu`**, `ToastStack`, `RequireRole`, `NotificationBell`, `ReadOnlyCandidateProfile`, `EvaluationForm`. |
| `src/components/dashboard/` | Dashboard widgets: `DashboardHero`, `UpNextCard` (+ `upNextGroups.tsx`), `KpiStrip`, `KpiCard`, `kpiIcons`, `PipelineCard`, `TrendChart`, `ActiveJobOpeningsCard` (+ `jobOrder.ts`), `PipelineInsightsCard`, `CountBarChart`, `OfferMetricsCard`, `ActivityFeed` (+ `activityGroups.ts`). See the Dashboard section. |
| `src/utils/` | `statusColors.ts` (status → tone class); `chartColors.ts` (chart colors from status tokens + chrome read off the design tokens); `evaluationCriteria.ts` (interview-form catalog — keys match the backend); `skillColors.ts` (stable hash of a skill name → badge class); `jobStatus.ts` (job-opening lifecycle); `initials.ts`. |
| `src/styles/tokens.css` | **Design tokens — the single source of visual truth.** |
| `src/index.css` | The hand-written semantic component layer (cards, status badges, tables, kanban board, candidate profile) with no shadcn equivalent; imported into Tailwind's `legacy` layer by `styles/theme.css`, which sits below Tailwind's utilities so a utility still wins on a shadcn component. |
| `src/assets/brand-logo.png` | Brand badge artwork, imported by `BrandLogo`. `public/favicon.png` is the same art padded square. |
| `vite.config.ts` | Dev server host + `/api` proxy. |

## Design system (Harbor)

The UI follows the **Ajentica Harbor/Pulse** dashboard so the two products read
as one. `styles/tokens.css` holds the palette, radius/space/type scales and the
dark-mode overrides; `styles/theme.css` maps the `--color-*` namespace onto
those tokens so shadcn/Radix components (`components/ui/`) inherit the design
with no JSX change, then `index.css` adds the semantic class layer that pages
are written against for pieces with no shadcn equivalent.

- **Never hardcode a colour.** Reference a token. The `--ms-*` legacy aliases
  are **gone** — every reference was rewritten to the canonical token it already
  resolved to. Don't reintroduce a second vocabulary: a colour has one name.
- **Never hardcode a spacing value either.** `tokens.css` carries a 4px-based
  `--space-1…--space-10` scale plus `--card-pad`, `--stack-gap` and
  `--space-page`. Reach for a token, not a raw px value and not a Tailwind
  `m-*`/`p-*` utility.
- **Cards** are `--radius-card` (14px), 1px border, `--shadow-sm` at rest; hover
  changes the border. Depth comes from elevation (shadow), not a heavier border.
- **Icons are `lucide-react`**, size 16 (20 in a KPI chip), `strokeWidth` 1.5–1.75.
  Don't hand-roll SVGs or use emoji.
- **Semantic classes** to reach for before stacking Tailwind utilities:
  `.rg-content`, `.page-stack`, `.grid-2`/`.grid-3`/`.kpi-grid`, `.card-stack`,
  `.page-header`/`.page-eyebrow`, `.section-head`/`.section-title`,
  `.pulse-card` (+ `__head`/`__body`/`--flush`),
  `.metric-label`/`.metric-value`, `.table-wrap`/`.table-cards`/`.table-link`,
  `.row-actions`, `.badge-pill` + `.badge-success|warning|danger|info|neutral|accent|outline`,
  `.empty-state`, `.skeleton`, `.data-toolbar` (+ `__search`/`__field`/`__end`),
  `.search-field`, `.segmented`, `.page-bar`, `.admin-tabs`, `.avatar`/`.who-cell`,
  `.cat-chip`, `.alert-*-soft`, `.form-stack`/`.form-actions`/`.form-section`,
  `.list-row`, `.timeline`, `.token`.

### The page stack — the app's spacing rule

**A page is a vertical stack of sections separated by `--stack-gap`, and
`<Page>` is what applies it.** Every page's root element is `<Page>` (or, in a
tab, `TabPanel`, which is a stack too). Sections inside a page **must not** set
their own `mb-3`/`mb-4` to separate themselves from what follows.

This is load-bearing, not cosmetic. The gap used to live on `.rg-content` in
the shell, where it did nothing: every page returned a single wrapper element,
so `.rg-content` had exactly one flex child and there was never a second child
for the gap to fall between. Page headers sat flush against filter bars, filter
bars flush against tables, pagers flush against those — and pages compensated
with ad-hoc margins wherever someone noticed, which is why the rhythm differed
page to page. Putting the gap on the page's own root puts it where the siblings
actually are.

Corollary: **use `.grid-2`/`.grid-3`/`.kpi-grid`, not Bootstrap `Row`/`Col`,
for page-level layout.** `Row`'s negative gutter margins have to be cancelled by
matching padding on every child, and they made the gap between two cards
(`g-3`) a different number from the gap between the sections holding them
(`mb-4`). The grids take their `gap` from the same scale as the stack.

### States

`EmptyState` covers empty **and** error (`variant="error"`, which gets the
danger border and `role="alert"` — a failure rendered in the neutral empty
style reads as "there is genuinely nothing here", which is a different and
wrong message). Add `page` for a state that owns the whole screen.

A list that failed to load uses `common/LoadError` (title and **Try again**) on the query's
`isLoadingError`, checked **before** the empty state (#287). `isLoadingError` and not `isError`: when only
a refresh fails, the list from before stays.

For loading, **hold the shape of what is coming**: `SkeletonRows` for a
list/table, `SkeletonCards` for a tile grid, `Skeleton` for one block. The
spinner (`LoadingPanel`) is only for cases with no shape to preview — a route
resolving, or an action in flight.

### Unsaved work

A screen where work can be lost renders `common/UnsavedChangesGuard` with `when={dirty}` (#292). It asks before a
link, the back button and closing the tab. A control that takes the form away **without** a change of page (a tab, sign
out) goes through `useAskBeforeLeaving`. `useBlocker` underneath needs a data router: the app uses
`createBrowserRouter`, and `renderWithProviders` gives tests one. The router allows one guard at a time, so render
only one. Such a page must also keep its form when a background refresh fails: check `!data`, not `isError`.

The evaluation form also saves its draft 10 seconds after a change (`AUTOSAVE_MS`), without a toast: a note by the
buttons says "Saved just now". It stops when the server refuses (submitted, cancelled) and waits while "Other" has no
text. Saves run one at a time, in order.

### Mobile first — the house rule

Base rules describe the **phone**; `min-width` media queries enhance upward.
No `max-width` queries, and the phone is never the exception. Concretely:

- Base padding/gap is the tight one (12px), loosening at `≥576` and `≥768`.
- Touch targets are ≥44px in the base; the `≥768` block tightens them to the
  compact pointer scale (see `.nav-item-link`, `.app-sidebar__icon-btn`).
- **List tables use `.table-cards`**, which reflows each row into a labelled
  card in its base rules and restores table layout at `≥768`. Add
  `data-label="…"` to every `<td>`, `class="col-actions"` to the actions cell,
  and wrap that cell's buttons in `<span class="row-actions">`.
  **Do not reintroduce `d-none d-md-table-cell`** — it silently drops columns on
  small screens, which is what this replaced.
  **Never set a `height` on a `.table-cards` `<tr>`.** In card mode the row is
  `display: block`, so a height stops being a table-row minimum and becomes a
  hard box — which clips every labelled cell after the first inside
  `.table-wrap`'s overflow, hiding most of the record on a phone. Row height
  comes from the cells' padding.
- Modals (`components/ui/dialog.tsx`, Radix under the hood) are bottom sheets in
  the base: pinned to the viewport edges, `max-h-[92dvh]`, with the primary
  action full width and leading in the footer; the centred dialog returns at the
  `sm` breakpoint (`≥640`). `DialogBody` is the only part that scrolls, which is
  what keeps the header and footer pinned.
  **A `<form>` wrapping `DialogHeader`/`DialogBody`/`DialogFooter` needs
  `className="contents"`.** `DialogBody` scrolls via `flex-1 min-h-0`, and that
  only works on a *direct* flex child of `DialogContent`. A plain form in between
  is not a flex container, so the body stops scrolling, grows to its content and
  pushes Save and Cancel below the fold, with no scrollbar to show anything was
  cut off (issues #70, #81). `e2e/dialog-footer-visible.spec.ts` guards this.
  The same applies to `SheetBody` in `components/ui/sheet.tsx`.
  **A Cancel/Close button inside that form needs `type="button"`.** `Button` sets no default
  type, so a bare one is a submit button: it runs the form's `onSubmit` (a save, a toast) and then
  closes (issue #39). Only the real submit button should be `type="submit"`.
- **The pager's page-size control (`common/Pagination`) is a Radix `Select`, not a `NativeSelect`.** It sits at the bottom of the page, and a native option list is drawn by the browser, so it can hang past the window edge (issue #64). Radix draws the list in the page and flips it upward when there is no room below. Other plain lists stay native; see `ui/native-select.tsx`.
- Drawers (`components/ui/sheet.tsx`) follow the same shape as modals: a bottom
  sheet below `sm` (`inset-x-0 bottom-0 max-h-[92dvh]`, rounded top, rising from
  the bottom) and a full-height right-hand panel from `sm` up, default 28rem.
  `SheetFooter` carries `DialogFooter`'s phone rules (safe-area bottom padding,
  full-width actions). A full-width panel sliding in horizontally on a 390px
  screen reads as a page navigation, so people reach for the browser back
  button and it does not dismiss (issue #84); a sheet rising from the bottom
  sets no such expectation. **There is no `side` prop.** `left`/`top`/`bottom`
  were never used and are gone; the mobile navigation is a hand-rolled `<aside>`
  in `shell/SidebarNav`, not a Sheet. Call sites override the panel width with a
  **`sm:`-prefixed** class (`sm:w-[min(52rem,100vw)]`) so it does not fight the
  phone branch. `e2e/drawer-mobile.spec.ts` guards the geometry, and
  `e2e/drawer-forms.spec.ts` the four converted forms.
- **Which surface gets which.** Since #85 the four heavy forms are drawers: add /
  advance status (42rem), create / edit offer (42rem), the rubric editor (52rem) and
  the job opening editor (42rem). Everything else stays a centred dialog: the six
  `ConfirmModal` call sites (a destructive confirm should interrupt centrally, not
  slide in beside the page), the CV preview (a 76rem document viewer), and the short
  forms (offer decision, edit user, reset password, option chip editor). The split is
  weight, not taste: a drawer earns its keep when the form is long enough to want the
  room, or when the record behind it is worth keeping on screen.
- Verify at **360 / 430 / 768 / 1280** in both themes, checking for horizontal
  overflow.

### Accessibility notes worth keeping

- Status is never colour-alone: `.badge-pill` variants carry a leading glyph.
- **Focus** is one rule for everything focusable: a solid `--primary` outline on
  `:focus-visible` with a `--focus-ring` halo behind it. The previous 3px
  22%-alpha glow read as a soft halo rather than an outline and, being mostly
  transparent, took the contrast of whatever it sat on — which fails WCAG 2.2's
  3:1 focus-appearance requirement over the muted surfaces.
- `AppShell` renders a **skip link** to `#main-content` (the `<main>` wrapping
  the outlet), so a keyboard user isn't tabbed through the whole sidebar on
  every page.
- Skeletons are `aria-hidden` inside an `aria-busy` `role="status"` region, so a
  screen reader hears "busy" once rather than a wall of empty boxes.
- A fill that sits under white text uses `--primary-dark`, **not** `--primary`.
  `--primary` brightens in dark mode so it stays legible *as text*, which leaves
  white on top of it at ~2.2:1. The same reasoning drives `--kpi-ink` and
  `--eval-ink`, which flip the glyph to dark ink on bright dark-mode accents.
- Every token pairing was checked against WCAG AA; the tightest is `--muted` on
  `--surface-muted` (table headers) at 4.73:1. Re-check if you change them.

## Routing & layout (`App.tsx` + `components/shell/`)

- **Each page is its own download (#293).** Add a page to `pages/lazyPages.ts` and import it from there in `App.tsx`, not
  from its file. `shell/PageArea` shows a skeleton while it loads, and `PageError` with a **Reload** when it cannot, which
  happens in a tab left open across a deploy. Pointing at or focusing a sidebar item starts its download. Only the login
  and not-found pages are in the first download.
- `npm run analyze` builds and writes `test-results/bundle.html`, a map of what each file contains. The first download was
  1,696 kB before the split and 569 kB after it (487 and 186 kB compressed).
- `/login` → `LoginPage` (public, outside the shell).
- All other routes are children of `ProtectedLayout`, which is now **only the
  auth gate**: spinner while `loading`, redirect to `/login` (preserving `from`)
  when unauthenticated, redirect to `/change-password` when `mustChangePassword`,
  otherwise render `<AppShell />`.
- **`AppShell`** is the chrome: a collapsible **left sidebar** beside a scrolling
  main column whose header is a sticky topbar and whose body is
  `.rg-content > <Outlet />`.
  - *Sidebar* (`SidebarNav`) — 248px, collapsing to a 64px icon rail (persisted
    to `localStorage['rg-sidebar']`); an off-canvas drawer with a scrim below
    768px. Two zones: brand + collapse control, then the nav list from
    `navRoutes.ts`. **Nothing else.** The footer that held the theme toggle and
    the user card was removed — it carried no navigation, yet on the collapsed
    rail it was one of the first things the eye landed on.
  - *Topbar* (`TopbarTitle`) — the current route's icon, title and one-line
    description, prefix-matched so `/candidates/7` resolves to Candidates. The
    actions cluster holds **`ThemeMenu`**, `NotificationBell` and **`UserMenu`**
    (initials avatar + presence dot → name/email, role pills, Change password,
    Sign out). All three share `.topbar-btn` sizing and the `.menu-panel` /
    `.menu-item` dropdown shape, so they read as one set.
  - **All three are shadcn's `DropdownMenu`** (`components/ui/dropdown-menu.tsx`,
    built on Radix), which closes itself on `DropdownMenuItem` selection with
    no extra state needed. `NotificationBell` is the one exception: it keeps
    its own `open`/`setOpen` so it can close the panel itself before
    `navigate()`ing to a notification's link, not as a workaround for a
    dropdown that wouldn't otherwise close.
- **The topbar owns the page title**, so pages must not render their own `<h2>`
  heading. A heading that is *content* (a candidate's name) is fine, as is a
  `PageHeader` carrying a real title/description (the evaluation report).
- **A page's primary action shares the filter row — `.page-bar`.** Because the
  topbar owns the title, a page that only wants an action button used to render
  a `PageHeader` with no text: an empty 38px row plus a 24px stack gap, **62px
  of vertical space for one button**, directly above a filter bar with room to
  spare. `.page-bar` puts the two on one line — `<div class="page-bar">` with
  the `<search><div class="data-toolbar">` first and a `.page-bar__actions`
  after it. Measured, `/candidates` and `/configuration` went from 86px of dead
  space above their content to 24px.

  Mobile first: `.page-bar` is a column that becomes a row at `≥768`, so the
  action drops below the filters and goes full width on a phone.

  Keep the `data-toolbar` field max-widths **modest**. A flex line breaks on
  its items' *hypothetical* sizes (their flex-basis), not on how far they could
  shrink, so generous caps made the row wrap and strand "Referred only" alone
  on a second line once the action shared the row.

  `/users` keeps a plain `PageHeader` — it has no filter bar for the action to
  pair with, and a lone button above a table is a normal layout.

  **Actions do not belong in the topbar.** That was tried and reverted: putting
  them in the chrome makes a page-level action read as app-level and separates
  it from the content it acts on.
- **The page gutter is `--space-page` on all four sides, and the page is not
  capped or centred.** It used to be capped at `--content-max` (1536px) and
  centred, which meant that past that width the centring added margin *on top
  of* the padding: at 1920 the side gutters measured 92px against a 24px top,
  so the page read as inset left and right but not above. The topbar takes the
  same `--space-page`, so its title sits directly over the page's left edge.
  Prose is capped where prose actually is (`.page-header p`,
  `.section-description`, `.narrow-column`, `.detail-edit-column`) — a
  page-wide cap also squeezed tables and dashboards that had every reason to
  use the width.
- Adding a route means adding it to `navRoutes.ts` (label, lucide icon,
  description, `roles`) **and** to the `RequireRole` guard in `App.tsx`. The two
  are deliberately separate: `navRoutes` decides what is *shown*, `RequireRole`
  decides what is *reachable*, and a missing guard must never be covered for by
  a hidden nav item. `navRoutes.test.ts` covers the visibility side.
- **Candidate role/skill lookups** come from `getActiveRoleOptions`/`getActiveSkillOptions` (`/api/candidates/role-options` · `/skill-options`, `CanWriteCandidate`); `role-options` is server-scoped so a Recruiter only sees their assigned roles. `CandidateForm` **auto-selects** the role when the list has exactly one (a single-assigned recruiter). The **"Delete candidate"** button on `CandidateDetailPage` shows only for `isAdminOrAbove` (delete is Admin-only). The dashboard shows recruiter-only users a **role filter** (`Form.Select` of their assigned roles + "All") that feeds `getDashboard(roleId)` and the `['dashboard','scoped',roleId]` key.
- Routes: `/` → `DashboardPage` (landing for every role: `RequireRole`, sign-in and password change all send users here), `/user-guide` → `UserGuidePage` (every role, no `RequireRole`), `/jobs` → `JobsPage` (Admin+, `RequireRole`), `/candidates` + `/candidates/:id` (Recruiter+, `RequireRole`), `/upload` (Recruiter+), `/interviews/:id` → `InterviewPage` (all roles), `/shared/candidates/:id/evaluations` → `SharedEvaluationsPage` (all roles, no `RequireRole`: access is an active grant the server checks), `/configuration` (Admin+), `/users` (SuperAdmin), `/change-password`. The **Dashboard** nav link (`to="/" end`) is first and visible to all roles; the **Candidates/Upload** links show only for `canWriteCandidates`. So an **Interviewer** (bottom of the hierarchy: `useAuth().isInterviewerOnly`) sees Dashboard and the user guide, plus the interview pages they're linked to. The **topbar** hosts a **`NotificationBell`** (all roles). Nav visibility is driven by `navRoutes.ts`, not by inline conditionals.

## Data fetching (TanStack Query)
- **Keys live in `src/queryKeys.ts`** (#288); the arrays in this file are what they contain. Reads: `useQuery` with array keys : `['dashboard']`, `['candidates', { search, status, page }]`, `['candidate', id]`, `['status-options']`, `['status-options', 'initial']`, `['status-options', 'next', id]`, `['notifications']` (60s `refetchInterval`), `['my-interviews']`, `['assignable-users']`, `['interview', id]`. Use `keepPreviousData` for paged lists.
- **When a session ends (#281):** `services/session.ts` runs every handler registered with `onSessionEnd`: on sign-out, before a sign-in, when the session cannot be renewed, and when a refresh returns someone else. `queryClient.ts` clears the cache and `signalr.ts` stops the live connection there. Register anything new that keeps one person's data in memory.
- Writes: `useMutation`; on success invalidate keys — e.g. after create/delete/status change, `invalidateQueries({ queryKey: ['candidates'] })` and/or `['candidate', id]`.
- All calls go through `services/api.ts` functions; never call Axios in a component.

## Maintenance mode (`src/maintenance/`)
- `AppShell` polls `['maintenance']` every 30 seconds, shows `MaintenanceBanner` under the top bar and provides `ReadOnlyContext`. A write refused with the maintenance 503 refetches it at once (`queryClient.ts`), so a stale tab catches up on its first attempt.
- **Mark every button that writes, or that opens a form which only writes, with `write`:** `<Button write>` and `<RowAction write>` are disabled while it is on. `ConfirmModal` always is, unless `write={false}` (the "Leave without saving?" question). Anything that is not one of those (drag and drop, a shortcut, a raw `<button>`) checks `useReadOnly()`.
- The switch is Configuration > Maintenance (`MaintenanceTab`), whose own buttons are deliberately not `write`. Evaluation autosave waits until maintenance is over, then saves what was typed.
- Show a failed write with `serverErrorMessage(err, fallback)`, never `err.response.data` itself: the refusal is an object, and React cannot render one.

## `services/api.ts`
- Axios instance: `baseURL = '/api'` (same-origin → Vite proxies to backend), `withCredentials: true`.
- **Auth interceptors**: attach in-memory access token on requests; on 401, do a single silent `/auth/refresh` and replay the request, else redirect to `/login`. See [auth.md](auth.md).
- One exported, typed function per endpoint: `getDashboard`, `uploadCV`, `getCandidates`, `getCandidate`, `getStatusOptions`, `getInitialStatusOptions`, `getNextStatusOptions`, `createCandidate`, `updateCandidate`, `addStatus`, `deleteCandidate`, `downloadCvFile`, `previewCvFile`, `getRoleOptions`/`createRoleOption`/`updateRoleOption`/`deleteRoleOption`, `getSkillOptions`/`createSkillOption`/`updateSkillOption`/`deleteSkillOption`, `getAssignableUsers`, `getMyInterviews`, `getInterview`, `saveEvaluation`, `getNotifications`/`markNotificationRead`/`markAllNotificationsRead`, `login`, `logout`, `refreshSession`. (`getCandidateRoles` from the prior free-text role feature remains but is unused by the forms.)
- **Authenticated file download**: `downloadCvFile` fetches the CV as a blob (so the bearer token is sent) and triggers a browser save — a plain `<a href>` can't carry the token.

## Key flows
- **Upload** (`UploadPage`, two tabs):
  - **Upload & Intake** (`BulkUploader`, Admin and Recruiter): a required **Job Opening** select (`getActiveRoleOptions`, filtered to open/closing-soon via `utils/jobStatus.ts`) gates the dropzone — it stays disabled until one is chosen. Drop multiple PDFs/`.docx` → each posts to `/cvupload` with that `roleAppliedOptionId`, which parses it and saves a **Pending `CandidateDraft`** on the server. A 400 (no/closed/unassigned job opening) or a 409 from `/cvupload` (identical CV already uploaded) shows in the queue, the 409 as a **Duplicate** badge and a "Skipped N duplicate CVs" warning, separate from parse failures. When at least one draft is staged, the page shows an "Open Review Workspace" banner.
  - **Review Staging Workspace** (`drafts/DraftReviewWorkspace`, Admin and Recruiter): lists drafts from `/candidate-drafts` (scoped server-side to a Recruiter's own uploads plus any draft for a job opening they're assigned to), edits them, and approves (`/candidate-drafts/{id}/approve`, creates the candidate at status Uploaded), saves, or discards them, one at a time or in bulk. An email that already belongs to a candidate shows a warning with **Approve anyway** (`allowDuplicate`), and a bulk approval lists every skipped draft with its reason above the queue (#269). Opening another draft with unsaved changes asks first, and a refresh or filter never replaces them; the page-wide shortcuts pause while typing or with a dialog open (`utils/shortcutTarget.ts`, #286). Discarding, and approving several at once, go through a `ConfirmModal` with the count (#294). Input lengths come from `utils/candidateFieldLimits.ts`, which mirrors the server's `CandidateFieldLimits`: change both together. The candidate edit forms and `AddStatusModal` use the same limits (#270). On the **Discarded** tab the footer button becomes **Delete Draft** and the bulk bar offers **Delete Selected** (only when every selected draft is discarded); both go through a `ConfirmModal` and call `DELETE /candidate-drafts/{id}` / `POST /candidate-drafts/bulk-delete`, which remove the draft permanently. **Relevant Experience follows the roles** (`POST /candidate-drafts/estimate-experience`, debounced): when a role is added, removed or its dates retyped, the field updates to the server estimate, but only while it still equals the estimate of the roles before the edit, so a value the reviewer picked by hand (including after a reload) is left alone. Retyping a role's dates clears its parsed `startMonth`/`endMonth` so the server reads the new text. `CandidateForm` (with the initial-status dropdown and the duplicate-email "save anyway / open existing" flow) is no longer used on this page.
  - **JSON + CVs** (`JsonImporter`, Admin and Super Admin only; the switch renders only for `useAuth().isAdminOrAbove`): a required **default Job Opening** select (same open/closing-soon filter as `BulkUploader`) and a "Download JSON template" button (`downloadImportTemplate`) and one dropzone for a `.json` file plus its CVs. `utils/importManifest.ts` strips comments, accepts `{ candidates: [...] }`, a bare list or one object, and pairs entries with CVs by `cvFileName`, showing a pre-check table (errors skip a row; warnings don't). "Import N candidates" stays disabled until a job opening is chosen, then posts each valid row with `importJsonCandidate` to `/candidate-import`, one at a time, and hands the drafts to the same "Open Review Workspace" banner. See [specs/json-candidate-import.md](specs/json-candidate-import.md).
- **List** (`CandidatesPage`): paged table with **URL-synced filters** (`useSearchParams` — bookmarkable, survive refresh; a **Clear filters** link resets them): search by name/email/**phone**, database-backed status filter, **role filter** (job opening — `GET /candidates/role-filter-options`, includes inactive roles labelled "(inactive)"; scoped: Admin+ see all roles, a Recruiter sees their assigned roles), **skills multi-select** (ANY-of, active skills via `getActiveSkillOptions`), and a **Referred only** toggle. **Sortable headers** (Name/Status/Added → `sort`+`dir` params, default Added desc; click flips direction with a ▲/▼ indicator). Per-row delete (confirm modal, Admin+ only). Responsive: columns hide progressively on small screens (email shown under the name on mobile).
- **Detail** (`CandidateDetailPage`): **read-only by default** — a `.page-header` (avatar, name, role, `StatusBadge`) with **Edit** / **Evaluation report** / **Delete** actions. **Read mode** is `.detail-grid.detail-grid--panels` (5/7 at `≥992`, stacked below). `--panels` makes the two columns **share one bounded height** so their bottoms line up, with each column's dominant card (`.detail-scroll` — the profile, and the status history) scrolling its own **body** while its header stays pinned; otherwise a long timeline stretched the page and left the profile beside a column of whitespace. The cap is `min(max(--detail-panel-min, viewport - chrome), viewport - topbar - 1rem)`: at least **`--detail-panel-min` (760px)** so a short window can't squeeze the panels down to something unreadable (derived from the viewport alone, a 720px-tall laptop produced 480px), but **never taller than the viewport**, since a panel taller than the screen means scrolling the page *and* the panel. `--detail-panel-min` is the comfort dial. It is a *cap*, not a height, so two short columns still size to their content. The plain `.detail-grid` (no `--panels`) is what `InterviewPage` uses, where the evaluation form must grow freely. Contents: `ReadOnlyCandidateProfile` + `CvFilesCard` on the left, and **"Status history"** on the right. Advancing the pipeline is an **`AddStatusModal`** opened from an "Add status" button in that card's header (writers only), not a form sitting permanently open: the form is used occasionally, it grows to five fields when "Interview Scheduled" is picked, and leaving it open pushed the history — the thing you came to read — down the page on every visit. Since #85 it is a **drawer** (`Sheet` at `sm:w-[min(42rem,100vw)]`), a bottom sheet on a phone. The `Sheet` lives *inside* `AddStatusModal` rather than in the caller so one `<form className="contents">` can wrap `SheetHeader`, `SheetBody` and `SheetFooter`, which is what puts Save in the pinned footer while still submitting the form; that `contents` class is load-bearing (see the modal note above). Opened from the history drawer's "Advance Stage", that drawer closes and **returns** when the status drawer does, on save and on cancel, so the reader keeps their place in the timeline. Opened from the page header it returns to nothing, which is why `CandidateDetailPage` tracks the origin with a flag instead of reopening unconditionally. Dismissing resets the draft. `ReadOnlyCandidateProfile` is passed **`showCvFiles={false}`** here: it has its own CV list, and rendering it alongside `CvFilesCard` listed every file **twice**, in two designs, each with its own Preview and Download. The interview page, which has no second card, keeps the list (the prop defaults to `true`). **Edit** (shown only when `canWriteCandidates && !roleClosed`) switches to a **focused single-column form** (`.detail-edit-column`, capped at 860px) with `ProfileEditor` + `CvFilesCard`, and **hides the Status panel**; Save or Cancel returns to the read view with refreshed data. Delete is a confirm modal (Admin+); the Evaluation report link goes to `/candidates/:id/evaluations`.
- **Report criteria (#190):** `CandidateEvaluationReport.criteria` names the criteria the ratings were given on. `EvaluationReportBody` turns it into a rubric-shaped object for `EvaluationReadOnly` and labels the "Average by criterion" table from it in the order the server gives (the built-in sections only when `criteria` is empty or absent, as on an older server). `EvaluationReadOnly` also lists any rated or commented key that its sections do not know under an **Other criteria** group, labelled by the key, so a rating never disappears when the rubric or the candidate's opening changes after scoring. This also covers `InterviewPage`. The labels are the rubric as it is now, not a snapshot taken at submit time (#165).
- **Evaluation report** (`CandidateEvaluationReportPage`, route `/candidates/:id/evaluations`, Recruiter+): fetches `getCandidateEvaluationReport(id)` and shows a summary panel (interviewer count, average overall, recommendation tally, per-criterion averages ordered by `EVALUATION_SECTIONS`) then every interviewer's full rubric grouped by interview, reusing `EvaluationReadOnly`. Has a **Print** button (`window.print()`, `d-print-none` chrome) and an empty state when no evaluations are submitted yet.

Both the upload `CandidateForm` and the detail `ProfileEditor` include **GitHub URL**, **Portfolio website**, a **Role applied for** single-select and a **Skills** multi-select (both `components/SearchableSelect.tsx`, fed by `['config','roles']` / `['config','skills']` — configured values only, **not creatable** from the candidate form), and a **"This candidate has been referred"** checkbox revealing Reference name\* / email\* / Employee ID. Forms validate required full name + email format client-side (mirrored server-side); the legacy free-text role datalist was replaced by the configured role select.

### My interviews (`pages/MyInterviewsPage.tsx`, route `/my-interviews`, #203)

Every role, in the sidebar's Overview group. Tabs (Upcoming, Awaiting evaluation, Submitted, Cancelled, each labelled with its count from the server), a candidate-name search and the shared `Pagination`, all held in the URL (`tab`, `q`, `page`, `pageSize`) through `useTabs` and the search params. It reads `GET /api/interviews/mine/history` (`getMyInterviewHistory`); rows link to `/interviews/{id}` and a submitted row shows the recommendation and rating the user gave. It only ever shows the signed-in user's own assignments, so it needs no role gate.

### User guide (`pages/UserGuidePage.tsx`, route `/user-guide`)
`useQuery(['user-guide'], getUserGuide)` fetches `{ edition, label, chapters }` from
`GET /api/user-guide`, already cut to the caller's role on the server — the frontend never decides
what to hide. Each chapter is Markdown, rendered by `components/userGuide/GuideMarkdown.tsx`
(`react-markdown` + `remark-gfm`) mapped onto the app's own Tailwind tokens rather than an embedded
stylesheet. `utils/slugify.ts` gives headings GitHub-compatible ids so the guide's own pre-existing
cross-reference links (e.g. `[2.2](#22-your-dashboard)`) resolve; a link to a chapter outside the
reader's edition renders as plain text instead of a dead anchor. A contents rail (desktop: sticky
sidebar; mobile: an accordion) is built from the same headings. Print / Save as PDF calls
`window.print()`; print CSS in `index.css` restarts each chapter on its own page. See
[specs/in-app-user-guide.md](specs/in-app-user-guide.md).

### Dashboard (`pages/DashboardPage.tsx`, route `/`)
**Action-first and mobile-first** (RG-134). Top to bottom: what needs you today, the pipeline
figures, pipeline health, open roles, then the owner-scoped "My pipeline" block. Signed-off mockup
screenshots: branch `assets/dashboard-redesign-mockups`, `docs/mockups/dashboard-redesign/`.

**One `useQuery` per section**, every one under the `['dashboard']` key (plus the shared
`['my-interviews']` and `['notifications']`), all with `staleTime: 60s`. A status change elsewhere
invalidates `['dashboard']`, and the hero's refresh control invalidates all three keys. Org-wide
queries render **for every role**: `['dashboard','kpis']`, `['dashboard','status-breakdown']`,
`['dashboard','trend',days]` (plus `['dashboard','trend',30]` for the sparkline),
`['dashboard','trend-summary',days]`, `['dashboard','job-openings']`. The owner-scoped
`['dashboard','scoped',roleId|'all']` and `['dashboard','offer-metrics']` are
`enabled: canWriteCandidates`.

Layout uses `.dash-row` (one column, `5fr / 7fr` from 1200px) and `.dash-pair` (two columns on a
tablet, stacked again beside the activity feed on a desktop). On a phone the KPI tiles and open
roles are `.snap-strip`s: sideways scroll-snap strips that bleed to the page edge so the next item
peeks in (keyboard-scrollable: `tabIndex` + label). All dashboard CSS is in the "Dashboard layout
(RG-134)" block of `index.css`, `min-width` queries only.

| Section | Component | Notes |
|---|---|---|
| Hero | `DashboardHero` | Date, **"Updated Xm ago" refresh** (`.dash-refresh`), greeting, a lede built from your own work, task chips (`.hero-chip-row--scroll`: one sideways row on a phone). Chips are strictly *your* outstanding work; don't add pipeline statistics. "N evaluations to complete" counts `awaitingEvaluation()` (past, not submitted), the same set as Up next. Candidates / Upload CVs buttons: a row under the greeting on a phone (sharing the width), beside it from 768px. There is no floating Upload CVs button: it covered the cards as they scrolled past (issue #168). |
| Up next | `UpNextCard` (+ `upNextGroups.tsx`) | Replaces My interviews and Upcoming interviews. **Mine** (`['my-interviews']`): an "Awaiting evaluation" group (past, not submitted, links `/interviews/:id`), then upcoming by day (Today / Tomorrow / weekday), "in 1h 20m" highlighted today, eval-state badge. Submitted past interviews drop out. **Team** = `scoped.upcomingInterviews` (links `/candidates/:id`); the toggle only exists when the page passes `team` (writers). Shows 5 rows, then "Show all". Empty = one `.slim-empty` line. |
| KPI tiles | `KpiStrip` → `KpiCard` | Six tiles; phone strip with dots, 3 x 2 from 768px (stays 3 x 2 beside Up next on desktop). `KpiCard` takes `delta` (▲/▼ glyph + number + label, `goodWhenUp` tints a rise green; the link name says "up 3 vs last week") and `spark` (14 daily bars, this week highlighted). Figures count up via `hooks/useCountUp` (off under reduced motion; the real figure is in an `sr-only` span). |
| Pipeline | `PipelineCard` | Replaces the donut (72 of 82 at Uploaded made every other slice a sliver). 100% stacked `.pipeline-bar` (segments use the `.status--*` tones via `getStatusClass`, pointer shortcut, out of tab order) plus `.stage-row`s with count and share. **All / Active** hides the `uploaded` tone and recomputes shares. First 5 rows, then "Show all N stages". |
| Applications | `TrendChart` | Daily **bars**, not an area curve (most days are 0 or 1). Headline = `summary.total` + "▲N vs prior N days" from `getApplicationsSummary`. Tap or arrow through bars (roving tabindex) to read a day; the busiest day starts selected. Keyed by range so the selection resets. |
| Open roles | `ActiveJobOpeningsCard` (+ `jobOrder.ts`) | Replaces the seven-column table. Cards (`.job-tile`): JOB-00n, priority badge, title, location / department **only when set**, closing date (+ "Nd left" within 7 days), applicants bar relative to the busiest role. Sorted soonest to close (`sortByClosing`), first 6. Writers: tile → `/candidates?role=<id>`, "View all" → `/jobs`. |
| Insights | `PipelineInsightsCard` | Roles / Skills switch around the existing `CountBarChart` (recharts). |
| Offers | `OfferMetricsCard` | Offers made / Accepted / Hired steps plus the acceptance bar; hidden when `totalOffers` is 0. |
| Activity | `ActivityFeed` (+ `activityGroups.ts`) | Grouped by day; back-to-back changes to one candidate fold into one run ("Offer Extended → Offer Accepted", "8 changes" expands). Shows 5 runs, then "Show more". "View all" → `/audit` for Admin+, else `/candidates`. |

**Role behaviour.** Interviewers see the org-wide figures with **no drill-through** (tiles, stages
and role cards render as plain figures), no Team toggle, no My pipeline, no floating button.
Recruiters get the role filter (`['role-options','active']`). **Only link a figure when the
destination reproduces it exactly** (the KPI buckets resolve through `CandidateBuckets` on the API;
`CandidatesPage` shows an arriving bucket as a removable `.filter-chip`).

Charts are added under **`recharts`** (the only chart dependency; today only `CountBarChart`). New
chart chrome/colors go through `chartColors.ts`, not hardcoded hex; status-coloured graphics use the
`.status--*` CSS tones directly.

### Interviews, evaluations & notifications
- **No job opening to file against (`components/common/NoJobOpeningNotice.tsx`, issue #169):** a CV is always filed against a job opening, and `GET /api/candidates/role-options` is **scoped** (Admin+ get every active opening, a Recruiter only the ones they are assigned to). A Recruiter assigned to none therefore had an empty dropdown and an inert dropzone reading "Choose a job opening first", with nothing saying why or what to do. The notice now replaces the dropzone on `BulkUploader`, and appears beside the field on `JsonImporter`, `CandidateForm` and `drafts/DraftReviewWorkspace` (`compact`), which share the same dead end. Wording is **split by role**, because the rule is that a Recruiter without an assignment cannot upload while an Admin always can: telling an Admin to "ask an admin" would state the opposite, so for them an empty list reads as "there are no open job openings". It reads role via `useOptionalAuth()`, not `useAuth()`, so the leaf still renders outside a provider (falling back to the narrower Recruiter wording) rather than throwing. Every surface gates the notice on the query having **settled** (`isSuccess`), since an empty list mid-flight is not evidence of anything and would otherwise flash on each load, and on `!busy` in `BulkUploader`, whose upload-progress panel shares that slot. Three cases are distinguished rather than collapsed: **unassigned**, **expired** (`GetAssignedRolesAsync` filters on `IsActive` only, so a Recruiter assigned solely to an opening past its end date still has one, and the remedy is extending the date, not requesting an assignment), and **failed to load** (which otherwise left exactly the silent dead end the notice exists to remove, so it offers a retry). `utils/jobOpenings.ts` holds the one `offerableJobOpenings` filter, applied by all four surfaces so none of them offers an expired opening the server would reject on save.
- **Scheduling:** in `CandidateDetailPage`'s `AddStatusModal`, choosing **Interview Scheduled** reveals a required **Interviewers** `SearchableMultiSelect` (options from `['assignable-users']`); the payload adds `interviewerUserIds`, and success invalidates `['notifications']` + `['my-interviews']`.
- **Notification bell (`components/NotificationBell.tsx`, topbar):** `['notifications']` query with a 60s `refetchInterval`; unread badge; dropdown of the latest ~15; clicking marks read (mutation) and navigates to the item's `linkUrl`; "Mark all read".
  The panel is a Radix menu, so everything to act on or read in it is a `DropdownMenuItem` (#289): the arrow keys skip anything else, and Tab does not move inside a menu. A row starts with a hidden "Unread:".
- **Dashboard "Up next" (`components/dashboard/UpNextCard.tsx`):** the "Mine" view of `['my-interviews']`: past interviews still owing your evaluation first ("Awaiting evaluation"), then upcoming ones by day, each with an evaluation-state badge (Pending/Draft/Submitted); rows link to `/interviews/:id`. See the Dashboard section.
- **Interview page (`pages/InterviewPage.tsx`, `/interviews/:id`):** a **hero header card** (candidate **initials avatar + name + Role Applied For + interview type tags**, calendar chip with a relative badge Today/Tomorrow/In N days/Completed, interviewer avatar pills) above two columns with a staggered `.anim-fade-up` entry — left `ReadOnlyCandidateProfile` (non-editable card; **header** = "Current position" (renamed from the ungrammatical "Position on Last Organization") + LinkedIn/GitHub/Portfolio icon links + status pill, no name/avatar; **body** = email/phone/**Relevant Experience** detail tiles, colorful skill badges via `utils/skillColors.ts`, an **extendable Summary** (Show more/less), and CV files as `.cv-file-item` tiles with Preview (`variant="outline"`) + `.btn-cv-download` reusing `previewCvFile`/`downloadCvFile`); right `EvaluationForm` driven by `utils/evaluationCriteria.ts`. **`.btn-cv-download` is no longer the hardcoded yellow fill with the looping icon bounce** — the colour was a literal rather than a token, yellow is the app's *warning* hue so the safest action on the panel wore the colour meaning "careful", and it made Download louder than Preview, which is the action a reviewer wants first. It is now the same secondary control as its Preview sibling. The hero drops the redundant "Interview" eyebrow (the topbar says it), puts the role and type tags on one meta line, and folds the schedule chip + interviewers into one right-hand `.interview-hero__aside` — they were two rows with a divider between, spending a third of the hero on what is usually one avatar pill (116px tall now, was ~230px). The grid is **`.detail-grid.detail-grid--panels.interview-grid`**: `--panels` supplies the equal-height / internal-scroll mechanics (shared with the candidate detail page), and `.interview-grid` overrides `--detail-panel-max` to exactly the viewport below the topbar and pins **both** columns `position: sticky`. The 760px floor is deliberately dropped here — a column taller than the space under the topbar hangs past the fold, which is what capping only the evaluation card left behind. The result is a fixed two-panel workspace: the candidate profile (`className="detail-scroll"`) scrolls on the left, the rubric on the right, and the two cards are the same height with their bottoms aligned. Inside it only the rubric scrolls (`.eval-form-card__scroll`) — the progress bar and the Submit / Save draft actions stay put, where before the card ran ~2500px and Submit was a screen below the last criterion. **Note the class is `eval-form-card`, not `eval-card`: `.eval-card` is already the per-interviewer summary tile in the status timeline, and reusing it silently inherited its `align-items:center` and padding.** Desktop only — a bounded scroll area nested in a scrolling page is worse than a long page on a phone. The recruiter's notes are folded **into** the evaluation card as an `.eval-briefing` band above the progress bar (passed to `EvaluationForm` as a `briefing` node, so the form need not know what the briefing is). They are instructions *for that form*, so they belong to the same object; as their own card they cost a whole surface plus a gap to show one line, and as an `alert-info-soft` before that they were the loudest thing on a page whose subject is the candidate. Being outside the scroll region they stay readable the whole way down the twelve criteria. The evaluation column is therefore exactly one card. The interviewer pills keep an inline "Interviewer(s)" label — the pills are meaningless without it, but it does not warrant a band of its own. the recruiter's notes render as a quiet **`.notes-card`**, not an `alert-info-soft` — as a tinted alert a one-line note was the loudest thing on a page whose subject is the candidate. In the rubric, each criterion's label column is capped (`--eval-label-w`) so the 1–5 scale sits a short, **constant** distance from every label: the row was `justify-content: space-between`, which parked the pills ~400px away against the panel's right edge and made rating twelve criteria twelve trips across the card. The comment field spans label + scale, and the panel header wraps so the "n/3 rated" chip drops below the title on a phone rather than squeezing it. Sections A–D are **independent collapsible accent panels** (`.eval-panel--a|b|c|d`, plain `useState` + `aria-expanded`, per-section icon + live `n/3 rated · avg` summary, rotating chevron); ratings use a **segmented 1–5 pill group** (click again to clear, `aria-pressed`); a top progress bar tracks `Rated X of 12`; general assessment / recommendation / overall rating live in a static "Summary & recommendation" panel. Recommendation options are `Recommended/Hold/Reject/Other`; picking **Other** reveals a required "Please specify" text box (blocks Submit until filled). **Save draft** any time (never gated); **Submit is gated** — all 12 criterion ratings, a final recommendation, and an overall rating are required (red `*` indicators; a failed attempt sets `showErrors`, flags the empty groups via `.rating-group--invalid`, and toasts what's missing before the confirm modal opens). **Submit** confirms via modal then locks (server returns 409 after). Read-only/submitted views reuse the panels with **filled-dot rating scales**. Admin+ also see other interviewers' evaluations read-only in an accordion. A 404 (not assigned / not admin) renders a friendly "not available" message. All animations respect `prefers-reduced-motion`.
- **Status timeline interviewer links (`components/StatusTimeline.tsx`):** the "Interview Scheduled" entry shows its interviewers as **`.interviewer-pill` avatar pills** (initials + name), each a `<Link>` to `/interviews/{interviewId}`, plus the interview's **type tags** as `skillColorClass`-colored badges (from the entry's `interviewTags`). The **schedule form** (`CandidateDetailPage`'s `AddStatusModal`) adds an optional **Interview types** `SearchableMultiSelect` (from `getActiveInterviewTypes`) above the interviewers select. Timeline **dots** carry a soft `--status-tint` ring so they read distinctly from the tinted status badge. Comments render with `white-space: pre-line` (so the appended evaluation summary's line breaks show). An **"Interview Completed"** entry renders its `evaluationSummaries` as **cards** (initials avatar, interviewer name, overall-rating dots, a recommendation `status-badge` colored by outcome — Recommended/Hold/Reject/Other → success/intake/reject/muted, submitted date); Admin+ additionally get a **"View full evaluations →"** link to `/interviews/{id}` (gated by the `canViewEvaluations` prop = `isAdminOrAbove`). `cleanComment` strips any legacy baked-in "— Interview evaluations —" text so only the human comment shows above the cards.
- **Interviewer pills are links only where the interview page opens (#198):** `StatusTimeline` makes a pill a `<Link>` only when `canViewEvaluations` (Admin+) is set or the pill is the signed-in user's own (`currentUserId`, from `useAuth().user.id`). Anyone else gets plain text, because `GET /api/interviews/{id}` answers 404 to a viewer who is neither assigned nor Admin+. `RequireRole` shows a "You don't have access to that page." toast once when it redirects to the Dashboard. The booker's "Interview moved" and "Interview cancelled" notifications (`InterviewService.NotifyBookerAsync`) carry the candidate link only while the booker can still open that candidate (active Admin+, or a Recruiter who owns it or is assigned to its opening); otherwise they are sent without a link.
- **Interview page notes:** scheduling with "Notes for interviewers" text (the relabeled optional comment on the Interview Scheduled add-status form) stores it as the scheduled entry's comment; `InterviewPage` shows it as a **"Notes from the recruiter"** info card above the candidate profile (`InterviewDetail.notes`). Booking **another round** from Interview Completed reuses the same add-status flow (the `8 → 3` transition surfaces Interview Scheduled as a next option). That is not the same thing as **moving** an existing booking, which is the Reschedule action below.
- **Cancelled interview (#189):** when `InterviewDetail.status` is `Cancelled`, `InterviewPage` shows a read-only panel ("This interview was cancelled. No evaluation is needed.") instead of `EvaluationForm`, and the date chip drops its relative label, so a past cancelled interview is never "Completed" and a future one is never "Today"/"In N days". The Cancelled badge stays. The server also refuses any save (409) and reports `canEvaluate: false`, so the page is not the only guard.
- **Reschedule & cancel (issue #173):** a live **Interview Scheduled** entry in `StatusTimeline` carries **Reschedule** and **Cancel interview** buttons when the new `canManageInterview` prop is true (`CandidateDetailPage` passes its existing `canWrite = canWriteCandidates && !roleClosed`, so a closed role hides both) and `entry.interviewStatus === 'Scheduled'`. The headline date reads **`entry.interviewScheduledAt ?? entry.interviewAt`** — `interviewAt` is the honest record of what was first booked, so rendering it alone is what used to leave a moved interview showing the stale date. A moved booking adds a muted "Rescheduled from … by …" sub-line from `interviewEvents`; a cancelled one strikes the date through, shows a `Cancelled` badge and the reason, and offers no actions. `InterviewPage`'s hero repeats the two actions for Admin+ and shows a read-only `Cancelled` badge to everyone else. `UpNextCard` gets **no** write affordance (it is a dense scan list of whole-row links); cancelled interviews are filtered out server-side instead.
- **`components/RescheduleInterviewModal.tsx`** is a new sheet, **not** a second mode of `AddStatusModal`: that modal's whole contract is "choose the candidate's next status", with the status dropdown and the `requiresComment` / `requiresTaskDetails` / `requiresSubmissionUrl` rules hanging off it, and an interview edit shares four fields and none of that logic. It prefills from `['interview-schedule', id]` (`getInterviewSchedule`), reuses `Sheet` / `DatePicker withTime` / `NativeSelect` / `SearchableMultiSelect` / the `Req` marker, warns before dropping an interviewer (their draft notes go with them), and blocks itself when `hasSubmittedEvaluation`. `DURATION_OPTIONS` moved to `lib/interviewOptions.ts` so the two forms cannot drift. **Cancel** is `components/CancelInterviewModal.tsx`, reusing `common/ConfirmModal` with a required-reason `Textarea` as its body.
- **Invalidation:** a reschedule invalidates `['candidates']`, `['candidate', id]`, `['notifications']`, `['my-interviews']`, `['dashboard']`, `['interview', id]` and `['interview-schedule', id]`. It deliberately **omits** `['status-options','next', id]` because moving a booking is not a status change; a **cancel adds** that key, because there the candidate really does move to Call for Interview.
- **A draft can always be saved (#191, `EvaluationForm`):** the payload carries only the keys of the rubric on screen, so a stale key (an Admin edited the rubric, or the candidate's opening changed after the draft was saved) is dropped and the next save clears it from the stored draft instead of being refused as "Unknown criterion". The form never shows the built-in criteria while the real rubric loads: a loading panel first, then the form; a 404 (no rubric exists at all, which is what the server validates against too) keeps the built-in criteria; any other failure shows an error panel with **Retry** and no form (the rubric query has `retry: false`). A failed save toasts the **server's message** (`serverErrorMessage`: a `{message}` or plain-text body), with "Could not save the evaluation." only as the fallback.
- **Peer evaluations:** `InterviewPage` renders an **"Other interviewers' evaluations"** accordion when `InterviewDetail.allEvaluations` is present (filtering the caller out). The backend only populates that list for Admin+, or for an assigned interviewer **after they submit & lock their own** (peers' submitted evaluations only) — so a peer can't preview colleagues before forming their own view.

### Sharing evaluations (epic #182, phase 3 = #185)
- **Entry point:** `components/ShareEvaluationsControl.tsx` renders the **Share evaluations** button and owns the drawer it opens. It renders **nothing** unless `useAuth().canWriteCandidates` (an Interviewer would get 403 from the endpoints). It sits beside **Evaluation report** in `CandidateDetailPage`, and with `showSummary` in the `EvaluationReportDrawer` header and the `CandidateEvaluationReportPage` header, where it also shows "Shared with N people" (distinct people with an **active** share; the line opens the same drawer).
- **`components/ShareEvaluationsDrawer.tsx`** (Harbor `Sheet`, the reschedule modal's form pattern): `SearchableMultiSelect` of people from `['evaluation-share-options', id]` (`GET api/candidates/{id}/evaluation-shares/options`, which flags each user `alreadyHasAccess` with a reason, shown as a disabled option), an **All rounds / Specific interviews** radio (the latter lists the candidate's non-cancelled interviews with date, type tags and panel), an optional **Expires** date (sent as the end of that day, local time) and a **Note** (500 characters). Client checks: at least one person, at least one interview when "Specific", expiry in the future. A 400 shows the server's own text (a plain string body) inline and in a toast via `serverErrorMessage`; a 200 toast says "Shared with N people." and lists `skipped` with the server's reasons. `onOpenAutoFocus` is prevented because focusing the first field would open the people list over the form.
- **`components/EvaluationSharesList.tsx`**: `['evaluation-shares', id]` (`GET .../evaluation-shares`). Active shares first (grantee, scope, source label, granted by, expiry, note); revoked and expired ones sit behind a "Show revoked and expired (N)" toggle. **Revoke** opens `ConfirmModal`, then `DELETE .../{shareId}`; the server's message appears inside the dialog on failure. Create and revoke invalidate `['evaluation-shares', id]`.
- **`lib/evaluationShares.ts`**: `shareStatus` (revoked beats expired), `sourceLabel` (`PanelAutoShare` shows as "Auto: panel" until #187 supplies the round), scope/expiry labels, `endOfDayIso`, `serverErrorMessage`.
- **Share earlier rounds when booking (#187):** `components/ShareEarlierRoundsField.tsx` is the "Share earlier rounds' evaluations with this panel" checkbox, used by `AddStatusModal` (when the status is Interview Scheduled) and `RescheduleInterviewModal`. It reads `earlierRoundsWithEvaluations` from the same `['evaluation-share-options', id]` query as the share drawer and renders nothing unless it is above zero (a Recruiter's status history carries no evaluation info, so the client cannot work it out itself). Unchecked by default; sent as `shareEarlierRoundsWithPanel`. The reschedule form opens on the booking's current value (`InterviewSchedule.shareEarlierRoundsWithPanel`).
- **Tests:** `ShareEvaluationsDrawer.test.tsx`, `EvaluationSharesList.test.tsx`, `ShareEvaluationsControl.test.tsx` (Vitest), and `e2e/share-evaluations.spec.ts` (needs `E2E_EMAIL` as a Recruiter and `E2E_INTERVIEWER_EMAIL`; a revoke is soft, so a run leaves one revoked row behind: use a throwaway database).

### Shared with me (epic #182, phase 4 = #186)
- **`pages/SharedEvaluationsPage.tsx`** (`/shared/candidates/:id/evaluations`, every signed-in role, deliberately outside `RequireRole`): loads `['shared-evaluations','mine']`, `['shared-evaluations','report',id]` (`GET api/shared-evaluations/candidates/{id}`) and, when the caller has a grant for the candidate, `['shared-evaluations','profile',id]`. A banner (`aria-label="About this share"`, text from `shareBannerText` in `lib/evaluationShares.ts`) says "Shared with you by X, until <date>" (no "until" when it never expires), how much was shared, and the note. Then `EvaluationReportBody`, then the read-only `ReadOnlyCandidateProfile` in a `SectionCard`.
- **A 404 is not always an expiry.** No grant in `mine` plus a 404 report = "This share has expired or was revoked" (no redirect), with a link to the normal report for `canWriteCandidates`. A grant in `mine` plus a 404 report = "Nothing to read yet": the server holds back an interview the caller still has to evaluate. Any other error is a failure state.
- **CV for a grantee:** `ReadOnlyCandidateProfile` takes `sharedCv`, passed on to `previewCvFile` / `downloadCvFile` and `CvPreviewDialog` (`shared`), which then use `GET api/shared-evaluations/candidates/{id}/cv/{fileId}` instead of the candidate-scoped endpoint a grantee cannot call. No second profile component.
- **Dashboard card (`components/dashboard/SharedWithMeCard.tsx`):** "Shared with me", from the `mine` query, under the first row. It renders **nothing** while loading, on error and when empty. Rows link to the shared route and show who shared it, the expiry and the readable evaluation count.
- **Interview page:** when `mine` has the interview's candidate with `visibleEvaluationCount > 0`, a "Read the shared evaluations" link appears. The server already withholds the current interview until the caller submits, so the link only offers the way in.
- **Notifications:** the "evaluations shared with you" notification and the submit fan-out both link to the shared route (`EvaluationAccess.SharedReportLink` on the server). No nav item: the card, the notification and the interview link are the entry points.
- **Tests:** `SharedEvaluationsPage.test.tsx`, `SharedWithMeCard.test.tsx`, `InterviewPage.test.tsx` (link only when shared), `CvPreviewDialog.test.tsx`, a dashboard case, and `e2e/shared-with-me.spec.ts` (books a real interview, so throwaway database only; needs the Recruiter, Admin and Interviewer E2E users).

### Audit trail page (`pages/AuditLogPage.tsx`, route `/audit`, Admin+)
A filterable, paginated view of `GET /api/audit` (`['audit', filters, page]`, `keepPreviousData`): a filter bar (entity-type select, action text-contains, from/to `datetime-local`) applies on submit; a table lists Time · Actor · Action (colored `Badge`) · Entity · Summary, with prev/next paging (50/page). Route + nav gated to `SuperAdmin`/`Admin` (`RequireRole` + `isAdminOrAbove`).

### Configuration data notes (`pages/configuration/`)
The page's structure is described under [Configuration page](#configuration-page-pagesconfigurationpagetsx--pagesconfiguration) further down; this covers the data contracts.

Query keys are `['config','roles','all']` / `['config','skills','all']` /
`['config','interview-types','all']`, all fetched with `includeInactive=true`;
mutations invalidate the `['config']` prefix so candidate forms refresh too.

- **Job openings** (`JobOpeningsTab`) — **Role name**, a required **Closes**
  (`datetime-local`), **Location**/**Department**/**Priority** as dropdowns fed by the active
  lists from `getJobOpeningOptions` (the opening's current value stays selectable
  even if deactivated), and optional **Recruiters**:
  a `SearchableMultiSelect` over active users (`getAssignableUsers`) whose
  option label is `"Name (email)"` so it matches on either. Each assigned
  recruiter can access every candidate under that role. **Delete is Super Admin
  only** and confirms first; the result toast reports whether the role was
  deleted or (having candidates) deactivated.
- **Job opening fields** (`JobOpeningFieldsTab`) is three `OptionChipsTab`s (Location,
  Department, Priority; query keys `['config','job-location'|'job-department'|'job-priority', ...]`)
  backed by `/config/job-opening-options/{kind}`. `JobsPage` derives its Priority filter from
  the loaded jobs, and a priority other than High/Medium/Low gets the neutral badge.
- **Interview types** work exactly like Skills — used as multi-select tags on
  the interview schedule form and shown as coloured badges.
- **Settings forms render only with loaded settings (#282).** `EmailSettingsTab`, `SlackSettingsTab` and `HrDirectorySettingsTab` show an error with **Try again** when the GET fails. A form on its defaults would let one Save overwrite the real configuration.
- **Email** (`EmailSettingsTab`, `isSuperAdmin` only) — a `Segmented` provider
  choice ("SMTP server" / "Notification API") at the top of the form.
  **SMTP**: host, port, username, password (`type=password`, write-only;
  placeholder "leave blank to keep" when `passwordSet`), from-address/name,
  STARTTLS toggle, plus the existing quick-setup presets. **Notification
  API**: base URL, API key (write-only; placeholder "leave blank to keep"
  when `apiKeySet`), allowed recipient domains, and the shared From Display
  Name (the address itself is fixed by the service). Both share an Enabled
  toggle and a **Send test email** button defaulting to the current user's
  email, showing the returned message id for a successful API send. A save
  failure's server message (e.g. "base URL's host changed, enter the key
  again") is read from the response body and shown inline. Backed by
  `getEmailSettings`/`saveEmailSettings`/`sendTestEmail` (`/config/email*`);
  neither secret is ever returned by the API.
- **Email delivery** (`EmailDeliveryTab`, `isSuperAdmin` only): a read-only,
  paged log of every outbound email (queued time, recipient, subject, a status
  `Badge`, attempts, last error), filterable by status via a `Segmented`
  control. A row's overflow menu (`RowActions`) offers **Resend** for a
  `Failed`/`Unknown` row only, behind a `ConfirmModal` that warns about a
  possible duplicate when the status is `Unknown`. Backed by
  `getEmailOutbox`/`resendEmail` (`/config/email/outbox*`); the HTML body is
  never returned by the API.
- **Slack** (`SlackSettingsTab`, `isSuperAdmin` only) — a bot token
  (`PasswordInput`, write-only; placeholder "leave blank to keep" when
  `botTokenSet`), an Enabled toggle, a per-category checklist (one `CheckboxField`
  per `NotificationCategory`: Interview assigned, Evaluation submitted, Assigned
  to job opening), a **Send test message** button defaulting to the current
  user's email, and a short setup note (scopes, how recipients are matched by
  email). Backed by `getSlackSettings`/`saveSlackSettings`/`sendTestSlack`
  (`/config/slack*`); the token is never returned by the API.

### Status colors (`utils/statusColors.ts` + `components/StatusBadge.tsx`)
`getStatusClass(status)` maps a status to a **tone** modifier class (`status--reject|success|interview|assessment|muted|uploaded|intake`). The colors are CSS design tokens in `index.css` (`--status-color` solid for the dot, `--status-tint` translucent for the badge background), with a `[data-bs-theme="dark"]` override block so dark mode just flips `data-bs-theme` on `<html>` — no component changes. Use the shared `StatusBadge` / `StatusDot` components (do not reintroduce per-call Tailwind `bg-*` utility classes); applied to the candidate list, detail header, and `StatusTimeline`.

### External links (`utils/externalUrl.ts`)
Candidate profile links (LinkedIn, GitHub, portfolio, ...) and timeline submission links are stored as typed or extracted, often without a scheme (`linkedin.com/in/jane`). A bare value used as `href` resolves relative to the current page (`/candidates/linkedin.com/in/jane`), so always render these through `externalUrl(raw)`: it prefixes `https://` to bare links, passes `http(s)://` through, and returns `undefined` for any other scheme (`javascript:`, `data:`) so the link is not rendered.

### Scorecard (#165)
`ScorecardPage` (`/interviews/:id/scorecard`, every role; the API decides) renders `ScorecardBody`, linked from the interview page and from each interviewer in the evaluation report. All numbers come from the API. `useMediaQuery` leaves the radar out below 768px instead of hiding it. The rubric form is `pages/configuration/RubricEditor.tsx`. Details: [weighted-multi-domain-scorecard.md](specs/weighted-multi-domain-scorecard.md).

### Referrer lookup (#157)
`ReferrerLookupField` is the whole referral block (search, picked employee, or three inputs) in all four forms: `CandidateForm`, the candidate page editor, the inline contact editor and the draft review. `SearchableDropdown` gained `onQueryChange`, `disableClientFilter` and `loading` for it; all are optional.

### Candidate emails (#15)
`CandidateEmailsCard` on the candidate page lists sent emails and opens the compose drawer. `AddStatusModal` shows "Email the candidate", ticked by default only when an admin switched the matching template on, and forgets the choice when the status changes. Templates are edited in Configuration, **Candidate emails** (`CandidateEmailsTab`), with a live preview from `lib/mergeTags.ts`.

### CV preview (`CvFilesCard` in `CandidateDetailPage`)
Each CV file has **Preview** + **Download**. Preview calls `previewCvFile` (authenticated blob → object URL) and opens the shared **`CvPreviewDialog`** (`components/CvPreviewDialog.tsx`), a near-full-window dialog that renders PDFs in an `<iframe>`; non-PDF types show a friendly fallback with Download. A **Document / Text** switch shows the text the search reads (`CvTextView`, #14): opened from a candidates search (`?q=` on the candidate page, added by `candidateHref`), the viewer starts on Text with the terms marked by `utils/searchTerms.ts`. A shared view has no Text. Both `CandidateDetailPage` and `ReadOnlyCandidateProfile` (the interview page's profile drawer) use it. The profile used to render the preview inline below the file list, which inside the drawer landed off-screen, so clicking Preview appeared to do nothing. Object URLs are revoked on change/unmount.

### Login
`LoginPage` no longer hints credentials (placeholders removed, `autoComplete="off"`, no app-prefill).

### CV text and OCR (`pages/CvOcrSpikePage.tsx` + `lib/cvOcr/`, dev route `/spike/cv-ocr`, #260)
Reads CV text in the browser: pdf.js for a PDF's text layer (column-aware line building, ligature repair, link annotations), mammoth for DOCX, and Tesseract.js (7.0.0, English) for scans. No AI model is used.
- **OCR path.** A PDF with no text layer, or a PNG/JPG, is rendered (pdf.js to canvas at 3x, about 216 dpi, longest side capped at 4000 px, first 4 pages) and read with Tesseract.js. Tesseract only turns an image into characters; it does not find fields, so its text still needs the normal parser.
- **Self-hosted Tesseract.** Nothing loads from a CDN. The `tesseractAssets` plugin in `vite.config.ts` serves the worker script, the three LSTM-only wasm cores (Tesseract picks the SIMD variant the browser supports) and the English `best_int` model (`@tesseract.js-data/eng`) from `node_modules` in dev, and copies them into the build under `tesseract/<tesseract.js>-<core>-<eng data>/`, so a version bump changes the URL. `ocrAssetPaths()` in `ocr.ts` builds absolute URLs from `import.meta.env.BASE_URL` (so the `/ats/` gateway build works) and the `__OCR_ASSET_DIR__` define. About 12 MB on disk; a browser downloads about 7 MB once, then the model is cached in IndexedDB.
- **In the upload flow (`BulkUploader`).** For each PDF, `scanText.ts` `readScanText` reads the text layer first; only a PDF with no text layer is OCR'd (the file shows "Reading scan (OCR)"), and the text is sent as `ocrText` with the upload. Any OCR failure returns null and the file uploads normally, so OCR never blocks an upload. The review screen shows a warning badge on drafts with `readFromScan`. PNG/JPG are not accepted by the server, so only scanned PDFs use this path.
- **Files:** `textLayout.ts` (pure layout helpers), `extractText.ts` (`extractCvText`, routes by file type), `ocr.ts`, `scanText.ts`.
- **Resource use.** Each PDF is opened once (`withPdf`) and always released, because every pdf.js document owns a worker. The text-layer probe (`pdfHasTextLayer`) stops at the first page with 40 non-space characters. One Tesseract worker is shared by all OCR jobs: jobs run one at a time, the worker is dropped after an error and terminated after 60 s idle. OCR pages are pipelined (page n+1 renders while page n is read) and each canvas is freed after use. `BulkUploader` reads the next file (probe, and OCR for a scan) while the current file uploads.
- **Dev only.** The route and its lazy import sit behind `import.meta.env.DEV` in `App.tsx`, so production builds contain none of it. SuperAdmin/Admin only, no nav entry.
- **Measured (6 synthetic CVs, one page):** about 0.7 to 2 s per page, 99% of words recovered from a clean scan and 96% from a blurry one. Blurry scans lose URLs and emails most (a `/` read as a letter, spaces inside an email).
- **Render scale (18 synthetic scans: clean 300 dpi, blurred 200 dpi, 150 dpi; one page each):** 3x beat 2x on every kind (clean: emails 6/6 vs 4/6 and 99.0% vs 98.2% of words; 150 dpi: 98.5% vs 97.7%) for about 20% more time (about 0.6 s vs 0.5 s per clean page, 1.1 s vs 0.9 s degraded). 4x was slower and no better on degraded scans. With the shared worker warm, a scanned CV takes about 0.7 s end to end in the browser.

## Theme (`styles/tokens.css`)
- **Violet accent** (`--primary: #7c5cfc` light / `#8b6dff` dark) on
  near-colourless slate neutrals, Plus Jakarta Sans, a 12.5px base
  (`--text-md`). Token names and scales follow Harbor; the palette descends
  from GorillaHR, same as before. Neutrals stay nearly colourless, the accent
  is used sparingly, and depth comes from elevation (shadow) rather than
  borders.
- Semantic **status / priority / skill / KPI / evaluation** colours are
  deliberately *not* derived from the brand hue and live in `index.css`.
  `utils/chartColors.ts` resolves `--status-color` off a hidden probe element
  rather than duplicating hexes, and reads chart chrome off the tokens.
- **Don't hardcode colours.** Avoid fixed Tailwind utilities like
  `bg-white`/`text-black`: reference a token (`bg-[var(--surface)]`,
  `text-[var(--text)]`) so they adapt to dark mode.

### Dark mode / theming
- **Token flip:** light is `:root`; a `[data-bs-theme='dark']` block in
  `tokens.css` overrides the neutrals and accents. `styles/theme.css` maps
  Tailwind's `--color-*` namespace onto the tokens and ties Tailwind's `dark:`
  variant to the same attribute (`@custom-variant dark (&:where([data-bs-theme='dark'], ...))`),
  so both the hand-written CSS and every shadcn component flip together. The
  attribute name is a holdover from the pre-Tailwind implementation; Bootstrap
  itself is gone from the project.
- **State:** `theme/ThemeContext.tsx` (`ThemeProvider` + `useTheme`) exposes
  **`preference`** (`'light' | 'dark' | 'system'` — what the user chose) and
  **`theme`** (`'light' | 'dark'` — what is painted). Components that need the
  actual appearance (the charts) read `theme`; only the picker reads
  `preference`. Sets `data-bs-theme` on `<html>`; wrapped around `<App/>` in
  `main.tsx`.
- **`localStorage['rg-theme']` stores the *preference*, not the resolved
  theme.** It used to store the resolved one, which made "follow the OS"
  unrepresentable — once anything was saved the app was pinned to it forever.
  Old `'light'`/`'dark'` values are still valid preferences, so nothing needed
  migrating.
- While `preference === 'system'` the provider keeps a `matchMedia` listener
  attached, so an OS change **after** load is picked up live.
- **No-flash init:** an inline script in `index.html` sets the attribute before
  paint. It must resolve `'system'` (and "nothing saved") against
  `prefers-color-scheme` — writing the stored value straight through would set
  `data-bs-theme="system"`, which matches no stylesheet and paints light.
- **The logo is `components/BrandLogo.tsx`**: the gorilla-in-a-magnifier badge over an
  uppercase two-weight wordmark —
  RECRUITMENT tracked at 0.1em over GORILLA smaller and tracked at 0.42em.
  Three layouts from one source: `stacked` (sign-in card), `horizontal` (the sidebar's 32px
  row), `mark` (collapsed rail).
  The **mark is a raster asset and the wordmark is HTML text** — keeping the wordmark out of the
  image means one file rather than one per layout, and it stays typeset by the app's own type
  tokens. The artwork is **imported** (`src/assets/brand-logo.png`), not referenced from
  `/public`: an import is fingerprinted and rewritten under the gateway's `/ats/` base, where a
  hardcoded `/brand-logo.png` would 404 in the container build.
  Its background was **flood-filled to transparency from the image borders** when the asset was
  generated, so no theme-specific plate sits behind it. Filling every white pixel instead would
  have punched out the white disc inside the ring and the white lettering — those are enclosed,
  so a fill that starts at the edges never reaches them. `.brand__mark` is a square box and the
  portrait lockup is fitted into it with `object-fit: contain`, so `--brand-size` still means
  the same thing it did for the square SVG that preceded it.
  `public/favicon.png` is the same artwork padded to a square; `index.html` links it as
  `type="image/png"`. Both are palette PNGs (~10KB and ~6KB) — the badge is flat-coloured, so
  quantising costs nothing visible and saves ~190KB over a straight resize.
  **Note:** at the sidebar's 30px the "Hiring" pill in the badge is not legible; the gorilla
  head still reads. A badge-only crop for the small layouts is the open option there.
- **Picker:** `components/ThemeMenu.tsx` — a Light / Dark / System dropdown in
  the topbar and on the login card. The trigger icon shows what is currently
  *painted*; the tick marks the *preference*, so it sits on "System" even when
  that resolves to dark.
- **The dark neutrals are deliberately low-saturation** (8–14% on the coastal
  hue) and text sits at 88% lightness, not 94%. A saturated dark ground reads as
  loud however dim it is, and ~15:1 text is past AA and into glare. Don't
  "enrich" them back.
- When adding UI, check both modes and re-read the accessibility notes above
  before putting white text on a coloured fill.

### Configuration page (`pages/ConfigurationPage.tsx` + `pages/configuration/`)
Several tabs rather than stacked cards, with the active tab in the query
string (`?tab=skills`) via `useTabs`. Email and Slack are Super Admin only and
their tabs are absent, not disabled, for everyone else.
- **Job openings** — full-width rows (`.job-row`), not a table: identity on the
  left, then status + a days-left figure, then the closing date with a progress
  bar through the posting window, then delete and a chevron. The row itself is
  the edit affordance; the delete button stops propagation. Stacked in the base,
  becoming a row at `≥992` (five columns of content need the width, so a tablet
  gets the stacked version).
  `utils/jobStatus.ts` supplies all three derived values: `jobStatus()` collapses
  `isActive` and `endDate` into one lifecycle value (inactive → closed →
  closing-soon → open — rendering those two as independent facts is what
  previously let a row show "Active" and "Closed" at once, so keep them
  collapsed), plus `daysUntil()` and `elapsedPercent()`. `elapsedPercent`
  returns `null` when it can't be computed and the bar is then **omitted** —
  an unknown must not render as a real answer of 0%.
- **Skills / Interview types** — one `OptionChipsTab` used twice; coloured pills
  with an inline remove and an add field in the flow of the chips. The chip's
  **× now opens a `ConfirmModal`** rather than firing the delete immediately:
  removing a skill can deactivate it across every candidate tagged with it, the
  chips sit a few pixels apart, and there is no undo.
- **Email** — a provider switch (SMTP / Notification API) over grouped
  fieldsets, SMTP's Server / Credentials / Sender or the API's Connection /
  Sender.
- **Email delivery**: a status-filterable log table with a per-row Resend
  action, mirroring the shape of the Audit log page.
- **Slack** — bot token field, delivery toggle, and a per-category checklist
  (which notification types also go to Slack), plus the test-message sidebar.
- **Maintenance**: the read-only switch, with a confirmation before turning it on.
- **`sortOrder` is not in the UI.** It is still sent — auto-assigned `last + 1`
  on create, preserved on edit. Don't surface it again; if reordering is needed
  it should be drag-and-drop.

## Build / typecheck
```bash
cd client
npm run dev          # dev server (proxy + LAN host)
npx tsc -b           # typecheck (run after edits)
npm run build        # tsc -b && vite build
```
The `.docx`/PDF flows and auth need the backend running; see [dev-setup.md](dev-setup.md).

The Admin+ interview page hides reschedule and cancel controls when the candidate's applied job
opening has closed. The candidate detail page uses the same `roleClosed` rule, and the API applies
the lock to both writes.

**Toasts (#261, `components/ToastStack.tsx`):** each toast paints the opaque `--surface` colour first and layers its `--*-tint` on top, with a 4px left accent bar in the variant colour. The tints alone are only ~14% alpha in dark mode, so a toast floating over a table or dialog showed that content through its text. A toast stops counting down while the pointer is over it or focus is inside it, and then restarts the full countdown. Durations: success and info 4s, warning 6s, error 10s.




