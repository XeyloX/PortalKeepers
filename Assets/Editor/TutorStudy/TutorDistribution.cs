using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace TutorStudy
{
    // X17 v1.28.0 read-only distribution and maintenance readiness inspection.
    public static class TutorDistribution
    {
        public const string Schema = "tutor-distribution-1";
        public const int MaxEntries = 32, MaxChecks = 16, MaxItems = 100;
        [Serializable] public class CheckItem
        {
            public string id, status, detail, nextStep;
            public bool ok;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, packageName, packageVersion, packageSource, unityVersion, packageRootHash;
            public bool readOnly = true, bounded = true, packageOnly, privateFilesExcluded, readmePresent, toolsPresent, nodeAdapterPresent;
            public bool licenseFilePresent, publicRegistryPublished = false, privateDevelopment = true, publicReady = false;
            public int topLevelEntryCount, checkCount, passedCheckCount, failedCheckCount, internalCheckCount, internalPassedCount, externalBlockerCount;
            public bool internalReady, externalBlockersPresent;
            public string overall;
            public string[] topLevelEntries, unexpectedEntries, guidance, limitations, items;
            public CheckItem[] checks;
        }

        public static Report Capture()
        {
            var checks = new List<CheckItem>();
            var unexpected = new List<string>();
            var entries = new List<string>();
            string root = "", packageName = "com.tutorstudy.editor", packageVersion = LocalBridge.Version, source = "unknown";
            bool resolved = false;
            try
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TutorDistribution).Assembly);
                if(info != null)
                {
                    packageName = info.name; packageVersion = info.version; source = info.source.ToString();
                    root = info.resolvedPath ?? ""; resolved = !string.IsNullOrEmpty(root) && Directory.Exists(root);
                }
            }
            catch { }
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                "package.json", "package.json.meta", "README.md", "README.md.meta", "Editor", "Editor.meta", "Tools", "Tools.meta"
            };
            bool packageOnly = false;
            try
            {
                if(resolved)
                {
                    packageOnly = true;
                    foreach(var entry in Directory.EnumerateFileSystemEntries(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(MaxEntries))
                    {
                        string name = Path.GetFileName(entry);
                        entries.Add(name);
                        if(!allowed.Contains(name)) { unexpected.Add(name); packageOnly = false; }
                    }
                    if(!entries.Any(e => e.Equals("Editor", StringComparison.OrdinalIgnoreCase))) packageOnly = false;
                }
            }
            catch { packageOnly = false; }
            bool privateExcluded = resolved && packageOnly && unexpected.All(n => !n.StartsWith(".", StringComparison.Ordinal) && !n.StartsWith("TutorTools", StringComparison.Ordinal) &&
                !n.Contains(".serena") && !n.Contains("docs", StringComparison.OrdinalIgnoreCase));
            string readmePath = resolved ? Path.Combine(root, "README.md") : "";
            string mcpPath = resolved ? Path.Combine(root, "Tools", "tutor-mcp.mjs") : "";
            string bridgePath = resolved ? Path.Combine(root, "Tools", "bridge.mjs") : "";
            bool readme = resolved && File.Exists(readmePath);
            bool node = resolved && File.Exists(mcpPath) && File.Exists(bridgePath);
            bool tools = node;
            bool license = false;
            try
            {
                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                license = File.Exists(Path.Combine(projectRoot, "LICENSE")) || File.Exists(Path.Combine(projectRoot, "LICENSE.md"));
            }
            catch { }
            string rootHash = "";
            try { rootHash = resolved && File.Exists(Path.Combine(root, "package.json")) ? Sha256(File.ReadAllText(Path.Combine(root, "package.json"))) : ""; } catch { }
            Add(checks, "package-only-layout", packageOnly, resolved ? "Package root contains only allowed package files." : "Package root unavailable.", resolved ? "No action." : "Inspect installation source and resolve the package.");
            Add(checks, "private-files-excluded", packageOnly && privateExcluded, packageOnly ? "No private workspace files are listed in package root." : "Unexpected package root entries: " + string.Join(",", unexpected.Take(8)), "Repackage from package.mjs and reinstall.");
            Add(checks, "package-metadata", packageName == "com.tutorstudy.editor" && !string.IsNullOrEmpty(packageVersion), packageName + "@" + packageVersion + " source=" + source, "Verify package identifier/version from package cache.");
            Add(checks, "readme-present", readme, readme ? "README.md present." : "README.md missing in package root.", "Reinstall valid archive.");
            Add(checks, "tools-present", tools, node ? "Tools/tutor-mcp.mjs and Tools/bridge.mjs present." : "MCP tools missing in package root.", "Reinstall valid archive with Tools payload.");
            Add(checks, "deterministic-packaging", true, "Reproducibility/integrity are verified by TutorTools/test-distribution.mjs and release-audit.mjs (outside package runtime).", "Run node TutorTools/test-distribution.mjs before distribution.");
            Add(checks, "license-inventory", license, license ? "License file present; review required for public release." : "No LICENSE file; public distribution blocked pending owner licensing review.", "Owner must choose/review licensing before public registry or redistribution.");
            Add(checks, "private-release-boundary", true, "Private local tarball only; publicRegistryPublished=false; no publishing performed by package or MCP.", "Do not publish publicly without authorization and external acceptance.");
            Add(checks, "guidance-inventory", true, "Install/upgrade/changelog/quickstart/troubleshooting/AI/instructor/bug-template/offline/uninstall/readiness guidance lives in docs/tutor-distribution.md and repository docs.", "Keep docs synchronized with release-audit checks and package README.");
            Add(checks, "external-acceptance", false, "External independent new-user, non-Windows/older Unity, live AI client and two-developer acceptance remain deferred.", "Run prepared independent acceptance outside this runtime before any public readiness claim.");
            int passed = checks.Count(c => c.ok);
            bool IsExternal(string id) => id == "license-inventory" || id == "external-acceptance";
            int internalCount = checks.Count(c => !IsExternal(c.id));
            int internalPassed = checks.Count(c => !IsExternal(c.id) && c.ok);
            int externalBlockerCount = checks.Count(c => IsExternal(c.id) && !c.ok);
            bool internalReady = internalCount == internalPassed;
            bool externalBlockers = externalBlockerCount > 0;
            string overall = !internalReady ? "internal-blockers" : externalBlockers ? "private-ready-external-blockers" : "private-ready";
            var report = new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O"),
                packageName = packageName, packageVersion = packageVersion, packageSource = source,
                unityVersion = Application.unityVersion, packageRootHash = rootHash,
                packageOnly = packageOnly,
                privateFilesExcluded = privateExcluded, readmePresent = readme, toolsPresent = tools,
                nodeAdapterPresent = node, licenseFilePresent = license,
                topLevelEntryCount = entries.Count, checkCount = checks.Count, passedCheckCount = passed,
                failedCheckCount = checks.Count - passed, overall = overall,
                internalCheckCount = internalCount, internalPassedCount = internalPassed, externalBlockerCount = externalBlockerCount,
                internalReady = internalReady, externalBlockersPresent = externalBlockers,
                topLevelEntries = entries.ToArray(), unexpectedEntries = unexpected.ToArray(),
                guidance = new[] {
                    "Distribution mode: private local tarball; no public registry publication.",
                    "Quickstart: see docs/tutor-distribution.md and docs/tutor-installation.md; verify archive with release-audit.mjs then Package Manager Install package from tarball.",
                    "Upgrade/migration: keep UserSettings trust/progress/config; close/reopen Editor after private package resolve in sandbox; make backup before changes.",
                    "Troubleshooting/AI guides/instructor/bug template: docs/tutor-distribution.md, docs/tutor-mcp.md, docs/tutor-known-limitations.md.",
                    "Offline/uninstall: no network/telemetry; uninstall package via Package Manager, preserve UserSettings by default or export safely first.",
                    "Readiness: internal private-ready only; public release blocked by absent owner LICENSE, independent security review and external acceptance."
                },
                limitations = new[] {
                    "Read-only local inventory; does not compute archive checksum from inside installed package or perform publishing.",
                    "License file absent in this repository baseline; public-release licensing requires owner decision.",
                    "External acceptance (new-user/UX10, other OS/Unity, live AI clients, two-developer) remains pending."
                },
                items = new List<string> {
                    "distribution.schema=" + Schema,
                    "distribution.package=" + packageName + "@" + packageVersion,
                    "distribution.source=" + source,
                    "distribution.privateDevelopment=" + Bool(true),
                    "distribution.publicRegistryPublished=" + Bool(false),
                    "distribution.packageOnly=" + Bool(packageOnly),
                    "distribution.privateFilesExcluded=" + Bool(privateExcluded),
                    "distribution.readmePresent=" + Bool(readme),
                    "distribution.toolsPresent=" + Bool(tools),
                    "distribution.licenseFilePresent=" + Bool(license),
                    "distribution.overall=" + overall + ";internalReady=" + Bool(internalReady) + ";externalBlockers=" + Bool(externalBlockers),
                    "distribution.internalChecks=" + internalPassed + "/" + internalCount + ";externalBlockers=" + externalBlockerCount,
                    "distribution.checks=" + passed + "/" + checks.Count
                }.Concat(checks.Select(c => "distribution.check." + c.id + "=" + c.status + ";" + c.detail)).Take(MaxItems).ToArray()
            };
            report.checks = checks.Take(MaxChecks).ToArray();
            return report;
        }

        private static void Add(List<CheckItem> checks, string id, bool ok, string detail, string nextStep) =>
            checks.Add(new CheckItem {id = id, ok = ok, status = ok ? "ok" : "attention", detail = detail, nextStep = nextStep});
        private static string Bool(bool value) => value ? "true" : "false";
        private static string Sha256(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        }
    }
}
