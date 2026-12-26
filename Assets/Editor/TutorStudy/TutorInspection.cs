using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Stage B inspection and structured evidence foundation. All probes are local,
    // read-only, bounded and optional-dependency safe. No scene objects are created.
    public static class TutorInspection
    {
        [Serializable] public class EvidenceItem
        {
            public string category, subject, observation, actual, expected, unit, status, detail, source, timestampUtc;
        }
        [Serializable] public class Report
        {
            public string schema = "tutor-inspection-1", version, generatedUtc, scope, editorState;
            public string[] capabilities, items, limitations, blockedDependents;
            public EvidenceItem[] evidence;
            public TutorPerformanceInspection.Report performance;
            public TutorEditorInspection.Report editorDetails;
        public TutorSubsystemInspection.Report subsystems;
        }
        public const int MaxAdapters = 32, MaxEvidence = 200, MaxItems = 400, MaxLimitations = 64;

        private static readonly Dictionary<string, Func<string[]>> Adapters =
            new Dictionary<string, Func<string[]>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> LogCounts = new Dictionary<string, int> {
            {"log", 0}, {"warning", 0}, {"error", 0}, {"exception", 0}
        };
        private static readonly List<string> MotionHistory = new List<string>();
        private static string lastLogLevel = "none";
        private static string lastLogUtc = "";
        private static bool hooked;
        private static readonly string[] Scopes = {
            "inspect.all", "inspect.capabilities", "inspect.input", "inspect.camera",
            "inspect.settings", "inspect.performance", "inspect.editor", "inspect.assets",
            "inspect.subsystems", "inspect.collaboration"
        };

        public static string[] InspectionActions => Scopes;
        public static bool IsInspectionAction(string action) =>
            !string.IsNullOrEmpty(action) && Scopes.Contains(action, StringComparer.Ordinal);

        public static void RegisterAdapter(string name, Func<string[]> inspect)
        {
            if(string.IsNullOrWhiteSpace(name) || name.Length > 48) throw new ArgumentException("Adapter name must be 1-48 characters.");
            if(inspect == null) throw new ArgumentNullException(nameof(inspect));
            if(!Adapters.ContainsKey(name) && Adapters.Count >= MaxAdapters) throw new InvalidOperationException("At most " + MaxAdapters + " inspection adapters are supported.");
            Adapters[name] = inspect;
        }
        public static void UnregisterAdapter(string name)
        {
            if(!string.IsNullOrEmpty(name)) Adapters.Remove(name);
        }
        public static string[] AdapterNames() => Adapters.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();

        public static Report Run(string action, string targetFilter = null)
        {
            EnsureHooks();
            string scope = string.IsNullOrEmpty(action) ? "inspect.all" : action;
            if(!Scopes.Contains(scope, StringComparer.Ordinal)) throw new ArgumentException("Unsupported inspection action.");
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("o"),
                scope = scope,
                editorState = TutorAutomation.EditorState(),
                capabilities = Capabilities(),
                limitations = new List<string>().ToArray()
            };
            var items = new List<string>();
            var evidence = new List<EvidenceItem>();
            var limits = new List<string>();
            TutorPerformanceInspection.Report performance = null;
            TutorEditorInspection.Report editorDetails = null;
            TutorSubsystemInspection.Report subsystemReport = null;
            try
            {
                bool all = scope == "inspect.all";
                if(scope == "inspect.capabilities" || all) AddCapabilityItems(items, evidence);
                if(scope == "inspect.input" || all) InputProbe(items, evidence, limits);
                if(scope == "inspect.camera" || all) CameraProbe(items, evidence, limits);
                if(scope == "inspect.settings" || all) SettingsProbe(items, evidence, limits, scope == "inspect.settings");
                if(scope == "inspect.performance" || all) performance = PerformanceProbe(items, evidence, limits);
                if(scope == "inspect.editor" || all) editorDetails = EditorProbe(items, evidence);
                if(scope == "inspect.assets" || all) AssetProbe(items, evidence, limits);
                if(scope == "inspect.subsystems" || all) subsystemReport = SubsystemProbe(items, evidence, limits, scope == "inspect.subsystems");
                if(scope == "inspect.collaboration" || all) CollaborationProbe(items, evidence, limits);
                if(all) ExtensionProbe(items, evidence, limits);
            }
            catch(Exception e)
            {
                limits.Add("Inspection probe failed: " + e.GetType().Name);
                AddEvidence(evidence, "inspection", scope, "bounded probe failed", e.GetType().Name, "", "", "error", "A probe failed without mutating the project.", "TutorInspection");
            }
            report.items = items.Take(MaxItems).ToArray();
            report.evidence = evidence.Take(MaxEvidence).ToArray();
            report.limitations = limits.Take(MaxLimitations).ToArray();
            report.blockedDependents = new string[0];
            report.performance = performance;
            report.editorDetails = editorDetails;
            report.subsystems = subsystemReport;
            return report;
        }

        private static string[] Capabilities()
        {
            var list = new List<string> { "read-only", "bounded", "structured-evidence", "no-scene-writes", "portable-capability-probes" };
            if(Type("UnityEngine.InputSystem.InputSystem") != null) list.Add("optional-input-system");
            else list.Add("optional-input-system-unavailable");
            if(Type("Cinemachine.CinemachineBrain") != null) list.Add("optional-cinemachine");
            else list.Add("optional-cinemachine-unavailable");
            string sf = TutorAutomation.SceneFusionStatus();
            list.Add("optional-scene-fusion:" + sf);
            foreach(var name in AdapterNames()) list.Add("adapter:" + name);
            return list.ToArray();
        }
        private static void AddCapabilityItems(List<string> items, List<EvidenceItem> evidence)
        {
            items.Add("inspectionActions=" + string.Join(",", Scopes));
            items.Add("adapters=" + string.Join(",", AdapterNames()));
            items.Add("maxAdapters=" + MaxAdapters);
            items.Add("maxEvidence=" + MaxEvidence);
            items.Add("adapterContract=Func<string[]> returning bounded key=value lines");
            items.Add("extension=register optional adapters via TutorInspection.RegisterAdapter");
            AddEvidence(evidence, "capabilities", "Inspection", "inspection actions and adapters enumerated", Scopes.Length + " actions; " + AdapterNames().Length + " adapters", "bounded inventory", "items", "observed", "Read-only capability inventory is versioned by report schema and bounded by MaxItems/MaxEvidence.", "TutorInspection");
        }

        private static void InputProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits)
        {
            AddEvidence(evidence, "input", "Cursor", "lock and visibility observed", Cursor.lockState + "/" + Cursor.visible, "any", "", "observed", "Cursor state affects gameplay look input.", "UnityEngine.Cursor");
            items.Add("cursor.lockState=" + Cursor.lockState);
            items.Add("cursor.visible=" + Cursor.visible);
            bool editorFocused = EditorWindow.focusedWindow != null;
            bool gameViewFocused = editorFocused && EditorWindow.focusedWindow.GetType().Name == "GameView";
            items.Add("application.focused=" + Application.isFocused);
            items.Add("application.isPlaying=" + EditorApplication.isPlaying);
            items.Add("editor.focusedWindow=" + (editorFocused ? EditorWindow.focusedWindow.GetType().Name : "none"));
            items.Add("gameViewFocused=" + gameViewFocused);
            AddEvidence(evidence, "input.focus", "Editor", "focus and cursor state observed",
                "applicationFocused=" + Application.isFocused + "; gameViewFocused=" + gameViewFocused + "; cursorLock=" + Cursor.lockState + "; cursorVisible=" + Cursor.visible,
                "reported", "", "observed",
                "Focus and cursor state are observed without changing cursor lock or visibility; delivered input is not proof of gameplay consumption.",
                "TutorInspection.InputProbe");
            Type inputSystem = Type("UnityEngine.InputSystem.InputSystem");
            if(inputSystem == null)
            {
                limits.Add("Optional Input System package is not installed; only cursor state is available.");
                AddEvidence(evidence, "input", "InputSystem", "package available", "false", "true", "", "unavailable", "Install the optional Input System package for device, action and PlayerInput diagnostics.", "reflection");
                return;
            }
            items.Add("inputSystem.package=available");
            object devices = ReadStatic(inputSystem, "devices");
            int deviceCount = 0;
            var names = new List<string>();
            var enumerable = devices as System.Collections.IEnumerable;
            if(enumerable != null)
                foreach(var device in enumerable)
                {
                    if(deviceCount >= 64) { limits.Add("Device listing bounded to 64."); break; }
                    deviceCount++;
                    string sim = GetMember(device, "displayName") as string;
                    if(string.IsNullOrEmpty(sim)) sim = GetMember(device, "name") as string;
                    string id = Convert.ToString(GetMember(device, "deviceId"));
                    if(names.Count < 12) names.Add((sim ?? "device") + "#" + id);
                }
            items.Add("inputSystem.deviceCount=" + deviceCount);
            items.Add("inputSystem.devices=" + string.Join(",", names));
            AddEvidence(evidence, "input", "InputSystem", "available devices enumerated", deviceCount.ToString(), "bounded >=0", "devices", "observed", "Device names are truncated to 12 for bounded output.", "UnityEngine.InputSystem");
            foreach(var kind in new[] {"Keyboard", "Mouse", "Gamepad", "Touchscreen"})
            {
                Type t = Type("UnityEngine.InputSystem." + kind);
                if(t == null) continue;
                object current = ReadStatic(t, "current");
                bool present = current != null;
                items.Add("inputSystem." + kind.ToLowerInvariant() + ".present=" + present);
                AddEvidence(evidence, "input", kind, "current device present", present ? "true" : "false", "any", "", "observed", "Absent devices are reported without treating them as failures.", "reflection");
            }
            Type mouseType = Type("UnityEngine.InputSystem.Mouse");
            if(mouseType != null)
            {
                items.Add("mouse.displacementSemantics=per-frame pixel delta reported through the pointing device delta control");
                items.Add("mouse.scrollSemantics=scroll delta vector; positive y is upward wheel scroll");
                object mouse = ReadStatic(mouseType, "current");
                if(mouse == null)
                {
                    items.Add("mouse.current=unavailable");
                    AddEvidence(evidence, "input", "Mouse", "current mouse state observed", "unavailable", "live device", "", "unavailable", "No current mouse device is present.", "reflection");
                }
                else
                {
                    string delta = ControlValue(mouse, "delta");
                    string position = ControlValue(mouse, "position");
                    string scroll = ControlValue(mouse, "scroll");
                    string left = ButtonPressed(mouse, "leftButton");
                    string right = ButtonPressed(mouse, "rightButton");
                    string middle = ButtonPressed(mouse, "middleButton");
                    string state = "delta=" + delta + ";position=" + position + ";scroll=" + scroll + ";left=" + left + ";right=" + right + ";middle=" + middle;
                    items.Add("mouse.current=available");
                    items.Add("mouse.state=" + state);
                    items.Add("mouse.consumptionNote=delivered deltas and button states are observable here; verify InputAction values and gameplay transforms for consumption.");
                    AddEvidence(evidence, "input", "Mouse", "mouse delta, position, scroll and buttons observed", state, "read-only snapshot", "mouse-state", "observed", "Pointer values are read without enabling or modifying devices. Delivered input is not proof gameplay consumed it; compare action values and transforms.", "reflection");
                    if(MotionHistory.Count >= 8) MotionHistory.RemoveAt(0);
                    MotionHistory.Add(Time.realtimeSinceStartup.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ":" + state);
                }
            }
            items.Add("input.motionHistory.count=" + MotionHistory.Count);
            for(int i = 0; i < MotionHistory.Count; i++) items.Add("input.motionHistory[" + i + "]=" + MotionHistory[i]);
            bool motionActive = false;
            for(int i = 0; i < MotionHistory.Count; i++)
                if(!MotionHistory[i].Contains("delta=(0.00, 0.00);position") || MotionHistory[i].Contains("left=true") || MotionHistory[i].Contains("right=true") || MotionHistory[i].Contains("middle=true")) { motionActive = true; break; }
            items.Add("input.motionPattern=" + (MotionHistory.Count == 0 ? "unobserved" : motionActive ? "active" : "idle"));
            AddEvidence(evidence, "input", "InputMotion", "bounded recent pointer motion history", MotionHistory.Count + " samples; pattern=" + (motionActive ? "active" : MotionHistory.Count == 0 ? "unobserved" : "idle"), "max 8", "samples", "observed", "Bounded rolling snapshot only; not a continuous event log and not proof of gameplay consumption.", "TutorInspection.InputProbe");
            items.Add("input.observationBound=64 devices, 24 action values, 8 motion samples");
            Type playerInputType = Type("UnityEngine.InputSystem.PlayerInput");
            if(playerInputType != null)
            {
                object all = ReadStatic(playerInputType, "all");
                var list = all as System.Collections.IEnumerable;
                int count = 0;
                var lines = new List<string>();
                var actionLines = new List<string>();
                int actionTotal = 0, actionMapTotal = 0;
                if(list != null)
                    foreach(var pi in list)
                    {
                        if(count >= 16) { limits.Add("PlayerInput listing bounded to 16."); break; }
                        count++;
                        string scheme = Convert.ToString(GetMember(pi, "currentControlScheme"));
                        string map = Convert.ToString(GetMember(pi, "defaultActionMap"));
                        string active = pi is Behaviour behaviour ? (behaviour != null && behaviour.isActiveAndEnabled).ToString().ToLowerInvariant() : "unknown";
                        object devs = GetMember(pi, "devices");
                        int paired = 0;
                        if(devs is System.Collections.IEnumerable de) foreach(var unused in de) paired++;
                        lines.Add("active=" + active + ";scheme=" + scheme + ";defaultMap=" + map + ";pairedDevices=" + paired + ";actionsSelection=runtime");
                        try
                        {
                            object asset = GetMember(pi, "actions");
                            if(asset != null)
                            {
                                string assetName = Convert.ToString(GetMember(asset, "name"));
                                items.Add("playerInput.actionsInstance=" + (string.IsNullOrEmpty(assetName) ? "InputActionAsset" : assetName) + "#" + asset.GetHashCode() + ";selection=runtime");
                                object mapsObj = GetMember(asset, "actionMaps");
                                if(mapsObj is System.Collections.IEnumerable maps)
                                    foreach(var mapState in maps)
                                    {
                                        if(actionMapTotal >= 8) { if(!limits.Contains("Action map listing bounded to 8.")) limits.Add("Action map listing bounded to 8."); break; }
                                        actionMapTotal++;
                                        string mapName = Convert.ToString(GetMember(mapState, "name"));
                                        object actionsObj = GetMember(mapState, "actions");
                                        if(actionsObj is System.Collections.IEnumerable actions)
                                            foreach(var action in actions)
                                            {
                                                if(actionTotal >= 32) { if(!limits.Contains("Action listing bounded to 32.")) limits.Add("Action listing bounded to 32."); break; }
                                                actionTotal++;
                                                string actionName = Convert.ToString(GetMember(action, "name"));
                                                string actionType = Convert.ToString(GetMember(action, "type"));
                                                string enabledText = GetMember(action, "enabled") is bool enabled ? enabled.ToString().ToLowerInvariant() : "unknown";
                                                int controls = 0;
                                                if(GetMember(action, "controls") is System.Collections.IEnumerable controlsList)
                                                    foreach(var unusedControl in controlsList) controls++;
                                                object value = null;
                                                try
                                                {
                                                    var read = action.GetType().GetMethod("ReadValueAsObject", BindingFlags.Instance | BindingFlags.Public, null, System.Type.EmptyTypes, null);
                                                    if(read != null) value = read.Invoke(action, null);
                                                    if(value == null)
                                                    {
                                                        System.Type valueType = GetMember(action, "valueType") as System.Type;
                                                        if(valueType == null)
                                                        {
                                                            string expectedType = Convert.ToString(GetMember(action, "expectedControlType"));
                                                            if(expectedType == "Button" || expectedType == "Axis" || expectedType == "float" || string.IsNullOrEmpty(expectedType)) valueType = typeof(float);
                                                            else if(expectedType == "Vector2") valueType = typeof(Vector2);
                                                            else if(expectedType == "Vector3") valueType = typeof(Vector3);
                                                            else if(expectedType == "Quaternion") valueType = typeof(Quaternion);
                                                            else if(expectedType == "Vector2Int") valueType = typeof(Vector2Int);
                                                            else if(expectedType == "Vector3Int") valueType = typeof(Vector3Int);
                                                            else if(expectedType == "Integer") valueType = typeof(int);
                                                            else if(expectedType == "Double") valueType = typeof(double);
                                                            else valueType = typeof(float);
                                                        }
                                                        System.Reflection.MethodInfo genericRead = null;
                                                        foreach(var method in action.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public))
                                                            if(method.Name == "ReadValue" && method.IsGenericMethodDefinition &&
                                                               method.GetGenericArguments().Length == 1 && method.GetParameters().Length == 0)
                                                            {
                                                                genericRead = method;
                                                                break;
                                                            }
                                                        if(genericRead != null) value = genericRead.MakeGenericMethod(valueType).Invoke(action, null);
                                                    }
                                                }
                                                catch { }
                                                string valueText = value == null ? "null" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
                                                if(actionLines.Count < 24) actionLines.Add(mapName + "." + actionName + " type=" + actionType + " enabled=" + enabledText + " controls=" + controls + " value=" + (string.IsNullOrEmpty(valueText) ? "null" : valueText));
                                            }
                                    }
                            }
                        }
                        catch(Exception ex) { if(limits.Count < 64) limits.Add("Action reflection failed: " + ex.GetType().Name); }
                    }
                items.Add("playerInput.count=" + count);
                for(int i = 0; i < lines.Count; i++) items.Add("playerInput[" + i + "]=" + lines[i]);
                items.Add("playerInput.actionCount=" + actionTotal);
                for(int i = 0; i < actionLines.Count; i++) items.Add("playerInput.action[" + i + "]=" + actionLines[i]);
                AddEvidence(evidence, "input", "PlayerInput", "active PlayerInput inventory", count.ToString(), "bounded 0-16", "objects", "observed", "Per-player scheme, map and paired device count are bounded.", "reflection");
                AddEvidence(evidence, "input", "PlayerInputActions", "runtime action values and bound controls", actionTotal + " actions; " + actionLines.Count + " listed", "bounded 0-32", "actions", actionLines.Count > 0 ? "observed" : "unavailable", "Action values are read without enabling or modifying actions; compare with transform observations.", "reflection");
            }
            items.Add("inputNote=delta delivered to controls is not proof gameplay consumed it; compare action values and resulting transforms separately.");
        }

        private static void CameraProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits)
        {
            var cameras = Camera.allCameras;
            items.Add("camera.count=" + cameras.Length);
            int shown = Math.Min(cameras.Length, 8);
            for(int i = 0; i < shown; i++)
            {
                var cam = cameras[i];
                if(cam == null) continue;
                Vector3 euler = cam.transform.eulerAngles;
                string line = "name=" + cam.name + ";enabled=" + cam.enabled + ";depth=" + cam.depth.ToString("F2") + ";fov=" + cam.fieldOfView.ToString("F2") +
                    ";position=" + Fmt(cam.transform.position) + ";euler=" + Fmt(euler) + ";forward=" + Fmt(cam.transform.forward);
                items.Add("camera[" + i + "]=" + line);
                AddEvidence(evidence, "camera", cam.name, "camera transform and projection observed", line, "live", "camera", "observed", "Camera values are read-only; no camera or controller names are assumed.", "UnityEngine.Camera");
            }
            if(cameras.Length > shown) limits.Add("Camera listing bounded to 8 entries.");
            Camera main = Camera.main;
            items.Add("camera.main=" + (main != null ? main.name : "none"));
            Type brainType = Type("Cinemachine.CinemachineBrain");
            Type vcamType = Type("Cinemachine.CinemachineCamera");
            if(vcamType == null) vcamType = Type("Cinemachine.CinemachineVirtualCamera");
            items.Add("cinemachine.package=" + ((brainType != null || vcamType != null) ? "available" : "unavailable"));
            if(brainType != null)
            {
                var brains = Resources.FindObjectsOfTypeAll(brainType);
                int shownBrains = 0;
                for(int b = 0; b < brains.Length; b++)
                {
                    var brain = brains[b];
                    if(brain == null) continue;
                    if(shownBrains >= 4) break;
                    string enabled = Convert.ToString(GetMember(brain, "enabled"));
                    string blending = Convert.ToString(GetMember(brain, "IsBlending"));
                    object activeCam = GetMember(brain, "ActiveVirtualCamera");
                    string activeName = activeCam != null ? Convert.ToString(GetMember(activeCam, "name")) : "none";
                    string brainLine = "enabled=" + enabled + ";blending=" + blending + ";activeVirtualCamera=" + activeName;
                    items.Add("cinemachine.brain[" + shownBrains + "]=" + brainLine);
                    AddEvidence(evidence, "camera", "CinemachineBrain", "optional Cinemachine brain observed", brainLine, "read-only snapshot", "brain", "observed", "Cinemachine internals are optional and read by reflection; Camera values remain available without Cinemachine.", brainType.FullName);
                    shownBrains++;
                }
                items.Add("cinemachine.brainCount=" + brains.Length);
                if(brains.Length > shownBrains) limits.Add("Cinemachine brain listing bounded to 4 entries.");
            }
            else limits.Add("Optional Cinemachine package not detected; Cinemachine-specific fields are unavailable.");
            if(vcamType != null)
            {
                var vcams = Resources.FindObjectsOfTypeAll(vcamType);
                int shownCams = 0;
                for(int c = 0; c < vcams.Length; c++)
                {
                    var vcam = vcams[c];
                    if(vcam == null) continue;
                    if(shownCams >= 4) break;
                    string camName = Convert.ToString(GetMember(vcam, "name"));
                    string camEnabled = Convert.ToString(GetMember(vcam, "enabled"));
                    string priority = Convert.ToString(GetMember(vcam, "Priority"));
                    object lens = GetMember(vcam, "Lens");
                    object fovObj = lens != null ? GetMember(lens, "FieldOfView") : GetMember(vcam, "FieldOfView");
                    object nearObj = lens != null ? GetMember(lens, "NearClipPlane") : GetMember(vcam, "NearClipPlane");
                    object farObj = lens != null ? GetMember(lens, "FarClipPlane") : GetMember(vcam, "FarClipPlane");
                    string camLine = "name=" + camName + ";enabled=" + camEnabled + ";priority=" + priority + ";fov=" + Convert.ToString(fovObj, System.Globalization.CultureInfo.InvariantCulture) + ";near=" + Convert.ToString(nearObj, System.Globalization.CultureInfo.InvariantCulture) + ";far=" + Convert.ToString(farObj, System.Globalization.CultureInfo.InvariantCulture);
                    items.Add("cinemachine.camera[" + shownCams + "]=" + camLine);
                    AddEvidence(evidence, "camera", "CinemachineCamera", "optional Cinemachine virtual camera fields observed", camLine, "read-only snapshot", "camera", "observed", "Optional Cinemachine fields are read by reflection; no Cinemachine package is required.", vcamType.FullName);
                    shownCams++;
                }
                items.Add("cinemachine.cameraCount=" + vcams.Length);
                if(vcams.Length > shownCams) limits.Add("Cinemachine camera listing bounded to 4 entries.");
            }
            items.Add("camera.rotationSemantics=yaw is Y, pitch is X, roll is Z unless a project uses a different rig convention.");
            items.Add("camera.safeAlternative=use Camera transform and field of view before relying on optional Cinemachine internals.");
        }

        private static void SettingsProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits, bool detailed)
        {
            items.Add("player.productName=" + PlayerSettings.productName);
            items.Add("player.companyName=" + PlayerSettings.companyName);
            items.Add("player.bundleVersion=" + PlayerSettings.bundleVersion);
            items.Add("application.unityVersion=" + Application.unityVersion);
            items.Add("application.platform=" + Application.platform);
            items.Add("quality.level=" + QualitySettings.GetQualityLevel() + "/" + Math.Max(0, QualitySettings.names.Length - 1));
            items.Add("quality.currentName=" + QualitySettings.names.ElementAtOrDefault(QualitySettings.GetQualityLevel()));
            items.Add("quality.vSyncCount=" + QualitySettings.vSyncCount);
            items.Add("time.timeScale=" + Time.timeScale.ToString("F3"));
            items.Add("time.fixedDeltaTime=" + Time.fixedDeltaTime.ToString("F5"));
            items.Add("time.maximumDeltaTime=" + Time.maximumDeltaTime.ToString("F3"));
            items.Add("physics.gravity=" + Fmt(Physics.gravity));
            items.Add("physics.defaultSolverIterations=" + Physics.defaultSolverIterations);
            items.Add("build.sceneCount=" + EditorBuildSettings.scenes.Length);
            TutorProjectInspection.Probe(items, evidence, limits, detailed);
            AddEvidence(evidence, "settings", "ProjectSettings", "bounded player, quality, time, physics and build settings captured", "values above", "read-only", "", "observed", "Settings are summarized without modifying project or quality assets.", "UnityEditor/UnityEngine");
        }

        private static TutorPerformanceInspection.Report PerformanceProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits)
        {
            var report = TutorPerformanceInspection.Capture();
            foreach(var line in report.items) items.Add(line);
            foreach(var limit in report.limitations ?? new string[0]) if(!limits.Contains(limit)) limits.Add(limit);
            AddEvidence(evidence, "performance", "FrameTiming", "bounded frame timing, memory and GC snapshot captured",
                "frame=" + report.frame + ";fps=" + report.fps.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                ";managedBytes=" + report.managedBytes + ";samples=" + report.sampleCount,
                "read-only bounded snapshot", "mixed", "observed",
                "Performance values are point-in-time observations and do not guarantee frame budgets; optional profiler markers report unavailable where unsupported.",
                "UnityEngine/UnityEngine.Profiling/System.GC");
            if(report.comparison != null)
                AddEvidence(evidence, "performance", "Comparison", "comparison against prior performance snapshot",
                    report.comparison.summary, report.comparison.hasBaseline ? "prior baseline" : "no baseline", "", "observed",
                    "Comparison deltas are only as precise as the two point-in-time samples; no frame budget guarantee.",
                    "TutorPerformanceInspection");
            return report;
        }

        private static TutorEditorInspection.Report EditorProbe(List<string> items, List<EvidenceItem> evidence)
        {
            EnsureHooks();
            Scene scene = SceneManager.GetActiveScene();
            var details = TutorEditorInspection.Capture();
            foreach(var line in TutorEditorInspection.Describe(details)) items.Add(line);
            items.Add("editor.state=" + TutorAutomation.EditorState());
            items.Add("editor.isPlaying=" + EditorApplication.isPlaying);
            items.Add("editor.isPaused=" + EditorApplication.isPaused);
            items.Add("editor.isCompiling=" + EditorApplication.isCompiling + ";" + EditorApplication.isUpdating);
            items.Add("scene.name=" + (scene.IsValid() ? scene.name : "none"));
            items.Add("scene.path=" + (scene.IsValid() ? scene.path : ""));
            items.Add("scene.dirty=" + (scene.IsValid() && scene.isDirty));
            items.Add("scene.hierarchyObjects=" + details.hierarchyCount + (details.hierarchyTruncated ? "+" : ""));
            items.Add("scene.selection=" + (Selection.activeGameObject != null ? Selection.activeGameObject.name : "none"));
            items.Add("scene.selectionCount=" + Selection.objects.Length);
            items.Add("console.log=" + LogCounts["log"]);
            items.Add("console.warning=" + LogCounts["warning"]);
            items.Add("console.error=" + LogCounts["error"]);
            items.Add("console.exception=" + LogCounts["exception"]);
            items.Add("console.lastLevel=" + lastLogLevel);
            if(details.hierarchyTruncated) items.Add("scene.traversal=truncated at " + details.hierarchyLimit + " objects");
            AddEvidence(evidence, "editor", "EditorState", "play/compile/import and scene state observed", TutorAutomation.EditorState() + ";dirty=" + (scene.IsValid() && scene.isDirty), "read-only", "", "observed", "No scene save, reload or object creation is performed by inspection.", "UnityEditor");
            AddEvidence(evidence, "editor", "EditorDiagnostics", "structured editor diagnostics captured", "hierarchy=" + details.hierarchyCount + ";missingScripts=" + details.missingScriptCount + ";brokenRefs=" + details.brokenReferenceCount + ";consoleRing=" + details.console.Length + ";prefabs=" + details.prefabInstanceCount + ";assets=" + details.assets.Length, "bounded tutor-editor-inspection-1", "items", details.hierarchyTruncated ? "partial" : "observed", "Read-only bounded snapshot of Console, compilation state, Game/Scene view, hierarchy, script/reference issues, property samples, undo/dirty state, assets/import settings/dependencies and prefab overrides.", "TutorEditorInspection");
            return details;
        }

        private static void AssetProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits)
        {
            string[] extensions = {".cs", ".unity", ".prefab", ".mat", ".asset", ".inputactions", ".controller"};
            var counts = new int[extensions.Length];
            int scanned = 0, max = 2000;
            bool truncated = false;
            try
            {
                var stack = new Stack<string>();
                stack.Push(Application.dataPath);
                while(stack.Count > 0 && !truncated)
                {
                    string dir = stack.Pop();
                    foreach(var sub in Directory.EnumerateDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);
                        if(name == "Plugins" || name == "TextMesh Pro") { }
                        stack.Push(sub);
                    }
                    foreach(var file in Directory.EnumerateFiles(dir))
                    {
                        scanned++;
                        if(scanned > max) { truncated = true; break; }
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        int idx = Array.IndexOf(extensions, ext);
                        if(idx >= 0) counts[idx]++;
                    }
                }
            }
            catch(Exception e)
            {
                limits.Add("Asset scan incomplete: " + e.GetType().Name);
            }
            items.Add("assets.filesScanned=" + Math.Min(scanned, max) + (truncated ? "+ (truncated at " + max + ")" : ""));
            for(int i = 0; i < extensions.Length; i++) items.Add("assets." + extensions[i].TrimStart('.') + "=" + counts[i] + (truncated ? "+" : ""));
            if(truncated) limits.Add("Asset scan bounded to " + max + " files.");
            AddEvidence(evidence, "assets", "Assets", "bounded asset inventory captured", "filesScanned=" + Math.Min(scanned, max), "bounded " + max, "files", "observed", "Counts are limited and may be incomplete on large projects; no assets are imported or modified.", "System.IO/Application.dataPath");
        }

        private static TutorSubsystemInspection.Report SubsystemProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits, bool detailed)
        {
            EvidenceCount(items, evidence, "Animator", typeof(Animator), 200);
            EvidenceCount(items, evidence, "NavMeshAgent", typeof(UnityEngine.AI.NavMeshAgent), 200);
            EvidenceCount(items, evidence, "CharacterController", typeof(CharacterController), 200);
            EvidenceCount(items, evidence, "Rigidbody", typeof(Rigidbody), 200);
            EvidenceCount(items, evidence, "AudioSource", typeof(AudioSource), 200);
            EvidenceCount(items, evidence, "Terrain", typeof(Terrain), 50);
            EvidenceTypeName(items, evidence, limits, "UIDocument", "UnityEngine.UIElements.UIDocument");
            EvidenceTypeName(items, evidence, limits, "PlayerInput", "UnityEngine.InputSystem.PlayerInput");
            EvidenceTypeName(items, evidence, limits, "CinemachineBrain", "Cinemachine.CinemachineBrain");
            EvidenceTypeName(items, evidence, limits, "SceneFusion", "KS.SceneFusion.Client.Unity.Editor.SceneFusion");
            items.Add("subsystems.note=counts are bounded observations; component presence does not assert project gameplay behavior.");
            var report = TutorSubsystemInspection.Capture();
            foreach(var line in TutorSubsystemInspection.Describe(report)) { if(detailed || line.StartsWith("subsystems.") && line.Count(ch => ch == '.') == 1) items.Add(line); }
            foreach(var adapter in report.adapters)
            {
                AddEvidence(evidence, "subsystems", adapter.name, "bounded read-only subsystem adapter observation",
                    adapter.status + "; objects=" + adapter.objectCount + "; " + adapter.summary, "bounded adapter", "objects", 
                    adapter.status == "unavailable" ? "unavailable" : adapter.status == "partial" ? "partial" : "observed",
                    string.Join(" | ", adapter.details ?? Array.Empty<string>()), "TutorSubsystemInspection:" + adapter.name);
            }
            foreach(var limitation in report.limitations) limits.Add(limitation);
            limits.Add("Subsystem adapters are bounded read-only snapshots; presence does not prove gameplay behavior, and optional packages are reflected when loaded.");
            return report;
        }
        private static void EvidenceCount(List<string> items, List<EvidenceItem> evidence, string label, Type type, int max)
        {
            int count = CountObjects(type, max);
            items.Add("subsystems." + label + "=" + count + (count >= max ? "+" : ""));
            AddEvidence(evidence, "subsystems", label, "scene component inventory count", count + (count >= max ? "+" : ""), "bounded " + max, "components", count >= max ? "partial" : "observed", "Optional or project components are counted without hardcoded project names.", "UnityEngine.Resources");
        }
        private static void EvidenceTypeName(List<string> items, List<EvidenceItem> evidence, List<string> limits, string label, string fullName)
        {
            Type type = Type(fullName);
            if(type == null) { items.Add("subsystems." + label + "=unavailable"); limits.Add("Optional " + label + " not installed."); return; }
            int count = CountObjects(type, 100);
            items.Add("subsystems." + label + "=" + count + (count >= 100 ? "+" : ""));
            AddEvidence(evidence, "subsystems", label, "optional component inventory count", count.ToString(), "optional", "components", "observed", "Optional package detected through type lookup.", "reflection");
        }

        private static void CollaborationProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits)
        {
            string status = TutorAutomation.SceneFusionStatus();
            string mode = TutorCollaboration.Mode;
            string owner = TutorCollaboration.PlayOwner;
            items.Add("collaboration.sceneFusion=" + status);
            items.Add("collaboration.mode=" + mode);
            items.Add("collaboration.connected=" + (TutorCollaboration.Connected ? "true" : "false"));
            items.Add("collaboration.playOwner=" + owner);
            items.Add("collaboration.autoPlayPolicy=" + (TutorCollaboration.Connected ? "blocked while collaboration connected" : "allowed when other readiness checks pass"));
            items.Add("collaboration.blockedActions=" + string.Join(",", TutorCollaboration.BlockedActions));
            items.Add("collaboration.safeOperations=" + string.Join(",", TutorCollaboration.SafeOperations));
            items.Add("collaboration.policy=" + TutorCollaboration.Guideline);
            items.Add("collaboration.capabilities=" + string.Join(",", TutorCollaboration.CapabilityNames));
            items.Add("collaboration.temporarySceneObjects=none created by Tutor inspection");
            items.Add("collaboration.safeAlternative=read-only inspection or learner-managed Play Mode while collaboration is connected");
            if(TutorCollaboration.Connected) limits.Add("Scene Fusion collaboration is connected; autonomous Play entry/exit, verification and virtual input are blocked to avoid shared-session side effects.");
            if(status != "not-installed") limits.Add("Scene Fusion compatibility has not been live-verified in this session; use the external collaboration acceptance checklist.");
            AddEvidence(evidence, "collaboration", "SceneFusion", "collaboration policy and status observed", "mode=" + mode + ";status=" + status + ";playOwner=" + owner, "installed/not-installed", "", TutorCollaboration.Connected ? "blocked" : "observed", TutorCollaboration.Guideline, "TutorCollaboration");
            AddEvidence(evidence, "collaboration", "SafeOperationPolicy", "safe and blocked operations reported", "blocked=" + string.Join(",", TutorCollaboration.BlockedActions) + ";safeCount=" + TutorCollaboration.SafeOperations.Length, "bounded policy", "operations", "observed", "Policy is read-only and never disconnects or modifies collaboration safeguards.", "TutorCollaboration");
        }

        private static void ExtensionProbe(List<string> items, List<EvidenceItem> evidence, List<string> limits)
        {
            foreach(var pair in Adapters.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string[] lines = pair.Value() ?? new string[0];
                    int count = 0;
                    foreach(var raw in lines)
                    {
                        if(count >= 50) { limits.Add("Adapter " + pair.Key + " output bounded to 50 lines."); break; }
                        if(raw == null) continue;
                        string line = raw.Length > 500 ? raw.Substring(0, 500) : raw;
                        items.Add("adapter." + pair.Key + "." + count + "=" + Redact(line));
                        count++;
                    }
                    AddEvidence(evidence, "extension", pair.Key, "registered inspection adapter sampled", count + " lines", "bounded <=50", "lines", "observed", "Project-specific adapters are optional and isolated from built-in portable probes.", "adapter:" + pair.Key);
                }
                catch(Exception e)
                {
                    limits.Add("Adapter " + pair.Key + " failed: " + e.GetType().Name);
                    AddEvidence(evidence, "extension", pair.Key, "adapter failed safely", e.GetType().Name, "lines", "", "error", "Failure is isolated; other adapters and built-in probes still run.", "adapter:" + pair.Key);
                }
            }
        }

        private static string Redact(string text)
        {
            if(string.IsNullOrEmpty(text)) return "";
            string lower = text.ToLowerInvariant();
            string[] sensitive = {
                "pass" + "word", "bear" + "er ", "api" + "_key", "api" + "key",
                "secret", "private " + "key", "trustkey", "trust_" + "key"
            };
            foreach(var word in sensitive)
                if(lower.Contains(word)) return "[redacted]";
            return text;
        }
        private static string ControlValue(object device, string name)
        {
            object control = GetMember(device, name);
            if(control == null) return "missing";
            try
            {
                var read = control.GetType().GetMethod("ReadValue", BindingFlags.Instance | BindingFlags.Public, null, System.Type.EmptyTypes, null);
                if(read != null && !read.IsGenericMethodDefinition)
                {
                    object value = read.Invoke(control, null);
                    return value == null ? "null" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            catch { }
            return "unreadable";
        }
        private static string ButtonPressed(object device, string name)
        {
            object button = GetMember(device, name);
            object pressed = button != null ? GetMember(button, "isPressed") : null;
            return pressed is bool b ? b.ToString().ToLowerInvariant() : "unknown";
        }
        private static Type Type(string fullName)
        {
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if(type != null) return type;
            }
            return null;
        }
        private static object ReadStatic(Type type, string name)
        {
            try
            {
                var p = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if(p != null && p.CanRead) return p.GetValue(null, null);
                var f = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return f != null ? f.GetValue(null) : null;
            }
            catch { return null; }
        }
        private static object GetMember(object target, string name)
        {
            if(target == null) return null;
            try
            {
                Type type = target.GetType();
                while(type != null)
                {
                    var p = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if(p != null && p.CanRead) return p.GetValue(target, null);
                    var f = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if(f != null) return f.GetValue(target);
                    type = type.BaseType;
                }
            }
            catch { }
            return null;
        }
        private static int CountObjects(Type type, int max)
        {
            try
            {
                var objects = Resources.FindObjectsOfTypeAll(type);
                int count = 0;
                foreach(var obj in objects)
                {
                    if(obj == null || (obj.hideFlags & (HideFlags.HideAndDontSave | HideFlags.NotEditable)) != 0) continue;
                    if(obj is UnityEditor.Editor) continue;
                    count++;
                    if(count >= max) return max;
                }
                return count;
            }
            catch { return 0; }
        }
        private static string Fmt(Vector3 v) => v.x.ToString("F3") + "," + v.y.ToString("F3") + "," + v.z.ToString("F3");
        private static void AddEvidence(List<EvidenceItem> evidence, string category, string subject, string observation, string actual, string expected, string unit, string status, string detail, string source)
        {
            if(evidence.Count >= MaxEvidence) return;
            evidence.Add(new EvidenceItem {
                category = category, subject = subject, observation = observation, actual = actual,
                expected = expected, unit = unit, status = status, detail = detail, source = source,
                timestampUtc = DateTime.UtcNow.ToString("o")
            });
        }
        private static void EnsureHooks()
        {
            if(hooked) return;
            hooked = true;
            Application.logMessageReceived += (condition, stackTrace, type) => {
                string key = type == LogType.Error ? "error" : type == LogType.Exception ? "exception" : type == LogType.Warning ? "warning" : "log";
                LogCounts[key] = LogCounts[key] + 1;
                lastLogLevel = key;
                lastLogUtc = DateTime.UtcNow.ToString("o");
            };
        }
    }
}
