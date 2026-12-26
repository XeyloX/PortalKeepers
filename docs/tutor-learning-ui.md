# Tutor Study integrated learning view (v1.16.0; usability corrective in v1.37.1)

Tutor Study's primary Study window uses an integrated, read-only
learning view (`tutor-learning-view-1`) that composes the current objective,
live validation, implementation-versus-knowledge assessment, safe highlight
availability, review status, connection indicators and accessibility
preferences without revealing hidden hints or trust keys. It is also exposed to
AI clients as the read-only `tutor_learning_view` MCP tool and `learning.view`
local bridge action.

## Active lesson and temporary lessons

- The active lesson resolves consistently for temporary lessons, saved
  selection and no-lesson state across Current, Draw, confirmation, teaching
  assessment, context, learning view and `window.state`. Temporary definitions
  are validated against installed lessons (duplicate/conflicting IDs, invalid
  checks, cycles, unknown prerequisites and oversized content are rejected),
  persisted atomically in bounded profile-specific `-temporary.json` storage,
  survive ordinary reload/domain reload and are removed on explicit clear.
  Clearing returns to the prior saved selection and cancels stale confirmation;
  switching profiles never leaks temporary state, progress or confirmations.
- A fresh profile has no auto-selected built-in demo: `status=no-lesson` and a
  friendly no-lesson state. Built-in demos remain in the optional Lesson Library
  and selecting one preserves its previous progress.
- The primary window shows one lesson title, meaningful step progress, one
  objective/instruction, one concise verification message, an optional hint,
  safe highlight and Next only when the check passes. Technical
  status/evidence fields stay in the structured view and collapsed Lesson
  details, never in the default banner.
- Reading direction is automatic from Hebrew/Arabic lesson text with Unicode
  LTR isolation for embedded identifiers and code, with an Auto/LTR/RTL manual
  override in Settings. Accessibility preferences (compact mode, text scale,
  high contrast) moved from the Study toolbar into grouped Settings.

## What the view reports

- Objective, step kind/target, index/total, status (`verified`,
  `verified-hint-available`, `needs-work`, `blocked`, `complete` or
  `unavailable`), expected and actual values, implementation, knowledge,
  classification and boundary text.
- Hint availability and revealed flag only; `hintTextIncluded=false` and
  `rawHintDisclosed=false`. The learner-facing hint control remains the only
  way to reveal hidden hints.
- Safe highlight target and kind with `highlightAvailable`/`highlightAuto`.
  Automatic PingObject is limited to the verified current target in Edit mode
  when local trust, evidence guidance and auto-highlight preferences allow it;
  it never changes selection or advances progress.
- Review summary (decks, concepts, recalled twice, solved, due now,
  demonstrations, current concept/prompt, next due) and redacted connection
  summary (`trustKeyExposed=false`, no key value).
- Accessibility preferences: Compact mode, Large text, High contrast and RTL
  labels/direction. Preferences persist in EditorPrefs and are grouped in Tutor
  Study Settings; `Reset UI layout` clears them. Automatic direction follows
  the active lesson language and can be manually overridden to LTR or RTL. The
  Study window toolbar no longer exposes preference toggles.

## Accessibility and keyboard use

- The Study window uses a per-window focus model for visible keyboard focus.
  Tab and Shift+Tab move forward/back (wrapping, skipping disabled controls);
  arrow keys move, Home/End jump to the first/last control, Enter/Space
  activates the focused control, and Escape cancels a pending review
  confirmation. Focusable controls expose explicit On/Off or selected state
  text so state is not communicated by color alone.
- Text scaling cycles through 100%, 125%, 150% and 175% from the learning
  toolbar and persists in `TutorStudy.UI.TextScale`. The older Large text
  preference and Settings toggle remain compatible and map to 125%.
- Light/dark palettes follow the Unity Editor skin and High contrast raises
  text, status, border and focus-ring contrast. Status banners combine a
  symbol and semantic label with message text.
- RTL Hebrew content is right-aligned and isolates embedded LTR identifiers,
  paths and backtick code spans with Unicode directional isolates. Pure
  code/path lines remain LTR-aligned. Toolbar, preference, tab, lesson
  navigation and action buttons wrap or stack for narrow docked widths.
- Review checkpoints use an inline Confirm/Cancel panel instead of a modal
  dialog. Requesting confirmation does not change progress or hints;
  cancelling or pressing Escape leaves progress and hints unchanged, and only
  the explicit Confirm action advances the step. Lesson viewing and navigation
  do not reveal hidden hints.
- A friendly no-lesson state offers a selectable starter prompt and links to AI
  Connection, Guided Setup and the optional Lesson Library. It never
  auto-selects built-in demos or invents a default lesson. The current
  implementation preserves implementation versus knowledge evidence in the
  structured view while humanizing the active banner.
- These behaviors have deterministic model coverage and offline checks; live
  checks include edit-mode status plus owner manual playtest. Visual rendering,
  font/bidi shaping and docked layout still require live Unity Editor
  acceptance during integration.

## Safety and limitations

The view is a presentation snapshot only: `readOnly=true` and
`progressMutation=false`. It never writes progress, reveals hints, changes
selection or modifies collaboration/shared state. Scene values are point-in-
time observations and may become stale after learner edits; refresh the window
or call the tool again. Automatic highlighting requires explicit authorization
preferences in Edit mode; Play mode and shared collaboration sessions remain
protected by existing safeguards.
