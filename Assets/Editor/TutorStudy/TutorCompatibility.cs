using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TutorStudy
{
    // Read-only compatibility and platform matrix diagnostics. It reports
    // observed capabilities and explicit unverified boundaries without claiming
    // support for untested Unity versions, operating systems or pipelines.
    public static class TutorCompatibility
    {
        public const string Schema = "tutor-compatibility-1";
        public const string PackageUnity = "6000.3";
        public const string VerifiedUnity = "6000.3.28f1";
        public const int MaxCapabilities = 24, MaxErrors = 16, MaxPaths = 8, MaxItems = 180;
        private static readonly string[] VerifiedPlatforms = {"WindowsEditor"};

        [Serializable] public class Capability
        {
            public string id, area, status, version, detail, fallback;
            public bool available, verified;
        }
        [Serializable] public class MatrixRow
        {
            public string dimension, current, status, detail;
        }
        [Serializable] public class PathCheck
        {
            public string kind, path, normalized, detail;
            public bool exists, valid, spaces, unicode;
            public int length;
        }
        [Serializable] public class ErrorEntry
        {
            public string code, severity, meaning, recovery;
            public bool retryable;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, overall;
            public string unityVersion, unityMajorMinor, unityCompatibility, declaredUnity, verifiedUnity;
            public string platform, platformCompatibility, operatingSystem, renderPipeline, renderPipelineType, renderPipelineStatus;
            public string runtimePathMode, runtimePathOverride;
            public bool readOnly = true, bounded = true, optionalIsolation = true, degradationSafe = true;
            public string[] verifiedPlatforms, degradationPlan, items, limitations;
            public MatrixRow[] matrix;
            public Capability[] capabilities;
            public PathCheck[] paths;
            public ErrorEntry[] errorManifest;
        }

        public static Report Capture(string runtimePathOverride = null)
        {
            string unityVersion = Application.unityVersion ?? "";
            string majorMinor = MajorMinor(unityVersion);
            string unityStatus = UnityCompatibilityStatus(unityVersion);
            string platform = Application.platform.ToString();
            string platformStatus = PlatformCompatibilityStatus(platform);
            string declared = PackageUnity;
            string packageVersion = LocalBridge.Version;
            string resolved = "";
            try
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TutorCompatibility).Assembly);
                if(info != null)
                {
                    if(!string.IsNullOrEmpty(info.version) && info.version != "source") packageVersion = info.version;
                    resolved = info.resolvedPath ?? "";
                    if(!string.IsNullOrEmpty(resolved))
                    {
                        string pkgJson = Path.Combine(resolved, "package.json");
                        if(File.Exists(pkgJson))
                        {
                            string text = File.ReadAllText(pkgJson);
                            if(text.Length > 65536) text = text.Substring(0, 65536);
                            var match = Regex.Match(text, "\"unity\"\\s*:\\s*\"([^\"]+)\"");
                            if(match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value)) declared = match.Groups[1].Value.Trim();
                        }
                    }
                }
            }
            catch { }

            var pipeline = GraphicsSettings.currentRenderPipeline;
            string pipelineName = pipeline != null ? pipeline.name : "Built-in";
            string pipelineType = pipeline != null ? pipeline.GetType().FullName : "built-in";
            string pipelineStatus = PipelineCompatibilityStatus(pipelineType);

            var limitations = new List<string>();
            var items = new List<string>();
            var matrix = new List<MatrixRow>();
            var capabilities = BuildCapabilities(out var degradation);
            var paths = BuildPaths(runtimePathOverride, resolved, out string runtimeMode, out string runtimeOverride);
            var errors = BuildErrorManifest();

            matrix.Add(new MatrixRow {dimension = "unity-editor", current = unityVersion, status = unityStatus,
                detail = "Declared " + declared + "; verified locally on " + VerifiedUnity + ". Other versions are reported without claiming support."});
            matrix.Add(new MatrixRow {dimension = "operating-system", current = platform, status = platformStatus,
                detail = "Verified locally on Windows Editor only; macOS and Linux remain unverified until run on those hosts."});
            matrix.Add(new MatrixRow {dimension = "render-pipeline", current = pipelineName + " (" + pipelineType + ")", status = pipelineStatus,
                detail = "Pipeline observed at runtime; shader-specific behavior still requires runtime visual checks."});
            matrix.Add(new MatrixRow {dimension = "architecture", current = IntPtr.Size == 8 ? "64-bit" : "32-bit", status = "observed",
                detail = "Process architecture is observed; package code uses managed APIs only."});
            var unavailable = capabilities.Where(c => !c.available).Select(c => c.id).ToArray();
            matrix.Add(new MatrixRow {dimension = "optional-packages", current = capabilities.Count(c => c.available) + "/" + capabilities.Length + " available",
                status = unavailable.Length == 0 ? "all-available" : "optional-degraded",
                detail = unavailable.Length == 0 ? "All probed capabilities are available; availability is not required for core package load." :
                    "Unavailable optional capabilities degrade explicitly: " + string.Join(",", unavailable.Take(8))});
            matrix.Add(new MatrixRow {dimension = "optional-isolation", current = "reflection-and-boundary-isolated", status = "supported",
                detail = "Optional packages are not compile-time dependencies of core inspection; missing capabilities report unavailable."});
            matrix.Add(new MatrixRow {dimension = "runtime-paths", current = runtimeMode, status = paths.All(p => p.valid) ? "portable-valid" : "attention",
                detail = "Paths are normalized with forward slashes; Unicode and spaces are accepted; long paths are flagged."});

            string overall = unityStatus == "verified" && platformStatus == "verified" && paths.All(p => p.valid)
                ? "verified-local" : unityStatus == "outside-declared-range" ? "outside-declared-range" : "compatible-unverified";
            if(platformStatus != "verified") limitations.Add("Current platform " + platform + " is unverified in this environment; verify natively on macOS or Linux before claiming support.");
            if(unityStatus != "verified") limitations.Add("Unity " + unityVersion + " is not the locally verified editor build " + VerifiedUnity + ".");
            limitations.Add("Optional subsystem and render pipeline observations do not prove project-specific gameplay or shader behavior.");
            limitations.Add("Path diagnostics are read-only; no directories are created, migrated, deleted or modified.");
            if(paths.Any(p => !p.valid)) limitations.Add("One or more inspected paths failed portability checks; review compatibility.paths details before configuring runtime storage.");

            items.Add("compatibility.schema=" + Schema);
            items.Add("compatibility.version=" + versionText(packageVersion));
            items.Add("compatibility.overall=" + overall + ";readOnly=true;bounded=true");
            items.Add("compatibility.unity=" + unityVersion + ";majorMinor=" + majorMinor + ";status=" + unityStatus +
                ";declared=" + declared + ";verified=" + VerifiedUnity);
            items.Add("compatibility.platform=" + platform + ";status=" + platformStatus + ";verifiedPlatforms=" + string.Join(",", VerifiedPlatforms));
            items.Add("compatibility.operatingSystem=" + Clean(SystemInfo.operatingSystem, 120));
            items.Add("compatibility.renderPipeline=" + pipelineName + ";type=" + pipelineType + ";status=" + pipelineStatus);
            items.Add("compatibility.optionalIsolation=true;degradationSafe=true;unavailable=" + (unavailable.Length == 0 ? "none" : string.Join(",", unavailable)));
            items.Add("compatibility.runtimePath.mode=" + runtimeMode + ";override=" + (string.IsNullOrEmpty(runtimeOverride) ? "none" : runtimeOverride));
            foreach(var row in matrix) items.Add("compatibility.matrix." + row.dimension + "=" + row.current + ";status=" + row.status);
            foreach(var capability in capabilities)
                items.Add("compatibility.capability." + capability.id + "=status=" + capability.status + ";available=" + capability.available +
                    (string.IsNullOrEmpty(capability.version) ? "" : ";version=" + capability.version));
            foreach(var path in paths)
                items.Add("compatibility.path." + path.kind + "=valid=" + path.valid + ";exists=" + path.exists + ";spaces=" + path.spaces +
                    ";unicode=" + path.unicode + ";length=" + path.length + ";normalized=" + path.normalized);
            items.Add("compatibility.errors.count=" + errors.Length + ";codes=" + string.Join(",", errors.Select(e => e.code)));
            foreach(var plan in degradation) items.Add("compatibility.degradation=" + plan);
            foreach(var limitation in limitations) items.Add("compatibility.limitation=" + limitation);

            return new Report {
                version = packageVersion, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                overall = overall, unityVersion = unityVersion, unityMajorMinor = majorMinor, unityCompatibility = unityStatus,
                declaredUnity = declared, verifiedUnity = VerifiedUnity, platform = platform,
                platformCompatibility = platformStatus, operatingSystem = SystemInfo.operatingSystem,
                renderPipeline = pipelineName, renderPipelineType = pipelineType, renderPipelineStatus = pipelineStatus,
                runtimePathMode = runtimeMode, runtimePathOverride = runtimeOverride,
                verifiedPlatforms = VerifiedPlatforms, matrix = matrix.Take(12).ToArray(),
                capabilities = capabilities.Take(MaxCapabilities).ToArray(), paths = paths.Take(MaxPaths).ToArray(),
                errorManifest = errors.Take(MaxErrors).ToArray(), degradationPlan = degradation.Take(16).ToArray(),
                items = items.Take(MaxItems).ToArray(), limitations = limitations.Take(12).ToArray()
            };
        }

        private static string versionText(string value) => string.IsNullOrEmpty(value) ? "unknown" : value;

        public static string UnityCompatibilityStatus(string unityVersion)
        {
            string raw = (unityVersion ?? "").Trim();
            if(string.Equals(raw, VerifiedUnity, StringComparison.OrdinalIgnoreCase)) return "verified";
            string mm = MajorMinor(raw);
            if(mm == PackageUnity) return "compatible-unverified";
            return "outside-declared-range";
        }

        public static string PlatformCompatibilityStatus(string platform)
        {
            string value = (platform ?? "").Trim();
            return VerifiedPlatforms.Any(p => string.Equals(p, value, StringComparison.OrdinalIgnoreCase)) ? "verified" : "unverified";
        }

        public static string PipelineCompatibilityStatus(string pipelineType)
        {
            string type = (pipelineType ?? "").Trim();
            if(type.Length == 0 || string.Equals(type, "built-in", StringComparison.OrdinalIgnoreCase)) return "supported-built-in";
            if(type.IndexOf("Universal.UniversalRenderPipelineAsset", StringComparison.OrdinalIgnoreCase) >= 0 ||
               type.IndexOf("UniversalRenderPipelineAsset", StringComparison.OrdinalIgnoreCase) >= 0) return "supported-urp-observed";
            if(type.IndexOf("HighDefinition.HDRenderPipelineAsset", StringComparison.OrdinalIgnoreCase) >= 0 ||
               type.IndexOf("HDRenderPipelineAsset", StringComparison.OrdinalIgnoreCase) >= 0) return "supported-hdrp-unverified";
            return "custom-pipeline-unverified";
        }

        public static string MajorMinor(string unityVersion)
        {
            var match = Regex.Match((unityVersion ?? "").Trim(), "^(\\d+)\\.(\\d+)");
            return match.Success ? match.Groups[1].Value + "." + match.Groups[2].Value : "unknown";
        }

        public static bool IsPortablePath(string rawPath, out string normalized, out bool hasSpaces, out bool hasUnicode, out bool tooLong)
        {
            normalized = "";
            hasSpaces = false;
            hasUnicode = false;
            tooLong = false;
            if(string.IsNullOrWhiteSpace(rawPath)) return false;
            string raw = rawPath.Trim();
            if(raw.Any(ch => char.IsControl(ch))) return false;
            string[] segments = raw.Replace('\\', '/').Split(new[] {'/'}, StringSplitOptions.RemoveEmptyEntries);
            if(segments.Any(s => s == ".." || s == ".")) return false;
            hasSpaces = raw.Any(char.IsWhiteSpace);
            hasUnicode = raw.Any(ch => ch > 127);
            try
            {
                normalized = Path.GetFullPath(raw).Replace('\\', '/').TrimEnd('/');
                if(normalized.Length == 0) return false;
            }
            catch { return false; }
            tooLong = normalized.Length > 240;
            return !tooLong;
        }

        public static string NormalizePath(string rawPath)
        {
            try { return Path.GetFullPath(rawPath ?? "").Replace('\\', '/').TrimEnd('/'); }
            catch { return ""; }
        }

        public static string NormalizeRelative(string relative)
        {
            if(string.IsNullOrWhiteSpace(relative)) return "";
            string value = relative.Trim().Replace('\\', '/');
            while(value.StartsWith("./", StringComparison.Ordinal)) value = value.Substring(2);
            return string.Join("/", value.Split(new[] {'/'}, StringSplitOptions.RemoveEmptyEntries));
        }

        public static ErrorEntry FindError(string code)
        {
            if(string.IsNullOrWhiteSpace(code)) return null;
            return BuildErrorManifest().FirstOrDefault(e => string.Equals(e.code, code.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static ErrorEntry[] BuildErrorManifest() => new[] {
            E("UNITY_VERSION_UNVERIFIED", "warning", "Unity Editor version differs from the locally verified build.", "Run native smoke checks on this Unity version and report findings; do not assume identical behavior.", true),
            E("PLATFORM_UNVERIFIED", "warning", "Operating system platform has not been verified locally.", "Run the compatibility harness and Editor smoke tests natively on this operating system.", true),
            E("RENDER_PIPELINE_UNVERIFIED", "info", "Custom render pipeline detected outside built-in/URP/HDRP observation.", "Inspect camera and shader behavior in Play Mode; core Editor diagnostics remain read-only.", true),
            E("OPTIONAL_DEPENDENCY_UNAVAILABLE", "info", "Optional package or capability is not loaded in this project.", "Core editing and teaching remain available; install the optional package only if its feature is required.", false),
            E("PATH_NOT_PORTABLE", "warning", "Path contains traversal, control characters or invalid portability syntax.", "Use a rooted path without dot traversal or control characters; spaces and Unicode are supported.", true),
            E("PATH_TOO_LONG", "warning", "Normalized path exceeds the 240-character conservative budget.", "Use a shorter runtime or project root path before configuring storage.", true),
            E("RUNTIME_PATH_INVALID", "error", "Configured runtime path override cannot be used for portability checks.", "Point the runtime path override at a valid rooted directory path, then rerun compatibility.report.", true),
            E("PACKAGE_ROOT_UNAVAILABLE", "warning", "Resolved package installation path could not be observed.", "Verify Package Manager resolution and rerun environment/compatibility diagnostics.", true),
            E("NODE_RUNTIME_UNSUPPORTED", "warning", "Optional Node.js runtime for MCP adapter is missing or older than 18.", "Install Node.js 18+ for the optional stdio MCP adapter or use the documented file bridge fallback.", true),
            E("BRIDGE_PROTOCOL_MISMATCH", "error", "Bridge or MCP protocol version differs from the supported contract.", "Use matching package and MCP server versions; do not resend pending mutating requests.", true)
        };

        private static ErrorEntry E(string code, string severity, string meaning, string recovery, bool retryable) =>
            new ErrorEntry {code = code, severity = severity, meaning = meaning, recovery = recovery, retryable = retryable};

        private static Capability[] BuildCapabilities(out List<string> degradation)
        {
            var list = new List<Capability>();
            var degraded = new List<string>();
            degradation = degraded;
            void Add(string id, string area, Type type, string fallback, string detail = null, bool verified = false)
            {
                if(list.Count >= MaxCapabilities) return;
                bool available = type != null;
                string version = "";
                if(type != null)
                {
                    try { version = type.Assembly.GetName().Version != null ? type.Assembly.GetName().Version.ToString() : ""; }
                    catch { version = ""; }
                }
                var capability = new Capability {
                    id = id, area = area, available = available, verified = verified && available,
                    status = available ? "available" : "optional-unavailable", version = version ?? "",
                    detail = available ? (detail ?? "Runtime type detected.") : "Optional capability not loaded; core package degrades without failure.",
                    fallback = fallback
                };
                list.Add(capability);
                if(!available) degraded.Add(id + ":" + fallback);
            }
            Add("input-system", "input", AnyType("UnityEngine.InputSystem.InputSystem"),
                "Virtual input and Input System probes report unavailable; keyboard/mouse diagnostics limited to Editor APIs.");
            Add("cinemachine", "camera", AnyType("Cinemachine.CinemachineBrain") ?? AnyType("Cinemachine.CinemachineVirtualCamera"),
                "Camera transform/field-of-view diagnostics remain available without optional Cinemachine fields.");
            Add("ugui", "ui", AnyType("UnityEngine.UI.CanvasScaler") ?? AnyType("UnityEngine.UI.Selectable"),
                "Canvas/UI Toolkit diagnostics remain available; uGUI control counts report unavailable.");
            Add("ui-toolkit", "ui", AnyType("UnityEngine.UIElements.UIDocument") ?? AnyType("UnityEngine.UIElements.PanelSettings"),
                "UI Toolkit document probes report unavailable; no hard dependency is required.");
            Add("urp", "rendering", AnyType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset"),
                "Graphics settings/Camera observations remain; render pipeline specifics use built-in fallback.");
            Add("hdrp", "rendering", AnyType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset"),
                "Graphics settings/Camera observations remain; HDRP-specific shading is not probed.");
            Add("test-framework", "testing", AnyType("UnityEditor.TestTools.TestRunner.Callbacks.TestRunnerListener") ?? AnyType("UnityEngine.TestTools.UnityTestAttribute"),
                "Standalone replay harness uses its own Editor process; in-Editor test runner integration unavailable.");
            Add("timeline", "animation", AnyType("UnityEngine.Timeline.TimelineAsset") ?? AnyType("UnityEngine.Playables.PlayableDirector"),
                "Animator/Playables counts degrade to Animator diagnostics only.");
            Add("addressables", "assets", AnyType("UnityEngine.AddressableAssets.AddressableAssetSettings"),
                "Asset dependency diagnostics use standard Editor asset APIs without Addressables metadata.");
            Add("textmesh-pro", "ui", AnyType("TMPro.TMP_Text"),
                "Canvas/UI Toolkit diagnostics remain; TextMesh Pro component counts are omitted.");
            Add("code-analysis", "analysis", typeof(TutorCodeAnalysis),
                "Portable C# structural analysis is built into the package and requires no optional compiler package.", "Built-in lightweight structural/heuristic source analysis.", true);
            Add("adapters", "inspection", typeof(TutorAdapterHub),
                "Core inspection scopes remain available; optional adapters report unavailable.", "Built-in bounded adapter hub with optional-package reflection.", true);
            Add("controlled-editing", "editor", typeof(TutorControlledEditing),
                "Read-only inspection remains; permission-controlled editing unavailable.", "Built-in owned-fixture editor operations with explicit capability and approval.", true);
            Add("mcp-adapter", "ai-connectivity", AnyType("TutorStudy.TutorMcpMarker") ?? typeof(TutorEnvironment),
                "Use bundled local bridge fallback documented in tutor_guide topic=fallback; optional MCP adapter still requires Node 18+.", "Core package includes environment diagnostics; optional Node stdio server is packaged separately under Tools.", false);
            return list.ToArray();
        }

        private static PathCheck[] BuildPaths(string requestedOverride, string resolvedPackagePath, out string runtimeMode, out string runtimeOverride)
        {
            var paths = new List<PathCheck>();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string packageRoot = !string.IsNullOrWhiteSpace(resolvedPackagePath) ? resolvedPackagePath : Path.Combine(projectRoot, "Library", "PackageCache");
            string runtimeOverrideRaw = !string.IsNullOrWhiteSpace(requestedOverride) ? requestedOverride.Trim() :
                (Environment.GetEnvironmentVariable("TUTOR_STUDY_RUNTIME_PATH") ?? "").Trim();
            runtimeOverride = runtimeOverrideRaw;
            runtimeMode = runtimeOverrideRaw.Length > 0 ? "configurable-override" : "default-project-usersettings";
            string runtimePath = runtimeOverrideRaw.Length > 0 ? runtimeOverrideRaw : Path.Combine(projectRoot, "UserSettings", "TutorStudy");
            paths.Add(CheckPath("package-root", packageRoot, true));
            paths.Add(CheckPath("project-root", projectRoot, true));
            paths.Add(CheckPath("usersettings", Path.Combine(projectRoot, "UserSettings"), true));
            paths.Add(CheckPath("runtime-storage", runtimePath, runtimeOverrideRaw.Length == 0));
            return paths.ToArray();
        }

        private static PathCheck CheckPath(string kind, string raw, bool existsExpected)
        {
            string normalized = NormalizePath(raw);
            bool valid = IsPortablePath(raw, out string portableNormalized, out bool spaces, out bool unicode, out bool tooLong);
            bool exists = false;
            try { exists = !string.IsNullOrEmpty(normalized) && (Directory.Exists(normalized) || File.Exists(normalized)); } catch { }
            string detail;
            if(!valid)
            {
                if(tooLong) detail = "Path exceeds conservative 240-character portability budget.";
                else if(string.IsNullOrWhiteSpace(raw)) detail = "Path is empty.";
                else detail = "Path is not portable: check traversal segments, control characters or rooted syntax.";
            }
            else if(tooLong) detail = "Path exceeds conservative 240-character portability budget.";
            else if(!exists && existsExpected) detail = "Expected directory was not found; path is syntactically valid and remains read-only.";
            else detail = "Path syntax is portable" + (spaces ? "; contains spaces (supported)" : "") + (unicode ? "; contains Unicode (supported)" : "") + ".";
            return new PathCheck {
                kind = kind, path = raw ?? "", normalized = normalized, exists = exists, valid = valid,
                spaces = spaces, unicode = unicode, length = normalized.Length, detail = detail
            };
        }

        private static Type AnyType(string fullName)
        {
            try
            {
                return Type.GetType(fullName + ", Unity.InputSystem") ?? Type.GetType(fullName + ", UnityEditor.CoreModule") ??
                    Type.GetType(fullName + ", UnityEngine.CoreModule") ?? Type.GetType(fullName + ", UnityEngine") ??
                    Type.GetType(fullName + ", UnityEditor") ??
                    AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);
            }
            catch { return null; }
        }

        private static string Clean(string value, int max)
        {
            if(string.IsNullOrEmpty(value)) return "";
            string clean = new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return clean.Length <= max ? clean : clean.Substring(0, max - 3) + "...";
        }
    }
}
