using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Read-only Unity Editor diagnostics for Stage B U21-U30. Reports are bounded
    // and never save, import, select, compile or otherwise mutate project state.
    public static class TutorEditorInspection
    {
        public const string Schema = "tutor-editor-inspection-1";
        public const int MaxConsole = 32, MaxHierarchy = 1000, MaxSelection = 32, MaxScriptIssues = 32;
        public const int MaxProperties = 48, MaxPrefabInstances = 64, MaxOverrides = 8, MaxAssets = 12;
        public const int MaxAssetDependencies = 24, MaxAssetSettings = 16, MaxReferenceIssues = 32;

        [Serializable] public class ConsoleEntry
        {
            public string level, message, timestampUtc;
            public bool hasStackTrace;
        }
        [Serializable] public class GameViewInfo
        {
            public bool available, focused, maximized;
            public int width, height, selectedSizeIndex;
            public float targetAspect, aspectRatio;
            public string targetSize, resolution;
        }
        [Serializable] public class SceneViewInfo
        {
            public bool available;
            public int count;
            public string pivot, rotation;
            public float size;
            public bool orthographic, focused;
        }
        [Serializable] public class SelectionInfo
        {
            public string activeName, activeType;
            public int activeInstanceId, count;
            public string[] names, types;
        }
        [Serializable] public class HierarchyEntry
        {
            public string path, layer, tag;
            public int depth, childCount, componentCount;
            public bool activeSelf, activeInHierarchy, isStatic;
        }
        [Serializable] public class PropertySnapshot
        {
            public string target, component, property, serializedType, serializedValue, runtimeValue;
            public bool differs, runtimeResolved;
        }
        [Serializable] public class UndoInfo
        {
            public bool sceneDirty, prefabStageOpen;
            public string prefabStagePath, activeSceneName, currentGroupName;
            public int currentGroup, dirtySceneCount, undoRedoCount;
            public string lastUndoUtc;
        }
        [Serializable] public class AssetInfo
        {
            public string path, guid, assetType, importerType, labels;
            public string[] settings, dependencies;
            public int dependencyCount;
            public bool dependenciesTruncated;
        }
        [Serializable] public class PrefabOverrideInfo
        {
            public string target, propertyPath, value;
        }
        [Serializable] public class PrefabRelation
        {
            public string target, nearestRoot, assetPath, status;
            public bool isInstance, isPartOfInstance, isNested;
            public int overrideCount, addedComponentCount, removedComponentCount, addedChildCount, removedChildCount;
            public PrefabOverrideInfo[] overrides;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc;
            public bool bounded, compiling, updating;
            public string[] bounds, limitations, hierarchyTruncatedNote;
            public int hierarchyCount, hierarchyLimit;
            public bool hierarchyTruncated;
            public int assemblyCount, compilationEvents;
            public string lastCompilationUtc, lastCompilationState, lastLogLevel, lastLogUtc;
            public int totalLogs, totalWarnings, totalErrors, totalExceptions;
            public ConsoleEntry[] console;
            public GameViewInfo gameView;
            public SceneViewInfo sceneView;
            public SelectionInfo selection;
            public HierarchyEntry[] hierarchy;
            public string[] missingScriptObjects, brokenReferenceObjects;
            public int missingScriptCount, brokenReferenceCount;
            public PropertySnapshot[] properties;
            public UndoInfo undo;
            public AssetInfo[] assets;
            public int prefabInstanceCount, prefabOverrideCount;
            public PrefabRelation[] prefabInstances;
        }

        private static readonly List<ConsoleEntry> ConsoleRing = new List<ConsoleEntry>();
        private static readonly object ConsoleLock = new object();
        private static readonly List<string> MissingObjects = new List<string>();
        private static readonly List<string> ReferenceObjects = new List<string>();
        private static bool initialized, internalCapture;
        private static int totalLogs, totalWarnings, totalErrors, totalExceptions;
        private static string lastLogLevel = "none", lastLogUtc = "";
        private static int compilationEvents;
        private static string lastCompilationUtc = "", lastCompilationState = "idle";
        private static int undoRedoCount;
        private static string lastUndoUtc = "";

        static TutorEditorInspection()
        {
            Initialize();
        }

        private static void Initialize()
        {
            if(initialized) return;
            initialized = true;
            Application.logMessageReceived += OnLog;
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if(internalCapture) return;
            string level = type == LogType.Error ? "error" : type == LogType.Exception ? "exception" : type == LogType.Warning ? "warning" : "log";
            string now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            string message = condition ?? "";
            if(message.Length > 300) message = message.Substring(0, 297) + "...";
            lock(ConsoleLock)
            {
                if(level == "warning") totalWarnings++; else if(level == "error") totalErrors++;
                else if(level == "exception") totalExceptions++; else totalLogs++;
                lastLogLevel = level;
                lastLogUtc = now;
                if(ConsoleRing.Count >= MaxConsole) ConsoleRing.RemoveAt(0);
                ConsoleRing.Add(new ConsoleEntry {level = level, message = message, timestampUtc = now, hasStackTrace = !string.IsNullOrEmpty(stackTrace)});
            }
        }

        private static void OnCompilationStarted(object context)
        {
            compilationEvents++;
            lastCompilationUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            lastCompilationState = "compiling";
        }

        private static void OnCompilationFinished(object context)
        {
            lastCompilationUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            lastCompilationState = "finished";
        }

        private static void OnUndoRedo()
        {
            undoRedoCount++;
            lastUndoUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }

        public static Report Capture()
        {
            Initialize();
            Scene scene = SceneManager.GetActiveScene();
            var report = new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                bounded = true,
                bounds = new[] {
                    "console<=" + MaxConsole, "hierarchy<=" + MaxHierarchy, "selection<=" + MaxSelection,
                    "scriptIssues<=" + MaxScriptIssues, "properties<=" + MaxProperties,
                    "prefabInstances<=" + MaxPrefabInstances, "overridesPerInstance<=" + MaxOverrides,
                    "assets<=" + MaxAssets, "assetDependencies<=" + MaxAssetDependencies
                },
                limitations = new List<string>().ToArray(),
                compiling = EditorApplication.isCompiling,
                updating = EditorApplication.isUpdating,
                assemblyCount = CompilationPipeline.GetAssemblies().Length
            };
            lock(ConsoleLock)
            {
                report.console = ConsoleRing.ToArray();
                report.totalLogs = totalLogs; report.totalWarnings = totalWarnings;
                report.totalErrors = totalErrors; report.totalExceptions = totalExceptions;
                report.lastLogLevel = lastLogLevel; report.lastLogUtc = lastLogUtc;
            }
            report.compilationEvents = compilationEvents;
            report.lastCompilationUtc = lastCompilationUtc;
            report.lastCompilationState = report.compiling ? "compiling" : lastCompilationState;
            report.gameView = CaptureGameView();
            report.sceneView = CaptureSceneView();
            report.selection = CaptureSelection();
            CaptureHierarchy(scene, report);
            CaptureUndo(scene, report);
            CaptureAssets(report);
            return report;
        }

        private static GameViewInfo CaptureGameView()
        {
            var info = new GameViewInfo();
            try
            {
                Type t = FindType("UnityEditor.GameView");
                if(t == null) return info;
                var views = Resources.FindObjectsOfTypeAll(t);
                EditorWindow window = null;
                for(int i = 0; i < views.Length; i++)
                    if(views[i] is EditorWindow ew && ew != null) { window = ew; break; }
                if(window == null) return info;
                info.available = true;
                info.focused = window.hasFocus;
                info.maximized = window.maximized;
                info.width = Mathf.RoundToInt(window.position.width);
                info.height = Mathf.RoundToInt(window.position.height);
                info.aspectRatio = info.height > 0 ? (float)info.width / info.height : 0f;
                object size = ReadMember(window, "targetSize");
                if(size is Vector2 v) { info.targetSize = Fmt(v.x) + "x" + Fmt(v.y); info.resolution = Mathf.RoundToInt(v.x) + "x" + Mathf.RoundToInt(v.y); }
                else info.targetSize = "unavailable";
                info.resolution ??= info.width + "x" + info.height;
                object aspect = ReadMember(window, "targetAspect");
                info.targetAspect = aspect is float f ? f : 0f;
                object idx = ReadMember(window, "selectedSizeIndex");
                info.selectedSizeIndex = idx is int index ? index : -1;
            }
            catch(Exception e) { info.resolution = "unavailable:" + e.GetType().Name; }
            return info;
        }

        private static SceneViewInfo CaptureSceneView()
        {
            var info = new SceneViewInfo();
            try
            {
                info.count = SceneView.sceneViews != null ? SceneView.sceneViews.Count : 0;
                var view = SceneView.lastActiveSceneView;
                if(view == null) return info;
                info.available = true;
                info.focused = view.hasFocus;
                info.orthographic = view.orthographic;
                info.size = view.size;
                info.pivot = Fmt(view.pivot.x) + "," + Fmt(view.pivot.y) + "," + Fmt(view.pivot.z);
                info.rotation = Fmt(view.rotation.eulerAngles.x) + "," + Fmt(view.rotation.eulerAngles.y) + "," + Fmt(view.rotation.eulerAngles.z);
            }
            catch { info.available = false; }
            return info;
        }

        private static SelectionInfo CaptureSelection()
        {
            var info = new SelectionInfo();
            try
            {
                var active = Selection.activeGameObject;
                var objects = Selection.objects ?? Array.Empty<UnityEngine.Object>();
                info.count = objects.Length;
                info.activeName = active != null ? active.name : "none";
                info.activeType = Selection.activeObject != null ? Selection.activeObject.GetType().Name : "none";
                info.activeInstanceId = Selection.activeInstanceID;
                info.names = objects.Take(MaxSelection).Select(o => o != null ? o.name : "null").ToArray();
                info.types = objects.Take(MaxSelection).Select(o => o != null ? o.GetType().Name : "null").ToArray();
            }
            catch { }
            return info;
        }

        private static void CaptureHierarchy(Scene scene, Report report)
        {
            var list = new List<HierarchyEntry>();
            var objects = new List<GameObject>();
            MissingObjects.Clear();
            ReferenceObjects.Clear();
            report.missingScriptCount = 0;
            report.brokenReferenceCount = 0;
            var stack = new Stack<(Transform transform, int depth, string path)>();
            if(scene.IsValid())
            {
                var roots = scene.GetRootGameObjects();
                for(int i = roots.Length - 1; i >= 0; i--)
                    if(roots[i] != null) stack.Push((roots[i].transform, 0, roots[i].name));
            }
            while(stack.Count > 0)
            {
                var (t, depth, path) = stack.Pop();
                if(list.Count >= MaxHierarchy) { report.hierarchyTruncated = true; break; }
                var go = t.gameObject;
                objects.Add(go);
                Component[] components;
                try { components = go.GetComponents<Component>(); } catch { components = Array.Empty<Component>(); }
                int missing = 0;
                for(int c = 0; c < components.Length; c++)
                {
                    if(components[c] == null)
                    {
                        missing++;
                        if(MissingObjects.Count < MaxScriptIssues) MissingObjects.Add(path);
                    }
                }
                if(missing > 0) report.missingScriptCount += missing;
                ScanMissingReferences(go, path, report);
                list.Add(new HierarchyEntry {
                    path = path, depth = depth, childCount = t.childCount, componentCount = components.Length,
                    activeSelf = go.activeSelf, activeInHierarchy = go.activeInHierarchy, isStatic = GameObjectUtility.GetStaticEditorFlags(go) != 0,
                    layer = LayerMask.LayerToName(go.layer), tag = go.tag
                });
                for(int i = t.childCount - 1; i >= 0; i--)
                {
                    var child = t.GetChild(i);
                    stack.Push((child, depth + 1, path + "/" + child.name));
                }
            }
            report.hierarchy = list.ToArray();
            report.hierarchyCount = list.Count;
            report.hierarchyLimit = MaxHierarchy;
            if(report.hierarchyTruncated) report.limitations = Append(report.limitations, "Scene hierarchy listing bounded to " + MaxHierarchy + " objects.");
            if(list.Count + 1 >= MaxHierarchy && stack.Count == 0 && list.Count >= MaxHierarchy)
                report.limitations = Append(report.limitations, "Hierarchy reached the configured bound; hidden objects are not reported.");
            report.missingScriptObjects = MissingObjects.Take(MaxScriptIssues).ToArray();
            report.brokenReferenceObjects = ReferenceObjects.Take(MaxReferenceIssues).ToArray();
            CapturePropertySnapshots(list, report);
            CapturePrefabs(objects, list, report);
        }

        private static void ScanMissingReferences(GameObject go, string path, Report report)
        {
            if(report.brokenReferenceCount >= 200) return;
            try
            {
                var components = go.GetComponents<Component>();
                for(int c = 0; c < components.Length; c++)
                {
                    if(components[c] == null) continue;
                    var so = new SerializedObject(components[c]);
                    var iterator = so.GetIterator();
                    int visited = 0, limit = 120;
                    while(iterator.NextVisible(true) && visited++ < limit)
                    {
                        if(iterator.propertyType != SerializedPropertyType.ObjectReference) continue;
                        if(iterator.objectReferenceValue == null && iterator.objectReferenceInstanceIDValue != 0)
                        {
                            report.brokenReferenceCount++;
                            if(ReferenceObjects.Count < MaxReferenceIssues)
                                ReferenceObjects.Add(path + ":" + components[c].GetType().Name + "." + iterator.propertyPath);
                        }
                    }
                }
            }
            catch { }
        }

        private static void CapturePropertySnapshots(List<HierarchyEntry> entries, Report report)
        {
            var snapshots = new List<PropertySnapshot>();
            GameObject focus = Selection.activeGameObject;
            if(focus == null && SceneManager.GetActiveScene().IsValid())
            {
                var roots = SceneManager.GetActiveScene().GetRootGameObjects();
                if(roots.Length > 0) focus = roots[0];
            }
            if(focus == null) return;
            try
            {
                var components = focus.GetComponents<Component>();
                for(int c = 0; c < components.Length && snapshots.Count < MaxProperties; c++)
                {
                    var component = components[c];
                    if(component == null) continue;
                    var so = new SerializedObject(component);
                    var prop = so.GetIterator();
                    int visited = 0;
                    while(prop.NextVisible(true) && visited++ < 80 && snapshots.Count < MaxProperties)
                    {
                        if(prop.propertyPath == "m_ObjectHideFlags" || prop.propertyPath == "m_CorrespondingSourceObject" ||
                           prop.propertyPath == "m_PrefabInstance" || prop.propertyPath == "m_PrefabAsset" ||
                           prop.propertyPath == "m_GameObject" || prop.propertyPath == "m_Script" || prop.propertyPath == "m_EditorHideFlags" ||
                           prop.propertyPath == "m_Name" || prop.propertyPath == "m_EditorClassIdentifier") continue;
                        string serializedValue = PropertyText(prop);
                        string field = prop.propertyPath;
                        if(field.Contains(".")) continue;
                        object runtime = ReadMember(component, field) ?? ReadMember(component, RuntimeName(field));
                        bool resolved = runtime != null;
                        string runtimeText = resolved ? Convert.ToString(runtime, CultureInfo.InvariantCulture) : "unavailable";
                        snapshots.Add(new PropertySnapshot {
                            target = focus.name, component = component.GetType().Name, property = prop.name,
                            serializedType = prop.propertyType.ToString(), serializedValue = serializedValue,
                            runtimeValue = runtimeText, differs = resolved && !string.Equals(serializedValue, runtimeText, StringComparison.Ordinal),
                            runtimeResolved = resolved
                        });
                    }
                }
            }
            catch(Exception e)
            {
                report.limitations = Append(report.limitations, "Property snapshot incomplete: " + e.GetType().Name);
            }
            report.properties = snapshots.ToArray();
        }

        private static string RuntimeName(string field)
        {
            if(string.IsNullOrEmpty(field)) return field;
            if(field.StartsWith("m_", StringComparison.Ordinal) && field.Length > 2)
                field = field.Substring(2);
            if(field.Length == 0) return field;
            return char.ToLowerInvariant(field[0]) + field.Substring(1);
        }

        private static string PropertyText(SerializedProperty prop)
        {
            switch(prop.propertyType)
            {
                case SerializedPropertyType.Integer: return prop.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean: return prop.boolValue ? "true" : "false";
                case SerializedPropertyType.Float: return Fmt(prop.floatValue);
                case SerializedPropertyType.String: return prop.stringValue ?? "";
                case SerializedPropertyType.Color: return prop.colorValue.ToString();
                case SerializedPropertyType.Vector2: return prop.vector2Value.ToString();
                case SerializedPropertyType.Vector3: return prop.vector3Value.ToString();
                case SerializedPropertyType.Enum: return prop.enumValueIndex + ":" + prop.enumNames.FirstOrDefault() ;
                case SerializedPropertyType.ObjectReference: return prop.objectReferenceValue != null ? prop.objectReferenceValue.name : "null";
                case SerializedPropertyType.LayerMask: return prop.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Rect: return prop.rectValue.ToString();
                default: return prop.propertyType.ToString();
            }
        }

        private static void CaptureUndo(Scene scene, Report report)
        {
            var info = new UndoInfo();
            try
            {
                info.sceneDirty = scene.IsValid() && scene.isDirty;
                info.activeSceneName = scene.IsValid() ? scene.name : "none";
                info.currentGroup = Undo.GetCurrentGroup();
                info.currentGroupName = Undo.GetCurrentGroupName();
                info.undoRedoCount = undoRedoCount;
                info.lastUndoUtc = lastUndoUtc;
                for(int i = 0; i < SceneManager.sceneCount; i++)
                    if(SceneManager.GetSceneAt(i).isDirty) info.dirtySceneCount++;
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                info.prefabStageOpen = stage != null;
                info.prefabStagePath = stage != null ? stage.assetPath : "";
            }
            catch { }
            report.undo = info;
        }

        private static void CaptureAssets(Report report)
        {
            var result = new List<AssetInfo>();
            try
            {
                string[] guids = AssetDatabase.FindAssets("t:Object", new[] {"Assets"});
                Array.Sort(guids, StringComparer.Ordinal);
                foreach(string guid in guids)
                {
                    if(result.Count >= MaxAssets) break;
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if(string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) continue;
                    var info = new AssetInfo {path = path, guid = guid};
                    try
                    {
                        Type assetType = AssetDatabase.GetMainAssetTypeAtPath(path);
                        info.assetType = assetType != null ? assetType.Name : "unknown";
                        info.labels = string.Join(",", AssetDatabase.GetLabels(AssetDatabase.LoadMainAssetAtPath(path)) ?? Array.Empty<string>());
                        AssetImporter importer = AssetImporter.GetAtPath(path);
                        info.importerType = importer != null ? importer.GetType().Name : "none";
                        if(importer != null)
                        {
                            var settings = new List<string> {"userData=" + importer.userData};
                            foreach(string name in new[] {"textureType", "sRGBTexture", "maxTextureSize", "mipmapEnabled", "globalScale", "importAnimation", "meshCompression", "forceToMono", "loadInBackground", "preloadAudioData"})
                            {
                                object value = ReadMember(importer, name);
                                if(value != null) settings.Add(name + "=" + Convert.ToString(value, CultureInfo.InvariantCulture));
                            }
                            info.settings = settings.Take(MaxAssetSettings).ToArray();
                        }
                        else info.settings = Array.Empty<string>();
                        string[] deps = AssetDatabase.GetDependencies(path, true) ?? Array.Empty<string>();
                        info.dependencyCount = deps.Length;
                        info.dependencies = deps.Where(d => d != path).Take(MaxAssetDependencies).ToArray();
                        info.dependenciesTruncated = deps.Length > MaxAssetDependencies + 1;
                    }
                    catch(Exception e) { info.importerType = "unavailable:" + e.GetType().Name; }
                    result.Add(info);
                }
            }
            catch(Exception e)
            {
                report.limitations = Append(report.limitations, "Asset inspection incomplete: " + e.GetType().Name);
            }
            report.assets = result.ToArray();
        }

        private static void CapturePrefabs(List<GameObject> objects, List<HierarchyEntry> entries, Report report)
        {
            var relations = new List<PrefabRelation>();
            int totalOverrides = 0;
            for(int index = 0; index < objects.Count && index < entries.Count; index++)
            {
                if(relations.Count >= MaxPrefabInstances) break;
                var entry = entries[index];
                GameObject go = objects[index];
                if(go == null) continue;
                try
                {
                    var status = PrefabUtility.GetPrefabInstanceStatus(go);
                    bool isInstance = status == PrefabInstanceStatus.Connected || status == PrefabInstanceStatus.MissingAsset;
                    if(!isInstance) continue;
                    var nearest = PrefabUtility.GetNearestPrefabInstanceRoot(go);
                    var modifications = PrefabUtility.GetPropertyModifications(go) ?? Array.Empty<PropertyModification>();
                    var relation = new PrefabRelation {
                        target = entry.path,
                        nearestRoot = nearest != null ? nearest.name : go.name,
                        assetPath = PrefabAssetPath(nearest != null ? nearest : go),
                        status = status.ToString(),
                        isInstance = true,
                        isPartOfInstance = PrefabUtility.IsPartOfPrefabInstance(go),
                        isNested = nearest != null && nearest != go,
                        overrideCount = modifications.Length,
                        addedComponentCount = PrefabUtility.GetAddedComponents(go).Count,
                        removedComponentCount = PrefabUtility.GetRemovedComponents(go).Count,
                        addedChildCount = PrefabUtility.GetAddedGameObjects(go).Count,
                        removedChildCount = PrefabUtility.GetRemovedGameObjects(go).Count
                    };
                    relation.overrides = modifications.Take(MaxOverrides).Select(m => new PrefabOverrideInfo {
                        target = m.target != null ? m.target.name : "none", propertyPath = m.propertyPath ?? "",
                        value = m.value != null ? m.value.ToString() : "null"
                    }).ToArray();
                    totalOverrides += modifications.Length;
                    relations.Add(relation);
                }
                catch { }
            }
            report.prefabInstances = relations.ToArray();
            report.prefabInstanceCount = relations.Count;
            report.prefabOverrideCount = totalOverrides;
        }

        private static string PrefabAssetPath(GameObject go)
        {
            if(go == null) return "";
            UnityEngine.Object source = PrefabUtility.GetCorrespondingObjectFromSource(go);
            return source != null ? AssetDatabase.GetAssetPath(source) ?? "" : "";
        }

        public static string[] Describe(Report r)
        {
            if(r == null) return Array.Empty<string>();
            var lines = new List<string> {
                "editor.details.schema=" + r.schema,
                "editor.details.bounded=" + (r.bounded ? "true" : "false"),
                "editor.details.compiling=" + (r.compiling ? "true" : "false") + ";updating=" + (r.updating ? "true" : "false") + ";assemblies=" + r.assemblyCount,
                "editor.details.compilationState=" + r.lastCompilationState + ";events=" + r.compilationEvents + ";lastUtc=" + r.lastCompilationUtc,
                "editor.console.ringCount=" + (r.console?.Length ?? 0) + ";logs=" + r.totalLogs + ";warnings=" + r.totalWarnings + ";errors=" + r.totalErrors + ";exceptions=" + r.totalExceptions,
                "editor.gameView.available=" + (r.gameView != null && r.gameView.available) +
                    (r.gameView != null && r.gameView.available ? ";focused=" + r.gameView.focused + ";resolution=" + r.gameView.resolution + ";targetSize=" + r.gameView.targetSize + ";targetAspect=" + Fmt(r.gameView.targetAspect) + ";aspect=" + Fmt(r.gameView.aspectRatio) + ";sizeIndex=" + r.gameView.selectedSizeIndex : ""),
                "editor.sceneView.available=" + (r.sceneView != null && r.sceneView.available) +
                    (r.sceneView != null && r.sceneView.available ? ";count=" + r.sceneView.count + ";pivot=" + r.sceneView.pivot + ";rotation=" + r.sceneView.rotation + ";size=" + Fmt(r.sceneView.size) + ";orthographic=" + r.sceneView.orthographic : ""),
                "editor.selection.active=" + (r.selection != null ? r.selection.activeName : "") + ";count=" + (r.selection != null ? r.selection.count : 0),
                "editor.hierarchy.count=" + r.hierarchyCount + ";limit=" + r.hierarchyLimit + ";truncated=" + r.hierarchyTruncated,
                "editor.scriptIssues.missingScripts=" + r.missingScriptCount + ";brokenReferences=" + r.brokenReferenceCount,
                "editor.properties.sampled=" + (r.properties?.Length ?? 0) + ";differing=" + (r.properties?.Count(p => p.differs) ?? 0),
                "editor.undo.dirty=" + (r.undo != null && r.undo.sceneDirty) + ";dirtyScenes=" + (r.undo != null ? r.undo.dirtySceneCount : 0) + ";currentGroup=" + (r.undo != null ? r.undo.currentGroup : 0) + ";groupName=" + (r.undo != null ? r.undo.currentGroupName : "") + ";undoRedoCount=" + (r.undo != null ? r.undo.undoRedoCount : 0),
                "editor.assets.sampled=" + (r.assets?.Length ?? 0) + ";limit=" + MaxAssets,
                "editor.prefabs.instances=" + r.prefabInstanceCount + ";overrides=" + r.prefabOverrideCount
            };
            return lines.ToArray();
        }

        private static object ReadMember(object target, string name)
        {
            if(target == null) return null;
            Type type = target.GetType();
            try
            {
                PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if(property != null && property.GetIndexParameters().Length == 0) return property.GetValue(target, null);
                FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if(field != null) return field.GetValue(target);
            }
            catch { }
            return null;
        }

        private static Type FindType(string fullName)
        {
            Type t = Type.GetType(fullName + ", UnityEditor.dll") ?? Type.GetType(fullName + ", UnityEditor.CoreModule");
            if(t != null) return t;
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { t = assembly.GetType(fullName, false); if(t != null) return t; } catch { }
            }
            return null;
        }

        private static string[] Append(string[] source, string value) =>
            (source ?? Array.Empty<string>()).Concat(new[] {value}).Take(64).ToArray();
        private static string Fmt(float value) => value.ToString("F3", CultureInfo.InvariantCulture);
    }
}
