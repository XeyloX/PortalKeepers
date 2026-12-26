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
    // Portable read-only C# structural/heuristic analysis (Stage C X06).
    // This is intentionally not a compiler: no Roslyn binaries or external
    // packages are required or shipped for end users. Compiler/runtime evidence
    // remains authoritative and is reported as a separate boundary.
    public static class TutorCodeAnalysis
    {
        public const string Schema = "tutor-code-analysis-1";
        public const int MaxFiles = 80, MaxFileBytes = 512 * 1024, MaxTotalBytes = 4 * 1024 * 1024;
        public const int MaxFindings = 160, MaxPerFileFindings = 24, MaxTypes = 24, MaxItems = 180;
        public static readonly string[] AnalysisLevels = {"structural", "heuristic", "runtime-boundary"};
        public static readonly string[] LifecycleNames = {
            "Awake", "OnEnable", "Start", "FixedUpdate", "Update", "LateUpdate",
            "OnDisable", "OnDestroy", "OnValidate", "Reset", "OnGUI",
            "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D",
            "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit", "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D",
            "OnApplicationQuit", "OnBecameVisible", "OnBecameInvisible"
        };
        private static readonly HashSet<string> LifecycleSet = new HashSet<string>(LifecycleNames, StringComparer.Ordinal);
        private static readonly HashSet<string> HotHooks = new HashSet<string>(new[] {"Update", "FixedUpdate", "LateUpdate"}, StringComparer.Ordinal);
        private static readonly HashSet<string> PrimitiveTypes = new HashSet<string>(new[] {
            "bool","byte","sbyte","short","ushort","int","uint","long","ulong","float","double","decimal","char","string",
            "Vector2","Vector3","Vector4","Quaternion","Color","Color32","Rect","Bounds","LayerMask","AnimationCurve","Gradient"
        }, StringComparer.Ordinal);

        [Serializable] public class Finding
        {
            public string file, code, severity, analysisLevel, message, alternative, symbol, concept, explanation, verification;
            public int line;
        }
        [Serializable] public class TypeInfo
        {
            public string name, kind, ns, baseList;
            public bool unityBehaviour, partial, referencedElsewhere;
            public int line;
            public string[] attributes, lifecycleHooks;
        }
        [Serializable] public class FileAnalysis
        {
            public string path, sha256;
            public int bytes, lines, typeCount, methodCount, eventCount, serializedFieldCount, findingCount;
            public bool syntaxBalanced;
            public string[] lifecycleHooks, serializedFields, events, referencedBy;
            public TypeInfo[] types;
            public Finding[] findings;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, mode = "heuristic-structural", filter = "";
            public bool readOnly = true, bounded = true, truncated;
            public int filesScanned, totalBytes, typeCount, methodCount, lifecycleHookCount, serializedFieldCount, eventCount;
            public int findingCount, warningCount, riskCount, unusedScriptCount;
            public string[] analysisLevels, alternatives, limitations, runtimeNextSteps, items;
            public FileAnalysis[] files;
            public Finding[] findings;
        }

        private sealed class FileScan
        {
            public string path, sanitized, sha256;
            public int bytes, lines;
            public bool balanced, unterminated;
            public List<TypeInfo> types = new List<TypeInfo>();
            public List<string> hooks = new List<string>(), serialized = new List<string>(), events = new List<string>(), refs = new List<string>();
            public List<Finding> findings = new List<Finding>();
            public int methods;
        }

        public static Report Capture(string filter = "")
        {
            string filterText = (filter ?? "").Trim();
            if(filterText.Length > 128) filterText = filterText.Substring(0, 128);
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                filter = filterText, analysisLevels = AnalysisLevels,
                limitations = new List<string>().ToArray(),
                runtimeNextSteps = new[] {
                    "Structural findings are candidates: confirm with Unity compiler/Console and Play Mode behavior assertions or lesson checks.",
                    "Runtime behavior, serialized scene wiring and mastery are not proven by source heuristics; combine with runtime.assert, inspect.editor and teaching assessment."
                }
            };
            var scans = new List<FileScan>();
            var limits = new List<string>();
            int totalBytes = 0, skippedLarge = 0, skippedBudget = 0;
            try
            {
                string assets = Application.dataPath.Replace('\\', '/').TrimEnd('/');
                if(!Directory.Exists(assets)) throw new DirectoryNotFoundException("Assets folder unavailable.");
                var paths = Directory.EnumerateFiles(assets, "*.cs", SearchOption.AllDirectories)
                    .Select(p => p.Replace('\\', '/'))
                    .OrderBy(p => p, StringComparer.Ordinal).ToList();
                foreach(string full in paths)
                {
                    if(scans.Count >= MaxFiles) { report.truncated = true; limits.Add("Source scan bounded to " + MaxFiles + " C# files."); break; }
                    string rel = full.StartsWith(assets, StringComparison.Ordinal) ? "Assets" + full.Substring(assets.Length) : Path.GetFileName(full);
                    if(!string.IsNullOrEmpty(filterText) && rel.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        // Type-name filters are resolved after parsing other files, so
                        // keep scanning under the cap; path filters avoid reading unmatched files only when they contain a path separator or Assets/ prefix.
                        if(filterText.Contains("/") || filterText.StartsWith("Assets", StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    var info = new FileInfo(full);
                    if(info.Length > MaxFileBytes) { skippedLarge++; report.truncated = true; continue; }
                    if(totalBytes + info.Length > MaxTotalBytes) { skippedBudget++; report.truncated = true; break; }
                    string source;
                    try { source = File.ReadAllText(full, Encoding.UTF8); } catch { continue; }
                    totalBytes += source.Length > 0 ? Encoding.UTF8.GetByteCount(source) : 0;
                    var scan = ScanSource(rel, source);
                    scans.Add(scan);
                }
            }
            catch(Exception e)
            {
                limits.Add("C# source scan incomplete: " + e.GetType().Name);
            }
            if(skippedLarge > 0) limits.Add("Skipped " + skippedLarge + " C# file(s) larger than " + MaxFileBytes + " bytes.");
            if(skippedBudget > 0) limits.Add("Skipped " + skippedBudget + " C# file(s) after the " + MaxTotalBytes + "-byte source budget.");
            if(scans.Count == 0) limits.Add("No matching C# source files were found under Assets.");

            // Cross-file structural references (heuristic word scan, bounded).
            var defined = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach(var s in scans)
                foreach(var t in s.types)
                    if(!defined.ContainsKey(t.name)) defined[t.name] = s.path;
            foreach(var s in scans)
            {
                var refs = new HashSet<string>(StringComparer.Ordinal);
                foreach(var pair in defined)
                {
                    if(pair.Value == s.path) continue;
                    if(Regex.IsMatch(s.sanitized, "\\b" + Regex.Escape(pair.Key) + "\\b"))
                    {
                        refs.Add(pair.Key);
                        s.refs.Add(pair.Value);
                        var target = scans.FirstOrDefault(x => x.path == pair.Value);
                        if(target != null) target.refs.Add(s.path);
                    }
                }
            }
            foreach(var s in scans)
            {
                foreach(var t in s.types)
                    t.referencedElsewhere = s.refs.Count > 0 && defined.TryGetValue(t.name, out string owner) && owner != s.path && s.refs.Contains(owner);
                // A type is referenced elsewhere if any other file references its name or any defined type in this file.
                if(s.types.Count > 0)
                {
                    bool anyRef = scans.Any(other => other != s && other.sanitized != null &&
                        s.types.Any(t => Regex.IsMatch(other.sanitized, "\\b" + Regex.Escape(t.name) + "\\b")));
                    foreach(var t in s.types) t.referencedElsewhere = anyRef;
                    if(!anyRef && !Regex.IsMatch(s.sanitized, "\\[(InitializeOnLoad|RuntimeInitializeOnLoadMethod|MenuItem|CustomEditor|CustomPropertyDrawer|CreateAssetMenu|ExecuteInEditMode|ExecuteAlways)\\b") &&
                       s.types.Any(t => t.kind == "class" && t.unityBehaviour) && !Regex.IsMatch(s.path, "/Editor/"))
                    {
                        var f = MakeFinding(s.path, s, "unused-script-candidate", "info", "heuristic",
                            "No other scanned C# file references " + s.types[0].name + "; scene/prefab GUID wiring is not scanned.",
                            "Confirm Inspector, scene, prefab, AddComponent or reflection usage before removing; treat as a review candidate only.", s.types[0].name, 1);
                        s.findings.Add(f);
                    }
                }
            }

            var files = new List<FileAnalysis>();
            var allFindings = new List<Finding>();
            int warnings = 0, risks = 0;
            foreach(var scan in scans)
            {
                // Apply type-name filter after parsing.
                if(!string.IsNullOrEmpty(filterText))
                {
                    bool pathMatch = scan.path.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool typeMatch = scan.types.Any(t => t.name.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) >= 0);
                    if(!pathMatch && !typeMatch) continue;
                }
                if(files.Count >= MaxFiles) break;
                var file = new FileAnalysis {
                    path = scan.path, sha256 = scan.sha256, bytes = scan.bytes, lines = scan.lines,
                    typeCount = scan.types.Count, methodCount = scan.methods, eventCount = scan.events.Count,
                    serializedFieldCount = scan.serialized.Count, syntaxBalanced = scan.balanced,
                    lifecycleHooks = scan.hooks.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                    serializedFields = scan.serialized.Take(48).ToArray(), events = scan.events.Take(24).ToArray(),
                    referencedBy = scan.refs.Distinct().OrderBy(x => x, StringComparer.Ordinal).Take(12).ToArray(),
                    types = scan.types.Take(MaxTypes).ToArray(),
                    findings = scan.findings.Take(MaxPerFileFindings).ToArray()
                };
                file.findingCount = file.findings.Length;
                files.Add(file);
                foreach(var f in file.findings)
                {
                    if(allFindings.Count >= MaxFindings) { report.truncated = true; break; }
                    allFindings.Add(f);
                    if(f.severity == "warning") warnings++;
                    else if(f.severity == "risk") risks++;
                }
            }
            report.files = files.ToArray();
            report.findings = allFindings.ToArray();
            report.filesScanned = files.Count;
            report.totalBytes = files.Sum(f => f.bytes);
            report.typeCount = files.Sum(f => f.typeCount);
            report.methodCount = files.Sum(f => f.methodCount);
            report.lifecycleHookCount = files.Sum(f => f.lifecycleHooks.Length);
            report.serializedFieldCount = files.Sum(f => f.serializedFieldCount);
            report.eventCount = files.Sum(f => f.eventCount);
            report.findingCount = allFindings.Count;
            report.warningCount = warnings;
            report.riskCount = risks;
            report.unusedScriptCount = allFindings.Count(f => f.code == "unused-script-candidate");
            limits.Add("Heuristic/structural analysis only; syntax balance and pattern matches do not replace the Unity C# compiler or a full semantic model.");
            limits.Add("No Roslyn/Microsoft.CodeAnalysis binaries or licenses are bundled or required; optional dev-only analyzers are not an end-user dependency.");
            limits.Add("Cross-file references are lexical and scene/prefab serialized GUID wiring is not inspected; unused findings are review candidates only.");
            if(report.truncated) limits.Add("Findings/output are bounded; narrow with a file or type filter for detail.");
            report.limitations = limits.Take(16).ToArray();
            report.alternatives = allFindings.Select(f => f.alternative).Where(a => !string.IsNullOrWhiteSpace(a))
                .Distinct(StringComparer.Ordinal).Take(12).ToArray();
            if(report.alternatives.Length == 0)
                report.alternatives = new[] {"Keep Update/FixedUpdate lightweight, cache components and Camera references, use TryGetComponent/CompareTag and validate serialized references."};
            if(files.Count == 0) limits.Add("No matching C# source files matched filter '" + filterText + "' under Assets.");
            report.limitations = limits.Take(16).ToArray();
            report.items = BuildItems(report);
            return report;
        }

        // Public in-memory parser for tests and adapter use; never writes files.
        public static FileAnalysis AnalyzeSource(string relativePath, string source)
        {
            var scan = ScanSource((relativePath ?? "memory.cs").Replace('\\', '/'), source ?? "");
            foreach(var t in scan.types) t.referencedElsewhere = false;
            return new FileAnalysis {
                path = scan.path, sha256 = scan.sha256, bytes = scan.bytes, lines = scan.lines,
                typeCount = scan.types.Count, methodCount = scan.methods, eventCount = scan.events.Count,
                serializedFieldCount = scan.serialized.Count, syntaxBalanced = scan.balanced,
                lifecycleHooks = scan.hooks.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                serializedFields = scan.serialized.ToArray(), events = scan.events.ToArray(),
                types = scan.types.ToArray(), findings = scan.findings.Take(MaxPerFileFindings).ToArray(),
                findingCount = Math.Min(scan.findings.Count, MaxPerFileFindings), referencedBy = Array.Empty<string>()
            };
        }

        private static FileScan ScanSource(string relativePath, string source)
        {
            var scan = new FileScan {
                path = relativePath.Replace('\\', '/'), bytes = Encoding.UTF8.GetByteCount(source ?? ""),
                lines = string.IsNullOrEmpty(source) ? 0 : source.Count(c => c == '\n') + 1
            };
            using(var sha = SHA256.Create())
                scan.sha256 = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source ?? ""))).Replace("-", "").ToLowerInvariant();
            string sanitized = StripCommentsAndStrings(source ?? "", out bool unterminated);
            scan.sanitized = sanitized;
            scan.unterminated = unterminated;
            var lineStarts = BuildLineStarts(source ?? "");
            int openBrace = sanitized.Count(c => c == '{'), closeBrace = sanitized.Count(c => c == '}');
            int openParen = sanitized.Count(c => c == '('), closeParen = sanitized.Count(c => c == ')');
            scan.balanced = openBrace == closeBrace && openParen == closeParen && !unterminated;
            if(!scan.balanced)
                AddFinding(scan, lineStarts, 0, "syntax-balance", "warning", "structural",
                    "Heuristic delimiter/literal check found imbalance (braces " + openBrace + "/" + closeBrace + ", parens " + openParen + "/" + closeParen +
                    (unterminated ? ", unterminated comment/string" : "") + "); preprocessor branches can cause false positives.",
                    "Compile in Unity and inspect compiler diagnostics; fix the reported syntax region.", relativePath, 1);

            string ns = "";
            var nsMatch = Regex.Match(sanitized, @"\bnamespace\s+([A-Za-z_][\w\.]*)");
            if(nsMatch.Success) ns = nsMatch.Groups[1].Value;
            foreach(Match m in Regex.Matches(sanitized, @"\b(class|struct|interface|enum|record)\s+([A-Za-z_]\w*)([^;{}]*)\{"))
            {
                if(scan.types.Count >= MaxTypes) break;
                string kind = m.Groups[1].Value, name = m.Groups[2].Value, tail = m.Groups[3].Value;
                int colon = tail.IndexOf(':');
                string bases = colon >= 0 ? tail.Substring(colon + 1) : "";
                int where = bases.IndexOf(" where ", StringComparison.Ordinal);
                if(where >= 0) bases = bases.Substring(0, where);
                bases = Regex.Replace(bases, @"\s+", " ").Trim();
                int line = LineAt(lineStarts, m.Index);
                string leading = source.Substring(Math.Max(0, m.Index - 180), Math.Min(180, m.Index));
                var attrs = Regex.Matches(leading, @"\[([A-Za-z_][\w\.]*)(?:\([^\]]*\))?\]").Cast<Match>()
                    .Select(x => x.Groups[1].Value).Distinct().Take(8).ToArray();
                bool unity = kind == "class" && Regex.IsMatch(bases, @"\b(MonoBehaviour|ScriptableObject|StateMachineBehaviour|EditorWindow|Editor|PropertyDrawer)\b");
                bool partial = Regex.IsMatch(tail, @"^\s*<[^>]*>\s*") || Regex.IsMatch(leading, @"\bpartial\s+$");
                scan.types.Add(new TypeInfo {
                    name = name, kind = kind, ns = ns, baseList = bases, unityBehaviour = unity, partial = partial,
                    line = line, attributes = attrs, lifecycleHooks = Array.Empty<string>()
                });
            }

            // Methods and lifecycle hooks (explicit/implicit access modifiers and block/expression bodies).
            var methodMatches = Regex.Matches(sanitized, @"(?:^|[\s;{}])(?:(?:public|private|protected|internal|static|virtual|override|sealed|async|extern|unsafe|new|partial|abstract)\s+)*(?<ret>[A-Za-z_][\w<>,\[\]\?\.]*)\s+(?<name>[A-Za-z_]\w*)\s*\((?<args>[^)]*)\)\s*(?<term>\{|=>)");
            scan.methods = methodMatches.Count;
            var hookSet = new HashSet<string>(StringComparer.Ordinal);
            foreach(Match m in methodMatches)
            {
                string name = m.Groups["name"].Value;
                if(!LifecycleSet.Contains(name)) continue;
                if(hookSet.Add(name)) scan.hooks.Add(name);
                if(HotHooks.Contains(name))
                {
                    int termIndex = m.Groups["term"].Index;
                    if(m.Groups["term"].Value == "{")
                    {
                        int open = termIndex;
                        int close = open >= 0 ? FindMatchingBrace(sanitized, open) : -1;
                        if(open >= 0 && close > open)
                            ScanHotBody(scan, lineStarts, sanitized.Substring(open, close - open + 1), open, name);
                    }
                    else
                    {
                        int end = FindExpressionEnd(sanitized, termIndex + 2);
                        if(end > termIndex)
                            ScanHotBody(scan, lineStarts, sanitized.Substring(termIndex, end - termIndex + 1), termIndex, name);
                    }
                }
            }
            foreach(var t in scan.types)
                if(Regex.IsMatch(sanitized, @"\bclass\s+" + Regex.Escape(t.name) + @"\b"))
                    t.lifecycleHooks = scan.hooks.Distinct().ToArray();

            // Events.
            foreach(Match m in Regex.Matches(sanitized, @"\bevent\s+([A-Za-z_][\w<>,\[\]\?\.]*)\s+([A-Za-z_]\w*)"))
            {
                if(scan.events.Count >= 24) break;
                scan.events.Add(m.Groups[2].Value);
            }

            // Serialized fields and inspector-reference default/null risk.
            string[] sourceLines = (source ?? "").Replace("\r\n", "\n").Split('\n');
            bool nextSerialized = false;
            for(int i = 0; i < sourceLines.Length; i++)
            {
                string raw = sourceLines[i];
                string line = Regex.Replace(raw, @"//.*$", "");
                if(line.Contains("[SerializeField]") || line.Contains("[SerializeField,") || line.Contains("[SerializeField ("))
                {
                    nextSerialized = true;
                    // Support single-line [SerializeField] private Type name;
                    line = Regex.Replace(line, @"\[SerializeField[^\]]*\]", "");
                }
                if(line.Contains("[NonSerialized]") || line.Contains("[System.NonSerialized]")) { nextSerialized = false; continue; }
                string trimmed = line.Trim();
                if(trimmed.Length == 0 || trimmed.StartsWith("[", StringComparison.Ordinal) || trimmed.StartsWith("#", StringComparison.Ordinal)) continue;
                bool isPublic = Regex.IsMatch(trimmed, @"^public\s+");
                bool isStatic = Regex.IsMatch(trimmed, @"\b(static|const|readonly)\b");
                if((nextSerialized || isPublic) && !isStatic && !trimmed.Contains("(") && trimmed.EndsWith(";"))
                {
                    string decl = nextSerialized ? Regex.Replace(trimmed, @"^(?:(?:private|protected|internal|public)\s+)+", "") : Regex.Replace(trimmed, @"^public\s+", "");
                    var fm = Regex.Match(decl, @"^([A-Za-z_][\w<>,\[\]\?\.]*)\s+([A-Za-z_]\w*)\s*(=\s*(.+))?;$");
                    if(fm.Success)
                    {
                        string type = fm.Groups[1].Value, name = fm.Groups[2].Value;
                        bool hasInitializer = fm.Groups[3].Success;
                        scan.serialized.Add(type + " " + name);
                        if(nextSerialized && !hasInitializer && !PrimitiveTypes.Contains(type))
                        {
                            AddFinding(scan, lineStarts, i + 1, "serialized-reference-uninitialized", "warning", "heuristic",
                                "Serialized reference/struct field " + name + " (" + type + ") has no initializer; Unity may leave a reference null until wired in the Inspector.",
                                "Assign a safe default or validate for null in Awake/OnValidate; use [RequireComponent] or explicit setup for required component references.", type + "." + name, i + 1);
                        }
                    }
                }
                if(trimmed.EndsWith(";", StringComparison.Ordinal) || trimmed.EndsWith("}", StringComparison.Ordinal)) nextSerialized = false;
            }

            // Source-level component/camera/null/async patterns.
            ScanPatterns(scan, sanitized, lineStarts, source ?? "");
            return scan;
        }

        private static int FindExpressionEnd(string text, int start)
        {
            int braces = 0, parens = 0, brackets = 0;
            for(int i = Math.Max(0, start); i < text.Length; i++)
            {
                char c = text[i];
                if(c == '{') braces++;
                else if(c == '}' && braces > 0) braces--;
                else if(c == '(') parens++;
                else if(c == ')' && parens > 0) parens--;
                else if(c == '[') brackets++;
                else if(c == ']' && brackets > 0) brackets--;
                else if(c == ';' && braces == 0 && parens == 0 && brackets == 0) return i;
            }
            return -1;
        }

        private static void ScanHotBody(FileScan scan, int[] lineStarts, string body, int bodyOffset, string hook)
        {
            CountRegexFinding(scan, lineStarts, body, bodyOffset, @"\bGetComponent(?:InChildren|InParent)?\s*(?:<[^>]+>)?\s*\(", hook,
                "hot-path-component-lookup", "warning", "heuristic",
                "GetComponent-family lookup inside " + hook + " runs repeatedly and can allocate or traverse hierarchy.",
                "Cache component references in Awake/Start or [SerializeField]; use TryGetComponent<T>(out var c) once.");
            CountRegexFinding(scan, lineStarts, body, bodyOffset, @"\b(?:FindObjectOfType|FindAnyObjectByType|FindFirstObjectByType|FindObjectsOfType|FindObjectsByType|GameObject\.Find|FindWithTag|FindGameObjectWithTag)\s*\(", hook,
                "hot-path-find-lookup", "warning", "heuristic",
                "Scene/object Find inside " + hook + " is a per-frame search that scales with scene size.",
                "Resolve required references once during initialization or inject/cache them in serialized fields.");
            CountRegexFinding(scan, lineStarts, body, bodyOffset, @"\bCamera\.main\b", hook,
                "hot-path-camera-main", "warning", "heuristic",
                "Camera.main inside " + hook + " searches for a tagged camera each call and may allocate.",
                "Cache Camera.main in Awake/Start in a field and validate/reacquire on camera switches.");
            CountRegexFinding(scan, lineStarts, body, bodyOffset, @"\bDebug\.Log(?:Format|Warning|Error)?\s*\(", hook,
                "hot-path-debug-log", "info", "heuristic",
                "Debug logging inside " + hook + " can produce repeated allocations/console noise every frame.",
                "Guard diagnostics with a condition, remove from hot path, or throttle samples.");
            CountRegexFinding(scan, lineStarts, body, bodyOffset, @"\.(?:Where|Select|OrderBy|ThenBy|Any|All|FirstOrDefault|ToList)\s*\(", hook,
                "hot-path-linq", "info", "heuristic",
                "LINQ pipeline inside " + hook + " may allocate enumerators/delegates per frame.",
                "Prefer a simple cached loop or reuse a preallocated collection in update loops.");
            CountRegexFinding(scan, lineStarts, body, bodyOffset, @"\bnew\s+(?:[A-Za-z_]\w*\.)*(?:List|Dictionary|HashSet|StringBuilder)\s*[<(]", hook,
                "hot-path-allocation", "info", "heuristic",
                "Object allocation pattern inside " + hook + " can create per-frame garbage.",
                "Reuse a field collection/buffer or allocate only on state changes.");
        }

        private static void ScanPatterns(FileScan scan, string sanitized, int[] lineStarts, string source)
        {
            CountRegexFinding(scan, lineStarts, sanitized, 0, @"\basync\s+void\s+([A-Za-z_]\w*)\s*\(", null,
                "async-void", "warning", "structural",
                "async void method has no awaitable completion and exceptions may escape to Unity's unhandled context.",
                "Return Task/UniTask where possible, or wrap async bodies in try/catch and ensure Unity lifecycle/cancellation safety.", 4);
            CountRegexFinding(scan, lineStarts, sanitized, 0, @"\bGetComponent(?:InChildren|InParent)?\s*(?:<[^>]+>)?\s*\(\s*\)\s*\.", null,
                "unchecked-getcomponent-dereference", "warning", "heuristic",
                "Direct member access on a GetComponent result without a null/TryGetComponent check can throw NullReferenceException.",
                "Use TryGetComponent<T>(out var c) and validate c != null before dereferencing.", 3);
            foreach(Match m in Regex.Matches(sanitized, @"(?:\.tag\s*==|==\s*[A-Za-z_]\w*\.tag\b|\btag\s*==)"))
            {
                AddFinding(scan, lineStarts, m.Index, "tag-string-comparison", "info", "heuristic",
                    "String comparison against .tag may allocate/throw for undefined tags.",
                    "Use CompareTag(\"...\") and define the tag in Tag Manager.", "tag", 2);
            }
            int coroutines = Regex.Matches(sanitized, @"\bIEnumerator\s+[A-Za-z_]\w*\s*\(").Count;
            int yields = Regex.Matches(sanitized, @"\byield\s+return\b").Count;
            int coroutineStarts = Regex.Matches(sanitized, @"\bStartCoroutine\s*\(").Count;
            if(coroutineStarts > 0 && coroutines == 0 && yields == 0)
                AddFinding(scan, lineStarts, sanitized.IndexOf("StartCoroutine", StringComparison.Ordinal), "coroutine-unresolved", "info", "heuristic",
                    "StartCoroutine is called but no IEnumerator/yield method was found in this file (it may live in another file or nested type).",
                    "Verify the coroutine method exists, is IEnumerator, and stop/cancel it when the owner is disabled/destroyed.", "StartCoroutine", 2);
            int linq = Regex.Matches(sanitized, @"\.(?:Where|Select|OrderBy|Any|All|ToList)\s*\(").Count;
            if(linq > 0)
                AddFinding(scan, lineStarts, sanitized.IndexOf(".Where", StringComparison.Ordinal), "linq-usage", "info", "heuristic",
                    "LINQ usage found (" + linq + " call pattern(s)); allocations may matter on hot paths or large collections.",
                    "Keep LINQ outside per-frame paths or use explicit loops with cached collections where profiling shows allocations.", "LINQ", 2);
            if(Regex.IsMatch(sanitized, @"\bInstantiate\s*\(") && !Regex.IsMatch(sanitized, @"\bDestroy\s*\("))
                AddFinding(scan, lineStarts, sanitized.IndexOf("Instantiate", StringComparison.Ordinal), "instantiate-without-destroy", "info", "heuristic",
                    "Instantiate is used in this file without a Destroy call here; lifetime/ownership may be managed elsewhere.",
                    "Confirm instanced objects have a bounded lifetime/cleanup owner and pooling when spawned repeatedly.", "Instantiate", 2);
            int destroyCalls = Regex.Matches(sanitized, @"\bDestroy\s*\(").Count;
            if(destroyCalls > 0 && scan.hooks.Contains("OnDestroy") == false)
                AddFinding(scan, lineStarts, sanitized.IndexOf("Destroy", StringComparison.Ordinal), "destroy-without-ondestroy", "info", "heuristic",
                    "Destroy is called but no OnDestroy hook was found in this file; resource cleanup may be missing.",
                    "Check subscriptions, coroutines and created objects are cleaned up on disable/destroy.", "Destroy", 2);
            int findCalls = Regex.Matches(sanitized, @"\b(?:FindObjectOfType|FindAnyObjectByType|FindFirstObjectByType|FindObjectsOfType|FindObjectsByType|GameObject\.Find)\s*\(").Count;
            if(findCalls > 0)
                AddFinding(scan, lineStarts, sanitized.IndexOf("Find", StringComparison.Ordinal), "scene-find-usage", "info", "heuristic",
                    "Scene/object find pattern(s) found (" + findCalls + "); repeated calls can be costly and fragile across scene renames.",
                    "Inject or serialize references, resolve once in setup, and validate null when scenes change.", "Find", 2);
        }

        private static void CountRegexFinding(FileScan scan, int[] lineStarts, string text, int offset, string regex, string hook,
            string code, string severity, string level, string message, string alternative, int cap = 2)
        {
            int count = 0;
            foreach(Match m in Regex.Matches(text, regex))
            {
                if(count >= cap) break;
                AddFinding(scan, lineStarts, offset + m.Index, code, severity, level,
                    (hook != null ? "[" + hook + "] " : "") + message, alternative, hook ?? code, 2);
                count++;
            }
        }

        private static void AddFinding(FileScan scan, int[] lineStarts, int indexOrLine, string code, string severity, string level,
            string message, string alternative, string symbol, int lineHint = 1)
        {
            if(scan.findings.Count >= MaxPerFileFindings) return;
            int line = lineStarts != null ? LineAt(lineStarts, Math.Max(0, Math.Min(indexOrLine, scan.sanitized != null ? scan.sanitized.Length : 0))) : Math.Max(1, indexOrLine);
            if(line <= 1 && lineHint > 1) line = lineHint;
            string concept, explanation, verification;
            Teaching(code, out concept, out explanation, out verification);
            scan.findings.Add(new Finding {
                file = scan.path, code = code, severity = severity, analysisLevel = level, message = message,
                alternative = alternative ?? "", symbol = symbol ?? "", line = line,
                concept = concept, explanation = explanation, verification = verification
            });
        }

        public static void Teaching(string code, out string concept, out string explanation, out string verification)
        {
            switch(code ?? "")
            {
                case "serialized-reference-uninitialized":
                    concept = "Serialized dependency wiring"; explanation = "Inspector-assigned references are null until wired in scene/prefab data; runtime code must fail safely."; verification = "Run the scene and assert missing required references are handled or reported clearly."; break;
                case "async-void":
                    concept = "Asynchronous lifecycle control"; explanation = "async void exceptions cannot be awaited or caught by callers and complicate scene teardown."; verification = "Exercise completion, cancellation and failure paths under Play Mode and confirm no orphaned work."; break;
                case "hot-path-component-lookup":
                    concept = "Frame-loop allocations and lookups"; explanation = "Repeated component searches in per-frame callbacks add avoidable work and hide dependencies."; verification = "Compare Profiler frames before/after caching and keep behavior checks identical."; break;
                case "hot-path-camera-main":
                    concept = "Global scene lookup cost"; explanation = "Camera.main performs tag lookup; per-frame repeated calls are usually wasted work."; verification = "Verify cached camera remains valid through scene/state changes using observed frame behavior."; break;
                case "hot-path-debug-log":
                    concept = "Runtime diagnostics cost"; explanation = "Per-frame logging allocates and floods output; use it for development evidence sparingly."; verification = "Confirm gameplay result with logging disabled and targeted logs only around repro."; break;
                case "hot-path-allocation":
                    concept = "Managed allocation discipline"; explanation = "Frequent allocations in frame callbacks can trigger GC spikes and inconsistent feel."; verification = "Use Profiler samples plus repeatable input run to check frame pacing and GC spikes."; break;
                case "tag-string-comparison":
                    concept = "Stable identity checks"; explanation = "String tag comparisons are brittle and costlier than explicit component/state checks."; verification = "Test the gameplay branch with renamed tags and multiple objects in disposable practice scene."; break;
                case "linq-usage":
                    concept = "Readable vs hot-path data processing"; explanation = "LINQ can clarify one-time setup but adds allocation/lookup overhead in repeated loops."; verification = "Measure the affected loop and keep behavior parity with a simple stored collection."; break;
                case "unused-script-candidate":
                    concept = "Asset/scene reference awareness"; explanation = "Unreferenced source text is only a candidate; scene, prefab, Inspector or reflection wiring is not scanned."; verification = "Search scenes/prefabs and AddComponent/reflection usage before any deletion decision."; break;
                case "unchecked-getcomponent-dereference":
                    concept = "Null-safe component contracts"; explanation = "GetComponent may return null when setup differs from the expected hierarchy."; verification = "Create a negative fixture without the component and verify clear failure or graceful fallback."; break;
                case "coroutine-unresolved":
                    concept = "Coroutine lifetime and cancellation"; explanation = "Coroutine results/handles can outlive objects or silently stop on disable/destroy."; verification = "Test completion, disable and scene teardown paths in Play Mode."; break;
                case "instantiate-without-destroy":
                    concept = "Lifetime ownership"; explanation = "Instanced objects accumulate unless ownership and cleanup are explicit."; verification = "Run the spawn/repeat path and confirm bounded object count after cleanup."; break;
                case "destroy-without-ondestroy":
                    concept = "Cleanup invariants"; explanation = "Owned resources may leak when destruction paths are not symmetric."; verification = "Repeat enter/exit and destroy paths while checking owned objects and state reset."; break;
                default:
                    concept = "Heuristic structural review"; explanation = "This is a local structural reminder, not compiler proof or a runtime verdict."; verification = "Confirm the behavior with a focused play-mode check and relevant Unity diagnostics before changing code."; break;
            }
        }
        private static Finding MakeFinding(string file, FileScan scan, string code, string severity, string level, string message,
            string alternative, string symbol, int line)
        {
            string concept, explanation, verification;
            Teaching(code, out concept, out explanation, out verification);
            return new Finding {file = file, code = code, severity = severity, analysisLevel = level, message = message,
                alternative = alternative ?? "", symbol = symbol ?? "", line = line,
                concept = concept, explanation = explanation, verification = verification};
        }

        private static string StripCommentsAndStrings(string source, out bool unterminated)
        {
            unterminated = false;
            var chars = source.ToCharArray();
            int n = chars.Length, i = 0;
            bool inLine = false, inBlock = false, inString = false, inVerbatim = false, inChar = false;
            while(i < n)
            {
                char c = chars[i];
                if(inLine)
                {
                    if(c == '\n') inLine = false;
                    else chars[i] = ' ';
                    i++; continue;
                }
                if(inBlock)
                {
                    if(c == '*' && i + 1 < n && chars[i + 1] == '/') { chars[i] = ' '; chars[i + 1] = ' '; inBlock = false; i += 2; continue; }
                    if(c != '\n' && c != '\r') chars[i] = ' ';
                    i++; continue;
                }
                if(inString || inVerbatim)
                {
                    if(inVerbatim && c == '"' && i + 1 < n && chars[i + 1] == '"') { chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                    if(!inVerbatim && c == '\\' && i + 1 < n)
                    {
                        if(chars[i] != '\n') chars[i] = ' ';
                        if(i + 1 < n && chars[i + 1] != '\n' && chars[i + 1] != '\r') chars[i + 1] = ' ';
                        i += 2; continue;
                    }
                    bool close = c == '"';
                    if(c != '\n' && c != '\r') chars[i] = ' ';
                    i++;
                    if(close) { inString = false; inVerbatim = false; }
                    continue;
                }
                if(inChar)
                {
                    if(c == '\\' && i + 1 < n) { chars[i] = ' '; if(chars[i + 1] != '\n') chars[i + 1] = ' '; i += 2; continue; }
                    bool close = c == '\'';
                    if(c != '\n' && c != '\r') chars[i] = ' ';
                    i++;
                    if(close) inChar = false;
                    continue;
                }
                if(c == '/' && i + 1 < n && chars[i + 1] == '/') { inLine = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if(c == '/' && i + 1 < n && chars[i + 1] == '*') { inBlock = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if(c == '@' && i + 1 < n && chars[i + 1] == '"') { inVerbatim = true; chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                if((c == '$' || c == '@') && i + 2 < n && ((c == '$' && chars[i + 1] == '@' && chars[i + 2] == '"') || (c == '@' && chars[i + 1] == '$' && chars[i + 2] == '"')))
                { inVerbatim = true; chars[i] = ' '; chars[i + 1] = ' '; chars[i + 2] = ' '; i += 3; continue; }
                if(c == '"') { inString = true; chars[i] = ' '; i++; continue; }
                if(c == '\'') { inChar = true; chars[i] = ' '; i++; continue; }
                i++;
            }
            if(inBlock || inString || inVerbatim || inChar) unterminated = true;
            return new string(chars);
        }

        private static int FindMatchingBrace(string text, int open)
        {
            int depth = 0;
            for(int i = open; i < text.Length; i++)
            {
                if(text[i] == '{') depth++;
                else if(text[i] == '}' && --depth == 0) return i;
            }
            return -1;
        }
        private static int[] BuildLineStarts(string source)
        {
            var starts = new List<int> {0};
            for(int i = 0; i < source.Length; i++) if(source[i] == '\n') starts.Add(i + 1);
            return starts.ToArray();
        }
        private static int LineAt(int[] starts, int index)
        {
            int lo = 0, hi = starts.Length - 1;
            while(lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if(starts[mid] <= index) { lo = mid + 1; }
                else hi = mid - 1;
            }
            return Mathf.Max(1, hi + 1);
        }

        // Additive M02 semantic/source-index surface. Existing Capture/Report
        // schema ("tutor-code-analysis-1") and heuristic behavior are unchanged.
        public const string SourceIndexSchema = TutorSourceIndex.Schema;
        private static readonly object SourceIndexGate = new object();
        private static TutorSourceChangeTracker _sourceIndexTracker;
        private static string _sourceIndexRoot;

        public static SourceIndexReport AnalyzeSourceIndex(string relativePath, string source)
        {
            return AnalyzeSourceIndex(relativePath, source, null);
        }

        public static SourceIndexReport AnalyzeSourceIndex(string relativePath, string source, SourceIndexCompilerContext compilerContext)
        {
            string path = string.IsNullOrEmpty(relativePath) ? "Source.cs" : relativePath.Replace('\\', '/');
            var parsed = TutorSourceSyntax.Parse(path, source ?? "");
            var entries = new List<SourceTrackedEntry> {
                new SourceTrackedEntry {
                    Path = path, FullPath = path, Sha256 = parsed.Sha256, Bytes = parsed.Bytes,
                    Lines = parsed.Lines, Parse = parsed, Source = source ?? ""
                }
            };
            var baseReport = TutorSourceIndexBuilder.Build(entries, 1, new List<SourceIndexChange>(), 0, new List<string>());
            var report = TutorSourceIndexCompiler.Apply(baseReport, entries, compilerContext, new TutorSourceIndexCompilerCache());
            report.version = LocalBridge.Version;
            return report;
        }

        public static SourceIndexReport CaptureSourceIndex(string filter = "", bool refresh = true)
        {
            return CaptureSourceIndex(filter, refresh, CreateUnityCompilerContext());
        }

        public static SourceIndexReport CaptureSourceIndex(string filter, bool refresh, SourceIndexCompilerContext compilerContext)
        {
            lock(SourceIndexGate)
            {
                var tracker = EnsureSourceIndexTracker();
                if(refresh) tracker.Refresh();
                return tracker.Capture(filter, LocalBridge.Version, compilerContext);
            }
        }

        // Builds an explicit compilation context from the active Unity
        // compilation pipeline (assemblies, source files, metadata references
        // and defines). Reflection keeps this module portable and lets all
        // callers fall back cleanly when the pipeline is unavailable.
        public static SourceIndexCompilerContext CreateUnityCompilerContext()
        {
            try
            {
                string dataPath = Application.dataPath;
                if(string.IsNullOrEmpty(dataPath)) return null;
                string dataRoot = dataPath.Replace('\\', '/').TrimEnd('/');
                Type pipelineType = FindLoadedType("UnityEditor.Compilation.CompilationPipeline");
                if(pipelineType == null) return null;
                var getAssemblies = pipelineType.GetMethod("GetAssemblies", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if(getAssemblies == null) return null;
                var assemblies = getAssemblies.Invoke(null, null) as System.Collections.IEnumerable;
                if(assemblies == null) return null;

                var sourceSet = new HashSet<string>(StringComparer.Ordinal);
                var referenceSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var defineSet = new HashSet<string>(StringComparer.Ordinal);
                Type appType = FindLoadedType("UnityEditor.EditorApplication");
                var contentsProp = appType != null ? appType.GetProperty("applicationContentsPath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) : null;
                string contents = contentsProp != null ? Convert.ToString(contentsProp.GetValue(null, null), CultureInfo.InvariantCulture) : "";
                string contentRoot = string.IsNullOrEmpty(contents) ? "" : contents.Replace('\\', '/').TrimEnd('/');
                foreach(var assembly in assemblies)
                {
                    if(assembly == null) continue;
                    var sourceFiles = ReflectionMember(assembly, "sourceFiles") as System.Collections.IEnumerable;
                    if(sourceFiles != null)
                    {
                        foreach(var sf in sourceFiles)
                        {
                            string full = Convert.ToString(sf, CultureInfo.InvariantCulture);
                            if(string.IsNullOrEmpty(full)) continue;
                            full = full.Replace('\\', '/');
                            if(full.StartsWith(dataRoot + "/", StringComparison.OrdinalIgnoreCase))
                            {
                                string display = "Assets/" + full.Substring(dataRoot.Length + 1);
                                if(sourceSet.Count < 2048) sourceSet.Add(display);
                            }
                        }
                    }
                    var defines = ReflectionMember(assembly, "defines") as System.Collections.IEnumerable;
                    if(defines != null)
                    {
                        foreach(var d in defines)
                        {
                            string text = Convert.ToString(d, CultureInfo.InvariantCulture);
                            if(!string.IsNullOrWhiteSpace(text) && defineSet.Count < 256) defineSet.Add(text.Trim());
                        }
                    }
                    CollectReferences(assembly, "compiledAssemblyReferences", contentRoot, referenceSet);
                    CollectReferences(assembly, "assemblyReferences", contentRoot, referenceSet);
                }
                if(sourceSet.Count == 0) return null;

                string roslynDir = Environment.GetEnvironmentVariable("TUTOR_ROSLYN_DIR");
                if(string.IsNullOrEmpty(roslynDir) && !string.IsNullOrEmpty(contentRoot))
                {
                    // Prefer the Mono-compatible Roslyn assemblies bundled with the
                    // Editor runtime. DotNetSdkRoslyn is kept as a portable fallback.
                    string mono = contentRoot + "/MonoBleedingEdge/lib/mono/4.5";
                    string sdk = contentRoot + "/DotNetSdkRoslyn";
                    if(File.Exists(mono + "/Microsoft.CodeAnalysis.dll") && File.Exists(mono + "/Microsoft.CodeAnalysis.CSharp.dll"))
                        roslynDir = mono;
                    else if(Directory.Exists(sdk)) roslynDir = sdk;
                }
                // Common framework/engine reference files for editor scripts.
                AddIfExists(referenceSet, contentRoot + "/NetStandard/ref/2.1.0/netstandard.dll");
                AddIfExists(referenceSet, contentRoot + "/Managed/UnityEngine/UnityEngine.CoreModule.dll");
                AddIfExists(referenceSet, contentRoot + "/Managed/UnityEngine/UnityEditor.CoreModule.dll");
                AddIfExists(referenceSet, contentRoot + "/Managed/UnityEngine/UnityEditor.dll");
                var unit = new SourceIndexCompilationUnit {
                    name = "Unity.IndexedSources",
                    sourceFiles = sourceSet.OrderBy(s => s, StringComparer.Ordinal).Take(TutorSourceIndex.MaxFiles).ToArray(),
                    metadataReferences = referenceSet.OrderBy(s => s, StringComparer.Ordinal).Take(512).ToArray(),
                    preprocessorSymbols = defineSet.OrderBy(s => s, StringComparer.Ordinal).ToArray()
                };
                var context = new SourceIndexCompilerContext {
                    units = new[] { unit }, roslynDirectory = roslynDir ?? "", allowLoadedAssemblies = true
                };
                return context;
            }
            catch
            {
                return null;
            }
        }

        private static Type FindLoadedType(string fullName)
        {
            try
            {
                var t = Type.GetType(fullName + ", UnityEditor.CoreModule") ?? Type.GetType(fullName + ", UnityEditor");
                if(t != null) return t;
                foreach(var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        t = asm.GetType(fullName, false);
                        if(t != null) return t;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private static object ReflectionMember(object target, string name)
        {
            if(target == null) return null;
            try
            {
                var type = target.GetType();
                var prop = type.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if(prop != null) return prop.GetValue(target, null);
                var field = type.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if(field != null) return field.GetValue(target);
            }
            catch { }
            return null;
        }

        private static void CollectReferences(object assembly, string memberName, string contentRoot, HashSet<string> referenceSet)
        {
            var items = ReflectionMember(assembly, memberName) as System.Collections.IEnumerable;
            if(items == null) return;
            foreach(var item in items)
            {
                string raw = Convert.ToString(item, CultureInfo.InvariantCulture);
                if(string.IsNullOrWhiteSpace(raw)) continue;
                raw = raw.Trim().Trim('"');
                string candidate = raw.Replace('\\', '/');
                if(File.Exists(candidate)) { if(referenceSet.Count < 512) referenceSet.Add(Path.GetFullPath(candidate)); continue; }
                if(!string.IsNullOrEmpty(contentRoot))
                {
                    string file = Path.GetFileName(candidate);
                    string[] dirs = {
                        contentRoot + "/Managed", contentRoot + "/Managed/UnityEngine",
                        contentRoot + "/NetStandard/ref/2.1.0", contentRoot + "/NetStandard/compat/2.1.0/shims/netfx",
                        contentRoot + "/NetStandard/compat/2.1.0/shims/netstandard", contentRoot + "/NetCoreRuntime"
                    };
                    foreach(var d in dirs)
                    {
                        string probe = d + "/" + file;
                        if(File.Exists(probe)) { if(referenceSet.Count < 512) referenceSet.Add(Path.GetFullPath(probe)); break; }
                    }
                }
            }
        }

        private static void AddIfExists(HashSet<string> set, string path)
        {
            try
            {
                if(set.Count < 512 && File.Exists(path)) set.Add(Path.GetFullPath(path));
            }
            catch { }
        }

        public static SourceIndexChangeBatch RefreshSourceIndex()
        {
            lock(SourceIndexGate)
            {
                return EnsureSourceIndexTracker().Refresh();
            }
        }

        public static void ResetSourceIndex()
        {
            lock(SourceIndexGate)
            {
                if(_sourceIndexTracker != null) _sourceIndexTracker.Reset();
                _sourceIndexTracker = null;
                _sourceIndexRoot = null;
            }
        }

        private static TutorSourceChangeTracker EnsureSourceIndexTracker()
        {
            string root = Application.dataPath;
            string normalized = string.IsNullOrEmpty(root) ? "" : root.Replace('\\', '/').TrimEnd('/');
            if(_sourceIndexTracker == null || !string.Equals(_sourceIndexRoot, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _sourceIndexTracker = new TutorSourceChangeTracker(root, "Assets");
                _sourceIndexRoot = normalized;
            }
            return _sourceIndexTracker;
        }
        private static string[] BuildItems(Report r)
        {
            var items = new List<string> {
                "code.schema=" + Schema, "code.version=" + r.version, "code.mode=" + r.mode,
                "code.readOnly=true;bounded=true;truncated=" + (r.truncated ? "true" : "false"),
                "code.analysisLevels=" + string.Join(",", AnalysisLevels),
                "code.files=" + r.filesScanned + ";bytes=" + r.totalBytes + ";types=" + r.typeCount + ";methods=" + r.methodCount +
                    ";lifecycleHooks=" + r.lifecycleHookCount + ";serializedFields=" + r.serializedFieldCount + ";events=" + r.eventCount,
                "code.findings=" + r.findingCount + ";warnings=" + r.warningCount + ";risks=" + r.riskCount + ";unusedCandidates=" + r.unusedScriptCount
            };
            int count = 0;
            foreach(var f in r.files ?? Array.Empty<FileAnalysis>())
            {
                if(items.Count >= MaxItems) break;
                items.Add("code.file[" + (count++) + "]=" + f.path + ";sha256=" + f.sha256.Substring(0, 12) + ";lines=" + f.lines +
                    ";types=" + f.typeCount + ";hooks=" + string.Join("/", f.lifecycleHooks) + ";findings=" + f.findingCount +
                    ";syntaxBalanced=" + (f.syntaxBalanced ? "true" : "false"));
            }
            int fi = 0;
            foreach(var x in r.findings ?? Array.Empty<Finding>())
            {
                if(items.Count >= MaxItems - 16) break;
                items.Add("code.finding[" + (fi++) + "]=" + x.severity + "/" + x.analysisLevel + "/" + x.code + "@" + x.file + ":" + x.line +
                    ";symbol=" + x.symbol + ";message=" + x.message + ";alternative=" + x.alternative +
                    ";concept=" + x.concept + ";explanation=" + x.explanation + ";verification=" + x.verification);
            }
            foreach(var a in r.alternatives ?? Array.Empty<string>())
                if(items.Count < MaxItems - 8) items.Add("code.alternative=" + a);
            foreach(var l in r.limitations ?? Array.Empty<string>())
                if(items.Count < MaxItems) items.Add("code.limitation=" + l);
            return items.ToArray();
        }
    }
}
