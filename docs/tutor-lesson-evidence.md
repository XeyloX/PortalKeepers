# Lesson evidence integrity (v1.41.0)

Tutor Study keeps four kinds of evidence separate when a step finishes:

- **Setup/structure** checks (`Lessons.Evaluate`) verify scene objects,
  components, properties, scripts attached to objects, input assets and saved
  scenes. They do not prove code behavior or understanding.
- **Implementation** evidence inspects the compiled script source attached by
  `script`/`scriptAsset` steps. The bounded lexical scanner recognizes empty or
  placeholder `Start`/`Update` bodies as **stub**, executable method bodies as
  **verified**, and missing/unreadable/unbalanced sources as **not-verified**.
  It is deliberately not a compiler or full C# parser.
- **Runtime/gameplay** evidence comes only from Play Mode `runtime.assert` and
  `verify.run` results recorded in a bounded local ledger
  (`tutor-runtime-evidence-1`) per developer profile (max 64 lesson records, 16
  checks per record). A lesson is runtime-verified only when a relevant record
  has status OK and all checks passed; failing, unrelated or absent records stay
  unverified. Manual and non-script lessons require no runtime evidence.
- **Knowledge/review** evidence: confirming a review checkpoint is a learner
  attestation (`attestation-only`), never gameplay proof and never mastery.

`tutor-lesson-evidence-state-1` reports setup, implementation, runtime and
knowledge evidence, missing evidence names, pending/final status and a boundary
sentence. `TutorTeaching.Assess` exposes additive fields while preserving
legacy `implementation`, `knowledge`, `status` and item lines. A gameplay
lesson with setup steps finished but stub implementation or missing runtime
evidence reports `evidence-pending` rather than `complete`.

Labels are explicit: `Stub or empty implementation (needs work)`,
`Not required for this manual/setup lesson`,
`Review confirmed by learner (attestation only; not gameplay or mastery proof)`,
and `Steps finished; required evidence pending`.

`TutorTeaching.Audit` adds non-blocking advisories
(`implementation-guidance-missing`, `runtime-verification-missing`,
`explanation-checkpoint-missing`) without making otherwise portable lessons
invalid, without forcing a schema or parser, and without reading hidden hints.
The representative PlayerMovement lesson now teaches concrete intermediate
implementation steps and keeps the runtime check and learner review distinct.

Auto-advance pacing captures lesson observations inside a single exception
boundary; transient capture failures keep the active view tick registered and
retry instead of deactivating pacing. Context reload with an inactive lesson
view reports `progressState=inactive` with `progressViewActive=false`, while
an open Lesson view advances verified steps after the DONE pulse when automatic
advance is enabled. Manual visual reload/visual acceptance remains separate.

Regression coverage: `Assets/Editor/Tests/TutorV141TeachingEvidenceRegression.cs`
(including empty attached script with confirmed review, valid implementation
with and without runtime evidence, manual lessons, authoring advisories and
reload pacing), `TutorV141UiRegression.cs`, and the offline contract checks in
`TutorTools/test-evidence-integrity-offline.mjs`.

The boundary is explicit: reviewing a step is a learner confirmation; review confirmation is never gameplay proof and none of these evidence kinds alone proves durable understanding or independent mastery.

