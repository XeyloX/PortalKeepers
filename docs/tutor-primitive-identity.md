# Primitive identity and intent-aware lesson validation (v1.40.0)

Owner playtest feedback reported creating a Sphere named Player instead of the
sample Capsule. Lesson checks must inspect actual geometry and support
components, not just the object name or a sample primitive label.

## Behavior

`TutorPrimitiveIdentity` (`Assets/Editor/TutorStudy/TutorPrimitiveIdentity.cs`,
schema `tutor-primitive-identity-1`) is a read-only helper used by both the
Tutor Study lesson `mesh` check and the legacy Unity Tutor queue/pack
evaluator. It:

- Identifies `Capsule`, `Sphere`, `Cube`, `Cylinder`, `Plane` and `Quad` from
  mesh bounds plus vertex geometry (sphere radii, corner/lateral signatures,
  capsule cap taper versus cylinder cap rings). A renamed mesh does not change
  its geometry; a readable custom capsule mesh is identified by geometry.
- Validates relevant support dimensions when present: Capsule Collider or
  Character Controller height/radius/center against mesh world bounds and the
  capsule profile; Sphere Collider diameter against the visual sphere; Box
  Collider size against the cube. Mismatches (for example Height 1 instead of
  2, Radius 0.25 instead of 0.5) fail with current values and Inspector
  correction steps.
- Reports explicit outcomes: `matched`, `compatible-alternative`,
  `wrong-primitive`, `wrong-dimensions`, `missing`, `ambiguous`,
  `unknown-geometry`. Unknown geometry (empty or unreadable mesh without
  corroborating evidence) never passes. Geometry uses bounds/name fallback
  only for non-readable canonical meshes whose dimensions corroborate the
  name; fallback is labeled in the result.
- Permits compatible alternatives only when the lesson contract allows them:
  - Legacy steps may declare `alternatives` (allowed component names for
    `component` checks or shape names for `mesh` checks) and
    `intent: "functional"` for guard-railed custom-shape evaluation.
  - Modern lesson steps reuse their existing `alternatives` field for accepted
    alternative shape names on `mesh` checks; no serialized fields were added
    to `Lessons.Step`, so existing lesson-pack hashes and saved progress are
    unchanged.
  - The sample `TutorialPacks/movement-setup.json` Player step declares a
    functional capsule contract with `Sphere` as a compatible alternative and
    `CharacterController` as an alternative support. A raw Sphere with only
    its default SphereCollider still fails; a Sphere with a verified Capsule
    Collider/Character Controller profile (Height 2, Radius 0.5, center 0,
    scale 1) passes as a compatible alternative and reports that nothing was
    changed automatically.
  - Without an explicit alternative contract, a Sphere cannot satisfy a
    Capsule requirement.
- Is non-destructive: it never changes GameObjects, components, scale,
  colliders, lesson progress or files. Failure feedback names precise actual
  and expected values plus safe menu/Inspector correction steps.

## Revalidation before DONE / advance

Modern Tutor Study flow (`Lessons.EvaluateWithPrerequisites`) re-evaluates
earlier observable steps whenever the current step is checked, including
before DONE auto-advance and manual Next. Transient UI-only `selected` checks
and learner-attested `reviewCheckpoint` steps are excluded. If earlier
geometry, component, transform, property, asset or input state regressed, the
current step is not marked passed, Next is disabled, and the status explains:
`Earlier step N (<target>) is no longer valid: ... Fix that step with Back
before continuing. Nothing was changed automatically.` Auto-advance resumes
automatically once the prerequisite is valid again. `TryAutoAdvanceOutcome`
rechecks prerequisites at commit time (new `PrerequisiteRegressed` outcome)
to guard races.

Legacy `UnityTutorQueue` applies the same guard: validate steps check earlier
validation steps, tick/advance and finish/DONE paths block when an earlier
validation fails, show the precise regression message without adding
controls, and provide Back correction instead of silent progress. Existing
review checkpoints still revalidate all validation steps.

## Limits

- Geometry classification is a bounded heuristic over mesh bounds and
  vertices (max 60,000 vertices) for standard primitives and custom
  capsule-like shapes; arbitrary sculpted meshes are classified as `Custom`
  or `unknown-geometry` rather than guessed. SkinnedMeshRenderer shared meshes
  and child visual meshes are supported when unambiguous.
- Non-readable meshes depend on corroborated bounds/name/support evidence;
  full vertex evidence requires Read/Write enabled on the mesh asset in the
  editor. No runtime or imported-mesh pipeline acceptance is claimed.
- The existing lesson step text, hints and learner progress format are
  unchanged. No new permanent buttons or confirmation dialogs were added.
- Local disposable fixture verification covers built-in primitives, renamed
  meshes, custom-named capsule geometry, collider dimension regressions,
  missing/disabled/ambiguous/unknown evidence, legacy pack/checklists and flow
  prerequisite revalidation. Live sandbox and owner lesson were not touched;
  owner manual acceptance of the reported lesson scenario remains manual.
