# Tutor Study Unity-wide adapters (v1.19.0)

`tutor-adapters-1` is a bounded, read-only, paginated adapter hub exposed by
the `adapters.query` bridge action and the dedicated MCP `tutor_adapters` tool.
It summarizes live Unity project and Editor state without modifying scenes,
assets, settings or learner progress.

## Adapter domains

| Domain | Observations |
| --- | --- |
| `physics-movement` | Rigidbody/2D, colliders, CharacterController, gravity, solver, contact and movement samples |
| `rendering` | Active/default/quality render pipeline, optional URP/HDRP types, quality/device, cameras/lights/renderers/particles |
| `animation` | Animator, Legacy Animation, PlayableDirector, optional Timeline, controllers and animator state samples |
| `input` | Optional Input System availability, devices (up to 64), PlayerInput count and scene PlayerInput samples |
| `cameras` | Camera count, main camera, optional Cinemachine brain/camera counts and samples |
| `ui` | Canvas, EventSystem/Selectable/raycaster/uGUI and UI Toolkit reflection availability, screen metrics |
| `navigation` | NavMeshAgents (placed-state guarded), optional NavMeshSurface, obstacles and area settings |
| `audio` | AudioListeners/Sources/mixers, output sample rate/speaker mode and source samples |
| `terrain` | Active terrains, TerrainColliders/data assets and terrain size/resolution samples |
| `prefabs` | Prefab instances, missing scripts, optional overrides and bounded prefab asset inventory |
| `assets` | Bounded Assets scan by common extensions, truncation flags and pointers to deep `inspect.assets`/`inspect.editor` |
| `scenes-build` | Loaded/additive/dirty scenes, build scenes, active target/group, development flag, optional Build Profile type |
| `effects` | ParticleSystem, optional Timeline/VFX/Trail types and particle samples |
| `networking` | Optional Netcode/Mirror/Addressables/NetworkDriver type availability and bounded samples (no network operations) |
| `collaboration` | Scene Fusion status, local collaboration policy, play owner and blocked/safe action summaries |

## Bounds and querying

- Maximum 20 adapters, 48 facts, 24 samples, 240 report items and 24 adapters
  per page. Default page size is 12.
- `detail=summary` truncates each adapter to 12 facts and 6 samples; `detail=full`
  uses the full bounds.
- Query fields: optional `adapter` substring, `category`/domain substring,
  `offset >= 0`, `limit 0..24`, and `detail` of `summary` or `full`.
- Invalid detail, negative offset and invalid limit are rejected. `hasMore`
  reports whether another page exists. All collections are explicitly bounded.
- Missing optional packages are reported as `unavailable` with limitations,
  never as failures. Adapter observations are point-in-time heuristics and do
  not prove gameplay behavior; use `tutor_inspect`, `runtime.assert`, Play Mode
  tests and lesson assessment for deeper verification.
- Reports never include trust keys or absolute project paths. Network adapter
  inspection is type-only and never opens sockets or services.
