using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Comprehensive read-only Unity-wide adapters for X08/v1.19.0. Queries are
    // bounded, filterable, paginated and never require optional packages at compile time.
    public static class TutorAdapterHub
    {
        public const string Schema = "tutor-adapters-1";
        public const int MaxAdapters = 20, MaxFacts = 48, MaxSamples = 24, MaxItems = 240;
        public const int DefaultLimit = 12, MaxLimit = 24, MaxSceneCount = 4096;

        [Serializable] public class Fact
        {
            public string key, value, unit;
        }
        [Serializable] public class AdapterInfo
        {
            public string id, title, domain, status, summary;
            public bool available, truncated;
            public int itemCount, factCount, sampleCount;
            public Fact[] facts;
            public string[] samples, limitations;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, adapter, category, detail;
            public bool readOnly = true, bounded = true, hasMore;
            public int offset, limit, totalAdapters, returnedAdapters, totalObjects;
            public string[] items, limitations;
            public AdapterInfo[] adapters;
        }

        private static int countTruncationEvents;
        public static Report Query(string adapter = "", string category = "", int offset = 0, int limit = 0, string detail = "summary")
        {
            countTruncationEvents = 0;
            string d = string.IsNullOrWhiteSpace(detail) ? "summary" : detail.Trim().ToLowerInvariant();
            if(d != "summary" && d != "full") throw new ArgumentException("detail must be summary or full.");
            if(offset < 0) throw new ArgumentException("offset must be >= 0.");
            if(limit < 0 || limit > MaxLimit) throw new ArgumentException("limit must be 0.." + MaxLimit + " (0 uses default).");
            int effectiveLimit = limit == 0 ? DefaultLimit : limit;
            string a = (adapter ?? "").Trim();
            string c = (category ?? "").Trim();
            var all = BuildAll();
            var matched = all.Where(x => Matches(x, a, c)).ToArray();
            var page = matched.Skip(offset).Take(effectiveLimit).Select(x => Shape(x, d)).ToArray();
            var limitations = new List<string>();
            if(matched.Length > offset + page.Length) limitations.Add("More adapters are available; increase offset or narrow adapter/category.");
            if(all.Count >= MaxAdapters) limitations.Add("Adapter inventory reached the configured bound of " + MaxAdapters + ".");
            foreach(var item in page)
                foreach(var lim in item.limitations ?? Array.Empty<string>())
                    if(limitations.Count < 24 && !limitations.Contains(lim)) limitations.Add(lim);
            var report = new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                adapter = a, category = c, detail = d, offset = offset, limit = effectiveLimit,
                totalAdapters = matched.Length, returnedAdapters = page.Length, hasMore = offset + page.Length < matched.Length,
                totalObjects = page.Sum(x => x.itemCount), adapters = page, limitations = limitations.ToArray()
            };
            report.items = BuildItems(report).Take(MaxItems).ToArray();
            return report;
        }

        public static string[] Describe(Report r)
        {
            if(r == null) return Array.Empty<string>();
            var lines = new List<string> {
                "adapters.schema=" + r.schema,
                "adapters.version=" + r.version,
                "adapters.readOnly=" + (r.readOnly ? "true" : "false") + ";bounded=" + (r.bounded ? "true" : "false"),
                "adapters.detail=" + r.detail + ";offset=" + r.offset + ";limit=" + r.limit +
                    ";total=" + r.totalAdapters + ";returned=" + r.returnedAdapters + ";hasMore=" + (r.hasMore ? "true" : "false"),
                "adapters.totalObjects=" + r.totalObjects
            };
            foreach(var adapter in r.adapters ?? Array.Empty<AdapterInfo>())
            {
                lines.Add("adapters." + adapter.id + "=domain=" + adapter.domain + ";status=" + adapter.status +
                    ";available=" + (adapter.available ? "true" : "false") + ";truncated=" + (adapter.truncated ? "true" : "false") + ";objects=" + adapter.itemCount +
                    ";facts=" + (adapter.facts == null ? 0 : adapter.facts.Length) + ";samples=" + (adapter.samples == null ? 0 : adapter.samples.Length));
                foreach(var fact in adapter.facts ?? Array.Empty<Fact>())
                    lines.Add("adapters." + adapter.id + "." + fact.key + "=" + fact.value + (string.IsNullOrEmpty(fact.unit) ? "" : " " + fact.unit));
                for(int i = 0; i < (adapter.samples == null ? 0 : adapter.samples.Length); i++)
                    lines.Add("adapters." + adapter.id + ".sample[" + i + "]=" + adapter.samples[i]);
            }
            foreach(var lim in r.limitations ?? Array.Empty<string>()) lines.Add("adapters.limitation=" + lim);
            return lines.ToArray();
        }

        private static bool Matches(AdapterInfo adapter, string filter, string category)
        {
            if(!string.IsNullOrEmpty(category) &&
               !adapter.domain.Equals(category, StringComparison.OrdinalIgnoreCase) &&
               adapter.id.IndexOf(category, StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            if(string.IsNullOrEmpty(filter)) return true;
            return adapter.id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                adapter.title.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                adapter.domain.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static AdapterInfo Shape(AdapterInfo source, string detail)
        {
            int maxFacts = detail == "full" ? MaxFacts : 12;
            int maxSamples = detail == "full" ? MaxSamples : 6;
            var copy = new AdapterInfo {
                id = source.id, title = source.title, domain = source.domain, status = source.status,
                summary = source.summary, available = source.available, truncated = source.truncated, itemCount = source.itemCount,
                factCount = source.facts == null ? 0 : source.facts.Length, sampleCount = source.samples == null ? 0 : source.samples.Length,
                facts = (source.facts ?? Array.Empty<Fact>()).Take(maxFacts).ToArray(),
                samples = (source.samples ?? Array.Empty<string>()).Take(maxSamples).ToArray(),
                limitations = source.limitations ?? Array.Empty<string>()
            };
            return copy;
        }

        private static string[] BuildItems(Report r)
        {
            var lines = new List<string>();
            void Add(string line) { if(lines.Count < MaxItems) lines.Add(line); }
            Add("adapters.schema=" + r.schema);
            Add("adapters.detail=" + r.detail + ";offset=" + r.offset + ";limit=" + r.limit + ";total=" + r.totalAdapters + ";returned=" + r.returnedAdapters + ";hasMore=" + (r.hasMore ? "true" : "false"));
            Add("adapters.totalObjects=" + r.totalObjects);
            foreach(var a in r.adapters)
            {
                Add("adapters." + a.id + "=domain=" + a.domain + ";status=" + a.status + ";available=" + (a.available ? "true" : "false") + ";truncated=" + (a.truncated ? "true" : "false") + ";objects=" + a.itemCount + ";facts=" + a.facts.Length + ";samples=" + a.samples.Length);
                foreach(var f in a.facts) Add("adapters." + a.id + "." + f.key + "=" + f.value + (string.IsNullOrEmpty(f.unit) ? "" : " " + f.unit));
                for(int i = 0; i < a.samples.Length; i++) Add("adapters." + a.id + ".sample[" + i + "]=" + a.samples[i]);
            }
            for(int i = 0; i < r.limitations.Length; i++) Add("adapters.limitation[" + i + "]=" + r.limitations[i]);
            return lines.ToArray();
        }

        private static List<AdapterInfo> BuildAll()
        {
            var list = new List<AdapterInfo>();
            Add(list, Physics);
            Add(list, Rendering);
            Add(list, Animation);
            Add(list, Input);
            Add(list, Cameras);
            Add(list, Ui);
            Add(list, Navigation);
            Add(list, Audio);
            Add(list, Terrain);
            Add(list, Prefabs);
            Add(list, Assets);
            Add(list, ScenesBuild);
            Add(list, Effects);
            Add(list, Networking);
            Add(list, Collaboration);
            return list;
        }

        private static void Add(List<AdapterInfo> list, Func<AdapterInfo> build)
        {
            if(list.Count >= MaxAdapters) return;
            try
            {
                int truncBefore = countTruncationEvents;
                var a = build();
                if(a != null)
                {
                    if(countTruncationEvents > truncBefore)
                    {
                        a.truncated = true;
                        var limits = (a.limitations ?? Array.Empty<string>()).ToList();
                        limits.Add("One or more object/resource counts reached the per-type cap; counts are bounded lower bounds, not exact totals.");
                        a.limitations = limits.Distinct().Take(8).ToArray();
                    }
                    list.Add(a);
                }
            }
            catch(Exception e)
            {
                list.Add(new AdapterInfo {
                    id = "adapter-error-" + list.Count, title = "Adapter failure", domain = "unknown", status = "error",
                    available = false, summary = "Adapter failed safely: " + e.GetType().Name,
                    facts = new[] {F("error", e.GetType().Name, "")}, samples = Array.Empty<string>(),
                    limitations = new[] {"One adapter failed without affecting the remaining read-only inventory."}
                });
            }
        }

        private static AdapterInfo Adapter(string id, string title, string domain, bool available, int count, string summary,
            List<Fact> facts, List<string> samples, List<string> limits = null) =>
            new AdapterInfo {
                id = id, title = title, domain = domain, status = !available ? "unavailable" : "observed",
                available = available, itemCount = count, summary = summary,
                facts = facts.Take(MaxFacts).ToArray(), samples = samples.Take(MaxSamples).ToArray(),
                limitations = (limits ?? new List<string>()).Take(8).ToArray()
            };
        private static Fact F(string key, object value, string unit = "") =>
            new Fact {key = key, value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "", unit = unit ?? ""};
        private static string Fmt(float v) => v.ToString("F3", CultureInfo.InvariantCulture);
        private static string Vec(Vector3 v) => "(" + Fmt(v.x) + "," + Fmt(v.y) + "," + Fmt(v.z) + ")";

        private static Type AnyType(string fullName)
        {
            try { return AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null); }
            catch { return null; }
        }
        private static T[] Objects<T>(int max) where T : UnityEngine.Object
        {
            try { return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Take(max).ToArray(); }
            catch { return Array.Empty<T>(); }
        }
        private static int CountType(Type t, int max = MaxSceneCount)
        {
            if(t == null) return 0;
            try
            {
                var found = UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Include, FindObjectsSortMode.None);
                int total = found == null ? 0 : found.Length;
                if(total > max) countTruncationEvents++;
                return Mathf.Min(max, total);
            }
            catch { return 0; }
        }
        private static int ResourceCount(Type t, int max = 128)
        {
            if(t == null) return 0;
            try { int total = Resources.FindObjectsOfTypeAll(t).Length; if(total > max) countTruncationEvents++; return Mathf.Min(max, total); } catch { return 0; }
        }

        private static AdapterInfo Physics()
        {
            var rb = Objects<Rigidbody>(8);
            var cc = Objects<CharacterController>(8);
            int rigid2d = CountType(typeof(Rigidbody2D)), colliders = CountType(typeof(Collider)), colliders2d = CountType(typeof(Collider2D));
            int articulations = CountType(AnyType("UnityEngine.ArticulationBody"));
            var facts = new List<Fact> {
                F("rigidbodies", CountType(typeof(Rigidbody))), F("rigidbodies2d", rigid2d),
                F("colliders", colliders), F("colliders2d", colliders2d), F("characterControllers", CountType(typeof(CharacterController))),
                F("articulationBodies", articulations), F("gravity", Vec(UnityEngine.Physics.gravity), "m/s2"),
                F("solverIterations", UnityEngine.Physics.defaultSolverIterations), F("contactOffset", UnityEngine.Physics.defaultContactOffset, "m"),
                F("bounceThreshold", UnityEngine.Physics.bounceThreshold, "m/s"), F("sleepThreshold", UnityEngine.Physics.sleepThreshold)
            };
            var samples = new List<string>();
            foreach(var b in rb.Where(x => x != null)) samples.Add("rigidbody=" + b.name + ";mass=" + Fmt(b.mass) + ";drag=" + Fmt(b.linearDamping) + ";gravity=" + b.useGravity + ";kinematic=" + b.isKinematic);
            foreach(var c in cc.Where(x => x != null)) samples.Add("character=" + c.name + ";height=" + Fmt(c.height) + ";radius=" + Fmt(c.radius) + ";grounded=" + c.isGrounded);
            return Adapter("physics-movement", "Physics and movement components", "physics",
                true, CountType(typeof(Rigidbody)) + rigid2d + colliders + colliders2d + CountType(typeof(CharacterController)) + articulations,
                "Rigidbody, 2D physics, colliders, CharacterController and ArticulationBody inventory plus configuration.",
                facts, samples);
        }

        private static AdapterInfo Rendering()
        {
            string current = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "built-in-or-none";
            string def = GraphicsSettings.defaultRenderPipeline != null ? GraphicsSettings.defaultRenderPipeline.name : "none";
            string quality = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline.name : "none";
            int cameras = CountType(typeof(Camera)), lights = CountType(typeof(Light)), renderers = CountType(typeof(Renderer));
            int particles = CountType(typeof(ParticleSystem)), lights2d = CountType(AnyType("UnityEngine.Rendering.Universal.Light2D"));
            var facts = new List<Fact> {
                F("pipeline.current", current), F("pipeline.default", def), F("pipeline.quality", quality),
                F("pipeline.type", GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.GetType().Name : "built-in-or-none"),
                F("urp.typesAvailable", AnyType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset") != null),
                F("hdrp.typesAvailable", AnyType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset") != null),
                F("quality.level", QualitySettings.GetQualityLevel()), F("quality.name", QualitySettings.names.ElementAtOrDefault(QualitySettings.GetQualityLevel()) ?? ""),
                F("quality.vSync", QualitySettings.vSyncCount), F("graphics.device", SystemInfo.graphicsDeviceType.ToString()),
                F("graphics.deviceName", SystemInfo.graphicsDeviceName), F("cameras", cameras), F("lights", lights),
                F("lights2d", lights2d), F("renderers", renderers), F("particleSystems", particles)
            };
            var samples = Objects<Camera>(8).Where(c => c != null).Select(c => "camera=" + c.name + ";fov=" + Fmt(c.fieldOfView) + ";depth=" + Fmt(c.depth) + ";enabled=" + c.enabled).ToList();
            samples.AddRange(Objects<Light>(6).Where(l => l != null).Select(l => "light=" + l.name + ";type=" + l.type + ";intensity=" + Fmt(l.intensity) + ";enabled=" + l.enabled));
            return Adapter("rendering", "Rendering, quality and render pipelines", "rendering", true,
                cameras + lights + renderers + particles + lights2d,
                "Bounded rendering configuration, pipeline detection and scene renderer inventory.", facts, samples);
        }

        private static AdapterInfo Animation()
        {
            int animators = CountType(typeof(Animator)), legacy = CountType(typeof(Animation));
            Type director = AnyType("UnityEngine.Playables.PlayableDirector");
            int playableDirectors = CountType(director);
            var facts = new List<Fact> {
                F("animators", animators), F("legacyAnimations", legacy), F("playableDirectors", playableDirectors),
                F("timeline.typesAvailable", director != null),
                F("controllerAssetsLoaded", ResourceCount(typeof(RuntimeAnimatorController), 128))
            };
            var samples = Objects<Animator>(8).Where(a => a != null).Select(a =>
                "animator=" + a.name + ";enabled=" + a.enabled + ";speed=" + Fmt(a.speed) + ";layers=" + a.layerCount +
                ";controller=" + (a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name : "none") +
                ";avatar=" + (a.avatar != null ? a.avatar.name : "none")).ToList();
            return Adapter("animation", "Animator, Animation and Timeline bindings", "animation", true, animators + legacy + playableDirectors,
                "Scene animation components and optional Timeline playable director availability.", facts, samples);
        }

        private static AdapterInfo Input()
        {
            Type input = AnyType("UnityEngine.InputSystem.InputSystem");
            Type keyboard = AnyType("UnityEngine.InputSystem.Keyboard");
            Type mouse = AnyType("UnityEngine.InputSystem.Mouse");
            Type gamepad = AnyType("UnityEngine.InputSystem.Gamepad");
            Type touch = AnyType("UnityEngine.InputSystem.Touchscreen");
            Type player = AnyType("UnityEngine.InputSystem.PlayerInput");
            bool available = input != null;
            int devices = 0;
            if(available)
            {
                try
                {
                    var devicesProp = input.GetProperty("devices", BindingFlags.Public | BindingFlags.Static);
            object list = devicesProp == null ? null : devicesProp.GetValue(null);
                    if(list is System.Collections.IEnumerable e) foreach(var _ in e) { if(devices >= 64) break; devices++; }
                }
                catch { }
            }
            var facts = new List<Fact> {
                F("inputSystem.available", available), F("devices", devices), F("playerInputs", CountType(player)),
                F("keyboardPresent", keyboard != null && keyboard.GetProperty("current", BindingFlags.Public | BindingFlags.Static) != null && keyboard.GetProperty("current", BindingFlags.Public | BindingFlags.Static).GetValue(null) != null),
                F("mousePresent", mouse != null && mouse.GetProperty("current", BindingFlags.Public | BindingFlags.Static) != null && mouse.GetProperty("current", BindingFlags.Public | BindingFlags.Static).GetValue(null) != null),
                F("gamepadPresent", gamepad != null && gamepad.GetProperty("current", BindingFlags.Public | BindingFlags.Static) != null && gamepad.GetProperty("current", BindingFlags.Public | BindingFlags.Static).GetValue(null) != null),
                F("touchscreenPresent", touch != null && touch.GetProperty("current", BindingFlags.Public | BindingFlags.Static) != null && touch.GetProperty("current", BindingFlags.Public | BindingFlags.Static).GetValue(null) != null)
            };
            var samples = Objects<UnityEngine.Object>(1).Where(x => false).Select(x => x.name).ToList();
            if(player != null)
                foreach(var go in Objects<Transform>(256).Where(t => t != null).Select(t => t.gameObject).Distinct())
                {
                    if(go.GetComponent(player) == null) continue;
                    samples.Add("playerInput=" + go.name + ";active=" + go.activeInHierarchy);
                    if(samples.Count >= 8) break;
                }
            return Adapter("input", "Input System devices, PlayerInput and actions", "input", available, devices + CountType(player),
                available ? "Optional Input System diagnostics with device and PlayerInput inventory." : "Optional Input System package is unavailable; install it for input diagnostics.",
                facts, samples, available ? null : new List<string> {"Input System package unavailable; input checks degrade to unavailable."});
        }

        private static AdapterInfo Cameras()
        {
            int cameras = CountType(typeof(Camera)), brains = CountType(AnyType("Cinemachine.CinemachineBrain")),
                vcams = CountType(AnyType("Cinemachine.CinemachineCamera") ?? AnyType("Cinemachine.CinemachineVirtualCamera"));
            var facts = new List<Fact> {
                F("count", cameras), F("main", Camera.main != null ? Camera.main.name : "none"),
                F("cinemachine.brains", brains), F("cinemachine.virtualCameras", vcams),
                F("cinemachine.available", AnyType("Cinemachine.CinemachineBrain") != null)
            };
            var samples = Objects<Camera>(8).Where(c => c != null).Select(c => "camera=" + c.name + ";enabled=" + c.enabled +
                ";depth=" + Fmt(c.depth) + ";fov=" + Fmt(c.fieldOfView) + ";position=" + Vec(c.transform.position) + ";forward=" + Vec(c.transform.forward)).ToList();
            return Adapter("cameras", "Cameras and optional Cinemachine rigs", "camera", true, cameras + brains + vcams,
                "Camera transforms, projection fields and optional reflection-only Cinemachine counts.", facts, samples);
        }

        private static AdapterInfo Ui()
        {
            int canvases = CountType(typeof(Canvas)), groups = CountType(typeof(CanvasGroup));
            int eventSystems = CountType(AnyType("UnityEngine.EventSystems.EventSystem"));
            int selectables = CountType(AnyType("UnityEngine.UI.Selectable"));
            int raycasters = CountType(AnyType("UnityEngine.UI.GraphicRaycaster"));
            int documents = CountType(AnyType("UnityEngine.UIElements.UIDocument"));
            int panels = ResourceCount(AnyType("UnityEngine.UIElements.PanelSettings"));
            var facts = new List<Fact> {
                F("canvases", canvases), F("canvasGroups", groups), F("eventSystems", eventSystems), F("selectables", selectables),
                F("graphicRaycasters", raycasters), F("uiDocuments", documents), F("panelSettings", panels),
                F("screen", Screen.width + "x" + Screen.height), F("orientation", Screen.orientation.ToString()),
                F("ugui.typesAvailable", AnyType("UnityEngine.UI.Selectable") != null)
            };
            var samples = Objects<Canvas>(8).Where(c => c != null).Select(c => "canvas=" + c.name + ";renderMode=" + c.renderMode + ";enabled=" + c.enabled + ";sortingOrder=" + c.sortingOrder).ToList();
            var limits = new List<string>();
            if(AnyType("UnityEngine.UI.Selectable") == null) limits.Add("Optional uGUI types are unavailable; uGUI object counts remain zero.");
            return Adapter("ui", "uGUI and UI Toolkit inventory", "ui", true, canvases + groups + eventSystems + selectables + raycasters + documents,
                "Canvas, EventSystem, uGUI controls, UI Toolkit documents and panel settings.", facts, samples, limits);
        }

        private static AdapterInfo Navigation()
        {
            var agents = Objects<NavMeshAgent>(8).Where(a => a != null).ToArray();
            int surfaces = CountType(AnyType("Unity.AI.Navigation.NavMeshSurface"));
            int obstacles = CountType(typeof(NavMeshObstacle));
            int areas = 0;
            try { areas = NavMesh.GetSettingsCount(); } catch { }
            var facts = new List<Fact> {
                F("agents", CountType(typeof(NavMeshAgent))), F("onNavMesh", agents.Count(a => a.isOnNavMesh)),
                F("surfaces", surfaces), F("obstacles", obstacles), F("areaSettings", areas)
            };
            var samples = agents.Select(a => "agent=" + a.name + ";enabled=" + a.enabled + ";onNavMesh=" + a.isOnNavMesh +
                ";speed=" + Fmt(a.speed) + (a.isOnNavMesh ? ";hasPath=" + a.hasPath + ";stopped=" + a.isStopped : "")).ToList();
            return Adapter("navigation", "NavMesh agents, surfaces and obstacles", "navigation", true,
                CountType(typeof(NavMeshAgent)) + surfaces + obstacles,
                "NavMesh agent placement and optional NavMeshSurface inventory.", facts, samples);
        }

        private static AdapterInfo Audio()
        {
            int listeners = CountType(typeof(AudioListener)), sources = CountType(typeof(AudioSource)), mixers = ResourceCount(AnyType("UnityEngine.Audio.AudioMixer"), 128);
            var facts = new List<Fact> {
                F("listeners", listeners), F("sources", sources), F("mixersLoaded", mixers),
                F("output.sampleRate", AudioSettings.outputSampleRate, "Hz"), F("output.speakerMode", AudioSettings.speakerMode.ToString())
            };
            var samples = Objects<AudioSource>(8).Where(s => s != null).Select(s => "source=" + s.name + ";clip=" + (s.clip != null ? s.clip.name : "none") +
                ";playing=" + s.isPlaying + ";volume=" + Fmt(s.volume) + ";pitch=" + Fmt(s.pitch) + ";loop=" + s.loop + ";mute=" + s.mute).ToList();
            return Adapter("audio", "Audio listeners, sources and output", "audio", true, listeners + sources,
                "Scene audio sources/listeners and output configuration.", facts, samples);
        }

        private static AdapterInfo Terrain()
        {
            var terrains = UnityEngine.Terrain.activeTerrains ?? Array.Empty<UnityEngine.Terrain>();
            var facts = new List<Fact> {
                F("activeTerrains", terrains.Length), F("terrainColliders", CountType(typeof(TerrainCollider))),
                F("terrainDataAssetsLoaded", ResourceCount(typeof(TerrainData), 64))
            };
            var samples = new List<string>();
            foreach(var t in terrains.Take(6))
            {
                if(t == null) continue;
                var data = t.terrainData;
                samples.Add("terrain=" + t.name + ";size=" + (data != null ? Vec(data.size) : "none") +
                    ";heightmap=" + (data != null ? data.heightmapResolution : 0) + ";alphamap=" + (data != null ? data.alphamapResolution : 0) +
                    ";layers=" + (data != null ? data.terrainLayers == null ? 0 : data.terrainLayers.Length : 0) + ";enabled=" + t.enabled);
            }
            return Adapter("terrain", "Terrain blocks and colliders", "terrain", AnyType("UnityEngine.Terrain") != null, terrains.Length + CountType(typeof(TerrainCollider)),
                "Active Terrain blocks, data resolutions and terrain colliders.", facts, samples);
        }

        private static AdapterInfo Prefabs()
        {
            int instances = 0, missing = 0, scanned = 0;
            bool truncated = false;
            var samples = new List<string>();
            try
            {
                var transforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for(int i = 0; i < transforms.Length; i++)
                {
                    if(scanned >= 2000) { truncated = true; break; }
                    var t = transforms[i];
                    if(t == null) continue;
                    scanned++;
                    var go = t.gameObject;
                    var status = PrefabUtility.GetPrefabInstanceStatus(go);
                    if(status == PrefabInstanceStatus.Connected || status == PrefabInstanceStatus.MissingAsset)
                    {
                        instances++;
                        if(samples.Count < 8) samples.Add("prefabInstance=" + go.name + ";status=" + status +
                            ";root=" + (PrefabUtility.GetNearestPrefabInstanceRoot(go) == null ? go.name : PrefabUtility.GetNearestPrefabInstanceRoot(go).name) +
                            ";source=" + (PrefabUtility.GetCorrespondingObjectFromSource(go) != null ? PrefabUtility.GetCorrespondingObjectFromSource(go).name : "none"));
                    }
                    foreach(var c in go.GetComponents<Component>()) if(c == null) missing++;
                }
            }
            catch { }
            int prefabAssets = 0;
            bool assetsTruncated = false;
            try
            {
                var guids = AssetDatabase.FindAssets("t:Prefab", new[] {"Assets"});
                prefabAssets = guids == null ? 0 : guids.Length;
                if(prefabAssets > 1024) { prefabAssets = 1024; assetsTruncated = true; }
            }
            catch { }
            var limits = new List<string>();
            if(truncated) limits.Add("Prefab instance scan bounded to 2000 transforms.");
            if(assetsTruncated) limits.Add("Prefab asset count capped at 1024.");
            var facts = new List<Fact> {
                F("projectPrefabAssets", prefabAssets), F("scenePrefabInstances", instances),
                F("missingScriptsScanned", missing), F("transformsScanned", scanned), F("scanTruncated", truncated)
            };
            return Adapter("prefabs", "Prefab instances and missing scripts", "prefabs", true, prefabAssets + instances,
                "Bounded prefab asset/instance inventory and missing script scan.", facts, samples, limits);
        }

        private static AdapterInfo Assets()
        {
            string[] keys = {"cs", "prefab", "unity", "mat", "asset", "inputactions", "controller", "anim", "shader"};
            var counts = new int[keys.Length];
            int scanned = 0, max = 4000;
            bool truncated = false;
            try
            {
                var stack = new Stack<string>();
                stack.Push(Application.dataPath);
                while(stack.Count > 0 && !truncated)
                {
                    string dir = stack.Pop();
                    try { foreach(var sub in System.IO.Directory.EnumerateDirectories(dir)) stack.Push(sub); } catch { }
                    foreach(var file in System.IO.Directory.EnumerateFiles(dir))
                    {
                        if(++scanned > max) { truncated = true; break; }
                        string ext = System.IO.Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
                        int idx = Array.IndexOf(keys, ext);
                        if(idx >= 0) counts[idx]++;
                    }
                }
            }
            catch { truncated = true; }
            var facts = new List<Fact> {F("filesScanned", Mathf.Min(scanned, max)), F("scanTruncated", truncated)};
            for(int i = 0; i < keys.Length; i++) facts.Add(F("assets." + keys[i], counts[i]));
            var limits = new List<string>();
            if(truncated) limits.Add("Project file scan bounded to 4000 files.");
            limits.Add("Asset import settings, dependency graph and broken serialized references are detailed by inspect.assets and inspect.editor.");
            return Adapter("assets", "Project asset file inventory", "assets", true, Mathf.Min(scanned, max),
                "Bounded project asset extension counts; detailed importer/dependency evidence is available via inspection.", facts, Array.Empty<string>().ToList(), limits);
        }

        private static AdapterInfo ScenesBuild()
        {
            int loaded = SceneManager.sceneCount, dirty = 0, roots = 0, additive = 0;
            var samples = new List<string>();
            for(int i = 0; i < loaded; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if(!s.IsValid()) continue;
                if(s.isDirty) dirty++;
                if(s.isLoaded) roots += s.rootCount;
                if(i > 0 && s.isLoaded) additive++;
                if(samples.Count < 8) samples.Add("scene=" + s.name + ";path=" + s.path + ";dirty=" + s.isDirty + ";loaded=" + s.isLoaded + ";roots=" + s.rootCount);
            }
            int buildScenes = EditorBuildSettings.scenes.Length, enabledBuild = EditorBuildSettings.scenes.Count(s => s.enabled);
            string target = "", group = "";
            try { target = EditorUserBuildSettings.activeBuildTarget.ToString(); } catch { }
            try { group = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(); } catch { }
            bool profileType = AnyType("UnityEditor.Build.Profile.BuildProfile") != null;
            var facts = new List<Fact> {
                F("loadedScenes", loaded), F("additiveLoadedScenes", additive), F("dirtyScenes", dirty), F("rootObjectsLoaded", roots),
                F("buildScenes", buildScenes), F("enabledBuildScenes", enabledBuild), F("activeBuildTarget", target),
                F("buildTargetGroup", group), F("developmentBuild", EditorUserBuildSettings.development), F("buildProfileTypesAvailable", profileType)
            };
            foreach(var s in EditorBuildSettings.scenes.Take(6)) samples.Add("buildScene=" + s.path + ";enabled=" + s.enabled);
            return Adapter("scenes-build", "Loaded scenes, build scenes and targets", "build", true, loaded + buildScenes + roots,
                "Loaded/additive scene state, dirty flags and active build target/profile availability.", facts, samples);
        }

        private static AdapterInfo Effects()
        {
            Type timeline = AnyType("UnityEngine.Playables.PlayableDirector");
            Type vfx = AnyType("UnityEngine.VFX.VisualEffect");
            Type trail = typeof(TrailRenderer);
            int particles = CountType(typeof(ParticleSystem)), directors = CountType(timeline), visualEffects = CountType(vfx), trails = CountType(trail);
            var facts = new List<Fact> {
                F("particleSystems", particles), F("playableDirectors", directors), F("visualEffects", visualEffects),
                F("trailRenderers", trails), F("timeline.available", timeline != null), F("vfx.available", vfx != null)
            };
            var samples = Objects<ParticleSystem>(8).Where(p => p != null).Select(p => "particles=" + p.name + ";playing=" + p.isPlaying + ";looping=" + p.main.loop + ";maxParticles=" + p.main.maxParticles).ToList();
            var limits = new List<string>();
            if(vfx == null) limits.Add("Optional Visual Effect Graph types are unavailable.");
            return Adapter("effects", "Particles, trails, Timeline and optional VFX", "effects", true, particles + directors + visualEffects + trails,
                "Bounded effects component counts and optional Timeline/VFX type availability.", facts, samples, limits);
        }

        private static AdapterInfo Networking()
        {
            Type netcode = AnyType("Unity.Netcode.NetworkManager");
            Type mirror = AnyType("Mirror.NetworkManager");
            Type addressables = AnyType("UnityEngine.AddressableAssets.Addressables");
            Type networkDriver = AnyType("Unity.Networking.Transport.NetworkDriver");
            int netcodeCount = CountType(netcode), mirrorCount = CountType(mirror);
            var facts = new List<Fact> {
                F("netcodeForGameObjects.types", netcode != null), F("netcodeManagers", netcodeCount),
                F("mirror.types", mirror != null), F("mirrorManagers", mirrorCount),
                F("addressables.types", addressables != null), F("transportDriver.types", networkDriver != null),
                F("activeNetworkManagers", netcodeCount + mirrorCount)
            };
            var samples = new List<string>();
            if(netcode != null) foreach(var c in Objects<Component>(128).Where(c => c != null && netcode.IsInstanceOfType(c)).Take(4)) samples.Add("netcodeManager=" + c.name + ";enabled=" + (c is Behaviour && ((Behaviour)c).enabled));
            if(mirror != null) foreach(var c in Objects<Component>(128).Where(c => c != null && mirror.IsInstanceOfType(c)).Take(4)) samples.Add("mirrorManager=" + c.name + ";enabled=" + (c is Behaviour && ((Behaviour)c).enabled));
            var limits = new List<string> {"Read-only package/type and loaded manager inventory; no network connections, traffic or Addressables operations are performed."};
            return Adapter("networking", "Networking managers and Addressables presence", "networking", true, netcodeCount + mirrorCount,
                "Optional Netcode, Mirror, transport and Addressables type availability without network activity.", facts, samples, limits);
        }

        private static AdapterInfo Collaboration()
        {
            string status = TutorAutomation.SceneFusionStatus();
            bool connected = TutorCollaboration.Connected;
            var facts = new List<Fact> {
                F("sceneFusion.status", status), F("connected", connected), F("mode", TutorCollaboration.Mode),
                F("playOwner", TutorCollaboration.PlayOwner), F("sceneFusion.typesAvailable", AnyType("KS.SceneFusion.Client.Unity.Editor.SceneFusion") != null),
                F("blockedActions", string.Join(",", TutorCollaboration.BlockedActions)),
                F("safeOperations.count", TutorCollaboration.SafeOperations.Length)
            };
            var samples = TutorCollaboration.SafeOperations.Take(8).Select(s => "safeOperation=" + s).ToList();
            var limits = new List<string>();
            if(status == "not-installed") limits.Add("Scene Fusion is not installed; adapter reports local safety policy only.");
            else limits.Add("Scene Fusion compatibility is read-only and not a live two-developer acceptance.");
            return Adapter("collaboration", "Scene Fusion and collaboration policy", "collaboration", true, 0,
                "Read-only Scene Fusion probe and collaboration safety policy.", facts, samples, limits);
        }
    }
}
