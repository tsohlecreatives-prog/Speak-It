# 0017. AI assistance: rules, provider and first use

- **Status:** Proposed (2026-12-10). Nothing is built until this is accepted.
- **Deciders:** product owner, lead developer

## Context

Speak-It teaches English to anyone, including adults who start with no English at all and children whose parents
enrol them. AI can help with several jobs:

- writing course material at the right level;
- drafting feedback on learners' work;
- explaining words in the learner's own language;
- pronunciation feedback;
- conversation practice.

It also brings risks this platform must not take:
- unsafe or open-ended conversations with children;
- personal data leaving the platform;
- AI being treated as the authority on marks or access;
- running costs that don't fit a per-country price tier.

## Decision

### Rules that apply to every AI feature

1. **People decide; AI suggests.** AI never sets a mark, grants or removes access, or changes anything about money. A
   person approves anything AI drafts before a learner sees it (course content, tutor feedback), except for narrow
   learner tools named in this ADR or a later one.
2. **Children:** no open-ended AI chat for child learners. They may only use narrow, fixed tools (for example
   "explain this word in my language"). Every AI request a child makes and its answer are logged and visible to the
   guardian, in line with the safeguarding rule.
3. **Least data out:** prompts carry no names, emails, usernames or account IDs. Learner text is sent only when the
   feature needs it. Each request is logged (feature, model, token counts, cost, who asked) in the calling module.
   Logged learner text is tagged as PII.
4. **Consent:** learner-facing AI features are off until the account holder agrees to them, recorded as a consent
   (Identity), and can be switched off again.
5. **Cost limits:** per-feature daily limits per user, set as data per country tier, never as constants. When a limit
   is reached the feature says so politely and stops.
6. **One interface:** modules call `IAiAssistant` (SharedKernel contract or a small AI module), never a vendor SDK
   directly. Tests and local development use a fake that returns fixed answers, the same pattern as `IVideoHost`
   (ADR 0014) and `IPaymentGateway`.
7. **Provider:** Anthropic's Claude API, called over HTTPS with the standard `HttpClient` plus
   `Microsoft.Extensions.Http.Resilience` (already allowed). No vendor SDK unless a later decision adds one. The API
   key is a secret (user-secrets locally, Key Vault in Azure, Fly secrets on the demo).
8. **Prompts are versioned in code** with tests on their inputs and outputs (using the fake), and the model name is
   configuration.

### Roll-out order (each its own plan and approval)

| # | Feature | Who | Stage |
| --- | --- | --- | --- |
| 1 | **Course-writing helper**: draft a reading at a chosen CEFR level, simplify a text, suggest quiz questions | Admins | Now (fits the existing draft → review → publish flow, ADR 0013) |
| 2 | Draft feedback on written and spoken work, edited and approved by the tutor | Tutors | Stage 5 |
| 3 | "Explain this in my language" (word or sentence, translation plus simple explanation) | All learners, children included (narrow tool) | Stage 9, with tap-to-translate |
| 4 | Pronunciation feedback (speech-to-text plus AI) | All learners | Stage 5/9; speech-to-text provider decided then |
| 5 | Conversation practice partner (role-plays) | Adults only at first | After 1–4, with its own safety review |

### First feature: the course-writing helper (to plan once this ADR is accepted)

- In the course editor, on a **draft** version only: "Draft with AI" for a reading, "Simplify to level…" for
  existing text, and "Suggest quiz questions" (stored as suggestions until Stage 5 adds quizzes).
- The result is inserted into the draft as normal text for the admin to edit. Publishing still needs the usual
  review, so nothing AI-written reaches a learner unchecked.
- Staff only (two-factor sessions), rate-limited, logged in the Catalogue audit log.

## Consequences

- AI features cost money per use; the limits keep this predictable and visible.
- The fake keeps tests fast and free, but prompt quality is checked by people on the demo, not by tests.
- Using a provider outside South Africa means personal data must not be in prompts. POPIA's rules on cross-border
  transfer still need a legal check before learner-facing features (3–5) launch.
- A new outside service is a new failure point: every feature must work, and say so plainly, when AI is down.

## Alternatives considered

- **No AI:** simpler, but gives up the biggest help for zero-English learners and for writing content quickly.
- **Open-source model on our own server:** no data leaves our control, but an always-on GPU costs far more than
  pay-per-use at our size, and quality is lower for language teaching.
- **Vendor SDK instead of plain HTTP:** less code, but a new dependency; can be revisited if the API surface we use
  grows.
