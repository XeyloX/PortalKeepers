using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
#endif

namespace TutorStudy
{
    // Evidence-backed, bounded project intelligence. Observed entries come
    // from saved source text, saved asset GUID references or live Editor
    // observations. Inferred entries come from source name resolution or
    // generic type/domain hints. Neither proves compilation or runtime use.
    [Serializable]
    public sealed class TutorProjectIntelligenceEvidence
    {
        public string kind = "", subject = "", detail = "", path = "";
        public string evidence = "observed", basis = "", confidence = "";
    }

    [Serializable]
    public sealed class TutorProjectIntelligenceRelationship
    {
        public string kind = "", from = "", to = "", evidence = "observed", basis = "", confidence = "", detail = "", path = "";
        public int line;
    }

    [Serializable]
    public sealed class TutorProjectIntelligenceAffected
    {
        public string id = "", evidence = "observed", basis = "", confidence = "", reason = "";
        public string[] subjects = Array.Empty<string>();
        public int total;
        public bool truncated;
    }

    [Serializable]
    public sealed class TutorProjectIntelligenceWiring
    {
        public string scriptPath = "", assetPath = "", assetKind = "prefab";
        public int line;
    }

    [Serializable]
    public sealed class TutorProjectIntelligenceLiveComponent
    {
        public string objectPath = "", prefabPath = "", componentType = "", fullName = "", typeKey = "", sourcePath = "";
        public bool enabled = true;
    }

    [Serializable]
    public sealed class TutorProjectIntelligenceReport
    {
        public string schema = TutorProjectIntelligence.Schema, version = "", generatedUtc = "";
        public string query = "", scope = "all", sinceRevision = "", affectedBasis = "none";
        public bool readOnly = true, bounded = true, truncated, initialIndex;
        public int sourceRevision, latestChangeRevision, typeCount, scriptTypeCount, wiringLinkCount, liveComponentCount;
        public int affectedTypeCount, evidenceObserved, evidenceInferred;
        public TutorProjectIntelligenceEvidence[] evidence = Array.Empty<TutorProjectIntelligenceEvidence>();
        public TutorProjectIntelligenceRelationship[] relationships = Array.Empty<TutorProjectIntelligenceRelationship>();
        public TutorProjectIntelligenceAffected[] affected = Array.Empty<TutorProjectIntelligenceAffected>();
        public SourceIndexChange[] changes = Array.Empty<SourceIndexChange>();
        public string[] limitations = Array.Empty<string>();
        public string[] items = Array.Empty<string>();
    }

    public static class TutorProjectIntelligence
    {
        public const string Schema = "tutor-project-intelligence-1";
        public const string Mode = "evidence-backed-relationships";
        public const int MaxQuery = 128, MaxEvidence = 64, MaxRelationships = 64, MaxAffected = 24, MaxAffectedSubjects = 16;
        public const int MaxChanges = 12, MaxLimitations = 32, MaxItems = 160, MaxDomainHints = 8;
        public const int MaxWiringAssets = 96, MaxWiringAssetBytes = 256 * 1024, MaxWiringTotalBytes = 4 * 1024 * 1024;
        public const int MaxWiringLinks = 256, MaxLiveObjects = 256, MaxLiveComponents = 512;
        public static readonly string[] Scopes = { "all", "scripts", "components", "prefabs", "scenes", "affected" };

#if UNITY_EDITOR
        // Read-only capture: refreshes the bounded source index, scans at most
        // MaxWiringAssets saved prefab/scene files for script GUID tokens, and
        // walks the active scene within explicit object/component caps.
        public static TutorProjectIntelligenceReport Capture(string query = "", string scope = "all", string sinceRevision = "", string version = null)
        {
            TutorProjectIntelligenceCore.ValidateRequest(query, scope, sinceRevision, out string checkedQuery, out string checkedScope, out string checkedSince, out int sinceValue);
            var source = TutorCodeAnalysis.CaptureSourceIndex("", true);
            if(sinceValue > source.revision)
                throw new ArgumentException("sinceRevision is newer than the current source revision");
            var wiring = new List<TutorProjectIntelligenceWiring>();
            var live = new List<TutorProjectIntelligenceLiveComponent>();
            var extras = new List<string>();
            bool collectionTruncated = false;
            try { CollectWiring(source, wiring, extras, ref collectionTruncated); }
            catch(Exception e) { extras.Add("Saved prefab/scene wiring scan was unavailable (" + e.GetType().Name + "); source observations were still returned."); }
            try { CollectLiveComponents(source, live, extras, ref collectionTruncated); }
            catch(Exception e) { extras.Add("Active scene component scan was unavailable (" + e.GetType().Name + "); saved source observations were still returned."); }
            string capturedVersion = string.IsNullOrEmpty(version) ? LocalBridge.Version : version;
            return TutorProjectIntelligenceCore.Build(source, query, scope, sinceRevision, wiring, live, capturedVersion,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture), extras, collectionTruncated);
        }

        private static bool SafeRelative(string path)
        {
            if(string.IsNullOrWhiteSpace(path)) return false;
            string p = path.Replace('\\', '/');
            return p.StartsWith("Assets/", StringComparison.Ordinal) && p.Length <= 240 && !p.Contains("..") && !p.Contains(":");
        }

        private static void CollectWiring(SourceIndexReport source, List<TutorProjectIntelligenceWiring> wiring, List<string> extras, ref bool collectionTruncated)
        {
            var guidToScript = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if(source != null && source.types != null)
            {
                foreach(var type in source.types)
                {
                    if(type == null || type.sourceFiles == null) continue;
                    foreach(var file in type.sourceFiles)
                    {
                        if(!SafeRelative(file) || !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                        string guid = AssetDatabase.AssetPathToGUID(file);
                        if(!string.IsNullOrEmpty(guid) && !guidToScript.ContainsKey(guid)) guidToScript[guid] = file;
                    }
                }
            }
            if(guidToScript.Count == 0) return;
            var assets = new SortedSet<string>(StringComparer.Ordinal);
            int discovered = 0;
            foreach(string kind in new[] { "t:Prefab", "t:Scene" })
            {
                foreach(var guid in AssetDatabase.FindAssets(kind, new[] { "Assets" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if(!SafeRelative(path)) continue;
                    if(path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                    {
                        discovered++;
                        if(assets.Count < MaxWiringAssets) assets.Add(path);
                    }
                }
            }
            if(discovered > assets.Count)
            {
                collectionTruncated = true;
                extras.Add("Saved prefab/scene wiring scan was bounded to the first " + assets.Count + " of " + discovered + " assets.");
            }
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            long totalBytes = 0;
            int skippedBytes = 0;
            foreach(string assetPath in assets)
            {
                string full = Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
                string text;
                try
                {
                    var info = new FileInfo(full);
                    if(!info.Exists || info.Length > MaxWiringAssetBytes || totalBytes + info.Length > MaxWiringTotalBytes) { skippedBytes++; continue; }
                    totalBytes += info.Length;
                    text = File.ReadAllText(full, Encoding.UTF8);
                }
                catch { skippedBytes++; continue; }
                string assetKind = assetPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ? "scene" : "prefab";
                int line = 1, cursor = 0;
                while(cursor < text.Length)
                {
                    if(wiring.Count >= MaxWiringLinks)
                    {
                        collectionTruncated = true;
                        extras.Add("Saved script wiring references were bounded to " + MaxWiringLinks + " links.");
                        break;
                    }
                    int found = text.IndexOf("guid:", cursor, StringComparison.OrdinalIgnoreCase);
                    if(found < 0) break;
                    for(int i = cursor; i < found; i++) if(text[i] == '\n') line++;
                    int start = found + 5;
                    while(start < text.Length && (text[start] == ' ' || text[start] == '\t')) start++;
                    int end = start;
                    while(end < text.Length && Uri.IsHexDigit(text[end])) end++;
                    string guid = end - start == 32 ? text.Substring(start, 32) : "";
                    cursor = end > found ? end : found + 5;
                    if(!guidToScript.TryGetValue(guid, out string scriptPath)) continue;
                    string key = scriptPath + "|" + assetPath;
                    if(!seen.Add(key)) continue;
                    wiring.Add(new TutorProjectIntelligenceWiring { scriptPath = scriptPath, assetPath = assetPath, assetKind = assetKind, line = line });
                }
            }
            if(skippedBytes > 0)
            {
                extras.Add(skippedBytes + " saved prefab/scene asset(s) were skipped because of size or read limits during bounded wiring scan.");
                collectionTruncated = true;
            }
        }

        private static void CollectLiveComponents(SourceIndexReport source, List<TutorProjectIntelligenceLiveComponent> live, List<string> extras, ref bool collectionTruncated)
        {
            var typeByFullName = new Dictionary<string, SourceIndexType>(StringComparer.OrdinalIgnoreCase);
            if(source != null && source.types != null)
                foreach(var type in source.types)
                    if(type != null && !string.IsNullOrEmpty(type.fullName) && !typeByFullName.ContainsKey(type.fullName))
                        typeByFullName[type.fullName] = type;
            var scene = SceneManager.GetActiveScene();
            if(!scene.IsValid() || !scene.isLoaded) return;
            GameObject[] roots;
            try { roots = scene.GetRootGameObjects() ?? Array.Empty<GameObject>(); }
            catch { return; }
            var stack = new Stack<KeyValuePair<GameObject, string>>();
            for(int i = roots.Length - 1; i >= 0; i--)
                if(roots[i] != null) stack.Push(new KeyValuePair<GameObject, string>(roots[i], roots[i].name));
            int objects = 0;
            bool liveFull = false;
            while(stack.Count > 0 && !liveFull)
            {
                var item = stack.Pop();
                if(objects >= MaxLiveObjects)
                {
                    collectionTruncated = true;
                    extras.Add("Active scene walk was bounded to " + MaxLiveObjects + " objects; additional objects were not observed.");
                    break;
                }
                objects++;
                GameObject go = item.Key;
                string objectPath = item.Value;
                Component[] comps;
                try { comps = go.GetComponents<Component>(); }
                catch { comps = Array.Empty<Component>(); }
                for(int i = 0; i < comps.Length; i++)
                {
                    Component comp = comps[i];
                    if(comp == null || comp is Transform) continue;
                    if(live.Count >= MaxLiveComponents)
                    {
                        collectionTruncated = true;
                        extras.Add("Active scene component scan was bounded to " + MaxLiveComponents + " components.");
                        liveFull = true;
                        break;
                    }
                    Type type = comp.GetType();
                    string fullName = type.FullName ?? type.Name;
                    typeByFullName.TryGetValue(fullName, out SourceIndexType sourceType);
                    string sourcePath = sourceType != null && sourceType.sourceFiles != null && sourceType.sourceFiles.Length > 0 ? sourceType.sourceFiles[0] : "";
                    string prefabPath = "";
                    try
                    {
                        if(PrefabUtility.IsPartOfPrefabInstance(go))
                        {
                            GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(go);
                            UnityEngine.Object sourceObject = root != null ? PrefabUtility.GetCorrespondingObjectFromSource(root) : null;
                            string path = sourceObject != null ? AssetDatabase.GetAssetPath(sourceObject) : "";
                            if(SafeRelative(path)) prefabPath = path;
                        }
                    }
                    catch { }
                    live.Add(new TutorProjectIntelligenceLiveComponent {
                        objectPath = objectPath, prefabPath = prefabPath, componentType = type.Name, fullName = fullName,
                        typeKey = sourceType != null ? sourceType.key : "", sourcePath = sourcePath, enabled = ComponentEnabled(comp)
                    });
                }
                if(liveFull) break;
                Transform transform = go.transform;
                for(int i = transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = transform.GetChild(i);
                    if(child != null && child.gameObject != null)
                        stack.Push(new KeyValuePair<GameObject, string>(child.gameObject, objectPath + "/" + child.name));
                }
            }
        }

        private static bool ComponentEnabled(Component comp)
        {
            if(comp is Behaviour behaviour) return behaviour.enabled;
            if(comp is Renderer renderer) return renderer.enabled;
            if(comp is Collider collider) return collider.enabled;
            if(comp is Collider2D collider2d) return collider2d.enabled;
            return true;
        }
#endif
    }

    public static class TutorProjectIntelligenceCore
    {
        private const int TagScripts = 1, TagComponents = 2, TagPrefabs = 4, TagScenes = 8;
        private const int MaxSourceDependencyEdges = 64;

        private sealed class EvidenceCandidate
        {
            public TutorProjectIntelligenceEvidence value;
            public int tags, score;
            public bool affected;
            public string search = "";
        }

        private sealed class RelationshipCandidate
        {
            public TutorProjectIntelligenceRelationship value;
            public int tags, score;
            public bool affected;
            public string search = "";
        }

        private sealed class AffectedCandidate
        {
            public TutorProjectIntelligenceAffected value;
            public int score;
        }

        public static void ValidateRequest(string query, string scope, string sinceRevision, out string normalizedQuery,
            out string normalizedScope, out string normalizedSince, out int sinceValue)
        {
            normalizedQuery = (query ?? "").Trim();
            if(normalizedQuery.Length > TutorProjectIntelligence.MaxQuery)
                throw new ArgumentException("query must be at most " + TutorProjectIntelligence.MaxQuery + " characters");
            for(int i = 0; i < normalizedQuery.Length; i++)
                if(normalizedQuery[i] < 0x20 || normalizedQuery[i] == 0x7f)
                    throw new ArgumentException("query must not contain control characters");
            normalizedScope = (scope ?? "").Trim().ToLowerInvariant();
            if(normalizedScope.Length == 0) normalizedScope = "all";
            if(Array.IndexOf(TutorProjectIntelligence.Scopes, normalizedScope) < 0)
                throw new ArgumentException("scope must be one of: " + string.Join(", ", TutorProjectIntelligence.Scopes));
            normalizedSince = (sinceRevision ?? "").Trim();
            sinceValue = -1;
            if(normalizedSince.Length > 0 && (!int.TryParse(normalizedSince, NumberStyles.None, CultureInfo.InvariantCulture, out sinceValue) || sinceValue < 0))
                throw new ArgumentException("sinceRevision must be a non-negative integer string");
        }

        public static TutorProjectIntelligenceReport Build(SourceIndexReport source, string query, string scope, string sinceRevision,
            IEnumerable<TutorProjectIntelligenceWiring> wiring, IEnumerable<TutorProjectIntelligenceLiveComponent> live,
            string version, string generatedUtc, IEnumerable<string> extraLimitations = null, bool collectionTruncated = false)
        {
            if(source == null) throw new ArgumentException("source report is required");
            ValidateRequest(query, scope, sinceRevision, out string nq, out string nscope, out string nsince, out int sinceValue);
            if(sinceValue > source.revision)
                throw new ArgumentException("sinceRevision is newer than the current source revision");
            var report = new TutorProjectIntelligenceReport {
                version = version ?? "", generatedUtc = generatedUtc ?? "",
                query = nq, scope = nscope, sinceRevision = nsince, sourceRevision = source.revision
            };
            bool truncated = source.truncated || collectionTruncated;
            var limitations = new List<string>();
            var extras = new List<string>();
            if(extraLimitations != null)
                foreach(var item in extraLimitations)
                    if(!string.IsNullOrWhiteSpace(item) && !extras.Contains(item)) extras.Add(item.Trim());

            var types = source.types ?? Array.Empty<SourceIndexType>();
            var typeByFullName = new Dictionary<string, SourceIndexType>(StringComparer.Ordinal);
            foreach(var type in types)
            {
                if(type == null || string.IsNullOrEmpty(type.fullName)) continue;
                if(!typeByFullName.ContainsKey(type.fullName)) typeByFullName[type.fullName] = type;
                string alternate = type.fullName.Replace('+', '.');
                if(!typeByFullName.ContainsKey(alternate)) typeByFullName[alternate] = type;
            }

            // Determine the change window and changed/dependent type sets.
            var selectedChanges = new List<SourceIndexChange>();
            var allChanges = source.changes ?? Array.Empty<SourceIndexChange>();
            if(sinceValue >= 0)
            {
                report.affectedBasis = "since-revision";
                foreach(var change in allChanges)
                    if(change != null && change.revision > sinceValue) selectedChanges.Add(change);
                report.initialIndex = false;
            }
            else if(source.revision <= 1)
            {
                report.affectedBasis = "initial-index";
                report.initialIndex = true;
                limitations.Add("Initial source index generation contains all files as added; affected analysis begins after edits or when sinceRevision is supplied from a prior revision.");
            }
            else
            {
                report.affectedBasis = "latest-change-revision";
                foreach(var change in allChanges)
                    if(change != null && change.revision == source.revision) selectedChanges.Add(change);
            }
            if(selectedChanges.Count > 0)
                report.latestChangeRevision = selectedChanges.Max(c => c.revision);
            var selectedPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach(var change in selectedChanges)
                if(!string.IsNullOrEmpty(change.path)) selectedPaths.Add(change.path);

            var changedTypes = new List<SourceIndexType>();
            var changedByFullName = new HashSet<string>(StringComparer.Ordinal);
            foreach(var type in types)
            {
                if(type == null || type.sourceFiles == null) continue;
                bool touched = false;
                foreach(var file in type.sourceFiles)
                    if(selectedPaths.Contains(file)) { touched = true; break; }
                if(!touched) continue;
                changedTypes.Add(type);
                changedByFullName.Add(type.fullName);
            }
            var dependentTypes = new List<SourceIndexType>();
            var dependentByFullName = new HashSet<string>(StringComparer.Ordinal);
            var affectedTypes = new List<SourceIndexType>();
            var affectedFullNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var affectedKeys = new HashSet<string>(StringComparer.Ordinal);
            var affectedPaths = new HashSet<string>(StringComparer.Ordinal);
            foreach(var type in changedTypes)
            {
                affectedTypes.Add(type);
                affectedFullNames.Add(type.fullName);
                if(!string.IsNullOrEmpty(type.key)) affectedKeys.Add(type.key);
                if(type.sourceFiles != null)
                    foreach(var file in type.sourceFiles) affectedPaths.Add(file);
            }
            if(changedTypes.Count > 0)
            {
                var dependents = new SortedSet<string>(StringComparer.Ordinal);
                foreach(var changed in changedTypes)
                {
                    if(changed.referencedBy == null) continue;
                    foreach(var name in changed.referencedBy)
                        if(!string.IsNullOrEmpty(name) && !changedByFullName.Contains(name)) dependents.Add(name);
                }
                foreach(var name in dependents)
                {
                    if(!typeByFullName.TryGetValue(name, out SourceIndexType dep)) continue;
                    if(changedByFullName.Contains(dep.fullName) || !dependentByFullName.Add(dep.fullName)) continue;
                    if(dependentTypes.Count >= 64) { truncated = true; break; }
                    dependentTypes.Add(dep);
                    affectedTypes.Add(dep);
                    affectedFullNames.Add(dep.fullName);
                    if(!string.IsNullOrEmpty(dep.key)) affectedKeys.Add(dep.key);
                    if(dep.sourceFiles != null)
                        foreach(var file in dep.sourceFiles) affectedPaths.Add(file);
                }
            }
            report.affectedTypeCount = affectedTypes.Count;
            var affectedDependencyKeys = new HashSet<string>(StringComparer.Ordinal);

            var evidenceCandidates = new List<EvidenceCandidate>();
            var relationCandidates = new List<RelationshipCandidate>();
            var evidenceDedupe = new HashSet<string>(StringComparer.Ordinal);
            var relationDedupe = new HashSet<string>(StringComparer.Ordinal);
            var dependencyCache = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var depReferences = source.references ?? Array.Empty<SourceIndexReference>();

            Action<string, string, bool, int> addDependency = (fromFull, toFull, isAffected, tags) => {
                if(string.IsNullOrEmpty(fromFull) || string.IsNullOrEmpty(toFull) || string.Equals(fromFull, toFull, StringComparison.Ordinal)) return;
                string key = fromFull + "|" + toFull;
                if(!relationDedupe.Add("type-dependency|" + key)) return;
                if(!dependencyCache.TryGetValue(key, out string[] info))
                {
                    info = new[] { "inferred", "source-symbol-resolution", "medium", "" };
                    foreach(var reference in depReferences)
                    {
                        if(reference == null || !reference.resolved || !string.Equals(reference.fromType, fromFull, StringComparison.Ordinal) ||
                            !string.Equals(reference.toType, toFull, StringComparison.Ordinal)) continue;
                        string line = reference.line.ToString(CultureInfo.InvariantCulture);
                        if(reference.compilerVerified) { info = new[] { "observed", "compiler-symbol", "high", line }; break; }
                        if(string.Equals(reference.confidence, "resolved", StringComparison.Ordinal))
                        {
                            info = new[] { "inferred", "source-symbol-resolution", "medium", line };
                            continue;
                        }
                        if(info[1] != "source-symbol-resolution")
                            info = new[] { "inferred", "source-name-resolution", "low", line };
                    }
                    dependencyCache[key] = info;
                }
                SourceIndexType fromType = typeByFullName.ContainsKey(fromFull) ? typeByFullName[fromFull] : null;
                string path = fromType != null && fromType.sourceFiles != null && fromType.sourceFiles.Length > 0 ? fromType.sourceFiles[0] : "";
                var rel = new TutorProjectIntelligenceRelationship {
                    kind = "type-dependency", from = fromFull, to = toFull, evidence = info[0], basis = info[1], confidence = info[2],
                    detail = "Direct type reference observed in indexed source; transitive calls and runtime coupling were not analyzed.",
                    path = path, line = int.TryParse(info[3], NumberStyles.None, CultureInfo.InvariantCulture, out int ln) ? ln : 0
                };
                relationCandidates.Add(new RelationshipCandidate { value = rel, tags = tags, affected = isAffected });
                var ev = new TutorProjectIntelligenceEvidence {
                    kind = "source-dependency", subject = fromFull + " -> " + toFull, path = path,
                    evidence = info[0], basis = info[1], confidence = info[2],
                    detail = "Direct source type dependency; " + (info[0] == "observed" ? "compiler-verified symbol target." : "name/type resolution only, not compiler proof.")
                };
                string evKey = "source-dependency|" + ev.subject;
                if(evidenceDedupe.Add(evKey))
                    evidenceCandidates.Add(new EvidenceCandidate { value = ev, tags = TagScripts, affected = isAffected });
            };

            // Dependencies for changed/dependent types.
            foreach(var type in affectedTypes)
            {
                if(type.referencedBy != null)
                    foreach(var dependent in type.referencedBy)
                        if(!string.IsNullOrEmpty(dependent)) addDependency(dependent, type.fullName, true, TagScripts);
                if(type.dependsOn != null)
                    foreach(var target in type.dependsOn)
                        if(!string.IsNullOrEmpty(target)) addDependency(type.fullName, target, affectedFullNames.Contains(target), TagScripts);
            }
            // Bounded query-focused dependency summary for matched types.
            if(nq.Length > 0)
            {
                var matched = new List<KeyValuePair<int, SourceIndexType>>();
                foreach(var type in types)
                {
                    int s = TypeQueryScore(nq, type);
                    if(s > 0) matched.Add(new KeyValuePair<int, SourceIndexType>(s, type));
                }
                matched.Sort((a, b) => {
                    int c = b.Key.CompareTo(a.Key);
                    return c != 0 ? c : string.CompareOrdinal(a.Value.fullName, b.Value.fullName);
                });
                int added = 0;
                foreach(var pair in matched)
                {
                    if(added >= 24) break;
                    var type = pair.Value;
                    if(type.dependsOn != null)
                    {
                        foreach(var target in type.dependsOn)
                        {
                            if(added >= 24) break;
                            bool existed = dependencyCache.ContainsKey(type.fullName + "|" + target) || relationDedupe.Contains("type-dependency|" + type.fullName + "|" + target);
                            addDependency(type.fullName, target, false, TagScripts);
                            if(!existed) added++;
                        }
                    }
                    if(type.referencedBy != null)
                    {
                        foreach(var dependent in type.referencedBy)
                        {
                            if(added >= 24) break;
                            bool existed = relationDedupe.Contains("type-dependency|" + dependent + "|" + type.fullName);
                            addDependency(dependent, type.fullName, false, TagScripts);
                            if(!existed) added++;
                        }
                    }
                }
            }

            // Sorted script type declarations and component declarations.
            var scriptTypes = new List<SourceIndexType>();
            foreach(var type in types)
            {
                if(!IsScriptType(type)) continue;
                scriptTypes.Add(type);
                bool component = IsComponentType(type);
                string sourcePath = type.sourceFiles != null && type.sourceFiles.Length > 0 ? type.sourceFiles[0] : "";
                int tags = TagScripts | (component ? TagComponents : 0);
                bool isAffected = affectedFullNames.Contains(type.fullName);
                string baseInfo = string.Join(",", type.resolvedBases ?? Array.Empty<string>());
                var ev = new TutorProjectIntelligenceEvidence {
                    kind = "script-type", subject = type.fullName, path = sourcePath,
                    evidence = "observed", basis = type.compilerVerified ? "compiler+source" : "saved-source",
                    confidence = type.compilerVerified ? "high" : "medium",
                    detail = "declaration=" + type.kind + ";component=" + (component ? "true" : "false") +
                        (baseInfo.Length > 0 ? ";bases=" + baseInfo : "") +
                        ";members=" + type.memberCount + ";lifecycle=" + string.Join(",", type.lifecycleHooks ?? Array.Empty<string>())
                };
                if(evidenceDedupe.Add("script-type|" + ev.subject + "|" + sourcePath))
                    evidenceCandidates.Add(new EvidenceCandidate { value = ev, tags = tags, affected = isAffected, search = TypeSearchText(type) });
                var rel = new TutorProjectIntelligenceRelationship {
                    kind = component ? "script-component" : "script-type", from = sourcePath, to = type.fullName,
                    evidence = "observed", basis = type.compilerVerified ? "compiler+source" : "saved-source",
                    confidence = type.compilerVerified ? "high" : "medium", path = sourcePath, line = type.line,
                    detail = component ? "Indexed saved source declares a Unity component type." : "Indexed saved source declares a script type."
                };
                if(relationDedupe.Add(rel.kind + "|" + rel.from + "|" + rel.to))
                    relationCandidates.Add(new RelationshipCandidate { value = rel, tags = tags, affected = isAffected });
            }
            report.typeCount = types.Length;
            report.scriptTypeCount = scriptTypes.Count;

            // Saved asset wiring (script GUID token references in prefab/scene files).
            var wiringClean = new List<TutorProjectIntelligenceWiring>();
            var wiringSeen = new HashSet<string>(StringComparer.Ordinal);
            bool skippedUnsafe = false;
            if(wiring != null)
            {
                foreach(var link in wiring)
                {
                    if(link == null) continue;
                    if(!SafeRelative(link.scriptPath) || !SafeRelative(link.assetPath)) { skippedUnsafe = true; continue; }
                    if(wiringSeen.Count >= TutorProjectIntelligence.MaxWiringLinks) { truncated = true; break; }
                    string key = link.scriptPath + "|" + link.assetPath;
                    if(!wiringSeen.Add(key)) continue;
                    string kind = string.Equals(link.assetKind, "scene", StringComparison.OrdinalIgnoreCase) ? "scene" : "prefab";
                    wiringClean.Add(new TutorProjectIntelligenceWiring { scriptPath = link.scriptPath, assetPath = link.assetPath, assetKind = kind, line = link.line });
                }
            }
            report.wiringLinkCount = wiringClean.Count;
            var affectedPrefabs = new SortedSet<string>(StringComparer.Ordinal);
            var affectedScenes = new SortedSet<string>(StringComparer.Ordinal);
            foreach(var link in wiringClean)
            {
                bool isAffected = affectedPaths.Contains(link.scriptPath);
                int tags = TagScripts | (link.assetKind == "scene" ? TagScenes : TagPrefabs);
                string kind = link.assetKind == "scene" ? "script-scene" : "script-prefab";
                var rel = new TutorProjectIntelligenceRelationship {
                    kind = kind, from = link.scriptPath, to = link.assetPath, evidence = "observed", basis = "saved-asset-guid",
                    confidence = "medium", path = link.assetPath, line = link.line,
                    detail = "Saved asset contains the script GUID token; line-level reference does not resolve overrides, removed scripts or runtime instantiation."
                };
                if(relationDedupe.Add(rel.kind + "|" + rel.from + "|" + rel.to))
                    relationCandidates.Add(new RelationshipCandidate { value = rel, tags = tags, affected = isAffected });
                var ev = new TutorProjectIntelligenceEvidence {
                    kind = "script-wiring", subject = link.scriptPath + " -> " + link.assetPath, path = link.assetPath,
                    evidence = "observed", basis = "saved-asset-guid", confidence = "medium",
                    detail = "assetKind=" + link.assetKind + "; saved-asset line-level GUID token match; not runtime use proof."
                };
                if(evidenceDedupe.Add("script-wiring|" + ev.subject))
                    evidenceCandidates.Add(new EvidenceCandidate { value = ev, tags = tags, affected = isAffected });
                if(isAffected)
                {
                    if(link.assetKind == "scene") affectedScenes.Add(link.assetPath);
                    else affectedPrefabs.Add(link.assetPath);
                }
            }

            // Live active scene components and prefab instances.
            var liveClean = new List<TutorProjectIntelligenceLiveComponent>();
            var liveSeen = new HashSet<string>(StringComparer.Ordinal);
            if(live != null)
            {
                foreach(var component in live)
                {
                    if(component == null) continue;
                    if(string.IsNullOrWhiteSpace(component.objectPath) || string.IsNullOrWhiteSpace(component.fullName)) { skippedUnsafe = true; continue; }
                    if(liveClean.Count >= TutorProjectIntelligence.MaxLiveComponents) { truncated = true; break; }
                    bool prefabOk = string.IsNullOrEmpty(component.prefabPath) || SafeRelative(component.prefabPath);
                    bool sourceOk = string.IsNullOrEmpty(component.sourcePath) || SafeRelative(component.sourcePath);
                    if(!prefabOk || !sourceOk) { skippedUnsafe = true; continue; }
                    string key = component.objectPath + "|" + component.fullName + "|" + component.prefabPath;
                    if(!liveSeen.Add(key)) continue;
                    liveClean.Add(component);
                }
            }
            report.liveComponentCount = liveClean.Count;
            var affectedLive = new List<TutorProjectIntelligenceLiveComponent>();
            var affectedLivePrefabs = new SortedSet<string>(StringComparer.Ordinal);
            foreach(var component in liveClean)
            {
                bool isAffected = MatchesAffected(component, affectedFullNames, affectedKeys, affectedPaths);
                int tags = TagComponents | TagScenes | (!string.IsNullOrEmpty(component.prefabPath) ? TagPrefabs : 0);
                var rel = new TutorProjectIntelligenceRelationship {
                    kind = "component-object", from = component.fullName, to = component.objectPath, evidence = "observed",
                    basis = "live-editor", confidence = "high", path = component.sourcePath,
                    detail = "Component observed in active scene" + (component.enabled ? "" : " (disabled)") +
                        (string.IsNullOrEmpty(component.sourcePath) ? "; no indexed source match" : "; matched source path " + component.sourcePath)
                };
                if(relationDedupe.Add(rel.kind + "|" + rel.from + "|" + rel.to))
                    relationCandidates.Add(new RelationshipCandidate { value = rel, tags = tags, affected = isAffected });
                var ev = new TutorProjectIntelligenceEvidence {
                    kind = "live-component", subject = component.fullName + " on " + component.objectPath, path = component.sourcePath,
                    evidence = "observed", basis = "live-editor", confidence = "high",
                    detail = "component=" + component.componentType + ";enabled=" + (component.enabled ? "true" : "false") +
                        (string.IsNullOrEmpty(component.prefabPath) ? "" : ";prefab=" + component.prefabPath)
                };
                if(evidenceDedupe.Add("live-component|" + ev.subject))
                    evidenceCandidates.Add(new EvidenceCandidate { value = ev, tags = tags, affected = isAffected });
                if(!string.IsNullOrEmpty(component.prefabPath))
                {
                    var prefabRel = new TutorProjectIntelligenceRelationship {
                        kind = "prefab-object", from = component.prefabPath, to = component.objectPath, evidence = "observed",
                        basis = "live-prefab-instance", confidence = "high", path = component.prefabPath,
                        detail = "Live active-scene prefab instance component " + component.componentType + " (" + component.fullName + ")."
                    };
                    if(relationDedupe.Add(prefabRel.kind + "|" + prefabRel.from + "|" + prefabRel.to + "|" + component.fullName))
                        relationCandidates.Add(new RelationshipCandidate { value = prefabRel, tags = TagComponents | TagPrefabs | TagScenes, affected = isAffected });
                }
                if(isAffected)
                {
                    affectedLive.Add(component);
                    if(!string.IsNullOrEmpty(component.prefabPath)) affectedLivePrefabs.Add(component.prefabPath);
                }
            }
            if(skippedUnsafe) limitations.Add("Unsafe or non-relative wiring/live paths were ignored; all exposed paths are project-relative.");

            // Affected-system candidates, with observed and inferred evidence separated.
            var affectedCandidates = new List<AffectedCandidate>();
            if(selectedChanges.Count > 0 || changedTypes.Count > 0 || dependentTypes.Count > 0)
            {
                if(changedTypes.Count > 0 || selectedPaths.Count > 0)
                {
                    var subjects = changedTypes.Count > 0
                        ? changedTypes.OrderBy(t => t.fullName, StringComparer.Ordinal).Select(TypeSubject).ToArray()
                        : selectedPaths.OrderBy(p => p, StringComparer.Ordinal).ToArray();
                    int total = subjects.Length;
                    affectedCandidates.Add(new AffectedCandidate {
                        value = new TutorProjectIntelligenceAffected {
                            id = "changed-scripts", evidence = "observed", basis = "source-change-tracker", confidence = "high",
                            reason = "Saved source files changed in the selected revision window; listed types are declared in changed files.",
                            subjects = subjects.Take(TutorProjectIntelligence.MaxAffectedSubjects).ToArray(), total = total,
                            truncated = total > TutorProjectIntelligence.MaxAffectedSubjects
                        }
                    });
                }
                if(dependentTypes.Count > 0)
                {
                    bool anyInferred = false, anyCompiler = false;
                    foreach(var pair in dependencyCache)
                    {
                        string[] parts = pair.Key.Split('|');
                        if(parts.Length != 2 || !dependentByFullName.Contains(parts[0]) || !changedByFullName.Contains(parts[1])) continue;
                        if(pair.Value[0] == "observed") anyCompiler = true; else anyInferred = true;
                    }
                    bool observed = anyCompiler && !anyInferred;
                    var subjects = dependentTypes.OrderBy(t => t.fullName, StringComparer.Ordinal).Select(TypeSubject).ToArray();
                    affectedCandidates.Add(new AffectedCandidate {
                        value = new TutorProjectIntelligenceAffected {
                            id = "dependent-scripts", evidence = observed ? "observed" : "inferred",
                            basis = observed ? "compiler+source-references" : "source-name-resolution",
                            confidence = observed ? "high" : "medium",
                            reason = "Direct one-hop dependents of changed types via source reference summaries; transitive or runtime coupling was not analyzed.",
                            subjects = subjects.Take(TutorProjectIntelligence.MaxAffectedSubjects).ToArray(), total = subjects.Length,
                            truncated = subjects.Length > TutorProjectIntelligence.MaxAffectedSubjects
                        }
                    });
                }
                if(affectedPrefabs.Count > 0)
                    affectedCandidates.Add(new AffectedCandidate { value = AffectedEntry("prefab-assets", "observed", "saved-asset-guid", "medium",
                        "Saved prefab assets contain script GUID references to affected scripts; runtime use and overrides were not analyzed.",
                        affectedPrefabs) });
                if(affectedScenes.Count > 0)
                    affectedCandidates.Add(new AffectedCandidate { value = AffectedEntry("scene-assets", "observed", "saved-asset-guid", "medium",
                        "Saved scene assets contain script GUID references to affected scripts; scene loading and runtime use were not analyzed.",
                        affectedScenes) });
                if(affectedLive.Count > 0)
                {
                    var subjects = affectedLive.Select(c => c.fullName + " on " + c.objectPath).Distinct(StringComparer.Ordinal)
                        .OrderBy(s => s, StringComparer.Ordinal).ToArray();
                    affectedCandidates.Add(new AffectedCandidate { value = AffectedEntry("live-components", "observed", "live-editor", "high",
                        "Components in the active scene match affected script types/names or source files; other scenes and runtime-spawned objects were not observed.",
                        subjects) });
                }
                if(affectedLivePrefabs.Count > 0)
                    affectedCandidates.Add(new AffectedCandidate { value = AffectedEntry("prefab-instances", "observed", "live-prefab-instance", "high",
                        "Active scene prefab instances contain components matching affected script types/names or source files.",
                        affectedLivePrefabs) });

                // Generic domain hints are explicitly inferred from type/base names only.
                var domains = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                foreach(var type in affectedTypes)
                {
                    string domain = DomainFor(type.fullName, type.baseChain);
                    if(domain.Length == 0) continue;
                    if(!domains.ContainsKey(domain)) domains[domain] = new SortedSet<string>(StringComparer.Ordinal);
                    domains[domain].Add(type.fullName);
                }
                foreach(var component in affectedLive)
                {
                    var matched = FindType(types, component.typeKey, component.fullName);
                    string domain = DomainFor(component.fullName, matched != null ? matched.baseChain : null);
                    if(domain.Length == 0) continue;
                    if(!domains.ContainsKey(domain)) domains[domain] = new SortedSet<string>(StringComparer.Ordinal);
                    domains[domain].Add(component.fullName + " on " + component.objectPath);
                }
                int domainCount = 0;
                foreach(var pair in domains)
                {
                    if(domainCount >= TutorProjectIntelligence.MaxDomainHints) { truncated = true; break; }
                    domainCount++;
                    var subjects = pair.Value.ToArray();
                    affectedCandidates.Add(new AffectedCandidate {
                        value = new TutorProjectIntelligenceAffected {
                            id = "domain." + pair.Key, evidence = "inferred", basis = "component-type-hint", confidence = "low",
                            reason = "Generic Unity domain hint inferred from affected component type/base names; gameplay semantics, call flow and runtime reachability were not analyzed.",
                            subjects = subjects.Take(TutorProjectIntelligence.MaxAffectedSubjects).ToArray(), total = subjects.Length,
                            truncated = subjects.Length > TutorProjectIntelligence.MaxAffectedSubjects
                        }
                    });
                }
            }

            // Filter, score and bound output collections.
            bool capsHit = false;
            var evidenceFiltered = new List<EvidenceCandidate>();
            foreach(var candidate in evidenceCandidates)
            {
                if(!IncludeScope(candidate.tags, nscope, candidate.affected)) continue;
                int queryScore = ScoreCandidate(nq, candidate.value.kind, candidate.value.subject, candidate.value.path, candidate.value.detail, null);
                queryScore = Math.Max(queryScore, MatchScore(nq, candidate.search));
                if(nq.Length > 0 && queryScore == 0) continue;
                candidate.score = queryScore + (candidate.affected ? 20 : 0) + KindPriority(candidate.value.kind);
                evidenceFiltered.Add(candidate);
            }
            evidenceFiltered.Sort((a, b) => {
                int c = b.score.CompareTo(a.score);
                if(c != 0) return c;
                c = string.CompareOrdinal(a.value.kind, b.value.kind);
                if(c != 0) return c;
                c = string.CompareOrdinal(a.value.subject, b.value.subject);
                return c != 0 ? c : string.CompareOrdinal(a.value.path, b.value.path);
            });
            if(evidenceFiltered.Count > TutorProjectIntelligence.MaxEvidence) { capsHit = true; truncated = true; }
            var evidenceOut = evidenceFiltered.Take(TutorProjectIntelligence.MaxEvidence).Select(x => x.value).ToArray();

            var relationFiltered = new List<RelationshipCandidate>();
            foreach(var candidate in relationCandidates)
            {
                if(!IncludeScope(candidate.tags, nscope, candidate.affected)) continue;
                int queryScore = ScoreCandidate(nq, candidate.value.kind, candidate.value.from, candidate.value.to, candidate.value.path, candidate.value.detail);
                queryScore = Math.Max(queryScore, MatchScore(nq, candidate.search));
                if(nq.Length > 0 && queryScore == 0) continue;
                candidate.score = queryScore + (candidate.affected ? 20 : 0) + KindPriority(candidate.value.kind);
                relationFiltered.Add(candidate);
            }
            relationFiltered.Sort((a, b) => {
                int c = b.score.CompareTo(a.score);
                if(c != 0) return c;
                c = string.CompareOrdinal(a.value.kind, b.value.kind);
                if(c != 0) return c;
                c = string.CompareOrdinal(a.value.from, b.value.from);
                return c != 0 ? c : string.CompareOrdinal(a.value.to, b.value.to);
            });
            if(relationFiltered.Count > TutorProjectIntelligence.MaxRelationships) { capsHit = true; truncated = true; }
            var relationshipOut = relationFiltered.Take(TutorProjectIntelligence.MaxRelationships).Select(x => x.value).ToArray();

            var affectedOutList = new List<AffectedCandidate>();
            if(nscope == "all" || nscope == "affected")
            {
                foreach(var candidate in affectedCandidates)
                {
                    int queryScore = ScoreCandidate(nq, candidate.value.id, candidate.value.reason, string.Join("|", candidate.value.subjects ?? Array.Empty<string>()), null, null);
                    if(nq.Length > 0 && queryScore == 0) continue;
                    candidate.score = queryScore + (candidate.value.evidence == "observed" ? 5 : 0);
                    affectedOutList.Add(candidate);
                }
                affectedOutList.Sort((a, b) => {
                    int c = b.score.CompareTo(a.score);
                    return c != 0 ? c : string.CompareOrdinal(a.value.id, b.value.id);
                });
            }
            if(affectedOutList.Count > TutorProjectIntelligence.MaxAffected) { capsHit = true; truncated = true; }
            var affectedOut = affectedOutList.Take(TutorProjectIntelligence.MaxAffected).Select(x => x.value).ToArray();

            if(selectedChanges.Count > TutorProjectIntelligence.MaxChanges) { capsHit = true; truncated = true; }
            var changesOut = selectedChanges.Skip(Math.Max(0, selectedChanges.Count - TutorProjectIntelligence.MaxChanges)).ToArray();
            if(capsHit) limitations.Insert(0, "Output arrays were bounded (evidence<=" + TutorProjectIntelligence.MaxEvidence + ", relationships<=" + TutorProjectIntelligence.MaxRelationships +
                ", affected<=" + TutorProjectIntelligence.MaxAffected + ", changes<=" + TutorProjectIntelligence.MaxChanges + "); narrow the query/scope or use a CLI filter for a tighter view.");
            if(truncated && source.truncated)
                limitations.Add("The underlying source index was truncated by its own bounds; relationships and affected candidates may be incomplete.");
            if(extras.Count > 0)
                foreach(var extra in extras) limitations.Add(extra);
            limitations.Add("Observed entries are bounded snapshots of saved source text, saved asset GUID references or live Editor state; they do not prove compilation, serialization or runtime behavior.");
            limitations.Add("Inferred entries come from source name resolution or generic component-type domain hints; they are not compiler proof or gameplay semantic analysis.");
            limitations.Add("Affected systems are change-impact candidates from direct source references, saved script GUID wiring and active-scene components; no call graph, runtime execution or gameplay intent analysis is performed.");
            limitations.Add("Coverage is limited to indexed source files, bounded saved prefab/scene scans (at most " + TutorProjectIntelligence.MaxWiringAssets +
                " assets) and the active scene (at most " + TutorProjectIntelligence.MaxLiveObjects + " objects/" + TutorProjectIntelligence.MaxLiveComponents +
                " components); unsaved buffers, other scenes, runtime-spawned objects and nested override semantics are not observed.");
            if(source.limitations != null)
            {
                int addedSource = 0;
                foreach(var limitation in source.limitations)
                {
                    if(addedSource >= 4 || string.IsNullOrWhiteSpace(limitation)) continue;
                    string text = "Source index: " + limitation;
                    if(!limitations.Contains(text)) { limitations.Add(text); addedSource++; }
                }
            }
            if(limitations.Count > TutorProjectIntelligence.MaxLimitations)
            {
                limitations = limitations.Take(TutorProjectIntelligence.MaxLimitations).ToList();
                truncated = true;
            }

            report.truncated = truncated;
            report.evidence = evidenceOut;
            report.relationships = relationshipOut;
            report.affected = affectedOut;
            report.changes = changesOut;
            report.limitations = limitations.ToArray();
            report.evidenceObserved = evidenceOut.Count(e => e.evidence == "observed");
            report.evidenceInferred = evidenceOut.Count(e => e.evidence == "inferred");

            var items = new List<string>();
            items.Add("project.intelligence.schema=" + TutorProjectIntelligence.Schema + ";mode=" + TutorProjectIntelligence.Mode);
            items.Add("project.intelligence.summary=query=" + (nq.Length == 0 ? "*" : nq) + ";scope=" + nscope + ";sourceRevision=" + source.revision +
                ";changeRevision=" + report.latestChangeRevision + ";affectedBasis=" + report.affectedBasis + ";initialIndex=" + (report.initialIndex ? "true" : "false") +
                ";types=" + report.typeCount + ";scriptTypes=" + report.scriptTypeCount + ";wiring=" + report.wiringLinkCount + ";liveComponents=" + report.liveComponentCount +
                ";affectedTypes=" + report.affectedTypeCount + ";observed=" + report.evidenceObserved + ";inferred=" + report.evidenceInferred + ";truncated=" + (report.truncated ? "true" : "false"));
            foreach(var ev in evidenceOut.Take(16))
                items.Add("project.intelligence.evidence=" + ev.evidence + ";" + ev.kind + ";" + ev.subject + ";basis=" + ev.basis + ";confidence=" + ev.confidence + (ev.path.Length > 0 ? ";path=" + ev.path : ""));
            foreach(var rel in relationshipOut.Take(12))
                items.Add("project.intelligence.relationship=" + rel.kind + ";" + rel.from + "->" + rel.to + ";evidence=" + rel.evidence + ";basis=" + rel.basis + ";confidence=" + rel.confidence + (rel.path.Length > 0 ? ";path=" + rel.path : ""));
            foreach(var entry in affectedOut.Take(12))
                items.Add("project.intelligence.affected=" + entry.id + ";evidence=" + entry.evidence + ";confidence=" + entry.confidence + ";total=" + entry.total +
                    (entry.subjects.Length > 0 ? ";subjects=" + string.Join(",", entry.subjects.Take(4)) : ""));
            report.items = items.Take(TutorProjectIntelligence.MaxItems).ToArray();
            return report;
        }

        private static TutorProjectIntelligenceAffected AffectedEntry(string id, string evidence, string basis, string confidence, string reason, IEnumerable<string> subjects)
        {
            var list = subjects.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal)
                .OrderBy(s => s, StringComparer.Ordinal).ToArray();
            return new TutorProjectIntelligenceAffected {
                id = id, evidence = evidence, basis = basis, confidence = confidence, reason = reason,
                subjects = list.Take(TutorProjectIntelligence.MaxAffectedSubjects).ToArray(), total = list.Length,
                truncated = list.Length > TutorProjectIntelligence.MaxAffectedSubjects
            };
        }

        private static string TypeSearchText(SourceIndexType type)
        {
            if(type == null) return "";
            var sb = new StringBuilder();
            if(type.baseList != null) sb.Append(' ').Append(type.baseList);
            if(type.attributes != null)
                foreach(var attribute in type.attributes) if(!string.IsNullOrEmpty(attribute)) sb.Append(' ').Append(attribute);
            if(type.lifecycleHooks != null)
                foreach(var hook in type.lifecycleHooks) if(!string.IsNullOrEmpty(hook)) sb.Append(' ').Append(hook);
            if(type.members != null)
            {
                int count = 0;
                foreach(var member in type.members)
                {
                    if(member == null || string.IsNullOrEmpty(member.name)) continue;
                    if(count++ >= 64) break;
                    sb.Append(' ').Append(member.name);
                }
            }
            return sb.ToString();
        }

        private static SourceIndexType FindType(SourceIndexType[] types, string key, string fullName)
        {
            if(types == null) return null;
            foreach(var type in types)
            {
                if(type == null) continue;
                if(!string.IsNullOrEmpty(key) && string.Equals(type.key, key, StringComparison.Ordinal)) return type;
                if(string.Equals(type.fullName, fullName, StringComparison.OrdinalIgnoreCase)) return type;
            }
            return null;
        }

        private static string TypeSubject(SourceIndexType type)
        {
            string file = type.sourceFiles != null && type.sourceFiles.Length > 0 ? type.sourceFiles[0] : "";
            return file.Length > 0 ? type.fullName + " (" + file + ")" : type.fullName;
        }

        private static bool IncludeScope(int tags, string scope, bool affected)
        {
            if(scope == "affected") return affected;
            if(scope == "all") return true;
            if(scope == "scripts") return (tags & TagScripts) != 0;
            if(scope == "components") return (tags & TagComponents) != 0;
            if(scope == "prefabs") return (tags & TagPrefabs) != 0;
            if(scope == "scenes") return (tags & TagScenes) != 0;
            return false;
        }

        private static int KindPriority(string kind)
        {
            if(kind == "script-type" || kind == "script-component") return 12;
            if(kind == "script-wiring" || kind == "live-component") return 10;
            if(kind == "component-object" || kind == "prefab-object") return 9;
            if(kind == "type-dependency" || kind == "source-dependency") return 7;
            return 5;
        }

        private static int ScoreCandidate(string query, string kind, string first, string second, string third, string fourth)
        {
            if(string.IsNullOrEmpty(query)) return 0;
            int score = 0;
            score = Math.Max(score, MatchScore(query, kind));
            score = Math.Max(score, MatchScore(query, first));
            score = Math.Max(score, MatchScore(query, second));
            score = Math.Max(score, MatchScore(query, third));
            score = Math.Max(score, MatchScore(query, fourth));
            return score;
        }

        private static int MatchScore(string query, string value)
        {
            if(string.IsNullOrEmpty(query) || string.IsNullOrEmpty(value)) return 0;
            if(string.Equals(query, value, StringComparison.OrdinalIgnoreCase)) return 100;
            if(value.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 70;
            if(value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 50;
            return 0;
        }

        private static int TypeQueryScore(string query, SourceIndexType type)
        {
            if(type == null || string.IsNullOrEmpty(query)) return 0;
            int score = Math.Max(MatchScore(query, type.fullName), MatchScore(query, type.name));
            if(type.sourceFiles != null)
                foreach(var file in type.sourceFiles) score = Math.Max(score, MatchScore(query, file));
            if(type.members != null)
            {
                int checkedMembers = 0;
                foreach(var member in type.members)
                {
                    if(member == null) continue;
                    if(checkedMembers++ >= 256) break;
                    score = Math.Max(score, MatchScore(query, member.name));
                    if(score >= 100) break;
                }
            }
            if(score == 0 && type.baseList != null)
                score = MatchScore(query, type.baseList);
            if(score == 0 && type.attributes != null)
                foreach(var attr in type.attributes)
                    score = Math.Max(score, MatchScore(query, attr));
            return score;
        }

        private static bool IsScriptType(SourceIndexType type)
        {
            if(type == null) return false;
            if(type.isUnityBehaviour || type.compilerUnityBehaviour) return true;
            if(type.baseChain != null)
                foreach(var name in type.baseChain)
                {
                    if(string.IsNullOrEmpty(name)) continue;
                    string simple = SimpleName(name);
                    if(simple == "MonoBehaviour" || simple == "ScriptableObject" || simple == "StateMachineBehaviour") return true;
                }
            return false;
        }

        private static bool IsComponentType(SourceIndexType type)
        {
            if(type == null) return false;
            if(type.isUnityBehaviour || type.compilerUnityBehaviour) return true;
            if(type.baseChain != null)
                foreach(var name in type.baseChain)
                    if(SimpleName(name) == "MonoBehaviour") return true;
            return false;
        }

        private static string SimpleName(string name)
        {
            if(string.IsNullOrEmpty(name)) return "";
            int dot = name.LastIndexOf('.');
            int plus = name.LastIndexOf('+');
            int cut = Math.Max(dot, plus);
            return cut >= 0 ? name.Substring(cut + 1) : name;
        }

        private static bool MatchesAffected(TutorProjectIntelligenceLiveComponent component, HashSet<string> fullNames, HashSet<string> keys, HashSet<string> paths)
        {
            if(component == null) return false;
            if(!string.IsNullOrEmpty(component.fullName) && fullNames.Contains(component.fullName)) return true;
            if(!string.IsNullOrEmpty(component.typeKey) && keys.Contains(component.typeKey)) return true;
            if(!string.IsNullOrEmpty(component.sourcePath) && paths.Contains(component.sourcePath)) return true;
            return false;
        }

        private static string DomainFor(string fullName, string[] baseChain)
        {
            var names = new List<string>();
            if(!string.IsNullOrEmpty(fullName)) names.Add(fullName);
            if(baseChain != null)
                foreach(var name in baseChain)
                    if(!string.IsNullOrEmpty(name)) names.Add(name);
            foreach(var raw in names)
            {
                string name = raw.Replace('+', '.');
                string simple = SimpleName(name);
                if(simple == "Rigidbody" || simple == "Rigidbody2D" || simple == "CharacterController" || simple == "ArticulationBody" ||
                    simple.EndsWith("Collider", StringComparison.Ordinal) || simple.EndsWith("Collider2D", StringComparison.Ordinal) ||
                    simple.EndsWith("Joint", StringComparison.Ordinal) || simple.EndsWith("Joint2D", StringComparison.Ordinal) ||
                    simple == "ConstantForce" || simple == "ConstantForce2D") return "physics-movement";
                if(simple == "Camera" || simple.StartsWith("Cinemachine", StringComparison.Ordinal)) return "cameras";
                if(simple == "Animator" || simple == "Animation" || simple == "PlayableDirector" || simple == "AnimatorController" || simple.EndsWith("Animation", StringComparison.Ordinal)) return "animation";
                if(simple == "Canvas" || simple == "CanvasGroup" || simple == "EventSystem" || simple.StartsWith("Selectable", StringComparison.Ordinal) ||
                    simple.StartsWith("Button", StringComparison.Ordinal) || simple.StartsWith("Slider", StringComparison.Ordinal) ||
                    simple.StartsWith("Toggle", StringComparison.Ordinal) || simple == "Image" || simple == "Text" ||
                    simple == "TMP_Text" || simple.EndsWith("InputField", StringComparison.Ordinal) || simple == "GraphicRaycaster" ||
                    simple == "UIDocument" || name.StartsWith("UnityEngine.UI.", StringComparison.Ordinal) ||
                    name.StartsWith("UnityEngine.UIElements.", StringComparison.Ordinal) || name.StartsWith("TMPro.", StringComparison.Ordinal)) return "ui";
                if(simple == "AudioSource" || simple == "AudioListener" || simple == "AudioMixer" || simple == "AudioClip") return "audio";
                if(name.StartsWith("UnityEngine.AI.", StringComparison.Ordinal) || simple == "NavMeshAgent" || simple == "NavMeshObstacle" ||
                    simple == "NavMeshSurface" || simple == "NavMeshLink") return "navigation";
                if(simple == "Light" || simple == "Renderer" || simple.EndsWith("Renderer", StringComparison.Ordinal) || simple == "Light2D" || simple == "Camera") return "rendering";
                if(simple == "ParticleSystem" || simple == "TrailRenderer" || simple == "LineRenderer" || simple == "VisualEffect" || simple == "VFXRenderer") return "effects";
                if(simple.StartsWith("Terrain", StringComparison.Ordinal)) return "terrain";
                if(name.IndexOf("InputSystem", StringComparison.Ordinal) >= 0 || simple == "PlayerInput" || simple == "InputActionAsset" || simple == "InputActionReference") return "input";
                if(name.StartsWith("Unity.Netcode.", StringComparison.Ordinal) || name.StartsWith("Mirror.", StringComparison.Ordinal) ||
                    name.StartsWith("Photon.", StringComparison.Ordinal) || name.StartsWith("UnityEngine.Networking.", StringComparison.Ordinal)) return "networking";
            }
            return "";
        }

        private static bool SafeRelative(string path)
        {
            if(string.IsNullOrWhiteSpace(path)) return false;
            string p = path.Replace('\\', '/');
            return !Path.IsPathRooted(p) && !p.StartsWith("/", StringComparison.Ordinal) && p.Length <= 240 && !p.Contains("..") && !p.Contains(":");
        }
    }
}
