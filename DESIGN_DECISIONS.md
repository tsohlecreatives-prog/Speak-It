# Design decisions

A running log of UI/UX decisions and why they were made. Architecture decisions live in `docs/adr/`; the
design brief is `docs/ui-design-brief.md`.

## 2026-12-08 — UI-1 step 1: tokens, themes, first components

- **Own palette, inspired, not copied.** A bright, many-coloured feel (deep teal, berry, amber, green on warm
  off-white with a slate header), picked to suit kids, teens and adults. A reference site's hues failed WCAG
  contrast and belonged to a competitor, so every colour was darkened and re-mixed until each text pairing
  reaches 4.5:1.
- **Contrast is tested, not eyeballed.** `tests/unit/tokens.spec.ts` reads `src/design/tokens.css` and checks
  22 pairings in both themes, so a colour change that breaks contrast fails CI.
- **Tokens as CSS variables + Tailwind `@theme inline`.** Components use semantic utilities (`bg-primary`,
  `text-muted`), and a `.dark` class on `<html>` re-themes everything with no duplicated classes.
- **Dark mode is built but hidden.** It shows only on `/design-system` until every page is checked in it.
- **System font stack.** No web-font download, which matters on mobile data; the type scale is Tailwind's.
- **44 px minimum targets.** Every button size is at least 44 px tall (WCAG 2.5.8 asks for 24 px; 44 px suits
  children and phones better).
- **Loading buttons stay focusable.** They use `aria-busy` and ignore clicks rather than `disabled`, so keyboard
  and screen-reader users don't lose their place mid-submit.
- **Brand motif:** a four-colour stripe in the track colours (Adults teal, Teens berry, Kids amber, green).
- **Reduced motion:** all transitions and animations collapse to near zero under `prefers-reduced-motion`.
- **`/design-system` is dev-only** (or `VITE_DESIGN_SYSTEM=true`), so it never ships to learners.

## 2026-12-08 — UI-1 step 2: form controls and the restyled 1a pages

- **One look for every text-like control.** `fieldStyles.ts` gives inputs, selects and textareas the same
  44 px height, token colours and a thicker red border on error, so forms feel consistent without a wrapper library.
- **Errors carry an icon as well as colour** (`FieldErrors.vue`), and stay linked with `aria-describedby`.
- **Native `<select>`, checkbox and radio**, styled with `accent-color`, so phones show their own pickers and
  screen readers get the real controls; the whole row is the 44 px tap target.
- **Card radios for big choices** (adult vs guardian account): a large, described option is easier to read and
  tap than a bare radio.
- **Slate header with the brand stripe**, a monogram from the translated product name (no hard-coded name), and
  "Create an account" as the berry call to action. On the dark header the focus ring switches to white, since
  teal would fall below 3:1.
- **Auth pages sit on a card** on the off-white background, which gives the sparse forms a clear frame.

## 2026-12-08 — UI-1 step 3: navigation, progress, people and page states

- **One Tabs component** (WAI-ARIA, automatic activation, arrows/Home/End, arrows swap in right-to-left). The
  sign-in page now uses it instead of its own copy.
- **Progress shows a number, not just a bar.** ProgressBar and ProgressRing expose `aria-valuenow` and print the
  percentage; ProgressRing uses a circle with circumference ≈ 100, so the dash length is the percentage.
- **Avatars are decorative by default** (the name sits beside them); the colour comes from the name, from a
  set that all keep white initials at 4.5:1.
- **Every screen gets loading, empty and error states**: SkeletonBlock (shaped like the content, so no layout
  shift), EmptyState (a next step, never a dead end), ErrorState (calm wording, retry, announced as an alert).
- **Breadcrumbs** are a nav landmark with an ordered list; the separator flips in right-to-left layouts.

## 2026-12-08 — UI-1 step 4: overlays, feedback, paging and tables

- **Dialogs use the native `<dialog>` element.** `showModal()` provides focus trapping, Escape, an inert
  background and the top layer, so no focus-trap library is needed. The same component is a modal or a side
  drawer (it opens from the logical end, so it flips in right-to-left layouts). Focus returns to the opener.
- **Toasts never hide errors on their own.** Success and info stay at least 6 seconds; errors stay until
  dismissed and are announced assertively, others politely.
- **Tooltips are extras.** They open on hover and keyboard focus, stay while hovered, close on Escape
  (WCAG 1.4.13), and nothing important lives only in a tooltip.
- **IconButton requires a label**, because it has no visible text.
- **Pagination windows long lists** (first, last, current ± 1, with gaps); the windowing is a plain function
  with its own tests.
- **DataTable only renders and reports.** Sorting, filtering and paging run on the server, so the table emits
  sort and selection changes (`aria-sort` on headers, a live "n selected" bar for bulk actions) and the page
  decides what to fetch. Cells can be customised by slot; narrow screens scroll the table sideways.

## 2026-12-10 — UI-G step 1: glass, glow and themes (foundations)

The owner asked for glassmorphism, glowing shadows, better responsiveness and friendlier UX. Decisions (theme: light
and dark; phones: bottom tab bar; glass on learner pages, solid panels on dense admin screens):

- **Glass is mostly opaque.** Panels are 80% (light) or 62% (dark) fill with a light blur, so text keeps WCAG AA
  whatever shows through. `tokens.spec.ts` now blends the glass over the worst point of the background (all colour
  pools overlapping) and checks every text colour; it caught amber and green at 4.4:1 on 72% glass, so the light
  glass went to 80% rather than darkening the brand colours.
- **Background:** three soft pools of the brand colours, pure CSS radial gradients (no images, nothing to download).
- **Glows replace the "two shadow levels" rule** from the brief: `--shadow-glass` for depth, and coloured halos
  (`--shadow-glow-primary`, `-accent`, `-success`) for hover, focus and calls to action. Dark mode keeps glows
  (they read better there) instead of swapping shadows for borders.
- **Fallbacks:** solid panels when the browser can't blur, when the user asks for reduced transparency, or when
  relative colour syntax is missing; system colours and no blur in forced-colours (high-contrast) mode. Reduced
  motion already turns animations off.
- **Light blur (14 px)** because heavy backdrop blur is slow on low-end phones, which many learners use.
- **Dark mode ships.** The theme follows the device by default, with System / Light / Dark saved per device. A tiny
  same-origin `theme-init.js` applies it before the page draws, so dark mode never flashes white (an inline script
  would break the Content-Security-Policy).

## UI-G step 2 — app shell and responsive navigation (2026-12-10)

- **Header**: sticky `glass-strong` bar. From `md` up it shows the section links (active link glows) and an account
  menu (avatar + name) that opens a disclosure panel; it closes on Escape (focus returns to the button), outside
  click or route change. The panel itself is a solid surface: glass over busy cards was hard to read.
- **Phones**: a fixed glass tab bar (Home, Courses, My learning, Account; staff get Home, Courses, Account) with
  safe-area padding and tabs at least 56 px tall. Account opens the same panel in a drawer.
- **Account panel**: name, theme (Auto / Light / Dark radios), larger text switch, sign out. One component for both.
- **Guardian check**: "is a guardian" means `user.kind === 'Holder'` *and* a guardian account. A child's account is
  their guardian's, so the account type alone showed children the guardian dashboard and their username.

## UI-G step 3 — components (2026-12-10)

- **Cards**: solid by default (admin). `glass` frosts a card for learner pages; `interactive` adds lift and glow.
- **Buttons**: rounded-lg; primary and accent glow on hover and keyboard focus; a 3% press on tap. No motion
  under `prefers-reduced-motion`.
- **Dialogs and drawers**: strong glass with a blurred backdrop; modals pop in, drawers slide from the end edge
  (mirrored in right-to-left). **Toasts**: strong glass that slides up; success toasts glow green.
- **Progress**: bars and rings glow in their own colour and animate to the new value.
- **Tabs**: the active tab's label glows softly. **Badges**: a thin highlight on the top edge. **Inputs**: rounded-lg
  with a primary border and glow on focus, alongside the focus outline (which stays the accessible indicator).

## UI-G step 4 — friendlier learner pages (2026-12-10)

- **Dashboard**: a "Continue where you left off" glass card (progress ring, next lesson, one big button) for the most
  recent course with access. Learner panels are glass.
- **Catalogue**: search over title and summary plus level chips (`aria-pressed`), on top of the track tabs; a
  screen-reader count of matches and a "Clear filters" empty state. Cards lift and glow.
- **Course page (phones)**: once the start button scrolls out of view, a bar with the course name and "Start free
  trial" sits above the tab bar (IntersectionObserver).
- **Lesson page (phones)**: the outline is a drawer behind a "Course outline · Lesson n of N" button; the
  previous / mark as done / next actions are a bar above the tab bar. That bar is teleported to `<body>` on phones,
  because a `backdrop-filter` ancestor becomes the containing block for `position: fixed`.
- **Celebration**: a glowing tick with sparks after each lesson (fades by itself); finishing the course opens a
  dialog. Announced to screen readers; no movement with reduced motion.
- **Toasts** sit under the header on phones so they never cover the bottom bars.
- **Signed-out header on phones** shows only the logo mark so Sign in and Create an account fit at 360 px.
- **Trial days left** absorb up to an hour of device clock skew; a clock a second behind the server showed a fresh
  trial as "15 days left".

## UI-G step 5 — account pages and admin (2026-12-10)

- **Account pages** (sign in, register, confirm email, forgot and reset password, add a child, reset a child's PIN,
  accept a staff invitation) sit on one strong-glass card with a soft primary glow, centred over the aurora.
- **Admin and staff screens** keep solid panels (the BaseCard default) for dense tables and forms; their only glass
  is the shared header and navigation. Two-factor setup is a staff screen, so it stays solid too.

## UI-G step 6 — keyboard, screen-reader and phone checks (2026-12-10)

`e2e/navigation.spec.ts` runs against the real app with the seeded child learner:
- **Keyboard**: on a fresh load the first Tab reaches the skip link, which moves focus to `main`; the account menu
  opens with Enter, theme radios and the larger-text switch work with Space and arrows, Escape closes the menu and
  returns focus to its button; an outside click closes it too.
- **Screen readers**: aria snapshots pin what is announced for the header navigation and the phone tab bar
  (landmark names, links, the account button); `aria-current` follows the section; the phone Account drawer is a
  modal dialog that takes focus and gives it back on Escape.
- **Phones**: dashboard, catalogue and My learning at 360 px in both themes have no sideways scrolling and every
  control is at least 44 px tall (stretched card links count as the whole card); screenshots are attached.

Not automated: axe (it would be a new dependency) and a real screen-reader pass (NVDA / VoiceOver), which should
be done by hand before launch. Moving focus to the main heading after in-app navigation is a suggested follow-up;
it needs care around drawers that return focus to their opener.

## Name and wide-screen layout (2026-12-10)

- **Product name shown to users is "Speak-It"** (interface strings, email sender name, authenticator-app issuer).
  The code namespace stays `EnglishSchool` (CLAUDE.md: the name lives in config and the root namespace only).
- **Header**: three columns from `md` up — logo at the start, section links centred, account at the end.
- **Width**: content and header go up to 110rem (1760 px) with 16/24/32 px side padding, instead of 72rem; card grids
  add a column on very wide screens. Line length inside lessons stays readable because the outline takes a column.
- **Lesson header**: the trial badge sits next to the course title instead of being pushed to the far end.
- **Avatar initials** skip punctuation ("Thandi (demo adult)" → "TD").

## Home redesign (2026-12-10)

- **Hero**: a time-of-day line ("Good afternoon"), "Welcome, {name}" and the tagline, with three stat tiles —
  courses, lessons done, trial days left — on the end side (stacked under the greeting on phones).
- **Two columns from lg** (2 : 1): the main column has the continue card (or, with no courses, "Get started in 3
  steps") and the course list, shown only from two courses because the continue card already covers one. The side
  column has the children panel (guardians), up to three recommended courses (own track first) and a daily tip.
- **Staff** get the hero with their short message and the "Manage courses" button.
- Tips are a fixed list of five in the locale; a unit test keeps the count in step with the page.

## Two-step sign-in for adults and parents (2026-12-10)

- The staff set-up page is reused for everyone at `/account/security`, reached from the account menu ("Sign-in
  security"; staff go to their own set-up page). Children don't get the link.
- When it is on the page shows recovery codes left, "Make new recovery codes", and (not for staff) "Turn off" with
  one field that takes either the app code or a recovery code. The turn-off button is the danger variant.
- Wording says "two-step sign-in" and names Google Authenticator first, since that is the app most people know.
