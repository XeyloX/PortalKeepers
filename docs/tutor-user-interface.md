# Tutor Study AI-first interface

Tutor Study 1.37.1 keeps four primary entries under **Tools > Unity Tutor**:

- **Open Unity Tutor** - primary learning window focused on the active lesson:
  one title, progress, one objective, one actionable verification message,
  optional hint and safe highlight. Hint, Highlight, Back and Next occupy fixed
  order slots above the scrolling step body (Hint | Highlight | Back | Next;
  width-based single row or predictable 2x2) and disable instead of moving or
  disappearing. Review confirmation remains explicit in the body. Wrapped
  labels, statuses and selectable previews allocate real wrapped height at
  narrow widths, RTL and supported text scales. A fresh
  profile shows a friendly no-lesson state with a selectable starter prompt,
  AI Connection/Guided Setup links and an optional lesson library. Built-in
  demos are never auto-selected; saved progress is kept. The window toolbar is
  limited to Guided Lessons, Spaced Review and Settings.
- **AI Connection** and **Guided Setup** share one human-readable flow: choose
  a supported AI client, view client-specific instructions and the actual
  config preview/command from the bundled setup API, authorize or revoke local
  trust, check whether the Unity bridge is ready versus whether an authorized
  assistant has actually contacted Unity, then start or resume a lesson. Raw
  diagnostics, paths and commands stay behind Technical details and never show
  credentials. Applying or rolling back client configuration still requires
  the assistant's `tutor_client_setup` flow with backup and explicit approval.
- **Settings** - grouped learning, appearance/accessibility, language and
  reading direction, AI connection/permissions, privacy and advanced settings
  and tools. Compact mode, text size, high contrast and manual RTL/LTR override
  are here. Reading direction is automatic from the active lesson language
  (Hebrew/Arabic detection with LTR isolation for code and English names).
- **Advanced Tools** - legacy tools preserved for manual operation, debugging,
  authoring and diagnostics, plus the optional Lesson Library.

Limitations: independent unfamiliar-learner acceptance still requires external
testing; visual layout is validated by compilation/EditMode behavior and live
sandbox window-state checks, not a broad accessibility audit. The frozen
release archive for this version remains unchanged during the private
corrective usability cycle; live sandbox checks use a private dev build outside
the registered archive.
