using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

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
        }

        private sealed class WriteOp
        {
            public string RelPath;
            public string FullPath;
            public string TempPath;
            public byte[] Content;
            public bool Existed;
            public byte[] Original;
            public bool Done;
            public string BackupRel;
            public string BackupFull;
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
                return preview;
            }
            if (!valid)
            {
                preview.valid = false;
                preview.portable = false;
                preview.status = "invalid";
                preview.issues = BoundIssues(issues);
                preview.items = new[] { "Package rejected by validation." };
                return preview;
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
                return preview;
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
                return preview;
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
            return preview;
        }

        /// <summary>
        /// Explicitly approved safe apply. Writes only lesson files, one manifest, and backups.
        /// Never reloads, selects, or executes lessons and never touches progress or Assets.
        /// </summary>
        public static ApplyResult Apply(string packageJson, bool approved, bool replaceExisting = false, string projectRoot = null)
        {
            if (!approved)
                throw new InvalidOperationException("Explicit approval is required before applying a lesson package.");
            lock (Gate)
            {
                string root = ResolveRoot(projectRoot);
                var preview = Inspect(packageJson, root, replaceExisting);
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
                    string full = Abs(root, lessonRel);
                    writes.Add(new WriteOp
                    {
                        RelPath = lessonRel,
                        FullPath = full,
                        Content = Utf8.GetBytes(JsonUtility.ToJson(pack, true)),
                        Existed = File.Exists(full)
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
                string manifestFull = Abs(root, manifestRel);
                writes.Add(new WriteOp
                {
                    RelPath = manifestRel,
                    FullPath = manifestFull,
                    Content = Utf8.GetBytes(JsonUtility.ToJson(manifest, true)),
                    Existed = File.Exists(manifestFull)
                });

                var createdBackups = new List<string>();
                try
                {
                    foreach (var op in writes)
                        Directory.CreateDirectory(Path.GetDirectoryName(op.FullPath));
                    foreach (var op in writes)
                    {
                        op.TempPath = StagingPath(op.FullPath);
                        File.WriteAllBytes(op.TempPath, op.Content);
                    }
                    foreach (var op in writes)
                    {
                        if (!op.Existed) continue;
                        op.Original = File.ReadAllBytes(op.FullPath);
                        op.BackupRel = NextBackupPath(root, package.id, Path.GetFileName(op.FullPath));
                        op.BackupFull = Abs(root, op.BackupRel);
                        Directory.CreateDirectory(Path.GetDirectoryName(op.BackupFull));
                        File.WriteAllBytes(op.BackupFull, op.Original);
                        createdBackups.Add(op.BackupFull);
                    }
                    foreach (var op in writes)
                    {
                        if (op.Existed) File.Replace(op.TempPath, op.FullPath, null);
                        else File.Move(op.TempPath, op.FullPath);
                        op.Done = true;
                    }
                }
                catch (Exception ex)
                {
                    var rollbackErrors = Rollback(writes, createdBackups);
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
            string manifestRel = ManifestDirectory + "/" + package.id + ".json";
            if (Directory.Exists(Abs(root, manifestRel)))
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
                if (starterIds.Contains(lesson.id))
                {
                    AddConflict(conflicts, "builtin-lesson", lesson.id, "Built-in lessons cannot be replaced.", "builtin", 0, lesson.version,
                        "", sourceSha, false, true, replaceExisting);
                    action = "blocked";
                }
                else if (Directory.Exists(Abs(root, rel)))
                {
                    AddConflict(conflicts, "target-not-file", lesson.id, "The lesson target path is a directory.", "", 0, lesson.version,
                        "", sourceSha, false, true, replaceExisting);
                    action = "blocked";
                }
                else
                {
                    state.Owners.TryGetValue(lesson.id, out Owner owner);
                    state.LocalByPath.TryGetValue(rel, out LocalLesson local);
                    bool pathExists = state.FilePaths.Contains(rel) || File.Exists(Abs(root, rel));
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
            string lessonsDir = Abs(root, AssetDirectory);
            if (Directory.Exists(lessonsDir))
            {
                string[] files;
                try { files = Directory.GetFiles(lessonsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray(); }
                catch (Exception)
                {
                    files = Array.Empty<string>();
                    AddConflict(conflicts, "existing-unreadable", "", "Existing lesson folder could not be read.", "", 0, 0, "", "", false, true, replaceExisting);
                    state.Valid = false;
                }
                foreach (var file in files)
                {
                    string rel = AssetDirectory + "/" + Path.GetFileName(file);
                    state.FilePaths.Add(rel);
                    string raw;
                    try
                    {
                        if (new FileInfo(file).Length > MaxExistingFileBytes) throw new InvalidDataException();
                        raw = File.ReadAllText(file, Encoding.UTF8);
                    }
                    catch (Exception)
                    {
                        AddConflict(conflicts, "existing-unreadable", "", "An existing lesson file could not be read.", "", 0, 0, "", "", false, true, replaceExisting);
                        state.Valid = false;
                        continue;
                    }
                    Lessons.Pack pack;
                    try { pack = JsonUtility.FromJson<Lessons.Pack>(raw); }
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

            string manifestsDir = Abs(root, ManifestDirectory);
            if (Directory.Exists(manifestsDir))
            {
                string[] manifestFiles;
                try { manifestFiles = Directory.GetFiles(manifestsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray(); }
                catch (Exception)
                {
                    manifestFiles = Array.Empty<string>();
                    AddConflict(conflicts, "manifest-unreadable", "", "Installed package manifests could not be read.", "", 0, 0, "", "", false, true, replaceExisting);
                    state.Valid = false;
                }
                foreach (var file in manifestFiles)
                {
                    Manifest manifest = null;
                    try
                    {
                        if (new FileInfo(file).Length > MaxExistingFileBytes) throw new InvalidDataException();
                        manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(file, Encoding.UTF8));
                    }
                    catch (Exception) { manifest = null; }
                    string expectedName = manifest != null && !string.IsNullOrEmpty(manifest.packageId) ? manifest.packageId + ".json" : "";
                    if (!ManifestValid(manifest) || !string.Equals(Path.GetFileName(file), expectedName, StringComparison.Ordinal) ||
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

        private static List<Exception> Rollback(List<WriteOp> writes, List<string> createdBackups)
        {
            var errors = new List<Exception>();
            for (int i = writes.Count - 1; i >= 0; i--)
            {
                var op = writes[i];
                try
                {
                    if (op.Done)
                    {
                        if (op.Existed && op.Original != null)
                        {
                            string restoreTemp = StagingPath(op.FullPath);
                            File.WriteAllBytes(restoreTemp, op.Original);
                            File.Replace(restoreTemp, op.FullPath, null);
                        }
                        else if (!op.Existed && File.Exists(op.FullPath))
                        {
                            File.Delete(op.FullPath);
                        }
                    }
                    if (!string.IsNullOrEmpty(op.TempPath) && File.Exists(op.TempPath)) File.Delete(op.TempPath);
                }
                catch (Exception ex) { errors.Add(ex); }
            }
            foreach (var backup in createdBackups)
            {
                try { if (File.Exists(backup)) File.Delete(backup); }
                catch (Exception ex) { errors.Add(ex); }
            }
            return errors;
        }

        private static string NextBackupPath(string root, string packageId, string fileName)
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfffffff'Z'", CultureInfo.InvariantCulture);
            for (int i = 0; i < 1000; i++)
            {
                string rel = BackupDirectory + "/" + packageId + "/" + stamp + "-" + i.ToString(CultureInfo.InvariantCulture) + "-" + fileName;
                if (!File.Exists(Abs(root, rel))) return rel;
            }
            throw new IOException("Could not allocate a unique backup path.");
        }

        private static string StagingPath(string fullPath)
        {
            return Path.Combine(Path.GetDirectoryName(fullPath), "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        }

        private static string ResolveRoot(string projectRoot)
        {
            string root = string.IsNullOrWhiteSpace(projectRoot)
                ? Path.GetFullPath(Path.Combine(Application.dataPath, ".."))
                : Path.GetFullPath(projectRoot);
            return root;
        }

        private static string Abs(string root, string rel)
        {
            return Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
        }

        private static string Hash(string text)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Utf8.GetBytes(text ?? ""));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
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
