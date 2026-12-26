using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

[assembly: InternalsVisibleTo("UnityTutor.EditModeTests")]

namespace TutorStudy
{
    /// <summary>
    /// Versioned lesson-package preview and explicit safe apply. This service is read-only during
    /// preview, never edits user progress or Assets, and never reloads or executes lessons.
    /// </summary>
    public static class TutorLessonPacks
    {
        public const string Schema = "tutor-lesson-pack-1";
        public const string PreviewSchema = "tutor-lesson-pack-preview-1";
        public const string ApplySchema = "tutor-lesson-pack-apply-1";
        public const string ManifestSchema = "tutor-lesson-pack-manifest-1";
        public const int FormatVersion = 1;
        public const int MaxPackageChars = 240000;
        public const int MaxLessons = 24;
        public const int MaxObjectivesPerLesson = 32;
        public const int MaxSteps = 100;
        public const int MaxTitle = 120;
        public const int MaxStepText = 500;
        public const int MaxObjectiveText = 240;
        public const int MaxId = 48;
        public const int MaxObjectiveId = 64;
        public const int MaxAuthor = 48;
        public const int MaxAlternative = 128;
        public const int MaxAlternatives = 16;
        public const int MaxValue = 500;
        public const int MaxTarget = 260;
        public const int MaxProperty = 128;
        public const int MaxHint = 500;
        public const int MaxVersion = 1000000;
        public const int MaxIssues = 64;
        public const int MaxItems = 48;
        public const int MaxExistingFileBytes = 1000000;
        public const string AssetDirectory = "TutorialPacks/Lessons";
        public const string ManifestDirectory = "TutorialPacks/LessonPacks";
        public const string BackupDirectory = "TutorialPacks/LessonPackBackups";

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly object Gate = new object();
        private static readonly Regex PackageIdPattern = new Regex("^[a-z][a-z0-9-]{0,47}$", RegexOptions.CultureInvariant);
        private static readonly Regex ObjectiveIdPattern = new Regex("^[a-z][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);
        private static readonly string[] SensitiveAuthorFragments = new[]
        {
            "pass" + "word", "to" + "ken", "se" + "cret", "api" + "_key", "bear" + "er ",
            "private" + " key", "-----" + "begin"
        };
        private static readonly string[] ApplyLimitations = new[]
        {
            "Apply writes only TutorialPacks lesson files, the package manifest, and explicit backups.",
            "User progress, Assets, the active lesson selection, and runtime lesson state are not modified.",
            "Lesson runtime state must be reloaded explicitly by the caller after a successful apply."
        };
        private static readonly string[] PreviewLimitations = new[]
        {
            "Preview is read-only and does not reload, select, apply, or execute lessons.",
            "Hints, step text, and raw package content are redacted from this preview.",
            "Explicit approval is required before a safe apply; progress files are never modified."
        };
        private static readonly string[] DraftLimitations = new[]
        {
            "Drafts are generated in memory only and are not written, imported, applied, or executed.",
            "Runtime lesson state and user progress are not modified.",
            "An explicit preview and explicit approved apply are still required before use."
        };

        [Serializable]
        public class Objective
        {
            public string id;
            public string text;
            public int step;
        }

        [Serializable]
        public class Lesson
        {
            public string id;
            public string title;
            public string requires;
            public int version;
            public Objective[] objectives;
            public Lessons.Step[] steps;
        }

        [Serializable]
        public class Package
        {
            public string schema;
            public int formatVersion;
            public string id;
            public int packVersion;
            public string title;
            public string author;
            public string exportedUtc;
            public Lesson[] lessons;
        }

        [Serializable]
        public class Issue
        {
            public string code;
            public string lessonId;
            public int step;
            public string detail;
            public bool blocking;
        }

        [Serializable]
        public class Conflict
        {
            public string code;
            public string lessonId;
            public string detail;
            public string existingOwner;
            public int incomingVersion;
            public int installedVersion;
            public string incomingSha256;
            public string installedSha256;
            public bool requiresReplace;
            public bool blocksApply;
        }

        [Serializable]
        public class LessonSummary
        {
            public string id;
            public string title;
            public string requires;
            public int version;
            public int stepCount;
            public int objectiveCount;
            public string action;
            public string sha256;
            public string existingOwner;
            public bool requiresReplace;
            public string[] objectiveIds;
        }

        [Serializable]
        public class Preview
        {
            public string schema = PreviewSchema;
            public string packageSchema;
            public string packageId;
            public string title;
            public string author;
            public string exportedUtc;
            public string packageSha256;
            public string status;
            public string stateFingerprint;
            public int formatVersion;
            public int packVersion;
            public int lessonCount;
            public int stepCount;
            public int objectiveCount;
            public bool valid;
            public bool portable;
            public bool readOnly = true;
            public bool hintsRedacted = true;
            public bool progressMutation;
            public bool explicitApprovalRequired = true;
            public bool requiresReplace;
            public bool replaceExisting;
            public string[] missingDependencies = Array.Empty<string>();
            public string[] limitations = PreviewLimitations;
            public string[] items = Array.Empty<string>();
            public Issue[] issues = Array.Empty<Issue>();
            public Conflict[] conflicts = Array.Empty<Conflict>();
            public LessonSummary[] lessons = Array.Empty<LessonSummary>();
        }

        [Serializable]
        public class LessonManifest
        {
            public string id;
            public int version;
            public string[] objectiveIds;
            public string file;
            public string sourceSha256;
            public string packSha256;
        }

        [Serializable]
        public class Manifest
        {
            public string schema;
            public string packageId;
            public int packVersion;
            public string packageSha256;
            public string appliedUtc;
            public LessonManifest[] lessons;
        }

        [Serializable]
        public class ApplyResult
        {
            public string schema = ApplySchema;
            public string packageId;
            public int packVersion;
            public string packageSha256;
            public bool applied;
            public bool upToDate;
            public bool approved;
            public bool progressMutation;
            public bool reloadRequired;
            public string[] writtenFiles = Array.Empty<string>();
            public string[] backups = Array.Empty<string>();
            public string[] unchangedLessons = Array.Empty<string>();
            public string[] items = Array.Empty<string>();
            public string[] limitations = ApplyLimitations;
        }

        private sealed class LocalLesson
        {
            public string Id;
            public string RelPath;
            public Lessons.Pack Pack;
            public string PackSha;
        }

        private sealed class Owner
        {
            public string PackageId;
            public int PackageVersion;
            public Manifest Manifest;
            public LessonManifest Lesson;
        }

        private sealed class State
        {
            public bool Valid = true;
            public Dictionary<string, LocalLesson> LocalById = new Dictionary<string, LocalLesson>(StringComparer.Ordinal);
            public Dictionary<string, LocalLesson> LocalByPath = new Dictionary<string, LocalLesson>(StringComparer.Ordinal);
            public HashSet<string> FilePaths = new HashSet<string>(StringComparer.Ordinal);
            public Dictionary<string, Manifest> Manifests = new Dictionary<string, Manifest>(StringComparer.Ordinal);
            public Dictionary<string, Owner> Owners = new Dictionary<string, Owner>(StringComparer.Ordinal);
            public List<string> FingerprintEvidence = new List<string>();
        }

        private sealed class WriteOp
        {
            public string RelPath;
            public string FullPath;
            public string TempRel;
            public string TempPath;
            public byte[] Content;
            public bool Existed;
            public byte[] Original;
            public bool Done;
            public string BackupRel;
            public string BackupFull;
        }

        /// <summary>
        /// Test-only fault injection seams used by offline regression tests. These delegates are
        /// inert in production unless explicitly assigned, and must be reset in test cleanup.
        /// </summary>
        internal static class TestHooks
        {
            internal static Action<string> BeforeCommit;
            internal static Action<string> AfterCommit;
            internal static Action<string> BeforeRollbackRestore;
            internal static Action<string> BeforeRollbackDelete;

            internal static void Reset()
            {
                BeforeCommit = null;
                AfterCommit = null;
                BeforeRollbackRestore = null;
                BeforeRollbackDelete = null;
            }
        }

        private enum EntryKind { Missing, File, Directory, Unsafe }

        private struct EntryCheck
        {
            public EntryKind Kind;
            public string FullPath;
            public string Problem;
        }

        /// <summary>Read-only preview and validation of a versioned lesson package.</summary>
        public static Preview Inspect(string packageJson, string projectRoot = null, bool replaceExisting = false)
        {
            string root = ResolveRoot(projectRoot);
            var preview = NewPreview();
            var issues = new List<Issue>();
            var missing = new List<string>();
            bool valid = true;
            bool portable = true;
            var package = LoadAndValidate(packageJson, issues, ref valid, ref portable);
            if (package != null) FillSummary(preview, package, valid);
            if (package == null)
            {
                preview.valid = false;
                preview.portable = false;
                preview.status = "invalid";
                preview.issues = BoundIssues(issues);
                preview.items = new[] { "Package rejected by validation." };
                return FinalizePreview(preview, root, replaceExisting, null, packageJson);
            }
            if (!valid)
            {
                preview.valid = false;
                preview.portable = false;
                preview.status = "invalid";
                preview.issues = BoundIssues(issues);
                preview.items = new[] { "Package rejected by validation." };
                return FinalizePreview(preview, root, replaceExisting, null, packageJson);
            }

            var conflicts = new List<Conflict>();
            var state = ReadState(root, replaceExisting, conflicts);
            var starter = Lessons.Starter();
            var starterIds = new HashSet<string>(starter.Select(p => p.id), StringComparer.Ordinal);
            var known = new HashSet<string>(starterIds, StringComparer.Ordinal);
            foreach (var local in state.LocalById.Values) known.Add(local.Id);
            foreach (var lesson in package.lessons) known.Add(lesson.id);
            var missingSeen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var lesson in package.lessons)
            {
                if (string.IsNullOrEmpty(lesson.requires)) continue;
                if (known.Contains(lesson.requires)) continue;
                if (missingSeen.Add(lesson.requires)) missing.Add(lesson.requires);
                AddIssue(issues, "missing-prerequisite", lesson.id, -1, "A required prerequisite lesson is not available.", true);
            }

            if (HasPrerequisiteCycle(starter, state, package, starterIds))
                AddFatal(issues, "prerequisite-cycle", "", -1, "A circular prerequisite chain was detected.", ref valid, ref portable);

            if (!valid)
            {
                preview.valid = false;
                preview.portable = false;
                preview.status = "invalid";
                preview.issues = BoundIssues(issues);
                preview.conflicts = conflicts.ToArray();
                preview.items = new[] { "Package rejected by validation." };
                return FinalizePreview(preview, root, replaceExisting, state, packageJson);
            }

            if (missing.Count == 0 && state.Valid)
            {
                var simulated = new List<Lessons.Pack>(starter);
                var incomingIds = new HashSet<string>(package.lessons.Select(l => l.id), StringComparer.Ordinal);
                foreach (var local in state.LocalById.Values)
                    if (!incomingIds.Contains(local.Id)) simulated.Add(local.Pack);
                foreach (var lesson in package.lessons)
                    if (!starterIds.Contains(lesson.id)) simulated.Add(ToPack(lesson));
                try { Lessons.Validate(simulated.ToArray()); }
                catch (Exception)
                {
                    AddFatal(issues, "invalid-pack", "", -1, "The combined lesson set failed validation.", ref valid, ref portable);
                }
            }
            if (!valid)
            {
                preview.valid = false;
                preview.portable = false;
                preview.status = "invalid";
                preview.issues = BoundIssues(issues);
                preview.conflicts = conflicts.ToArray();
                preview.items = new[] { "Package rejected by validation." };
                return FinalizePreview(preview, root, replaceExisting, state, packageJson);
            }

            bool upToDate;
            var summaries = BuildConflicts(root, package, preview.packageSha256, starterIds, state, replaceExisting, conflicts, out upToDate);
            preview.lessons = summaries.ToArray();
            preview.missingDependencies = missing.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            preview.conflicts = conflicts.ToArray();
            preview.requiresReplace = conflicts.Any(c => c.requiresReplace);
            preview.issues = BoundIssues(issues);
            bool blockingIssue = issues.Any(i => i.blocking);
            bool blockingConflict = conflicts.Any(c => c.blocksApply);
            if (blockingIssue || blockingConflict) preview.status = "blocked";
            else if (upToDate) preview.status = "up-to-date";
            else preview.status = "ready";
            preview.valid = valid;
            preview.portable = portable;
            preview.items = BuildItems(preview, package, summaries, missing);
            return FinalizePreview(preview, root, replaceExisting, state, packageJson);
        }

        /// <summary>
        /// Explicitly approved safe apply. Writes only lesson files, one manifest, and backups.
        /// Never reloads, selects, or executes lessons and never touches progress or Assets.
        /// </summary>
        public static ApplyResult Apply(string packageJson, bool approved, bool replaceExisting = false, string projectRoot = null, string expectedStateFingerprint = null)
        {
            if (!approved)
                throw new InvalidOperationException("Explicit approval is required before applying a lesson package.");
            lock (Gate)
            {
                string root = ResolveRoot(projectRoot);
                var preview = Inspect(packageJson, root, replaceExisting);
                if (expectedStateFingerprint != null && !string.Equals(preview.stateFingerprint, expectedStateFingerprint, StringComparison.Ordinal))
                    throw new InvalidOperationException("preview-stale: The preview is stale. Re-run preview before applying.");
                if (!preview.valid || preview.status == "invalid")
                    throw new InvalidDataException("Lesson package failed validation.");
                if (preview.status == "blocked")
                    throw new InvalidOperationException("Lesson package is blocked by missing dependencies or conflicts.");
                var package = JsonUtility.FromJson<Package>(packageJson);
                if (package == null || package.lessons == null)
                    throw new InvalidDataException("Lesson package failed validation.");
                if (preview.status == "up-to-date")
                {
                    return new ApplyResult
                    {
                        packageId = preview.packageId,
                        packVersion = preview.packVersion,
                        packageSha256 = preview.packageSha256,
                        applied = false,
                        upToDate = true,
                        approved = true,
                        progressMutation = false,
                        reloadRequired = false,
                        unchangedLessons = preview.lessons.Select(l => l.id).ToArray(),
                        writtenFiles = Array.Empty<string>(),
                        backups = Array.Empty<string>(),
                        items = new[] { "Lesson package is already up to date. No files were written." },
                        limitations = ApplyLimitations
                    };
                }
                if (preview.status != "ready")
                    throw new InvalidOperationException("Lesson package is not ready to apply.");
                foreach (var summary in preview.lessons)
                    if (summary.action != "create" && summary.action != "update" && summary.action != "replace" && summary.action != "unchanged")
                        throw new InvalidOperationException("Lesson package still has blocked lessons.");

                var lessonsById = package.lessons.ToDictionary(l => l.id, StringComparer.Ordinal);
                var writes = new List<WriteOp>();
                var manifestLessons = new List<LessonManifest>();
                var unchanged = new List<string>();
                foreach (var summary in preview.lessons)
                {
                    var lesson = lessonsById[summary.id];
                    var pack = ToPack(lesson);
                    string lessonRel = AssetDirectory + "/lesson-" + lesson.id + ".json";
                    string packSha = Hash(JsonUtility.ToJson(pack, false));
                    manifestLessons.Add(new LessonManifest
                    {
                        id = lesson.id,
                        version = lesson.version,
                        objectiveIds = lesson.objectives.Select(o => o.id).ToArray(),
                        file = lessonRel,
                        sourceSha256 = summary.sha256,
                        packSha256 = packSha
                    });
                    if (summary.action == "unchanged")
                    {
                        unchanged.Add(lesson.id);
                        continue;
                    }
                    var target = CheckPath(root, lessonRel);
                    if (target.Kind == EntryKind.Unsafe || target.Kind == EntryKind.Directory)
                        throw new InvalidOperationException("Lesson package target path is unsafe.");
                    writes.Add(new WriteOp
                    {
                        RelPath = lessonRel,
                        FullPath = FullPathInsideRoot(root, lessonRel),
                        Content = Utf8.GetBytes(JsonUtility.ToJson(pack, true)),
                        Existed = target.Kind == EntryKind.File
                    });
                }
                var manifest = new Manifest
                {
                    schema = ManifestSchema,
                    packageId = package.id,
                    packVersion = package.packVersion,
                    packageSha256 = preview.packageSha256,
                    appliedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                    lessons = manifestLessons.ToArray()
                };
                string manifestRel = ManifestDirectory + "/" + package.id + ".json";
                var manifestTarget = CheckPath(root, manifestRel);
                if (manifestTarget.Kind == EntryKind.Unsafe || manifestTarget.Kind == EntryKind.Directory)
                    throw new InvalidOperationException("Lesson package manifest target path is unsafe.");
                writes.Add(new WriteOp
                {
                    RelPath = manifestRel,
                    FullPath = FullPathInsideRoot(root, manifestRel),
                    Content = Utf8.GetBytes(JsonUtility.ToJson(manifest, true)),
                    Existed = manifestTarget.Kind == EntryKind.File
                });

                var createdBackups = new List<string>();
                try
                {
                    foreach (var op in writes)
                    {
                        EnsureSafeDirectory(root, ParentRel(op.RelPath));
                        var target = CheckPath(root, op.RelPath);
                        if (target.Kind == EntryKind.Unsafe || target.Kind == EntryKind.Directory)
                            throw new InvalidOperationException("Managed target path is unsafe.");
                        if ((target.Kind == EntryKind.File) != op.Existed)
                            throw new IOException("Managed target changed before apply.");
                    }
                    foreach (var op in writes)
                    {
                        op.TempRel = WriteSiblingTemp(root, op.RelPath, op.Content);
                        op.TempPath = FullPathInsideRoot(root, op.TempRel);
                    }
                    foreach (var op in writes)
                    {
                        if (!op.Existed) continue;
                        string problem;
                        op.Original = ReadRegularFileBounded(root, op.RelPath, MaxExistingFileBytes, out problem);
                        if (op.Original == null)
                            throw new IOException("Existing managed file could not be read safely: " + (problem ?? "unsafe"));
                        op.BackupRel = WriteBackupFile(root, package.id, LeafOfRel(op.RelPath), op.Original);
                        op.BackupFull = FullPathInsideRoot(root, op.BackupRel);
                        createdBackups.Add(op.BackupRel);
                    }
                    foreach (var op in writes)
                    {
                        var target = CheckPath(root, op.RelPath);
                        if (target.Kind == EntryKind.Unsafe || target.Kind == EntryKind.Directory)
                            throw new IOException("Managed target path became unsafe before commit.");
                        if ((target.Kind == EntryKind.File) != op.Existed)
                            throw new IOException("Managed target changed before commit.");
                        var temp = CheckPath(root, op.TempRel);
                        if (temp.Kind != EntryKind.File)
                            throw new IOException("Staging file is missing or unsafe.");
                        if (op.Existed)
                        {
                            string problem;
                            byte[] current = ReadRegularFileBounded(root, op.RelPath, MaxExistingFileBytes, out problem);
                            if (current == null || !current.SequenceEqual(op.Original))
                                throw new IOException("Managed target changed before commit.");
                        }
                        else if (target.Kind != EntryKind.Missing)
                        {
                            throw new IOException("Managed target appeared before commit.");
                        }
                        if (TestHooks.BeforeCommit != null) TestHooks.BeforeCommit(op.RelPath);
                        string tempFull = FullPathInsideRoot(root, op.TempRel);
                        string full = FullPathInsideRoot(root, op.RelPath);
                        if (op.Existed) File.Replace(tempFull, full, null);
                        else File.Move(tempFull, full);
                        op.Done = true;
                        op.TempRel = null;
                        op.TempPath = null;
                        if (TestHooks.AfterCommit != null) TestHooks.AfterCommit(op.RelPath);
                    }
                }
                catch (Exception ex)
                {
                    var rollbackErrors = Rollback(root, writes, createdBackups);
                    if (rollbackErrors.Count > 0)
                        throw new AggregateException(new[] { ex }.Concat(rollbackErrors));
                    throw;
                }

                var result = new ApplyResult
                {
                    packageId = preview.packageId,
                    packVersion = preview.packVersion,
                    packageSha256 = preview.packageSha256,
                    applied = true,
                    upToDate = false,
                    approved = true,
                    progressMutation = false,
                    reloadRequired = true,
                    writtenFiles = writes.Select(w => w.RelPath).ToArray(),
                    backups = writes.Where(w => !string.IsNullOrEmpty(w.BackupRel)).Select(w => w.BackupRel).ToArray(),
                    unchangedLessons = unchanged.ToArray(),
                    items = new[]
                    {
                        "Applied lesson package " + preview.packageId + " version " + preview.packVersion + ".",
                        "Reload lessons explicitly before selecting or showing the imported lessons.",
                        "No progress files or Assets were modified."
                    },
                    limitations = ApplyLimitations
                };
                return result;
            }
        }

        /// <summary>Canonical engine pack view used when validating/writing lesson files.</summary>
        public static Lessons.Pack ToPack(Lesson lesson)
        {
            if (lesson == null) throw new ArgumentNullException(nameof(lesson));
            return new Lessons.Pack
            {
                id = lesson.id,
                title = lesson.title,
                requires = lesson.requires ?? "",
                steps = lesson.steps ?? Array.Empty<Lessons.Step>()
            };
        }

        /// <summary>Serializes a package for preview or test fixtures without writing files.</summary>
        public static string Serialize(Package package, bool pretty = false)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            return JsonUtility.ToJson(package, pretty);
        }

        private static Preview NewPreview()
        {
            return new Preview
            {
                limitations = PreviewLimitations,
                missingDependencies = Array.Empty<string>(),
                items = Array.Empty<string>(),
                issues = Array.Empty<Issue>(),
                conflicts = Array.Empty<Conflict>(),
                lessons = Array.Empty<LessonSummary>()
            };
        }

        private static void FillSummary(Preview preview, Package package, bool valid)
        {
            preview.packageSchema = SafeEcho(package.schema, 64);
            preview.packageId = SafeId(package.id) ? package.id : "invalid";
            preview.title = SafeText(package.title, MaxTitle);
            preview.author = SafeAuthor(package.author);
            preview.exportedUtc = SafeUtc(package.exportedUtc);
            preview.formatVersion = package.formatVersion;
            preview.packVersion = package.packVersion;
            preview.packageSha256 = Hash(JsonUtility.ToJson(package, false));
            preview.lessonCount = package.lessons == null ? 0 : Math.Min(package.lessons.Length, MaxLessons);
            int steps = 0, objectives = 0;
            if (package.lessons != null)
            {
                foreach (var lesson in package.lessons)
                {
                    if (lesson == null) continue;
                    if (lesson.steps != null) steps += lesson.steps.Length;
                    if (lesson.objectives != null) objectives += lesson.objectives.Length;
                }
            }
            preview.stepCount = steps;
            preview.objectiveCount = objectives;
        }

        private static Package LoadAndValidate(string packageJson, List<Issue> issues, ref bool valid, ref bool portable)
        {
            if (string.IsNullOrEmpty(packageJson) || packageJson.Length > MaxPackageChars)
            {
                AddFatal(issues, "package-size", "", -1, "Lesson package text is empty or exceeds the size limit.", ref valid, ref portable);
                return null;
            }
            Package package;
            try { package = JsonUtility.FromJson<Package>(packageJson); }
            catch (Exception)
            {
                AddFatal(issues, "json", "", -1, "Lesson package is not valid JSON.", ref valid, ref portable);
                return null;
            }
            if (package == null)
            {
                AddFatal(issues, "json", "", -1, "Lesson package is not valid JSON.", ref valid, ref portable);
                return null;
            }
            if (!string.Equals(package.schema, Schema, StringComparison.Ordinal))
                AddFatal(issues, "schema", "", -1, "Lesson package schema is not supported.", ref valid, ref portable);
            if (package.formatVersion != FormatVersion)
                AddFatal(issues, "format-version", "", -1, "Lesson package format version is not supported.", ref valid, ref portable);
            if (!SafeId(package.id))
                AddFatal(issues, "package-id", "", -1, "Package id must be a short portable lowercase identifier.", ref valid, ref portable);
            if (package.packVersion < 1 || package.packVersion > MaxVersion)
                AddFatal(issues, "pack-version", "", -1, "Package version must be a positive bounded integer.", ref valid, ref portable);
            if (!SafeRequiredText(package.title, MaxTitle))
                AddFatal(issues, "package-title", "", -1, "Package title is missing, too long, or contains control characters.", ref valid, ref portable);
            if (!SafeAuthorRaw(package.author))
                AddFatal(issues, "author", "", -1, "Package author is too long or contains disallowed content.", ref valid, ref portable);
            if (!SafeUtcOptional(package.exportedUtc))
                AddFatal(issues, "exported-utc", "", -1, "Export timestamp must be short printable text.", ref valid, ref portable);
            if (package.lessons == null || package.lessons.Length < 1 || package.lessons.Length > MaxLessons)
            {
                AddFatal(issues, "lessons-count", "", -1, "A lesson package must contain 1-24 lessons.", ref valid, ref portable);
                return package;
            }

            var lessonIds = new HashSet<string>(StringComparer.Ordinal);
            var objectiveIds = new HashSet<string>(StringComparer.Ordinal);
            for (int li = 0; li < package.lessons.Length; li++)
            {
                var lesson = package.lessons[li];
                if (lesson == null)
                {
                    AddFatal(issues, "lesson-null", "", -1, "Lesson entry is missing.", ref valid, ref portable);
                    continue;
                }
                string safeLessonId = SafeId(lesson.id) ? lesson.id : "";
                if (!SafeId(lesson.id))
                    AddFatal(issues, "lesson-id", safeLessonId, -1, "Lesson id must be a short portable lowercase identifier.", ref valid, ref portable);
                else if (!lessonIds.Add(lesson.id))
                    AddFatal(issues, "lesson-duplicate", lesson.id, -1, "Lesson id is duplicated in the package.", ref valid, ref portable);
                if (!SafeRequiredText(lesson.title, MaxTitle))
                    AddFatal(issues, "lesson-title", safeLessonId, -1, "Lesson title is missing, too long, or contains control characters.", ref valid, ref portable);
                if (lesson.version < 1 || lesson.version > MaxVersion)
                    AddFatal(issues, "lesson-version", safeLessonId, -1, "Lesson version must be a positive bounded integer.", ref valid, ref portable);
                if (!string.IsNullOrEmpty(lesson.requires))
                {
                    if (!SafeId(lesson.requires))
                        AddFatal(issues, "requires-format", safeLessonId, -1, "Lesson prerequisite must be a short portable lowercase identifier.", ref valid, ref portable);
                    else if (lesson.requires == lesson.id)
                        AddFatal(issues, "self-prerequisite", safeLessonId, -1, "A lesson cannot require itself.", ref valid, ref portable);
                }
                if (lesson.steps == null || lesson.steps.Length < 1 || lesson.steps.Length > MaxSteps)
                    AddFatal(issues, "steps-count", safeLessonId, -1, "A lesson must contain 1-100 steps.", ref valid, ref portable);
                if (lesson.objectives == null || lesson.objectives.Length < 1 || lesson.objectives.Length > MaxObjectivesPerLesson)
                    AddFatal(issues, "objectives-count", safeLessonId, -1, "A lesson must contain 1-32 objectives.", ref valid, ref portable);

                var covered = new bool[lesson.steps == null ? 0 : lesson.steps.Length];
                if (lesson.objectives != null)
                {
                    for (int oi = 0; oi < lesson.objectives.Length; oi++)
                    {
                        var objective = lesson.objectives[oi];
                        if (objective == null)
                        {
                            AddFatal(issues, "objective-null", safeLessonId, -1, "Objective entry is missing.", ref valid, ref portable);
                            continue;
                        }
                        if (string.IsNullOrEmpty(objective.id) || objective.id.Length > MaxObjectiveId || !ObjectiveIdPattern.IsMatch(objective.id))
                            AddFatal(issues, "objective-id", safeLessonId, -1, "Objective id must be a short portable lowercase identifier.", ref valid, ref portable);
                        else if (!objectiveIds.Add(objective.id))
                            AddFatal(issues, "objective-duplicate", safeLessonId, -1, "Objective id must be unique across the package.", ref valid, ref portable);
                        if (!SafeRequiredText(objective.text, MaxObjectiveText))
                            AddFatal(issues, "objective-text", safeLessonId, -1, "Objective text is missing, too long, or contains control characters.", ref valid, ref portable);
                        if (objective.step < 0 || lesson.steps == null || objective.step >= lesson.steps.Length)
                            AddFatal(issues, "objective-step", safeLessonId, -1, "Objective step index is out of range.", ref valid, ref portable);
                        else covered[objective.step] = true;
                    }
                }
                for (int si = 0; si < covered.Length; si++)
                    if (!covered[si])
                        AddFatal(issues, "objective-unmapped", safeLessonId, si, "Every step must be covered by at least one objective.", ref valid, ref portable);

                if (lesson.steps != null)
                {
                    for (int si = 0; si < lesson.steps.Length; si++)
                    {
                        var step = lesson.steps[si];
                        if (step == null)
                        {
                            AddFatal(issues, "step-null", safeLessonId, si, "Step entry is missing.", ref valid, ref portable);
                            continue;
                        }
                        if (!SafeRequiredText(step.text, MaxStepText))
                            AddFatal(issues, "step-text", safeLessonId, si, "Step text is missing, too long, or contains control characters.", ref valid, ref portable);
                        if (step.hint != null && HasControl(step.hint))
                            AddFatal(issues, "step-hint-control", safeLessonId, si, "Step hint contains control characters.", ref valid, ref portable);
                        if (step.target != null && (step.target.Length > MaxTarget || HasControl(step.target)))
                            AddFatal(issues, "step-target", safeLessonId, si, "Step target is too long or contains control characters.", ref valid, ref portable);
                        if (step.value != null && (step.value.Length > MaxValue || HasControl(step.value)))
                            AddFatal(issues, "step-value", safeLessonId, si, "Step value is too long or contains control characters.", ref valid, ref portable);
                        if (step.alternatives != null)
                        {
                            if (step.alternatives.Length > MaxAlternatives)
                                AddFatal(issues, "step-alternatives", safeLessonId, si, "Too many step alternatives.", ref valid, ref portable);
                            for (int ai = 0; ai < step.alternatives.Length; ai++)
                            {
                                var alt = step.alternatives[ai];
                                if (string.IsNullOrWhiteSpace(alt) || alt.Length > MaxAlternative || HasControl(alt))
                                    AddFatal(issues, "step-alternative", safeLessonId, si, "Step alternative is invalid.", ref valid, ref portable);
                            }
                        }
                        if (!Finite(step.tolerance) || !Finite(step.position.x) || !Finite(step.position.y) || !Finite(step.position.z))
                            AddFatal(issues, "step-number", safeLessonId, si, "Step numbers must be finite.", ref valid, ref portable);
                    }
                }

                if (lesson.steps != null)
                {
                    var pack = new Lessons.Pack
                    {
                        id = lesson.id ?? "",
                        title = lesson.title ?? "",
                        requires = "",
                        steps = lesson.steps
                    };
                    var portableIssues = TutorTeaching.ValidatePortable(pack);
                    foreach (var p in portableIssues)
                    {
                        string code = "portable-" + (string.IsNullOrEmpty(p.code) ? "invalid" : p.code);
                        AddFatal(issues, code, safeLessonId, p.step, "Lesson failed portable validation (" + (string.IsNullOrEmpty(p.code) ? "invalid" : p.code) + ").", ref valid, ref portable);
                    }
                }
            }
            return package;
        }

        private static List<LessonSummary> BuildConflicts(
            string root, Package package, string packageSha, HashSet<string> starterIds, State state,
            bool replaceExisting, List<Conflict> conflicts, out bool upToDate)
        {
            bool packageFatal = false;
            state.Manifests.TryGetValue(package.id, out Manifest installed);
            if (installed != null)
            {
                if (package.packVersion < installed.packVersion)
                {
                    AddConflict(conflicts, "package-downgrade", "", "Installed package version is newer than the incoming version.",
                        "", installed.packVersion, package.packVersion, installed.packageSha256, packageSha, false, true, replaceExisting);
                    packageFatal = true;
                }
                else if (package.packVersion == installed.packVersion && !string.Equals(packageSha, installed.packageSha256, StringComparison.Ordinal))
                {
                    AddConflict(conflicts, "package-content-drift", "", "The same package version has different content.",
                        "", installed.packVersion, package.packVersion, installed.packageSha256, packageSha, false, true, replaceExisting);
                    packageFatal = true;
                }
            }
            string backupPackageRel = BackupDirectory + "/" + package.id;
            var backupCheck = CheckPath(root, backupPackageRel);
            if (backupCheck.Kind == EntryKind.Unsafe || backupCheck.Kind == EntryKind.File)
            {
                AddUnsafeConflict(conflicts, "", package.packVersion, "A backup path uses a reparse point, unsafe link, or non-directory entry.", replaceExisting);
                packageFatal = true;
            }
            string manifestRel = ManifestDirectory + "/" + package.id + ".json";
            var manifestCheck = CheckPath(root, manifestRel);
            if (manifestCheck.Kind == EntryKind.Unsafe)
            {
                AddUnsafeConflict(conflicts, "", package.packVersion, "The package manifest path uses a reparse point or unsafe link.", replaceExisting);
                packageFatal = true;
            }
            else if (manifestCheck.Kind == EntryKind.Directory)
            {
                AddConflict(conflicts, "target-not-file", "", "The package manifest target path is a directory.",
                    "", 0, package.packVersion, "", packageSha, false, true, replaceExisting);
                packageFatal = true;
            }

            var summaries = new List<LessonSummary>();
            bool allUnchanged = true;
            foreach (var lesson in package.lessons)
            {
                string sourceSha = Hash(JsonUtility.ToJson(lesson, false));
                var summary = new LessonSummary
                {
                    id = lesson.id,
                    title = SafeText(lesson.title, MaxTitle),
                    requires = lesson.requires ?? "",
                    version = lesson.version,
                    stepCount = lesson.steps.Length,
                    objectiveCount = lesson.objectives.Length,
                    sha256 = sourceSha,
                    objectiveIds = lesson.objectives.Select(o => o.id).ToArray()
                };
                string action = "create";
                bool requiresReplace = false;
                string ownerName = "";
                string rel = AssetDirectory + "/lesson-" + lesson.id + ".json";
                var lessonCheck = CheckPath(root, rel);
                if (starterIds.Contains(lesson.id))
                {
                    AddConflict(conflicts, "builtin-lesson", lesson.id, "Built-in lessons cannot be replaced.", "builtin", 0, lesson.version,
                        "", sourceSha, false, true, replaceExisting);
                    action = "blocked";
                }
                else if (lessonCheck.Kind == EntryKind.Unsafe)
                {
                    AddUnsafeConflict(conflicts, lesson.id, lesson.version, "The lesson target path uses a reparse point or unsafe link.", replaceExisting);
                    action = "blocked";
                }
                else if (lessonCheck.Kind == EntryKind.Directory)
                {
                    AddConflict(conflicts, "target-not-file", lesson.id, "The lesson target path is a directory.", "", 0, lesson.version,
                        "", sourceSha, false, true, replaceExisting);
                    action = "blocked";
                }
                else
                {
                    state.Owners.TryGetValue(lesson.id, out Owner owner);
                    state.LocalByPath.TryGetValue(rel, out LocalLesson local);
                    bool pathExists = state.FilePaths.Contains(rel) || lessonCheck.Kind == EntryKind.File;
                    if (owner != null && owner.PackageId != package.id)
                    {
                        ownerName = owner.PackageId;
                        requiresReplace = true;
                        AddConflict(conflicts, "foreign-lesson", lesson.id, "Lesson id is owned by another installed package.", owner.PackageId,
                            owner.Lesson.version, lesson.version, owner.Lesson.sourceSha256, sourceSha, true, false, replaceExisting);
                        action = replaceExisting ? "replace" : "blocked";
                    }
                    else if (owner == null)
                    {
                        if (local != null)
                        {
                            ownerName = "unmanaged";
                            requiresReplace = true;
                            string code = local.Id == lesson.id ? "existing-local" : "existing-path";
                            AddConflict(conflicts, code, lesson.id, "An unmanaged local lesson already exists at this lesson path.", "unmanaged",
                                local.Pack == null ? 0 : 1, lesson.version, local.PackSha, sourceSha, true, false, replaceExisting);
                            action = replaceExisting ? "replace" : "blocked";
                        }
                        else if (pathExists)
                        {
                            AddConflict(conflicts, "existing-unreadable", lesson.id, "An unreadable local lesson already exists at this lesson path.", "unmanaged",
                                0, lesson.version, "", sourceSha, false, true, replaceExisting);
                            action = "blocked";
                        }
                        else action = "create";
                    }
                    else
                    {
                        ownerName = owner.PackageId;
                        var entry = owner.Lesson;
                        if (lesson.version < entry.version)
                        {
                            AddConflict(conflicts, "lesson-downgrade", lesson.id, "Installed lesson version is newer than the incoming version.", owner.PackageId,
                                entry.version, lesson.version, entry.sourceSha256, sourceSha, false, true, replaceExisting);
                            action = "blocked";
                        }
                        else if (lesson.version == entry.version && !string.Equals(sourceSha, entry.sourceSha256, StringComparison.Ordinal))
                        {
                            AddConflict(conflicts, "lesson-content-drift", lesson.id, "The same lesson version has different content.", owner.PackageId,
                                entry.version, lesson.version, entry.sourceSha256, sourceSha, false, true, replaceExisting);
                            action = "blocked";
                        }
                        else
                        {
                            bool fileMatches = local != null && local.Id == lesson.id && string.Equals(local.PackSha, entry.packSha256, StringComparison.Ordinal);
                            if (fileMatches && lesson.version == entry.version && string.Equals(sourceSha, entry.sourceSha256, StringComparison.Ordinal))
                            {
                                action = "unchanged";
                            }
                            else if (!fileMatches && local != null)
                            {
                                requiresReplace = true;
                                AddConflict(conflicts, "installed-file-modified", lesson.id, "The installed lesson file was modified after installation.", owner.PackageId,
                                    entry.version, lesson.version, entry.packSha256, sourceSha, true, false, replaceExisting);
                                action = replaceExisting ? "replace" : "blocked";
                            }
                            else
                            {
                                if (local == null)
                                {
                                    AddConflict(conflicts, "installed-file-missing", lesson.id, "The installed lesson file is missing and will be restored.", owner.PackageId,
                                        entry.version, lesson.version, entry.packSha256, sourceSha, false, false, replaceExisting);
                                }
                                action = "update";
                            }
                        }
                    }
                }
                if (packageFatal)
                {
                    action = "blocked";
                    allUnchanged = false;
                }
                if (action != "unchanged") allUnchanged = false;
                summary.action = action;
                summary.requiresReplace = requiresReplace;
                summary.existingOwner = ownerName;
                summaries.Add(summary);
            }
            upToDate = !packageFatal && installed != null && package.packVersion == installed.packVersion &&
                string.Equals(packageSha, installed.packageSha256, StringComparison.Ordinal) && allUnchanged &&
                !conflicts.Any(c => c.blocksApply);
            return summaries;
        }

        private static State ReadState(string root, bool replaceExisting, List<Conflict> conflicts)
        {
            var state = new State();
            if (!ValidateRoot(root, out string rootProblem))
            {
                state.Valid = false;
                state.FingerprintEvidence.Add("root:" + rootProblem);
                AddUnsafeConflict(conflicts, "", 0, "The project root is missing, not a directory, or uses a reparse point.", replaceExisting);
                return state;
            }
            state.FingerprintEvidence.Add("root:ok");

            var lessonsDirCheck = CheckPath(root, AssetDirectory);
            if (lessonsDirCheck.Kind != EntryKind.Missing && lessonsDirCheck.Kind != EntryKind.Directory)
            {
                state.Valid = false;
                state.FingerprintEvidence.Add("L:unsafe:" + (lessonsDirCheck.Problem ?? lessonsDirCheck.Kind.ToString()));
                AddUnsafeConflict(conflicts, "", 0, "The existing lesson folder is not a safe directory.", replaceExisting);
            }
            else if (lessonsDirCheck.Kind == EntryKind.Missing)
            {
                state.FingerprintEvidence.Add("L:missing");
            }
            else
            {
                string[] files;
                try { files = Directory.GetFiles(lessonsDirCheck.FullPath, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray(); }
                catch (Exception)
                {
                    files = Array.Empty<string>();
                    AddConflict(conflicts, "existing-unreadable", "", "Existing lesson folder could not be read.", "", 0, 0, "", "", false, true, replaceExisting);
                    state.Valid = false;
                    state.FingerprintEvidence.Add("L:unreadable-dir");
                }
                state.FingerprintEvidence.Add("L:dir:" + files.Length.ToString(CultureInfo.InvariantCulture));
                foreach (var file in files)
                {
                    string fileName = Path.GetFileName(file);
                    string rel = AssetDirectory + "/" + fileName;
                    state.FilePaths.Add(rel);
                    var fileCheck = CheckPath(root, rel);
                    if (fileCheck.Kind == EntryKind.Unsafe || fileCheck.Kind == EntryKind.Directory)
                    {
                        AddUnsafeConflict(conflicts, "", 0, "An existing lesson file uses a reparse point, unsafe link, or non-regular entry.", replaceExisting);
                        state.Valid = false;
                        state.FingerprintEvidence.Add("L:" + fileName + ":unsafe:" + (fileCheck.Problem ?? fileCheck.Kind.ToString()));
                        continue;
                    }
                    string problem;
                    byte[] bytes = ReadRegularFileBounded(root, rel, MaxExistingFileBytes, out problem);
                    if (bytes == null)
                    {
                        AddConflict(conflicts, "existing-unreadable", "", "An existing lesson file could not be read.", "", 0, 0, "", "", false, true, replaceExisting);
                        state.Valid = false;
                        state.FingerprintEvidence.Add("L:" + fileName + ":unreadable:" + (problem ?? "unknown"));
                        continue;
                    }
                    state.FingerprintEvidence.Add("L:" + fileName + ":" + HashBytes(bytes));
                    Lessons.Pack pack;
                    try { pack = JsonUtility.FromJson<Lessons.Pack>(DecodeUtf8(bytes)); }
                    catch (Exception) { pack = null; }
                    if (pack == null || !SafeId(pack.id) || state.LocalById.ContainsKey(pack.id))
                    {
                        AddConflict(conflicts, "existing-unreadable", "", "An existing lesson file is invalid or duplicated.", "", 0, 0, "", "", false, true, replaceExisting);
                        state.Valid = false;
                        continue;
                    }
                    var local = new LocalLesson
                    {
                        Id = pack.id,
                        RelPath = rel,
                        Pack = pack,
                        PackSha = Hash(JsonUtility.ToJson(pack, false))
                    };
                    state.LocalById[local.Id] = local;
                    state.LocalByPath[rel] = local;
                }
            }
            if (state.LocalById.Count > 0)
            {
                try { Lessons.Validate(Lessons.Starter().Concat(state.LocalById.Values.Select(l => l.Pack)).ToArray()); }
                catch (Exception)
                {
                    AddConflict(conflicts, "existing-unreadable", "", "The existing lesson set failed validation.", "", 0, 0, "", "", false, true, replaceExisting);
                    state.Valid = false;
                }
            }

            var manifestsDirCheck = CheckPath(root, ManifestDirectory);
            if (manifestsDirCheck.Kind != EntryKind.Missing && manifestsDirCheck.Kind != EntryKind.Directory)
            {
                state.Valid = false;
                state.FingerprintEvidence.Add("M:unsafe:" + (manifestsDirCheck.Problem ?? manifestsDirCheck.Kind.ToString()));
                AddUnsafeConflict(conflicts, "", 0, "The installed manifest folder is not a safe directory.", replaceExisting);
            }
            else if (manifestsDirCheck.Kind == EntryKind.Missing)
            {
                state.FingerprintEvidence.Add("M:missing");
            }
            else
            {
                string[] manifestFiles;
                try { manifestFiles = Directory.GetFiles(manifestsDirCheck.FullPath, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray(); }
                catch (Exception)
                {
                    manifestFiles = Array.Empty<string>();
                    AddConflict(conflicts, "manifest-unreadable", "", "Installed package manifests could not be read.", "", 0, 0, "", "", false, true, replaceExisting);
                    state.Valid = false;
                    state.FingerprintEvidence.Add("M:unreadable-dir");
                }
                state.FingerprintEvidence.Add("M:dir:" + manifestFiles.Length.ToString(CultureInfo.InvariantCulture));
                foreach (var file in manifestFiles)
                {
                    string fileName = Path.GetFileName(file);
                    string rel = ManifestDirectory + "/" + fileName;
                    var fileCheck = CheckPath(root, rel);
                    if (fileCheck.Kind == EntryKind.Unsafe || fileCheck.Kind == EntryKind.Directory)
                    {
                        AddUnsafeConflict(conflicts, "", 0, "An installed manifest file uses a reparse point, unsafe link, or non-regular entry.", replaceExisting);
                        state.Valid = false;
                        state.FingerprintEvidence.Add("M:" + fileName + ":unsafe:" + (fileCheck.Problem ?? fileCheck.Kind.ToString()));
                        continue;
                    }
                    string problem;
                    byte[] bytes = ReadRegularFileBounded(root, rel, MaxExistingFileBytes, out problem);
                    if (bytes == null)
                    {
                        AddConflict(conflicts, "manifest-unreadable", "", "An installed package manifest is invalid.", "", 0, 0, "", "", false, true, replaceExisting);
                        state.Valid = false;
                        state.FingerprintEvidence.Add("M:" + fileName + ":unreadable:" + (problem ?? "unknown"));
                        continue;
                    }
                    state.FingerprintEvidence.Add("M:" + fileName + ":" + HashBytes(bytes));
                    Manifest manifest = null;
                    try { manifest = JsonUtility.FromJson<Manifest>(DecodeUtf8(bytes)); }
                    catch (Exception) { manifest = null; }
                    string expectedName = manifest != null && !string.IsNullOrEmpty(manifest.packageId) ? manifest.packageId + ".json" : "";
                    if (!ManifestValid(manifest) || !string.Equals(fileName, expectedName, StringComparison.Ordinal) ||
                        state.Manifests.ContainsKey(manifest.packageId))
                    {
                        AddConflict(conflicts, "manifest-unreadable", "", "An installed package manifest is invalid.", "", 0, 0, "", "", false, true, replaceExisting);
                        state.Valid = false;
                        continue;
                    }
                    state.Manifests[manifest.packageId] = manifest;
                    foreach (var entry in manifest.lessons)
                    {
                        if (state.Owners.ContainsKey(entry.id))
                        {
                            AddConflict(conflicts, "ownership-ambiguous", entry.id, "More than one installed manifest claims this lesson id.", "", 0, 0, "", "", false, true, replaceExisting);
                            state.Valid = false;
                            continue;
                        }
                        state.Owners[entry.id] = new Owner
                        {
                            PackageId = manifest.packageId,
                            PackageVersion = manifest.packVersion,
                            Manifest = manifest,
                            Lesson = entry
                        };
                    }
                }
            }

            var backupDirCheck = CheckPath(root, BackupDirectory);
            if (backupDirCheck.Kind == EntryKind.Missing)
            {
                state.FingerprintEvidence.Add("B:missing");
            }
            else if (backupDirCheck.Kind == EntryKind.Directory)
            {
                state.FingerprintEvidence.Add("B:dir");
            }
            else
            {
                state.Valid = false;
                state.FingerprintEvidence.Add("B:unsafe:" + (backupDirCheck.Problem ?? backupDirCheck.Kind.ToString()));
                AddUnsafeConflict(conflicts, "", 0, "The backup path uses a reparse point, unsafe link, or non-directory entry.", replaceExisting);
            }
            return state;
        }

        private static bool ManifestValid(Manifest manifest)
        {
            if (manifest == null || !string.Equals(manifest.schema, ManifestSchema, StringComparison.Ordinal)) return false;
            if (!SafeId(manifest.packageId) || manifest.packVersion < 1 || manifest.packVersion > MaxVersion) return false;
            if (!Hex64(manifest.packageSha256)) return false;
            if (manifest.appliedUtc != null && (manifest.appliedUtc.Length > 40 || HasControl(manifest.appliedUtc))) return false;
            if (manifest.lessons == null || manifest.lessons.Length < 1 || manifest.lessons.Length > MaxLessons) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in manifest.lessons)
            {
                if (entry == null || !SafeId(entry.id) || !ids.Add(entry.id)) return false;
                if (entry.version < 1 || entry.version > MaxVersion) return false;
                if (entry.objectiveIds == null || entry.objectiveIds.Length < 1 || entry.objectiveIds.Length > MaxObjectivesPerLesson) return false;
                if (entry.objectiveIds.Any(x => string.IsNullOrEmpty(x) || x.Length > MaxObjectiveId || !ObjectiveIdPattern.IsMatch(x))) return false;
                if (!string.Equals(entry.file, AssetDirectory + "/lesson-" + entry.id + ".json", StringComparison.Ordinal)) return false;
                if (!Hex64(entry.sourceSha256) || !Hex64(entry.packSha256)) return false;
            }
            return true;
        }

        private static bool HasPrerequisiteCycle(Lessons.Pack[] starter, State state, Package package, HashSet<string> starterIds)
        {
            var graph = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pack in starter) graph[pack.id] = pack.requires ?? "";
            if (state.Valid)
            {
                foreach (var local in state.LocalById.Values)
                    if (!starterIds.Contains(local.Id)) graph[local.Id] = local.Pack.requires ?? "";
            }
            foreach (var lesson in package.lessons)
                if (!starterIds.Contains(lesson.id)) graph[lesson.id] = lesson.requires ?? "";
            foreach (var start in graph.Keys)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                string current = start;
                while (!string.IsNullOrEmpty(current) && graph.TryGetValue(current, out var requires) && !string.IsNullOrEmpty(requires))
                {
                    if (!seen.Add(current)) return true;
                    if (!graph.ContainsKey(requires)) break;
                    current = requires;
                }
            }
            return false;
        }

        private static string[] BuildItems(Preview preview, Package package, List<LessonSummary> summaries, List<string> missing)
        {
            var items = new List<string>
            {
                "Package " + preview.packageId + " version " + preview.packVersion + ": " + package.lessons.Length + " lesson(s), " + preview.stepCount + " step(s), " + preview.objectiveCount + " objective(s)."
            };
            foreach (var summary in summaries)
            {
                if (items.Count >= MaxItems) break;
                items.Add("Lesson " + summary.id + " version " + summary.version + ": " + summary.action + ".");
            }
            foreach (var id in missing)
            {
                if (items.Count >= MaxItems) break;
                items.Add("Missing prerequisite: " + id + ".");
            }
            if (preview.status == "up-to-date" && items.Count < MaxItems)
                items.Add("Installed content already matches this package.");
            return items.ToArray();
        }

        private static void AddFatal(List<Issue> issues, string code, string lessonId, int step, string detail, ref bool valid, ref bool portable)
        {
            valid = false;
            portable = false;
            AddIssue(issues, code, lessonId, step, detail, true);
        }

        private static void AddIssue(List<Issue> issues, string code, string lessonId, int step, string detail, bool blocking)
        {
            if (issues.Count >= MaxIssues) return;
            issues.Add(new Issue { code = code, lessonId = lessonId ?? "", step = step, detail = detail, blocking = blocking });
        }

        private static Issue[] BoundIssues(List<Issue> issues)
        {
            return issues.Take(MaxIssues).ToArray();
        }

        private static void AddUnsafeConflict(List<Conflict> conflicts, string lessonId, int incomingVersion, string detail, bool replaceExisting)
        {
            string id = lessonId ?? "";
            if (conflicts.Any(c => c.code == "unsafe-path" && c.lessonId == id)) return;
            AddConflict(conflicts, "unsafe-path", id, detail, "", 0, incomingVersion, "", "", false, true, replaceExisting);
        }

        private static void AddConflict(
            List<Conflict> conflicts, string code, string lessonId, string detail, string existingOwner,
            int installedVersion, int incomingVersion, string installedSha, string incomingSha,
            bool requiresReplace, bool fatal, bool replaceExisting)
        {
            if (conflicts.Count >= MaxIssues) return;
            conflicts.Add(new Conflict
            {
                code = code,
                lessonId = lessonId ?? "",
                detail = detail,
                existingOwner = existingOwner ?? "",
                installedVersion = installedVersion,
                incomingVersion = incomingVersion,
                installedSha256 = installedSha ?? "",
                incomingSha256 = incomingSha ?? "",
                requiresReplace = requiresReplace,
                blocksApply = fatal || (requiresReplace && !replaceExisting)
            });
        }

        private static List<Exception> Rollback(string root, List<WriteOp> writes, List<string> createdBackups)
        {
            var errors = new List<Exception>();
            for (int i = writes.Count - 1; i >= 0; i--)
            {
                var op = writes[i];
                try
                {
                    if (op.Done)
                    {
                        int maxCompare = Math.Max(MaxExistingFileBytes, op.Content == null ? 0 : op.Content.Length);
                        string problem;
                        byte[] current = ReadRegularFileBounded(root, op.RelPath, maxCompare, out problem);
                        if (current == null || !current.SequenceEqual(op.Content))
                        {
                            errors.Add(new IOException("Rollback skipped " + op.RelPath + ": file changed after it was written or could not be verified."));
                        }
                        else if (op.Existed)
                        {
                            if (op.Original == null)
                                throw new InvalidDataException("Original content is unavailable for rollback.");
                            if (TestHooks.BeforeRollbackRestore != null) TestHooks.BeforeRollbackRestore(op.RelPath);
                            byte[] verify = ReadRegularFileBounded(root, op.RelPath, maxCompare, out problem);
                            if (verify == null || !verify.SequenceEqual(op.Content))
                            {
                                errors.Add(new IOException("Rollback skipped " + op.RelPath + ": file changed after it was written or could not be verified."));
                            }
                            else
                            {
                                string restoreTempRel = WriteSiblingTemp(root, op.RelPath, op.Original);
                                try
                                {
                                    var targetCheck = CheckPath(root, op.RelPath);
                                    if (targetCheck.Kind != EntryKind.File)
                                        throw new IOException("Rollback target is no longer a safe file.");
                                    File.Replace(FullPathInsideRoot(root, restoreTempRel), FullPathInsideRoot(root, op.RelPath), null);
                                    restoreTempRel = null;
                                }
                                finally
                                {
                                    if (restoreTempRel != null)
                                    {
                                        try { CleanupStagingTemp(root, restoreTempRel); }
                                        catch (Exception cleanup) { errors.Add(cleanup); }
                                    }
                                }
                            }
                        }
                        else
                        {
                            if (TestHooks.BeforeRollbackDelete != null) TestHooks.BeforeRollbackDelete(op.RelPath);
                            var targetCheck = CheckPath(root, op.RelPath);
                            if (targetCheck.Kind == EntryKind.Missing)
                            {
                                // Already absent; the pre-apply state is restored.
                            }
                            else if (targetCheck.Kind == EntryKind.File)
                            {
                                byte[] verify = ReadRegularFileBounded(root, op.RelPath, maxCompare, out problem);
                                if (verify == null || !verify.SequenceEqual(op.Content))
                                    errors.Add(new IOException("Rollback skipped " + op.RelPath + ": file changed after it was written or could not be verified."));
                                else
                                    File.Delete(targetCheck.FullPath);
                            }
                            else
                            {
                                errors.Add(new IOException("Rollback skipped " + op.RelPath + ": target became an unsafe entry."));
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(op.TempRel))
                    {
                        try { CleanupStagingTemp(root, op.TempRel); }
                        catch (Exception cleanup) { errors.Add(cleanup); }
                    }
                }
                catch (Exception ex) { errors.Add(ex); }
            }
            if (errors.Count == 0)
            {
                foreach (var backupRel in createdBackups)
                {
                    try
                    {
                        var check = CheckPath(root, backupRel);
                        if (check.Kind == EntryKind.File) File.Delete(check.FullPath);
                        else if (check.Kind == EntryKind.Unsafe || check.Kind == EntryKind.Directory)
                            throw new IOException("Rollback left a backup in place because its path became unsafe.");
                    }
                    catch (Exception ex) { errors.Add(ex); }
                }
            }
            return errors;
        }

        private static Preview FinalizePreview(Preview preview, string root, bool replaceExisting, State state, string packageJson)
        {
            if (preview == null) return null;
            preview.stateFingerprint = "";
            preview.replaceExisting = replaceExisting;
            var builder = new StringBuilder();
            builder.Append("tutor-lesson-state-v1\n");
            builder.Append("root=").Append(CanonicalRootForHash(root)).Append('\n');
            builder.Append("replace=").Append(replaceExisting ? "1" : "0").Append('\n');
            builder.Append("packageRaw=").Append(Hash(packageJson ?? "")).Append('\n');
            builder.Append("preview=").Append(JsonUtility.ToJson(preview, false)).Append('\n');
            if (state != null && state.FingerprintEvidence != null)
            {
                foreach (var item in state.FingerprintEvidence.OrderBy(x => x, StringComparer.Ordinal))
                    builder.Append("state=").Append(item).Append('\n');
            }
            preview.stateFingerprint = Hash(builder.ToString());
            return preview;
        }

        private static string CanonicalRootForHash(string root)
        {
            string normalized = root ?? "";
            string pathRoot = Path.GetPathRoot(normalized);
            if (!string.Equals(normalized, pathRoot, PathComparison()))
                normalized = normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.DirectorySeparatorChar == '\\' ? normalized.ToLowerInvariant() : normalized;
        }

        private static StringComparison PathComparison()
        {
            return Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        }

        private static bool IsSafeRelativePath(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.IndexOf('\\') >= 0 || rel.StartsWith("/", StringComparison.Ordinal)) return false;
            if (Path.IsPathRooted(rel)) return false;
            var invalid = Path.GetInvalidFileNameChars();
            foreach (var part in rel.Split('/'))
            {
                if (part.Length == 0 || part == "." || part == "..") return false;
                if (part.IndexOf(':') >= 0) return false;
                for (int i = 0; i < part.Length; i++)
                {
                    char c = part[i];
                    if (c < 32 || Array.IndexOf(invalid, c) >= 0) return false;
                }
            }
            return true;
        }

        private static bool IsContained(string root, string full)
        {
            string normalizedRoot = root ?? "";
            string pathRoot = Path.GetPathRoot(normalizedRoot);
            if (!string.Equals(normalizedRoot, pathRoot, PathComparison()))
                normalizedRoot = normalizedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string prefix = normalizedRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? normalizedRoot
                : normalizedRoot + Path.DirectorySeparatorChar;
            return full.Length > prefix.Length && full.StartsWith(prefix, PathComparison());
        }

        private static bool ValidateRoot(string root, out string problem)
        {
            problem = null;
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
            {
                problem = "root-invalid";
                return false;
            }
            FileAttributes attributes;
            try { attributes = File.GetAttributes(root); }
            catch (FileNotFoundException) { problem = "root-missing"; return false; }
            catch (DirectoryNotFoundException) { problem = "root-missing"; return false; }
            catch (Exception) { problem = "root-unreadable"; return false; }
            if ((attributes & FileAttributes.ReparsePoint) != 0) { problem = "root-reparse"; return false; }
            if ((attributes & FileAttributes.Device) != 0) { problem = "root-device"; return false; }
            if ((attributes & FileAttributes.Directory) == 0) { problem = "root-not-directory"; return false; }
            return true;
        }

        private static EntryCheck CheckPath(string root, string rel)
        {
            if (!IsSafeRelativePath(rel))
                return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "relative-path" };
            if (!ValidateRoot(root, out string rootProblem))
                return new EntryCheck { Kind = EntryKind.Unsafe, Problem = rootProblem };
            string current = root;
            var parts = rel.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                current = Path.Combine(current, parts[i]);
                if (!IsContained(root, current))
                    return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "outside-root" };
                FileAttributes attributes;
                try { attributes = File.GetAttributes(current); }
                catch (FileNotFoundException) { return new EntryCheck { Kind = EntryKind.Missing, FullPath = current }; }
                catch (DirectoryNotFoundException) { return new EntryCheck { Kind = EntryKind.Missing, FullPath = current }; }
                catch (Exception ex) { return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "unreadable:" + ex.GetType().Name }; }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "reparse-point" };
                if ((attributes & FileAttributes.Device) != 0)
                    return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "device" };
                bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                if (i < parts.Length - 1)
                {
                    if (!isDirectory) return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "ancestor-not-directory" };
                }
                else
                {
                    return new EntryCheck { Kind = isDirectory ? EntryKind.Directory : EntryKind.File, FullPath = current };
                }
            }
            return new EntryCheck { Kind = EntryKind.Unsafe, Problem = "relative-path" };
        }

        private static string FullPathInsideRoot(string root, string rel)
        {
            if (!IsSafeRelativePath(rel)) throw new InvalidDataException("Unsafe relative managed path.");
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) throw new InvalidDataException("Project root is invalid.");
            string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsContained(root, full)) throw new InvalidDataException("Managed path escapes the project root.");
            return full;
        }

        private static string Abs(string root, string rel)
        {
            return FullPathInsideRoot(root, rel);
        }

        private static string ParentRel(string rel)
        {
            int index = rel.LastIndexOf('/');
            return index < 0 ? "" : rel.Substring(0, index);
        }

        private static string LeafOfRel(string rel)
        {
            int index = rel.LastIndexOf('/');
            return index < 0 ? rel : rel.Substring(index + 1);
        }

        private static void EnsureSafeDirectory(string root, string rel)
        {
            if (string.IsNullOrEmpty(rel)) return;
            if (!IsSafeRelativePath(rel)) throw new InvalidDataException("Unsafe managed directory path.");
            if (!ValidateRoot(root, out string rootProblem))
                throw new IOException("Project root is not safe: " + rootProblem);
            string current = root;
            foreach (var part in rel.Split('/'))
            {
                current = Path.Combine(current, part);
                if (!IsContained(root, current)) throw new IOException("Managed directory escapes the project root.");
                FileAttributes attributes = 0;
                bool exists = true;
                try { attributes = File.GetAttributes(current); }
                catch (FileNotFoundException) { exists = false; }
                catch (DirectoryNotFoundException) { exists = false; }
                catch (Exception ex) { throw new IOException("Managed directory path is unreadable.", ex); }
                if (!exists)
                {
                    try { Directory.CreateDirectory(current); }
                    catch (Exception ex) { throw new IOException("Managed directory could not be created.", ex); }
                    try { attributes = File.GetAttributes(current); }
                    catch (Exception ex) { throw new IOException("Managed directory could not be verified.", ex); }
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0 || (attributes & FileAttributes.Device) != 0 ||
                    (attributes & FileAttributes.Directory) == 0)
                    throw new IOException("Managed directory path is unsafe.");
            }
        }

        private static string WriteSiblingTemp(string root, string targetRel, byte[] content)
        {
            if (!IsSafeRelativePath(targetRel)) throw new InvalidDataException("Unsafe target path.");
            string parentRel = ParentRel(targetRel);
            EnsureSafeDirectory(root, parentRel);
            string leaf = LeafOfRel(targetRel);
            byte[] bytes = content ?? Array.Empty<byte>();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                string tempRel = (parentRel.Length == 0 ? "" : parentRel + "/") + "." + leaf + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var check = CheckPath(root, tempRel);
                if (check.Kind == EntryKind.Unsafe) throw new IOException("Staging path is unsafe.");
                if (check.Kind != EntryKind.Missing) continue;
                string full = FullPathInsideRoot(root, tempRel);
                FileStream stream = null;
                try { stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                catch (IOException) when (File.Exists(full) || Directory.Exists(full)) { continue; }
                using (stream) { stream.Write(bytes, 0, bytes.Length); }
                var created = CheckPath(root, tempRel);
                if (created.Kind != EntryKind.File) throw new IOException("Staging file could not be verified.");
                return tempRel;
            }
            throw new IOException("Could not allocate a staging file.");
        }

        private static string WriteBackupFile(string root, string packageId, string fileName, byte[] original)
        {
            if (!SafeId(packageId)) throw new InvalidDataException("Backup package id is invalid.");
            if (string.IsNullOrEmpty(fileName) || fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0 ||
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Backup file name is invalid.");
            string dirRel = BackupDirectory + "/" + packageId;
            EnsureSafeDirectory(root, dirRel);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfffffff'Z'", CultureInfo.InvariantCulture);
            byte[] bytes = original ?? Array.Empty<byte>();
            for (int i = 0; i < 1000; i++)
            {
                string rel = dirRel + "/" + stamp + "-" + i.ToString(CultureInfo.InvariantCulture) + "-" + fileName;
                var check = CheckPath(root, rel);
                if (check.Kind == EntryKind.Unsafe) throw new IOException("Backup path is unsafe.");
                if (check.Kind != EntryKind.Missing) continue;
                string full = FullPathInsideRoot(root, rel);
                FileStream stream = null;
                try { stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                catch (IOException) when (File.Exists(full) || Directory.Exists(full)) { continue; }
                using (stream) { stream.Write(bytes, 0, bytes.Length); }
                var created = CheckPath(root, rel);
                if (created.Kind != EntryKind.File) throw new IOException("Backup file could not be verified.");
                return rel;
            }
            throw new IOException("Could not allocate a unique backup path.");
        }

        private static byte[] ReadRegularFileBounded(string root, string rel, int maxBytes, out string problem)
        {
            problem = null;
            var check = CheckPath(root, rel);
            if (check.Kind == EntryKind.Missing) { problem = "missing"; return null; }
            if (check.Kind != EntryKind.File)
            {
                problem = check.Problem ?? (check.Kind == EntryKind.Directory ? "directory" : "unsafe");
                return null;
            }
            if (maxBytes < 0) maxBytes = 0;
            try
            {
                using (var stream = new FileStream(check.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
                using (var memory = new MemoryStream())
                {
                    var buffer = new byte[8192];
                    int total = 0;
                    while (true)
                    {
                        int read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0) break;
                        total += read;
                        if (total > maxBytes) { problem = "too-large"; return null; }
                        memory.Write(buffer, 0, read);
                    }
                    return memory.ToArray();
                }
            }
            catch (Exception ex)
            {
                problem = "unreadable:" + ex.GetType().Name;
                return null;
            }
        }

        private static string DecodeUtf8(byte[] bytes)
        {
            using (var reader = new StreamReader(new MemoryStream(bytes ?? Array.Empty<byte>()), Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        private static void CleanupStagingTemp(string root, string tempRel)
        {
            var check = CheckPath(root, tempRel);
            if (check.Kind == EntryKind.Missing) return;
            if (check.Kind == EntryKind.File)
            {
                File.Delete(check.FullPath);
                return;
            }
            throw new IOException("Staging path is unsafe or not a regular file.");
        }

        private static string ResolveRoot(string projectRoot)
        {
            string root = string.IsNullOrWhiteSpace(projectRoot)
                ? Path.GetFullPath(Path.Combine(Application.dataPath, ".."))
                : Path.GetFullPath(projectRoot);
            string pathRoot = Path.GetPathRoot(root);
            if (!string.Equals(root, pathRoot, PathComparison()))
                root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return root;
        }

        private static string Hash(string text)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Utf8.GetBytes(text ?? ""));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string HashBytes(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes ?? Array.Empty<byte>());
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static bool SafeId(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length <= MaxId && PackageIdPattern.IsMatch(value);
        }

        private static bool SafeRequiredText(string value, int max)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= max && !HasControl(value);
        }

        private static bool SafeAuthorRaw(string value)
        {
            if (value == null) return true;
            if (value.Length > MaxAuthor || HasControl(value)) return false;
            string trimmed = value.Trim();
            if (trimmed.Length == 0) return true;
            string lower = trimmed.ToLowerInvariant();
            foreach (var fragment in SensitiveAuthorFragments)
                if (lower.Contains(fragment)) return false;
            return true;
        }

        private static bool SafeUtcOptional(string value)
        {
            return string.IsNullOrEmpty(value) || (value.Length <= 40 && !HasControl(value));
        }

        private static string SafeAuthor(string value)
        {
            if (!SafeAuthorRaw(value)) return "anonymous";
            string trimmed = (value ?? "").Trim();
            return trimmed.Length == 0 ? "anonymous" : trimmed;
        }

        private static string SafeEcho(string value, int max)
        {
            return SafeRequiredText(value, max) ? value.Trim() : "invalid";
        }

        private static string SafeText(string value, int max)
        {
            return SafeRequiredText(value, max) ? value.Trim() : "invalid";
        }

        private static string SafeUtc(string value)
        {
            return SafeUtcOptional(value) ? (value ?? "") : "";
        }

        private static bool HasControl(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < value.Length; i++)
                if (char.IsControl(value[i])) return true;
            return false;
        }

        private static bool Hex64(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool digit = c >= '0' && c <= '9';
                bool lower = c >= 'a' && c <= 'f';
                if (!digit && !lower) return false;
            }
            return true;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
