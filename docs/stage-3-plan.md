# Stage 3 plan — Learner experience

Status: **approved 2026-12-09** (D1–D10 as proposed: trial exception, one trial per account, guardians read children's notes; P1 hls.js and P2 AWSSDK.S3; placement quiz moved to Stage 5). Work goes on `dev`, one commit per step; the owner merges into `main`.

Goal: a guardian (or an adult for themselves) browses published courses and starts a 14-day free trial on one. The
learner (a child signs in with their PIN) then opens lessons in order: watches videos through signed, expiring
links, resumes where they stopped, reads readings and downloads files. They see progress and suggested weekly
deadlines, and write timestamped notes. When the trial ends, a scheduled job closes access. Payments, quizzes, tutor
work and reports are not in this stage.

## 1. Scope

| In | Out (later stage) |
| --- | --- |
| Enrolment module: enrolments pinned to a course version, free trials, access windows, the "may this learner open this item?" answer, unlock rules, suggested due dates | Paid enrolment, subscriptions, grace period (Stage 4) |
| Trial end by a scheduled job; trial-ending and trial-ended emails | Reminder campaigns (Stage 6) |
| Learning module: item progress, resume position, completion, timestamped notes | Lesson Q&A with tutors (Stage 5, needs safeguarding tools) |
| Media: signed video playback (Bunny token auth; local fake), files for downloads (R2; local fake), signed download links, admin file upload | Speaking audio uploads (Stage 5) |
| Learner pages (UI-3): course catalogue, course page, start trial, "My courses", lesson player, notes, guardian's view of a child's progress | Weekly reports, certificates (Stages 5–6) |
| Stage 2 follow-ups: Production guard on the local video host, webhook sweep job, `If-Match` on course details | Admin user management (Stage 6) |

**The placement quiz stays out.** hld §13 lists it in Stage 3, but CLAUDE.md doesn't, and it needs the quiz engine
from Assessment (Stage 5). CLAUDE.md wins on a conflict, so I'll build it in Stage 5 with the other quizzes. Until
then adults choose their own level from the catalogue.

## 2. Decisions (please confirm)

**D1. Starting a trial is a deliberate, narrow exception to "access changes only by payment webhooks or timers".**
That rule exists so a browser can never grant *paid* access. A free trial grants no paid access and needs no
payment, so it is started by an authenticated call: `POST /enrolments/trials` by the account holder for one of
their learners. Every other change still comes from a webhook (Stage 4) or a timer, including the end of the trial.
Guards:
- one trial per account holder email, ever (hld default 3);
- the course must have a published version;
- the learner must belong to the caller's account;
- the endpoint is rate-limited by IP;
- the trial is written to the audit log.

This needs an update to CLAUDE.md and an ADR. **Please confirm**, or tell me if trials should only start some other
way.

**D2. One trial per account, for one learner on one course.** That is the hld default ("one per email").
A guardian with three children gets one trial, not three. The alternative is one trial per learner, which is easier
to abuse with made-up children. **Please confirm.**

**D3. An enrolment is pinned to a course version.** New enrolments get the latest published version. Existing
enrolments stay on their version when a newer one is published or theirs is retired, so a learner's progress and
deadlines never shift under them. Moving learners to a new version is a later admin tool.

**D4. Enrolment answers "may this learner open this item?" and owns the unlock logic.** It reads the outline from
`ICatalogueModule` and completed items from a new `ILearningModule.GetCompletedItems(learnerId, versionId)`. These
are synchronous contract calls, so an item unlocks the moment the one before is completed: no waiting for an event,
and no copy of progress inside Enrolment. Learning calls `IEnrolmentModule.CanOpen` before saving progress. Each
module references only the other's Contracts project, so the boundary rules hold.

The answer for an item is **Open**, **Locked** (with the reason: after the previous item / opens on date / trial
ended) or **Preview**. Free-preview items are open to any signed-in user, even without an enrolment.

**D5. Suggested deadlines:** `enrolled_at + due_offset_days`, stored as UTC and shown in the browser's time zone. They
are only suggestions, and nothing locks when they pass.

**D6. Completion rules:**
- **Video:** complete at 90% watched (hld).
- **Reading:** complete when the learner presses "Mark as done".
- **Download:** complete when the file is first downloaded.
- **Quiz, Assignment, Speaking:** these are placeholders until Stage 5. They show "coming in a later update" and can
  be marked done, so they never block an `AfterPrevious` item behind them.

Progress is unique per learner and item (an upsert), and completion never goes backwards.

**D7. Playback:**
- **Bunny:** the API returns a Bunny HLS URL signed with **token authentication**, valid for 4 hours. The browser
  plays it in a native `<video>` element. Safari plays HLS itself; other browsers load **hls.js** (P1), lazily and
  only on the lesson page, so the lesson page stays under the 300 KB budget before video.
- **Local fake:** a signed, expiring API URL streams the uploaded file with Range support, into the same `<video>`
  element.

One player component works with both hosts.

- **Resume and progress:** the player saves the position every 15 seconds and when the tab is hidden, using
  `fetch(..., { keepalive: true })` through the generated client. It doesn't use `sendBeacon`, which can't send the
  antiforgery header.

**D8. Files for downloads go behind `IFileStore`**, with **Cloudflare R2** in real environments and a **local fake**
(disk) in development and tests, mirroring ADR 0014.
- Admins upload straight to storage with a short-lived signed PUT URL.
- Learners get a signed GET URL (10 minutes) after the access check.
- Signing R2 (S3-compatible) URLs needs either the AWS SDK or hand-written SigV4 signing; see **P2**.

**D9. Notes are private to the learner, and readable by their guardian.** Each note is plain text (up to 2,000
characters) on an item, with an optional video timestamp; selecting the timestamp jumps the player there. Guardians
can read (not edit) their children's notes, in line with the safeguarding rule that nothing about a child is hidden
from their guardian. Tutors never see notes. **Please confirm.**

**D10. Course catalogue access:** signed-in users can see all published courses (title, track, level, summary, outline
titles). Signed-out visitors can't yet; the public marketing site comes later. Item content (video, reading text,
files) is served only after the access check.

## 3. Packages to approve

| ID | Package | Why | Alternative |
| --- | --- | --- | --- |
| P1 | **hls.js** (npm, Apache-2.0, about 100 kB gzipped, loaded only when a video plays in a browser without native HLS) | Play Bunny's adaptive HLS streams in Chrome, Firefox and Edge | Bunny's iframe player with its postMessage API: no package, but less control over resume, progress events, captions styling and accessibility |
| P2 | **AWSSDK.S3** (NuGet, Apache-2.0) | Signed upload and download URLs for R2 (S3-compatible) | Hand-written SigV4 URL signing (about 100 lines, no dependency, but our own crypto code to maintain) |

No other new dependencies.

## 4. Data (new schemas `enrolment`, `learning`; additions to `media`)

- `enrolment.enrolments` (id, account_id, learner_id, course_id, course_version_id, status Trial/Ended (Active,
  PastDue, Paused, Cancelling come in Stage 4), enrolled_at, trial_ends_at, access_until, ended_at, row_version).
  Unique: one open enrolment per learner and course.
- `enrolment.trial_claims` (holder_user_id unique, enrolment_id, claimed_at): enforces D2.
- `enrolment.audit_log`, `enrolment.outbox_messages`
- `learning.item_progress` (learner_id + lesson_item_id unique, enrolment_id, status NotStarted/InProgress/Completed,
  last_position_seconds, duration_seconds, completed_at, updated_at)
- `learning.notes` (id, learner_id, lesson_item_id, enrolment_id, body (PII), position_seconds, created_at, updated_at)
- `learning.outbox_messages`
- `media.files` (id, provider, storage_key, file_name, content_type, size_bytes, status Uploading/Ready, created_by)

Contracts and events:
- `IEnrolmentModule.CanOpen(learnerId, itemId)` and `GetEnrolments(learnerId)`
- `ILearningModule.GetCompletedItems(learnerId, versionId)` and `GetProgress(...)`
- `IMediaModule`: `GetPlayback(videoId)`, `GetDownload(fileId)`, `CreateFileUpload(...)`
- Events: `TrialStarted`, `TrialEnded`, `ItemCompleted`, `CourseCompleted`

Every query on account data is filtered by account ID or learner ID, with isolation tests for guardian/child,
adult/adult and learner/learner.

## 5. Steps (each: build, tests, report, commit)

1. **Stage 2 follow-ups:**
   - start-up check refusing `Media:Provider=Local` in Production;
   - a recurring job that picks up unprocessed webhook events;
   - `If-Match` on course details.
2. **Enrolment module:**
   - domain (enrolment states, trial, access window, unlock evaluation, due dates), migrations, contracts;
   - start trial (D1, D2) and the scheduled trial-end job (Hangfire, with `TimeProvider`);
   - `TrialStarted`/`TrialEnded` events and emails.
   - Unit tests for every rule. Integration tests for:
     - isolation;
     - a second trial being refused;
     - repeated requests;
     - the timer ending access.
3. **Learning module:** progress upsert, resume position, completion rules (D6), notes (D9), `ItemCompleted`.
   - **3a done 2026-12-10:** `learning.item_progress`, `POST /api/v1/learning/enrolments/{id}/items/{itemId}/complete`
     (idempotent; 403 on a locked item; 404 for anyone but the learner and their account holder), `ItemCompleted` in
     the outbox. Enrolment now evaluates "after the previous item" with real completions
     (`ILearningModule.GetCompletedItemsAsync`) and returns `completed` per outline item and `lessonsDone` /
     `lessonCount` per enrolment; Learning asks `IEnrolmentModule.GetItemAccessAsync` before saving. The web app's
     on-device progress is gone.
   - **Decision (3a):** the account holder may record progress for their child as well as the child, because a
     parent often works through a lesson with a young child on the parent's device. Anyone else gets 404.
   - Progress is unique per learner and item, so it survives re-enrolling on the same course version.
   - **3b done 2026-12-10:** notes (D9 confirmed: guardians read, never edit, their children's notes).
     `learning.notes` (body tagged `[PersonalData]`, up to 2,000 characters), list/write/edit/delete under
     `/api/v1/learning/enrolments/{id}/items/{itemId}/notes`. Only the learner writes; the account holder gets
     `learning.notes_read_only` (403) on writes; anyone else gets 404; locked lessons can't be noted. Shown as plain
     text under each lesson. The video resume position and timestamped notes wait for the player (step 4).
   Integration tests for:
   - "can't save progress on a locked item";
   - completion never going backwards;
   - guardian read-only access to notes;
   - isolation.
4. **Media: playback and files:**
   - Bunny token-signed HLS URLs;
   - a local signed streaming endpoint with Range support;
   - `IFileStore` with R2 and a local fake;
   - signed upload and download URLs.
   - Tests for expired and tampered signatures.
5. **Learner API:** catalogue, course page with per-item state, my enrolments, lesson endpoint (access check →
   content + signed link), guardian's child-progress endpoint. Integration tests for every endpoint, including
   other accounts' data.
6. **Learner UI (UI-3) part 1:**
   - catalogue with track and level filters;
   - course page with outline, free previews and "Start free trial" (a guardian picks a child);
   - "My courses" on the dashboard with progress and the next suggested item.
7. **Learner UI part 2: the lesson page:**
   - video player (P1) with resume and progress;
   - reading view, downloads and placeholder items;
   - previous/next with locked states explained;
   - notes panel with timestamps;
   - guardian's read-only progress and notes view;
   - admin file upload for Download items.
   - Playwright test: a guardian starts a trial for a child → the child signs in with their PIN → watches the
     (local) video, which resumes after a reload → the next item unlocks → the child writes a note → the guardian
     sees progress and the note.
8. **Docs:**
   - ADRs: enrolment and access decisions with the trial exception (D1, D4); signed media and file storage (D7,
     D8); progress and notes (D6, D9);
   - README, stage notes, CLAUDE.md stage marker and the updated access rule.

## 6. Risks

- **Bunny token authentication and R2 signing are untested against the real services.** Both are built against
  their documentation and fakes. A real check needs a Bunny library (about US$1/month minimum) and an R2 bucket
  (free tier). I won't create either; they're needed only before launch.
- **The unlock and progress loop crosses two modules synchronously** (D4). If either becomes slow, the lesson page
  slows too. Both calls are single indexed queries; if this changes, Enrolment can keep its own copy of progress fed
  by events.
- **Trial abuse:** one trial per email can be beaten with new email addresses. Email confirmation is required before
  a trial, and rate limits apply. Phone or card checks were ruled out for v1.
- **Video data costs for learners:** no autoplay, and on mobile data the player starts at the lowest rendition and
  lets hls.js adapt.

## 7. Questions

1. Approve **D1**, the trial exception to the access rule (I'll add it to CLAUDE.md and an ADR)?
2. **D2:** one trial per account (default), or one per learner?
3. **D9:** may guardians read their children's notes (default yes)?
4. Approve packages **P1 hls.js** and **P2 AWSSDK.S3** (or the alternatives)?
5. Agree to move the **placement quiz to Stage 5** (it needs the quiz engine)?
