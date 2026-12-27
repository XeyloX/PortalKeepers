using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Fixed command vocabulary; no arbitrary code evaluation, networking, or external paths.
[InitializeOnLoad]
internal static partial class UnityTutorTools
{
    [Serializable] internal class Command
    {
        public string id, action, target, component, property, label, path, source, kind, text;
        public float seconds = 20, tolerance = .01f;
        public float expectedSpeed = 3;
        public bool flash = true;
        public bool approved;
        public Vector3 position, scale = Vector3.one;
        public Color color = Color.white;
        public Step[] steps;
        public UnityTutorQueue.QueueStep[] queue;
        public string pack;
        public string[] targets;
        public Phase[] phases;
    }
    [Serializable] internal class Step
    {
        public string label, kind, target, component, property, expected;
        public string[] alternatives;
        public string intent;
        public Vector3 vector;
        public float tolerance = .01f, distance;
        public bool manual;
    }
    [Serializable] internal class Check
    {
        public string label, detail;
        public bool passed;
    }
    [Serializable] internal class Result
    {
        public string id, status, detail, file;
        public bool playing, paused, dirty;
        public int remaining;
        public UnityTutorQueue.QueueState queueState;
        public Check[] checks;
        public Sample sample;
        public Sample[] samples;
        public string[] findings;
        public float elapsedMs;
        public Entry[] logs;
        public bool focused, gameFocused;
    }
    [Serializable] internal class Sample
    {
        public string target, scene;
        public bool playing, active;
        public Vector3 position, rotation, scale, velocity;
        public string[] components;
        public string[] values;
    }
    [Serializable] internal class Entry
    {
        public string type, message, stack, time;
    }

    private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/UnityTutor"));
    private static readonly List<Entry> Logs = new List<Entry>();
    private static Command guide, monitor;
    private static GameObject guideObject;
    private static double remaining, last, nextPoll, nextHighlight, nextMonitor;
    private static bool wasFocused;
    private static int lastRemaining = -1;
    private static bool inspectorMatched;
    private static Step[] lesson = Array.Empty<Step>();
    private static Check[] checks = Array.Empty<Check>();
    private const string LessonKey = "UnityTutor.lesson";
    private const string MonitorKey = "UnityTutor.monitor";

    static UnityTutorTools()
    {
        try
        {
            var savedLesson = SessionState.GetString(LessonKey, "");
            if(string.IsNullOrEmpty(savedLesson) && File.Exists(LessonFile)) savedLesson=File.ReadAllText(LessonFile);
            if (!string.IsNullOrEmpty(savedLesson))
                lesson = JsonUtility.FromJson<Command>(savedLesson)?.steps ?? Array.Empty<Step>();
            var savedMonitor = SessionState.GetString(MonitorKey, "");
            if (!string.IsNullOrEmpty(savedMonitor))
                monitor = JsonUtility.FromJson<Command>(savedMonitor);
        }
        catch (Exception e) { Debug.LogWarning("[Unity Tutor] Restore: " + e.Message); }
        EditorApplication.update += Poll;
        EditorApplication.hierarchyWindowItemOnGUI += HierarchyGUI;
        SceneView.duringSceneGui += SceneGUI;
        Application.logMessageReceived += OnLog;
        AssemblyReloadEvents.beforeAssemblyReload += () => { ClearGuide(); Application.logMessageReceived -= OnLog; };
        EditorApplication.quitting += ClearGuide;
        // Fast Play mode retains editor statics. Keep console evidence session-local
        // and release transient scene references at both Play mode boundaries.
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Logs.Clear();
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
            {
                ClearGuide();
                UnityTutorPing.CancelAssetPing();
            }
        };
    }

    private static void OnLog(string message, string stack, LogType type)
    {
        Logs.Add(new Entry { type = type.ToString(), message = Limit(message, 3000),
            stack = Limit(stack, 6000), time = DateTime.UtcNow.ToString("o") });
        if (Logs.Count > 200) Logs.RemoveAt(0);
    }

    private static string Limit(string s, int count) => s == null ? "" : s.Substring(0, Math.Min(s.Length, count));

    private static void Poll()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now < nextPoll || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        nextPoll = now + .2;
        string request = Path.Combine(Root, "pack.request.json");
        if (!File.Exists(request)) request = Path.Combine(Root, "queue.request.json");
        if (!File.Exists(request)) request = Path.Combine(Root, "tools.request.json");
        if (File.Exists(request))
        {
            Command cmd = null;
            try
            {
                cmd = new Command();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(request), cmd);
                File.Delete(request);
                if (cmd == null || !SafeId(cmd.id)) throw new ArgumentException("Invalid request ID");
                if (cmd.id.StartsWith("job-",StringComparison.Ordinal))
                {
                    string claim = Path.Combine(Root,cmd.id+".claim");
                    if (File.Exists(claim) || File.Exists(Path.Combine(Root,cmd.id+".json"))) return;
                    using (File.Open(claim,FileMode.CreateNew,FileAccess.Write)) {}
                }
                Execute(cmd);
            }
            catch (Exception e)
            {
                if (cmd != null && SafeId(cmd.id)) Reply(cmd, "ERROR", e.Message);
                else Debug.LogWarning("[Unity Tutor] Invalid request: " + e.Message);
            }
        }
        TickGuide(now);
        if (monitor != null && now >= nextMonitor)
        {
            nextMonitor = now + .5;
            try { Write("monitor.json", new Result { id = monitor.id, status = "OK", sample = Snapshot(monitor) }); }
            catch (Exception e) { Write("monitor.json", new Result { id = monitor.id, status = "ERROR", detail = e.Message }); }
        }
    }

    private static bool SafeId(string s) => !string.IsNullOrEmpty(s) && s.Length <= 80 &&
        s.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

    private static void Write(string file, Result result)
    {
        Directory.CreateDirectory(Root);
        string dest = Path.Combine(Root, file);
        string temp = dest + ".tmp";
        File.WriteAllText(temp, JsonUtility.ToJson(result, true));
        if (File.Exists(dest)) File.Replace(temp, dest, null);
        else File.Move(temp, dest);
    }

    internal static Result State(Command c, string status, string detail = "") => new Result {
        id = c.id, status = status, detail = detail, playing = EditorApplication.isPlaying,
        focused = UnityTutorPing.IsUnityForeground(), gameFocused = UnityTutorInputProbe.GameFocused,
        paused = EditorApplication.isPaused, dirty = Enumerable.Range(0, SceneManager.sceneCount)
            .Any(i => SceneManager.GetSceneAt(i).isDirty) };
    private static void Reply(Command c, string status, string detail = "") =>
        Write(c.id + ".json", State(c, status, detail));
    internal static void Reply(Command c, Result r) => Write(c.id + ".json", r);

    private static void Execute(Command c)
    {
        if (TutorStudy.GameplayTakes.Busy && (c.action=="input.test" || c.action=="input.sequence" || c.action=="progression.test"))
            throw new InvalidOperationException("Gameplay take active");
        if (job != null && (c.action == "input.test" || c.action == "progression.test")) throw new InvalidOperationException("Sequence busy");
        switch (c.action)
        {
            case "audit.prefabs": AuditPrefabs(c); break;
            case "profile.sample": StartProfile(c); break;
            case "take.repeat":
            case "take.probe":
                if(!c.approved || job!=null || recording || UnityTutorInputProbe.Busy || UnityTutorProgressionProbe.Busy)
                    throw new InvalidOperationException("Requires an approved idle session");
                TutorStudy.GameplayTakes.Start(Resolve(c.target),c.action=="take.probe"?"probe":"repeat");
                Reply(c,"REQUESTED"); break;
            case "take.cancel":
                if(!c.approved) throw new InvalidOperationException("Approval required");
                TutorStudy.GameplayTakes.Cancel(); Reply(c,"OK"); break;
            case "take.status":
                var take=State(c,TutorStudy.GameplayTakes.Busy?"RUNNING":"OK",TutorStudy.GameplayTakes.Status);
                var user=Resolve(c.target).GetComponent<UnityEngine.InputSystem.PlayerInput>();
                take.remaining=TutorStudy.GameplayTakes.DemoCount;
                take.findings=new[]{"devices="+UnityEngine.InputSystem.InputSystem.devices.Count,
                    "background="+Application.runInBackground,"autoDisabled="+user.neverAutoSwitchControlSchemes,
                    "paired="+string.Join(",",user.devices.Select(d=>d.deviceId))};
                Reply(c,take); break;
            case "wiring.inspect":
                var wire=TutorStudy.Wiring.Inspect(string.IsNullOrEmpty(c.target)?null:Resolve(c.target));
                var links=State(c,"OK",wire.Length+" observations, "+wire.Count(n=>n.Concern)+" questions");
                links.findings=wire.Select(n=>n.detail).ToArray();Reply(c,links);break;
            case "take.compare":
                var comparison=State(c,"OK",TutorStudy.GameplayTakes.Status);
                comparison.findings=TutorStudy.GameplayTakes.Findings; Reply(c,comparison);break;
            case "trace.report":
                var analysis=State(c,"OK",TutorStudy.FrameTrace.Count.ToString());
                analysis.findings=TutorStudy.TraceInsights.Report().Concat(Enumerable.Range(0,TutorStudy.FrameTrace.Count)
                    .Select(TutorStudy.FrameTrace.Get).Where(f=>f.hasPeer || !string.IsNullOrEmpty(f.contact))
                    .Select(f=>$"#{f.number} peer={f.hasPeer} {f.contact}").Take(4)).ToArray();
                Reply(c,analysis);break;
            case "trace.start": TutorStudy.FrameTrace.Start(Resolve(c.target),string.IsNullOrEmpty(c.label)?null:Resolve(c.label),c.kind=="contacts"); Reply(c,"OK"); break;
            case "trace.stop": TutorStudy.FrameTrace.Stop(); Reply(c,"OK"); break;
            case "trace.status":
                var trace=State(c,"OK",TutorStudy.FrameTrace.Count.ToString());
                trace.findings=TutorStudy.FrameTrace.Recent(); Reply(c,trace); break;
            case "capture.hud": TutorStudy.GameCapture.Start(); Reply(c,"REQUESTED"); break;
            case "capture.hud.status":
                var hud=State(c,"OK",TutorStudy.GameCapture.Message);
                hud.file=TutorStudy.GameCapture.LastPath;Reply(c,hud);break;
            case "lab.selftest": LabCheck(c); break;
            case "watch.fields":
                var watch = State(c, "OK");
                watch.findings = UnityTutorWatch.Read(Resolve(c.target));
                Reply(c, watch);
                break;
            case "snapshot.multi": case "runtime.assert": case "audit.scene":
            case "api.inspect": case "capture.background": case "diagnostics": Inspect(c); break;
            case "input.sequence": StartSequence(c); break;
            case "status": Reply(c, "OK", "Unity Tutor tools ready"); break;
            case "progression.test": UnityTutorProgressionProbe.Start(c); break;
            case "selftest": SelfTest(c); break;
            case "queue.start": case "queue.status": case "queue.next": case "queue.back":
            case "queue.repeat": case "queue.cancel": case "queue.selftest":
            case "pack.start": case "pack.status": case "pack.reviewed": case "pack.selftest":
                var queueResult = State(c, "OK");
                queueResult.queueState = UnityTutorQueue.Execute(c);
                Reply(c, queueResult); break;
            case "hierarchy": case "inspector": case "marker": BeginGuide(c); break;
            case "cancel": UnityTutorQueue.Cancel(); UnityTutorPing.CancelAssetPing(); ClearGuide(); Reply(c, "OK"); break;
            case "validate":
                var validation = State(c, "OK"); validation.checks = Evaluate(c.steps);
                Reply(c, validation); break;
            case "lesson":
                lesson = (c.steps ?? Array.Empty<Step>()).Take(100).ToArray(); checks = Evaluate(lesson);
                SaveLesson();
                TutorLessonWindow.Open(); Reply(c, "OK", "Lesson loaded"); break;
            case "lesson.clear":
                lesson = Array.Empty<Step>(); checks = Array.Empty<Check>(); SaveLesson(); Reply(c, "OK"); break;
            case "lesson.status":
                var progress = State(c, "OK"); progress.checks = Evaluate(lesson);
                Reply(c, progress); break;
            case "snapshot":
                var snapshot = State(c, "OK"); snapshot.sample = Snapshot(c); Reply(c, snapshot); break;
            case "monitor.start":
                Snapshot(c); monitor = c; nextMonitor = 0;
                SessionState.SetString(MonitorKey, JsonUtility.ToJson(c));
                Reply(c, "OK", "monitor.json"); break;
            case "monitor.stop": monitor = null; SessionState.EraseString(MonitorKey); Reply(c, "OK"); break;
            case "console":
                var console = State(c, "OK");
                console.logs = Logs.Where(x => string.IsNullOrEmpty(c.kind) || x.type == c.kind).ToArray();
                Reply(c, console); break;
            case "console.test": Debug.LogWarning("[Unity Tutor] verification warning"); Reply(c, "OK"); break;
            case "capture": Capture(c); break;
            case "focus.wait": UnityTutorInputProbe.WaitForFocus(c); break;
            case "input.test": UnityTutorInputProbe.Begin(c); break;
            case "input.cancel": Interrupt(); UnityTutorInputProbe.Cancel(); Reply(c, "OK"); break;
            case "play": Play(c); break;
            case "play.reload": PlayReload(c); break;
            case "primitive": case "material": case "prefab": case "prefab.create": case "material.apply": case "import":
                Insert(c); break;
            default: throw new ArgumentException("Unknown action: " + c.action);
        }
    }

    // Resolve uniquely by name, or use a full hierarchy path to disambiguate.
    internal static GameObject Resolve(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("GameObject target is required");
        var matches = new List<GameObject>();
        foreach (var o in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (!o.scene.IsValid() || !o.scene.isLoaded || EditorUtility.IsPersistent(o)) continue;
            if (path.Contains("/") ? HierarchyPath(o) == path : o.name == path) matches.Add(o);
        }
        if (matches.Count != 1) throw new ArgumentException("Expected one scene object for " + path + "; found " + matches.Count);
        return matches[0];
    }

    private static string HierarchyPath(GameObject o)
    {
        string path = o.name;
        for (Transform p = o.transform.parent; p != null; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    internal static Component FindComponent(GameObject o, string name)
    {
        var component = o.GetComponents<Component>().FirstOrDefault(c => c != null &&
            (c.GetType().Name == name || c.GetType().FullName == name));
        if (component == null) throw new ArgumentException("Missing component: " + name);
        return component;
    }

    // Read-only smoke tests; visual behavior and scene mutations need separate tests.
    private static void SelfTest(Command c)
    {
        var results = new List<Check>();
        void Test(string label, Func<bool> run)
        {
            try
            {
                bool passed = run();
                results.Add(new Check { label = label, passed = passed,
                    detail = passed ? "Passed" : "Assertion failed" });
            }
            catch (Exception e)
            {
                results.Add(new Check { label = label, detail = e.Message });
            }
        }
        Test("README asset resolution", () => AssetDatabase.LoadMainAssetAtPath("Assets/Readme.asset") != null);
        Test("Hierarchy and marker target resolution", () => Resolve("Player") != null && Resolve("Ground") != null);
        Test("Inspector property resolution", () =>
            new SerializedObject(FindComponent(Resolve("Player"), "Transform")).FindProperty("m_LocalPosition") != null);
        Test("Lesson validation: positive and negative checks", () =>
        {
            var tested = Evaluate(new[] {
                new Step { kind = "object", target = "Player" },
                new Step { kind = "asset", target = "Assets/Readme.asset" },
                new Step { kind = "object", target = "__UnityTutorMissingObject__" }
            });
            return tested.Length == 3 && tested[0].passed && tested[1].passed && !tested[2].passed;
        });
        Test("Live snapshot", () =>
        {
            var sample = Snapshot(new Command { target = "Player" });
            return sample.target == "Player" && sample.components.Contains("Transform");
        });
        Test("Lesson serialization", () =>
        {
            var roundTrip = JsonUtility.FromJson<Command>(JsonUtility.ToJson(new Command {
                steps = new[] { new Step { label = "Manual check", kind = "manual", manual = true } }
            }));
            return roundTrip.steps.Length == 1 && roundTrip.steps[0].manual;
        });
        Test("Console callback", () =>
        {
            const string message = "[Unity Tutor] self-test log";
            Debug.Log(message);
            return Logs.Any(x => x.message == message && x.type == "Log");
        });
        Test("Asset path protection", () =>
        {
            try { NewAssetPath("Assets/Readme.asset"); return false; }
            catch (IOException) { }
            try { AssetPath("Assets/../outside"); return false; }
            catch (ArgumentException) { return true; }
        });
        var response = State(c, results.All(x => x.passed) ? "OK" : "FAIL",
            "Read-only smoke tests; visual behavior, Play transitions and asset writes are separate.");
        response.checks = results.ToArray();
        Reply(c, response);
    }

    private static void BeginGuide(Command c)
    {
        var obj = Resolve(c.target);
        if (c.seconds < 1 || c.seconds > 120 || float.IsNaN(c.seconds))
            throw new ArgumentException("Duration must be 1-120 seconds");
        if (c.action == "inspector")
        {
            var component = FindComponent(obj, c.component);
            if (new SerializedObject(component).FindProperty(c.property) == null)
                throw new ArgumentException("Unknown serialized property: " + c.property);
        }
        UnityTutorQueue.Cancel();
        UnityTutorPing.CancelAssetPing();
        ClearGuide();
        guide = c; guideObject = obj; remaining = c.seconds; last = EditorApplication.timeSinceStartup;
        wasFocused = false; lastRemaining = -1; nextHighlight = 0; inspectorMatched = false;
        GuideResult("WAITING");
    }

    private static void GuideResult(string status, string detail = null)
    {
        if (guide == null) return;
        var r = State(guide, status, detail ?? guide.target);
        r.remaining = (int)Math.Ceiling(Math.Max(0, remaining));
        Reply(guide, r);
    }

    private static void TickGuide(double now)
    {
        if (guide == null) return;
        if (guideObject == null) { GuideResult("ERROR", "Target removed"); ClearGuide(false); return; }
        bool focused = UnityTutorPing.IsUnityForeground();
        if (!focused)
        {
            if (wasFocused || lastRemaining < 0) GuideResult("WAITING");
            wasFocused = false; last = now;
            lastRemaining = (int)Math.Ceiling(remaining);
            if (guide.flash) UnityTutorPing.FlashTaskbar();
            return;
        }
        if (!wasFocused)
        {
            UnityTutorPing.StopFlashing();
            if (guide.action == "hierarchy") EditorApplication.ExecuteMenuItem("Window/General/Hierarchy");
            if (guide.action == "inspector")
            {
                Selection.activeGameObject = guideObject;
                EditorApplication.ExecuteMenuItem("Window/General/Inspector");
            }
            if (guide.action == "marker") SceneView.lastActiveSceneView?.Focus();
            nextHighlight = 0; lastRemaining = -1;
        }
        else remaining -= Math.Max(0, now - last);
        wasFocused = true; last = now;
        if (remaining <= 0)
        {
            GuideResult(guide.action == "inspector" && !inspectorMatched ? "NOT_VISIBLE" : "DONE");
            ClearGuide(false); return;
        }
        if (now >= nextHighlight)
        {
            nextHighlight = now + 2.5;
            if (guide.action == "inspector")
            {
                inspectorMatched |= Highlighter.Highlight("Inspector", guide.property, HighlightSearchMode.Identifier);
            }
            EditorApplication.RepaintHierarchyWindow();
            SceneView.RepaintAll();
        }
        int n = (int)Math.Ceiling(remaining);
        if (n != lastRemaining)
        {
            GuideResult(guide.action == "inspector" && !inspectorMatched ? "SEARCHING" : "ACTIVE");
            lastRemaining = n;
        }
    }

    internal static void ClearGuide() => ClearGuide(true);
    private static void ClearGuide(bool report)
    {
        if (guide == null) return;
        if (report) GuideResult("CANCELLED");
        if (guide.action == "inspector") Highlighter.Stop();
        UnityTutorPing.StopFlashing();
        guide = null; guideObject = null;
        EditorApplication.RepaintHierarchyWindow(); SceneView.RepaintAll();
    }

    private static void HierarchyGUI(int instanceId, Rect rect)
    {
        if (guide == null || guide.action != "hierarchy" || !wasFocused || guideObject == null ||
            instanceId != guideObject.GetInstanceID()) return;
        var evt = Event.current;
        if (evt.rawType == EventType.MouseDown && evt.button == 0 && rect.Contains(evt.mousePosition))
        { GuideResult("FOUND"); ClearGuide(false); return; }
        if (evt.type != EventType.Repaint) return;
        var tint = new Color(1f,.83f,.25f,.75f);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1), tint);
        EditorGUI.DrawRect(new Rect(rect.x, rect.yMax-1, rect.width, 1), tint);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1, rect.height), tint);
        EditorGUI.DrawRect(new Rect(rect.xMax-1, rect.y, 1, rect.height), tint);
    }

    private static void SceneGUI(SceneView view)
    {
        if (guide == null || guide.action != "marker" || !wasFocused || guideObject == null ||
            Event.current.type != EventType.Repaint) return;
        Vector3 position = guideObject.transform.position;
        float size = HandleUtility.GetHandleSize(position);
        Color old = Handles.color;
        Handles.color = Color.yellow;
        Handles.DrawWireDisc(position, Vector3.up, size * .7f);
        Handles.color = Color.red;
        Vector3 tip = position + Vector3.up * size * .3f;
        Vector3 start = tip + Vector3.up * size * 1.5f;
        Handles.DrawAAPolyLine(5, start, tip);
        Handles.ConeHandleCap(0, tip, Quaternion.LookRotation(Vector3.down), size * .3f, EventType.Repaint);
        Handles.color = old;
        Handles.Label(start, string.IsNullOrEmpty(guide.label) ? guide.target : guide.label, EditorStyles.boldLabel);
    }

    private static string LessonFile => Path.Combine(Root,"lesson-checkpoint.json");
    private static void SaveLesson()
    {
        var json=JsonUtility.ToJson(new Command { steps=lesson });
        SessionState.SetString(LessonKey,json);
        Directory.CreateDirectory(Root);
        var tmp=LessonFile+".tmp";
        File.WriteAllText(tmp,json);
        if(File.Exists(LessonFile)) File.Replace(tmp,LessonFile,null); else File.Move(tmp,LessonFile);
        SceneView.RepaintAll();
    }

    internal static Check[] Evaluate(Step[] steps)
    {
        return (steps ?? Array.Empty<Step>()).Take(100).Select(s =>
        {
            var result = new Check { label = s?.label ?? "Invalid check" };
            try
            {
                if (s == null) throw new ArgumentException("Missing validation condition");
                if (s.kind == "manual") result.passed = s.manual;
                else if (s.kind == "asset" || s.kind == "folder")
                {
                    string path = AssetPath(s.target);
                    result.passed = s.kind == "asset" ? AssetDatabase.LoadMainAssetAtPath(path) != null : AssetDatabase.IsValidFolder(path);
                    if (!result.passed) result.detail = "Missing " + s.kind + ": " + path;
                }
                else if (s.kind == "selectedAsset" || s.kind == "scriptAsset")
                {
                    string path = AssetPath(s.target);
                    if (s.kind == "selectedAsset")
                        result.passed = Selection.activeObject != null && AssetDatabase.GetAssetPath(Selection.activeObject) == path;
                    else
                    {
                        var source = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                        var type = source != null ? source.GetClass() : null;
                        result.passed = type != null && typeof(MonoBehaviour).IsAssignableFrom(type) &&
                            (string.IsNullOrEmpty(s.expected) || type.Name == s.expected || type.FullName == s.expected);
                    }
                    if (!result.passed) result.detail = "Expected " + s.kind + ": " + path;
                }
                else if (s.kind == "sceneSaved" || s.kind == "sceneOpen")
                {
                    var scene = SceneManager.GetActiveScene();
                    result.passed = !EditorApplication.isPlayingOrWillChangePlaymode &&
                        scene.IsValid() && scene.isLoaded && (s.kind == "sceneOpen" || !scene.isDirty) &&
                        !string.IsNullOrEmpty(scene.path) && (string.IsNullOrEmpty(s.target) || scene.path == s.target);
                    if (!result.passed) result.detail = (s.kind == "sceneSaved" ? "Open the expected scene in Edit mode and save it (Ctrl+S). Current: " : "Open the expected scene in Edit mode. Current: ") + scene.path;
                }
                else if (s.kind == "cinemachinePackage")
                {
                    var package = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                        .FirstOrDefault(p => p.name == "com.unity.cinemachine");
                    result.passed = package != null && package.version.StartsWith("3.", StringComparison.Ordinal) &&
                        AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType("Unity.Cinemachine.CinemachineCamera") != null);
                    if (!result.passed) result.detail = "Install a compatible released Cinemachine 3.x package; wait for compilation.";
                }
                else if (s.kind == "inputSystem")
                {
#if ENABLE_INPUT_SYSTEM
                    result.passed = true;
#else
                    result.detail = "Enable Input System Package (New) or Both under Project Settings > Player > Active Input Handling, then restart Unity.";
#endif
                }
                else if (s.kind == "moveAction" || s.kind == "playerInput")
                {
#if ENABLE_INPUT_SYSTEM
                    var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(AssetPath(s.expected));
                    var map = asset != null ? asset.FindActionMap("Player") : null;
                    var action = map?.FindAction("Move");
                    if (s.kind == "moveAction")
                    {
                        var keys = new Dictionary<string, string> { {"up","<Keyboard>/w"}, {"down","<Keyboard>/s"},
                            {"left","<Keyboard>/a"}, {"right","<Keyboard>/d"} };
                        bool composite = false;
                        var found = new HashSet<string>();
                        if (action != null)
                        {
                            foreach (var binding in action.bindings)
                            {
                                if (!binding.isPartOfComposite)
                                {
                                    if (composite && found.Count == 4) break;
                                    found.Clear();
                                    composite = binding.isComposite &&
                                        (binding.path.Split('(')[0].Equals("Dpad", StringComparison.OrdinalIgnoreCase) ||
                                         binding.path.Split('(')[0].Equals("2DVector", StringComparison.OrdinalIgnoreCase));
                                }
                                else if (composite && keys.TryGetValue(binding.name ?? "", out var key) &&
                                    string.Equals(binding.path, key, StringComparison.OrdinalIgnoreCase) &&
                                    (string.IsNullOrEmpty(binding.groups) || binding.groups.Split(';').Contains("Keyboard&Mouse")))
                                    found.Add(binding.name);
                            }
                        }
                        result.passed = action != null && action.type == UnityEngine.InputSystem.InputActionType.Value &&
                            action.expectedControlType == "Vector2" && composite && found.Count == 4;
                        if (!result.passed) result.detail = "Expected Player/Move (Value, Vector2) with W/up, S/down, A/left, D/right in one 2D Vector composite.";
                    }
                    else
                    {
                        var obj = Resolve(s.target);
                        var inputs = obj.GetComponents<UnityEngine.InputSystem.PlayerInput>();
                        var input = inputs.Length == 1 ? inputs[0] : null;
                        var serialized = input != null ? new SerializedObject(input) : null;
                        var assigned = serialized?.FindProperty("m_Actions")?.objectReferenceValue;
                        result.passed = asset != null && input != null && input.enabled && obj.activeInHierarchy &&
                            assigned == asset && map != null && asset.FindActionMap(input.defaultActionMap) == map &&
                            input.defaultControlScheme == "Keyboard&Mouse" &&
                            input.notificationBehavior == UnityEngine.InputSystem.PlayerNotifications.InvokeCSharpEvents;
                        if (!result.passed) result.detail = "Player needs exactly one enabled Player Input with the expected Actions asset, Default Map Player, Default Scheme Keyboard&Mouse and Behavior Invoke C Sharp Events.";
                    }
#else
                    result.detail = "Input System is not enabled.";
#endif
                }
                else
                {
                    var obj = Resolve(s.target);
                    switch (s.kind)
                    {
                        case "object": result.passed = true; break;
                        case "tag":
                            result.passed = obj.tag == s.expected;
                            result.detail = result.passed ? "Complete" : "Set " + s.target + " tag to " + s.expected + "; current: " + obj.tag;
                            break;
                        case "layer":
                            result.passed = LayerMask.LayerToName(obj.layer) == s.expected;
                            result.detail = result.passed ? "Complete" : "Set " + s.target + " layer to " + s.expected;
                            break;
                        case "active":
                            result.passed = (obj.activeSelf ? "true" : "false") == s.expected;
                            break;
                        case "selected":
                            result.passed = Selection.activeGameObject == obj;
                            break;
                        case "parent":
                            result.passed = string.IsNullOrEmpty(s.expected) ? obj.transform.parent == null :
                                obj.transform.parent == Resolve(s.expected).transform;
                            break;
                        case "componentEnabled":
                            var enabledProperty = new SerializedObject(FindComponent(obj, s.component)).FindProperty("m_Enabled");
                            result.passed = enabledProperty != null && enabledProperty.propertyType == SerializedPropertyType.Boolean &&
                                (enabledProperty.boolValue ? "true" : "false") == s.expected;
                            break;
                        case "cinemachineCamera":
                        case "cinemachineBrain":
                        case "cinemachineTarget":
                        case "cinemachineBehaviors":
                        case "cinemachineFollow":
                            result.passed = CheckCinemachine(obj, s, out string cameraDetail);
                            result.detail = cameraDetail;
                            break;
                        case "orbitComponents":
                        case "orbitGeometry":
                        case "orbitInputs":
                            result.passed = CheckOrbit(obj,s,out string orbitDetail);
                            result.detail = orbitDetail;
                            break;
                        case "prefabInstance":
                            result.passed = PrefabUtility.IsPartOfPrefabInstance(obj) &&
                                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(obj) == AssetPath(s.expected);
                            break;
                        case "component":
                            var acceptedComponents = ComponentChoices(s);
                            var presentComponent = obj.GetComponents<Component>().FirstOrDefault(c => c != null &&
                                acceptedComponents.Any(name => string.Equals(c.GetType().Name, name, StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(c.GetType().FullName, name, StringComparison.OrdinalIgnoreCase)));
                            result.passed = presentComponent != null;
                            if (!result.passed)
                                result.detail = "Missing " + string.Join(" or ", acceptedComponents) + " on " + s.target +
                                    ". Fix: select " + s.target + " in the Hierarchy, open Inspector > Add Component, and add " +
                                    string.Join(" or ", acceptedComponents) + ". Why: this lesson step validates that component. Nothing was changed automatically.";
                            break;
                        case "componentAbsent":
                            result.passed = !obj.GetComponents<Component>().Any(c => c != null &&
                                (c.GetType().Name == s.component || c.GetType().FullName == s.component));
                            if (!result.passed) result.detail = "Remove " + s.component + " from " + s.target;
                            break;
                        case "controllerSetup":
                            var controllers = obj.GetComponents<CharacterController>();
                            var cc = controllers.Length == 1 ? controllers[0] : null;
                            result.passed = cc != null && cc.enabled && obj.activeInHierarchy &&
                                cc.detectCollisions && cc.center.magnitude <= .001f &&
                                Mathf.Abs(cc.height - 2f) <= .001f && Mathf.Abs(cc.radius - .5f) <= .001f &&
                                Mathf.Abs(cc.slopeLimit - 45f) <= .01f && Mathf.Abs(cc.stepOffset - .3f) <= .001f &&
                                Mathf.Abs(cc.skinWidth - .08f) <= .001f && Mathf.Abs(cc.minMoveDistance) <= .001f;
                            if (!result.passed) result.detail = "Enable one Character Controller: Center (0,0,0), Height 2, Radius 0.5, Slope Limit 45, Step Offset 0.3, Skin Width 0.08, Min Move Distance 0.";
                            break;
                        case "solidBox":
                            var boxes = obj.GetComponents<BoxCollider>();
                            var box = boxes.Length == 1 ? boxes[0] : null;
                            result.passed = box != null && box.enabled && !box.isTrigger &&
                                obj.activeInHierarchy && obj.transform.parent == null &&
                                box.center.magnitude <= .001f && (box.size - Vector3.one).magnitude <= .001f &&
                                obj.GetComponent<Rigidbody>() == null;
                            if (!result.passed) result.detail = "TestWall must be a root object with one enabled non-trigger Box Collider, Center (0,0,0), Size (1,1,1), no Rigidbody.";
                            break;
                        case "script":
                            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetPath(s.expected));
                            var behaviour = FindComponent(obj, s.component) as MonoBehaviour;
                            result.passed = script != null && behaviour != null && behaviour.enabled &&
                                MonoScript.FromMonoBehaviour(behaviour) == script;
                            if (!result.passed) result.detail = "Attach and enable " + s.expected + " on " + s.target;
                            break;
                        case "position":
                            result.passed = Vector3.Distance(obj.transform.position, s.vector) <= s.tolerance;
                            if (!result.passed) result.detail = s.target + " position is " + obj.transform.position.ToString("F2") + "; expected " + s.vector.ToString("F2");
                            break;
                        case "scale":
                            result.passed = Vector3.Distance(obj.transform.localScale, s.vector) <= s.tolerance;
                            if (!result.passed) result.detail = s.target + " scale is " + obj.transform.localScale.ToString("F2") + "; expected " + s.vector.ToString("F2");
                            break;
                        case "rotation":
                            result.passed = Quaternion.Angle(obj.transform.localRotation, Quaternion.Euler(s.vector)) <= s.tolerance;
                            if (!result.passed) result.detail = s.target + " local rotation is " + obj.transform.localEulerAngles.ToString("F2") + "; expected " + s.vector.ToString("F2");
                            break;
                        case "mesh":
                            var meshIdentity = TutorStudy.TutorPrimitiveIdentity.Assess(obj, s.expected, s.alternatives,
                                string.Equals(s.intent, "functional", StringComparison.OrdinalIgnoreCase));
                            result.passed = meshIdentity.passed;
                            result.detail = meshIdentity.passed
                                ? (meshIdentity.alternative || meshIdentity.fallback ? meshIdentity.detail : "Complete")
                                : meshIdentity.detail;
                            break;
                        case "property":
                            var prop = new SerializedObject(FindComponent(obj, s.component)).FindProperty(s.property);
                              result.passed = prop != null && PropertyValue(prop) != "<unsupported>" &&
                                  (PropertyValue(prop) == s.expected ||
                                   prop.propertyType == SerializedPropertyType.Float &&
                                   float.TryParse(s.expected,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float expectedFloat) &&
                                   Mathf.Abs(prop.floatValue-expectedFloat)<.001f);
                            if (!result.passed) result.detail = s.target + "." + s.property + " expected " + s.expected + "; found " + (prop == null ? "missing" : PropertyValue(prop));
                            break;
                        default: throw new ArgumentException("Unknown validation kind");
                    }
                }
                if (string.IsNullOrEmpty(result.detail)) result.detail = result.passed ? "Complete" : "Not yet complete";
            }
            catch (Exception e) { result.detail = e.Message; }
            return result;
        }).ToArray();
    }

    private static string[] ComponentChoices(Step step)
    {
        var names = new List<string>();
        if (!string.IsNullOrWhiteSpace(step?.component)) names.Add(step.component.Trim());
        if (step?.alternatives != null)
            foreach (var value in step.alternatives)
                if (!string.IsNullOrWhiteSpace(value) && !names.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase)) names.Add(value.Trim());
        return names.ToArray();
    }

    // No compile-time dependency on Cinemachine, so the installation step works before the package exists.
    private static bool CheckCinemachine(GameObject obj, Step s, out string detail)
    {
        Behaviour Enabled(string type) => obj.GetComponents<Behaviour>().FirstOrDefault(c =>
            c != null && c.GetType().FullName == "Unity.Cinemachine." + type && c.isActiveAndEnabled);
        detail = "";
        if (s.kind == "cinemachineBrain")
        {
            var camera = obj.GetComponent<Camera>();
            bool ok = Enabled("CinemachineBrain") != null && camera != null && camera.isActiveAndEnabled &&
                obj.CompareTag("MainCamera");
            if (!ok) detail = "Keep an enabled Main Camera tagged MainCamera with Cinemachine Brain.";
            return ok;
        }
        var cm = Enabled("CinemachineCamera");
        if (cm == null) { detail = "Add and enable a Cinemachine Camera."; return false; }
        if (s.kind == "cinemachineCamera")
        {
            bool ok = obj.transform.parent == null && obj.GetComponent<Camera>() == null;
            if (!ok) detail = "PlayerCamera should be a separate root Cinemachine Camera, not a Unity Camera.";
            return ok;
        }
        if (s.kind == "cinemachineTarget")
        {
            var target = Resolve(s.expected).transform;
            var serialized = new SerializedObject(cm);
            var tracking = serialized.FindProperty("Target.TrackingTarget");
            var custom = serialized.FindProperty("Target.CustomLookAtTarget");
            bool ok = tracking != null && tracking.objectReferenceValue == target && custom != null && !custom.boolValue;
            if (!ok) detail = "Assign Player to Tracking Target and disable the separate Look At target.";
            return ok;
        }
        var follow = Enabled("CinemachineFollow");
        var aim = Enabled("CinemachineRotationComposer");
        if (follow == null || aim == null)
        { detail = "Set Position Control to Follow and Rotation Control to Rotation Composer."; return false; }
        if (s.kind == "cinemachineBehaviors") return true;
        var so = new SerializedObject(follow);
        var offset = so.FindProperty("FollowOffset");
        var binding = so.FindProperty("TrackerSettings.BindingMode");
        var damping = so.FindProperty("TrackerSettings.PositionDamping");
        bool correct = offset != null && offset.propertyType == SerializedPropertyType.Vector3 &&
            Vector3.Distance(offset.vector3Value,s.vector) <= .01f &&
            binding != null && PropertyValue(binding) == "WorldSpace" &&
            damping != null && damping.propertyType == SerializedPropertyType.Vector3 &&
            Vector3.Distance(damping.vector3Value,Vector3.one*.5f) <= .01f;
        if (!correct) detail = "Set World Space binding, Follow Offset (0,4,-7), Position Damping (0.5,0.5,0.5). If fields differ, check the installed package version.";
        return correct;
    }

    private static bool CheckOrbit(GameObject obj, Step s, out string detail)
    {
        Behaviour Enabled(string type) => obj.GetComponents<Behaviour>().FirstOrDefault(b =>
            b != null && b.isActiveAndEnabled && b.GetType().FullName == "Unity.Cinemachine."+type);
        var orbital = Enabled("CinemachineOrbitalFollow");
        var aim = Enabled("CinemachineRotationComposer");
        if (orbital == null || aim == null || Enabled("CinemachineCamera") == null || Enabled("CinemachineFollow") != null)
        { detail="Set Position Control to Orbital Follow and Rotation Control to Rotation Composer."; return false; }
        if (s.kind=="orbitComponents") { detail="Complete"; return true; }
        var so = new SerializedObject(orbital);
        bool Float(SerializedObject o,string path,float value) => o.FindProperty(path) is SerializedProperty p &&
            p.propertyType==SerializedPropertyType.Float && Mathf.Abs(p.floatValue-value)<.001f;
        bool Bool(SerializedObject o,string path,bool value) => o.FindProperty(path) is SerializedProperty p &&
            p.propertyType==SerializedPropertyType.Boolean && p.boolValue==value;
        bool Vec(SerializedObject o,string path,Vector3 value) => o.FindProperty(path) is SerializedProperty p &&
            p.propertyType==SerializedPropertyType.Vector3 && Vector3.Distance(p.vector3Value,value)<.01f;
        bool Range(string path,Vector2 value) => so.FindProperty(path) is SerializedProperty p &&
            p.propertyType==SerializedPropertyType.Vector2 && Vector2.Distance(p.vector2Value,value)<.01f;
        if (s.kind=="orbitGeometry")
        {
            bool ok=PropertyValue(so.FindProperty("TrackerSettings.BindingMode"))=="WorldSpace" &&
                PropertyValue(so.FindProperty("OrbitStyle"))=="Sphere" && Float(so,"Radius",8) &&
                Vec(so,"TargetOffset",Vector3.zero) && Vec(so,"TrackerSettings.PositionDamping",Vector3.one*.5f) &&
                Range("HorizontalAxis.Range",new Vector2(-180,180)) && Bool(so,"HorizontalAxis.Wrap",true) &&
                Range("VerticalAxis.Range",new Vector2(-10,60)) && Bool(so,"VerticalAxis.Wrap",false) &&
                Range("RadialAxis.Range",Vector2.one) && Float(so,"RadialAxis.Value",1) &&
                new[]{"HorizontalAxis","VerticalAxis","RadialAxis"}.All(a=>Bool(so,a+".Recentering.Enabled",false));
            detail=ok?"Complete":"Check World Space, Sphere, radius 8, zero offset, damping .5, ranges and recentering.";
            return ok;
        }
        var controller=Enabled("CinemachineInputAxisController");
        if(controller==null){detail="Add enabled Cinemachine Input Axis Controller.";return false;}
        var cs=new SerializedObject(controller);
        var entries=cs.FindProperty("m_ControllerManager.Controllers");
        if(entries==null || !entries.isArray){detail="Controller list unavailable; synchronize controllers.";return false;}
#if ENABLE_INPUT_SYSTEM
        var asset=AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(AssetPath(s.expected));
        var look=asset?.FindActionMap("Player")?.FindAction("Look");
        if(look==null || look.expectedControlType!="Vector2" ||
            !look.bindings.Any(b=>b.path=="<Pointer>/delta")) {detail="Expected Player/Look Vector2 with pointer delta.";return false;}
        bool Axis(string name,float gain,bool enabled)
        {
            for(int i=0;i<entries.arraySize;i++)
            {
                var e=entries.GetArrayElementAtIndex(i);
                if(e.FindPropertyRelative("Name")?.stringValue!=name ||
                    e.FindPropertyRelative("Owner")?.objectReferenceValue!=orbital) continue;
                if(e.FindPropertyRelative("Enabled")?.boolValue!=enabled) return false;
                if(!enabled)return true;
                var reference=e.FindPropertyRelative("Input.InputAction")?.objectReferenceValue as UnityEngine.InputSystem.InputActionReference;
                return reference!=null && reference.action==look &&
                    Mathf.Abs((e.FindPropertyRelative("Input.Gain")?.floatValue ?? 999)-gain)<.001f &&
                    e.FindPropertyRelative("Input.CancelDeltaTime")?.boolValue==true &&
                    Mathf.Abs(e.FindPropertyRelative("Driver.AccelTime")?.floatValue ?? 999)<.001f &&
                    Mathf.Abs(e.FindPropertyRelative("Driver.DecelTime")?.floatValue ?? 999)<.001f;
            }
            return false;
        }
        bool correct=cs.FindProperty("PlayerIndex")?.intValue==-1 && Bool(cs,"AutoEnableInputs",true) &&
            Axis("Look Orbit X",.2f,true) && Axis("Look Orbit Y",-.2f,true) && Axis("Orbit Scale",0,false);
        detail=correct?"Complete":"Check Player Index -1, Auto Enable, both Player/Look references, gains +.2/-.2, Cancel Delta Time, zero acceleration/deceleration, disabled Orbit Scale.";
        return correct;
#else
        detail="Input System disabled.";return false;
#endif
    }

    internal static string PropertyValue(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.Integer: return p.longValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case SerializedPropertyType.Float: return p.doubleValue.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
            case SerializedPropertyType.Boolean: return p.boolValue ? "true" : "false";
            case SerializedPropertyType.String: return p.stringValue;
            case SerializedPropertyType.Enum: return p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length ? p.enumNames[p.enumValueIndex] : p.enumValueIndex.ToString();
              case SerializedPropertyType.Vector2: return p.vector2Value.ToString("F3");
              case SerializedPropertyType.Vector3: return p.vector3Value.ToString("F3");
            case SerializedPropertyType.ObjectReference: return p.objectReferenceValue == null ? "null" : p.objectReferenceValue.name;
            default: return "<unsupported>";
        }
    }

    internal static Sample Snapshot(Command c)
    {
        var o = Resolve(c.target);
        var values = new List<string>();
        var components = o.GetComponents<Component>().Where(x => x != null).ToArray();
        foreach (var component in components)
        {
            if (!string.IsNullOrEmpty(c.component) && component.GetType().Name != c.component) continue;
            if (!(component is MonoBehaviour) && string.IsNullOrEmpty(c.component)) continue;
            var iterator = new SerializedObject(component).GetIterator();
            bool enter = true;
            while (iterator.NextVisible(enter) && values.Count < 100)
            {
                enter = false;
                if (iterator.propertyPath == "m_Script") continue;
                values.Add(component.GetType().Name + "." + iterator.propertyPath + "=" + PropertyValue(iterator));
            }
        }
        var rb = o.GetComponent<Rigidbody>();
        var controller = o.GetComponent<CharacterController>();
        if (controller != null) values.Add("CharacterController.isGrounded=" + controller.isGrounded);
        return new Sample { target = HierarchyPath(o), scene = o.scene.name, playing = EditorApplication.isPlaying,
            active = o.activeInHierarchy, position = o.transform.position, rotation = o.transform.eulerAngles,
            scale = o.transform.localScale, velocity = rb != null ? rb.linearVelocity :
                controller != null ? controller.velocity : Vector3.zero,
            components = components.Select(x => x.GetType().Name).ToArray(), values = values.ToArray() };
    }

    private static void Capture(Command c)
    {
        // Screen pixels are only read on explicit request, with Unity in foreground.
        if (c.kind != "scene" && c.kind != "game" && c.kind != "inspector")
            throw new ArgumentException("Capture kind must be scene, game, or inspector");
        if (!UnityTutorPing.IsUnityForeground()) { Reply(c, "WAIT_FOCUS", "Focus Unity and retry"); return; }
        EditorWindow window = c.kind == "scene" ? SceneView.lastActiveSceneView :
            Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(w =>
                w.GetType().Name == (c.kind == "game" ? "GameView" : "InspectorWindow"));
        if (window == null) throw new ArgumentException("Requested window is unavailable");
        if (EditorWindow.focusedWindow != window) { Reply(c, "WAIT_FOCUS", "Focus the requested editor tab and retry"); return; }
        Rect rect = window.position;
        int width = Mathf.RoundToInt(rect.width), height = Mathf.RoundToInt(rect.height);
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192 || (long)width * height > 25000000)
            throw new ArgumentException("Invalid screenshot dimensions");
        var pixels = UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(rect.position, width, height);
        if (pixels == null || pixels.Length != width * height) throw new InvalidOperationException("Unexpected screenshot pixel count");
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        string file = c.id + ".png";
        try { texture.SetPixels(pixels); texture.Apply(); File.WriteAllBytes(Path.Combine(Root, file), texture.EncodeToPNG()); }
        finally { Object.DestroyImmediate(texture); }
        var result = State(c, "OK"); result.file = file; Reply(c, result);
    }

    // Fixed, reversible options; never disable scene reload or mutate settings
    // in a dirty scene or during a Play transition.
    private static void PlayReload(Command c)
    {
        if (c.kind != "status")
        {
            if (!c.approved || EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Reload change requires approval and clean Edit mode");
            if (c.kind != "fast" && c.kind != "default")
                throw new ArgumentException("Expected status, fast or default");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = c.kind == "fast" ?
                EnterPlayModeOptions.DisableDomainReload : EnterPlayModeOptions.None;
            AssetDatabase.SaveAssets();
        }
        var options=EditorSettings.enterPlayModeOptionsEnabled ? EditorSettings.enterPlayModeOptions : EnterPlayModeOptions.None;
        Reply(c, "OK", $"Domain reload={!options.HasFlag(EnterPlayModeOptions.DisableDomainReload)}; scene reload={!options.HasFlag(EnterPlayModeOptions.DisableSceneReload)}");
    }

    private static void Play(Command c)
    {
        switch (c.kind)
        {
            case "start":
                if (Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                    throw new InvalidOperationException("Save your scenes before starting Play mode");
                EditorApplication.isPlaying = true; break;
            case "stop": EditorApplication.isPlaying = false; break;
            case "pause":
                if (!EditorApplication.isPlaying) throw new InvalidOperationException("Not in Play mode");
                EditorApplication.isPaused = true; break;
            case "resume":
                if (!EditorApplication.isPlaying) throw new InvalidOperationException("Not in Play mode");
                EditorApplication.isPaused = false; break;
            case "step":
                if (!EditorApplication.isPlaying || !EditorApplication.isPaused) throw new InvalidOperationException("Pause Play mode first");
                EditorApplication.Step(); break;
            default: throw new ArgumentException("Unknown Play action");
        }
        Reply(c, "REQUESTED", c.kind);
    }

    private static string AssetPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
            path.Contains("..") || path.Contains("\\") || path.Contains(":"))
            throw new ArgumentException("Expected a project-relative Assets/ path");
        return path;
    }

    private static string NewAssetPath(string path)
    {
        path = AssetPath(path);
        string directory = Path.GetDirectoryName(path).Replace('\\','/');
        if (!AssetDatabase.IsValidFolder(directory)) throw new ArgumentException("Destination folder does not exist");
        string physical = Path.Combine(Path.GetDirectoryName(Application.dataPath), path);
        if (File.Exists(physical) || Directory.Exists(physical) || File.Exists(physical + ".meta"))
            throw new IOException("Destination exists; will not overwrite");
        return path;
    }

    private static void Insert(Command c)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Asset insertion requires Edit mode");
        switch (c.action)
        {
            case "primitive":
                if (!Enum.TryParse<PrimitiveType>(c.kind, true, out var type) || !Enum.IsDefined(typeof(PrimitiveType), type))
                    throw new ArgumentException("Unknown primitive");
                var go = GameObject.CreatePrimitive(type);
                go.name = string.IsNullOrWhiteSpace(c.label) ? type.ToString() : c.label;
                go.transform.position = c.position; go.transform.localScale = c.scale;
                Undo.RegisterCreatedObjectUndo(go, "Unity Tutor create primitive");
                EditorSceneManager.MarkSceneDirty(go.scene);
                Reply(c, "OK", HierarchyPath(go)); break;
            case "material":
                string materialPath = NewAssetPath(c.path);
                if (!materialPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Use .mat");
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader not found");
                var mat = new Material(shader); mat.SetColor("_BaseColor", c.color);
                AssetDatabase.CreateAsset(mat, materialPath);
                AssetDatabase.SaveAssets(); Reply(c, "OK", materialPath); break;
            case "prefab":
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPath(c.path));
                if (prefab == null || !PrefabUtility.IsPartOfPrefabAsset(prefab)) throw new ArgumentException("Prefab asset required");
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(instance, "Unity Tutor instantiate prefab");
                instance.transform.position = c.position;
                EditorSceneManager.MarkSceneDirty(instance.scene);
                Reply(c, "OK", HierarchyPath(instance)); break;
            case "prefab.create":
                string prefabPath = NewAssetPath(c.path);
                if (!prefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Use .prefab");
                if (PrefabUtility.SaveAsPrefabAsset(Resolve(c.target), prefabPath) == null)
                    throw new IOException("Prefab save failed");
                Reply(c, "OK", prefabPath); break;
            case "material.apply":
                var renderer = Resolve(c.target).GetComponent<Renderer>();
                var applied = AssetDatabase.LoadAssetAtPath<Material>(AssetPath(c.path));
                if (renderer == null || applied == null) throw new ArgumentException("Renderer and material asset required");
                Undo.RecordObject(renderer, "Unity Tutor apply material");
                renderer.sharedMaterial = applied;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                EditorSceneManager.MarkSceneDirty(renderer.gameObject.scene);
                Reply(c, "OK", c.target); break;
            case "import":
                string dest = NewAssetPath(c.path);
                string source = c.source;
                if (string.IsNullOrEmpty(source) || source != Path.GetFileName(source) || source.Contains(":"))
                    throw new ArgumentException("Source must be a filename staged in Library/UnityTutor/imports");
                string ext = Path.GetExtension(source).ToLowerInvariant();
                if (!new[] { ".fbx", ".obj", ".png", ".jpg", ".jpeg", ".tga", ".wav", ".ogg", ".mp3" }.Contains(ext) ||
                    !string.Equals(Path.GetExtension(dest), ext, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Unsupported or mismatched asset extension");
                string staged = Path.Combine(Root, "imports", source);
                if (!File.Exists(staged)) throw new FileNotFoundException("Staged file not found");
                if ((File.GetAttributes(staged) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Symlink source not allowed");
                File.Copy(staged, Path.Combine(Path.GetDirectoryName(Application.dataPath), dest), false);
                AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceSynchronousImport);
                if (AssetDatabase.LoadMainAssetAtPath(dest) == null) throw new IOException("Import did not produce an asset");
                Reply(c, "OK", dest); break;
        }
    }

    internal class TutorLessonWindow : EditorWindow
    {
        private Vector2 scroll;
        private double nextRefresh;
        [SerializeField] private Vector2 queueScroll;
        private string queueKey;
        [SerializeField] private int practiceTab;
        internal static void Open(bool focus = true)
        {
            var windows = Resources.FindObjectsOfTypeAll<TutorLessonWindow>();
            if (windows.Length > 0)
            {
                if (focus) windows[0].Focus();
                for (int i = 1; i < windows.Length; i++) windows[i].Close();
                return;
            }
            var window = GetWindow<TutorLessonWindow>("Unity Tutor", focus);
            window.minSize = new Vector2(280, 240);
        }
        private void OnInspectorUpdate()
        {
            if (EditorApplication.timeSinceStartup < nextRefresh) return;
            nextRefresh = EditorApplication.timeSinceStartup + .5;
            checks = Evaluate(lesson); Repaint();
        }
        private void OnGUI()
        {
            practiceTab = GUILayout.Toolbar(practiceTab,new[]{"Lesson","Practice","Review"});
            if(practiceTab==2){ TutorStudy.Review.Draw(); return; }
            if(practiceTab==1){ UnityTutorPractice.Draw(); return; }
            var queue = UnityTutorQueue.PresentationState;
            if (UnityTutorQueue.HasActiveQueue || lesson.Length == 0)
            {
                string key = queue.id + "/" + queue.index;
                if (key != queueKey) { queueScroll = Vector2.zero; queueKey = key; }
                UnityTutorQueue.DrawPanel(ref queueScroll);
                return;
            }
            EditorGUILayout.LabelField("Unity Tutor — Lesson", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(checks.Count(x => x.passed) + "/" + checks.Length + " complete");
            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int i = 0; i < lesson.Length && i < checks.Length; i++)
            {
                var step = lesson[i]; var check = checks[i];
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                if (step.kind == "manual")
                {
                    bool old = step.manual;
                    step.manual = EditorGUILayout.ToggleLeft(step.label, step.manual);
                    if (old != step.manual) SaveLesson();
                }
                else EditorGUILayout.LabelField((check.passed ? "[OK] " : "[ ] ") + step.label, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(check.detail ?? "", EditorStyles.wordWrappedMiniLabel);
                if (!check.passed && step.kind != "asset" && step.kind != "folder" &&
                    step.kind != "manual" && GUILayout.Button("Show object"))
                {
                    try { BeginGuide(new Command { id = "lesson-guide", action = "hierarchy", target = step.target, seconds = 20, flash = false }); }
                    catch (Exception e) { ShowNotification(new GUIContent(e.Message)); }
                }
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndScrollView();
        }
    }

    [MenuItem("Tools/Unity Tutor/Lesson")]
    private static void OpenLesson() => TutorLessonWindow.Open();

    [MenuItem("Tools/Unity Tutor/Open panel")]
    private static void ToggleOverlay()
    {
        TutorLessonWindow.Open();
    }
}
