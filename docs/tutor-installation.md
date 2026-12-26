# Private installation, upgrade and AI connection guide

## Install in a Unity project

1. Keep the release archive outside or inside the project at a stable path, for
   example `F:\Temp\TutorStudy\com.tutorstudy.editor-1.9.0.tgz`.
2. Add the package to `Packages/manifest.json` under `dependencies`:
   `"com.tutorstudy.editor": "file:<stable path to the .tgz>"` (use forward
   slashes in JSON).
3. In Unity open **Window > Package Manager**, refresh/resolve packages or use
   `UnityEditor.PackageManager.Client.Resolve()`. The package cache contains
   `com.tutorstudy.editor@<hash>` with the matching version in its
   `package.json`.
4. Open the Tutor Study window and review local Trust/authorization. Trust
   enablement is explicit; read-only diagnostics, routine actions and runtime
   actions remain separately controlled. Never share trust credentials.

## Upgrade safely

Copy the new archive to a stable temp path, update the manifest package path,
resolve packages, and confirm `tutorVersion` in diagnostics. Learner progress,
review history, developer-scoped lesson profiles, deferred issues and local
trust configuration are stored outside the package in project `UserSettings/`
and `Library/` locations so upgrades preserve them. Back up those files before
major upgrades. Do not delete prior release archives if rollback is needed.

## Connect an AI client with MCP

The optional MCP adapter is packaged under `Tools/` and requires Node.js:

```powershell
node Tools/tutor-mcp.mjs --print-config --client vscode --project C:\path\to\UnityProject
```

Supported templates: `claude-desktop`, `claude-code`, `cursor`, `vscode`,
`windsurf`, `opencode`. The server uses stdio MCP only; it does not publish a
network listener itself. The Unity Editor must have Local Bridge/Trust enabled.
State-changing MCP tools require explicit `approved=true`. Clients without MCP
can consume the bridge/JSON handoff and guide documents as a fallback.

## Troubleshooting

Use `bridge.diagnostics` or `tutor_status` to check heartbeat, version, read and
action permissions, task scopes and protocol compatibility. If a request is
stale, recover by the same request ID instead of sending a new mutating request.
See `docs/tutor-known-limitations.md` for documented bounds and environment
limitations.
