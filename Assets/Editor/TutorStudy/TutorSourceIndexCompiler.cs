using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace TutorStudy
{
    // Optional compiler-validation layer. It deliberately has no compile-time
    // reference to Microsoft.CodeAnalysis: Roslyn is discovered and invoked by
    // reflection, and any unavailability or failure falls back to the source
    // index with an explicit reason. All facts cached here are plain data.
    internal sealed class TutorSourceIndexCompilerCache
    {
        public const int MaxTrees = 512;
        public const int MaxUnits = 64;
        internal readonly Dictionary<string, object> Trees = new Dictionary<string, object>(StringComparer.Ordinal);
        internal readonly Dictionary<string, CompiledUnitFacts> Units = new Dictionary<string, CompiledUnitFacts>(StringComparer.Ordinal);

        public void Reset()
        {
            Trees.Clear();
            Units.Clear();
        }

        internal void Bound()
        {
            if(Trees.Count > MaxTrees) Trees.Clear();
            if(Units.Count > MaxUnits) Units.Clear();
        }
    }

    internal sealed class CompilerOccurrence
    {
        public string file = "", enclosingType = "", enclosingMember = "", name = "", symbolKind = "";
        public string targetType = "", targetMember = "", targetDisplay = "", status = "";
        public int line, column;
        public bool external;
    }

    internal sealed class CompilerTypeFact
    {
        public string fullName = "", file = "", baseClass = "", baseDisplay = "";
        public string[] interfaces = Array.Empty<string>();
        public int arity, line;
        public bool baseResolved, unityBehaviour, isError;
    }

    internal sealed class CompiledUnitFacts
    {
        public string fingerprint = "", error = "";
        public int treeCount, treesParsed, missingReferences, errorCount, warningCount;
        public bool truncated;
        public string[] filesCovered = Array.Empty<string>();
        public string[] diagnostics = Array.Empty<string>();
        public CompilerOccurrence[] occurrences = Array.Empty<CompilerOccurrence>();
        public CompilerTypeFact[] types = Array.Empty<CompilerTypeFact>();
    }

    internal static class TutorSourceIndexCompiler
    {
        private static readonly HashSet<string> UnityBehaviourNames = new HashSet<string>(StringComparer.Ordinal) {
            "MonoBehaviour", "StateMachineBehaviour", "NetworkBehaviour"
        };

        public static string ContextKey(SourceIndexCompilerContext context)
        {
            if(context == null) return "<none>";
            var b = new StringBuilder();
            b.Append(context.roslynDirectory ?? "").Append('|').Append(context.allowLoadedAssemblies ? '1' : '0');
            b.Append('|').Append(Math.Max(1, context.maxDiagnostics)).Append('|').Append(Math.Max(1, context.maxCompilerOccurrences));
            b.Append('|').Append(Math.Max(1, context.maxCompilationUnits)).Append('|').Append(Math.Max(1, context.maxMetadataReferences));
            foreach(var p in context.probeDirectories ?? Array.Empty<string>()) b.Append("|p:").Append(p ?? "");
            foreach(var u in context.units ?? Array.Empty<SourceIndexCompilationUnit>())
            {
                if(u == null) continue;
                b.Append("|u:").Append(u.name ?? "");
                foreach(var f in u.sourceFiles ?? Array.Empty<string>()) b.Append("|f:").Append(f ?? "");
                foreach(var r in u.metadataReferences ?? Array.Empty<string>())
                {
                    b.Append("|r:").Append(r ?? "");
                    try
                    {
                        var fi = new FileInfo(r);
                        if(fi.Exists) b.Append(':').Append(fi.Length).Append(':').Append(fi.LastWriteTimeUtc.Ticks);
                    }
                    catch { }
                }
                foreach(var s in u.preprocessorSymbols ?? Array.Empty<string>()) b.Append("|s:").Append(s ?? "");
            }
            return b.ToString();
        }

        public static SourceIndexReport Apply(SourceIndexReport baseReport, IEnumerable<SourceTrackedEntry> entries,
            SourceIndexCompilerContext context, TutorSourceIndexCompilerCache cache)
        {
            var report = CloneReport(baseReport);
            ResetCompilerFields(report, "source-index");
            report.compilerFilesTotal = report.filesIndexed;
            if(context == null)
            {
                return Fallback(report, "No compiler context supplied; source-only name resolution is active.", false, "");
            }
            RoslynHost host;
            string loadReason;
            if(!RoslynHost.TryLoad(context, out host, out loadReason))
                return Fallback(report, loadReason, false, "");

            report.compilerAvailable = true;
            report.compilerVersion = host.Version;
            report.compilerLocation = host.Location;
            var entryMap = new Dictionary<string, SourceTrackedEntry>(StringComparer.Ordinal);
            foreach(var e in entries) if(e != null && !string.IsNullOrEmpty(e.Path)) entryMap[e.Path] = e;
            var units = context.units ?? Array.Empty<SourceIndexCompilationUnit>();
            int unitCap = Math.Max(1, Math.Min(256, context.maxCompilationUnits));
            var covered = new HashSet<string>(StringComparer.Ordinal);
            var allOccurrences = new List<CompilerOccurrence>();
            var allTypes = new List<CompilerTypeFact>();
            var diagnostics = new List<string>();
            int compiled = 0, failed = 0, truncatedTrees = 0, errors = 0, warnings = 0, missing = 0;
            bool anyTruncated = false;
            int maxDiag = Math.Max(1, Math.Min(128, context.maxDiagnostics));
            if(cache == null) cache = new TutorSourceIndexCompilerCache();

            for(int ui = 0; ui < units.Length && ui < unitCap; ui++)
            {
                var unit = units[ui];
                if(unit == null) continue;
                var files = new List<SourceTrackedEntry>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach(var path in unit.sourceFiles ?? Array.Empty<string>())
                {
                    SourceTrackedEntry e;
                    if(string.IsNullOrEmpty(path) || !entryMap.TryGetValue(path.Replace('\\', '/'), out e) || !seen.Add(e.Path)) continue;
                    files.Add(e);
                }
                if(files.Count == 0) continue;
                files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
                string fp = UnitFingerprint(host, unit, files, context.maxCompilerOccurrences);
                CompiledUnitFacts facts;
                bool reused = cache.Units.TryGetValue(fp, out facts) && facts != null;
                if(reused)
                {
                    report.compilerUnitsReused++;
                    report.compilerSyntaxTreesReused += facts.treeCount;
                }
                else
                {
                    bool treesReused = false;
                    facts = host.CompileUnit(unit, files, Math.Max(1, context.maxCompilerOccurrences), cache, out treesReused);
                    if(facts.error.Length > 0)
                    {
                        failed++;
                        report.compilerUnitsFailed++;
                        if(diagnostics.Count < maxDiag) diagnostics.Add("unit " + SafeName(unit.name) + ": " + facts.error);
                        continue;
                    }
                    compiled++;
                    report.compilerUnitsCompiled++;
                    report.compilerSyntaxTreesParsed += facts.treesParsed;
                    report.compilerSyntaxTreesReused += Math.Max(0, facts.treeCount - facts.treesParsed);
                    cache.Units[fp] = facts;
                    cache.Bound();
                    if(facts.truncated) anyTruncated = true;
                }
                foreach(var f in facts.filesCovered) covered.Add(f);
                foreach(var o in facts.occurrences) if(allOccurrences.Count < 100000) allOccurrences.Add(o);
                foreach(var t in facts.types) if(allTypes.Count < 20000) allTypes.Add(t);
                errors += facts.errorCount; warnings += facts.warningCount; missing += facts.missingReferences;
                foreach(var d in facts.diagnostics)
                    if(diagnostics.Count < maxDiag) diagnostics.Add(SafeName(unit.name) + ": " + d);
                if(facts.truncated) truncatedTrees++;
            }

            report.compilerRunCount++;
            report.compilerFilesCovered = covered.Count;
            report.compilerFilesTotal = Math.Max(1, report.filesIndexed);
            report.compilerErrorCount = errors;
            report.compilerWarningCount = warnings;
            report.compilerMissingReferenceCount = missing;
            report.compilerDiagnosticCount = diagnostics.Count;
            report.compilerDiagnostics = diagnostics.ToArray();
            report.truncated = report.truncated || anyTruncated;

            if(compiled == 0)
            {
                string reason = "Compiler produced no facts for indexed source files (units failed=" + failed + ").";
                report.compilerAvailable = true;
                return Fallback(report, reason, true, host.Version, host.Location);
            }

            report.semanticBackend = "roslyn-compiler";
            report.fallback = false;
            report.fallbackReason = "";
            report.provenance = new[] {
                "source-index: deterministic source-only pass (schema=" + report.schema + ")",
                "roslyn-compiler: Microsoft.CodeAnalysis " + host.Version +
                    "; units compiled/reused/failed=" + report.compilerUnitsCompiled + "/" + report.compilerUnitsReused + "/" + report.compilerUnitsFailed
            };

            var indexedTypes = new Dictionary<string, SourceIndexType>(StringComparer.Ordinal);
            foreach(var t in report.types) if(t != null) indexedTypes[t.fullName + "|" + t.arity] = t;
            var typesByName = new Dictionary<string, List<CompilerTypeFact>>(StringComparer.Ordinal);
            foreach(var fact in allTypes)
            {
                if(string.IsNullOrEmpty(fact.fullName)) continue;
                if(!typesByName.TryGetValue(fact.fullName, out var list))
                {
                    list = new List<CompilerTypeFact>();
                    typesByName[fact.fullName] = list;
                }
                if(!list.Any(x => x.fullName == fact.fullName && x.arity == fact.arity)) list.Add(fact);
            }
            var occurrencesByLine = new Dictionary<string, List<CompilerOccurrence>>(StringComparer.Ordinal);
            foreach(var o in allOccurrences)
            {
                string key = o.file + "|" + o.line;
                List<CompilerOccurrence> list;
                if(!occurrencesByLine.TryGetValue(key, out list))
                {
                    list = new List<CompilerOccurrence>();
                    occurrencesByLine[key] = list;
                }
                if(list.Count < 64) list.Add(o);
            }

            int validated = 0, upgraded = 0, external = 0, conflicts = 0, ambiguous = 0, unresolved = 0;
            foreach(var r in report.references)
            {
                if(r == null) continue;
                r.compilerVerified = false;
                r.compilerTarget = "";
                r.compilerKind = "";
                bool isCovered = covered.Contains(r.file);
                List<CompilerOccurrence> candidates;
                occurrencesByLine.TryGetValue(r.file + "|" + r.line, out candidates);
                CompilerOccurrence best = null;
                int bestScore = -1;
                if(candidates != null)
                {
                    foreach(var o in candidates)
                    {
                        int score = MatchScore(r, o);
                        if(score > bestScore) { bestScore = score; best = o; }
                    }
                }
                if(best == null || bestScore <= 0)
                {
                    r.compilerStatus = isCovered ? "not-observed" : "not-covered";
                    if(r.resolved) validated += 0;
                    continue;
                }
                r.compilerTarget = best.targetDisplay ?? "";
                r.compilerKind = best.symbolKind ?? "";
                if(best.status == "ambiguous")
                {
                    r.compilerStatus = "ambiguous";
                    r.provenance = "source-index+roslyn-compiler";
                    ambiguous++;
                    if(r.resolved) { }
                    continue;
                }
                if(best.status == "unresolved" || string.IsNullOrEmpty(best.targetType))
                {
                    r.compilerStatus = "unresolved";
                    r.provenance = "source-index+roslyn-compiler";
                    unresolved++;
                    continue;
                }
                if(r.resolved)
                {
                    bool matchesTarget = r.toMember.Length > 0
                        ? (best.targetType == r.toType && (best.targetMember == r.toMember || best.name == r.toMember))
                        : (best.targetType == r.toType && (best.targetMember.Length == 0 || r.target == best.name || r.target == r.toType));
                    if(matchesTarget)
                    {
                        r.compilerVerified = true;
                        r.compilerStatus = "verified";
                        r.provenance = "source-index+roslyn-compiler";
                        validated++;
                    }
                    else
                    {
                        r.compilerStatus = "conflict";
                        r.provenance = "source-index+roslyn-compiler";
                        conflicts++;
                    }
                }
                else
                {
                    // Compiler semantic evidence upgrades an unresolved source
                    // occurrence without discarding the original source pass.
                    r.toType = best.targetType;
                    r.toMember = best.targetMember;
                    r.target = string.IsNullOrEmpty(best.targetDisplay) ? best.targetType : best.targetDisplay;
                    r.confidence = "compiler";
                    r.resolved = true;
                    r.provenance = "roslyn-compiler";
                    r.compilerVerified = true;
                    r.crossFile = IsCrossFile(report.types, best.targetType, r.file);
                    SourceIndexType sourceType, targetType;
                    if(indexedTypes.TryGetValue(r.fromType + "|" + ArityOf(report.types, r.fromType), out sourceType) &&
                        indexedTypes.TryGetValue(best.targetType + "|" + ArityOf(report.types, best.targetType), out targetType) &&
                        sourceType != targetType)
                    {
                        if(!sourceType.dependsOn.Contains(targetType.fullName)) sourceType.dependsOn = AppendSorted(sourceType.dependsOn, targetType.fullName);
                        if(!targetType.referencedBy.Contains(sourceType.fullName)) targetType.referencedBy = AppendSorted(targetType.referencedBy, sourceType.fullName);
                        upgraded++;
                        r.compilerStatus = "upgraded";
                    }
                    else
                    {
                        external++;
                        r.compilerStatus = "external";
                    }
                }
            }

            int typeVerified = 0, typeConflicts = 0;
            var targetTypeByKey = new Dictionary<string, SourceIndexType>(StringComparer.Ordinal);
            foreach(var t in report.types) if(t != null) targetTypeByKey[t.fullName + "|" + t.arity] = t;
            foreach(var t in report.types)
            {
                if(t == null) continue;
                t.compilerVerified = false;
                t.compilerUnityBehaviourKnown = false;
                t.compilerUnityBehaviour = false;
                t.compilerBaseClass = "";
                t.compilerInterfaces = Array.Empty<string>();
                CompilerTypeFact fact = null;
                bool found = false;
                foreach(var f in allTypes)
                {
                    if(f.fullName == t.fullName && f.arity == t.arity) { fact = f; found = true; break; }
                }
                if(!found)
                {
                    if(typesByName.TryGetValue(t.fullName, out var matches) && matches.Count > 0)
                    {
                        fact = matches[0]; found = true;
                    }
                    else
                    {
                        t.compilerStatus = t.sourceFiles.Any(covered.Contains) ? "not-observed" : "not-covered";
                        continue;
                    }
                }
                if(fact.isError)
                {
                    t.compilerStatus = "conflict";
                    typeConflicts++;
                    continue;
                }
                t.compilerVerified = true;
                t.compilerBaseClass = fact.baseClass ?? "";
                t.compilerInterfaces = fact.interfaces ?? Array.Empty<string>();
                t.compilerUnityBehaviourKnown = true;
                t.compilerUnityBehaviour = fact.unityBehaviour;
                if(fact.baseResolved && !string.IsNullOrEmpty(fact.baseClass))
                {
                    bool sourceHasBase = !string.IsNullOrEmpty(t.baseClass);
                    if(sourceHasBase && !SameTypeName(t.baseClass, fact.baseClass))
                    {
                        t.compilerStatus = "conflict";
                        typeConflicts++;
                    }
                    else
                    {
                        t.compilerStatus = "verified";
                        typeVerified++;
                    }
                }
                else
                {
                    t.compilerStatus = "verified";
                    typeVerified++;
                }
                // Compiler evidence is authoritative for Unity behaviour.
                t.isUnityBehaviour = fact.unityBehaviour;
            }

            report.compilerValidatedReferenceCount = validated;
            report.compilerUpgradedReferenceCount = upgraded;
            report.compilerExternalReferenceCount = external;
            report.compilerConflictCount = conflicts;
            report.compilerAmbiguousReferenceCount = ambiguous;
            report.compilerUnresolvedReferenceCount = unresolved;
            report.compilerTypeVerifiedCount = typeVerified;
            report.compilerTypeConflictCount = typeConflicts;

            int resolvedCount = 0, unresolvedCount = 0, crossCount = 0;
            foreach(var r in report.references)
            {
                if(r == null) continue;
                if(r.resolved && !string.IsNullOrEmpty(r.toType))
                    r.crossFile = IsCrossFile(report.types, r.toType, r.file);
                if(r.resolved) resolvedCount++; else unresolvedCount++;
                if(r.resolved && r.crossFile) crossCount++;
            }
            report.referenceCount = report.references.Length;
            report.resolvedReferenceCount = resolvedCount;
            report.unresolvedReferenceCount = unresolvedCount;
            report.crossFileReferenceCount = crossCount;

            report.semanticStatus = errors == 0 && failed == 0 && !anyTruncated &&
                report.compilerFilesCovered >= report.compilerFilesTotal ? "compiler-validated" : "compiler-partial";
            if(report.semanticStatus == "compiler-partial") report.truncated = true;
            var limits = new List<string>();
            foreach(var l in report.limitations)
                if(!IsSourceOnlyResolutionLimitation(l)) limits.Add(l);
            limits.Add("Roslyn compiler validation ran for " + report.compilerFilesCovered + "/" + report.compilerFilesTotal +
                " indexed file(s) in " + report.compilerUnitsCompiled + " compiled and " + report.compilerUnitsReused + " reused unit(s); " +
                "compiler diagnostics=" + report.compilerDiagnosticCount + " (errors=" + errors + ", warnings=" + warnings + ").");
            if(report.semanticStatus == "compiler-partial")
                limits.Add("Compiler validation is partial: " + (report.compilerFilesTotal - report.compilerFilesCovered) +
                    " file(s) were not covered, " + errors + " compiler error(s), " + failed + " failed unit(s), or compiled output was bounded/truncated.");
            if(conflicts > 0 || typeConflicts > 0)
                limits.Add("Source-index and compiler resolutions disagreed for " + (conflicts + typeConflicts) +
                    " item(s); source targets were preserved and compiler targets are recorded separately.");
            limits.Add("Compiler evidence covers only the supplied compilation units, metadata references and preprocessor symbols; excluded files, conditional branches and runtime/Unity serialization behavior remain unproven.");
            report.limitations = limits.ToArray();
            report.items = TutorSourceIndexBuilder.BuildItems(report);
            return report;
        }

        private static void ResetCompilerFields(SourceIndexReport report, string sourceProvenance)
        {
            report.semanticBackend = "source-only";
            report.semanticStatus = "fallback";
            report.fallback = true;
            report.fallbackReason = "";
            report.compilerAvailable = false;
            report.compilerVersion = "";
            report.compilerLocation = "";
            report.provenance = new[] { sourceProvenance + ": deterministic source-only pass (schema=" + report.schema + ")" };
            report.compilerRunCount = 0;
            report.compilerUnitsCompiled = report.compilerUnitsReused = report.compilerUnitsFailed = 0;
            report.compilerSyntaxTreesParsed = report.compilerSyntaxTreesReused = 0;
            report.compilerFilesCovered = 0;
            report.compilerFilesTotal = 0;
            report.compilerDiagnosticCount = report.compilerErrorCount = report.compilerWarningCount = report.compilerMissingReferenceCount = 0;
            report.compilerDiagnostics = Array.Empty<string>();
            report.compilerValidatedReferenceCount = report.compilerUpgradedReferenceCount = report.compilerExternalReferenceCount = 0;
            report.compilerConflictCount = report.compilerAmbiguousReferenceCount = report.compilerUnresolvedReferenceCount = 0;
            report.compilerTypeVerifiedCount = report.compilerTypeConflictCount = 0;
            foreach(var r in report.references) if(r != null)
            {
                r.provenance = "source-index";
                r.compilerStatus = "not-observed";
                r.compilerTarget = "";
                r.compilerKind = "";
                r.compilerVerified = false;
            }
            foreach(var t in report.types) if(t != null)
            {
                t.compilerVerified = false;
                t.compilerStatus = "not-observed";
                t.compilerBaseClass = "";
                t.compilerInterfaces = Array.Empty<string>();
                t.compilerUnityBehaviour = false;
                t.compilerUnityBehaviourKnown = false;
            }
        }

        private static SourceIndexReport Fallback(SourceIndexReport report, string reason, bool available, string version, string location = "")
        {
            report.semanticBackend = "source-only";
            report.semanticStatus = "fallback";
            report.fallback = true;
            report.fallbackReason = string.IsNullOrEmpty(reason) ? "Compiler backend unavailable." : reason;
            report.compilerAvailable = available;
            report.compilerVersion = version ?? "";
            report.compilerLocation = location ?? "";
            report.provenance = new[] {
                "source-index: deterministic source-only pass (schema=" + report.schema + ")",
                "compiler-fallback: " + report.fallbackReason
            };
            bool hasFallbackLimit = false;
            var limits = new List<string>();
            foreach(var l in report.limitations)
            {
                limits.Add(l);
                if(l.StartsWith("Compiler fallback:", StringComparison.Ordinal)) hasFallbackLimit = true;
            }
            if(!hasFallbackLimit)
                limits.Add("Compiler fallback: " + report.fallbackReason);
            report.limitations = limits.ToArray();
            report.items = TutorSourceIndexBuilder.BuildItems(report);
            return report;
        }

        private static bool IsSourceOnlyResolutionLimitation(string text)
        {
            return !string.IsNullOrEmpty(text) && text.StartsWith("Source-only name resolution", StringComparison.Ordinal);
        }

        private static string SafeName(string name)
        {
            return string.IsNullOrEmpty(name) ? "(unnamed)" : name.Replace('\r', ' ').Replace('\n', ' ');
        }

        private static bool IsCrossFile(SourceIndexType[] types, string targetType, string file)
        {
            if(string.IsNullOrEmpty(targetType) || types == null) return false;
            foreach(var t in types)
            {
                if(t != null && t.fullName == targetType)
                    return t.sourceFiles != null && t.sourceFiles.Length > 0 && !t.sourceFiles.Contains(file);
            }
            return false;
        }

        private static int ArityOf(SourceIndexType[] types, string fullName)
        {
            if(types != null) foreach(var t in types) if(t != null && t.fullName == fullName) return t.arity;
            return 0;
        }

        private static bool SameTypeName(string a, string b)
        {
            if(string.Equals(a, b, StringComparison.Ordinal)) return true;
            string sa = LastSegment(a), sb = LastSegment(b);
            return string.Equals(sa, sb, StringComparison.Ordinal);
        }

        private static string[] AppendSorted(string[] values, string add)
        {
            var list = new List<string>(values ?? Array.Empty<string>());
            list.Add(add);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }

        private static int MatchScore(SourceIndexReference r, CompilerOccurrence o)
        {
            if(o == null) return -1;
            if(!string.IsNullOrEmpty(o.enclosingType) && o.enclosingType != r.fromType)
            {
                // Nested/global spelling can differ; allow only a matching tail.
                if(!o.enclosingType.EndsWith("." + r.fromType, StringComparison.Ordinal) &&
                   !r.fromType.EndsWith("." + o.enclosingType, StringComparison.Ordinal)) return -1;
            }
            if(!string.IsNullOrEmpty(r.fromMember) && !string.IsNullOrEmpty(o.enclosingMember) &&
                o.enclosingMember != r.fromMember) return -1;
            if(!string.IsNullOrEmpty(r.fromMember) && string.IsNullOrEmpty(o.enclosingMember) &&
                o.symbolKind != "NamedType") return -1;
            string targetLeaf = LastSegment(r.target);
            if(!r.resolved)
            {
                string target = r.target ?? "";
                string leaf = target;
                int dot = leaf.LastIndexOf('.');
                if(dot >= 0) leaf = leaf.Substring(dot + 1);
                leaf = StripGeneric(leaf);
                if(leaf.EndsWith("()", StringComparison.Ordinal)) leaf = leaf.Substring(0, leaf.Length - 2);
                if(o.name == leaf) return 10 + (o.status == "resolved" ? 5 : 0);
                if(!string.IsNullOrEmpty(leaf) && target.EndsWith(o.name, StringComparison.Ordinal)) return 7;
                if(!string.IsNullOrEmpty(o.targetType) && target.EndsWith(o.targetType, StringComparison.Ordinal)) return 6;
                return -1;
            }
            if(r.toMember.Length > 0)
            {
                bool memberMatch = o.name == r.toMember || o.targetMember == r.toMember;
                if(!memberMatch) return -1;
                if(o.targetType == r.toType) return 30;
                if(o.targetMember == r.toMember && o.name == r.toMember) return 12;
                return -1;
            }
            if(o.targetType == r.toType && o.targetMember.Length == 0) return 28;
            if(o.name == targetLeaf || o.name == LastSegment(r.toType)) return 14;
            return -1;
        }

        private static string StripGeneric(string text)
        {
            if(string.IsNullOrEmpty(text)) return "";
            int i = text.IndexOf('<');
            if(i >= 0) text = text.Substring(0, i);
            return text.Trim();
        }

        private static string LastSegment(string text)
        {
            if(string.IsNullOrEmpty(text)) return "";
            text = StripGeneric(text);
            int i = text.LastIndexOf('.');
            return i >= 0 ? text.Substring(i + 1) : text;
        }

        // Deep clone plus recomputation of the new backend item line.
        public static SourceIndexReport CloneReport(SourceIndexReport source)
        {
            if(source == null) return new SourceIndexReport();
            var r = new SourceIndexReport {
                schema = source.schema, version = source.version, generatedUtc = source.generatedUtc,
                mode = source.mode, filter = source.filter, readOnly = source.readOnly, bounded = source.bounded,
                truncated = source.truncated, revision = source.revision, filesIndexed = source.filesIndexed,
                filesSkipped = source.filesSkipped, skippedLarge = source.skippedLarge, skippedBudget = source.skippedBudget,
                filesRehashed = source.filesRehashed, filesStatReused = source.filesStatReused,
                fullContentVerification = source.fullContentVerification,
                totalBytes = source.totalBytes, typeCount = source.typeCount, symbolCount = source.symbolCount,
                memberCount = source.memberCount, methodCount = source.methodCount, fieldCount = source.fieldCount,
                propertyCount = source.propertyCount, eventCount = source.eventCount, lifecycleHookCount = source.lifecycleHookCount,
                serializedFieldCount = source.serializedFieldCount, diagnosticCount = source.diagnosticCount,
                referenceCount = source.referenceCount, resolvedReferenceCount = source.resolvedReferenceCount,
                unresolvedReferenceCount = source.unresolvedReferenceCount, crossFileReferenceCount = source.crossFileReferenceCount,
                changeCount = source.changeCount, limitations = (string[])(source.limitations ?? Array.Empty<string>()).Clone(),
                items = (string[])(source.items ?? Array.Empty<string>()).Clone()
            };
            var files = new SourceIndexFile[source.files != null ? source.files.Length : 0];
            for(int i = 0; i < files.Length; i++)
            {
                var f = source.files[i];
                files[i] = new SourceIndexFile {
                    path = f.path, sha256 = f.sha256, bytes = f.bytes, lines = f.lines, typeCount = f.typeCount,
                    memberCount = f.memberCount, line = f.line, syntaxBalanced = f.syntaxBalanced, unterminated = f.unterminated,
                    lexTruncated = f.lexTruncated, parseTruncated = f.parseTruncated,
                    usings = (string[])(f.usings ?? Array.Empty<string>()).Clone(),
                    typeKeys = (string[])(f.typeKeys ?? Array.Empty<string>()).Clone(),
                    diagnostics = (string[])(f.diagnostics ?? Array.Empty<string>()).Clone()
                };
            }
            r.files = files;
            var types = new SourceIndexType[source.types != null ? source.types.Length : 0];
            for(int i = 0; i < types.Length; i++)
            {
                var t = source.types[i];
                var c = new SourceIndexType {
                    key = t.key, fullName = t.fullName, name = t.name, ns = t.ns, kind = t.kind,
                    declaringType = t.declaringType, baseList = t.baseList, baseClass = t.baseClass,
                    baseTypes = (string[])(t.baseTypes ?? Array.Empty<string>()).Clone(),
                    resolvedBases = (string[])(t.resolvedBases ?? Array.Empty<string>()).Clone(),
                    interfaces = (string[])(t.interfaces ?? Array.Empty<string>()).Clone(),
                    baseChain = (string[])(t.baseChain ?? Array.Empty<string>()).Clone(),
                    attributes = (string[])(t.attributes ?? Array.Empty<string>()).Clone(),
                    lifecycleHooks = (string[])(t.lifecycleHooks ?? Array.Empty<string>()).Clone(),
                    dependsOn = (string[])(t.dependsOn ?? Array.Empty<string>()).Clone(),
                    referencedBy = (string[])(t.referencedBy ?? Array.Empty<string>()).Clone(),
                    arity = t.arity, line = t.line, endLine = t.endLine, declarationCount = t.declarationCount,
                    memberCount = t.memberCount, partial = t.partial, isStatic = t.isStatic, isAbstract = t.isAbstract,
                    isSealed = t.isSealed, isPublic = t.isPublic, isPrivate = t.isPrivate, isProtected = t.isProtected,
                    isInternal = t.isInternal, isReadonly = t.isReadonly, isNew = t.isNew, isUnityBehaviour = t.isUnityBehaviour,
                    sourceFiles = (string[])(t.sourceFiles ?? Array.Empty<string>()).Clone(),
                    members = (SourceIndexSymbol[])(t.members ?? Array.Empty<SourceIndexSymbol>()).Clone(),
                    compilerVerified = t.compilerVerified, compilerStatus = t.compilerStatus,
                    compilerBaseClass = t.compilerBaseClass,
                    compilerInterfaces = (string[])(t.compilerInterfaces ?? Array.Empty<string>()).Clone(),
                    compilerUnityBehaviour = t.compilerUnityBehaviour, compilerUnityBehaviourKnown = t.compilerUnityBehaviourKnown
                };
                types[i] = c;
            }
            r.types = types;
            var refs = new SourceIndexReference[source.references != null ? source.references.Length : 0];
            for(int i = 0; i < refs.Length; i++)
            {
                var x = source.references[i];
                refs[i] = new SourceIndexReference {
                    fromType = x.fromType, fromMember = x.fromMember, file = x.file, toType = x.toType,
                    toMember = x.toMember, target = x.target, kind = x.kind, confidence = x.confidence,
                    line = x.line, resolved = x.resolved, crossFile = x.crossFile, provenance = x.provenance,
                    compilerStatus = x.compilerStatus, compilerTarget = x.compilerTarget, compilerKind = x.compilerKind,
                    compilerVerified = x.compilerVerified
                };
            }
            r.references = refs;
            var changes = new SourceIndexChange[source.changes != null ? source.changes.Length : 0];
            for(int i = 0; i < changes.Length; i++)
            {
                var c = source.changes[i];
                changes[i] = new SourceIndexChange {
                    kind = c.kind, path = c.path, detail = c.detail, beforeSha256 = c.beforeSha256,
                    afterSha256 = c.afterSha256, bytesBefore = c.bytesBefore, bytesAfter = c.bytesAfter,
                    typesAfter = c.typesAfter, revision = c.revision, syntaxBalanced = c.syntaxBalanced
                };
            }
            r.changes = changes;
            return r;
        }

        private static string UnitFingerprint(RoslynHost host, SourceIndexCompilationUnit unit, List<SourceTrackedEntry> files, int maxOccurrences)
        {
            var b = new StringBuilder();
            b.Append(host.HostKey).Append('|').Append(maxOccurrences);
            foreach(var f in files) b.Append("|f:").Append(f.Path).Append(':').Append(f.Sha256);
            foreach(var r in (unit.metadataReferences ?? Array.Empty<string>()).OrderBy(x => x, StringComparer.Ordinal))
            {
                b.Append("|r:").Append(r);
                try
                {
                    var fi = new FileInfo(r);
                    if(fi.Exists) b.Append(':').Append(fi.Length).Append(':').Append(fi.LastWriteTimeUtc.Ticks);
                }
                catch { }
            }
            foreach(var s in (unit.preprocessorSymbols ?? Array.Empty<string>()).OrderBy(x => x, StringComparer.Ordinal))
                b.Append("|s:").Append(s);
            return b.ToString();
        }

        private sealed class RoslynHost
        {
            private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            public string Version = "", Location = "", HostKey = "";
            private Assembly _core, _cs;
            private Type _parseOptionsType, _treeType, _compilationType, _optionsType, _outputKindType,
                _metadataRefType, _metaPropsType, _extensionsType, _displayType, _diagnosticType, _modelType, _cancellationType;
            private object _parseOptionsDefault;
            private Type _coreParseOptionsType;
            private string _roslynDir = "";

            public static bool TryLoad(SourceIndexCompilerContext context, out RoslynHost host, out string reason)
            {
                host = null;
                reason = "";
                try
                {
                    var h = new RoslynHost();
                    List<string> dirs = new List<string>();
                    if(!string.IsNullOrEmpty(context.roslynDirectory))
                    {
                        dirs.Add(context.roslynDirectory.Trim());
                    }
                    else
                    {
                        string env = Environment.GetEnvironmentVariable("TUTOR_ROSLYN_DIR");
                        if(!string.IsNullOrEmpty(env)) dirs.Add(env);
                        foreach(var d in context.probeDirectories ?? Array.Empty<string>()) if(!string.IsNullOrEmpty(d)) dirs.Add(d);
                        if(context.allowLoadedAssemblies)
                        {
                            try
                            {
                                var loaded = Assembly.Load(new AssemblyName("Microsoft.CodeAnalysis.CSharp"));
                                if(loaded != null) h.UseAssemblies(loaded, Assembly.Load(new AssemblyName("Microsoft.CodeAnalysis")), loaded.Location, Path.GetDirectoryName(loaded.Location));
                            }
                            catch { }
                        }
                    }
                    if(h._core == null)
                    {
                        var expanded = new List<string>();
                        foreach(var configured in dirs)
                        {
                            if(!string.IsNullOrWhiteSpace(configured)) expanded.Add(configured);
                            string compatible = CompatibleMonoRoslynDirectory(configured);
                            if(compatible.Length > 0 && !expanded.Contains(compatible)) expanded.Add(compatible);
                        }
                        dirs = expanded;
                        foreach(var dir in dirs)
                        {
                            string corePath = Path.Combine(dir, "Microsoft.CodeAnalysis.dll");
                            string csPath = Path.Combine(dir, "Microsoft.CodeAnalysis.CSharp.dll");
                            if(!File.Exists(corePath) || !File.Exists(csPath)) continue;
                            // Probe explicit directories first (deterministic).
                            if(!h.TryLoadFromDir(dir, corePath, csPath)) continue;
                            break;
                        }
                    }
                    if(h._core == null || h._cs == null)
                    {
                        reason = "Roslyn compiler assemblies were not found in the configured location or probe directories.";
                        return false;
                    }
                    h.CacheMembers();
                    host = h;
                    return true;
                }
                catch(Exception e)
                {
                    reason = "Roslyn compiler backend failed to load (" + e.GetType().Name + ": " + e.Message + ").";
                    return false;
                }
            }

            private static string CompatibleMonoRoslynDirectory(string requested)
            {
                if(string.IsNullOrWhiteSpace(requested)) return "";
                try
                {
                    string normalized = requested.Trim().Replace('\\', '/').TrimEnd('/');
                    string dataRoot = null;
                    const string sdkSuffix = "/DotNetSdkRoslyn";
                    const string toolsMarker = "/Tools/BuildPipeline/";
                    if(normalized.EndsWith(sdkSuffix, StringComparison.OrdinalIgnoreCase))
                        dataRoot = normalized.Substring(0, normalized.Length - sdkSuffix.Length);
                    else
                    {
                        int marker = normalized.IndexOf(toolsMarker, StringComparison.OrdinalIgnoreCase);
                        if(marker > 0) dataRoot = normalized.Substring(0, marker);
                    }
                    if(string.IsNullOrEmpty(dataRoot)) return "";
                    string candidate = dataRoot + "/MonoBleedingEdge/lib/mono/4.5";
                    if(File.Exists(candidate + "/Microsoft.CodeAnalysis.dll") && File.Exists(candidate + "/Microsoft.CodeAnalysis.CSharp.dll"))
                        return candidate;
                }
                catch { }
                return "";
            }

            private bool TryLoadFromDir(string dir, string corePath, string csPath)
            {
                try
                {
                    _roslynDir = dir;
                    AppDomain.CurrentDomain.AssemblyResolve += ResolveDependency;
                    _core = LoadAssembly(corePath);
                    _cs = LoadAssembly(csPath);
                    UseAssemblies(_cs, _core, csPath, dir);
                    return true;
                }
                catch
                {
                    _core = null; _cs = null;
                    return false;
                }
            }

            private void UseAssemblies(Assembly cs, Assembly core, string csPath, string dir)
            {
                _cs = cs; _core = core; _roslynDir = dir ?? "";
                Location = csPath ?? "";
                Version = (cs != null ? cs.GetName().Version.ToString() : "") + " (core " + (core != null ? core.GetName().Version.ToString() : "") + ")";
                HostKey = Location + "|" + Version;
            }

            private Assembly LoadAssembly(string path)
            {
                try { return Assembly.LoadFrom(path); }
                catch { return RoslynAssemblyLoadContextHelper.Load(path); }
            }

            private Assembly ResolveDependency(object sender, ResolveEventArgs args)
            {
                try
                {
                    var name = new AssemblyName(args.Name).Name + ".dll";
                    var candidates = new List<string>();
                    if(!string.IsNullOrEmpty(_roslynDir)) candidates.Add(Path.Combine(_roslynDir, name));
                    string unityData = Environment.GetEnvironmentVariable("TUTOR_UNITY_DATA");
                    if(!string.IsNullOrEmpty(unityData))
                    {
                        candidates.Add(Path.Combine(unityData, "Managed", name));
                        candidates.Add(Path.Combine(unityData, "NetCoreRuntime", name));
                        candidates.Add(Path.Combine(unityData, "Managed", "UnityEngine", name));
                    }
                    foreach(var c in candidates)
                        if(File.Exists(c)) return Assembly.LoadFrom(c);
                }
                catch { }
                return null;
            }

            private void CacheMembers()
            {
                _parseOptionsType = _cs.GetType("Microsoft.CodeAnalysis.CSharp.CSharpParseOptions");
                _coreParseOptionsType = _core.GetType("Microsoft.CodeAnalysis.ParseOptions");
                _treeType = _core.GetType("Microsoft.CodeAnalysis.SyntaxTree");
                _compilationType = _cs.GetType("Microsoft.CodeAnalysis.CSharp.CSharpCompilation");
                _optionsType = _cs.GetType("Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions");
                _outputKindType = _core.GetType("Microsoft.CodeAnalysis.OutputKind");
                _metadataRefType = _core.GetType("Microsoft.CodeAnalysis.MetadataReference");
                _metaPropsType = _core.GetType("Microsoft.CodeAnalysis.MetadataReferenceProperties");
                _extensionsType = _cs.GetType("Microsoft.CodeAnalysis.CSharp.CSharpExtensions");
                _displayType = _core.GetType("Microsoft.CodeAnalysis.SymbolDisplay");
                _diagnosticType = _core.GetType("Microsoft.CodeAnalysis.Diagnostic");
                _modelType = _core.GetType("Microsoft.CodeAnalysis.SemanticModel");
                _cancellationType = typeof(System.Threading.CancellationToken);
                if(_parseOptionsType == null || _treeType == null || _compilationType == null || _extensionsType == null)
                    throw new MissingMemberException("Roslyn assemblies did not expose the expected API types.");
                _parseOptionsDefault = GetPropStatic(_parseOptionsType, "Default");
                if(_parseOptionsDefault == null) throw new MissingMemberException("CSharpParseOptions.Default was not found.");
            }

            public CompiledUnitFacts CompileUnit(SourceIndexCompilationUnit unit, List<SourceTrackedEntry> files,
                int maxOccurrences, TutorSourceIndexCompilerCache cache, out bool cachedTreesUsed)
            {
                cachedTreesUsed = false;
                var facts = new CompiledUnitFacts();
                try
                {
                    var symbols = (unit.preprocessorSymbols ?? Array.Empty<string>())
                        .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToArray();
                    string symbolKey = string.Join(";", symbols);
                    object parseOptions = _parseOptionsDefault;
                    if(symbols.Length > 0)
                        parseOptions = InvokeBest(_parseOptionsDefault, "WithPreprocessorSymbols", new object[] { symbols }, true);
                    var treeList = new List<object>();
                    var treePaths = new List<string>();
                    foreach(var entry in files)
                    {
                        string key = HostKey + "|" + entry.Path + "|" + entry.Sha256 + "|" + symbolKey;
                        object tree;
                        if(cache.Trees.TryGetValue(key, out tree) && tree != null) { cachedTreesUsed = true; }
                        else
                        {
                            tree = ParseTree(entry.Source ?? "", parseOptions, entry.Path);
                            facts.treesParsed++;
                            cache.Trees[key] = tree;
                            cache.Bound();
                        }
                        treeList.Add(tree);
                        treePaths.Add(entry.Path);
                    }
                    facts.treeCount = treeList.Count;
                    var treesArray = Array.CreateInstance(_treeType, treeList.Count);
                    for(int i = 0; i < treeList.Count; i++) treesArray.SetValue(treeList[i], i);

                    var metaList = new List<object>();
                    var seenRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    int missing = 0;
                    int maxRefs = 512;
                    foreach(var raw in unit.metadataReferences ?? Array.Empty<string>())
                    {
                        if(metaList.Count >= maxRefs) break;
                        if(string.IsNullOrWhiteSpace(raw)) continue;
                        string normalized = raw.Trim().Trim('"');
                        if(!seenRefs.Add(normalized)) continue;
                        if(!File.Exists(normalized)) { missing++; continue; }
                        try
                        {
                            object mr = CreateMetadataReference(normalized);
                            if(mr != null) metaList.Add(mr);
                        }
                        catch { missing++; }
                    }
                    facts.missingReferences = missing;
                    var metaArray = Array.CreateInstance(_metadataRefType, metaList.Count);
                    for(int i = 0; i < metaList.Count; i++) metaArray.SetValue(metaList[i], i);
                    object options = CreateCompilationOptions();
                    object compilation = InvokeStatic(_compilationType, "Create", new object[] {
                        string.IsNullOrEmpty(unit.name) ? "TutorSourceIndexUnit" : unit.name, treesArray, metaArray, options
                    });
                    if(compilation == null) throw new InvalidOperationException("CSharpCompilation.Create returned null.");

                    // Diagnostics and error/warning counters.
                    var diags = new List<string>();
                    var diagEnum = CallInstance(compilation, "GetDiagnostics", new object[0]) as IEnumerable;
                    if(diagEnum != null)
                    {
                        foreach(var d in diagEnum)
                        {
                            if(d == null) continue;
                            string sev = SafeString(GetProp(d, "Severity"));
                            if(sev == "Error") facts.errorCount++;
                            else if(sev == "Warning") facts.warningCount++;
                            if(diags.Count < 12)
                            {
                                object id = GetProp(d, "Id");
                                string msg = "";
                                try { msg = Convert.ToString(CallInstance(d, "GetMessage", new object[0]), CultureInfo.InvariantCulture); }
                                catch { msg = SafeString(d); }
                                diags.Add(SafeString(id) + ": " + (msg ?? "").Replace('\r', ' ').Replace('\n', ' '));
                            }
                        }
                    }
                    facts.diagnostics = diags.ToArray();
                    facts.filesCovered = treePaths.ToArray();

                    var occurrences = new List<CompilerOccurrence>();
                    var types = new List<CompilerTypeFact>();
                    bool truncated = false;
                    for(int ti = 0; ti < treeList.Count; ti++)
                    {
                        var tree = treeList[ti];
                        var root = CallInstance(tree, "GetRoot", new object[0]);
                        if(root == null) continue;
                        object model = null;
                        try { model = CallInstance(compilation, "GetSemanticModel", new object[] { tree, true }); }
                        catch { model = null; }
                        if(model == null) continue;
                        var lineStarts = BuildLineStarts(files[ti].Source ?? "");
                        int nodes = 0;
                        Walk(root, 0, "", "", files[ti].Path, model, lineStarts, occurrences, types, maxOccurrences, ref nodes, ref truncated);
                    }
                    facts.occurrences = occurrences.ToArray();
                    facts.types = types.ToArray();
                    facts.truncated = truncated;
                    return facts;
                }
                catch(Exception e)
                {
                    facts.error = e.GetType().Name + ": " + e.Message;
                    return facts;
                }
            }

            private object ParseTree(string source, object parseOptions, string path)
            {
                MethodInfo method = null;
                foreach(var m in GetMethodsStatic(_cs.GetType("Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree"), "ParseText"))
                {
                    var ps = m.GetParameters();
                    if(ps.Length == 5 && ps[0].ParameterType == typeof(string) && ps[2].ParameterType == typeof(string))
                    { method = m; break; }
                }
                if(method == null) throw new MissingMethodException("CSharpSyntaxTree.ParseText(string, options, path, encoding, cancellationToken)");
                var ps2 = method.GetParameters();
                var args = new object[ps2.Length];
                args[0] = source;
                args[1] = parseOptions;
                args[2] = path;
                args[3] = Encoding.UTF8;
                args[4] = ps2[4].ParameterType.IsValueType ? Activator.CreateInstance(ps2[4].ParameterType) : null;
                return method.Invoke(null, args);
            }

            private object CreateMetadataReference(string path)
            {
                foreach(var m in GetMethodsStatic(_metadataRefType, "CreateFromFile"))
                {
                    var ps = m.GetParameters();
                    if(ps.Length == 3 && ps[0].ParameterType == typeof(string))
                    {
                        object props = ps[1].ParameterType.IsValueType ? Activator.CreateInstance(ps[1].ParameterType) : null;
                        return m.Invoke(null, new object[] { path, props, null });
                    }
                }
                foreach(var m in GetMethodsStatic(_metadataRefType, "CreateFromFile"))
                {
                    var ps = m.GetParameters();
                    if(ps.Length >= 1 && ps[0].ParameterType == typeof(string))
                    {
                        var args = new object[ps.Length];
                        args[0] = path;
                        for(int i = 1; i < ps.Length; i++) args[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
                        return m.Invoke(null, args);
                    }
                }
                return null;
            }

            private object CreateCompilationOptions()
            {
                foreach(var ctor in _optionsType.GetConstructors(All))
                {
                    var ps = ctor.GetParameters();
                    if(ps.Length < 1 || ps[0].ParameterType != _outputKindType) continue;
                    var args = new object[ps.Length];
                    args[0] = Enum.Parse(_outputKindType, "DynamicallyLinkedLibrary");
                    for(int i = 1; i < ps.Length; i++)
                        args[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
                    return ctor.Invoke(args);
                }
                throw new MissingMethodException("CSharpCompilationOptions constructor was not found.");
            }

            private void Walk(object node, int depth, string enclosingType, string enclosingMember, string file,
                object model, int[] lineStarts, List<CompilerOccurrence> occurrences, List<CompilerTypeFact> types,
                int maxOccurrences, ref int nodes, ref bool truncated)
            {
                if(node == null) return;
                if(depth > 80 || nodes > 250000 || occurrences.Count >= maxOccurrences * 2)
                {
                    truncated = true;
                    return;
                }
                nodes++;
                string kind = NodeKind(node);
                object declared = null;
                if(kind != null && (kind.EndsWith("DeclarationSyntax", StringComparison.Ordinal) ||
                    kind == "VariableDeclaratorSyntax" || kind == "EnumMemberDeclarationSyntax" ||
                    kind == "ParameterSyntax" || kind == "TypeParameterSyntax"))
                {
                    try { declared = InvokeExtension(model, "GetDeclaredSymbol", node); }
                    catch { declared = null; }
                }
                string nextType = enclosingType;
                string nextMember = enclosingMember;
                if(declared != null)
                {
                    string dk = SafeString(GetProp(declared, "Kind"));
                    if(dk == "NamedType")
                    {
                        string tn = NormalizeType(declared);
                        if(!string.IsNullOrEmpty(tn)) nextType = tn;
                        int line; int col;
                        Position(node, lineStarts, out line, out col);
                        types.Add(TypeFact(declared, file, line));
                    }
                    else if((dk == "Method" || dk == "Property" || dk == "Field" || dk == "Event") && !string.IsNullOrEmpty(enclosingType))
                    {
                        string name = SafeString(GetProp(declared, "Name"));
                        if(dk == "Method" && SafeString(GetProp(declared, "MethodKind")) == "Constructor" && !string.IsNullOrEmpty(nextType))
                            name = LastSegment(nextType);
                        if(!string.IsNullOrEmpty(name) && name != ".ctor" && name != ".cctor") nextMember = name;
                    }
                }
                bool isIdentifier = kind == "IdentifierNameSyntax" || kind == "GenericNameSyntax";
                if(isIdentifier && occurrences.Count < maxOccurrences)
                {
                    try
                    {
                        var info = InvokeExtension(model, "GetSymbolInfo", node);
                        if(info != null)
                        {
                            object sym = GetProp(info, "Symbol");
                            if(sym != null && SafeString(GetProp(sym, "Kind")) == "Alias") sym = GetProp(sym, "Target");
                            if(sym != null)
                            {
                                string sk = SafeString(GetProp(sym, "Kind"));
                                if(sk == "NamedType" || sk == "Method" || sk == "Property" || sk == "Field" || sk == "Event")
                                {
                                    int line, col;
                                    Position(node, lineStarts, out line, out col);
                                    var occ = new CompilerOccurrence {
                                        file = file, line = line, column = col,
                                        enclosingType = nextType, enclosingMember = nextMember,
                                        name = NodeIdentifierText(node),
                                        symbolKind = sk, status = "resolved",
                                        targetDisplay = DisplaySymbol(sym),
                                        external = IsExternal(sym)
                                    };
                                    if(string.IsNullOrEmpty(occ.name))
                                        occ.name = SafeString(GetProp(sym, "Name"));
                                    if(sk == "NamedType")
                                    {
                                        occ.targetType = NormalizeType(sym);
                                        occ.targetMember = "";
                                    }
                                    else
                                    {
                                        object containing = GetProp(sym, "ContainingType");
                                        occ.targetType = containing != null ? NormalizeType(containing) : "";
                                        string mn = SafeString(GetProp(sym, "Name"));
                                        if(sk == "Method" && SafeString(GetProp(sym, "MethodKind")) == "Constructor")
                                            mn = occ.targetType.Length > 0 ? LastSegment(occ.targetType) : mn;
                                        if(mn == ".ctor" || mn == ".cctor") mn = occ.targetType.Length > 0 ? LastSegment(occ.targetType) : mn;
                                        occ.targetMember = mn;
                                    }
                                    // For member access, use the identifier text as
                                    // occurrence name when available.
                                    string nodeName = NodeIdentifierText(node);
                                    if(!string.IsNullOrEmpty(nodeName)) occ.name = nodeName;
                                    occurrences.Add(occ);
                                }
                            }
                            else
                            {
                                var candidates = GetProp(info, "CandidateSymbols") as IEnumerable;
                                int count = 0;
                                if(candidates != null) foreach(var c in candidates) { count++; if(count > 1) break; }
                                int line, col;
                                Position(node, lineStarts, out line, out col);
                                string nodeName = NodeIdentifierText(node);
                                occurrences.Add(new CompilerOccurrence {
                                    file = file, line = line, column = col, enclosingType = nextType, enclosingMember = nextMember,
                                    name = nodeName, symbolKind = "", status = count > 1 ? "ambiguous" : "unresolved"
                                });
                            }
                        }
                    }
                    catch { }
                }
                var children = CallInstance(node, "ChildNodes", new object[0]) as IEnumerable;
                if(children == null) return;
                foreach(var child in children)
                {
                    if(truncated) break;
                    Walk(child, depth + 1, nextType, nextMember, file, model, lineStarts, occurrences, types, maxOccurrences, ref nodes, ref truncated);
                }
            }

            private CompilerTypeFact TypeFact(object symbol, string file, int line)
            {
                var f = new CompilerTypeFact {
                    fullName = NormalizeType(symbol), file = file, line = line,
                    arity = SafeArity(symbol),
                    unityBehaviour = IsUnityBehaviour(symbol)
                };
                try
                {
                    object bt = GetProp(symbol, "BaseType");
                    if(bt != null)
                    {
                        string bk = SafeString(GetProp(bt, "Kind"));
                        string tn = NormalizeType(bt);
                        string typeKind = SafeString(GetProp(symbol, "TypeKind"));
                        bool isClassLike = typeKind == "Class" || typeKind == "Struct" || typeKind == "Interface";
                        if(isClassLike && !string.IsNullOrEmpty(tn) && tn != "object" && tn != "System.Object" && tn != "System.ValueType" && tn != "System.Enum" && tn != "System.ValueType")
                        {
                            f.baseClass = tn;
                            f.baseDisplay = DisplaySymbol(bt);
                            f.baseResolved = bk == "NamedType";
                            if(SafeString(GetProp(bt, "TypeKind")) == "Error") f.isError = true;
                        }
                    }
                    var ifaces = new List<string>();
                    var ienum = GetProp(symbol, "Interfaces") as IEnumerable;
                    if(ienum != null)
                    {
                        foreach(var i in ienum)
                        {
                            string n = NormalizeType(i);
                            if(!string.IsNullOrEmpty(n)) ifaces.Add(n);
                        }
                    }
                    ifaces.Sort(StringComparer.Ordinal);
                    f.interfaces = ifaces.Distinct().ToArray();
                }
                catch { }
                return f;
            }

            private bool IsUnityBehaviour(object symbol)
            {
                try
                {
                    object current = symbol;
                    int guard = 0;
                    while(current != null && guard++ < 64)
                    {
                        string name = LastSegment(NormalizeType(current));
                        if(UnityBehaviourNames.Contains(name)) return true;
                        object bt = GetProp(current, "BaseType");
                        if(bt == null) break;
                        string bn = NormalizeType(bt);
                        if(string.IsNullOrEmpty(bn) || bn == "object" || bn == "System.Object") break;
                        current = bt;
                    }
                }
                catch { }
                return false;
            }

            private bool IsExternal(object symbol)
            {
                try
                {
                    // ContainingAssembly comes from the compilation's assembly
                    // resolution in Roslyn; treat BCL/Unity namespaces as external
                    // when no assembly identity can be read.
                    var asm = GetProp(symbol, "ContainingAssembly");
                    if(asm == null) return false;
                    string name = SafeString(GetProp(asm, "Name"));
                    if(!string.IsNullOrEmpty(name) && name.StartsWith("TutorSourceIndex", StringComparison.Ordinal)) return false;
                    return true;
                }
                catch { return false; }
            }

            private int SafeArity(object symbol)
            {
                try
                {
                    object od = GetProp(symbol, "OriginalDefinition") ?? symbol;
                    object a = GetProp(od, "Arity");
                    if(a != null) return Convert.ToInt32(a, CultureInfo.InvariantCulture);
                    var tps = GetProp(od, "TypeParameters") as ICollection;
                    if(tps != null) return tps.Count;
                    var e = GetProp(od, "TypeParameters") as IEnumerable;
                    if(e != null) { int n = 0; foreach(var x in e) n++; return n; }
                }
                catch { }
                return 0;
            }

            private string NormalizeType(object symbol)
            {
                if(symbol == null) return "";
                try
                {
                    string kind = SafeString(GetProp(symbol, "Kind"));
                    if(kind == "ArrayType") return NormalizeType(GetProp(symbol, "ElementType")) + "[]";
                    var parts = new List<string>();
                    var t = symbol;
                    int guard = 0;
                    while(t != null && guard++ < 32)
                    {
                        string name = SafeString(GetProp(t, "Name"));
                        if(string.IsNullOrEmpty(name)) break;
                        parts.Insert(0, name);
                        object ct = GetProp(t, "ContainingType");
                        if(ct == null) break;
                        t = ct;
                    }
                    object ns = GetProp(symbol, "ContainingNamespace");
                    var nsParts = new List<string>();
                    guard = 0;
                    while(ns != null && guard++ < 32)
                    {
                        string name = SafeString(GetProp(ns, "Name"));
                        if(!string.IsNullOrEmpty(name)) nsParts.Insert(0, name);
                        ns = GetProp(ns, "ContainingNamespace");
                    }
                    if(nsParts.Count > 0) parts.InsertRange(0, nsParts);
                    return string.Join(".", parts.ToArray());
                }
                catch { return ""; }
            }

            private string DisplaySymbol(object symbol)
            {
                try
                {
                    foreach(var m in _displayType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    {
                        if(m.Name != "ToDisplayString") continue;
                        var ps = m.GetParameters();
                        if(ps.Length == 2 && ps[0].ParameterType.IsInstanceOfType(symbol))
                        {
                            var res = m.Invoke(null, new object[] { symbol, null });
                            if(res != null) return res.ToString();
                        }
                    }
                }
                catch { }
                try { return SafeString(GetProp(symbol, "Name")); }
                catch { return ""; }
            }

            private object InvokeExtension(object model, string name, object node)
            {
                foreach(var m in _extensionsType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if(m.Name != name) continue;
                    var ps = m.GetParameters();
                    if(ps.Length < 2 || !ps[0].ParameterType.IsInstanceOfType(model) || !ps[1].ParameterType.IsInstanceOfType(node)) continue;
                    var args = new object[ps.Length];
                    args[0] = model;
                    args[1] = node;
                    for(int i = 2; i < ps.Length; i++)
                    {
                        if(ps[i].ParameterType == _cancellationType) args[i] = default(System.Threading.CancellationToken);
                        else if(ps[i].IsOptional) args[i] = ps[i].DefaultValue;
                        else if(ps[i].ParameterType.IsValueType) args[i] = Activator.CreateInstance(ps[i].ParameterType);
                        else args[i] = null;
                    }
                    try { return m.Invoke(null, args); }
                    catch { return null; }
                }
                return null;
            }

            private string NodeKind(object node)
            {
                try { return node.GetType().Name; }
                catch { return ""; }
            }

            private string NodeIdentifierText(object node)
            {
                try
                {
                    object id = GetProp(node, "Identifier");
                    if(id != null)
                    {
                        object v = GetProp(id, "ValueText");
                        if(v != null) return v.ToString();
                    }
                }
                catch { }
                return "";
            }

            private static int[] BuildLineStarts(string source)
            {
                var starts = new List<int> { 0 };
                for(int i = 0; i < source.Length; i++)
                    if(source[i] == '\n') starts.Add(i + 1);
                return starts.ToArray();
            }

            private static void Position(object node, int[] starts, out int line, out int column)
            {
                int pos = 0;
                try
                {
                    object span = GetProp(node, "Span");
                    if(span != null) pos = Convert.ToInt32(GetProp(span, "Start"), CultureInfo.InvariantCulture);
                }
                catch { pos = 0; }
                int lo = 0, hi = starts.Length - 1;
                while(lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    if(starts[mid] <= pos) lo = mid + 1; else hi = mid - 1;
                }
                line = Math.Max(1, hi + 1);
                column = pos - starts[Math.Max(0, hi)] + 1;
            }

            private static object GetPropStatic(Type type, string name)
            {
                try
                {
                    var p = type.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                    if(p != null) return p.GetValue(null, null);
                    var f = type.GetField(name, BindingFlags.Public | BindingFlags.Static);
                    if(f != null) return f.GetValue(null);
                }
                catch { }
                return null;
            }

            private static IEnumerable<MethodInfo> GetMethodsStatic(Type type, string name)
            {
                return type.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == name);
            }

            private static object InvokeStatic(Type type, string name, object[] args)
            {
                return InvokeBest(null, name, args, false, type);
            }

            private static string SafeString(object value)
            {
                return value == null ? "" : value.ToString();
            }
        }

        // Reflection property/method helpers shared by the host.
        private static object GetProp(object obj, string name)
        {
            if(obj == null) return null;
            var type = obj.GetType();
            try
            {
                var p = FindProperty(type, name);
                if(p != null)
                {
                    var getter = p.GetGetMethod(true);
                    if(getter != null) return getter.Invoke(obj, null);
                }
                var f = FindField(type, name);
                if(f != null) return f.GetValue(obj);
            }
            catch { }
            return null;
        }

        private static PropertyInfo FindProperty(Type type, string name)
        {
            for(var t = type; t != null; t = t.BaseType)
            {
                var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if(p != null) return p;
            }
            foreach(var i in type.GetInterfaces())
            {
                var p = i.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if(p != null) return p;
            }
            return null;
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for(var t = type; t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if(f != null) return f;
            }
            return null;
        }

        private static object CallInstance(object obj, string name, object[] args)
        {
            if(obj == null) return null;
            var type = obj.GetType();
            var candidates = new List<MethodInfo>();
            for(var t = type; t != null; t = t.BaseType)
                candidates.AddRange(t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => m.Name == name));
            foreach(var i in type.GetInterfaces())
                candidates.AddRange(i.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(m => m.Name == name));
            return InvokeBest(obj, name, args, true, null, candidates);
        }

        private static object InvokeBest(object target, string name, object[] args, bool instance, Type staticType = null, List<MethodInfo> explicitCandidates = null)
        {
            if(explicitCandidates == null)
            {
                explicitCandidates = new List<MethodInfo>();
                if(instance && target != null)
                {
                    for(var t = target.GetType(); t != null; t = t.BaseType)
                        explicitCandidates.AddRange(t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => m.Name == name));
                    foreach(var i in target.GetType().GetInterfaces())
                        explicitCandidates.AddRange(i.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(m => m.Name == name));
                }
                else if(staticType != null)
                {
                    explicitCandidates.AddRange(staticType.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == name));
                }
            }
            var methods = explicitCandidates;
            MethodInfo best = null;
            foreach(var m in methods)
            {
                var ps = m.GetParameters();
                if(ps.Length < args.Length) continue;
                bool ok = true;
                for(int i = 0; i < args.Length; i++)
                {
                    if(!CanPass(ps[i].ParameterType, args[i])) { ok = false; break; }
                }
                if(!ok) continue;
                for(int i = args.Length; i < ps.Length; i++)
                {
                    if(!ps[i].IsOptional && ps[i].ParameterType != typeof(string)) { ok = false; break; }
                }
                if(!ok) continue;
                if(best == null || ps.Length < best.GetParameters().Length) best = m;
            }
            if(best == null) return null;
            var bps = best.GetParameters();
            var final = new object[bps.Length];
            for(int i = 0; i < bps.Length; i++)
            {
                if(i < args.Length) final[i] = args[i];
                else if(bps[i].IsOptional) final[i] = bps[i].DefaultValue;
                else if(bps[i].ParameterType.IsValueType) final[i] = Activator.CreateInstance(bps[i].ParameterType);
                else final[i] = null;
            }
            return best.Invoke(instance ? target : null, final);
        }

        private static bool CanPass(Type parameterType, object arg)
        {
            if(arg == null) return !parameterType.IsValueType;
            if(parameterType.IsInstanceOfType(arg)) return true;
            if(parameterType.IsEnum) return false;
            if(arg is object[] && parameterType.IsArray) return true;
            return false;
        }
    }

    internal static class RoslynAssemblyLoadContextHelper
    {
        public static Assembly Load(string path)
        {
            // Prefer the runtime loader first (AppDomain / LoadFrom), then
            // fall back to AssemblyLoadContext.Default via reflection so this
            // file stays portable across Unity's runtime profiles.
            try { return Assembly.LoadFrom(path); }
            catch
            {
                var alc = Type.GetType("System.Runtime.Loader.AssemblyLoadContext, System.Runtime.Loader");
                if(alc != null)
                {
                    var def = alc.GetProperty("Default", BindingFlags.Public | BindingFlags.Static);
                    var load = alc.GetMethod("LoadFromAssemblyPath", new[] { typeof(string) });
                    if(def != null && load != null) return load.Invoke(def.GetValue(null, null), new object[] { path }) as Assembly;
                }
                throw;
            }
        }
    }
}
