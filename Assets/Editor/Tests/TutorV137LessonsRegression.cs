using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    public class TutorV137LessonsRegression
    {
        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private static string Fixture(string name)
        {
            return File.ReadAllText(Path.Combine(ProjectRoot, "TutorialPacks", "LessonPackFixtures", name));
        }

        private static string NewTempRoot()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-v137-lessons-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void DeleteRoot(string root)
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); }
            catch (Exception) { }
        }

        private static string Relative(string root, string full)
        {
            return full.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
        }

        private static Dictionary<string, string> Snapshot(string root)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!Directory.Exists(root)) return map;
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                map[Relative(root, file)] = Convert.ToBase64String(File.ReadAllBytes(file));
            return map;
        }

        private static void AssertSnapshotEqual(Dictionary<string, string> before, Dictionary<string, string> after)
        {
            Assert.AreEqual(before.Count, after.Count, "File count changed unexpectedly.");
            foreach (var pair in before)
            {
                Assert.IsTrue(after.ContainsKey(pair.Key), "Missing file after operation: " + pair.Key);
                Assert.AreEqual(pair.Value, after[pair.Key], "File bytes changed unexpectedly: " + pair.Key);
            }
        }

        private static string[] Codes(TutorLessonPacks.Preview preview)
        {
            return preview.issues.Select(i => i.code).ToArray();
        }

        private static string[] ConflictCodes(TutorLessonPacks.Preview preview)
        {
            return preview.conflicts.Select(c => c.code).ToArray();
        }

        private static void WriteFile(string root, string rel, string text)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, text);
        }

        private static TutorLessonPacks.Package MakePackage(string packageId, params string[] lessonIds)
        {
            var lessons = new List<TutorLessonPacks.Lesson>();
            foreach (var id in lessonIds)
            {
                lessons.Add(new TutorLessonPacks.Lesson
                {
                    id = id,
                    title = "Generated Lesson " + id,
                    requires = "",
                    version = 1,
                    objectives = new[]
                    {
                        new TutorLessonPacks.Objective
                        {
                            id = id + "-obj-1",
                            text = "Confirm the checkpoint exists.",
                            step = 0
                        }
                    },
                    steps = new[]
                    {
                        new Lessons.Step
                        {
                            text = "Confirm the checkpoint object exists in the scene.",
                            target = "Checkpoint",
                            kind = "exists",
                            component = "",
                            hint = "",
                            value = "",
                            property = "",
                            alternatives = Array.Empty<string>(),
                            position = Vector3.zero,
                            tolerance = 0f
                        }
                    }
                });
            }
            return new TutorLessonPacks.Package
            {
                schema = TutorLessonPacks.Schema,
                formatVersion = TutorLessonPacks.FormatVersion,
                id = packageId,
                packVersion = 1,
                title = "Generated Package " + packageId,
                author = "Test Author",
                exportedUtc = "",
                lessons = lessons.ToArray()
            };
        }

        [Test]
        public void TemplatesProduceValidStableDraftsUsingRuntimeKindsAndProjectFacts()
        {
            string root = NewTempRoot();
            try
            {
                WriteFile(root, "Assets/Scenes/Demo.unity", "scene");
                WriteFile(root, "Assets/Scripts/PlayerMovement.cs", "class PlayerMovement {}");
                WriteFile(root, "Assets/Prefabs/Portal.prefab", "prefab");
                WriteFile(root, "Packages/manifest.json", "{\"dependencies\":{\"com.unity.inputsystem\":\"1.20.1\",\"com.unity.modules.ai\":\"1.0.0\"}}");
                WriteFile(root, "UserSettings/TutorLessons-v1.json", "{\"keep\":true}");
                var baseline = Snapshot(root);

                var templates = TutorLessonDrafts.Templates();
                Assert.AreEqual(4, templates.Length);
                Assert.AreEqual(1, templates.Count(t => t.projectAware));
                var draftLessonIds = new List<string>();
                foreach (var template in templates)
                {
                    var draft = TutorLessonDrafts.CreateDraft(template.id, null, "Teacher One", root);
                    Assert.IsTrue(draft.generated);
                    Assert.IsFalse(draft.written);
                    Assert.IsFalse(draft.autoImported);
                    Assert.IsFalse(draft.progressMutation);
                    Assert.IsTrue(draft.explicitApprovalRequired);
                    Assert.IsTrue(draft.preview.readOnly);
                    Assert.IsTrue(draft.preview.hintsRedacted);
                    Assert.IsFalse(draft.preview.progressMutation);
                    Assert.IsTrue(draft.preview.explicitApprovalRequired);
                    Assert.IsTrue(draft.preview.valid, template.id);
                    Assert.IsTrue(draft.preview.portable, template.id);
                    Assert.AreEqual("ready", draft.preview.status, template.id);
                    Assert.AreEqual(1, draft.preview.lessonCount, template.id);
                    Assert.AreEqual(1, draft.package.lessons.Length);
                    var lesson = draft.package.lessons[0];
                    Assert.AreEqual(lesson.steps.Length, lesson.objectives.Length);
                    for (int i = 0; i < lesson.steps.Length; i++)
                    {
                        Assert.IsTrue(RuntimeChecks.Supports(lesson.steps[i].kind), "Unsupported draft kind: " + lesson.steps[i].kind);
                        Assert.AreEqual(i, lesson.objectives[i].step);
                    }
                    Assert.AreEqual(lesson.id + "-obj-1", lesson.objectives[0].id);
                    var second = TutorLessonDrafts.CreateDraft(template.id, null, "Teacher One", root);
                    Assert.AreEqual(lesson.id, second.package.lessons[0].id);
                    CollectionAssert.AreEqual(
                        lesson.objectives.Select(o => o.id).ToArray(),
                        second.package.lessons[0].objectives.Select(o => o.id).ToArray());
                    Assert.AreEqual(draft.package.author, second.package.author);
                    draftLessonIds.Add(lesson.id);
                    string previewJson = JsonUtility.ToJson(draft.preview, false);
                    Assert.IsFalse(previewJson.Contains(root), "Preview leaked an absolute path.");
                    foreach (var fact in draft.project.scenes.Concat(draft.project.scripts).Concat(draft.project.prefabs))
                    {
                        Assert.IsTrue(fact.StartsWith("Assets/", StringComparison.Ordinal), fact);
                        Assert.IsTrue(File.Exists(Path.Combine(root, fact.Replace('/', Path.DirectorySeparatorChar))), fact);
                    }
                    if (template.id == TutorLessonDrafts.ProjectTourId)
                    {
                        Assert.AreEqual(4, lesson.steps.Length);
                        Assert.AreEqual("Assets/Scenes/Demo.unity", lesson.steps[0].target);
                        Assert.AreEqual("sceneOpen", lesson.steps[0].kind);
                        Assert.AreEqual("Assets/Scripts/PlayerMovement.cs", lesson.steps[1].target);
                        Assert.AreEqual("scriptAsset", lesson.steps[1].kind);
                        Assert.AreEqual("Assets/Prefabs/Portal.prefab", lesson.steps[2].target);
                        Assert.AreEqual("asset", lesson.steps[2].kind);
                        Assert.AreEqual("com.unity.inputsystem", lesson.steps[3].target);
                        Assert.AreEqual("package", lesson.steps[3].kind);
                        Assert.AreEqual(1, draft.project.scenesFound);
                        Assert.AreEqual(1, draft.project.scriptsFound);
                        Assert.AreEqual(1, draft.project.prefabsFound);
                        Assert.AreEqual(1, draft.project.packagesFound);
                    }
                }
                Assert.AreEqual(4, draftLessonIds.Distinct().Count());

                var blocked = TutorLessonDrafts.CreateDraft(TutorLessonDrafts.CreateCheckpointId, "custom-check", "", root, "missing-lesson");
                Assert.IsTrue(blocked.preview.valid);
                Assert.IsTrue(blocked.preview.portable);
                Assert.AreEqual("blocked", blocked.preview.status);
                CollectionAssert.Contains(blocked.preview.missingDependencies, "missing-lesson");
                CollectionAssert.Contains(Codes(blocked.preview), "missing-prerequisite");

                var package = TutorLessonDrafts.CreatePackage(TutorLessonDrafts.ColliderTriggerId, "collider-custom", "Teacher One", root);
                Assert.AreEqual("first-object", package.lessons[0].requires);
                Assert.AreEqual("component", package.lessons[0].steps[0].kind);
                Assert.IsTrue(package.lessons[0].steps[0].alternatives.Contains("SphereCollider"));
                Assert.IsTrue(RuntimeChecks.Supports(package.lessons[0].steps[0].kind));
                Assert.IsTrue(RuntimeChecks.Supports(package.lessons[0].steps[1].kind));

                Assert.Throws<ArgumentException>(() => TutorLessonDrafts.CreateDraft("unknown-template", null, "", root));
                Assert.Throws<ArgumentException>(() => TutorLessonDrafts.CreateDraft(TutorLessonDrafts.CreateCheckpointId, "Bad Id", "", root));
                Assert.Throws<ArgumentException>(() => TutorLessonDrafts.CreateDraft(TutorLessonDrafts.CreateCheckpointId, "ok-id", "", root, "ok-id"));
                Assert.Throws<ArgumentException>(() => TutorLessonDrafts.CreateDraft(TutorLessonDrafts.CreateCheckpointId, "ok-id", "", root, "Bad Prereq"));
                Assert.Throws<ArgumentException>(() => TutorLessonDrafts.CreateDraft(TutorLessonDrafts.CreateCheckpointId, "ok-id", "pass" + "word", root));
                AssertSnapshotEqual(baseline, Snapshot(root));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void RealProjectProbeAndProjectTourDraftAreReadOnlyAndValid()
        {
            var facts = TutorLessonDrafts.ProbeProject(ProjectRoot);
            Assert.IsTrue(facts.readOnly);
            Assert.IsTrue(facts.bounded);
            Assert.IsTrue(facts.filesScanned > 0);
            Assert.IsTrue(facts.scenes.Length > 0);
            Assert.IsTrue(facts.scripts.Length > 0);
            Assert.IsTrue(facts.prefabs.Length > 0);
            Assert.IsTrue(facts.packages.Length > 0);
            foreach (var fact in facts.scenes.Concat(facts.scripts).Concat(facts.prefabs))
            {
                Assert.IsTrue(fact.StartsWith("Assets/", StringComparison.Ordinal), fact);
                Assert.IsTrue(File.Exists(Path.Combine(ProjectRoot, fact.Replace('/', Path.DirectorySeparatorChar))), fact);
            }
            Assert.IsFalse(JsonUtility.ToJson(facts, false).Contains(ProjectRoot));
            var before = Snapshot(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons"));
            var draft = TutorLessonDrafts.CreateDraft(TutorLessonDrafts.ProjectTourId, null, "", ProjectRoot);
            Assert.IsTrue(draft.preview.valid);
            Assert.IsTrue(draft.preview.portable);
            Assert.IsTrue(draft.package.lessons[0].steps.All(s => RuntimeChecks.Supports(s.kind)));
            Assert.IsFalse(draft.written);
            AssertSnapshotEqual(before, Snapshot(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons")));
        }

        [Test]
        public void PreviewValidFixtureIsReadOnlyAndRedactsHints()
        {
            string root = NewTempRoot();
            try
            {
                WriteFile(root, "Assets/Keep.txt", "keep-asset");
                WriteFile(root, "UserSettings/TutorLessons-v1.json", "{\"keep\":\"progress\"}");
                var baseline = Snapshot(root);
                string json = Fixture("valid-multi-solution-prerequisites.json");
                var preview = TutorLessonPacks.Inspect(json, root);
                Assert.AreEqual(TutorLessonPacks.PreviewSchema, preview.schema);
                Assert.IsTrue(preview.valid);
                Assert.IsTrue(preview.portable);
                Assert.AreEqual("ready", preview.status);
                Assert.AreEqual("fixture-multi", preview.packageId);
                Assert.AreEqual(3, preview.packVersion);
                Assert.AreEqual(3, preview.lessonCount);
                Assert.AreEqual(8, preview.stepCount);
                Assert.AreEqual(8, preview.objectiveCount);
                Assert.AreEqual(64, preview.packageSha256.Length);
                Assert.IsTrue(preview.readOnly);
                Assert.IsTrue(preview.hintsRedacted);
                Assert.IsFalse(preview.progressMutation);
                Assert.IsTrue(preview.explicitApprovalRequired);
                Assert.IsFalse(preview.requiresReplace);
                Assert.AreEqual(0, preview.issues.Length);
                Assert.AreEqual(0, preview.conflicts.Length);
                Assert.AreEqual(0, preview.missingDependencies.Length);
                Assert.AreEqual(3, preview.lessons.Length);
                Assert.AreEqual("fixture-base", preview.lessons[0].id);
                Assert.AreEqual("first-object", preview.lessons[0].requires);
                Assert.AreEqual("fixture-branch-a", preview.lessons[1].id);
                Assert.AreEqual("fixture-base", preview.lessons[1].requires);
                Assert.AreEqual("fixture-branch-b", preview.lessons[2].id);
                Assert.AreEqual("create", preview.lessons[0].action);
                Assert.IsTrue(preview.items.Length > 0 && preview.items.Length <= TutorLessonPacks.MaxItems);
                string serialized = JsonUtility.ToJson(preview, false);
                Assert.IsFalse(serialized.Contains("PRIVATE_FIXTURE_HINT_ONE"));
                Assert.IsFalse(serialized.Contains("PRIVATE_FIXTURE_HINT_TWO"));
                Assert.IsFalse(serialized.Contains(root));
                var replacedPreview = TutorLessonPacks.Inspect(json, root, true);
                Assert.AreEqual("ready", replacedPreview.status);
                AssertSnapshotEqual(baseline, Snapshot(root));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void PreviewRejectsMalformedAndMaliciousPackagesWithoutLeakingContent()
        {
            string root = NewTempRoot();
            try
            {
                var baseline = Snapshot(root);
                var malformed = TutorLessonPacks.Inspect(Fixture("invalid-malformed.json"), root);
                Assert.IsFalse(malformed.valid);
                Assert.IsFalse(malformed.portable);
                Assert.AreEqual("invalid", malformed.status);
                CollectionAssert.Contains(Codes(malformed), "json");

                var huge = TutorLessonPacks.Inspect(new string('x', TutorLessonPacks.MaxPackageChars + 1), root);
                Assert.IsFalse(huge.valid);
                CollectionAssert.Contains(Codes(huge), "package-size");
                CollectionAssert.Contains(Codes(TutorLessonPacks.Inspect("", root)), "package-size");

                var schema = TutorLessonPacks.Inspect(Fixture("invalid-schema-version.json"), root);
                Assert.IsFalse(schema.valid);
                Assert.IsFalse(schema.portable);
                Assert.AreEqual("invalid", schema.status);
                CollectionAssert.Contains(Codes(schema), "schema");
                CollectionAssert.Contains(Codes(schema), "format-version");
                CollectionAssert.Contains(Codes(schema), "pack-version");

                var parsedValid = JsonUtility.FromJson<TutorLessonPacks.Package>(Fixture("valid-multi-solution-prerequisites.json"));
                var omitted = new TutorLessonPacks.Package
                {
                    id = "fixture-omitted-fields",
                    title = "Omitted Fields",
                    author = "",
                    exportedUtc = "",
                    lessons = new[] { parsedValid.lessons[0] }
                };
                var omittedPreview = TutorLessonPacks.Inspect(JsonUtility.ToJson(omitted), root);
                Assert.IsFalse(omittedPreview.valid);
                Assert.IsFalse(omittedPreview.portable);
                Assert.AreEqual("invalid", omittedPreview.status);
                CollectionAssert.Contains(Codes(omittedPreview), "schema");
                CollectionAssert.Contains(Codes(omittedPreview), "format-version");
                CollectionAssert.Contains(Codes(omittedPreview), "pack-version");

                string maliciousJson = Fixture("invalid-malicious.json");
                var malicious = TutorLessonPacks.Inspect(maliciousJson, root);
                Assert.IsFalse(malicious.valid);
                Assert.IsFalse(malicious.portable);
                Assert.AreEqual("invalid", malicious.status);
                string[] codes = Codes(malicious);
                foreach (var expected in new[]
                {
                    "author", "objective-duplicate", "objective-step", "objective-unmapped", "self-prerequisite",
                    "portable-unsafe-target", "portable-property-format", "portable-prefab-path", "portable-hint-length"
                })
                    CollectionAssert.Contains(codes, expected);
                Assert.AreEqual(0, malicious.lessons.Length);
                Assert.AreEqual("anonymous", malicious.author);
                string serialized = JsonUtility.ToJson(malicious, false);
                Assert.IsFalse(serialized.Contains("PRIVATE_HINT_SENTINEL"));
                Assert.IsFalse(serialized.Contains("PRIVATE_STEP_SENTINEL"));
                Assert.IsFalse(serialized.Contains("pass" + "word"));
                Assert.IsFalse(serialized.Contains("Assets/../secret.txt"));
                Assert.IsFalse(serialized.Contains("Packages/manifest.json"));
                Assert.IsFalse(serialized.Contains(root));
                Assert.Throws<InvalidDataException>(() => TutorLessonPacks.Apply(maliciousJson, true, true, root));
                AssertSnapshotEqual(baseline, Snapshot(root));

                var package = JsonUtility.FromJson<TutorLessonPacks.Package>(Fixture("valid-multi-solution-prerequisites.json"));
                package.lessons.First(l => l.id == "fixture-base").requires = "fixture-branch-a";
                package.lessons.First(l => l.id == "fixture-branch-a").requires = "fixture-base";
                var cycle = TutorLessonPacks.Inspect(JsonUtility.ToJson(package), root);
                Assert.IsFalse(cycle.valid);
                Assert.AreEqual("invalid", cycle.status);
                CollectionAssert.Contains(Codes(cycle), "prerequisite-cycle");

                var missingPackage = JsonUtility.FromJson<TutorLessonPacks.Package>(Fixture("package-v1.json"));
                missingPackage.lessons[0].requires = "absent-lesson";
                string missingJson = JsonUtility.ToJson(missingPackage);
                var missing = TutorLessonPacks.Inspect(missingJson, root);
                Assert.IsTrue(missing.valid);
                Assert.IsTrue(missing.portable);
                Assert.AreEqual("blocked", missing.status);
                CollectionAssert.Contains(missing.missingDependencies, "absent-lesson");
                CollectionAssert.Contains(Codes(missing), "missing-prerequisite");
                Assert.IsTrue(missing.issues.First(i => i.code == "missing-prerequisite").blocking);
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(missingJson, true, true, root));
                AssertSnapshotEqual(baseline, Snapshot(root));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void ApplyRequiresExplicitApprovalWritesSafeFilesAndIsIdempotent()
        {
            string root = NewTempRoot();
            try
            {
                WriteFile(root, "Assets/Keep.txt", "keep-asset");
                WriteFile(root, "UserSettings/TutorLessons-v1.json", "{\"keep\":\"progress\"}");
                var baseline = Snapshot(root);
                string json = Fixture("valid-multi-solution-prerequisites.json");
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(json, false, false, root));
                AssertSnapshotEqual(baseline, Snapshot(root));

                var result = TutorLessonPacks.Apply(json, true, false, root);
                Assert.AreEqual(TutorLessonPacks.ApplySchema, result.schema);
                Assert.IsTrue(result.applied);
                Assert.IsFalse(result.upToDate);
                Assert.IsTrue(result.approved);
                Assert.IsFalse(result.progressMutation);
                Assert.IsTrue(result.reloadRequired);
                Assert.AreEqual("fixture-multi", result.packageId);
                Assert.AreEqual(3, result.packVersion);
                Assert.AreEqual(64, result.packageSha256.Length);
                Assert.AreEqual(4, result.writtenFiles.Length);
                Assert.AreEqual(0, result.backups.Length);
                Assert.AreEqual(0, result.unchangedLessons.Length);
                Assert.IsTrue(result.writtenFiles.Contains("TutorialPacks/Lessons/lesson-fixture-base.json"));
                Assert.IsTrue(result.writtenFiles.Contains("TutorialPacks/Lessons/lesson-fixture-branch-a.json"));
                Assert.IsTrue(result.writtenFiles.Contains("TutorialPacks/Lessons/lesson-fixture-branch-b.json"));
                Assert.IsTrue(result.writtenFiles.Contains("TutorialPacks/LessonPacks/fixture-multi.json"));
                foreach (var file in result.writtenFiles)
                    Assert.IsTrue(File.Exists(Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar))), file);

                var packs = new List<Lessons.Pack>();
                foreach (var id in new[] { "fixture-base", "fixture-branch-a", "fixture-branch-b" })
                {
                    string raw = File.ReadAllText(Path.Combine(root, "TutorialPacks", "Lessons", "lesson-" + id + ".json"));
                    var pack = JsonUtility.FromJson<Lessons.Pack>(raw);
                    Assert.AreEqual(id, pack.id);
                    packs.Add(pack);
                }
                var all = Lessons.Starter().Concat(packs).ToArray();
                Assert.AreEqual(all.Length, Lessons.Validate(all).Length);
                foreach (var pack in packs)
                {
                    var portableIssues = TutorTeaching.ValidatePortable(new Lessons.Pack { id = pack.id, title = pack.title, requires = "", steps = pack.steps });
                    Assert.AreEqual(0, portableIssues.Length, pack.id);
                }
                var manifest = JsonUtility.FromJson<TutorLessonPacks.Manifest>(
                    File.ReadAllText(Path.Combine(root, "TutorialPacks", "LessonPacks", "fixture-multi.json")));
                Assert.AreEqual(TutorLessonPacks.ManifestSchema, manifest.schema);
                Assert.AreEqual("fixture-multi", manifest.packageId);
                Assert.AreEqual(3, manifest.packVersion);
                Assert.AreEqual(result.packageSha256, manifest.packageSha256);
                Assert.AreEqual(3, manifest.lessons.Length);
                Assert.IsTrue(manifest.lessons.All(l => l.sourceSha256.Length == 64 && l.packSha256.Length == 64 && l.objectiveIds.Length > 0));
                Assert.AreEqual("{\"keep\":\"progress\"}", File.ReadAllText(Path.Combine(root, "UserSettings", "TutorLessons-v1.json")));
                Assert.AreEqual("keep-asset", File.ReadAllText(Path.Combine(root, "Assets", "Keep.txt")));

                var afterApply = Snapshot(root);
                var upToDatePreview = TutorLessonPacks.Inspect(json, root);
                Assert.AreEqual("up-to-date", upToDatePreview.status);
                Assert.IsTrue(upToDatePreview.valid);
                Assert.IsTrue(upToDatePreview.portable);
                Assert.AreEqual(0, upToDatePreview.conflicts.Length);
                var second = TutorLessonPacks.Apply(json, true, false, root);
                Assert.IsFalse(second.applied);
                Assert.IsTrue(second.upToDate);
                Assert.IsFalse(second.reloadRequired);
                Assert.AreEqual(0, second.writtenFiles.Length);
                Assert.AreEqual(0, second.backups.Length);
                Assert.AreEqual(3, second.unchangedLessons.Length);
                AssertSnapshotEqual(afterApply, Snapshot(root));

                var builtinPackage = MakePackage("fixture-builtin-collision", "first-object");
                string builtinJson = JsonUtility.ToJson(builtinPackage);
                var builtinPreview = TutorLessonPacks.Inspect(builtinJson, root);
                Assert.IsTrue(builtinPreview.valid);
                Assert.AreEqual("blocked", builtinPreview.status);
                CollectionAssert.Contains(ConflictCodes(builtinPreview), "builtin-lesson");
                Assert.IsTrue(builtinPreview.conflicts.First(c => c.code == "builtin-lesson").blocksApply);
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(builtinJson, true, true, root));
                AssertSnapshotEqual(afterApply, Snapshot(root));

                var atomicPackage = MakePackage("fixture-atomic-collision", "new-atomic-lesson", "first-object");
                string atomicJson = JsonUtility.ToJson(atomicPackage);
                var atomicPreview = TutorLessonPacks.Inspect(atomicJson, root);
                Assert.AreEqual("blocked", atomicPreview.status);
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(atomicJson, true, true, root));
                Assert.IsFalse(File.Exists(Path.Combine(root, "TutorialPacks", "Lessons", "lesson-new-atomic-lesson.json")));
                AssertSnapshotEqual(afterApply, Snapshot(root));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void VersionsBackupsExplicitReplacementAndProgressPreservation()
        {
            string root = NewTempRoot();
            try
            {
                const string progressText = "{\"keep\":\"progress-sentinel\"}";
                WriteFile(root, "Assets/Keep.txt", "asset-sentinel");
                WriteFile(root, "UserSettings/TutorLessons-v1.json", progressText);
                string progressPath = Path.Combine(root, "UserSettings", "TutorLessons-v1.json");
                string v1 = Fixture("package-v1.json");
                string v2 = Fixture("package-v2.json");
                string drift = Fixture("package-v2-same-version-drift.json");

                var applyV1 = TutorLessonPacks.Apply(v1, true, false, root);
                Assert.IsTrue(applyV1.applied);
                Assert.AreEqual(2, applyV1.writtenFiles.Length);
                Assert.AreEqual("up-to-date", TutorLessonPacks.Inspect(v1, root).status);
                string lessonPath = Path.Combine(root, "TutorialPacks", "Lessons", "lesson-versioned-card.json");
                string oldLessonRaw = File.ReadAllText(lessonPath);
                var oldPack = JsonUtility.FromJson<Lessons.Pack>(oldLessonRaw);

                var applyV2 = TutorLessonPacks.Apply(v2, true, false, root);
                Assert.IsTrue(applyV2.applied);
                Assert.AreEqual(2, applyV2.writtenFiles.Length);
                Assert.AreEqual(2, applyV2.backups.Length);
                foreach (var backup in applyV2.backups)
                {
                    Assert.IsTrue(backup.StartsWith("TutorialPacks/LessonPackBackups/fixture-versioned/", StringComparison.Ordinal), backup);
                    Assert.IsTrue(File.Exists(Path.Combine(root, backup.Replace('/', Path.DirectorySeparatorChar))), backup);
                }
                string backupLesson = applyV2.backups.First(b => b.EndsWith("-lesson-versioned-card.json", StringComparison.Ordinal));
                Assert.AreEqual(oldLessonRaw, File.ReadAllText(Path.Combine(root, backupLesson.Replace('/', Path.DirectorySeparatorChar))));
                string newLessonRaw = File.ReadAllText(lessonPath);
                var newPack = JsonUtility.FromJson<Lessons.Pack>(newLessonRaw);
                Assert.AreEqual(3, newPack.steps.Length);
                Assert.AreEqual(progressText, File.ReadAllText(progressPath));
                Assert.AreEqual("asset-sentinel", File.ReadAllText(Path.Combine(root, "Assets", "Keep.txt")));

                var book = new Lessons.Book { selected = oldPack.id, items = new List<Lessons.Progress>() };
                var oldProgress = book.For(oldPack);
                oldProgress.index = 2;
                oldProgress.hint = true;
                var newProgress = book.For(newPack);
                Assert.AreEqual(2, oldProgress.index);
                Assert.IsTrue(oldProgress.hint);
                Assert.AreEqual(0, newProgress.index);
                Assert.IsFalse(newProgress.hint);
                Assert.AreEqual(2, book.items.Count);
                Assert.IsTrue(book.items.Any(p => p.id == oldPack.id && p.version == oldProgress.version && p.index == 2 && p.hint));

                var afterV2 = Snapshot(root);
                Assert.AreEqual("up-to-date", TutorLessonPacks.Inspect(v2, root).status);
                Assert.AreEqual("up-to-date", TutorLessonPacks.Inspect(v2, root, true).status);

                var downgrade = TutorLessonPacks.Inspect(v1, root);
                Assert.IsTrue(downgrade.valid);
                Assert.IsTrue(downgrade.portable);
                Assert.AreEqual("blocked", downgrade.status);
                CollectionAssert.Contains(ConflictCodes(downgrade), "package-downgrade");
                Assert.IsTrue(downgrade.conflicts.First(c => c.code == "package-downgrade").blocksApply);
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(v1, true, true, root));
                AssertSnapshotEqual(afterV2, Snapshot(root));

                var driftPreview = TutorLessonPacks.Inspect(drift, root);
                Assert.AreEqual("blocked", driftPreview.status);
                CollectionAssert.Contains(ConflictCodes(driftPreview), "package-content-drift");
                CollectionAssert.Contains(ConflictCodes(driftPreview), "lesson-content-drift");
                Assert.IsTrue(driftPreview.conflicts.All(c => c.blocksApply));
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(drift, true, true, root));
                AssertSnapshotEqual(afterV2, Snapshot(root));

                var tampered = JsonUtility.FromJson<Lessons.Pack>(File.ReadAllText(lessonPath));
                tampered.title = "Tampered Local Lesson";
                File.WriteAllText(lessonPath, JsonUtility.ToJson(tampered, true));
                var tamperedSnapshot = Snapshot(root);
                var modified = TutorLessonPacks.Inspect(v2, root);
                Assert.AreEqual("blocked", modified.status);
                CollectionAssert.Contains(ConflictCodes(modified), "installed-file-modified");
                Assert.IsTrue(modified.conflicts.First(c => c.code == "installed-file-modified").requiresReplace);
                Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(v2, true, false, root));
                AssertSnapshotEqual(tamperedSnapshot, Snapshot(root));
                var restored = TutorLessonPacks.Apply(v2, true, true, root);
                Assert.IsTrue(restored.applied);
                Assert.IsTrue(restored.backups.Length >= 1);
                Assert.AreEqual("Versioned Card Basics", JsonUtility.FromJson<Lessons.Pack>(File.ReadAllText(lessonPath)).title);
                Assert.AreEqual(progressText, File.ReadAllText(progressPath));

                string localRoot = NewTempRoot();
                try
                {
                    WriteFile(localRoot, "UserSettings/TutorLessons-v1.json", progressText);
                    string localRel = "TutorialPacks/Lessons/lesson-local-existing.json";
                    string localRaw = "{\"id\":\"local-existing\",\"title\":\"Local Existing\",\"requires\":\"\",\"steps\":[{\"text\":\"Keep local.\",\"target\":\"Checkpoint\",\"kind\":\"exists\"}]}";
                    WriteFile(localRoot, localRel, localRaw);
                    var localPackage = MakePackage("fixture-local", "local-existing");
                    string localJson = JsonUtility.ToJson(localPackage);
                    var beforeLocal = Snapshot(localRoot);
                    var localPreview = TutorLessonPacks.Inspect(localJson, localRoot);
                    Assert.IsTrue(localPreview.valid);
                    Assert.AreEqual("blocked", localPreview.status);
                    CollectionAssert.Contains(ConflictCodes(localPreview), "existing-local");
                    Assert.IsTrue(localPreview.requiresReplace);
                    Assert.IsTrue(localPreview.conflicts.First(c => c.code == "existing-local").requiresReplace);
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(localJson, true, false, localRoot));
                    AssertSnapshotEqual(beforeLocal, Snapshot(localRoot));
                    var localReplaced = TutorLessonPacks.Apply(localJson, true, true, localRoot);
                    Assert.IsTrue(localReplaced.applied);
                    Assert.AreEqual(1, localReplaced.backups.Length);
                    string localBackup = localReplaced.backups[0];
                    Assert.IsTrue(localBackup.StartsWith("TutorialPacks/LessonPackBackups/fixture-local/", StringComparison.Ordinal));
                    Assert.AreEqual(localRaw, File.ReadAllText(Path.Combine(localRoot, localBackup.Replace('/', Path.DirectorySeparatorChar))));
                    Assert.AreEqual(progressText, File.ReadAllText(Path.Combine(localRoot, "UserSettings", "TutorLessons-v1.json")));

                    var foreignPackage = MakePackage("fixture-foreign", "local-existing");
                    foreignPackage.lessons[0].title = "Foreign Replacement";
                    string foreignJson = JsonUtility.ToJson(foreignPackage);
                    var afterLocal = Snapshot(localRoot);
                    var foreignPreview = TutorLessonPacks.Inspect(foreignJson, localRoot);
                    Assert.AreEqual("blocked", foreignPreview.status);
                    CollectionAssert.Contains(ConflictCodes(foreignPreview), "foreign-lesson");
                    Assert.IsTrue(foreignPreview.conflicts.First(c => c.code == "foreign-lesson").requiresReplace);
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPacks.Apply(foreignJson, true, false, localRoot));
                    AssertSnapshotEqual(afterLocal, Snapshot(localRoot));
                    var foreignApplied = TutorLessonPacks.Apply(foreignJson, true, true, localRoot);
                    Assert.IsTrue(foreignApplied.applied);
                    Assert.IsTrue(foreignApplied.backups.Length >= 1);
                    Assert.AreEqual("Foreign Replacement", JsonUtility.FromJson<Lessons.Pack>(
                        File.ReadAllText(Path.Combine(localRoot, "TutorialPacks", "Lessons", "lesson-local-existing.json"))).title);
                    Assert.AreEqual(progressText, File.ReadAllText(Path.Combine(localRoot, "UserSettings", "TutorLessons-v1.json")));
                }
                finally { DeleteRoot(localRoot); }
            }
            finally { DeleteRoot(root); }
        }
    }
}
