using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    /// <summary>
    /// Focused v1.37 import-safety regressions: reparse containment, bounded reads,
    /// rollback safety, stale-preview state binding, and objective/progress safety.
    /// All fixtures live in disposable temporary roots.
    /// </summary>
    public class TutorV137HardeningRegression
    {
        private const string ProgressRelative = "UserSettings/TutorLessons-v1.json";
        private const string ProgressSentinel = "{\"progress\":\"unchanged-by-import\"}";

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private static string Fixture(string name)
        {
            return File.ReadAllText(Path.Combine(ProjectRoot, "TutorialPacks", "LessonPackFixtures", name));
        }

        private static string NewTempRoot()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-v137-hardening-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static string Relative(string root, string full)
        {
            return full.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
        }

        private static void DeleteEntry(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                return;
            }
            if (!Directory.Exists(path)) return;
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(path, false);
                return;
            }
            foreach (var child in Directory.GetDirectories(path)) DeleteEntry(child);
            foreach (var child in Directory.GetFiles(path)) File.Delete(child);
            Directory.Delete(path, false);
        }

        private static void DeleteRoot(string root)
        {
            try { DeleteEntry(root); }
            catch (Exception) { }
        }

        private static string WriteFile(string root, string rel, string text)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, text, new UTF8Encoding(false));
            return full;
        }

        private static string WriteFile(string root, string rel, byte[] bytes)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, bytes);
            return full;
        }

        private static Dictionary<string, string> Snapshot(string root)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!Directory.Exists(root)) return map;
            var rootAttributes = File.GetAttributes(root);
            if ((rootAttributes & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("Refusing to snapshot through a reparse point.");
            foreach (var dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Refusing to snapshot through a reparse point.");
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                map[Relative(root, file)] = Convert.ToBase64String(File.ReadAllBytes(file));
            return map;
        }

        private static void AssertSnapshotEqual(Dictionary<string, string> before, Dictionary<string, string> after, string context)
        {
            Assert.AreEqual(before.Count, after.Count, context + ": file count changed unexpectedly.");
            foreach (var pair in before)
            {
                Assert.IsTrue(after.ContainsKey(pair.Key), context + ": missing file " + pair.Key);
                Assert.AreEqual(pair.Value, after[pair.Key], context + ": bytes changed in " + pair.Key);
            }
        }

        private static void AssertBlockedUnsafe(TutorLessonPacks.Preview preview, string context)
        {
            Assert.IsNotNull(preview, context + ": preview was null.");
            Assert.AreEqual("blocked", preview.status, context + ": preview must be blocked.");
            Assert.IsTrue(preview.conflicts.Any(c => c.code == "unsafe-path" && c.blocksApply),
                context + ": expected blocking unsafe-path conflict, saw " + string.Join(",", preview.conflicts.Select(c => c.code)));
        }

        private static void MakeJunction(string link, string target)
        {
            string parent = Path.GetDirectoryName(link);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            var info = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var process = Process.Start(info))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0 || !Directory.Exists(link) ||
                    (File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
                    throw new InvalidOperationException("Could not create test junction: " + output + " " + error);
            }
        }

        private static void AssertThrowsContains<T>(Action action, string fragment) where T : Exception
        {
            var error = Assert.Throws<T>(() => action());
            Assert.IsNotNull(error);
            StringAssert.Contains(fragment, error.Message);
        }

        private static string[] NewBackupFiles(string root, IEnumerable<string> baseline)
        {
            var known = new HashSet<string>(baseline ?? Array.Empty<string>(), StringComparer.Ordinal);
            string dir = Path.Combine(root, "TutorialPacks", "LessonPackBackups");
            if (!Directory.Exists(dir)) return Array.Empty<string>();
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => Relative(root, f))
                .Where(f => !known.Contains(f))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToArray();
        }

        [Test]
        public void ReparsePointsInProjectRootAndManagedAncestorsAreRejectedWithoutExternalAccess()
        {
            string json = Fixture("package-v1.json");
            var cases = new[] { "root", "TutorialPacks", "TutorialPacks/Lessons", "TutorialPacks/LessonPacks" };
            foreach (var segment in cases)
            {
                string root = NewTempRoot();
                string ext = NewTempRoot();
                try
                {
                    string projectRoot = root;
                    if (segment == "root")
                    {
                        string linkRoot = Path.Combine(Path.GetTempPath(), "tutor-v137-rootlink-" + Guid.NewGuid().ToString("N"));
                        MakeJunction(linkRoot, root);
                        projectRoot = linkRoot;
                    }
                    else
                    {
                        string link = Path.Combine(root, segment.Replace('/', Path.DirectorySeparatorChar));
                        MakeJunction(link, ext);
                    }
                    Directory.CreateDirectory(Path.Combine(ext, "sentinel-dir"));
                    WriteFile(ext, "sentinel.txt", "EXTERNAL-SENTINEL");
                    var extBefore = Snapshot(ext);

                    var preview = TutorLessonPacks.Inspect(json, projectRoot, false);
                    AssertBlockedUnsafe(preview, segment);
                    Assert.IsFalse(JsonUtility.ToJson(preview, false).Contains("EXTERNAL-SENTINEL"), segment + ": external content leaked.");
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(json, true, false, projectRoot));
                    AssertSnapshotEqual(extBefore, Snapshot(ext), segment + ": external directory changed.");

                    if (segment == "root") DeleteEntry(projectRoot);
                }
                finally
                {
                    DeleteRoot(root);
                    DeleteRoot(ext);
                }
            }
        }

        [Test]
        public void ReparsePointsAtManagedTargetLeavesAndBackupDirectoriesAreRejected()
        {
            string v1 = Fixture("package-v1.json");
            string v2 = Fixture("package-v2.json");
            var targets = new[]
            {
                "TutorialPacks/Lessons/lesson-versioned-card.json",
                "TutorialPacks/LessonPacks/fixture-versioned.json",
                "TutorialPacks/LessonPackBackups",
                "TutorialPacks/LessonPackBackups/fixture-versioned"
            };
            foreach (var relTarget in targets)
            {
                string root = NewTempRoot();
                string ext = NewTempRoot();
                try
                {
                    if (relTarget.StartsWith("TutorialPacks/LessonPackBackups", StringComparison.Ordinal))
                    {
                        var applied = TutorLessonPacks.Apply(v1, true, false, root);
                        Assert.IsTrue(applied.applied);
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.Combine(root, "TutorialPacks"));
                        string parent = Path.GetDirectoryName(relTarget.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.Combine(root, parent));
                    }
                    WriteFile(ext, "sentinel.txt", "TARGET-SENTINEL");
                    var extBefore = Snapshot(ext);
                    string link = Path.Combine(root, relTarget.Replace('/', Path.DirectorySeparatorChar));
                    MakeJunction(link, ext);

                    var preview = TutorLessonPacks.Inspect(v2, root, false);
                    AssertBlockedUnsafe(preview, relTarget);
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(v2, true, false, root));
                    AssertSnapshotEqual(extBefore, Snapshot(ext), relTarget + ": external target changed.");
                }
                finally
                {
                    DeleteRoot(root);
                    DeleteRoot(ext);
                }
            }
        }

        [Test]
        public void BoundedReadsRejectOversizedExistingLessonAndManifestFiles()
        {
            string root = NewTempRoot();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "TutorialPacks", "Lessons"));
                Directory.CreateDirectory(Path.Combine(root, "TutorialPacks", "LessonPacks"));
                string hugeLesson = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string hugeManifest = Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-versioned.json");
                File.WriteAllBytes(hugeLesson, Enumerable.Repeat((byte)' ', TutorLessonPacks.MaxExistingFileBytes + 1).ToArray());
                File.WriteAllBytes(hugeManifest, Enumerable.Repeat((byte)' ', TutorLessonPacks.MaxExistingFileBytes + 1).ToArray());
                WriteFile(root, ProgressRelative, ProgressSentinel);
                var before = Snapshot(root);

                var preview = TutorLessonPacks.Inspect(Fixture("package-v1.json"), root, false);
                Assert.AreEqual("blocked", preview.status);
                Assert.IsTrue(preview.conflicts.Any(c => c.code == "existing-unreadable" && c.blocksApply));
                Assert.IsTrue(preview.conflicts.Any(c => c.code == "manifest-unreadable" && c.blocksApply));
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(Fixture("package-v1.json"), true, false, root));
                AssertSnapshotEqual(before, Snapshot(root), "oversized reads");
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void RollbackFailurePreservesBackupsAndReportsAggregateError()
        {
            string root = NewTempRoot();
            try
            {
                string v1 = Fixture("package-v1.json");
                string v2 = Fixture("package-v2.json");
                WriteFile(root, ProgressRelative, ProgressSentinel);
                var first = TutorLessonPacks.Apply(v1, true, false, root);
                Assert.IsTrue(first.applied);
                var baseline = Snapshot(root);
                var baselineBackups = NewBackupFiles(root, Array.Empty<string>());
                string lessonPath = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string manifestPath = Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-versioned.json");
                byte[] originalLesson = File.ReadAllBytes(lessonPath);
                byte[] originalManifest = File.ReadAllBytes(manifestPath);
                string originalManifestText = File.ReadAllText(manifestPath);

                TutorLessonPacks.TestHooks.Reset();
                try
                {
                    TutorLessonPacks.TestHooks.BeforeCommit = rel =>
                    {
                        if (rel.EndsWith("/fixture-versioned.json", StringComparison.Ordinal))
                            throw new IOException("injected commit failure");
                    };
                    TutorLessonPacks.TestHooks.BeforeRollbackRestore = rel =>
                    {
                        if (rel.EndsWith("/lesson-versioned-card.json", StringComparison.Ordinal))
                            throw new IOException("injected restore failure");
                    };
                    var aggregate = Assert.Throws<AggregateException>(() => TutorLessonPacks.Apply(v2, true, false, root));
                    Assert.IsNotNull(aggregate);
                    Assert.GreaterOrEqual(aggregate.InnerExceptions.Count, 2);
                    Assert.IsTrue(aggregate.InnerExceptions.Any(e => e.Message.Contains("injected commit failure")));
                    Assert.IsTrue(aggregate.InnerExceptions.Any(e => e.Message.Contains("injected restore failure")));
                }
                finally { TutorLessonPacks.TestHooks.Reset(); }

                var newBackups = NewBackupFiles(root, baselineBackups);
                Assert.AreEqual(2, newBackups.Length, "Both created backups must be preserved after rollback failure.");
                var backupBytes = newBackups.Select(b => File.ReadAllBytes(Path.Combine(root, b.Replace('/', Path.DirectorySeparatorChar)))).ToArray();
                Assert.IsTrue(backupBytes.Any(b => b.SequenceEqual(originalLesson)), "Original lesson backup was not preserved.");
                Assert.IsTrue(backupBytes.Any(b => b.SequenceEqual(originalManifest)), "Original manifest backup was not preserved.");
                StringAssert.Contains("Versioned Card Basics", File.ReadAllText(lessonPath));
                Assert.AreEqual(originalManifestText, File.ReadAllText(manifestPath));
                Assert.IsFalse(File.ReadAllText(manifestPath).Contains("\"packVersion\": 2"));
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
                Assert.IsFalse(Snapshot(root).Keys.Any(k => k.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)), "Temporary staging files were left behind.");
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void RollbackDetectsInterveningLocalChangesForUpdatedAndCreatedFiles()
        {
            string v1 = Fixture("package-v1.json");
            string v2 = Fixture("package-v2.json");

            string root = NewTempRoot();
            try
            {
                WriteFile(root, ProgressRelative, ProgressSentinel);
                Assert.IsTrue(TutorLessonPacks.Apply(v1, true, false, root).applied);
                string lessonPath = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string manifestPath = Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-versioned.json");
                byte[] originalLesson = File.ReadAllBytes(lessonPath);
                string originalManifest = File.ReadAllText(manifestPath);
                var baselineBackups = NewBackupFiles(root, Array.Empty<string>());

                TutorLessonPacks.TestHooks.Reset();
                try
                {
                    TutorLessonPacks.TestHooks.AfterCommit = rel =>
                    {
                        if (rel.EndsWith("/lesson-versioned-card.json", StringComparison.Ordinal))
                            File.WriteAllText(lessonPath, "USER-LOCAL-EDIT-AFTER-COMMIT");
                    };
                    TutorLessonPacks.TestHooks.BeforeCommit = rel =>
                    {
                        if (rel.EndsWith("/fixture-versioned.json", StringComparison.Ordinal))
                            throw new IOException("stop after lesson commit");
                    };
                    var aggregate = Assert.Throws<AggregateException>(() => TutorLessonPacks.Apply(v2, true, false, root));
                    Assert.IsTrue(aggregate.InnerExceptions.Any(e => e.Message.Contains("changed after")));
                }
                finally { TutorLessonPacks.TestHooks.Reset(); }

                Assert.AreEqual("USER-LOCAL-EDIT-AFTER-COMMIT", File.ReadAllText(lessonPath), "Rollback overwrote an intervening local edit.");
                Assert.AreEqual(originalManifest, File.ReadAllText(manifestPath));
                var newBackups = NewBackupFiles(root, baselineBackups);
                Assert.AreEqual(2, newBackups.Length, "Backups must be preserved when intervening edits block rollback.");
                Assert.IsTrue(newBackups.Any(b => File.ReadAllBytes(Path.Combine(root, b.Replace('/', Path.DirectorySeparatorChar))).SequenceEqual(originalLesson)));
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
            }
            finally { DeleteRoot(root); }

            root = NewTempRoot();
            try
            {
                WriteFile(root, ProgressRelative, ProgressSentinel);
                string lessonPath = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string manifestPath = Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-versioned.json");
                TutorLessonPacks.TestHooks.Reset();
                try
                {
                    TutorLessonPacks.TestHooks.AfterCommit = rel =>
                    {
                        if (rel.EndsWith("/lesson-versioned-card.json", StringComparison.Ordinal))
                            File.WriteAllText(lessonPath, "USER-EDIT-OF-NEWLY-CREATED-FILE");
                    };
                    TutorLessonPacks.TestHooks.BeforeCommit = rel =>
                    {
                        if (rel.EndsWith("/fixture-versioned.json", StringComparison.Ordinal))
                            throw new IOException("stop after creating lesson");
                    };
                    var aggregate = Assert.Throws<AggregateException>(() => TutorLessonPacks.Apply(v1, true, false, root));
                    Assert.IsTrue(aggregate.InnerExceptions.Any(e => e.Message.Contains("changed after")));
                }
                finally { TutorLessonPacks.TestHooks.Reset(); }

                Assert.AreEqual("USER-EDIT-OF-NEWLY-CREATED-FILE", File.ReadAllText(lessonPath), "Rollback deleted or overwrote a locally edited new file.");
                Assert.IsFalse(File.Exists(manifestPath));
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
                Assert.IsFalse(Snapshot(root).Keys.Any(k => k.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void SuccessfulRollbackRestoresOriginalsAndRemovesItsOwnBackups()
        {
            string root = NewTempRoot();
            try
            {
                string v1 = Fixture("package-v1.json");
                string v2 = Fixture("package-v2.json");
                WriteFile(root, ProgressRelative, ProgressSentinel);
                Assert.IsTrue(TutorLessonPacks.Apply(v1, true, false, root).applied);
                string lessonPath = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string manifestPath = Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-versioned.json");
                byte[] originalLesson = File.ReadAllBytes(lessonPath);
                byte[] originalManifest = File.ReadAllBytes(manifestPath);
                var baselineFiles = Snapshot(root);
                var baselineBackups = NewBackupFiles(root, Array.Empty<string>());

                TutorLessonPacks.TestHooks.Reset();
                try
                {
                    TutorLessonPacks.TestHooks.BeforeCommit = rel =>
                    {
                        if (rel.EndsWith("/fixture-versioned.json", StringComparison.Ordinal))
                            throw new IOException("injected manifest commit failure");
                    };
                    var error = Assert.Throws<IOException>(() => TutorLessonPacks.Apply(v2, true, false, root));
                    Assert.IsNotNull(error);
                    StringAssert.Contains("injected manifest commit failure", error.Message);
                }
                finally { TutorLessonPacks.TestHooks.Reset(); }

                CollectionAssert.AreEqual(originalLesson, File.ReadAllBytes(lessonPath));
                CollectionAssert.AreEqual(originalManifest, File.ReadAllBytes(manifestPath));
                AssertSnapshotEqual(baselineFiles, Snapshot(root), "successful rollback");
                Assert.AreEqual(0, NewBackupFiles(root, baselineBackups).Length, "Rollback should delete backups after restoring successfully.");
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void StalePreviewFingerprintRejectsStateAndReplacementDriftWithoutWritesOrProgressMutation()
        {
            string root = NewTempRoot();
            try
            {
                string v1 = Fixture("package-v1.json");
                WriteFile(root, ProgressRelative, ProgressSentinel);
                var first = TutorLessonPacks.Inspect(v1, root, false);
                Assert.AreEqual("ready", first.status);
                Assert.IsFalse(string.IsNullOrEmpty(first.stateFingerprint));
                Assert.AreEqual(64, first.stateFingerprint.Length);
                Assert.IsFalse(first.stateFingerprint.Any(c => !((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))));
                Assert.IsFalse(JsonUtility.ToJson(first, false).Contains(root), "Preview must not leak the project root path.");
                var repeat = TutorLessonPacks.Inspect(v1, root, false);
                Assert.AreEqual(first.stateFingerprint, repeat.stateFingerprint, "Unchanged state must produce the same fingerprint.");

                WriteFile(root, "TutorialPacks/Lessons/lesson-versioned-card.json",
                    "{\"id\":\"versioned-card\",\"title\":\"Local User Lesson\",\"requires\":\"\",\"steps\":[{\"text\":\"Confirm the checkpoint object exists in the scene.\",\"target\":\"Checkpoint\",\"kind\":\"exists\"}]}");
                var withLocal = Snapshot(root);
                AssertThrowsContains<InvalidOperationException>(
                    () => TutorLessonPacks.Apply(v1, true, false, root, first.stateFingerprint), "preview-stale");
                AssertSnapshotEqual(withLocal, Snapshot(root), "stale state after local file creation");
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));

                var blocked = TutorLessonPacks.Inspect(v1, root, false);
                Assert.AreEqual("blocked", blocked.status);
                Assert.IsFalse(blocked.stateFingerprint == first.stateFingerprint);
                AssertThrowsContains<InvalidOperationException>(
                    () => TutorLessonPacks.Apply(v1, true, true, root, blocked.stateFingerprint), "preview-stale");
                AssertSnapshotEqual(withLocal, Snapshot(root), "stale replacement authorization flag");

                var replacement = TutorLessonPacks.Inspect(v1, root, true);
                Assert.AreEqual("ready", replacement.status);
                Assert.IsFalse(replacement.stateFingerprint == blocked.stateFingerprint);
                AssertThrowsContains<InvalidOperationException>(
                    () => TutorLessonPacks.Apply(v1, true, true, root, first.stateFingerprint), "preview-stale");
                AssertSnapshotEqual(withLocal, Snapshot(root), "stale initial preview");

                var applied = TutorLessonPacks.Apply(v1, true, true, root, replacement.stateFingerprint);
                Assert.IsTrue(applied.applied);
                Assert.IsFalse(applied.progressMutation);
                Assert.GreaterOrEqual(applied.backups.Length, 1);
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));

                var upToDate = TutorLessonPacks.Inspect(v1, root, false);
                Assert.AreEqual("up-to-date", upToDate.status);
                string installedLesson = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string originalInstalled = File.ReadAllText(installedLesson);
                File.WriteAllText(installedLesson, originalInstalled + "\n   ");
                var whitespaceDrift = TutorLessonPacks.Inspect(v1, root, false);
                Assert.AreEqual("up-to-date", whitespaceDrift.status);
                Assert.IsFalse(whitespaceDrift.stateFingerprint == upToDate.stateFingerprint, "Raw local file changes must change the fingerprint.");
                var driftSnapshot = Snapshot(root);
                AssertThrowsContains<InvalidOperationException>(
                    () => TutorLessonPacks.Apply(v1, true, false, root, upToDate.stateFingerprint), "preview-stale");
                AssertSnapshotEqual(driftSnapshot, Snapshot(root), "stale up-to-date preview");
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void ObjectiveIdsArePreservedExactlyWithoutHiddenProgressMutation()
        {
            string root = NewTempRoot();
            try
            {
                WriteFile(root, ProgressRelative, ProgressSentinel);
                string v1 = Fixture("package-v1.json");
                string v2 = Fixture("package-v2.json");
                var packageV1 = JsonUtility.FromJson<TutorLessonPacks.Package>(v1);
                var packageV2 = JsonUtility.FromJson<TutorLessonPacks.Package>(v2);
                var previewV1 = TutorLessonPacks.Inspect(v1, root, false);
                Assert.AreEqual("ready", previewV1.status);
                Assert.AreEqual(packageV1.lessons[0].objectives[0].id, previewV1.lessons.Single().objectiveIds[0]);
                Assert.IsFalse(File.Exists(Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json")));

                Assert.IsTrue(TutorLessonPacks.Apply(v1, true, false, root).applied);
                string lessonPath = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string manifestPath = Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-versioned.json");
                var manifestV1 = JsonUtility.FromJson<TutorLessonPacks.Manifest>(File.ReadAllText(manifestPath));
                CollectionAssert.AreEqual(packageV1.lessons[0].objectives.Select(o => o.id).ToArray(), manifestV1.lessons[0].objectiveIds);
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
                Assert.IsFalse(File.ReadAllText(lessonPath).Contains(ProgressRelative));

                var previewV2 = TutorLessonPacks.Inspect(v2, root, false);
                CollectionAssert.AreEqual(packageV2.lessons[0].objectives.Select(o => o.id).ToArray(), previewV2.lessons[0].objectiveIds);
                Assert.IsTrue(TutorLessonPacks.Apply(v2, true, false, root).applied);
                var manifestV2 = JsonUtility.FromJson<TutorLessonPacks.Manifest>(File.ReadAllText(manifestPath));
                CollectionAssert.AreEqual(packageV2.lessons[0].objectives.Select(o => o.id).ToArray(), manifestV2.lessons[0].objectiveIds);
                Assert.AreEqual(2, manifestV2.packVersion);
                Assert.AreEqual(ProgressSentinel, File.ReadAllText(Path.Combine(root, ProgressRelative.Replace('/', Path.DirectorySeparatorChar))));
            }
            finally { DeleteRoot(root); }
        }
    }
}
