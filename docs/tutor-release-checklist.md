# Tutor Study private development release checklist

Use this checklist at meaningful development milestones rather than after every
small source edit. It preserves the published v1.5.4 archive and all earlier
private development archives.

1. **Implement a cohesive batch** of related roadmap requirements, keeping
   security, authorization, task-scope, collaboration and data-integrity
   safeguards. Do not publish publicly.
2. **Focused verification during implementation** (compile/focused tests).
   Run broader tests when a milestone is ready.
3. **Bump versions** in `TutorTools/package.mjs` and
   `TutorTools/tutor-mcp.mjs` together, include new packaged Editor/Tools files,
   and update embedded README plus `UnityTutor.md` / verification notes.
4. **Build the deterministic archive**:
   `node TutorTools/package.mjs`. Copy
   `Library/UnityTutor/com.tutorstudy.editor-<version>.tgz` to
   `TutorTools/Releases/` without deleting prior archives.
5. **Update `TutorTools/release-manifest.json`** with exact version, release
   commit (commit after finalizing sources; update manifest before that commit),
   archive path, byte length and SHA-256. Never hand-type hashes: derive them
   from the archive bytes.
6. **Run milestone acceptance** using reusable commands:
   - `node TutorTools/release-audit.mjs` (manifest, hashes, commits, archive
     safety, docs, version agreement)
   - `node TutorTools/test-mcp.mjs` (offline) and with live sandbox project
   - `node TutorTools/test-lesson-packs.mjs` (offline MCP lesson package mapping/approval/redaction)
   - `node TutorTools/test-mcp-playmode.mjs` (offline dedicated-MCP Play Mode harness checks)
   - `node TutorTools/check-analyzers.mjs` (18-baseline UNT gate, 0 new)
   - `node TutorTools/verify-standalone.mjs --work <temp> --evidence <temp> --keep`
   - `node TutorTools/verify-acceptance.mjs` orchestrates these and optionally
     EditMode/live checks; use focused flags where appropriate. The live dedicated-MCP
     Play Mode stage requires both `--run-mcp-playmode` and `--approve-mcp-playmode`
     and writes sanitized `summary.json` evidence; it never auto-approves.
7. **Upgrade the sandbox** by copying the archive to a stable temp directory,
   backing up `Packages/manifest.json`, switching the local package path, then
   `UnityEditor.PackageManager.Client.Resolve()`. Verify the live bridge version,
   a read-only inspection, and any new endpoint using authorized requests only.
   Preserve trust/progress files across upgrades; clean temporary fixtures.
8. **Update evidence**: master checklist statuses/counts, matrix and release
   notes. Mark implemented-vs-verified truthfully; keep external acceptance
   pending where evidence does not exist.
9. **Commit and push fast-forward only** to the development branch. Verify with
   `git ls-remote`; never force-push, never commit credentials or generated
   sandbox settings changes. Append push evidence to the checklist.
10. **Continue** to the next private development release unless genuinely
    blocked. Document noncritical limitations; fix discovered bugs in a patch.

## Preconditions for any future public release

Public publication requires separate explicit authorization plus independent
security/licensing/package-isolation audit, cross-platform/version
compatibility testing, clean-install independent acceptance, multi-client and
collaboration acceptance, and final v2.0 stabilization. This checklist does not
authorize public release.
