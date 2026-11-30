# Unity Tutor

Editor-only local bridge for Portal Keepers. Unity 6000.3.28f1.
Implementation: Assets/Editor/UnityTutorPing.cs and UnityTutorTools.cs.
No network service or third-party package required.

## COS command protocol

Use the approved /portalkeepers workspace. Write a UTF-8 JSON command to a
temporary file inside Library/UnityTutor, then atomically rename it to
tools.request.json. Do not overwrite a pending request. Every command must have
a unique alphanumeric/hyphen/underscore id (max 80 characters). Read <id>.json
for the response. Library is ignored by Git. Only one command is pending at a time.

Legacy asset ping protocol remains available: highlight-click.request, with
four lines: request ID, Assets-relative path, duration in seconds, true/false
taskbar flash. Results: ping.result. Existing highlight.request and ping.request
are still accepted. Default manual README ping is 20 seconds.

## Actions

| Action | Additional fields |
| --- | --- |
| status / selftest | none; selftest reads Player, Ground, README and logs |
| hierarchy / marker | target (unique name or Parent/Child), seconds, flash; marker label optional |
| inspector | target, component, property (serialized property path), seconds, flash |
| cancel | none; stops both guide and asset ping |
| validate / lesson | steps array (see below); lesson opens panel and Scene overlay |
| lesson.status / lesson.clear | none |
| snapshot / monitor.start | target, optional component name |
| monitor.stop | none; monitor.json updates twice per second while active |
| console | optional kind (Log, Warning, Error, Assert, Exception) |
| capture | kind: scene, game or inspector; requires requested tab focused and visible |
| play | kind: start, stop, pause, resume, step; start refuses dirty scenes |
| primitive | kind: Cube, Sphere, Capsule, Plane etc; label, position, scale |
| material | path (new .mat under Assets), color (r/g/b/a) |
| material.apply | target, path (existing material) |
| prefab.create | target, path (new .prefab) |
| prefab | path (existing prefab), position |
| import | source filename staged in Library/UnityTutor/imports, path (new Assets destination) |

Example: {"id":"player-guide-1","action":"hierarchy","target":"Player","seconds":20,"flash":true}

Example: {"id":"check-1","action":"validate","steps":[{"label":"Player exists","kind":"object","target":"Player"},{"label":"Correct height","kind":"position","target":"Player","vector":{"x":0,"y":1,"z":0},"tolerance":0.01}]}

Supported checks: object, component, asset, folder, position, scale, property,
manual. Property checks compare supported serialized scalar values with expected
(string). Lesson checks are live, not historical proof of completing a task.
Hide the overlay without deleting lesson progress using its button or menu.

## Safety and limitations

- Read-only inspection by default; asset/scene changes need an explicit action.
- New assets never overwrite existing assets. Scene changes use Undo and are
  not automatically saved. Asset creation itself is persistent.
- Import is local staging only, not asset store search or internet downloading.
- Inspector highlighting depends on Unity exposing a matching serialized
  property identifier; NOT_VISIBLE means no control was found. Hierarchy and
  legacy Project asset highlights cancel on clicking the target.
- Screen capture is explicit and only works on the focused Unity editor tab.
  Never captures the entire desktop. The screenshot resides in Library.
- Console returns up to 200 messages observed since this domain loaded, not
  full historical Console contents or guaranteed compilation diagnostics.
- Runtime monitor exposes Transform, Rigidbody/CharacterController velocity,
  and visible serialized fields, not arbitrary private C# state. Monitor and
  lessons survive script domain reload via SessionState.
- Play transitions report REQUESTED; query status to confirm actual state.
- A new guide supersedes an existing guide; no simultaneous guide queue.
- Do not claim runtime success without matching response evidence.
