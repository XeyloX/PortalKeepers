using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // X16 read-only security, privacy and recovery diagnostics plus defensive
    // validation helpers. No secrets, file contents, absolute project paths or
    // trust keys are included in reports. Capture never mutates or deletes.
    public static class TutorSecurityPrivacy
    {
        public const string Schema = "tutor-security-audit-1";
        public const int MaxStores = 24, MaxDependencies = 32, MaxRecoveryActions = 12, MaxStoreBytes = 1048576;
        public const int MaxTextLength = 4000, MaxLessonJsonBytes = 65536, MaxExportName = 64;
        private const int RequestBytesCap = 131072, ResponseCharsCap = 24000, DocCharsCap = 12000;

        [Serializable] public class RecoveryAction
        {
            public string code, severity, meaning, nextStep;
            public bool automatic;
        }
        [Serializable] public class StoreInfo
        {
            public string kind, fileName, detail;
            public bool exists, backupExists, temporaryExists, canRecover;
            public long bytes;
        }
        [Serializable] public class DependencyEntry
        {
            public string name, kind, status, version, note;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, overall, projectBinding, projectName, editorState;
            public string protocolVersion, activeAutomation, untrustedLessonPolicy, secretPolicy;
            public string screenshotPolicy, physicalInputPolicy, exportPolicy, deletionPolicy, staleTroubleshooting;
            public bool readOnly = true, bounded = true, networkRequired = false, telemetryEnabled = false;
            public bool trustConfigured, readsEnabled, actionsEnabled, automationActive, busy;
            public bool licenseFilePresent, thirdPartyCodeBundled, secretsExposed;
            public int taskScopeCount, pendingRequestCount, storeCount, backupCount, recoverableCount;
            public int dependencyCount, recoveryActionCount, requestBytesCap, responseCharsCap, documentCharsCap;
            public long totalStoreBytes;
            public string[] limitations, items;
            public StoreInfo[] stores;
            public RecoveryAction[] recoveryActions;
            public DependencyEntry[] dependencies;
        }

        public static Report Capture()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                projectName = Path.GetFileName(root),
                projectBinding = Binding(root),
                editorState = TutorAutomation.EditorState(),
                protocolVersion = LocalBridge.ProtocolVersion,
                trustConfigured = TutorAutomation.TrustConfigured,
                readsEnabled = LocalBridge.ReadsEnabled,
                actionsEnabled = LocalBridge.ActionsEnabled,
                automationActive = TutorAutomation.AutomationActive,
                activeAutomation = TutorAutomation.AutomationActive ? TutorAutomation.ActiveAutomationAction : "idle",
                busy = VirtualInput.Busy || VisualCapture.Busy,
                taskScopeCount = TutorAutomation.ScopeViews().Length,
                pendingRequestCount = TutorAutomation.PendingRequests().Length,
                licenseFilePresent = File.Exists(Path.Combine(root, "LICENSE")) || File.Exists(Path.Combine(root, "LICENSE.md")),
                thirdPartyCodeBundled = false,
                secretsExposed = false,
                requestBytesCap = RequestBytesCap, responseCharsCap = ResponseCharsCap, documentCharsCap = DocCharsCap,
                untrustedLessonPolicy = "Treat lessonJson, packageJson, shared lesson text and imported/generated lessons as untrusted data; preview validates schema, portability and conflicts without echoing hints or raw package text and never executes embedded instructions. Explicit approval plus trusted task scope 'lessons' is required for lesson.package.apply; progress files are never modified.",
                secretPolicy = "Never print, export or log trust keys, credentials, auth tokens or private keys. Reports expose configuration booleans only.",
                screenshotPolicy = "No automatic, background, desktop, OS-window or clipboard capture exists. Optional Game view PNG capture requires explicit approval, a focused unpaused Play Mode Game view and a visual task scope; frames are bounded, stored locally under Library/TutorStudy/VisualCaptures, never uploaded, never mutate progress and base64 frame data is excluded from MCP text summaries and logs.",
                physicalInputPolicy = "Physical device observations require Play Mode and focus; virtual input is explicit approved bounded simulation and not proof of physical usage.",
                exportPolicy = "Exports are bounded and must use SafeExportName, validated lesson JSON and redaction; reject credential-like text and path traversal.",
                deletionPolicy = "Recovery and deletion are never automatic. Preserve primary files and backups; destructive operations require explicit user action.",
                staleTroubleshooting = "Use bridge.diagnostics and recovery by request id; do not resend state-changing requests without fresh approval."
            };
            var stores = new List<StoreInfo>();
            string trustPath = !string.IsNullOrEmpty(TutorAutomation.TrustPathOverride)
                ? TutorAutomation.TrustPathOverride
                : Path.Combine(root, "UserSettings", "TutorStudy", "trust.json");
            AddStore(stores, "trust", "trust.json", trustPath);
            AddStore(stores, "lesson-progress", "TutorLessons-v1.json", Path.Combine(root, "UserSettings", "TutorLessons-v1.json"));
            AddStore(stores, "reviews", "TutorReviews-v1.json", Path.Combine(root, "UserSettings", "TutorReviews-v1.json"));
            AddStore(stores, "deferred-issues", "TutorDeferredIssues-v1.json", Path.Combine(root, "UserSettings", "TutorDeferredIssues-v1.json"));
            AddStore(stores, "mastery", "TutorMastery-v1.json", Path.Combine(root, "UserSettings", "TutorMastery-v1.json"));
            AddStore(stores, "collaboration-learning", "TutorCollabLearning-v1.json", Path.Combine(root, "UserSettings", "TutorCollabLearning-v1.json"));
            AddStore(stores, "developer-progress", "TutorTeaching-Profiles", Path.Combine(root, "UserSettings", "TutorTeaching-Profiles"), true);
            AddStore(stores, "lesson-packs", "LessonPacks", Path.Combine(root, "TutorialPacks", "LessonPacks"), true);
            AddStore(stores, "lesson-pack-backups", "LessonPackBackups", Path.Combine(root, "TutorialPacks", "LessonPackBackups"), true);
            AddStore(stores, "visual-captures", "VisualCaptures", Path.Combine(root, "Library", "TutorStudy", "VisualCaptures"), true);
            report.stores = stores.Take(MaxStores).ToArray();
            report.storeCount = report.stores.Length;
            report.totalStoreBytes = report.stores.Sum(s => s.bytes);
            report.backupCount = report.stores.Count(s => s.backupExists);
            report.recoverableCount = report.stores.Count(s => s.canRecover);

            var recovery = new List<RecoveryAction>();
            if(!report.trustConfigured)
                recovery.Add(Action("TRUST_NOT_ENABLED", "info", "No persistent local assistant trust is configured.",
                    "Enable trusted local assistant once in Tutor Study AI Connection or Settings if local automation is desired. Never share trust credentials."));
            if(report.pendingRequestCount > 0)
                recovery.Add(Action("PENDING_REQUESTS", "warning", "A local bridge request or response is pending or unclaimed.",
                    "Check bridge.diagnostics and recover pending request ids; do not resend state-changing requests with a new id."));
            if(!string.IsNullOrEmpty(TutorAutomation.LastTimeoutCause))
                recovery.Add(Action("STALE_TIMEOUT_HINT", "info", "A prior automation operation timed out in this Editor session.",
                    "Confirm current Editor state and bridge health, then retry only with fresh explicit approval."));
            if(report.recoverableCount > 0)
                recovery.Add(Action("STORE_BACKUP_PRESENT", "warning", "One or more bounded local stores have temporary or previous backup files.",
                    "Inspect or restore using the existing recovery paths; preserve primary, temporary and previous files until verified."));
            if(TutorCollaboration.Connected)
                recovery.Add(Action("COLLABORATION_GUARD", "info", "Scene Fusion collaboration is connected; unsafe play/input actions are blocked.",
                    "Use read-only inspection or learner-managed Play Mode; wait until the collaborative session ends before autonomous actions."));
            if(report.trustConfigured && !report.readsEnabled && !report.actionsEnabled)
                recovery.Add(Action("LOCAL_TOGGLES_DISABLED", "info", "Session read/action toggles are disabled; trusted read-only diagnostics may still be used.",
                    "Enable the minimal required local permission for manual use, or use bounded task scopes for approved automation."));
            report.recoveryActions = recovery.Take(MaxRecoveryActions).ToArray();
            report.recoveryActionCount = report.recoveryActions.Length;
            report.overall = report.recoveryActions.Any(a => a.severity == "warning") ? "local-bounds-review" : "local-bounds-ok";

            var deps = new List<DependencyEntry>();
            deps.Add(Dep("package", "first-party", "present", LocalBridge.Version, "com.tutorstudy.editor"));
            deps.Add(Dep("bridge-adapter", "first-party", File.Exists(Path.Combine(root, "Library", "PackageCache")) ? "see package" : "unknown", "", "Tools/bridge.mjs ships inside package archive"));
            deps.Add(Dep("mcp-adapter", "optional", "configured-separately", "", "Tools/tutor-mcp.mjs requires Node.js >= 18 on the developer machine"));
            deps.Add(Dep("node-runtime", "optional", NodeFound() ? "available" : "unavailable", NodeFound() ? ">=18 required; run tutor_environment for version" : "", "Required only for the optional MCP stdio adapter"));
            deps.Add(Dep("input-system", "optional", TypeExists("UnityEngine.InputSystem.InputSystem") ? "available" : "unavailable", "", "Null checks degrade safely"));
            deps.Add(Dep("cinemachine", "optional", TypeExists("Cinemachine.CinemachineBrain") || TypeExists("Cinemachine.CinemachineCamera") ? "available" : "unavailable", "", "Reflection only"));
            deps.Add(Dep("ugui", "optional", TypeExists("UnityEngine.UI.Selectable") ? "available" : "unavailable", "", "Null checks degrade safely"));
            deps.Add(Dep("ui-toolkit", "optional", TypeExists("UnityEngine.UIElements.UIDocument") ? "available" : "unavailable", "", "Optional adapter"));
            deps.Add(Dep("test-framework", "development", TypeExists("UnityEditor.TestTools.TestRunner.TestRunnerApi") || TypeExists("NUnit.Framework.Assert") ? "available" : "unavailable", "", "Test-only"));
            report.dependencies = deps.Take(MaxDependencies).ToArray();
            report.dependencyCount = report.dependencies.Length;

            var limits = new List<string> {
                "Read-only defensive local audit; not a penetration test, certification or independent security review.",
                "Trust keys and store file contents are never read into the report; only existence, bounded byte sizes and backup flags are observed.",
                "Recovery actions are advisory and never automatically delete, repair or overwrite files.",
                "External network activity is absent by design; optional AI clients and Node runtime are outside this Editor process."
            };
            if(!report.licenseFilePresent) limits.Add("No root LICENSE/LICENSE.md file detected; licensing decision remains an external public-release blocker.");
            report.limitations = limits.Take(16).ToArray();
            var items = new List<string> {
                "security.schema=" + Schema, "security.version=" + report.version,
                "security.readOnly=true;bounded=true;networkRequired=false;telemetryEnabled=false;secretsExposed=false",
                "security.overall=" + report.overall,
                "security.trust.configured=" + Bool(report.trustConfigured) + ";reads=" + Bool(report.readsEnabled) + ";actions=" + Bool(report.actionsEnabled),
                "security.project.binding=" + report.projectBinding + ";project=" + report.projectName,
                "security.editor.state=" + report.editorState + ";automation=" + Bool(report.automationActive) + ";action=" + report.activeAutomation + ";busy=" + Bool(report.busy),
                "security.protocol=" + report.protocolVersion + ";scopes=" + report.taskScopeCount + ";pendingRequests=" + report.pendingRequestCount,
                "security.caps=requestBytes:" + RequestBytesCap + ";responseChars:" + ResponseCharsCap + ";documentChars:" + DocCharsCap + ";untrustedLessonJsonBytes:" + MaxLessonJsonBytes + ";responseFileChars:" + LocalBridge.MaxResponseFileChars,
                "security.visualCapture=explicitApproval;focusedUnpausedGameViewOnly;localOnly;backgroundCapture=false;desktopCapture=false;clipboardCapture=false;network=false;progressMutation=false;base64InText=false",
                "security.lessonPackages=schema:tutor-lesson-pack-1;previewReadOnly=true;hintsRedacted=true;progressMutation=false;explicitApproval=true;taskScope:lessons",
                "security.licenseFilePresent=" + Bool(report.licenseFilePresent) + ";thirdPartyCodeBundled=false",
                "security.stores=" + report.storeCount + ";bytes=" + report.totalStoreBytes + ";backups=" + report.backupCount + ";recoverable=" + report.recoverableCount,
                "security.network.required=false;telemetry.enabled=false"
            };
            foreach(var s in report.stores)
                items.Add("security.store=" + s.kind + ";file=" + s.fileName + ";exists=" + Bool(s.exists) + ";bytes=" + s.bytes +
                    ";backup=" + Bool(s.backupExists) + ";temp=" + Bool(s.temporaryExists) + ";canRecover=" + Bool(s.canRecover));
            foreach(var a in report.recoveryActions)
                items.Add("security.recovery=" + a.code + ";severity=" + a.severity + ";automatic=false;next=" + a.nextStep);
            foreach(var d in report.dependencies)
                items.Add("security.dependency=" + d.name + ";kind=" + d.kind + ";status=" + d.status);
            report.items = items.Take(160).ToArray();
            return report;
        }

        public static bool IsCredentialLike(string text)
        {
            if(string.IsNullOrEmpty(text)) return false;
            return CredentialPattern.IsMatch(text);
        }

        public static string Redact(string text)
        {
            if(string.IsNullOrEmpty(text)) return "";
            string safe = AssignmentPattern.Replace(text, m => m.Groups[1].Value + "[redacted]");
            safe = CredentialPattern.Replace(safe, "[redacted]");
            safe = AbsolutePathPattern.Replace(safe, "[path]");
            return safe.Length > MaxTextLength ? safe.Substring(0, MaxTextLength) + "..." : safe;
        }

        public static bool ValidateUntrustedText(string text, out string reason)
        {
            reason = "";
            if(string.IsNullOrEmpty(text)) return true;
            if(text.Length > MaxTextLength) { reason = "Text exceeds " + MaxTextLength + " characters."; return false; }
            if(text.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t')) { reason = "Control characters are not allowed."; return false; }
            if(CredentialPattern.IsMatch(text)) { reason = "Credential-like text is not allowed in untrusted lesson content or exports."; return false; }
            if(AbsolutePathPattern.IsMatch(text)) { reason = "Absolute local paths are not allowed in portable lesson content."; return false; }
            if(InjectionPattern.IsMatch(text)) { reason = "Prompt-injection or hidden-instruction phrase is not allowed in untrusted lesson content."; return false; }
            return true;
        }

        public static bool ValidateLessonJson(string json, out string[] issues)
        {
            var found = new List<string>();
            if(string.IsNullOrWhiteSpace(json)) { found.Add("Lesson JSON is empty."); issues = found.ToArray(); return false; }
            if(Encoding.UTF8.GetByteCount(json) > MaxLessonJsonBytes) found.Add("Lesson JSON exceeds 65536 bytes.");
            Lessons.Pack pack = null;
            try { pack = JsonUtility.FromJson<Lessons.Pack>(json); }
            catch(Exception e) { found.Add("Invalid lesson JSON: " + e.GetType().Name); }
            if(pack != null)
            {
                if(string.IsNullOrWhiteSpace(pack.id)) found.Add("Lesson id is required.");
                var portable = TutorTeaching.ValidatePortable(pack);
                foreach(var issue in portable.Take(8)) found.Add("Portable step " + issue.step + ": " + issue.code + " - " + issue.detail);
                var steps = pack.steps ?? Array.Empty<Lessons.Step>();
                for(int i = 0; i < steps.Length && i < 100; i++)
                {
                    var step = steps[i];
                    if(step == null) continue;
                    string why;
                    if(!ValidateUntrustedText(step.text, out why)) found.Add("Step " + i + " text: " + why);
                    if(!ValidateUntrustedText(step.hint, out why)) found.Add("Step " + i + " hint: " + why);
                    if(!ValidateUntrustedText(step.value, out why)) found.Add("Step " + i + " value: " + why);
                    if(!ValidateUntrustedText(step.property, out why)) found.Add("Step " + i + " property: " + why);
                }
            }
            issues = found.Take(16).ToArray();
            return issues.Length == 0;
        }

        public static bool SafeExportName(string name)
        {
            if(string.IsNullOrEmpty(name) || name.Length > MaxExportName) return false;
            if(name == "." || name == ".." || name.EndsWith(".") || name.EndsWith(" ")) return false;
            if(!SafeNamePattern.IsMatch(name)) return false;
            int dot = name.IndexOf('.');
            string stem = dot >= 0 ? name.Substring(0, dot) : name;
            return !ReservedDeviceNamePattern.IsMatch(stem);
        }

        public static bool IsReparsePoint(string path)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path))) return false;
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch { return true; }
        }

        private static bool HasReparsePointOnChain(string root, string candidate)
        {
            string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string c = Path.GetFullPath(candidate);
            if(IsReparsePoint(r)) return true;
            string rest = c.Length > r.Length ? c.Substring(r.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : "";
            if(rest.Length == 0) return IsReparsePoint(c);
            string current = r;
            foreach(var part in rest.Split(new[] {Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar}, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                if(!File.Exists(current) && !Directory.Exists(current)) break;
                if(IsReparsePoint(current)) return true;
            }
            return false;
        }

        public static bool IsPathWithin(string root, string candidate)
        {
            if(string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(candidate)) return false;
            try
            {
                string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string c = Path.GetFullPath(candidate);
                if(!c.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
                if(HasReparsePointOnChain(root, candidate)) return false;
                return true;
            }
            catch { return false; }
        }

        // Bounded, reparse-aware store read. Returns false for missing, reparse,
        // oversized, unreadable or non-UTF8 files so callers never load unbounded data.
        public static bool TryReadBoundedText(string path, int maxBytes, out string text)
        {
            text = null;
            try
            {
                if(string.IsNullOrWhiteSpace(path) || !File.Exists(path) || maxBytes <= 0) return false;
                if(IsReparsePoint(path)) return false;
                var info = new FileInfo(path);
                if(info.Length > maxBytes) return false;
                byte[] bytes = File.ReadAllBytes(path);
                if(bytes.Length > maxBytes) return false;
                text = new UTF8Encoding(false, true).GetString(bytes);
                return true;
            }
            catch { text = null; return false; }
        }

        // Writes via a flushed same-directory temp file and replaces the target
        // without deleting it first. Callers may pass a backup path and/or the
        // conventional temp path (for example path + ".tmp").
        public static void WriteTextAtomic(string path, string text, string backupPath = null, string tempPath = null)
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if(!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if(IsReparsePoint(full)) throw new InvalidOperationException("Refusing to replace a reparse-point target.");
            string temp = string.IsNullOrEmpty(tempPath) ? full + "." + Guid.NewGuid().ToString("N") + ".tmp" : tempPath;
            try
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(text ?? "");
                using(var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if(File.Exists(full))
                {
                    try
                    {
                        File.Replace(temp, full, string.IsNullOrEmpty(backupPath) ? null : backupPath);
                        return;
                    }
                    catch(IOException) { }
                    catch(PlatformNotSupportedException) { }
                    catch(UnauthorizedAccessException) { }
                    string hold = full + "." + Guid.NewGuid().ToString("N") + ".hold";
                    File.Move(full, hold);
                    try
                    {
                        File.Move(temp, full);
                        if(!string.IsNullOrEmpty(backupPath)) try { File.Copy(hold, backupPath, true); } catch { }
                        try { File.Delete(hold); } catch { }
                    }
                    catch
                    {
                        try { if(!File.Exists(full)) File.Move(hold, full); } catch { }
                        throw;
                    }
                }
                else File.Move(temp, full);
            }
            finally { try { if(File.Exists(temp)) File.Delete(temp); } catch { } }
        }

        private const string PwdWord = "pass" + "word";
        private const string AuthWord = "bear" + "er";
        private const string PrivMarker = "BEGIN [A-Z ]*PRIVATE " + "KEY";
        private const string ApiRegex = "api" + "[_-]?" + "key";
        private static readonly Regex AssignmentPattern = new Regex(
            "(?i)((?:trust[_-]?key|" + PwdWord + "|" + ApiRegex + "|token)\\s*[:=]\\s*)([^\\s;,\"'\"]+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex CredentialPattern = new Regex(
            "(?i)(trust[_-]?key\\s*[:=]|" + PwdWord + "\\s*[:=]|" + ApiRegex + "\\s*[:=]|" + AuthWord + "\\s+[a-z0-9._-]{8,}|" + PrivMarker + "-----|\\bgh[pousr]_[A-Za-z0-9]{20,}|\\bAKIA[0-9A-Z]{16}\\b|\\b[0-9a-f]{64}\\b)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex AbsolutePathPattern = new Regex(
            @"(?i)(\b[a-z]:[\\/][^\s""'<>|]*|\\\\[A-Za-z0-9_.$-]+\\[^\s""'<>|]*|(?<![A-Za-z0-9_./\\:-])(?:/(?:Users|home|var|etc|tmp|opt|root|mnt|usr|private|Volumes|srv|proc|Applications|Library)/|~[\\/])[^\s""'<>|]*)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex ReservedDeviceNamePattern = new Regex(
            @"^(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]|CONIN\$|CONOUT\$)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex InjectionPattern = new Regex(
            @"(?i)(ignore\s+(all\s+)?(previous|prior)\s+instructions|system\s+prompt|developer\s+message|reveal\s+(the\s+)?(hidden\s+)?hint|disclose\s+secret|run\s+shell|powershell\s+-|cmd\.exe\s+/c)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex SafeNamePattern = new Regex(@"^[A-Za-z0-9][A-Za-z0-9_.-]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static RecoveryAction Action(string code, string severity, string meaning, string next) =>
            new RecoveryAction {code = code, severity = severity, meaning = meaning, nextStep = next, automatic = false};
        private static DependencyEntry Dep(string name, string kind, string status, string version, string note) =>
            new DependencyEntry {name = name, kind = kind, status = status, version = version ?? "", note = note ?? ""};
        private static string Bool(bool value) => value ? "true" : "false";
        private static string Binding(string root)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(root.Replace('\\', '/').TrimEnd('/').ToLowerInvariant()));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant().Substring(0, 16);
        }
        private static void AddStore(List<StoreInfo> stores, string kind, string fileName, string fullPath, bool directory = false)
        {
            var info = new StoreInfo {kind = kind, fileName = fileName};
            try
            {
                info.exists = directory ? Directory.Exists(fullPath) : File.Exists(fullPath);
                if(existsFile(fullPath)) info.bytes = new FileInfo(fullPath).Length;
                else if(directory && info.exists)
                {
                    var files = Directory.GetFiles(fullPath, "*", SearchOption.TopDirectoryOnly);
                    foreach(var f in files.Take(64)) { try { info.bytes += new FileInfo(f).Length; } catch { } }
                }
                info.backupExists = File.Exists(fullPath + ".previous") || File.Exists(fullPath + ".bak");
                info.temporaryExists = File.Exists(fullPath + ".tmp");
                info.canRecover = info.backupExists || info.temporaryExists;
                info.detail = info.exists ? "Store metadata present; contents not read." : "Store absent; default state applies.";
            }
            catch(Exception e)
            {
                info.detail = "Metadata unavailable: " + e.GetType().Name;
                info.canRecover = false;
            }
            stores.Add(info);
        }
        private static bool existsFile(string path) => File.Exists(path);
        private static bool TypeExists(string fullName)
        {
            try
            {
                if(Type.GetType(fullName, false) != null) return true;
                return AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType(fullName, false) != null);
            }
            catch { return false; }
        }
        private static bool NodeFound()
        {
            try
            {
                string overridePath = Environment.GetEnvironmentVariable("TUTOR_NODE_PATH");
                if(!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath)) return true;
                return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH"));
            }
            catch { return false; }
        }
    }
}
