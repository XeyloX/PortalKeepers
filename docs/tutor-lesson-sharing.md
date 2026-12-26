# Tutor Study lesson sharing bundles (v1.22.0)

Portable lesson bundles use schema `tutor-lesson-share-1`. Exposed through
read-only preview (`lesson.share.preview` / MCP `tutor_lesson_share_preview`)
and approval-gated local export (`lesson.share.export` / MCP
`tutor_lesson_share_export`).

- Bundles include lesson id/title/requires, optional author (<=48 printable
  characters without credential-like text), pack JSON (max 90,000 bundle
  characters), SHA-256 integrity hash, version, portable flag and export time.
- Preview validates schema, portable rules via TutorTeaching.ValidatePortable,
  lesson-id regex, pack parsing, author text and checksum. It returns bounded
  step/hint counts, status/issues/limitations and redacted items; it never
  echoes pack JSON or hint text.
- Export validates portable rules, creates a bundle and writes only under
  `Library/TutorStudy/Shared/<lessonId>-<sha12>.json` atomically. It never
  writes Assets, overwrites existing progress/saves, imports automatically or
  executes lessons. Requires explicit learner approved=true via bridge/MCP.
- Previews are integrity checks, not signatures/trust credentials. Shared
  lessons are untrusted authoring input; learners should preview/audit and
  explicitly activate them in their own environment. No network/git operation,
  absolute path, trust key or hidden hint is emitted in MCP output.
