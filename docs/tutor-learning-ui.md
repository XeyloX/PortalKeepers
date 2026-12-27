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

## Active task panel (v1.41)

- The current task (title, how-to lines, why line, DONE/needs-work status,
  optional revealed hint and review confirmation) sits inside one neutral
  panel with a subtle theme-aware border, background and inner padding.
- The task heading uses the existing text-scale steps at about 1.2x body
  size. Secondary context (why/explanation), final-step markers and paused
  notices stay at label/mini size and muted color. No extra controls or
  filler labels were added.
- `Hint`, `Highlight`, `Back` and `Next` remain fixed above the task body;
  disabled actions keep their slots. Lesson details, close-lesson and
  completed/blocked states remain outside the panel.
- Light/dark themes keep the panel close to the page background; High
  contrast uses full-contrast text and borders. Text wraps inside the panel
  padding and keeps automatic RTL alignment with isolated LTR identifiers at
  100%, 125%, 150% and 175% scaling and narrow docked widths.
- Pacing: a verified step shows DONE briefly before automatic advance when
  enabled. Manual review confirmation, blocked and unknown states never
  auto-advance. Back pauses automatic progression until Next or a new action.

## Manual visual acceptance (task panel and pacing)

Requires a disposable Unity Editor opened by the owner; automated offline
checks cannot prove rendered pixels or live domain-reload behavior.

1. In a disposable Editor with the Tutor Study window open on the Lesson
   view, load a multi-step lesson whose first step is a small `exists` or
   `property` task (for example a PlayerMovement lesson) and one
   `reviewCheckpoint`.
2. Light and dark skin: confirm the task panel has a faint background and
   border distinct from the page, modest inner padding, no colorful outline,
   and that the task title is only slightly larger than the instruction/why
   text. Confirm no new controls or filler labels appear.
3. Settings: enable High contrast. Confirm panel border and all text become
   clearly high contrast in both skins. Toggle text scale through 100%,
   125%, 150% and 175% and confirm headings scale with body text, remain
   moderately larger (~1.15-1.25x), wrap without clipping, and do not push
   `Hint`/`Highlight`/`Back`/`Next` out of place or overlap the panel.
4. Narrow the dock to roughly 420 and 360 px: confirm long how-to text, paths
   and backticked identifiers wrap inside the panel padding, stay inside the
   window, and never cover adjacent controls. Check a Hebrew/Arabic title or
   instruction with embedded `PlayerMovement.cs`/`Input.GetAxis`: alignment
   is right-to-left while code identifiers remain readable left-to-right.
   Repeat with the manual LTR/RTL override in Settings.
5. States: earlier step, revealed hint, failed check (`needs-work` status),
   final step marker, review checkpoint, pending review confirmation,
   automated check busy, completed lesson and prerequisite-blocked lesson.
   Confirm toolbar button rects do not jump between these states, disabled
   buttons stay visible, the review Confirm/Cancel row stays inside the
   panel, and details/close controls remain below it.
6. Keyboard: Tab/Shift+Tab reach only enabled buttons in visual order with a
   clear focus ring; disabled buttons are skipped; text itself takes no
   focus. Escape cancels a pending review confirmation without revealing
   hints or advancing progress.
7. Pacing and reload: with Auto-advance on, satisfy the verified first step.
   Confirm the status reads `DONE` for about a second before advancing exactly
   one step, with no layout jump. Reload scripts/domain while the Lesson view
   is open and confirm the next verified step still advances once while the
   window remains active, and that focusing a still-open Lesson view re-arms
   progression. Close the window or switch to Review and confirm no
   automatic advance occurs while inactive. Press Back and confirm automatic
   advance pauses until Next or a new learner action. Turn Auto-advance off
   and confirm verified steps stay put until Next.

If pacing stalls, capture `StateItems()` from the running window. Since
v1.41 it includes `progressViewActive=true|false` alongside `progressMode`
and `progressState`, distinguishing a genuinely active idle view from an
inactive flow whose state was reset to idle by reload/context notification.

Primary v1.41 integration hardening: context reload with an inactive lesson view
now reports `progressState=inactive` alongside `progressViewActive=false` and
auto mode; opening or focusing the Lesson view re-arms pacing. Transient lesson
capture failures keep the active view tick registered and retry on the next
interval instead of deactivating pacing. Focused EditMode tests passed 30/30
including reload/transient pacing, but manual visual and live reload acceptance
on a disposable Editor remains pending.
