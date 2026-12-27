using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // Read-only installation, dependency and self-service environment diagnostics.
    // No package, editor setting, configuration or trust credential is modified.
    public static class TutorEnvironment
    {
        public const string Schema = "tutor-environment-1";
        public const string SupportedNodeMajor = "18";

        [Serializable] public class Dependency
        {
            public string name, status, version, detail;
            public bool runtimeAvailable, listed;
        }
        [Serializable] public class Check
        {
            public string id, status, detail, nextStep;
            public bool ok;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, packageVersion, packageSource, packageResolvedPath;
            public string manifestSpec, manifestVersion, lockVersion, nodeStatus, nodePath, nodeVersion, mcpScriptPath;
            public string bridgeState, bridgeVersion, bridgeProtocol, progressStorage;
            public bool packageResolved, nodeFound, nodeVersionSupported, mcpScriptExists;
            public bool manifestConsistent, lockConsistent, bridgeManifestExists, bridgeFresh, trustConfigured, readsEnabled, actionsEnabled;
            public long bridgeAgeSeconds;
            public string[] items, nextSteps, limitations;
            public Dependency[] dependencies;
            public Check[] checks;
        }
        [Serializable] private class BridgeProbe
        {
            public string version, protocolVersion, state, trustConfigured;
            public long heartbeatUnix;
        }
        [Serializable] private class NodeProbe
        {
            public bool found, supported;
            public string path, version, status;
        }

        private static NodeProbe cachedNode;

        private sealed class PackageInfoSnapshot
        {
            public string version, source, resolvedPath;
            public bool resolved;
        }

        public static Report Capture()
        {
            string project = LocalBridge.ProjectPath;
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                progressStorage = Path.Combine("UserSettings", "TutorLessons-v1.json")
            };
            var limits = new List<string>();
            var next = new List<string>();
            var checks = new List<Check>();
            var items = new List<string>();

            PackageInfoSnapshot pkg = ReadPackageInfo();
            report.packageResolved = pkg.resolved;
            report.packageVersion = pkg.version ?? LocalBridge.Version;
            report.packageSource = pkg.source ?? "unknown";
            report.packageResolvedPath = pkg.resolvedPath ?? "";
            string manifestPath = Path.Combine(project, "Packages", "manifest.json");
            string lockPath = Path.Combine(project, "Packages", "packages-lock.json");
            string manifestJson = ReadBounded(manifestPath, 524288, limits, "packages manifest");
            string lockJson = ReadBounded(lockPath, 1048576, limits, "packages lock");
            string spec, version;
            ParseDependencySpec(manifestJson, "com.tutorstudy.editor", out spec, out version);
            report.manifestSpec = spec ?? "";
            report.manifestVersion = version ?? "";
            report.lockVersion = ParseLockedVersion(lockJson, "com.tutorstudy.editor") ?? "";
            bool sourceFileExists = true;
            if(!string.IsNullOrEmpty(spec) && spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                string file = spec.Substring(5);
                if(file.StartsWith("//", StringComparison.Ordinal)) file = file.Substring(2);
                if(!Path.IsPathRooted(file)) file = Path.Combine(project, file);
                sourceFileExists = File.Exists(file);
            }
            report.manifestConsistent = string.IsNullOrEmpty(report.manifestSpec) ||
                (string.Equals(report.packageVersion, report.lockVersion, StringComparison.OrdinalIgnoreCase) ||
                 string.IsNullOrEmpty(report.lockVersion));
            report.lockConsistent = !report.packageResolved || string.IsNullOrEmpty(report.lockVersion) ||
                string.Equals(report.packageVersion, report.lockVersion, StringComparison.OrdinalIgnoreCase);

            NodeProbe node = cachedNode ?? (cachedNode = ProbeNode());
            report.nodeFound = node.found;
            report.nodeVersion = node.version ?? "";
            report.nodePath = node.path ?? "";
            report.nodeVersionSupported = node.supported;
            report.nodeStatus = node.status ?? "missing";

            string mcp = SafeMcpScriptPath();
            report.mcpScriptPath = mcp;
            report.mcpScriptExists = !string.IsNullOrEmpty(mcp) && File.Exists(mcp);

            var bridge = ReadBridge(project);
            report.bridgeManifestExists = bridge.exists;
            report.bridgeVersion = bridge.version ?? "";
            report.bridgeProtocol = bridge.protocol ?? "";
            report.bridgeState = bridge.state ?? "unavailable";
            report.bridgeAgeSeconds = bridge.age;
            report.bridgeFresh = bridge.exists && bridge.age >= 0 && bridge.age <= 10;
            report.trustConfigured = bridge.trustConfigured || TutorAutomation.TrustConfigured;
            report.readsEnabled = LocalBridge.ReadsEnabled;
            report.actionsEnabled = LocalBridge.ActionsEnabled;

            report.dependencies = DependencyInventory(lockJson, limits);

            AddCheck(checks, next, "package-resolved", report.packageResolved,
                report.packageResolved ? "Tutor Study " + report.packageVersion + " is loaded by the Editor." : "Tutor Study package is not resolved in this Editor.",
                "Install or reinstall com.tutorstudy.editor from Package Manager and wait for compilation/reload.");
            AddCheck(checks, next, "version-consistency", report.manifestConsistent && report.lockConsistent,
                "resolved=" + report.packageVersion + ";manifest=" + (report.manifestSpec ?? "") + ";lock=" + (report.lockVersion ?? "") + ";source=" + report.packageSource,
                "Re-resolve packages in Package Manager; do not hand-edit packages-lock.json.");
            AddCheck(checks, next, "package-source", !string.Equals(report.packageSource, "unknown", StringComparison.OrdinalIgnoreCase) && sourceFileExists,
                sourceFileExists ? "Package source " + report.packageSource + " is present." : "Manifest file source archive is missing.",
                "Restore the referenced release tarball or point the manifest back to an existing archive, then resolve.");
            AddCheck(checks, next, "node-runtime", report.nodeFound && report.nodeVersionSupported,
                report.nodeFound ? "Node " + report.nodeVersion + " at " + report.nodePath + "." : "Node.js runtime was not found for the optional MCP adapter.",
                "Install Node.js " + SupportedNodeMajor + "+ or add node to PATH (or set TUTOR_NODE_PATH), then restart Unity or reopen the MCP server.");
            AddCheck(checks, next, "mcp-server-script", report.mcpScriptExists,
                report.mcpScriptExists ? "Bundled MCP server: " + report.mcpScriptPath : "Tools/tutor-mcp.mjs was not found in the installed package.",
                "Reinstall the Tutor Study package archive; verify the installed Tools/tutor-mcp.mjs path.");
            AddCheck(checks, next, "bridge-manifest", report.bridgeManifestExists && report.bridgeFresh,
                report.bridgeManifestExists ? "bridge.json state=" + report.bridgeState + ";version=" + report.bridgeVersion + ";age=" + report.bridgeAgeSeconds + "s" : "No bridge discovery manifest in Library/TutorStudy.",
                report.bridgeManifestExists ? "Wait a few seconds for the Editor update loop or reopen the project; if stale, check Editor compilation/import." : "Open the project once in the Unity Editor so Tutor Study can publish bridge.json.");
            AddCheck(checks, next, "trust-configuration", report.trustConfigured,
                report.trustConfigured ? "Local assistant trust is configured in UserSettings/TutorStudy/trust.json (value not displayed)." : "Local assistant trust is not configured.",
                "Open Tools > Unity Tutor > AI Connection and choose Enable Local Trust only for an assistant you control.");
            AddCheck(checks, next, "progress-storage", Directory.Exists(Path.Combine(project, "UserSettings")),
                report.progressStorage + " under UserSettings; package archives never contain learner progress.",
                "Ensure UserSettings is writable by the current user; do not store progress in Assets or the package cache.");
            foreach(var c in checks)
                if(!c.ok && !string.IsNullOrEmpty(c.nextStep) && next.Count < 12) next.Add(c.id + ": " + c.nextStep);

            items.Add("environment.schema=" + Schema + ";version=" + report.version);
            items.Add("environment.package.version=" + report.packageVersion + ";source=" + report.packageSource + ";resolved=" + report.packageResolved.ToString().ToLowerInvariant());
            items.Add("environment.package.manifest=" + (report.manifestSpec ?? "") + ";lock=" + report.lockVersion);
            items.Add("environment.node.found=" + report.nodeFound.ToString().ToLowerInvariant() + ";version=" + report.nodeVersion + ";supported=" + report.nodeVersionSupported.ToString().ToLowerInvariant());
            items.Add("environment.mcp.script=" + report.mcpScriptPath + ";exists=" + report.mcpScriptExists.ToString().ToLowerInvariant());
            items.Add("environment.bridge.exists=" + report.bridgeManifestExists.ToString().ToLowerInvariant() + ";fresh=" + report.bridgeFresh.ToString().ToLowerInvariant() + ";state=" + report.bridgeState + ";age=" + report.bridgeAgeSeconds);
            items.Add("environment.trust.configured=" + report.trustConfigured.ToString().ToLowerInvariant() + ";reads=" + report.readsEnabled.ToString().ToLowerInvariant() + ";actions=" + report.actionsEnabled.ToString().ToLowerInvariant());
            foreach(var d in report.dependencies)
                items.Add("environment.dependency." + d.name + "=" + d.status + (string.IsNullOrEmpty(d.version) ? "" : "@" + d.version));
            foreach(var c in checks) items.Add("environment.check." + c.id + "=" + c.status);
            report.checks = checks.ToArray();
            report.nextSteps = next.ToArray();
            report.limitations = limits.Concat(new[] {
                "Environment diagnostics are point-in-time and read-only; no package is downloaded, repaired, imported or reconfigured.",
                "Node.js is required only by the optional MCP adapter; the Unity Editor runtime does not use Node or external services.",
                "Optional package presence is informed by Packages/packages-lock.json and loaded runtime types; it does not prove project-specific gameplay behavior.",
                "Public Unity Package Manager registry publication and certification remain external release steps."
            }).Take(16).ToArray();
            report.items = items.Take(120).ToArray();
            return report;
        }

        public static string ParseLockedVersion(string lockJson, string packageName)
        {
            if(string.IsNullOrEmpty(lockJson) || string.IsNullOrWhiteSpace(packageName)) return null;
            try
            {
                int index = lockJson.IndexOf("\"" + packageName + "\"", StringComparison.Ordinal);
                if(index < 0) return null;
                int use = lockJson.IndexOf("\"version\"", index, StringComparison.Ordinal);
                if(use < 0) return null;
                var m = Regex.Match(lockJson.Substring(use, Math.Min(200, lockJson.Length - use)), "\"version\"\\s*:\\s*\"([^\"]+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }

        public static bool ParseDependencySpec(string manifestJson, string packageName, out string spec, out string version)
        {
            spec = ""; version = "";
            if(string.IsNullOrEmpty(manifestJson) || string.IsNullOrWhiteSpace(packageName)) return false;
            try
            {
                var m = Regex.Match(manifestJson, "\"" + Regex.Escape(packageName) + "\"\\s*:\\s*\"([^\"]+)\"");
                if(!m.Success) return false;
                spec = m.Groups[1].Value;
                if(spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && spec.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
                {
                    var vm = Regex.Match(spec, "\\.editor-([0-9]+\\.[0-9]+\\.[0-9]+(?:-[A-Za-z0-9.-]+)?)\\.tgz$");
                    if(vm.Success) version = vm.Groups[1].Value;
                }
                else if(Regex.IsMatch(spec, "^[0-9]+\\.[0-9]+\\.[0-9]+(?:[-+][A-Za-z0-9.-]+)?$"))
                    version = spec;
                return true;
            }
            catch { return false; }
        }

        public static bool NodeVersionSupported(string version, out int major)
        {
            major = -1;
            if(string.IsNullOrWhiteSpace(version)) return false;
            var m = Regex.Match(version.Trim(), "v?([0-9]+)\\.");
            if(!m.Success || !int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out major)) return false;
            return major >= int.Parse(SupportedNodeMajor, CultureInfo.InvariantCulture);
        }

        private static PackageInfoSnapshot ReadPackageInfo()
        {
            var snap = new PackageInfoSnapshot {version = LocalBridge.Version, source = LocalBridge.Version == "source" ? "source" : "unknown"};
            try
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TutorEnvironment).Assembly);
                if(info != null && info.name == "com.tutorstudy.editor")
                {
                    snap.resolved = true;
                    snap.version = info.version ?? LocalBridge.Version;
                    snap.source = info.source.ToString();
                    snap.resolvedPath = string.IsNullOrEmpty(info.resolvedPath) ? "" : Path.GetFullPath(info.resolvedPath);
                }
            }
            catch { }
            return snap;
        }

        private static string SafeMcpScriptPath()
        {
            try
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TutorEnvironment).Assembly);
                if(info != null && !string.IsNullOrEmpty(info.resolvedPath))
                {
                    string p = Path.Combine(info.resolvedPath, "Tools", "tutor-mcp.mjs");
                    if(File.Exists(p)) return Path.GetFullPath(p);
                }
            }
            catch { }
            string project = LocalBridge.ProjectPath;
            string source = Path.Combine(project, "TutorTools", "tutor-mcp.mjs");
            if(File.Exists(source)) return Path.GetFullPath(source);
            try
            {
                string cache = Path.Combine(project, "Library", "PackageCache");
                if(Directory.Exists(cache))
                    foreach(var dir in Directory.GetDirectories(cache, "com.tutorstudy.editor@*"))
                    {
                        string p = Path.Combine(dir, "Tools", "tutor-mcp.mjs");
                        if(File.Exists(p)) return Path.GetFullPath(p);
                    }
            }
            catch { }
            return "";
        }

        private static string ReadBounded(string path, int max, List<string> limits, string label)
        {
            try
            {
                if(!File.Exists(path)) { limits.Add(label + " not found."); return ""; }
                var file = new FileInfo(path);
                if(file.Length > max) { limits.Add(label + " exceeds " + max + " bytes and was not read."); return ""; }
                return File.ReadAllText(path);
            }
            catch(Exception e)
            {
                limits.Add(label + " unreadable: " + e.GetType().Name);
                return "";
            }
        }

        private static (bool exists, string version, string protocol, string state, long age, bool trustConfigured) ReadBridge(string project)
        {
            try
            {
                string path = Path.Combine(project, "Library", "TutorStudy", "bridge.json");
                if(!File.Exists(path)) return (false, "", "", "unavailable", -1, false);
                string json = File.ReadAllText(path);
                if(json.Length > 65536) return (true, "", "", "oversized", -1, false);
                var probe = JsonUtility.FromJson<BridgeProbe>(json);
                if(probe == null) return (true, "", "", "unreadable", -1, false);
                long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - probe.heartbeatUnix;
                bool trusted = string.Equals(probe.trustConfigured, "true", StringComparison.OrdinalIgnoreCase);
                return (true, probe.version ?? "", probe.protocolVersion ?? "", probe.state ?? "unknown", age, trusted);
            }
            catch { return (false, "", "", "unavailable", -1, false); }
        }

        private static NodeProbe ProbeNode()
        {
            var probe = new NodeProbe {status = "missing"};
            try
            {
                string env = System.Environment.GetEnvironmentVariable("TUTOR_NODE_PATH");
                var candidates = new List<string>();
                if(!string.IsNullOrWhiteSpace(env)) candidates.Add(env.Trim().Trim('"'));
                string executable = Application.platform == RuntimePlatform.WindowsEditor ? "node.exe" : "node";
                string path = System.Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach(string part in path.Split(Path.PathSeparator))
                {
                    if(string.IsNullOrWhiteSpace(part)) continue;
                    try { candidates.Add(Path.Combine(part.Trim().Trim('"'), executable)); } catch { }
                    if(candidates.Count >= 24) break;
                }
                string pf = System.Environment.GetEnvironmentVariable("ProgramFiles");
                if(!string.IsNullOrEmpty(pf)) candidates.Add(Path.Combine(pf, "nodejs", executable));
                string local = System.Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if(!string.IsNullOrEmpty(local)) candidates.Add(Path.Combine(local, "Programs", "nodejs", executable));
                if(Application.platform == RuntimePlatform.OSXEditor)
                {
                    candidates.Add("/opt/homebrew/bin/node");
                    candidates.Add("/usr/local/bin/node");
                }
                else if(Application.platform == RuntimePlatform.LinuxEditor)
                {
                    candidates.Add("/usr/local/bin/node");
                    candidates.Add("/usr/bin/node");
                }
                NodeProbe unsupported = null;
                int tried = 0;
                foreach(string candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if(string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate)) continue;
                    if(tried++ >= 24) break;
                    string version = RunVersion(candidate);
                    if(string.IsNullOrEmpty(version)) continue;
                    int major;
                    var found = new NodeProbe {
                        found = true, path = Path.GetFullPath(candidate), version = version,
                        supported = NodeVersionSupported(version, out major)
                    };
                    found.status = found.supported ? "available" : "unsupported";
                    if(found.supported) return found;
                    if(unsupported == null) unsupported = found;
                }
                if(unsupported != null) return unsupported;
            }
            catch { }
            return probe;
        }

        private static string RunVersion(string executable)
        {
            try
            {
                var psi = new ProcessStartInfo {
                    FileName = executable, Arguments = "--version", UseShellExecute = false,
                    RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
                };
                using(var p = Process.Start(psi))
                {
                    if(p == null) return "";
                    if(!p.WaitForExit(1500)) { try { p.Kill(); } catch { } return ""; }
                    string text = (p.StandardOutput.ReadToEnd() ?? "").Trim();
                    if(text.Length > 40) text = text.Substring(0, 40);
                    return Regex.IsMatch(text, "^v?[0-9]+\\.[0-9]+") ? text : "";
                }
            }
            catch { return ""; }
        }

        private static Dependency[] DependencyInventory(string lockJson, List<string> limits)
        {
            var specs = new[] {
                new[] {"com.unity.inputsystem", "UnityEngine.InputSystem.InputSystem"},
                new[] {"com.unity.cinemachine", "Cinemachine.CinemachineBrain"},
                new[] {"com.unity.ugui", "UnityEngine.UI.Button"},
                new[] {"com.unity.test-framework", "UnityEditor.TestTools.TestRunner.TestRunnerApi"},
                new[] {"com.unity.render-pipelines.universal", "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset"},
                new[] {"com.unity.pipeline", "UnityEditor.Pipeline.PipelineManager"}
            };
            var list = new List<Dependency>();
            foreach(var spec in specs)
            {
                string name = spec[0];
                string version = ParseLockedVersion(lockJson, name) ?? "";
                bool listed = !string.IsNullOrEmpty(version);
                Type type = FindType(spec[1]) ?? (name == "com.unity.ugui" ? FindType("UnityEngine.UIElements.UIDocument") : null);
                bool runtime = type != null;
                list.Add(new Dependency {
                    name = name, version = version, listed = listed, runtimeAvailable = runtime,
                    status = runtime ? "available" : listed ? "installed-not-loaded" : "absent",
                    detail = runtime ? "Runtime type " + type.FullName + " is loaded." :
                        listed ? "Listed in package lock; runtime type " + spec[1] + " is not loaded yet." :
                        "Optional package is not declared in packages-lock.json."
                });
            }
            if(list.Any(d => d.listed && !d.runtimeAvailable))
                limits.Add("Some locked optional packages are not loaded yet; optional diagnostics degrade safely.");
            return list.ToArray();
        }

        private static Type FindType(string fullName)
        {
            try
            {
                Type t = Type.GetType(fullName);
                if(t != null) return t;
                foreach(var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { t = a.GetType(fullName, false); if(t != null) return t; } catch { }
                }
            }
            catch { }
            return null;
        }

        private static void AddCheck(List<Check> checks, List<string> next, string id, bool ok, string detail, string nextStep)
        {
            checks.Add(new Check {id = id, ok = ok, status = ok ? "ok" : "action-needed", detail = detail ?? "", nextStep = ok ? "" : nextStep});
        }
    }
}
