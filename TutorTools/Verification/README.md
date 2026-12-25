# Standalone verification

`TutorTools/verify-standalone.mjs` repeats the release verification without
relying on earlier temporary folders:

```sh
node TutorTools/verify-standalone.mjs --archive TutorTools/Releases/com.tutorstudy.editor-1.5.1.tgz --unity "<Unity Editor executable>"
```

The runner reads the Unity version from `ProjectSettings/ProjectVersion.txt`
and the package version from `TutorTools/package.mjs`. `UNITY_PATH` or
`--unity` supplies the editor; on the standard Unity Hub location the script
also locates the matching editor automatically.

It creates disposable projects and tests:

- `NoInput/`: Play Mode tests with no Input System package installed. Verifies
  portable runtime assertions, read-only bridge authorization, package
  version/discovery, `lesson.current`, `UNSUPPORTED` virtual input behavior and
  rejected mutating requests.
- `WithInput/`: Play Mode tests with Input System 1.20.1 installed. Verifies
  approved virtual movement sequences, `until` early completion, cancellation,
  accelerated timeout, invalid/unauthorized requests, status discovery and
  input settings/device restoration.
- `WithInput/Editor/TutorLifecycleVerify.cs`: live Play Mode exit and assembly
  reload checks. Each starts a running virtual sequence and verifies cleanup
  of runner state, paired devices and control scheme, Input System settings,
  hide flags, background setting, auto-switch setting and virtual devices.

Results, logs and `summary.txt` are written under
`Library/UnityTutor/Verification/<timestamp>/` by default. The temporary
projects live under the OS temp directory and are removed after a successful
run unless `--keep` is passed; failed runs keep them for inspection. Archived
results and logs are not package content and must not be added to the release
tarball.

No fixture contains project-specific gameplay code. The same fixtures work
against any project that installs the release archive.
