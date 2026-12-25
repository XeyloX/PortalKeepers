using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    [InitializeOnLoad]
    public static class LocalBridge
    {
        [Serializable] public class Request
        {
            public string id, action, lesson, target;
            public int index;
            public bool approved;
            public InputPhase[] phases;
            public RuntimeChecks.Step[] steps;
        }
        [Serializable] public class Response
        {
            public string id, status, detail, unity, tutorVersion, projectPath;
            public bool playing, dirty, busy, supported, readsEnabled, actionsEnabled;
            public string[] items, capabilities;
            public RuntimeChecks.Check[] checks;
        }
        private const string Menu = "Tools/Unity Tutor/Local checks this session";
        private const string ActionMenu = "Tools/Unity Tutor/Local actions this session";
        private const string Key = "TutorStudy.LocalChecks.1";
        private const string ActionKey = "TutorStudy.LocalActions.1";
        private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TutorStudy"));
        private static readonly HashSet<string> ReadOnlyActions = new HashSet<string>(StringComparer.Ordinal) {
            "status", "project", "selected", "timing", "frames", "catalog", "lesson.current",
            "check", "navigation", "runtime.assert", "input.status"
        };
        private static readonly HashSet<string> MutatingActions = new HashSet<string>(StringComparer.Ordinal) {
            "input.sequence", "input.start", "input.cancel"
        };
        private static double next;
        private static string activeInputId;

        static LocalBridge()
        {
            VirtualInput.Finished += OnInputFinished;
            SyncSubscription();
        }
        public static bool ReadsEnabled => SessionState.GetBool(Key, false);
        public static bool ActionsEnabled => SessionState.GetBool(ActionKey, false);
        public static string Version
        {
            get
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(LocalBridge).Assembly);
                if(info != null && info.name == "com.tutorstudy.editor" && !string.IsNullOrEmpty(info.version))
                    return info.version;
                return "source";
            }
        }
        public static string ProjectPath => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static bool IsReadOnly(string action) => !string.IsNullOrEmpty(action) && ReadOnlyActions.Contains(action);
        public static bool IsMutating(string action) => !string.IsNullOrEmpty(action) && MutatingActions.Contains(action);

        private static void SyncSubscription()
        {
            EditorApplication.update -= Poll;
            if(ReadsEnabled || ActionsEnabled)
            {
                Directory.CreateDirectory(Root);
                EditorApplication.update += Poll;
            }
        }
        [MenuItem(Menu)]
        public static void Toggle()
        {
            SessionState.SetBool(Key, !ReadsEnabled);
            SyncSubscription();
        }
        [MenuItem(Menu, true)]
        private static bool Show()
        {
            UnityEditor.Menu.SetChecked(Menu, ReadsEnabled);
            return true;
        }
        [MenuItem(ActionMenu)]
        public static void ToggleActions()
        {
            bool enable = !ActionsEnabled;
            SessionState.SetBool(ActionKey, enable);
            if(!enable && VirtualInput.Busy) VirtualInput.Cancel();
            SyncSubscription();
        }
        [MenuItem(ActionMenu, true)]
        private static bool ShowActions()
        {
            UnityEditor.Menu.SetChecked(ActionMenu, ActionsEnabled);
            return true;
        }

        public static Response Inspect(Request q)
        {
            var scene = SceneManager.GetActiveScene();
            var r = State(q, "OK", scene.isLoaded ? "Scene loaded" : "Waiting for scene");
            switch(q.action)
            {
                case "status":
                    r.items = new[] {"physics", "review", "lessons", "watch", "project", "selected", "frames", "timing", "runtime", "input"};
                    var capabilities = new List<string> {
                        "lessons", "review", "lesson-builder", "script-connections", "runtime-lab",
                        "runtime.assert", "catalog", "lesson.current", "bridge.reads", "bridge.actions"
                    };
                    if(VirtualInput.Available)
                    {
                        capabilities.Add("input.sequence");
                        capabilities.Add("input.status");
                        capabilities.Add("input.cancel");
                    }
                    else capabilities.Add("input.unsupported");
                    r.capabilities = capabilities.ToArray();
                    r.detail = "Scene loaded; Tutor Study " + Version +
                        (VirtualInput.Available ? "; Input System support available" : "; Input System support unavailable");
                    break;
                case "project": r.items = Discovery.Report(); break;
                case "selected": r.items = Discovery.Selected(); break;
                case "timing": r.items = TraceInsights.Report(); break;
                case "frames": r.items = FrameTrace.Recent(); break;
                case "catalog": r.items = Lessons.Catalog(); break;
                case "lesson.current":
                    var current = Lessons.Current();
                    r.items = current.items;
                    r.detail = current.detail;
                    break;
                case "check":
                    var result = Lessons.Inspect(q.lesson, q.index);
                    r.status = result.passed ? "OK" : "PENDING";
                    r.detail = result.detail;
                    break;
                case "navigation":
                    var agent = Selection.activeGameObject ?
                        Selection.activeGameObject.GetComponent<NavMeshAgent>() : null;
                    r.detail = Navigation(agent);
                    break;
                case "runtime.assert":
                    if(!EditorApplication.isPlaying)
                        throw new InvalidOperationException("Play mode required");
                    r.checks = RuntimeChecks.Evaluate(q.steps);
                    r.detail = r.checks.Count(c => c.passed) + "/" + r.checks.Length + " runtime checks passed";
                    r.status = r.checks.Any(c => !c.passed) ? "FAIL" : "OK";
                    break;
                case "input.status":
                    r.supported = VirtualInput.Available;
                    r.busy = VirtualInput.Busy;
                    r.checks = VirtualInput.Evidence;
                    if(!VirtualInput.Available)
                    {
                        r.status = "UNSUPPORTED";
                        r.detail = "Unsupported: optional Input System support is unavailable.";
                    }
                    else
                    {
                        r.status = VirtualInput.Busy ? "RUNNING" : "OK";
                        r.detail = VirtualInput.Status;
                    }
                    break;
                default: throw new ArgumentException("Unsupported read-only action");
            }
            return r;
        }
        private static Response State(Request q, string status, string detail)
        {
            var scene = SceneManager.GetActiveScene();
            return new Response {
                id = q?.id, status = status, detail = detail, unity = Application.unityVersion,
                tutorVersion = Version, projectPath = ProjectPath,
                playing = EditorApplication.isPlaying, dirty = scene.isDirty,
                busy = VirtualInput.Busy, supported = VirtualInput.Available,
                readsEnabled = ReadsEnabled, actionsEnabled = ActionsEnabled
            };
        }
        private static Response Error(Request q, Exception e) => State(q, "ERROR", e.Message);
        public static string Navigation(NavMeshAgent a)
        {
            if(!a) return "Select an object with a NavMeshAgent.";
            if(!EditorApplication.isPlaying) return "Enter Play mode to inspect navigation.";
            if(!a.isActiveAndEnabled) return "Agent disabled. Check control ownership.";
            if(!a.isOnNavMesh) return "Agent is off the NavMesh. Check agent type, bake and spawn position.";
            if(a.pathPending) return "Path calculation pending.";
            if(a.isStopped) return "Agent stopped. Check waiting state.";
            if(!a.hasPath) return "No active path. Check destination assignment or arrival.";
            if(a.pathStatus == NavMeshPathStatus.PathPartial)
                return "Partial path. Check disconnected areas, links and area mask.";
            if(a.pathStatus == NavMeshPathStatus.PathInvalid)
                return "Invalid path. Check the destination and bake.";
            return $"Complete path. Remaining distance {a.remainingDistance:F2} m";
        }

        // An interrupted read is read-only. Resume at most one recent, well-formed
        // read claim per poll, only while local checks are enabled. Act/claim files
        // are never replayed: mutating actions must always be requested again.
        public static bool CanResume(string name, DateTime written, DateTime now)
        {
            return name.Length == 41 &&
                name.StartsWith("read-", StringComparison.Ordinal) &&
                name.EndsWith(".tmp", StringComparison.Ordinal) &&
                Guid.TryParseExact(name.Substring(5, 32), "N", out _) &&
                written <= now && now - written <= TimeSpan.FromMinutes(10);
        }
        private static void CleanupAbandoned()
        {
            if(!Directory.Exists(Root)) return;
            foreach(var pattern in new[] {"claim-*.tmp", "act-*.tmp"})
            foreach(var path in Directory.EnumerateFiles(Root, pattern))
            {
                try {File.Delete(path);}
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
        }
        private static void Poll()
        {
            if(EditorApplication.timeSinceStartup < next || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            next = EditorApplication.timeSinceStartup + .4;
            if(!ReadsEnabled && !ActionsEnabled) return;
            string processing = null;
            try
            {
                CleanupAbandoned();
                var input = Path.Combine(Root, "request.json");
                if(File.Exists(input))
                {
                    var claim = Path.Combine(Root, "claim-" + Guid.NewGuid().ToString("N") + ".tmp");
                    File.Move(input, claim);
                    processing = claim;
                }
                else
                {
                    if(!ReadsEnabled || !Directory.Exists(Root)) return;
                    processing = Directory.EnumerateFiles(Root, "read-*.tmp")
                        .FirstOrDefault(p => CanResume(Path.GetFileName(p), File.GetLastWriteTimeUtc(p), DateTime.UtcNow));
                    if(processing == null) return;
                }
                var info = new FileInfo(processing);
                if(info.Length > 8192 || (info.Attributes & FileAttributes.ReparsePoint) != 0) return;
                var request = JsonUtility.FromJson<Request>(File.ReadAllText(processing));
                if(request == null || string.IsNullOrEmpty(request.id) ||
                   !Guid.TryParseExact(request.id, "N", out _)) return;
                bool read = IsReadOnly(request.action), mutate = IsMutating(request.action);
                if(!read && !mutate)
                {
                    WriteResponse(request.id, Error(request,
                        new ArgumentException("Unsupported action: " + request.action)), false);
                    return;
                }
                bool inputStatus = request.action == "input.status";
                if(read && !ReadsEnabled && !(inputStatus && ActionsEnabled))
                {
                    WriteResponse(request.id, Error(request,
                        new InvalidOperationException("Local checks this session is disabled.")), false);
                    return;
                }
                if(mutate && !ActionsEnabled)
                {
                    WriteResponse(request.id, Error(request,
                        new InvalidOperationException("Local actions this session is disabled.")), false);
                    return;
                }
                bool resumed = Path.GetFileName(processing).StartsWith("read-", StringComparison.Ordinal);
                if(resumed && !read)
                {
                    WriteResponse(request.id, Error(request,
                        new InvalidOperationException("A read claim cannot run a mutating action.")), false);
                    return;
                }
                if(Path.GetFileName(processing).StartsWith("claim-", StringComparison.Ordinal))
                {
                    var classified = Path.Combine(Root, (read ? "read-" : "act-") +
                        Guid.NewGuid().ToString("N") + ".tmp");
                    File.Move(processing, classified);
                    processing = classified;
                }
                if(File.Exists(Path.Combine(Root, request.id + ".json"))) return;
                if(read)
                {
                    Response response;
                    try {response = Inspect(request);}
                    catch(Exception e) {response = Error(request, e);}
                    WriteResponse(request.id, response, false);
                }
                else ExecuteAction(request);
            }
            catch(Exception e) {Debug.LogWarning("Tutor local request failed: " + e.GetType().Name);}
            finally
            {
                try
                {
                    if(processing != null && File.Exists(processing)) File.Delete(processing);
                }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
        }
        private static void ExecuteAction(Request q)
        {
            try
            {
                if(!ActionsEnabled)
                    throw new InvalidOperationException("Local actions this session is disabled.");
                switch(q.action)
                {
                    case "input.sequence":
                    case "input.start":
                        if(!VirtualInput.Available)
                            throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
                        if(!q.approved)
                            throw new InvalidOperationException("Explicit approval required for virtual input.");
                        if(VirtualInput.Busy)
                            throw new InvalidOperationException("Input sequence busy");
                        VirtualInput.Validate(q.phases);
                        var target = RuntimeChecks.Resolve(string.IsNullOrWhiteSpace(q.target) ? "Player" : q.target);
                        VirtualInput.Start(target, q.phases, true);
                        activeInputId = q.id;
                        WriteResponse(q.id, State(q, "RUNNING", VirtualInput.Status), false);
                        break;
                    case "input.cancel":
                        if(!VirtualInput.Available)
                            throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
                        bool wasBusy = VirtualInput.Busy;
                        VirtualInput.Cancel();
                        if(wasBusy && VirtualInput.Busy)
                            throw new InvalidOperationException("Input operation is busy and is not a cancellable sequence.");
                        WriteResponse(q.id, State(q, "OK", wasBusy ? "Cancelled" : "Idle"), false);
                        break;
                    default: throw new ArgumentException("Unsupported action: " + q.action);
                }
            }
            catch(Exception e) {WriteResponse(q.id, Error(q, e), false);}
        }
        private static void OnInputFinished(string result, string detail, RuntimeChecks.Check[] checks)
        {
            if(string.IsNullOrEmpty(activeInputId)) return;
            var id = activeInputId;
            activeInputId = null;
            try
            {
                var r = State(new Request {id = id}, result, detail);
                r.checks = checks ?? Array.Empty<RuntimeChecks.Check>();
                WriteResponse(id, r, true);
            }
            catch(Exception e) {Debug.LogWarning("Tutor local input result failed: " + e.GetType().Name);}
        }
        private static void WriteResponse(string id, Response response, bool overwrite)
        {
            string output = Path.Combine(Root, id + ".json");
            if(File.Exists(output) && !overwrite) return;
            string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".reply");
            try
            {
                using(var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                using(var writer = new StreamWriter(stream)) writer.Write(JsonUtility.ToJson(response));
                if(File.Exists(output))
                {
                    try {File.Replace(temp, output, null);}
                    catch(IOException)
                    {
                        File.Delete(output);
                        File.Move(temp, output);
                    }
                }
                else File.Move(temp, output);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
    }
}
