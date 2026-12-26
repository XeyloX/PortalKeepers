# Tutor Study integrated learning view (v1.16.0)

Tutor Study's primary Study window now includes an integrated, read-only
learning view (`tutor-learning-view-1`) that composes the current objective,
live expected-versus-actual validation, implementation-versus-knowledge
assessment, safe highlight availability, review status, connection/automation
indicators and accessibility preferences without revealing hidden hints or
trust keys. It is also exposed to AI clients as the read-only `tutor_learning_view`
MCP tool and `learning.view` local bridge action.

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
  labels. Preferences persist in EditorPrefs and are also editable in Tutor
  Study Settings; `Reset UI layout` clears them. Study window toolbar exposes
  the same toggles.

## Safety and limitations

The view is a presentation snapshot only: `readOnly=true` and
`progressMutation=false`. It never writes progress, reveals hints, changes
selection or modifies collaboration/shared state. Scene values are point-in-
time observations and may become stale after learner edits; refresh the window
or call the tool again. Automatic highlighting requires explicit authorization
preferences in Edit mode; Play mode and shared collaboration sessions remain
protected by existing safeguards.
