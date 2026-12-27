# Tutor Study known limitations

These are documented noncritical limitations of the private development
releases. Critical security, authorization, data-integrity, collaboration-safety
and destructive-operation safeguards are not relaxed.

- Public release readiness is not claimed. Packages are installed from local
  tarballs; there is no public registry publication, independent security
  audit, or public support commitment.
- Only Windows with Unity `6000.3.28f1` is the declared verified baseline.
  macOS, Linux and other Unity versions remain untested (see compatibility
  matrix). The packaged `TutorIdentity` adapter migrated the 27 obsolete-as-error
  `CS0619` APIs, and the sequential fresh-package disposable probe on installed
  Unity `7000.0.0b2` passed no-input PlayMode `2/2`, with-input PlayMode `17/17`,
  lifecycle `PlayExit`/`Reload` and autonomy. `7000.0.0b2` is a beta probe and
  remains outside the declared 6000.3 range, not a broad Unity 7 support claim;
  non-blocking `CS0618` compatibility warnings in unchanged diagnostic probes
  remain.
- Inspector guidance prefers actually rendered Editor property/control geometry
  through guarded reflection when available, then a UI Toolkit component
  fallback, otherwise an honest object/action fallback message. It does not
  draw outside the Inspector or change selection while following a lesson;
  unlocked/multiple-selection and locked Inspectors that do not show the target
  intentionally fall back instead of claiming an exact outline.
- An unfocused Unity Editor on Windows can route Input System updates to Editor
  update types, so raw hardware-key actuation inside an unfocused sandbox Editor
  may not advance runtime `InputAction` values. Actuated values are verified in
  the standalone PlayMode test runner using the real virtual-input pipeline.
- Virtual input is simulation, not physical hardware use. Gamepad/touch phases
  require a matching PlayerInput control scheme; a mixed device combination
  without a combined scheme is refused and should be run as separate sequences.
  Physical observation requires explicit approval, unpaused focused Play Mode,
  is bounded and focused-only, creates no devices, never performs background
  capture, and excludes Tutor-owned `TutorStudyVirtual*` devices. Synthetic test
  devices are not hardware acceptance and `hardwareIdentityVerified` is false.
- Inspection probes are bounded (for example first 8 cameras, 64 devices, 24
  action values, 8 motion snapshots, 200 evidence items) and may intentionally
  omit entries beyond their bounds.
- Optional subsystem probes use reflection and API fallbacks. Missing packages
  produce explicit limitations; reported presence is an inventory, not proof
  that gameplay uses a subsystem correctly.
- Serialized/runtime property comparison is approximate and bounded; it is not
  a full serialization serializer or diff engine.
- Performance numbers are instantaneous/bounded samples, not sustained
  benchmark guarantees. Memory, GC and profiler markers depend on platform and
  Editor availability.
- Cinemachine fields are read by reflection only and are optional; safe fallback
  is Camera transform and field of view.
- The MCP adapter requires Node.js and a client that supports stdio MCP.
  Unsupported clients can use bridge/JSON handoff documentation and manual
  approval boundaries instead.
- Task scopes are bounded and expire; mutating or privileged requests still
  require explicit authorization. Collaboration mode intentionally blocks
  unsafe Play/input/visual-capture-start/verification actions while keeping
  local reads and cancel safe.
- Explicit visual capture is limited to a focused, unpaused Play Mode Game view
  on Windows Editor and requires `approved=true`, a `visual` task scope for
  trusted clients and enabled actions for untrusted clients. No automatic,
  background, desktop, OS-window or clipboard capture exists. Captures are
  bounded (1-8 frames, 0.1-5s interval, <=10s span, 128-1024px, 1.5MB/frame,
  6MB/session, 12MB store, 4 sessions) and local under
  `Library/TutorStudy/VisualCaptures`; replay/compare report stored pixel
  evidence only and never replay input or prove gameplay correctness.
- Accessibility improvements cover Tutor Study's own IMGUI lesson, review and
  learning panels (keyboard focus rings/navigation, text scale, contrast
  palettes, RTL/bidi isolation and wrapped narrow layouts). They do not replace
  the host Unity Editor's accessibility support or provide screen-reader
  narration. Visual capture live pixel/orientation and focus/cancel behavior
  require a focused interactive Editor and are not verified in headless or
  unfocused runners.
- v1.40 project intelligence, adaptive teaching, reusable gameplay scenarios
  and primitive identity validation have bounded local/disposable-fixture
  evidence only; they do not claim semantic/gameplay reasoning or external
  learner acceptance. Project intelligence is bounded to indexed source,
  bounded saved prefab/scene GUID scans and the active scene; inferred
  dependencies/domain hints are explicitly low/medium confidence and not
  compiler proof. Primitive identity is a bounded mesh-bounds/vertex and
  collider/controller heuristic; unknown/unreadable custom geometry fails
  closed unless corroborated and allowed, and custom prefab/owner-lesson
  behavior was verified only in disposable fixtures, not the preserved live
  sandbox or owner lesson. Adaptive teaching remains advisory and never proves
  mastery; gameplay scenario execution requires explicit approval/Play Mode
  and its synthetic fixture is not physical-device or learner-game coverage.
- Independent new-user acceptance, multi-client interoperability acceptance and
  live external Scene Fusion acceptance are not complete; those items remain
  pending acceptance rather than silently verified.
- v1.37.0/v1.37.1 lesson packages require preview and explicit approval plus
  trusted task scope `lessons` for trusted MCP clients; bridge transport limits
  `packageJson` to 24,000 characters while the Editor UI/service validates up to
  240,000. v1.37.1 requires the approved preview's `stateFingerprint` and same
  `replaceExisting` flag through UI, bridge and MCP; missing/invalid/stale or
  changed-payload requests are rejected without writes and require a fresh
  preview and fresh explicit confirmation (never auto-retried). Managed paths
  reject traversal/reparse and reads are bounded; rollback preserves backups on
  failure and leaves intervening local edits untouched. Imported/generated
  lesson content is untrusted data and is never executed; progress, selection
  and Assets are untouched, and after apply the caller must explicitly reload
  lessons (selection stays separate). Dedicated-MCP Play Mode acceptance runs
  only in explicitly approved disposable fixture projects and virtual input is
  not physical hardware acceptance. File-symlink policy was not exercised on
  this host; live shared-sandbox trust migration remains deferred.
