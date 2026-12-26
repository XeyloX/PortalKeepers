using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Unified read-only Project Settings inspection and project configuration
    // assertions for Stage B U01-U10. No setting, asset or scene is modified.
    public static class TutorProjectInspection
    {
        public const string Schema = "tutor-project-settings-1";
        public const int MaxEntries = 160, MaxOverrides = 32, MaxPackages = 64, MaxScenes = 16, MaxTags = 64, MaxLayers = 32;

        [Serializable] public class Entry
        {
            public string key, value, source, scope, kind;
            public bool active;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, unityVersion, activePlatform, activeBuildTarget, activeBuildTargetGroup;
            public bool readOnly = true, bounded = true;
            public string[] bounds, limitations;
            public Entry[] entries;
            public string[] platformOverrides, tags, layers, sortingLayers, collisionMatrix, packages, buildScenes;
        }

        private static readonly Dictionary<string, Entry> Index = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Sync = new object();

        public static string[] Keys
        {
            get
            {
                var report = Build();
                return report.entries.Select(e => e.key).ToArray();
            }
        }

        public static bool TryValue(string key, out string value, out string scope, out string source)
        {
            var report = Build();
            if(TryLookup(report, key, out Entry entry))
            {
                value = entry.value; scope = entry.scope; source = entry.source;
                return true;
            }
            value = null; scope = null; source = null;
            return false;
        }

        private static bool TryLookup(Report report, string key, out Entry found)
        {
            found = null;
            if(string.IsNullOrWhiteSpace(key)) return false;
            string wanted = key.Trim();
            for(int i = 0; i < report.entries.Length; i++)
                if(string.Equals(report.entries[i].key, wanted, StringComparison.OrdinalIgnoreCase)) { found = report.entries[i]; return true; }
            return false;
        }

        public static Report Build()
        {
            var entries = new List<Entry>();
            var limitations = new List<string>();
            var overrides = new List<string>();
            var tags = new List<string>();
            var layers = new List<string>();
            var sorting = new List<string>();
            var collisions = new List<string>();
            var packages = new List<string>();
            var scenes = new List<string>();
            string target = "", group = "";
            try { target = EditorUserBuildSettings.activeBuildTarget.ToString(); } catch { }
            try { group = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(); } catch { }

            void Add(string key, object value, string source, string scope, bool active = true)
            {
                if(entries.Count >= MaxEntries) return;
                entries.Add(new Entry {
                    key = key, value = value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture),
                    source = source, scope = scope, active = active, kind = ValueKind(value)
                });
            }

            // U01 unified interface: Player, Editor, application and build settings.
            Add("player.productName", PlayerSettings.productName, "PlayerSettings", "player");
            Add("player.companyName", PlayerSettings.companyName, "PlayerSettings", "player");
            Add("player.bundleVersion", PlayerSettings.bundleVersion, "PlayerSettings", "player");
            Add("player.applicationIdentifier", Safe(() => PlayerSettings.applicationIdentifier), "PlayerSettings", "player");
            Add("player.colorSpace", Safe(() => PlayerSettings.colorSpace.ToString()), "PlayerSettings", "player");
            Add("player.runInBackground", Safe(() => PlayerSettings.runInBackground), "PlayerSettings", "player");
            Add("player.defaultScreenWidth", Safe(() => PlayerSettings.defaultScreenWidth), "PlayerSettings", "player");
            Add("player.defaultScreenHeight", Safe(() => PlayerSettings.defaultScreenHeight), "PlayerSettings", "player");
            Add("player.fullScreenMode", Safe(() => PlayerSettings.fullScreenMode.ToString()), "PlayerSettings", "player");
            Add("player.gpuSkinning", Safe(() => PlayerSettings.gpuSkinning), "PlayerSettings", "player");
            Add("player.scriptingBackend", SafeReflection("UnityEditor.PlayerSettings", "GetScriptingBackend", new object[] { EditorUserBuildSettings.selectedBuildTargetGroup }), "PlayerSettings", "player-build");
            Add("player.apiCompatibility", SafeReflection("UnityEditor.PlayerSettings", "GetApiCompatibilityLevel", new object[] { EditorUserBuildSettings.selectedBuildTargetGroup }), "PlayerSettings", "player-build");
            Add("application.unityVersion", Application.unityVersion, "Application", "application");
            Add("application.platform", Application.platform.ToString(), "Application", "application");
            Add("application.isPlaying", Application.isPlaying, "Application", "application");
            Add("application.isBatchMode", Application.isBatchMode, "Application", "application");
            Add("application.runInBackground", Application.runInBackground, "Application", "application");
            Add("application.targetFrameRate", Application.targetFrameRate, "Application", "application");
            Add("editor.version", Safe(() => InternalEditorUtility.GetFullUnityVersion()), "InternalEditorUtility", "editor");
            Add("editor.serializationMode", Safe(() => EditorSettings.serializationMode.ToString()), "EditorSettings", "editor");
            Add("editor.enterPlayModeOptionsEnabled", Safe(() => EditorSettings.enterPlayModeOptionsEnabled), "EditorSettings", "editor");
            Add("editor.enterPlayModeOptions", Safe(() => EditorSettings.enterPlayModeOptions.ToString()), "EditorSettings", "editor");
            Add("editor.projectGenerationRootNamespace", Safe(() => EditorSettings.projectGenerationRootNamespace), "EditorSettings", "editor");
            Add("editor.lineEndingsForNewScripts", Safe(() => EditorSettings.lineEndingsForNewScripts.ToString()), "EditorSettings", "editor");
            Add("editor.isCompiling", EditorApplication.isCompiling, "EditorApplication", "editor");
            Add("editor.isUpdating", EditorApplication.isUpdating, "EditorApplication", "editor");
            Add("editor.isPlaying", EditorApplication.isPlaying, "EditorApplication", "editor");
            Add("editor.scenePath", Safe(() => SceneManager.GetActiveScene().path), "SceneManager", "editor");
            Add("editor.sceneDirty", Safe(() => SceneManager.GetActiveScene().isDirty), "SceneManager", "editor");
            Add("build.activeTarget", target, "EditorUserBuildSettings", "build");
            Add("build.selectedTargetGroup", group, "EditorUserBuildSettings", "build");
            Add("build.development", Safe(() => EditorUserBuildSettings.development), "EditorUserBuildSettings", "build");
            Add("player.allowUnsafeCode", SafeStaticProperty("UnityEditor.PlayerSettings", "allowUnsafeCode"), "PlayerSettings", "player-build");
            Add("build.connectProfiler", Safe(() => EditorUserBuildSettings.connectProfiler), "EditorUserBuildSettings", "build");
            Add("build.sceneCount", Safe(() => EditorBuildSettings.scenes.Length), "EditorBuildSettings", "build");
            Add("build.activeProfile", SafeReflection("UnityEditor.Build.Profile.BuildProfile", "GetActiveBuildProfile", Array.Empty<object>()), "BuildProfile", "build-profile");
            Add("build.profileApi", PackageLoaded("UnityEditor.Build.Profile.BuildProfile") ? "available" : "unavailable", "reflection", "build-profile");

            try
            {
                foreach(var scene in EditorBuildSettings.scenes.Take(MaxScenes))
                    scenes.Add(scene.enabled + ";" + scene.path);
                if(EditorBuildSettings.scenes.Length > MaxScenes)
                    limitations.Add("Build scene listing bounded to " + MaxScenes + " entries.");
            }
            catch(Exception e) { limitations.Add("Build scene listing unavailable: " + e.GetType().Name); }

            // U03 physics and physics2d configuration.
            Add("physics.gravity", Safe(() => Fmt(Physics.gravity)), "Physics", "physics");
            Add("physics.defaultSolverIterations", Safe(() => Physics.defaultSolverIterations), "Physics", "physics");
            Add("physics.defaultSolverVelocityIterations", Safe(() => Physics.defaultSolverVelocityIterations), "Physics", "physics");
            Add("physics.defaultMaxDepenetrationVelocity", Safe(() => Physics.defaultMaxDepenetrationVelocity), "Physics", "physics");
            Add("physics.bounceThreshold", Safe(() => Physics.bounceThreshold), "Physics", "physics");
            Add("physics.defaultContactOffset", Safe(() => Physics.defaultContactOffset), "Physics", "physics");
            Add("physics.sleepThreshold", Safe(() => Physics.sleepThreshold), "Physics", "physics");
            Add("physics2d.gravity", Safe(() => Fmt(Physics2D.gravity)), "Physics2D", "physics2d");
            Add("physics2d.velocityIterations", Safe(() => Physics2D.velocityIterations), "Physics2D", "physics2d");
            Add("physics2d.positionIterations", Safe(() => Physics2D.positionIterations), "Physics2D", "physics2d");
            Add("physics2d.bounceThreshold", Safe(() => Physics2D.bounceThreshold), "Physics2D", "physics2d");
            Add("physics2d.linearSleepTolerance", Safe(() => Physics2D.linearSleepTolerance), "Physics2D", "physics2d");
            Add("physics2d.angularSleepTolerance", Safe(() => Physics2D.angularSleepTolerance), "Physics2D", "physics2d");
            Add("physics2d.queriesHitTriggers", Safe(() => Physics2D.queriesHitTriggers), "Physics2D", "physics2d");

            // U04 Time settings and live timing values.
            Add("time.timeScale", Safe(() => Fmt(Time.timeScale)), "Time", "time");
            Add("time.fixedDeltaTime", Safe(() => Fmt(Time.fixedDeltaTime)), "Time", "time");
            Add("time.maximumDeltaTime", Safe(() => Fmt(Time.maximumDeltaTime)), "Time", "time");
            Add("time.maximumParticleDeltaTime", Safe(() => Fmt(Time.maximumParticleDeltaTime)), "Time", "time");
            Add("time.frameCount", Safe(() => Time.frameCount), "Time", "time-live");
            Add("time.realtimeSinceStartup", Safe(() => Fmt(Time.realtimeSinceStartup)), "Time", "time-live");
            Add("time.time", Safe(() => Fmt(Time.time)), "Time", "time-live");
            Add("time.unscaledTime", Safe(() => Fmt(Time.unscaledTime)), "Time", "time-live");
            Add("time.fixedTime", Safe(() => Fmt(Time.fixedTime)), "Time", "time-live");
            Add("time.captureFramerate", Safe(() => Time.captureFramerate), "Time", "time");

            // U05 Quality, Graphics and render pipeline.
            Add("quality.level", Safe(() => QualitySettings.GetQualityLevel()), "QualitySettings", "quality");
            Add("quality.nameCount", Safe(() => QualitySettings.names.Length), "QualitySettings", "quality");
            Add("quality.currentName", Safe(() => QualitySettings.names.ElementAtOrDefault(QualitySettings.GetQualityLevel())), "QualitySettings", "quality");
            Add("quality.vSyncCount", Safe(() => QualitySettings.vSyncCount), "QualitySettings", "quality");
            Add("quality.antiAliasing", Safe(() => QualitySettings.antiAliasing), "QualitySettings", "quality");
            Add("quality.shadows", Safe(() => QualitySettings.shadows.ToString()), "QualitySettings", "quality");
            Add("quality.shadowDistance", Safe(() => Fmt(QualitySettings.shadowDistance)), "QualitySettings", "quality");
            Add("quality.anisotropicFiltering", Safe(() => QualitySettings.anisotropicFiltering.ToString()), "QualitySettings", "quality");
            Add("quality.skinWeights", Safe(() => QualitySettings.skinWeights.ToString()), "QualitySettings", "quality");
            Add("quality.maxQueuedFrames", Safe(() => QualitySettings.maxQueuedFrames), "QualitySettings", "quality");
            Add("graphics.defaultRenderPipeline", Safe(() => GraphicsSettings.defaultRenderPipeline == null ? "none" : GraphicsSettings.defaultRenderPipeline.name), "GraphicsSettings", "graphics");
            Add("graphics.currentRenderPipeline", Safe(() => GraphicsSettings.currentRenderPipeline == null ? "none" : GraphicsSettings.currentRenderPipeline.name), "GraphicsSettings", "graphics");
            Add("graphics.qualityRenderPipeline", Safe(() => QualitySettings.renderPipeline == null ? "none" : QualitySettings.renderPipeline.name), "QualitySettings", "graphics");
            Add("graphics.deviceName", Safe(() => SystemInfo.graphicsDeviceName), "SystemInfo", "graphics");
            Add("graphics.deviceType", Safe(() => SystemInfo.graphicsDeviceType.ToString()), "SystemInfo", "graphics");
            Add("graphics.deviceVersion", Safe(() => SystemInfo.graphicsDeviceVersion), "SystemInfo", "graphics");
            Add("graphics.memoryMB", Safe(() => SystemInfo.graphicsMemorySize), "SystemInfo", "graphics");
            Add("graphics.activeColorSpace", Safe(() => QualitySettings.activeColorSpace.ToString()), "QualitySettings", "graphics");
            try
            {
                string[] names = QualitySettings.names;
                for(int q = 0; q < Math.Min(names.Length, 8); q++)
                {
                    string rp = q == QualitySettings.GetQualityLevel()
                        ? (QualitySettings.renderPipeline == null ? "none" : QualitySettings.renderPipeline.name)
                        : SerializedAssetValue("ProjectSettings/QualitySettings.asset", "m_QualitySettings", "customRenderPipeline", q);
                    overrides.Add("quality[" + q + "]=" + names[q] + ";customRenderPipeline=" + rp);
                }
            }
            catch(Exception e) { limitations.Add("Quality override summary unavailable: " + e.GetType().Name); }

            // U02 active/platform overrides available from the project settings asset.
            Add("platform.active", Application.platform.ToString(), "Application", "platform");
            Add("platform.buildTarget", target, "EditorUserBuildSettings", "platform");
            Add("platform.buildTargetGroup", group, "EditorUserBuildSettings", "platform");
            try
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if(assets != null && assets.Length > 0 && assets[0] != null)
                {
                    var so = new SerializedObject(assets[0]);
                    var prop = so.GetIterator();
                    int scanned = 0;
                    while(prop.NextVisible(true) && scanned < 240 && overrides.Count < MaxOverrides + 16)
                    {
                        scanned++;
                        if(prop.propertyType == SerializedPropertyType.String || prop.propertyType == SerializedPropertyType.Boolean ||
                           prop.propertyType == SerializedPropertyType.Integer || prop.propertyType == SerializedPropertyType.Float ||
                           prop.propertyType == SerializedPropertyType.Enum)
                        {
                            if(prop.name.IndexOf("Override", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               prop.name.IndexOf("BuildTarget", StringComparison.OrdinalIgnoreCase) >= 0)
                                overrides.Add(prop.name + "=" + SerializedValue(prop) + " [" + prop.propertyType + "]");
                        }
                    }
                }
                if(overrides.Count >= MaxOverrides)
                    limitations.Add("Platform and quality override listing is bounded to " + MaxOverrides + " entries; serialized overrides may be incomplete.");
            }
            catch(Exception e) { limitations.Add("Platform override scan unavailable: " + e.GetType().Name); }
            overrides.Add("active-only=platform-specific overrides for non-active build targets are not evaluated; use active target values for assertions.");
            if(target != Application.platform.ToString())
                limitations.Add("Editor active build target (" + target + ") differs from the current Editor platform (" + Application.platform + "); runtime values are active Editor values.");

            // U08 tags, layers, sorting layers and collision matrix.
            try
            {
                foreach(var tag in InternalEditorUtility.tags.Take(MaxTags)) tags.Add(tag ?? "");
                foreach(var layer in InternalEditorUtility.layers.Take(MaxLayers)) layers.Add(layer ?? "");
                foreach(var sl in SortingLayer.layers.Take(32)) sorting.Add(sl.id + ";" + sl.name + ";" + sl.value);
                var tagAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
                if(tagAssets != null && tagAssets.Length > 0 && tagAssets[0] != null)
                {
                    var so = new SerializedObject(tagAssets[0]);
                    var matrix = so.FindProperty("m_LayerCollisionMatrix");
                    if(matrix != null && matrix.isArray)
                        for(int i = 0; i < Math.Min(matrix.arraySize, 32); i++)
                            collisions.Add(i + "=" + matrix.GetArrayElementAtIndex(i).stringValue);
                }
            }
            catch(Exception e) { limitations.Add("Tag/layer collision summary unavailable: " + e.GetType().Name); }
            Add("tags.count", tags.Count, "InternalEditorUtility", "tags");
            Add("layers.count", layers.Count, "InternalEditorUtility", "layers");
            Add("layers.collisionMatrixRows", collisions.Count, "TagManager.asset", "collision-matrix");

            // U09 installed packages, dependencies and compatibility.
            try
            {
                var infos = RegisteredPackages();
                int total = infos.Count;
                foreach(var p in infos.OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase).Take(MaxPackages))
                    packages.Add(p.name + "@" + p.version + ";source=" + p.source + ";direct=" + (p.direct ? "true" : "false") + ";dependencies=" + p.dependencies);
                Add("packages.registeredCount", total, "Packages/packages-lock.json/reflection", "packages");
                Add("packages.listedCount", Math.Min(total, MaxPackages), "Packages/packages-lock.json/reflection", "packages");
                Add("packages.compatibility", "declared/installed package metadata;unity=" + Application.unityVersion + ";listed=" + Math.Min(total, MaxPackages), "Packages/packages-lock.json/reflection", "compatibility");
                if(total == 0) limitations.Add("No registered package records were available from reflection or Packages/packages-lock.json.");
                if(total > MaxPackages) limitations.Add("Package listing bounded to " + MaxPackages + " registered packages.");
                if(!PackageLockReflectionAvailable) limitations.Add("Registered package snapshot uses Packages/packages-lock.json because package runtime enumeration is unavailable in this Editor API.");
            }
            catch(Exception e) { limitations.Add("Registered package listing unavailable: " + e.GetType().Name); }

            Add("limits.entries", entries.Count, "TutorProjectInspection", "limits");
            if(entries.Count >= MaxEntries) limitations.Add("Project setting entry list reached the " + MaxEntries + " entry bound.");

            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                activePlatform = Application.platform.ToString(),
                activeBuildTarget = target,
                activeBuildTargetGroup = group,
                entries = entries.ToArray(),
                platformOverrides = overrides.Take(MaxOverrides).ToArray(),
                tags = tags.ToArray(), layers = layers.ToArray(), sortingLayers = sorting.ToArray(),
                collisionMatrix = collisions.ToArray(), packages = packages.ToArray(),
                buildScenes = scenes.ToArray(),
                limitations = limitations.Take(16).ToArray(),
                bounds = new[] {
                    "entries<=" + MaxEntries, "platformOverrides<=" + MaxOverrides, "packages<=" + MaxPackages,
                    "buildScenes<=" + MaxScenes, "tags<=" + MaxTags, "layers<=" + MaxLayers
                }
            };
            lock(Sync)
            {
                Index.Clear();
                foreach(var entry in report.entries) Index[entry.key] = entry;
            }
            return report;
        }

        public static void Probe(List<string> items, List<TutorInspection.EvidenceItem> evidence, List<string> limits, bool detailed = true)
        {
            var report = Build();
            items.Add("project.schema=" + report.schema + ";version=" + report.version + ";readOnly=true;bounded=true");
            items.Add("project.activePlatform=" + report.activePlatform + ";buildTarget=" + report.activeBuildTarget + ";buildTargetGroup=" + report.activeBuildTargetGroup);
            items.Add("project.entryCount=" + report.entries.Length);
            if(detailed)
            {
                foreach(var e in report.entries) items.Add("project." + e.key + "=" + e.value);
                items.Add("project.platformOverrideCount=" + report.platformOverrides.Length);
                for(int i = 0; i < report.platformOverrides.Length; i++) items.Add("project.platformOverride[" + i + "]=" + report.platformOverrides[i]);
                for(int i = 0; i < report.packages.Length; i++) items.Add("project.package[" + i + "]=" + report.packages[i]);
                for(int i = 0; i < report.buildScenes.Length; i++) items.Add("project.buildScene[" + i + "]=" + report.buildScenes[i]);
                items.Add("project.tags=" + string.Join(",", report.tags));
                items.Add("project.layers=" + string.Join(",", report.layers));
                for(int i = 0; i < report.collisionMatrix.Length; i++) items.Add("project.collisionMatrix[" + i + "]=" + report.collisionMatrix[i]);
            }
            else
            {
                items.Add("project.platformOverrideCount=" + report.platformOverrides.Length);
                items.Add("project.packageListed=" + report.packages.Length);
                items.Add("project.tags.count=" + report.tags.Length);
                items.Add("project.layers.count=" + report.layers.Length);
                items.Add("project.detailNote=use inspect.settings for the full unified setting, override, package and collision entries.");
            }
            Add(evidence, "settings", "ProjectSettings", "unified read-only project settings snapshot", report.entries.Length + " entries;unity=" + report.unityVersion + ";platform=" + report.activePlatform,
                "bounded <= " + MaxEntries, "entries", "observed", "Snapshot uses documented APIs and read-only serialized inspection; no project or quality asset is modified. Inspect project.* items for individual sources, scopes and kinds.", "TutorProjectInspection");
            Add(evidence, "settings", "PlatformOverrides", "active platform and serialized override summary", report.activeBuildTarget + "/" + report.activePlatform + ";" + report.platformOverrides.Length + " overrides",
                "active target only", "entries", "observed", "Non-active target overrides are not evaluated; active runtime values can differ from serialized non-active values.", "ProjectSettings.asset/QualitySettings.asset");
            Add(evidence, "settings", "Physics", "Physics and Physics2D configuration observed", "physics entries=" + report.entries.Count(e => e.scope == "physics") + ";physics2d entries=" + report.entries.Count(e => e.scope == "physics2d"),
                "read-only", "settings", "observed", "Configuration is observed; scene Rigidbody/Collider behavior still requires runtime assertions.", "Physics/Physics2D");
            Add(evidence, "settings", "Time", "Time configuration and live timing values observed", "fixedDeltaTime/scale/gravity context captured", "read-only", "seconds/scale", "observed", "Live time values are snapshot observations and change each frame; configuration entries are stable.", "Time");
            Add(evidence, "settings", "Graphics", "Quality, Graphics and render pipeline observed", "quality=" + Safe(() => QualitySettings.names.ElementAtOrDefault(QualitySettings.GetQualityLevel())) + ";pipeline=" + Safe(() => GraphicsSettings.currentRenderPipeline == null ? "none" : GraphicsSettings.currentRenderPipeline.name),
                "read-only", "", "observed", "Active pipeline and device values are the Editor/runtime view; build-specific overrides require target-specific validation.", "QualitySettings/GraphicsSettings/SystemInfo");
            Add(evidence, "settings", "PlayerBuild", "Player settings, build target and build profiles summary observed", report.activeBuildTarget + ";scenes=" + report.buildScenes.Length,
                "bounded", "entries", "observed", "Build Profile reflection is optional; active target APIs remain the portable fallback when build profiles are unavailable.", "PlayerSettings/EditorBuildSettings");
            Add(evidence, "settings", "TagsLayers", "tags, layers, sorting layers and collision matrix observed", report.tags.Length + " tags;" + report.layers.Length + " layers;" + report.collisionMatrix.Length + " matrix rows",
                "bounded <= " + MaxLayers, "entries", "observed", "Collision matrix rows are serialized bitmasks read without modifying Physics layer rules.", "InternalEditorUtility/TagManager.asset");
            Add(evidence, "settings", "Packages", "registered packages and dependency metadata observed", report.packages.Length + " listed",
                "bounded <= " + MaxPackages, "packages", report.packages.Length >= MaxPackages ? "partial" : "observed", "Registered package metadata indicates installed version, source and dependency count; it does not prove build compatibility for every target.", "PackageManager.PackageInfo");
            foreach(var limitation in report.limitations) if(limits.Count < TutorInspection.MaxLimitations) limits.Add(limitation);
        }

        public static bool Evaluate(string key, string kind, string expected, float tolerance, out string actual, out bool passed, out string detail)
        {
            actual = ""; passed = false;
            var report = Build();
            if(!TryLookup(report, key, out Entry entry))
            {
                detail = "Project setting '" + (key ?? "") + "' was not found. Known keys include " + string.Join(", ", report.entries.Take(8).Select(e => e.key)) + ".";
                return false;
            }
            actual = entry.value;
            detail = "";
            string k = (kind ?? "").Trim().ToLowerInvariant();
            string exp = expected ?? "";
            if(k == "projectsetting")
            {
                if(TryNumber(actual, out float a) && TryNumber(exp, out float b))
                    passed = Mathf.Abs(a - b) <= Mathf.Max(0f, tolerance);
                else
                    passed = string.Equals(actual, exp, StringComparison.OrdinalIgnoreCase);
                detail = "Project setting " + entry.key + " expected " + (tolerance > 0f && TryNumber(actual, out _) && TryNumber(exp, out _) ? exp + " +/- " + Fmt(tolerance) : exp) +
                    ", actual " + actual + " (scope " + entry.scope + ", source " + entry.source + ").";
            }
            else if(k == "projectsettingatleast" || k == "projectsettingatmost")
            {
                if(!TryNumber(actual, out float a) || !TryNumber(exp, out float b))
                {
                    detail = "Project setting " + entry.key + " requires numeric values for " + k + "; actual '" + actual + "', expected '" + exp + "'.";
                    return true;
                }
                passed = k == "projectsettingatleast" ? a + tolerance >= b : a - tolerance <= b;
                detail = "Project setting " + entry.key + " actual " + Fmt(a) + " " + (k == "projectsettingatleast" ? ">=" : "<=") + " " + Fmt(b) +
                    (tolerance > 0f ? " (tolerance " + Fmt(tolerance) + ")" : "") + "; source " + entry.source + ".";
            }
            else
            {
                detail = "Unsupported project setting assertion kind " + k + ".";
                return true;
            }
            return true;
        }

        private static bool TryNumber(string text, out float value) =>
            float.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private static string ValueKind(object value)
        {
            if(value is bool) return "boolean";
            if(value is int || value is long) return "integer";
            if(value is float || value is double) return "float";
            return "string";
        }

        private static string Fmt(float value) => value.ToString("F5", CultureInfo.InvariantCulture);
        private static string Fmt(Vector3 value) => "(" + value.x.ToString("F3", CultureInfo.InvariantCulture) + "," +
            value.y.ToString("F3", CultureInfo.InvariantCulture) + "," + value.z.ToString("F3", CultureInfo.InvariantCulture) + ")";

        private static string Safe(Func<object> read)
        {
            try { return Convert.ToString(read(), CultureInfo.InvariantCulture); }
            catch(Exception e) { return "unavailable:" + e.GetType().Name; }
        }

        private static string SafeReflection(string typeName, string method, object[] args)
        {
            try
            {
                Type type = Type.GetType(typeName + ",UnityEditor");
                if(type == null) return "unavailable:type";
                args = args ?? Array.Empty<object>();
                foreach(var candidate in type.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == method))
                {
                    var parameters = candidate.GetParameters();
                    if(parameters.Length != args.Length) continue;
                    bool match = true;
                    for(int i = 0; i < parameters.Length; i++)
                    {
                        if(args[i] == null || !parameters[i].ParameterType.IsInstanceOfType(args[i])) { match = false; break; }
                    }
                    if(!match) continue;
                    object result = candidate.Invoke(null, args);
                    return result == null ? "none" : Convert.ToString(result, CultureInfo.InvariantCulture);
                }
                return "unavailable:signature";
            }
            catch(Exception e) { return "unavailable:" + e.GetType().Name; }
        }

        private static bool PackageLoaded(string fullName)
        {
            try { return Type.GetType(fullName + ",UnityEditor") != null || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType(fullName, false) != null); }
            catch { return false; }
        }

        private struct PackageRecord { public string name, version, source; public bool direct; public int dependencies; }
        private static bool PackageLockReflectionAvailable = true;
        private static List<PackageRecord> RegisteredPackages()
        {
            var list = new List<PackageRecord>();
            try
            {
                Type type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.PackageManager.PackageInfo", false)).FirstOrDefault(t => t != null);
                var method = type?.GetMethod("GetAllRegisteredPackages", BindingFlags.Public | BindingFlags.Static);
                if(method != null)
                {
                    var arr = method.Invoke(null, null) as Array;
                    if(arr != null)
                    {
                        foreach(var item in arr)
                        {
                            if(item == null) continue;
                            Type it = item.GetType();
                            var deps = it.GetProperty("dependencies", BindingFlags.Public | BindingFlags.Instance)?.GetValue(item, null) as Array;
                            list.Add(new PackageRecord {
                                name = Convert.ToString(it.GetProperty("name")?.GetValue(item, null)) ?? "",
                                version = Convert.ToString(it.GetProperty("version")?.GetValue(item, null)) ?? "",
                                source = Convert.ToString(SafeProperty(item, "source")) ?? "",
                                direct = SafeBool(item, "isDirectDependency"),
                                dependencies = deps == null ? 0 : deps.Length
                            });
                        }
                    }
                    if(list.Count > 0) return list;
                }
            }
            catch { }
            PackageLockReflectionAvailable = false;
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string manifestPath = Path.Combine(root, "Packages", "manifest.json");
            var directNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if(File.Exists(manifestPath))
                {
                    string manifest = File.ReadAllText(manifestPath);
                    int depsStart = manifest.IndexOf("\"dependencies\"", StringComparison.Ordinal);
                    if(depsStart >= 0)
                    {
                        int open = manifest.IndexOf('{', depsStart);
                        if(open >= 0)
                        {
                            int depth = 0, end = manifest.Length;
                            for(int i = open; i < manifest.Length; i++)
                            {
                                if(manifest[i] == '{') depth++;
                                else if(manifest[i] == '}' && --depth == 0) { end = i; break; }
                            }
                            foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(manifest.Substring(open + 1, Math.Max(0, end - open - 1)), "\"([^\"]+)\"\\s*:\\s*\"([^\"]*)\""))
                                directNames.Add(m.Groups[1].Value);
                        }
                    }
                }
            }
            catch { }
            string lockPath = Path.Combine(root, "Packages", "packages-lock.json");
            try
            {
                if(!File.Exists(lockPath)) return list;
                var lines = File.ReadAllLines(lockPath);
                string name = null;
                var deps = new List<string>();
                foreach(var raw in lines)
                {
                    string line = raw.Trim();
                    var start = System.Text.RegularExpressions.Regex.Match(line, "^\"([^\"]+)\"\\s*:\\s*\\{");
                    if(start.Success && line.StartsWith("\"", StringComparison.Ordinal))
                    {
                        if(name != null) list.Add(MakePackageRecord(name, deps, directNames));
                        name = start.Groups[1].Value;
                        deps.Clear();
                        continue;
                    }
                    if(name != null && (line.StartsWith("\"version\"", StringComparison.Ordinal) || line.StartsWith("\"source\"", StringComparison.Ordinal) || line.StartsWith("\"depth\"", StringComparison.Ordinal)))
                        deps.Add(line);
                }
                if(name != null) list.Add(MakePackageRecord(name, deps, directNames));
            }
            catch { }
            return list;
        }
        private static PackageRecord MakePackageRecord(string name, List<string> lines, HashSet<string> directNames)
        {
            string version = "unknown", source = "unknown", depth = "";
            foreach(var line in lines)
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, "\"(?:version|source|depth)\"\\s*:\\s*\"?([^\",]*)");
                if(!m.Success) continue;
                if(line.StartsWith("\"version\"", StringComparison.Ordinal)) version = m.Groups[1].Value;
                else if(line.StartsWith("\"source\"", StringComparison.Ordinal)) source = m.Groups[1].Value;
                else if(line.StartsWith("\"depth\"", StringComparison.Ordinal)) depth = m.Groups[1].Value;
            }
            return new PackageRecord {
                name = name, version = version, source = source,
                direct = directNames.Contains(name) || depth == "0",
                dependencies = 0
            };
        }
        private static object SafeProperty(object target, string name)
        {
            try { return target?.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target, null); }
            catch { return null; }
        }
        private static bool SafeBool(object target, string name)
        {
            try { return SafeProperty(target, name) is bool b && b; }
            catch { return false; }
        }
        private static string SafeStaticProperty(string typeName, string property)
        {
            try
            {
                Type type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName, false)).FirstOrDefault(t => t != null);
                var prop = type?.GetProperty(property, BindingFlags.Public | BindingFlags.Static);
                if(prop == null) return "unavailable:property";
                return Convert.ToString(prop.GetValue(null, null), CultureInfo.InvariantCulture) ?? "";
            }
            catch(Exception e) { return "unavailable:" + e.GetType().Name; }
        }
        private static string SerializedValue(SerializedProperty prop)
        {
            if(prop == null) return "";
            switch(prop.propertyType)
            {
                case SerializedPropertyType.String: return prop.stringValue ?? "";
                case SerializedPropertyType.Boolean: return prop.boolValue ? "true" : "false";
                case SerializedPropertyType.Integer: return prop.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Float: return prop.floatValue.ToString("F5", CultureInfo.InvariantCulture);
                case SerializedPropertyType.Enum: return prop.enumValueIndex.ToString(CultureInfo.InvariantCulture);
                default: return "";
            }
        }
        private static string SerializedAssetValue(string assetPath, string arrayProperty, string fieldName, int index)
        {
            try
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
                if(assets == null || assets.Length == 0 || assets[0] == null) return "unavailable";
                var so = new SerializedObject(assets[0]);
                var arr = so.FindProperty(arrayProperty);
                if(arr == null || !arr.isArray || index < 0 || index >= arr.arraySize) return "unavailable";
                var item = arr.GetArrayElementAtIndex(index);
                var field = item.FindPropertyRelative(fieldName);
                if(field == null) return "unset";
                if(field.propertyType == SerializedPropertyType.ObjectReference)
                    return field.objectReferenceValue == null ? "none" : field.objectReferenceValue.name;
                return field.stringValue;
            }
            catch { return "unavailable"; }
        }

        private static void Add(List<TutorInspection.EvidenceItem> evidence, string category, string subject, string observation,
            string actual, string expected, string unit, string status, string detail, string source)
        {
            if(evidence.Count >= TutorInspection.MaxEvidence) return;
            evidence.Add(new TutorInspection.EvidenceItem {
                category = category, subject = subject, observation = observation, actual = actual ?? "",
                expected = expected ?? "", unit = unit ?? "", status = status ?? "observed", detail = detail ?? "",
                source = source ?? "TutorProjectInspection", timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            });
        }
    }
}
