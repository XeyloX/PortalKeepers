# Tutor Study AI-first interface

Tutor Study 1.10.0 consolidates the default Unity menu to four primary entries
under **Tools > Unity Tutor**:

- **Open Unity Tutor** - primary learning window with Guided Lessons and Spaced
  Review tabs, progress/lesson view, evidence guidance and direct buttons for AI
  Connection, Guided Setup, Settings and Refresh.
- **AI Connection** - read-only status (version, trust configured, trust client
  id, read/action toggle state, active automation, task scopes and collaboration
  mode) with bounded actions to enable local trust, revoke trust/task scopes,
  cancel active automation, open Guided Setup/Settings or refresh. Trust keys
  are never displayed, copied or logged.
- **Settings** - UI preferences stored in EditorPrefs (evidence guidance and
  onboarding completion) with links to connection, setup and reset actions.
  Learner progress and trust remain outside the package.
- **Advanced Tools** - legacy tools preserved for manual operation,
  debugging and authoring: Lesson Builder, Runtime Lab, Debug Lab, Script
  Connections, Live Watch, Spaced Review, local session toggles and assistant
  trust menu actions.

**Guided Setup** walks through package load verification, local authorization,
AI client connection command templates and opening the primary learning view.
It is reachable from AI Connection and Settings and does not hide or bypass
permission boundaries.

Limitations: independent unfamiliar-learner acceptance (UX10) still requires
external testing; visual layout is validated by compilation/EditMode behavior
and live sandbox window-state checks, not a broad accessibility audit.
