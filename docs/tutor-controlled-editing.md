# Permission-controlled Editor implementation (v1.24.0)

Tutor Study 1.24.0 adds a bounded, explicit-permission Editor implementation
preview/apply/rollback layer for practice fixtures. Planning and inspection are
read-only; no ordinary lesson flow, arbitrary object or source/asset edit is
enabled by default.

## Scope and reports

- Preview schema: `tutor-controlled-edit-preview-1`; history/result schema:
  `tutor-controlled-edit-1`.
- Operations: `create-fixture`, `add-component`, `set-property`. History is
  readable through `tutor_editor_plan` operation `history`.
- `create-fixture` requires a target name prefixed `TutorStudyPractice_`.
  A created fixture carries the `TutorStudyOwnedFixture` marker component.
- `add-component`/`set-property` apply only to marker-owned
  `TutorStudyPractice_` fixtures. Allowlisted components are BoxCollider,
  SphereCollider, CapsuleCollider, Rigidbody, CharacterController, AudioSource,
  Light, Camera, Animator, MeshFilter and MeshRenderer. Property updates are
  limited to named Transform fields and bounded serialized property values.
- Previews report `planId` (64-hex deterministic), allowed/owned flags,
  current/proposed/expected values, `requiresCapability=edit`,
  `requiresApproval=true`, `readOnly=true`, `dryRun=true`, scene dirty state,
  issues and limitations. Preview never mutates the scene or progress.

## Permissions, apply and rollback

Applying or rolling back requires both:

1. an explicit learner `approved=true`; and
2. a trusted local task scope with capability `edit` (`task.begin`
   capabilities including `edit`).

The MCP `tutor_editor_action` tool cannot grant the scope or approve on the
learner's behalf. Every apply re-previews and rejects a stale `planId` as a
conflict. Applied changes are journaled up to 16 entries with attribution
`tutor-controlled-edit`, before/after dirty state and verification text.
Rollback restores previous property values or removes a fixture/component
created by this controller and marks the journal entry rolled back.

No arbitrary GameObjects, scripts, assets, prefabs, scene saves, project
settings, network calls or learner progress changes are performed. Scene
Fusion collaboration and bridge authorization boundaries remain enforced.
Use only disposable/practice scenes; previews are not proof of success, so
inspect results and evidence after any approved apply.

## Bridge and MCP

- Read-only bridge actions: `edit.preview`, `edit.history`.
- Gated bridge actions (capability `edit` + approved): `edit.apply`,
  `edit.rollback`.
- MCP tools: `tutor_editor_plan` (read-only preview/history) and
  `tutor_editor_action` (approved apply/rollback), documented at
  `tutor://docs/controlled-editing`.
- Guided setup and diagnostics remain local; never print trust keys or
  absolute project paths.

This is a private development capability. Independent human/new-user and
external collaboration acceptance remain future milestones.
\n## v1.31.0 corrective safety fixes (F01/F02/F12)\n\nPreview state tokens now include current fixture/scene state so stale plans cannot overwrite learner changes; rollback computes post-apply state fingerprints and refuses deletion/restoration when learner children/components/properties changed; collaboration mode blocks edit.apply/edit.rollback. Verified by TutorV131RemediationRegression.\n