using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace TutorStudy
{
    // U31-U40 bounded read-only subsystem adapters. Optional packages are read
    // through reflection; no adapter creates, enables or modifies scene state.
    public static class TutorSubsystemInspection
    {
        public const string Schema = "tutor-subsystems-1";
        public const int MaxAdapters = 16, MaxDetails = 10, MaxObjects = 8, MaxReportItems = 120;

        [Serializable] public class AdapterReport
        {
            public string name, status, version, summary;
            public int objectCount;
            public string[] details;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc;
            public bool readOnly, bounded;
            public int maxAdapters, maxDetails, maxObjects;
            public string[] bounds, limitations;
            public AdapterReport[] adapters;
        }

        public static Report Capture()
        {
            var report = new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                readOnly = true, bounded = true, maxAdapters = MaxAdapters, maxDetails = MaxDetails, maxObjects = MaxObjects,
                bounds = new[] {"adapters<=" + MaxAdapters, "details<=" + MaxDetails, "objects<=" + MaxObjects, "items<=" + MaxReportItems}
            };
            var list = new List<AdapterReport>();
            var limits = new List<string>();
            Add(list, limits, "InputSystem", InputSystemAdapter);
            Add(list, limits, "Cinemachine", CinemachineAdapter);
            Add(list, limits, "Animator", AnimatorAdapter);
            Add(list, limits, "NavMesh", NavMeshAdapter);
            Add(list, limits, "PhysicsCharacter", PhysicsAdapter);
            Add(list, limits, "UI", UiAdapter);
            Add(list, limits, "Audio", AudioAdapter);
            Add(list, limits, "Terrain", TerrainAdapter);
            Add(list, limits, "SceneFusion", SceneFusionAdapter);
            Add(list, limits, "Extensions", ExtensionAdapter);
            report.adapters = list.Take(MaxAdapters).ToArray();
            report.limitations = limits.Take(24).ToArray();
            return report;
        }

        public static string[] Describe(Report report)
        {
            var lines = new List<string>();
            if(report == null) return Array.Empty<string>();
            foreach(var adapter in report.adapters ?? Array.Empty<AdapterReport>())
            {
                if(lines.Count >= MaxReportItems) break;
                lines.Add("subsystems." + adapter.name + "=" + adapter.status + ";objects=" + adapter.objectCount +
                    (string.IsNullOrEmpty(adapter.version) ? "" : ";version=" + adapter.version) +
                    (string.IsNullOrEmpty(adapter.summary) ? "" : ";" + adapter.summary));
                foreach(var detail in adapter.details ?? Array.Empty<string>())
                    if(lines.Count < MaxReportItems) lines.Add("subsystems." + adapter.name + "." + detail);
            }
            return lines.ToArray();
        }

        private static void Add(List<AdapterReport> list, List<string> limits, string name, Func<AdapterReport> capture)
        {
            if(list.Count >= MaxAdapters) return;
            if(list.Any(a => string.Equals(a.name, name, StringComparison.OrdinalIgnoreCase))) return;
            try { list.Add(capture()); }
            catch(Exception e)
            {
                list.Add(new AdapterReport {name = name, status = "error", summary = "Adapter failed safely: " + e.GetType().Name,
                    details = new[] {"error=" + e.Message}});
                limits.Add(name + " adapter failed safely: " + e.GetType().Name);
            }
        }

        private static AdapterReport R(string name, string status, int count, string summary, params string[] details) =>
            new AdapterReport {name = name, status = status, objectCount = count, summary = summary,
                details = details.Where(d => !string.IsNullOrEmpty(d)).Take(MaxDetails).ToArray()};

        private static Type T(string fullName)
        {
            try { return Type.GetType(fullName + ", Unity.InputSystem") ?? Type.GetType(fullName) ?? AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null); }
            catch { return null; }
        }
        private static Type AnyType(string fullName) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);
        private static object Static(Type t, string name)
        {
            if(t == null) return null;
            try
            {
                var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                if(p != null) return p.GetValue(null);
                var f = t.GetField(name, BindingFlags.Public | BindingFlags.Static);
                return f != null ? f.GetValue(null) : null;
            }
            catch { return null; }
        }
        private static object Member(object target, string name)
        {
            if(target == null) return null;
            try
            {
                var t = target.GetType();
                var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if(p != null) return p.GetValue(target);
                var f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                return f != null ? f.GetValue(target) : null;
            }
            catch { return null; }
        }
        private static string S(object value) => value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        private static string F(float value) => value.ToString("F2", CultureInfo.InvariantCulture);
        private static int CountResources(Type t, int max)
        {
            if(t == null) return 0;
            try { return Mathf.Min(max, Resources.FindObjectsOfTypeAll(t).Length); } catch { return 0; }
        }
        private static T[] Scene<T>(int max) where T : UnityEngine.Object
        {
            try { return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Take(max).ToArray(); }
            catch { return Array.Empty<T>(); }
        }
        private static int SceneCount(Type t, int max)
        {
            if(t == null) return 0;
            try
            {
                var found = UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Include, FindObjectsSortMode.None);
                return Mathf.Min(max, found == null ? 0 : found.Length);
            }
            catch { return 0; }
        }

        private static AdapterReport InputSystemAdapter()
        {
            Type input = AnyType("UnityEngine.InputSystem.InputSystem");
            Type keyboard = AnyType("UnityEngine.InputSystem.Keyboard");
            Type mouse = AnyType("UnityEngine.InputSystem.Mouse");
            Type playerInput = AnyType("UnityEngine.InputSystem.PlayerInput");
            if(input == null) return R("InputSystem", "unavailable", 0, "optional package absent");
            object devices = Static(input, "devices");
            int deviceCount = 0;
            if(devices is IEnumerable e) foreach(var _ in e) { if(deviceCount >= 32) break; deviceCount++; }
            object settings = Static(input, "settings");
            string updateMode = S(settings != null ? Member(settings, "updateMode") : null);
            int players = CountResources(playerInput, 32);
            return R("InputSystem", "observed", deviceCount,
                "devices=" + deviceCount + ";players=" + players + ";updateMode=" + updateMode,
                "keyboard.current=" + (Static(keyboard, "current") != null),
                "mouse.current=" + (Static(mouse, "current") != null),
                "playerInput.count=" + players,
                "updateMode=" + updateMode,
                "note=read-only device inventory; actuation requires Play mode and input routing.");
        }

        private static AdapterReport CinemachineAdapter()
        {
            Type brain = AnyType("Cinemachine.CinemachineBrain");
            Type cam = AnyType("Cinemachine.CinemachineCamera") ?? AnyType("Cinemachine.CinemachineVirtualCamera");
            if(brain == null && cam == null) return R("Cinemachine", "unavailable", 0, "optional package absent");
            int brains = CountResources(brain, 32), cams = CountResources(cam, 32);
            return R("Cinemachine", "observed", brains + cams,
                "brains=" + brains + ";cameras=" + cams,
                "brain.count=" + brains, "camera.count=" + cams,
                "version=" + (brain != null ? brain.Assembly.GetName().Version.ToString() : "unknown"),
                "note=optional rig fields also reported by inspect.camera.");
        }

        private static AdapterReport AnimatorAdapter()
        {
            var animators = Scene<Animator>(MaxObjects);
            var lines = new List<string>();
            foreach(var a in animators)
            {
                if(a == null) continue;
                string controller = a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name : "none";
                string avatar = a.avatar != null ? a.avatar.name : "none";
                lines.Add("object=" + a.name + ";enabled=" + a.enabled + ";speed=" + F(a.speed) + ";controller=" + controller +
                    ";avatar=" + avatar + ";layers=" + a.layerCount + ";applyRootMotion=" + a.applyRootMotion);
            }
            lines.Add("loadedControllerAssets=" + CountResources(typeof(RuntimeAnimatorController), 64));
            return R("Animator", animators.Length > 0 ? "observed" : "available", animators.Length,
                "sceneAnimators=" + animators.Length + ";sampled=" + animators.Length, lines.ToArray());
        }

        private static AdapterReport NavMeshAdapter()
        {
            var agents = Scene<NavMeshAgent>(MaxObjects);
            var lines = new List<string>();
            foreach(var a in agents)
            {
                if(a == null) continue;
                bool onMesh = a.isOnNavMesh;
                lines.Add("agent=" + a.name + ";enabled=" + a.enabled + ";onNavMesh=" + onMesh +
                    (onMesh ? ";hasPath=" + a.hasPath + ";stopped=" + a.isStopped : ";pathState=unplaced") +
                    ";speed=" + F(a.speed) + ";areaMask=" + a.areaMask);
            }
            Type surface = AnyType("Unity.AI.Navigation.NavMeshSurface");
            int surfaces = CountResources(surface, 32);
            int areas = 0;
            try { areas = NavMesh.GetSettingsCount(); } catch { }
            lines.Add("navMeshSurfaces=" + surfaces);
            lines.Add("areaSettings=" + areas);
            return R("NavMesh", "observed", agents.Length, "sceneAgents=" + agents.Length + ";surfaces=" + surfaces + ";areas=" + areas, lines.ToArray());
        }

        private static AdapterReport PhysicsAdapter()
        {
            var bodies = Scene<Rigidbody>(MaxObjects);
            var chars = Scene<CharacterController>(MaxObjects);
            int rigid2d = SceneCount(typeof(Rigidbody2D), 4096), colliders = SceneCount(typeof(Collider), 4096), colliders2d = SceneCount(typeof(Collider2D), 4096);
            var lines = new List<string>();
            foreach(var b in bodies) lines.Add("rigidbody=" + b.name + ";mass=" + F(b.mass) + ";drag=" + F(b.linearDamping) + ";gravity=" + b.useGravity + ";kinematic=" + b.isKinematic + ";constraints=" + b.constraints);
            foreach(var c in chars) lines.Add("character=" + c.name + ";height=" + F(c.height) + ";radius=" + F(c.radius) + ";slope=" + F(c.slopeLimit) + ";step=" + F(c.stepOffset) + ";grounded=" + c.isGrounded);
            lines.Add("rigidbody2d.count=" + rigid2d);
            lines.Add("collider.count=" + colliders + ";collider2d.count=" + colliders2d);
            lines.Add("gravity=" + Physics.gravity + ";defaultContactOffset=" + F(Physics.defaultContactOffset));
            return R("PhysicsCharacter", "observed", bodies.Length + chars.Length + rigid2d + colliders + colliders2d,
                "rigidbodies=" + bodies.Length + ";characters=" + chars.Length + ";colliders=" + colliders + ";2d=" + (rigid2d + colliders2d), lines.ToArray());
        }

        private static AdapterReport UiAdapter()
        {
            var canvases = Scene<Canvas>(MaxObjects);
            var lines = new List<string>();
            foreach(var c in canvases)
                if(c != null) lines.Add("canvas=" + c.name + ";renderMode=" + c.renderMode + ";enabled=" + c.enabled + ";root=" + (c.rootCanvas == c) + ";sortingOrder=" + c.sortingOrder);
            int eventSystems = SceneCount(AnyType("UnityEngine.EventSystems.EventSystem"), 64);
            int selectables = SceneCount(AnyType("UnityEngine.UI.Selectable"), 4096);
            int focusable = SceneCount(AnyType("UnityEngine.UI.GraphicRaycaster"), 4096);
            Type panel = AnyType("UnityEngine.UIElements.PanelSettings");
            Type doc = AnyType("UnityEngine.UIElements.UIDocument");
            int panels = CountResources(panel, 32), docs = CountResources(doc, 64);
            lines.Add("eventSystem.count=" + eventSystems + ";selectable.count=" + selectables + ";raycaster.count=" + focusable);
            lines.Add("uiToolkit.panelSettings=" + panels + ";uiDocument=" + docs);
            lines.Add("screen=" + Screen.width + "x" + Screen.height + ";dpi=" + F(Screen.dpi) + ";orientation=" + Screen.orientation);
            return R("UI", "observed", canvases.Length + eventSystems + docs,
                "canvases=" + canvases.Length + ";eventSystems=" + eventSystems + ";uiDocuments=" + docs, lines.ToArray());
        }

        private static AdapterReport AudioAdapter()
        {
            var listeners = Scene<AudioListener>(MaxObjects);
            var sources = Scene<AudioSource>(MaxObjects);
            var lines = new List<string>();
            foreach(var l in listeners) if(l != null) lines.Add("listener=" + l.name + ";enabled=" + l.enabled + ";volume=" + F(AudioListener.volume) + ";pause=" + AudioListener.pause);
            foreach(var s in sources) if(s != null)
                lines.Add("source=" + s.name + ";clip=" + (s.clip != null ? s.clip.name : "none") + ";playing=" + s.isPlaying + ";volume=" + F(s.volume) +
                    ";pitch=" + F(s.pitch) + ";loop=" + s.loop + ";mute=" + s.mute + ";priority=" + s.priority + ";spatialBlend=" + F(s.spatialBlend));
            lines.Add("output.sampleRate=" + AudioSettings.outputSampleRate + ";speakerMode=" + AudioSettings.speakerMode + ";dspTime=" + AudioSettings.dspTime.ToString("F3", CultureInfo.InvariantCulture));
            lines.Add("listener.count=" + listeners.Length + ";source.count=" + sources.Length);
            return R("Audio", "observed", listeners.Length + sources.Length, "listeners=" + listeners.Length + ";sources=" + sources.Length, lines.ToArray());
        }

        private static AdapterReport TerrainAdapter()
        {
            var terrains = Terrain.activeTerrains ?? Array.Empty<Terrain>();
            var lines = new List<string>();
            foreach(var t in terrains.Take(4))
            {
                if(t == null) continue;
                var data = t.terrainData;
                lines.Add("terrain=" + t.name + ";size=" + (data != null ? data.size.ToString() : "none") +
                    ";heightmap=" + (data != null ? data.heightmapResolution : 0) + ";alphamap=" + (data != null ? data.alphamapResolution : 0) +
                    ";baseMap=" + (data != null ? data.baseMapResolution : 0) + ";layers=" + (data != null ? data.terrainLayers?.Length ?? 0 : 0));
            }
            int colliders = SceneCount(typeof(TerrainCollider), 64);
            lines.Add("activeTerrains=" + terrains.Length + ";terrainColliders=" + colliders);
            return R("Terrain", terrains.Length > 0 ? "observed" : "available", terrains.Length,
                "activeTerrains=" + terrains.Length + ";colliders=" + colliders, lines.ToArray());
        }

        private static AdapterReport SceneFusionAdapter()
        {
            Type sf = AnyType("KS.SceneFusion.Client.Unity.Editor.SceneFusion");
            string status = TutorAutomation.SceneFusionStatus();
            string connected = TutorCollaboration.Connected.ToString().ToLowerInvariant();
            string mode = TutorCollaboration.Mode;
            string owner = TutorCollaboration.PlayOwner;
            var lines = new List<string> {
                "sceneFusion.status=" + status, "collaboration.connected=" + connected, "collaboration.mode=" + mode,
                "play.owner=" + owner, "safeOperations=" + string.Join(",", TutorCollaboration.CapabilityNames),
                "blocked=" + string.Join(",", TutorCollaboration.BlockedActions)
            };
            return R("SceneFusion", connected == "true" ? "observed" : "available", 0,
                "status=" + status + ";connected=" + connected + ";mode=" + mode, lines.ToArray());
        }

        private static AdapterReport ExtensionAdapter()
        {
            var names = TutorInspection.AdapterNames();
            return R("Extensions", "observed", names.Length,
                "registered=" + names.Length + ";max=" + TutorInspection.MaxAdapters,
                "adapters=" + (names.Length == 0 ? "none" : string.Join(",", names.Take(16))),
                "contract=Func<string[]> bounded key=value lines; register via TutorInspection.RegisterAdapter; optional failures isolated.");
        }
    }
}
