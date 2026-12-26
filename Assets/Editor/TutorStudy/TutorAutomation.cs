using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Persistent local trust, task-scoped authorization, discovery, diagnostics
    // and autonomous Play Mode operations. No network services are used.
    [InitializeOnLoad]
    public static class TutorAutomation
    {
        [Serializable] public class TrustConfig
        {
            public bool enabled;
            public string clientId, trustKey, createdUtc;
        }
        [Serializable] public class TaskScope
        {
            public string clientId, capability, requestId;
            public double expiresUnix;
        }
        [Serializable] public class ScopeList { public List<TaskScope> items = new List<TaskScope>(); }
        [Serializable] public class ScopeView
        {
            public string capability, clientId, requestId;
            public double expiresInSeconds;
        }
        [Serializable] public class BridgeManifest
        {
            public string protocolVersion = "tutor-study-bridge-2";
            public string schema = "tutor-study-bridge-1";
            public string packageName, version, projectPath, projectName, unityVersion, editorPid, editorId, registryFile;
            public string state, requestDirectory, requestFile, responsePattern, trustConfigured, trustedClientId, trustState;
            public string sceneFusion, scene, updatedUtc, lastContactUtc;
            public bool readsEnabled, actionsEnabled, inputSystem;
            public long heartbeatUnix;
            public int taskScopeCount, trustedClientCount;
            public string[] capabilities, optionalDependencies, pendingRequests, blockedUnderCollaboration, safeOperations;
            public string collaborationMode, playOwner;
        }
        [Serializable] private class Driver
        {
            public bool active, ownedPlay, force, trusted;
            public string id, action, stage, detail, clientId, finalStatus, finalDetail;
            public long startedMs, deadlineMs;
            public int readyTicks;
            public bool dirtyBefore;
            public RuntimeChecks.Step[] steps;
            public RuntimeChecks.Check[] checks;
        }

        private const string ScopeKey = "TutorStudy.TaskScopes.1";
        private const string DriverKey = "TutorStudy.Automation.1";
        private const string OwnedKey = "TutorStudy.OwnedPlay.1";
        private const string LastContactKey = "TutorStudy.LastContactUtc.1";
        private const string LastResponseMsKey = "TutorStudy.LastResponseMs.1";
        private const string LastTimeoutKey = "TutorStudy.LastTimeoutCause.1";
        private const string EditorIdKey = "TutorStudy.EditorId.1";
        private const double AutomationTimeoutMs = 30000d;
        private static readonly long ProcessStartTicks = DateTime.UtcNow.Ticks;
        public static bool IsAssetImportWorker
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                for(int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if(string.Equals(a, "-adb2", StringComparison.OrdinalIgnoreCase) ||
                       a.IndexOf("AssetImportWorker", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                return false;
            }
        }
        private static Driver driver;
        private static double nextHeartbeat;
        private static Func<string> sceneFusionProbe;
        private static long heartbeatUnix;
        private static string lastContactUtc = "";
        private static float lastResponseMs;
        private static string lastTimeoutCause = "";
        public static bool LastRevocationIncomplete {get; private set;}
        public static string LastRevocationError {get; private set;} = "";

        static TutorAutomation()
        {
            if(IsAssetImportWorker) return;
            driver = LoadDriver();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.quitting -= RemoveRegistry;
            EditorApplication.quitting += RemoveRegistry;
            PublishDiscovery();
        }

        public static string ProjectPath => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static string Version
        {
            get
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TutorAutomation).Assembly);
                return info != null && info.name == "com.tutorstudy.editor" ? info.version : "source";
            }
        }
        public static long HeartbeatUnix => heartbeatUnix;
        public static string LastContactUtc => lastContactUtc;
        public static float LastResponseMs => lastResponseMs;
        public static string LastTimeoutCause => lastTimeoutCause;
        public static bool AutomationActive => driver != null && driver.active;
        public static string ActiveAutomationId => driver != null && driver.active ? driver.id : "";
        public static string ActiveAutomationAction => driver != null && driver.active ? driver.action : "";
        public static string ActiveAutomationClientId => driver != null && driver.active ? driver.clientId : "";
        public static bool OwnedPlay => SessionState.GetBool(OwnedKey, false);

        public static string TrustPathOverride;
        public static string RegistryFile => RegistryPath;
        private static string TrustPath => string.IsNullOrEmpty(TrustPathOverride) ? Path.Combine(ProjectPath, "UserSettings", "TutorStudy", "trust.json") : TrustPathOverride;
        private static string ManifestPath => Path.Combine(ProjectPath, "Library", "TutorStudy", "bridge.json");
        private static string RegistryDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UnityTutor", "editors");
        private static string EditorId
        {
            get
            {
                var id = SessionState.GetString(EditorIdKey, "");
                if(string.IsNullOrEmpty(id))
                {
                    id = Guid.NewGuid().ToString("N");
                    SessionState.SetString(EditorIdKey, id);
                }
                return id;
            }
        }
        private static string RegistryPath
        {
            get
            {
                using(var sha = SHA256.Create())
                {
                    string canonical = ProjectPath.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
                    string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(canonical)))
                        .Replace("-", "").ToLowerInvariant();
                    return Path.Combine(RegistryDirectory, hash.Substring(0, 20) + ".json");
                }
            }
        }
        private static long NowSeconds() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        private static TrustConfig ToTrustConfig(TutorTrust.ClientCredential credential)
        {
            if(credential == null) return null;
            return new TrustConfig {
                enabled = true, clientId = credential.clientId, trustKey = credential.trustKey, createdUtc = credential.createdUtc
            };
        }
        public static TrustConfig LoadTrust()
        {
            // Compatibility view for single-client callers. Actual authentication
            // always checks the matching per-client record in TutorTrust.
            return ToTrustConfig(TutorTrust.GetFirstActiveClient(TrustPath));
        }
        public static bool TrustConfigured => TutorTrust.HasConfiguredTrust(TrustPath);
        public static int TrustedClientCount => TutorTrust.CountActiveClients(TrustPath);
        public static TutorTrust.StoreStatus TrustStatus() => TutorTrust.GetStatus(TrustPath);
        public static TrustConfig EnableTrust() => EnableTrust("local-assistant");
        public static TrustConfig EnableTrust(string clientId)
        {
            string identity = (clientId ?? "").Trim();
            TutorTrust.ValidateClientId(identity);
            var credential = TutorTrust.EnableClient(TrustPath, identity);
            ClearClientScopes(identity);
            LastRevocationIncomplete = false;
            LastRevocationError = "";
            PublishDiscovery();
            return ToTrustConfig(credential);
        }
        public static TutorTrust.MigrationResult MigrateLegacyTrust()
        {
            var result = TutorTrust.MigrateLegacy(TrustPath);
            PublishDiscovery();
            return result;
        }
        public static void RevokeTrust()
        {
            try
            {
                try { LocalBridge.StopDependentOperations("Trust revoked."); } catch { }
                ClearAllScopes();
            }
            finally
            {
                TutorTrust.RevocationResult result;
                try { result = TutorTrust.RevokeAll(TrustPath); }
                catch(Exception e) { result = new TutorTrust.RevocationResult {complete = false, error = e.GetType().Name}; }
                ClearAllScopes();
                LastRevocationError = result.complete ? "" : (string.IsNullOrEmpty(result.error) ? "revocation-failed" : result.error);
                LastRevocationIncomplete = !result.complete;
                PublishDiscovery();
            }
        }
        public static void RevokeTrust(string clientId)
        {
            string identity = (clientId ?? "").Trim();
            TutorTrust.ValidateClientId(identity);
            try
            {
                try { LocalBridge.StopDependentOperations("Trust revoked for client.", identity); } catch { }
                ClearClientScopes(identity);
            }
            finally
            {
                TutorTrust.RevocationResult result;
                try { result = TutorTrust.RevokeClient(TrustPath, identity); }
                catch(Exception e) { result = new TutorTrust.RevocationResult {complete = false, error = e.GetType().Name}; }
                ClearClientScopes(identity);
                LastRevocationError = result.complete ? "" : (string.IsNullOrEmpty(result.error) ? "revocation-failed" : result.error);
                LastRevocationIncomplete = !result.complete;
                PublishDiscovery();
            }
        }
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Assistant Trust/Enable trusted local assistant")]
        public static void EnableTrustMenu()
        {
            EnableTrust();
            Debug.Log("Tutor Study: trusted local assistant enabled for this project.");
        }
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Assistant Trust/Migrate legacy single-client trust")]
        public static void MigrateLegacyTrustMenu()
        {
            var result = MigrateLegacyTrust();
            if(result.migrated) Debug.Log("Tutor Study: legacy local trust migrated to per-client trust.");
            else if(result.alreadyCurrent) Debug.Log("Tutor Study: local trust already uses per-client trust.");
            else Debug.LogWarning("Tutor Study: legacy local trust was not migrated (" + result.error + "); no legacy credentials are accepted.");
        }
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Assistant Trust/Revoke trusted local assistant and task scopes")]
        public static void RevokeTrustMenu()
        {
            RevokeTrust();
            if(LastRevocationIncomplete) Debug.LogWarning("Tutor Study: local trust revoked in-session, but trust file removal/neutralization requires attention: " + LastRevocationError + ". Restart-blocked trust is rejected until resolved.");
            else Debug.Log("Tutor Study: trusted local assistant and task scopes revoked.");
        }
        public static string AuthenticatedClientId(LocalBridge.Request request)
        {
            if(request == null || string.IsNullOrWhiteSpace(request.clientId) || string.IsNullOrWhiteSpace(request.trustKey)) return null;
            var credential = TutorTrust.Authenticate(TrustPath, request.clientId, request.trustKey);
            return credential != null ? credential.clientId : null;
        }
        public static bool IsTrustedRequest(LocalBridge.Request request)
        {
            return AuthenticatedClientId(request) != null;
        }
        public static bool IsTrustedWithCapability(LocalBridge.Request request, string capability)
        {
            string clientId = AuthenticatedClientId(request);
            return clientId != null && HasScope(clientId, capability);
        }

        private static ScopeList LoadScopes()
        {
            var list = new ScopeList();
            string json = SessionState.GetString(ScopeKey, "");
            if(!string.IsNullOrEmpty(json))
            {
                try { list = JsonUtility.FromJson<ScopeList>(json) ?? new ScopeList(); }
                catch { list = new ScopeList(); }
            }
            if(list.items == null) list.items = new List<TaskScope>();
            return list;
        }
        private static void SaveScopes(ScopeList list) => SessionState.SetString(ScopeKey, JsonUtility.ToJson(list));
        private static bool PruneScopes(ScopeList list)
        {
            double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;
            int removed = list.items.RemoveAll(s => s == null || s.expiresUnix <= now);
            return removed > 0;
        }
        public static bool HasScope(string clientId, string capability)
        {
            var list = LoadScopes();
            bool changed = PruneScopes(list);
            if(changed) SaveScopes(list);
            return !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(capability) &&
                list.items.Any(s => string.Equals(s.clientId, clientId, StringComparison.Ordinal) &&
                    string.Equals(s.capability, capability, StringComparison.OrdinalIgnoreCase));
        }
        public static ScopeView[] AddScopes(string clientId, string[] capabilities, int ttlSeconds, string requestId)
        {
            if(string.IsNullOrWhiteSpace(clientId)) throw new ArgumentException("clientId is required");
            if(capabilities == null || capabilities.Length == 0) throw new ArgumentException("capabilities are required");
            if(capabilities.Length > 8) throw new ArgumentException("Too many capabilities");
            var requested = new List<string>();
            foreach(var raw in capabilities)
            {
                string cap = (raw ?? "").Trim().ToLowerInvariant();
                if(cap != "playmode" && cap != "input" && cap != "edit" && cap != "visual" && cap != "lessons") throw new ArgumentException("Unsupported capability: " + raw);
                if(!requested.Contains(cap)) requested.Add(cap);
            }
            int ttl = ttlSeconds <= 0 ? 300 : ttlSeconds;
            if(ttl < 1 || ttl > 3600) throw new ArgumentException("ttlSeconds must be between 1 and 3600");
            var list = LoadScopes();
            PruneScopes(list);
            double expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + ttl;
            foreach(string cap in requested)
            {
                list.items.RemoveAll(s => string.Equals(s.clientId, clientId, StringComparison.Ordinal) &&
                    string.Equals(s.capability, cap, StringComparison.OrdinalIgnoreCase));
                list.items.Add(new TaskScope {clientId = clientId, capability = cap, requestId = requestId, expiresUnix = expires});
            }
            SaveScopes(list);
            PublishDiscovery();
            return ScopeViews();
        }
        public static void ClearClientScopes(string clientId)
        {
            var list = LoadScopes();
            if(!string.IsNullOrWhiteSpace(clientId))
                list.items.RemoveAll(s => string.Equals(s.clientId, clientId, StringComparison.Ordinal));
            else list.items.Clear();
            SaveScopes(list);
            PublishDiscovery();
        }
        public static void ClearAllScopes() => ClearClientScopes(null);
        public static ScopeView[] ScopeViews()
        {
            var list = LoadScopes();
            bool changed = PruneScopes(list);
            if(changed) SaveScopes(list);
            double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;
            return list.items.Select(s => new ScopeView {
                capability = s.capability, clientId = s.clientId, requestId = s.requestId,
                expiresInSeconds = Math.Max(0, Math.Round(s.expiresUnix - now, 1))
            }).ToArray();
        }

        private static bool CompilationFailed()
        {
            try
            {
                var utility = typeof(EditorUtility).GetProperty("scriptCompilationFailed", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if(utility != null && utility.PropertyType == typeof(bool)) return (bool)utility.GetValue(null, null);
                var application = typeof(EditorApplication).GetProperty("isCompilationFailed", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if(application != null && application.PropertyType == typeof(bool)) return (bool)application.GetValue(null, null);
            }
            catch { }
            return false;
        }
        public static string EditorState()
        {
            if(EditorApplication.isCompiling) return "compiling";
            if(CompilationFailed()) return "compilationFailed";
            if(EditorApplication.isUpdating) return "importing";
            if(EditorApplication.isPlaying)
                return EditorApplication.isPaused ? "paused" : "playing";
            if(EditorApplication.isPlayingOrWillChangePlaymode) return "transitioning";
            return "edit";
        }
        public static bool AnySceneDirty()
        {
            for(int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if(scene.isLoaded && scene.isDirty) return true;
            }
            return false;
        }
        public static string CurrentSceneName()
        {
            var scene = SceneManager.GetActiveScene();
            return scene.IsValid() ? scene.name : "";
        }
        public static void TouchContact()
        {
            lastContactUtc = DateTime.UtcNow.ToString("o");
            SessionState.SetString(LastContactKey, lastContactUtc);
        }
        public static void RecordResponse(float milliseconds) => lastResponseMs = milliseconds;
        public static void SetLastTimeout(string cause) => lastTimeoutCause = cause ?? "";
        private static string LastContact()
        {
            if(string.IsNullOrEmpty(lastContactUtc)) lastContactUtc = SessionState.GetString(LastContactKey, "");
            return lastContactUtc;
        }

        public static string[] PendingRequests()
        {
            var list = new List<string>();
            try
            {
                if(File.Exists(Path.Combine(LocalBridge.Root, "request.json"))) list.Add("request.json");
                if(Directory.Exists(LocalBridge.Root))
                    foreach(var f in Directory.GetFiles(LocalBridge.Root, "read-*.tmp")) {
                        string name = Path.GetFileNameWithoutExtension(f);
                        if(!string.IsNullOrEmpty(LocalBridge.CurrentProcessingId) && name == "read-" + LocalBridge.CurrentProcessingId) continue;
                        list.Add(name);
                    }
            }
            catch { }
            if(driver != null && driver.active) list.Add("automation:" + driver.id);
            if(LocalBridge.ActiveInputIdValue.Length > 0) list.Add("input:" + LocalBridge.ActiveInputIdValue);
            if(LocalBridge.ActiveVisualIdValue.Length > 0) list.Add("visual:" + LocalBridge.ActiveVisualIdValue);
            return list.ToArray();
        }
        public static string[] Diagnostics()
        {
            var trustStatus = TutorTrust.GetStatus(TrustPath);
            var list = new List<string> {
                "state=" + EditorState(),
                "protocol=" + LocalBridge.ProtocolVersion,
                "tutorVersion=" + Version,
                "projectPath=" + ProjectPath,
                "heartbeatUnix=" + heartbeatUnix,
                "lastContactUtc=" + (string.IsNullOrEmpty(LastContact()) ? "never" : LastContact()),
                "lastResponseMs=" + lastResponseMs.ToString("F1"),
                "pendingRequests=" + string.Join(",", PendingRequests()),
                "scene=" + CurrentSceneName(),
                "dirty=" + (AnySceneDirty() ? "true" : "false"),
                "readsEnabled=" + (LocalBridge.ReadsEnabled ? "true" : "false"),
                "actionsEnabled=" + (LocalBridge.ActionsEnabled ? "true" : "false"),
                "trustConfigured=" + (trustStatus.configured ? "true" : "false"),
                "trustedClients=" + trustStatus.activeClients,
                "trustedClient=" + (trustStatus.configured && trustStatus.clients.Length > 0 ? trustStatus.clients[0].clientId : "none"),
                "trustState=" + trustStatus.state,
                "inputSystem=" + (VirtualInput.Available ? "available" : "unavailable"),
                "sceneFusion=" + SceneFusionStatus(),
                "collaborationMode=" + TutorCollaboration.Mode,
                "playOwner=" + TutorCollaboration.PlayOwner,
                "collaborationPolicy=" + TutorCollaboration.Guideline,
                "automation=" + (driver != null && driver.active ? driver.id + ":" + driver.action + ":" + driver.stage : "idle"),
                "lastTimeoutCause=" + (string.IsNullOrEmpty(lastTimeoutCause) ? "none" : lastTimeoutCause),
                "recovery=" + RecoveryHint()
            };
            foreach(var scope in ScopeViews())
                list.Add("scope=" + scope.capability + " client=" + scope.clientId + " expiresIn=" + scope.expiresInSeconds + "s");
            return list.ToArray();
        }
        private static string RecoveryHint()
        {
            if(EditorApplication.isCompiling) return "Wait for script compilation to finish, then retry status.";
            if(CompilationFailed()) return "Fix compilation errors and wait for reload before sending requests.";
            if(EditorApplication.isUpdating) return "Wait for asset import to finish before retrying.";
            var trustStatus = TutorTrust.GetStatus(TrustPath);
            if(trustStatus.migrationRequired) return "Legacy single-client trust requires explicit migration before credentials are accepted.";
            if(!trustStatus.configured) return "Enable Tools > Unity Tutor > Enable trusted local assistant once, or use session toggles.";
            if(ScopeViews().Length == 0) return "Send task.begin with required capabilities before Play, input or visual capture actions.";
            return "Ready";
        }

        public static void CancelActive(string detail, string clientId = null)
        {
            if(driver == null || !driver.active) return;
            if(!string.IsNullOrEmpty(clientId) && !string.Equals(driver.clientId, clientId, StringComparison.Ordinal)) return;
            Fail(string.IsNullOrWhiteSpace(detail) ? "Operation cancelled." : detail);
        }
        public static void RegisterSceneFusionProbe(Func<string> probe)
        {
            sceneFusionProbe = probe;
            PublishDiscovery();
        }
        public static string SceneFusionStatus()
        {
            if(sceneFusionProbe != null)
            {
                try { return sceneFusionProbe() ?? "unknown"; }
                catch { return "probe-error"; }
            }
            try
            {
                Type type = null;
                foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    type = assembly.GetType("KS.SceneFusion.Client.Unity.Editor.SceneFusion", false);
                    if(type != null) break;
                }
                if(type == null) return "not-installed";
                object instance = null;
                if(typeof(UnityEngine.Object).IsAssignableFrom(type))
                {
                    var found = Resources.FindObjectsOfTypeAll(type);
                    if(found != null && found.Length > 0) instance = found[0];
                }
                if(instance == null)
                {
                    var property = type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if(property != null && property.CanRead)
                    {
                        try { instance = property.GetValue(null, null); } catch { }
                    }
                }
                if(instance == null) return "disconnected";
                object service = ReadMember(instance, type, "Service");
                if(service == null) return "disconnected";
                object connected = ReadMember(service, service.GetType(), "IsConnected");
                return connected is bool b ? (b ? "connected" : "disconnected") : "unknown";
            }
            catch { return "probe-error"; }
        }
        private static object ReadMember(object target, Type type, string name)
        {
            while(type != null)
            {
                var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if(property != null && property.CanRead) return property.GetValue(target, null);
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if(field != null) return field.GetValue(target);
                type = type.BaseType;
            }
            return null;
        }

        public static void PublishDiscovery()
        {
            if(IsAssetImportWorker) return;
            try
            {
                heartbeatUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                string manifestText = JsonUtility.ToJson(BuildManifest(), true);
                Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath));
                WriteAtomic(ManifestPath, manifestText);
                Directory.CreateDirectory(RegistryDirectory);
                WriteAtomic(RegistryPath, manifestText);
            }
            catch(Exception e) { Debug.LogWarning("Tutor Study discovery update failed: " + e.GetType().Name); }
        }
        private static BridgeManifest BuildManifest()
        {
            var scopes = ScopeViews();
            var trustStatus = TutorTrust.GetStatus(TrustPath);
            var manifest = new BridgeManifest {
                protocolVersion = LocalBridge.ProtocolVersion,
                packageName = "com.tutorstudy.editor",
                version = Version,
                projectPath = ProjectPath,
                projectName = new DirectoryInfo(ProjectPath).Name,
                unityVersion = Application.unityVersion,
                editorPid = System.Diagnostics.Process.GetCurrentProcess().Id.ToString(),
                editorId = EditorId,
                registryFile = RegistryPath,
                state = EditorState(),
                requestDirectory = LocalBridge.Root,
                requestFile = "request.json",
                responsePattern = "<id>.json",
                trustConfigured = trustStatus.configured ? "true" : "false",
                trustedClientId = trustStatus.configured && trustStatus.clients.Length > 0 ? trustStatus.clients[0].clientId : "none",
                trustState = trustStatus.state,
                trustedClientCount = trustStatus.activeClients,
                sceneFusion = SceneFusionStatus(),
                scene = CurrentSceneName(),
                updatedUtc = DateTime.UtcNow.ToString("o"),
                lastContactUtc = string.IsNullOrEmpty(LastContact()) ? "never" : LastContact(),
                readsEnabled = LocalBridge.ReadsEnabled,
                actionsEnabled = LocalBridge.ActionsEnabled,
                inputSystem = VirtualInput.Available,
                heartbeatUnix = heartbeatUnix,
                taskScopeCount = scopes.Length,
                capabilities = LocalBridge.CapabilityList(),
                collaborationMode = TutorCollaboration.Mode,
                playOwner = TutorCollaboration.PlayOwner,
                blockedUnderCollaboration = TutorCollaboration.BlockedActions,
                safeOperations = TutorCollaboration.SafeOperations,
                optionalDependencies = new[] {"inputSystem=" + (VirtualInput.Available ? "available" : "unavailable"),
                    "sceneFusion=" + SceneFusionStatus()},
                pendingRequests = PendingRequests()
            };
            return manifest;
        }
        private static void RemoveRegistry()
        {
            try { if(File.Exists(RegistryPath)) File.Delete(RegistryPath); } catch { }
        }
        private static void WriteAtomic(string path, string text)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text, new UTF8Encoding(false));
                if(File.Exists(path))
                {
                    try { File.Replace(temp, path, null); }
                    catch
                    {
                        File.Delete(path);
                        File.Move(temp, path);
                    }
                }
                else File.Move(temp, path);
            }
            finally { if(File.Exists(temp)) try { File.Delete(temp); } catch { } }
        }

        private static void Tick()
        {
            if(EditorApplication.timeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = EditorApplication.timeSinceStartup + .5d;
                PublishDiscovery();
                try { LocalBridge.Maintenance(); } catch { }
            }
            if(driver == null || !driver.active) return;
            try { TickDriver(); }
            catch(Exception e) { Fail("Automation error: " + e.GetType().Name + ": " + e.Message); }
        }
        private static void TickDriver()
        {
            if(NowMs() > driver.deadlineMs)
            {
                string blocker = EditorState() + " " + EditorStatusDetail();
                SetLastTimeout("Timed out during " + driver.action + " in state " + blocker);
                Fail("Timed out waiting for " + driver.action + " (" + blocker + ").");
                return;
            }
            if(driver.stage == "abortExit")
            {
                if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.SetBool(OwnedKey, false);
                Complete(driver.finalStatus ?? "ERROR", driver.finalDetail ?? "Automation stopped.", driver.checks);
                return;
            }
            if(driver.action == "play.enter" || driver.action == "verify.run" ||
               (driver.action == "play.exit" && driver.force))
            {
                if(TutorCollaboration.Connected)
                {
                    Fail("Scene Fusion collaboration is connected; automatic Play Mode entry and verification are blocked " +
                        "to avoid affecting shared state. Finish the collaborative session or use read-only checks in an " +
                        "existing Play session.");
                    return;
                }
                if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if(CompilationFailed())
                {
                    Fail("Compilation failed; fix script errors before autonomous Play Mode verification.");
                    return;
                }
                if(driver.stage == "begin")
                {
                    if(EditorApplication.isPaused)
                    {
                        Fail("Play Mode is paused; resume it before autonomous verification.");
                        return;
                    }
                    if(EditorApplication.isPlaying)
                    {
                        driver.ownedPlay = false;
                        if(driver.action == "play.enter")
                        {
                            Complete("OK", "Already in unpaused Play mode; existing Play session left running.");
                            return;
                        }
                        driver.stage = "waitReady";
                        driver.readyTicks = 0;
                        SaveDriver();
                        return;
                    }
                    if(EditorApplication.isPlayingOrWillChangePlaymode) return;
                    driver.ownedPlay = true;
                    driver.dirtyBefore = AnySceneDirty();
                    driver.stage = "waitReady";
                    driver.readyTicks = 0;
                    SessionState.SetBool(OwnedKey, true);
                    SaveDriver();
                    try { EditorApplication.EnterPlaymode(); }
                    catch(Exception e)
                    {
                        Fail("Could not enter Play Mode: " + e.Message);
                    }
                    return;
                }
                if(driver.stage == "waitReady")
                {
                    if(!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                    if(EditorApplication.isPaused)
                    {
                        Fail("Play Mode is paused; resume it or exit and retry.");
                        return;
                    }
                    driver.readyTicks++;
                    if(driver.readyTicks < 2)
                    {
                        SaveDriver();
                        return;
                    }
                    if(driver.action == "play.enter")
                    {
                        string detail = "Entered Play mode and ready" +
                            (driver.dirtyBefore ? "; unsaved scene changes were neither saved nor discarded" : "") + ".";
                        Complete("OK", detail);
                        return;
                    }
                    RuntimeChecks.Check[] checks = RuntimeChecks.Evaluate(driver.steps ?? Array.Empty<RuntimeChecks.Step>());
                    bool ok = checks.All(c => c.passed);
                    driver.checks = checks;
                    driver.finalStatus = ok ? "OK" : "FAIL";
                    driver.finalDetail = (ok ? "All " : "") + checks.Count(c => c.passed) + "/" + checks.Length +
                        " runtime checks passed" + (driver.dirtyBefore ? "; unsaved scene changes were neither saved nor discarded" : "") + ".";
                    if(driver.ownedPlay)
                    {
                        driver.stage = "waitExit";
                        SaveDriver();
                        try { EditorApplication.ExitPlaymode(); }
                        catch(Exception e) { Fail("Could not exit Play Mode after verification: " + e.Message); }
                        return;
                    }
                    Complete(driver.finalStatus, driver.finalDetail, checks);
                    return;
                }
                if(driver.stage == "waitExit")
                {
                    if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                    if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                    SessionState.SetBool(OwnedKey, false);
                    Complete(driver.finalStatus ?? "ERROR", (driver.finalDetail ?? "Verification finished.") +
                        " Tutor-started Play mode exited.", driver.checks);
                    return;
                }
            }
            else if(driver.action == "play.exit")
            {
                if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if(driver.stage == "begin")
                {
                    if(!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
                    {
                        Complete("OK", "Already in Edit mode.");
                        return;
                    }
                    if(!OwnedPlay && !driver.force)
                    {
                        Fail("Play Mode was started outside Tutor automation; set force=true to stop it.");
                        return;
                    }
                    driver.stage = "waitExit";
                    SaveDriver();
                    try { EditorApplication.ExitPlaymode(); }
                    catch(Exception e) { Fail("Could not exit Play Mode: " + e.Message); }
                    return;
                }
                if(driver.stage == "waitExit")
                {
                    if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                    SessionState.SetBool(OwnedKey, false);
                    Complete("OK", "Exited Play mode.");
                    return;
                }
            }
        }
        private static string EditorStatusDetail() =>
            "compiling=" + EditorApplication.isCompiling + " importing=" + EditorApplication.isUpdating +
            " playing=" + EditorApplication.isPlaying + " paused=" + EditorApplication.isPaused +
            " transitioning=" + EditorApplication.isPlayingOrWillChangePlaymode;

        public static void BeginAutomation(LocalBridge.Request request, string action)
        {
            if(driver != null && driver.active)
                throw new InvalidOperationException("Automation busy with request " + driver.id + ".");
            driver = new Driver {
                active = true, id = request.id, action = action, stage = "begin", trusted = IsTrustedRequest(request),
                clientId = request.clientId, force = request.force, steps = request.steps,
                startedMs = NowMs(), deadlineMs = NowMs() + (long)AutomationTimeoutMs
            };
            SaveDriver();
            PublishDiscovery();
        }
        private static void Complete(string status, string detail, RuntimeChecks.Check[] checks = null)
        {
            if(driver == null) return;
            string id = driver.id;
            bool trusted = driver.trusted;
            driver.active = false;
            SaveDriver();
            driver = new Driver();
            SaveDriver();
            LocalBridge.CompleteAutomation(id, status, detail, checks, trusted);
            PublishDiscovery();
        }
        private static void Fail(string detail)
        {
            if(driver == null) return;
            if(driver.ownedPlay && EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                driver.finalStatus = "ERROR";
                driver.finalDetail = detail;
                driver.stage = "abortExit";
                SaveDriver();
                try { EditorApplication.ExitPlaymode(); }
                catch
                {
                    SessionState.SetBool(OwnedKey, false);
                    Complete("ERROR", detail);
                }
                return;
            }
            SessionState.SetBool(OwnedKey, false);
            Complete("ERROR", detail);
        }
        private static Driver LoadDriver()
        {
            string json = SessionState.GetString(DriverKey, "");
            if(string.IsNullOrEmpty(json)) return new Driver();
            try { return JsonUtility.FromJson<Driver>(json) ?? new Driver(); }
            catch { return new Driver(); }
        }
        private static void SaveDriver() => SessionState.SetString(DriverKey, JsonUtility.ToJson(driver ?? new Driver()));
    }
}
