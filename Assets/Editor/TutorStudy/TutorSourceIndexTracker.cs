using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TutorStudy
{
    // Portable continuous source change tracker. It fingerprints the working
    // tree directly (SHA-256 over each C# file), reparses only changed files and
    // never waits for a compiler or Unity domain reload. Bounds are explicit.
    public sealed class TutorSourceChangeTracker
    {
        private readonly object _gate = new object();
        private readonly string _rootPath, _displayPrefix;
        private readonly Dictionary<string, SourceTrackedEntry> _entries = new Dictionary<string, SourceTrackedEntry>(StringComparer.Ordinal);
        private readonly List<SourceIndexChange> _changes = new List<SourceIndexChange>();
        private readonly List<string> _limitations = new List<string>();
        private SourceIndexReport _cached;
        private readonly TutorSourceIndexCompilerCache _compilerCache = new TutorSourceIndexCompilerCache();
        private string _cachedContextKey;
        internal Func<string, IEnumerable<string>> EnumerateOverride;
        private int _revision, _totalChanges, _filesSkipped, _skippedLarge, _skippedBudget;
        private int _refreshGeneration, _filesRehashed, _filesStatReused;
        private string _limitationsKey = "";
        private bool _truncated, _readErrors, _fullContentVerification;
        // Metadata-unchanged files skip content reads/hashing for speed. A full
        // content verification still runs periodically to bound same-size,
        // same-timestamp edits that a stat signature cannot observe.
        private const int FullVerificationInterval = 10;

        public TutorSourceChangeTracker(string rootPath, string displayPrefix = "Assets")
        {
            _rootPath = string.IsNullOrEmpty(rootPath) ? "" : Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            _displayPrefix = (displayPrefix ?? "").Replace('\\', '/').TrimEnd('/');
        }

        public string RootPath { get { return _rootPath; } }
        public int Revision { get { lock(_gate) return _revision; } }
        public int TrackedFileCount { get { lock(_gate) return _entries.Count; } }
        public int TotalChangeCount { get { lock(_gate) return _totalChanges; } }

        public void Reset()
        {
            lock(_gate)
            {
                _entries.Clear();
                _changes.Clear();
                _limitations.Clear();
                _cached = null;
                _cachedContextKey = null;
                _limitationsKey = "";
                _compilerCache.Reset();
                _revision = _totalChanges = _filesSkipped = _skippedLarge = _skippedBudget = 0;
                _refreshGeneration = _filesRehashed = _filesStatReused = 0;
                _truncated = _readErrors = _fullContentVerification = false;
            }
        }

        public SourceIndexChangeBatch Refresh()
        {
            lock(_gate)
            {
                string now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                var changes = new List<SourceIndexChange>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var limits = new List<string>();
                int filesSkipped = 0, skippedLarge = 0, skippedBudget = 0, readErrors = 0;
                int totalBytes = 0, admitted = 0, filesRehashed = 0, filesStatReused = 0;
                _refreshGeneration++;
                bool forceFullContentVerification = _refreshGeneration % FullVerificationInterval == 0;
                bool enumerationFailed = false;
                bool rootExists = !string.IsNullOrEmpty(_rootPath) && Directory.Exists(_rootPath);

                if(!rootExists)
                {
                    limits.Add("Source index root unavailable; tracked files were cleared.");
                }
                else
                {
                    // Keep memory bounded while selecting the deterministic first
                    // MaxFiles+64 paths instead of materializing every *.cs path.
                    int candidateLimit = TutorSourceIndex.MaxFiles + 64;
                    var candidates = new SortedSet<string>(StringComparer.Ordinal);
                    int enumerated = 0;
                    try
                    {
                        IEnumerable<string> enumeratedPaths = EnumerateOverride != null
                            ? EnumerateOverride(_rootPath)
                            : Directory.EnumerateFiles(_rootPath, "*.cs", SearchOption.AllDirectories);
                        foreach(var path in enumeratedPaths)
                        {
                            enumerated++;
                            candidates.Add(path);
                            if(candidates.Count > candidateLimit) candidates.Remove(candidates.Max);
                        }
                    }
                    catch(Exception e)
                    {
                        enumerationFailed = true;
                        readErrors++;
                        limits.Add("Source enumeration failed (" + e.GetType().Name + "); previous entries were retained.");
                    }
                    if(!enumerationFailed)
                    {
                        int beyondCandidates = Math.Max(0, enumerated - candidates.Count);
                        filesSkipped += beyondCandidates;
                        foreach(string fullPath in candidates)
                        {
                            string displayPath = DisplayPath(fullPath);
                            if(admitted >= TutorSourceIndex.MaxFiles)
                            {
                                filesSkipped++;
                                continue;
                            }
                            long length;
                            DateTime lastWrite;
                            try
                            {
                                var info = new FileInfo(fullPath);
                                length = info.Length;
                                lastWrite = info.LastWriteTimeUtc;
                            }
                            catch
                            {
                                readErrors++;
                                if(_entries.ContainsKey(displayPath)) seen.Add(displayPath);
                                continue;
                            }
                            if(length > TutorSourceIndex.MaxFileBytes)
                            {
                                skippedLarge++;
                                filesSkipped++;
                                continue;
                            }
                            if(totalBytes + length > TutorSourceIndex.MaxTotalBytes)
                            {
                                skippedBudget++;
                                filesSkipped++;
                                continue;
                            }
                            SourceTrackedEntry existing;
                            bool hasExisting = _entries.TryGetValue(displayPath, out existing);
                            bool canReuseMetadata = hasExisting && !forceFullContentVerification &&
                                existing.FileLength == length && existing.LastWriteUtc == lastWrite &&
                                string.Equals(existing.FullPath, fullPath, StringComparison.Ordinal);
                            if(canReuseMetadata)
                            {
                                // Probe readability without reading content so locked
                                // files still surface as read errors and retain evidence.
                                try
                                {
                                    using(var probe = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                                    {
                                    }
                                }
                                catch
                                {
                                    readErrors++;
                                    seen.Add(displayPath);
                                    continue;
                                }
                                if(totalBytes + existing.Bytes > TutorSourceIndex.MaxTotalBytes)
                                {
                                    skippedBudget++;
                                    filesSkipped++;
                                    continue;
                                }
                                totalBytes += existing.Bytes;
                                admitted++;
                                seen.Add(displayPath);
                                filesStatReused++;
                                continue;
                            }
                            string source;
                            try { source = File.ReadAllText(fullPath, Encoding.UTF8); }
                            catch
                            {
                                readErrors++;
                                if(hasExisting) seen.Add(displayPath);
                                continue;
                            }
                            int bytes = source.Length > 0 ? Encoding.UTF8.GetByteCount(source) : 0;
                            if(totalBytes + bytes > TutorSourceIndex.MaxTotalBytes)
                            {
                                skippedBudget++;
                                filesSkipped++;
                                continue;
                            }
                            totalBytes += bytes;
                            admitted++;
                            filesRehashed++;
                            string sha = Sha256(source);
                            if(!hasExisting)
                            {
                                var parsed = TutorSourceSyntax.Parse(displayPath, source);
                                _entries[displayPath] = new SourceTrackedEntry {
                                    Path = displayPath, FullPath = fullPath, Sha256 = sha, Bytes = bytes,
                                    Lines = parsed.Lines, FileLength = length, LastWriteUtc = lastWrite, Parse = parsed, Source = source
                                };
                                seen.Add(displayPath);
                                changes.Add(new SourceIndexChange {
                                    kind = "added", path = displayPath, detail = "source file indexed",
                                    afterSha256 = sha, bytesAfter = bytes, typesAfter = parsed.Types.Count,
                                    syntaxBalanced = parsed.SyntaxBalanced
                                });
                            }
                            else
                            {
                                seen.Add(displayPath);
                                existing.FullPath = fullPath;
                                existing.FileLength = length;
                                existing.LastWriteUtc = lastWrite;
                                if(existing.Sha256 != sha)
                                {
                                    var parsed = TutorSourceSyntax.Parse(displayPath, source);
                                    string beforeSha = existing.Sha256;
                                    int beforeBytes = existing.Bytes;
                                    existing.Sha256 = sha;
                                    existing.Bytes = bytes;
                                    existing.Lines = parsed.Lines;
                                    existing.Parse = parsed;
                                    existing.Source = source;
                                    changes.Add(new SourceIndexChange {
                                        kind = "modified", path = displayPath, detail = "source content changed",
                                        beforeSha256 = beforeSha, afterSha256 = sha, bytesBefore = beforeBytes,
                                        bytesAfter = bytes, typesAfter = parsed.Types.Count, syntaxBalanced = parsed.SyntaxBalanced
                                    });
                                }
                            }
                        }
                    }
                }

                var removed = !enumerationFailed ? _entries.Keys.Where(p => !seen.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList() : new List<string>();
                foreach(string path in removed)
                {
                    var old = _entries[path];
                    _entries.Remove(path);
                    bool exists = !string.IsNullOrEmpty(old.FullPath) && File.Exists(old.FullPath);
                    changes.Add(new SourceIndexChange {
                        kind = "removed", path = path,
                        detail = exists ? "excluded from index by bounds" : "source file removed",
                        beforeSha256 = old.Sha256, bytesBefore = old.Bytes, syntaxBalanced = true
                    });
                }

                if(filesSkipped > 0)
                    limits.Add("Source index bounds skipped " + filesSkipped + " file(s) beyond " + TutorSourceIndex.MaxFiles +
                        " files, " + TutorSourceIndex.MaxFileBytes + " bytes/file or " + TutorSourceIndex.MaxTotalBytes + " total bytes.");
                if(readErrors > 0)
                    limits.Add(readErrors + " source file(s) could not be read during refresh; previous entries were retained where available.");

                _filesSkipped = filesSkipped;
                _skippedLarge = skippedLarge;
                _skippedBudget = skippedBudget;
                _filesRehashed = filesRehashed;
                _filesStatReused = filesStatReused;
                _fullContentVerification = forceFullContentVerification && rootExists && !enumerationFailed;
                _readErrors = readErrors > 0;
                _truncated = filesSkipped > 0;
                _limitations.Clear();
                _limitations.AddRange(limits);

                string limitationsKey = string.Join("|", limits);
                if(_cached != null && _limitationsKey != limitationsKey) _cached = null;
                _limitationsKey = limitationsKey;
                if(changes.Count > 0)
                {
                    _revision++;
                    _totalChanges += changes.Count;
                    foreach(var change in changes)
                    {
                        change.revision = _revision;
                        _changes.Add(change);
                    }
                    while(_changes.Count > TutorSourceIndex.MaxChangeLog) _changes.RemoveAt(0);
                    _cached = null;
                    _cachedContextKey = null;
                }

                var batch = new SourceIndexChangeBatch {
                    generatedUtc = now, revision = _revision, trackedFiles = _entries.Count,
                    changed = changes.Count > 0, truncated = _truncated, readErrors = readErrors > 0,
                    changeCount = changes.Count
                };
                foreach(var change in changes)
                {
                    if(change.kind == "added") batch.added++;
                    else if(change.kind == "modified") batch.modified++;
                    else if(change.kind == "removed") batch.removed++;
                }
                int start = Math.Max(0, changes.Count - TutorSourceIndex.MaxChangeLog);
                batch.changes = changes.Skip(start).ToArray();
                batch.limitations = limits.ToArray();
                return batch;
            }
        }

        public SourceIndexReport Capture(string filter = "", string version = "")
        {
            return Capture(filter, version, null);
        }

        // Optional compiler context. Without a context (or when the compiler
        // cannot run) the report is the source-only fallback with explicit
        // provenance and limitation text.
        public SourceIndexReport Capture(string filter, string version, SourceIndexCompilerContext compilerContext)
        {
            lock(_gate)
            {
                string contextKey = TutorSourceIndexCompiler.ContextKey(compilerContext);
                if(_cached == null || !string.Equals(_cachedContextKey, contextKey, StringComparison.Ordinal))
                {
                    var baseReport = TutorSourceIndexBuilder.Build(
                        _entries.Values.OrderBy(e => e.Path, StringComparer.Ordinal).ToList(),
                        _revision, _changes, _totalChanges, _limitations);
                    _cached = TutorSourceIndexCompiler.Apply(baseReport,
                        _entries.Values.OrderBy(e => e.Path, StringComparer.Ordinal), compilerContext, _compilerCache);
                    _cachedContextKey = contextKey;
                }
                _cached.filesSkipped = _filesSkipped;
                _cached.skippedLarge = _skippedLarge;
                _cached.skippedBudget = _skippedBudget;
                _cached.filesRehashed = _filesRehashed;
                _cached.filesStatReused = _filesStatReused;
                _cached.fullContentVerification = _fullContentVerification;
                _cached.version = version ?? "";
                if(_truncated) _cached.truncated = true;
                string filterText = (filter ?? "").Trim();
                if(filterText.Length > 128) filterText = filterText.Substring(0, 128);
                if(filterText.Length == 0) return _cached;
                return FilterReport(_cached, filterText);
            }
        }

        private static bool ContainsText(string text, string value)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static SourceIndexReport FilterReport(SourceIndexReport source, string filter)
        {
            var matchedTypes = new List<SourceIndexType>();
            var matchedKeys = new HashSet<string>(StringComparer.Ordinal);
            var matchedFullNames = new HashSet<string>(StringComparer.Ordinal);
            var matchedFiles = new HashSet<string>(StringComparer.Ordinal);
            foreach(var type in source.types)
            {
                bool match = ContainsText(type.fullName, filter) || ContainsText(type.name, filter) ||
                    ContainsText(type.ns, filter) || ContainsText(type.baseList, filter) ||
                    ContainsText(type.kind, filter);
                if(!match)
                {
                    foreach(var f in type.sourceFiles) if(ContainsText(f, filter)) { match = true; break; }
                }
                if(!match)
                {
                    foreach(var m in type.members)
                    {
                        if(ContainsText(m.name, filter)) { match = true; break; }
                    }
                }
                if(!match) continue;
                matchedTypes.Add(type);
                matchedKeys.Add(type.key);
                matchedFullNames.Add(type.fullName);
                foreach(var f in type.sourceFiles) matchedFiles.Add(f);
            }
            var files = source.files.Where(f => ContainsText(f.path, filter) || f.typeKeys.Any(k => matchedKeys.Contains(k))).ToArray();
            foreach(var f in files) matchedFiles.Add(f.path);
            var references = source.references.Where(r => matchedFullNames.Contains(r.fromType) ||
                matchedFullNames.Contains(r.toType) || ContainsText(r.file, filter) ||
                ContainsText(r.toMember, filter) || ContainsText(r.kind, filter)).ToArray();
            var changes = source.changes.Where(c => ContainsText(c.path, filter) || matchedFiles.Contains(c.path)).ToArray();
            var report = new SourceIndexReport {
                schema = source.schema, version = source.version, generatedUtc = source.generatedUtc, mode = source.mode,
                filter = filter, readOnly = true, bounded = true, truncated = source.truncated,
                revision = source.revision, filesIndexed = files.Length, filesSkipped = source.filesSkipped,
                skippedLarge = source.skippedLarge, skippedBudget = source.skippedBudget,
                filesRehashed = source.filesRehashed, filesStatReused = source.filesStatReused,
                fullContentVerification = source.fullContentVerification,
                totalBytes = files.Sum(f => (long)f.bytes) > int.MaxValue ? int.MaxValue : files.Sum(f => f.bytes),
                typeCount = matchedTypes.Count, memberCount = matchedTypes.Sum(t => t.memberCount),
                changeCount = source.changeCount, files = files, types = matchedTypes.ToArray(),
                references = references, changes = changes, limitations = (string[])(source.limitations ?? Array.Empty<string>()).Clone(),
                semanticBackend = source.semanticBackend, semanticStatus = source.semanticStatus,
                fallback = source.fallback, fallbackReason = source.fallbackReason, compilerAvailable = source.compilerAvailable,
                compilerVersion = source.compilerVersion, compilerLocation = source.compilerLocation,
                provenance = (string[])(source.provenance ?? Array.Empty<string>()).Clone(),
                compilerRunCount = source.compilerRunCount, compilerUnitsCompiled = source.compilerUnitsCompiled,
                compilerUnitsReused = source.compilerUnitsReused, compilerUnitsFailed = source.compilerUnitsFailed,
                compilerSyntaxTreesParsed = source.compilerSyntaxTreesParsed,
                compilerSyntaxTreesReused = source.compilerSyntaxTreesReused,
                compilerFilesCovered = source.compilerFilesCovered, compilerFilesTotal = source.compilerFilesTotal,
                compilerDiagnosticCount = source.compilerDiagnosticCount, compilerErrorCount = source.compilerErrorCount,
                compilerWarningCount = source.compilerWarningCount, compilerMissingReferenceCount = source.compilerMissingReferenceCount,
                compilerDiagnostics = (string[])(source.compilerDiagnostics ?? Array.Empty<string>()).Clone()
            };
            report.symbolCount = report.typeCount + report.memberCount;
            foreach(var type in matchedTypes)
            {
                report.lifecycleHookCount += type.lifecycleHooks.Length;
                report.eventCount += type.members.Count(m => m.isEvent);
                report.fieldCount += type.members.Count(m => m.kind == "field");
                report.propertyCount += type.members.Count(m => m.kind == "property" || m.kind == "indexer");
                report.methodCount += type.members.Count(m => m.kind == "method" || m.kind == "constructor" ||
                    m.kind == "operator" || m.kind == "indexer" || m.kind == "delegate");
                report.serializedFieldCount += type.members.Count(m => m.isSerializedField);
            }
            report.diagnosticCount = files.Sum(f => f.diagnostics.Length);
            report.resolvedReferenceCount = references.Count(r => r.resolved);
            report.unresolvedReferenceCount = references.Count(r => !r.resolved);
            report.referenceCount = references.Length;
            report.crossFileReferenceCount = references.Count(r => r.resolved && r.crossFile);
            report.compilerValidatedReferenceCount = references.Count(r => r.compilerStatus == "verified");
            report.compilerUpgradedReferenceCount = references.Count(r => r.compilerStatus == "upgraded");
            report.compilerExternalReferenceCount = references.Count(r => r.compilerStatus == "external");
            report.compilerConflictCount = references.Count(r => r.compilerStatus == "conflict");
            report.compilerAmbiguousReferenceCount = references.Count(r => r.compilerStatus == "ambiguous");
            report.compilerUnresolvedReferenceCount = references.Count(r => r.compilerStatus == "unresolved");
            report.compilerTypeVerifiedCount = matchedTypes.Count(t => t.compilerStatus == "verified");
            report.compilerTypeConflictCount = matchedTypes.Count(t => t.compilerStatus == "conflict");
            var items = new List<string>();
            items.Add("source.schema=" + report.schema + ";mode=" + report.mode + ";filter=" + filter +
                ";revision=" + report.revision + ";types=" + report.typeCount + ";files=" + files.Length);
            items.Add("source.backend=" + report.semanticBackend + ";status=" + report.semanticStatus +
                ";fallback=" + (report.fallback ? "true" : "false") + ";compiler=" +
                (report.compilerAvailable ? report.compilerVersion : "unavailable") +
                ";filesCovered=" + report.compilerFilesCovered + "/" + report.compilerFilesTotal +
                ";validated=" + report.compilerValidatedReferenceCount + ";upgraded=" + report.compilerUpgradedReferenceCount +
                ";external=" + report.compilerExternalReferenceCount + ";conflicts=" + report.compilerConflictCount);
            for(int i = 0; i < matchedTypes.Count && i < 50 && items.Count < TutorSourceIndex.MaxItems - 10; i++)
            {
                var t = matchedTypes[i];
                items.Add("source.type[" + i + "]=" + t.kind + " " + t.fullName + ";members=" + t.memberCount +
                    ";lifecycle=" + string.Join(",", t.lifecycleHooks));
            }
            for(int i = 0; i < changes.Length && i < 20 && items.Count < TutorSourceIndex.MaxItems - 4; i++)
            {
                var c = changes[i];
                items.Add("source.change[" + i + "]=r" + c.revision + " " + c.kind + " " + c.path);
            }
            for(int i = 0; i < report.limitations.Length && items.Count < TutorSourceIndex.MaxItems; i++)
                items.Add("source.limitation[" + i + "]=" + report.limitations[i]);
            report.items = items.ToArray();
            return report;
        }

        private string DisplayPath(string fullPath)
        {
            string normalized = fullPath.Replace('\\', '/');
            string rootSlash = _rootPath.Replace('\\', '/').TrimEnd('/');
            string relative = normalized.StartsWith(rootSlash + "/", StringComparison.OrdinalIgnoreCase)
                ? normalized.Substring(rootSlash.Length + 1)
                : Path.GetFileName(normalized);
            return string.IsNullOrEmpty(_displayPrefix) ? relative : _displayPrefix + "/" + relative;
        }

        private static DateTime LastWrite(string fullPath)
        {
            try { return File.GetLastWriteTimeUtc(fullPath); }
            catch { return DateTime.MinValue; }
        }

        private static string Sha256(string text)
        {
            using(var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""))).Replace("-", "").ToLowerInvariant();
        }
    }
}
