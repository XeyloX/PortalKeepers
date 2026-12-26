using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV137IntegrationRegression
    {
        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        private static string NewTrustPath(string label)
        {
            return Path.Combine(Path.GetTempPath(), "tutor-v137-integration-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");
        }

        private static LocalBridge.Request TrustedRequest(TutorAutomation.TrustConfig trust, string action)
        {
            return new LocalBridge.Request {id = Guid.NewGuid().ToString("N"), action = action, clientId = trust.clientId, trustKey = trust.trustKey};
        }

        private static void RunPoll()
        {
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            var field = typeof(LocalBridge).GetField("next", flags);
            Assert.IsNotNull(field, "LocalBridge.next should exist");
            field.SetValue(null, 0d);
            typeof(LocalBridge).GetMethod("Poll", flags).Invoke(null, null);
        }

        private static LocalBridge.Response Send(LocalBridge.Request request)
        {
            Directory.CreateDirectory(LocalBridge.Root);
            string path = Path.Combine(LocalBridge.Root, "request.json");
            string staging = Path.Combine(LocalBridge.Root, request.id + ".staging");
            File.WriteAllText(staging, JsonUtility.ToJson(request));
            if (File.Exists(path)) File.Delete(path);
            File.Move(staging, path);
            RunPoll();
            string output = Path.Combine(LocalBridge.Root, request.id + ".json");
            Assert.IsTrue(File.Exists(output), "Expected response " + output);
            return JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output));
        }

        private static void CleanupResponse(string id)
        {
            try { string path = Path.Combine(LocalBridge.Root, id + ".json"); if (File.Exists(path)) File.Delete(path); } catch { }
            try { string conflict = Path.Combine(LocalBridge.Root, id + ".conflict.json"); if (File.Exists(conflict)) File.Delete(conflict); } catch { }
        }

        private static string LessonPackJson(string packageId, string lessonId, string title)
        {
            var package = new TutorLessonPacks.Package
            {
                schema = TutorLessonPacks.Schema,
                formatVersion = TutorLessonPacks.FormatVersion,
                id = packageId,
                packVersion = 1,
                title = "Integration Package " + packageId,
                author = "Integration Author",
                exportedUtc = "",
                lessons = new[]
                {
                    new TutorLessonPacks.Lesson
                    {
                        id = lessonId,
                        title = title,
                        requires = "",
                        version = 1,
                        objectives = new[]
                        {
                            new TutorLessonPacks.Objective
                            {
                                id = lessonId + "-obj-1",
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
                                hint = "PRIVATE_INTEGRATION_HINT_TEXT",
                                value = "",
                                property = "",
                                alternatives = Array.Empty<string>(),
                                position = Vector3.zero,
                                tolerance = 0f
                            }
                        }
                    }
                }
            };
            return TutorLessonPacks.Serialize(package, false);
        }

        private static string LocalLessonJson(string lessonId, string title)
        {
            return JsonUtility.ToJson(new Lessons.Pack
            {
                id = lessonId,
                title = title,
                requires = "",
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
            }, true);
        }

        private sealed class DirectorySnapshot
        {
            private readonly string root;
            private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            private readonly HashSet<string> directories = new HashSet<string>(StringComparer.Ordinal);

            public DirectorySnapshot(string root)
            {
                this.root = Path.GetFullPath(root);
                if (!Directory.Exists(this.root)) return;
                directories.Add("");
                foreach (var dir in Directory.GetDirectories(this.root, "*", SearchOption.AllDirectories))
                    directories.Add(Rel(dir));
                foreach (var file in Directory.GetFiles(this.root, "*", SearchOption.AllDirectories))
                    files[Rel(file)] = File.ReadAllBytes(file);
            }

            private string Rel(string full)
            {
                return full.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
            }

            public void Restore()
            {
                if (Directory.Exists(root))
                {
                    foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    {
                        string rel = Rel(file);
                        if (!files.ContainsKey(rel)) File.Delete(file);
                    }
                    foreach (var pair in files)
                    {
                        string full = Path.Combine(root, pair.Key.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        if (!File.Exists(full) || !File.ReadAllBytes(full).SequenceEqual(pair.Value)) File.WriteAllBytes(full, pair.Value);
                    }
                    foreach (var dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                    {
                        string rel = Rel(dir);
                        if (!directories.Contains(rel) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
                    }
                    if (!directories.Contains("") && !Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
                }
                else
                {
                    Directory.CreateDirectory(root);
                    foreach (var pair in files)
                    {
                        string full = Path.Combine(root, pair.Key.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        File.WriteAllBytes(full, pair.Value);
                    }
                }
            }
        }

        private sealed class LessonPackTreeSnapshot : IDisposable
        {
            private readonly DirectorySnapshot lessons = new DirectorySnapshot(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons"));
            private readonly DirectorySnapshot manifests = new DirectorySnapshot(Path.Combine(ProjectRoot, "TutorialPacks", "LessonPacks"));
            private readonly DirectorySnapshot backups = new DirectorySnapshot(Path.Combine(ProjectRoot, "TutorialPacks", "LessonPackBackups"));

            public void Dispose()
            {
                lessons.Restore();
                manifests.Restore();
                backups.Restore();
            }
        }

        private static string ProgressSnapshot()
        {
            string path = Path.Combine(ProjectRoot, "UserSettings", "TutorLessons-v1.json");
            return File.Exists(path) ? Convert.ToBase64String(File.ReadAllBytes(path)) : "<absent>";
        }

        private static string CurrentSelection()
        {
            return string.Join("\n", Lessons.Current().items.Where(x =>
                x.StartsWith("id=", StringComparison.Ordinal) ||
                x.StartsWith("selected=", StringComparison.Ordinal) ||
                x.StartsWith("index=", StringComparison.Ordinal)));
        }

        [Test]
        public void LessonPackCapabilitiesUiDraftPreviewReplacementAndExplicitApplyAreWired()
        {
            TutorLessonPackController.Reset();
            TutorAutomation.ClearAllScopes();
            string oldTrust = TutorAutomation.TrustPathOverride;
            var trustFile = NewTrustPath("ui");
            try
            {
                TutorAutomation.TrustPathOverride = trustFile;
                foreach (string action in new[] {"lesson.package.templates", "lesson.package.preview", "lesson.package.draft"})
                    Assert.IsTrue(LocalBridge.IsReadOnly(action), action);
                Assert.IsTrue(LocalBridge.IsGated("lesson.package.apply"));
                Assert.IsFalse(LocalBridge.IsReadOnly("lesson.package.apply"));
                var caps = LocalBridge.CapabilityList();
                foreach (string action in new[] {"lesson.package.templates", "lesson.package.preview", "lesson.package.draft", "lesson.package.apply"})
                    CollectionAssert.Contains(caps, action);
                Assert.IsTrue(TutorCollaboration.IsUnsafeAction("lesson.package.apply"));
                foreach (string safe in new[] {"lesson.package.templates", "lesson.package.preview", "lesson.package.draft"})
                    CollectionAssert.Contains(TutorCollaboration.SafeOperations, safe);
                TutorAutomation.AddScopes("lessons-client", new[] {"lessons"}, 60, Guid.NewGuid().ToString("N"));
                Assert.IsTrue(TutorAutomation.HasScope("lessons-client", "lessons"));
                Assert.Throws<ArgumentException>(() => TutorAutomation.AddScopes("lessons-client", new[] {"camera"}, 60, Guid.NewGuid().ToString("N")));

                var security = TutorSecurityPrivacy.Capture();
                Assert.IsTrue(security.stores.Any(s => s.kind == "lesson-packs"));
                Assert.IsTrue(security.stores.Any(s => s.kind == "lesson-pack-backups"));
                Assert.IsTrue(security.items.Any(i => i.StartsWith("security.lessonPackages=", StringComparison.Ordinal)));
                StringAssert.Contains("packageJson", security.untrustedLessonPolicy);
                StringAssert.Contains("lessons", security.untrustedLessonPolicy);
                Assert.AreEqual(4, TutorLessonDrafts.Templates().Length);

                string progressBefore = ProgressSnapshot();
                Lessons.Reload();
                string selectionBefore = CurrentSelection();
                string shortId = Guid.NewGuid().ToString("N").Substring(0, 8);
                string lessonId = "v137int-" + shortId;
                using (new LessonPackTreeSnapshot())
                {
                    var draft = TutorLessonPackController.GenerateDraft(
                        TutorLessonDrafts.CreateCheckpointId, lessonId, "Teacher One", "");
                    Assert.IsTrue(draft.generated && !draft.written && !draft.autoImported && !draft.progressMutation);
                    Assert.IsTrue(draft.preview.valid && draft.preview.readOnly && draft.preview.hintsRedacted && draft.preview.explicitApprovalRequired);
                    Assert.AreEqual("ready", draft.preview.status);
                    Assert.AreEqual(lessonId, draft.package.lessons[0].id);
                    Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + lessonId + ".json")));
                    Assert.IsFalse(string.Join("\n", draft.project.scenes.Concat(draft.project.scripts).Concat(draft.project.prefabs)).Contains(ProjectRoot), "Project facts must be relative-only.");

                    string generatedJson = TutorLessonPackController.PackageJson;
                    TutorLessonPackController.SetPackageText(generatedJson + " ");
                    Assert.IsNull(TutorLessonPackController.Preview);
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPackController.ApplyPreviewed(false));
                    Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + lessonId + ".json")));

                    TutorLessonPackController.GenerateDraft(TutorLessonDrafts.CreateCheckpointId, lessonId, "Teacher One", "");
                    var applied = TutorLessonPackController.ApplyPreviewed(false);
                    Assert.IsTrue(applied.applied && applied.approved && applied.reloadRequired);
                    Assert.IsFalse(applied.progressMutation);
                    Assert.IsNotNull(Lessons.FindPack(lessonId), "Controller must explicitly reload lessons after a successful apply.");
                    Assert.AreEqual(selectionBefore, CurrentSelection(), "Apply must not select lessons or change progress.");
                    Assert.AreEqual(progressBefore, ProgressSnapshot(), "Apply must never write learner progress.");

                    string blockedLesson = "v137miss-" + shortId;
                    var blocked = TutorLessonPackController.GenerateDraft(
                        TutorLessonDrafts.CreateCheckpointId, blockedLesson, "Teacher One", "missing-prereq-" + shortId);
                    Assert.AreEqual("blocked", blocked.preview.status);
                    Assert.IsTrue(blocked.preview.valid);
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPackController.ApplyPreviewed(false));
                    Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + blockedLesson + ".json")));

                    string localId = "v137local-" + shortId;
                    string localPath = Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + localId + ".json");
                    Directory.CreateDirectory(Path.GetDirectoryName(localPath));
                    byte[] originalLocal = System.Text.Encoding.UTF8.GetBytes(LocalLessonJson(localId, "Local Unmanaged Lesson"));
                    File.WriteAllBytes(localPath, originalLocal);
                    string incoming = LessonPackJson("v137pkg-" + shortId, localId, "Incoming Replacement Lesson");
                    TutorLessonPackController.SetPackageText(incoming);
                    TutorLessonPackController.SetReplaceExisting(false);
                    Assert.AreEqual("blocked", TutorLessonPackController.PreviewPackage(false).status);
                    TutorLessonPackController.SetReplaceExisting(true);
                    var replacePreview = TutorLessonPackController.PreviewPackage(true);
                    Assert.AreEqual("ready", replacePreview.status);
                    Assert.IsTrue(replacePreview.requiresReplace);
                    Assert.Throws<InvalidOperationException>(() => TutorLessonPackController.ApplyPreviewed(false));
                    CollectionAssert.AreEqual(originalLocal, File.ReadAllBytes(localPath), "Unconfirmed replacement must not change local files.");
                    var replaced = TutorLessonPackController.ApplyPreviewed(true);
                    Assert.IsTrue(replaced.applied);
                    Assert.IsTrue(replaced.backups.Length >= 1);
                    string backupPath = Path.Combine(ProjectRoot, replaced.backups[0].Replace('/', Path.DirectorySeparatorChar));
                    CollectionAssert.AreEqual(originalLocal, File.ReadAllBytes(backupPath), "Replacement backup must preserve the original bytes.");
                    Assert.AreEqual(progressBefore, ProgressSnapshot());
                    Lessons.Reload();
                    Assert.AreEqual(selectionBefore, CurrentSelection());
                }
                Assert.AreEqual(progressBefore, ProgressSnapshot());
            }
            finally
            {
                TutorLessonPackController.Reset();
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldTrust;
                try { if (File.Exists(trustFile)) File.Delete(trustFile); } catch { }
                try { Lessons.Reload(); Lessons.UseDeveloper(""); } catch { }
                try { string request = Path.Combine(LocalBridge.Root, "request.json"); if (File.Exists(request)) File.Delete(request); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void TrustedPackagePreviewDraftAndApplyRequireApprovalAndLessonsScopeWithoutAutoReload()
        {
            TutorLessonPackController.Reset();
            TutorAutomation.ClearAllScopes();
            string oldTrust = TutorAutomation.TrustPathOverride;
            bool oldReads = LocalBridge.ReadsEnabled;
            bool oldActions = LocalBridge.ActionsEnabled;
            var ids = new List<string>();
            var trustFile = NewTrustPath("bridge");
            try
            {
                TutorAutomation.TrustPathOverride = trustFile;
                var trust = TutorAutomation.EnableTrust("v137-package-client");
                string progressBefore = ProgressSnapshot();
                Lessons.Reload();
                string selectionBefore = CurrentSelection();
                string catalogBefore = string.Join("\n", Lessons.Catalog());
                using (new LessonPackTreeSnapshot())
                {
                    string shortId = Guid.NewGuid().ToString("N").Substring(0, 8);
                    string packageId = "v137bridge-" + shortId;
                    string lessonId = "v137bridge-" + shortId;
                    string packageJson = LessonPackJson(packageId, lessonId, "Bridge Integration Lesson");

                    var previewRequest = TrustedRequest(trust, "lesson.package.preview");
                    previewRequest.packageJson = packageJson;
                    ids.Add(previewRequest.id);
                    var preview = Send(previewRequest);
                    Assert.AreEqual("OK", preview.status, preview.detail);
                    Assert.IsNotNull(preview.packagePreview);
                    Assert.IsTrue(preview.packagePreview.valid && preview.packagePreview.portable && preview.packagePreview.readOnly);
                    Assert.IsTrue(preview.packagePreview.hintsRedacted && !preview.packagePreview.progressMutation);
                    Assert.AreEqual("ready", preview.packagePreview.status);
                    string previewJson = JsonUtility.ToJson(preview);
                    Assert.IsFalse(previewJson.Contains("PRIVATE_INTEGRATION_HINT_TEXT"), "Preview response leaked a hidden hint.");
                    Assert.IsFalse(previewJson.Contains("Confirm the checkpoint object exists in the scene."), "Preview response leaked step text.");
                    Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + lessonId + ".json")));

                    var templatesRequest = TrustedRequest(trust, "lesson.package.templates");
                    ids.Add(templatesRequest.id);
                    var templates = Send(templatesRequest);
                    Assert.AreEqual("OK", templates.status, templates.detail);
                    Assert.AreEqual(4, templates.templates.Length);

                    var draftRequest = TrustedRequest(trust, "lesson.package.draft");
                    draftRequest.templateId = TutorLessonDrafts.CreateCheckpointId;
                    draftRequest.author = "Teacher One";
                    ids.Add(draftRequest.id);
                    var draftResponse = Send(draftRequest);
                    Assert.AreEqual("OK", draftResponse.status, draftResponse.detail);
                    Assert.IsNotNull(draftResponse.packageDraft);
                    Assert.IsFalse(draftResponse.packageDraft.written || draftResponse.packageDraft.autoImported || draftResponse.packageDraft.progressMutation);
                    Assert.IsTrue(draftResponse.packageDraft.explicitApprovalRequired && draftResponse.packageDraft.preview.readOnly);
                    Assert.IsFalse(JsonUtility.ToJson(draftResponse).Contains(ProjectRoot), "Draft response leaked an absolute project path.");
                    CollectionAssert.AreEqual(System.Text.Encoding.UTF8.GetBytes(catalogBefore), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", Lessons.Catalog())));

                    var noScope = TrustedRequest(trust, "lesson.package.apply");
                    noScope.packageJson = packageJson; noScope.approved = true; ids.Add(noScope.id);
                    var deniedScope = Send(noScope);
                    Assert.AreEqual("ERROR", deniedScope.status);
                    Assert.AreEqual("SCOPE_REQUIRED", deniedScope.errorCode);
                    Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + lessonId + ".json")));

                    TutorAutomation.AddScopes(trust.clientId, new[] {"lessons"}, 60, Guid.NewGuid().ToString("N"));

                    var noApproval = TrustedRequest(trust, "lesson.package.apply");
                    noApproval.packageJson = packageJson; noApproval.approved = false; ids.Add(noApproval.id);
                    var deniedApproval = Send(noApproval);
                    Assert.AreEqual("ERROR", deniedApproval.status);
                    Assert.AreEqual("APPROVAL_REQUIRED", deniedApproval.errorCode);
                    Assert.IsFalse(File.Exists(Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + lessonId + ".json")));

                    var apply = TrustedRequest(trust, "lesson.package.apply");
                    apply.packageJson = packageJson; apply.approved = true; ids.Add(apply.id);
                    var applied = Send(apply);
                    Assert.AreEqual("OK", applied.status, applied.detail);
                    Assert.IsNotNull(applied.packageApply);
                    Assert.IsTrue(applied.packageApply.applied && applied.packageApply.approved && applied.packageApply.reloadRequired);
                    Assert.IsFalse(applied.packageApply.progressMutation);
                    string lessonFile = Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + lessonId + ".json");
                    string manifestFile = Path.Combine(ProjectRoot, "TutorialPacks", "LessonPacks", packageId + ".json");
                    Assert.IsTrue(File.Exists(lessonFile) && File.Exists(manifestFile));
                    Assert.AreEqual(catalogBefore, string.Join("\n", Lessons.Catalog()), "Bridge apply must not reload lessons as a side effect.");
                    Assert.IsFalse(Lessons.Catalog().Any(x => x.StartsWith(lessonId + " ", StringComparison.Ordinal)));
                    Assert.AreEqual(selectionBefore, CurrentSelection());
                    Assert.AreEqual(progressBefore, ProgressSnapshot());

                    var repeat = TrustedRequest(trust, "lesson.package.apply");
                    repeat.packageJson = packageJson; repeat.approved = true; ids.Add(repeat.id);
                    var repeated = Send(repeat);
                    Assert.AreEqual("OK", repeated.status, repeated.detail);
                    Assert.IsTrue(repeated.packageApply.upToDate && !repeated.packageApply.applied && !repeated.packageApply.reloadRequired);

                    Lessons.Reload();
                    Assert.IsNotNull(Lessons.FindPack(lessonId), "Explicit post-apply reload must surface the imported lesson.");
                    Assert.AreEqual(selectionBefore, CurrentSelection(), "Reload must not select the imported lesson.");
                    Assert.AreEqual(progressBefore, ProgressSnapshot(), "Reload/apply must preserve learner progress files.");

                    string localId = "v137replace-" + shortId;
                    string localPath = Path.Combine(ProjectRoot, "TutorialPacks", "Lessons", "lesson-" + localId + ".json");
                    byte[] originalLocal = System.Text.Encoding.UTF8.GetBytes(LocalLessonJson(localId, "Local Unmanaged Lesson"));
                    File.WriteAllBytes(localPath, originalLocal);
                    string replacePackageId = "v137replace-" + shortId;
                    string replaceJson = LessonPackJson(replacePackageId, localId, "Incoming Replacement Lesson");

                    var blockedRequest = TrustedRequest(trust, "lesson.package.preview");
                    blockedRequest.packageJson = replaceJson; ids.Add(blockedRequest.id);
                    var blockedPreview = Send(blockedRequest);
                    Assert.AreEqual("OK", blockedPreview.status);
                    Assert.AreEqual("blocked", blockedPreview.packagePreview.status);
                    Assert.IsTrue(blockedPreview.packagePreview.valid && blockedPreview.packagePreview.requiresReplace);

                    var readyRequest = TrustedRequest(trust, "lesson.package.preview");
                    readyRequest.packageJson = replaceJson; readyRequest.replaceExisting = true; ids.Add(readyRequest.id);
                    var readyPreview = Send(readyRequest);
                    Assert.AreEqual("OK", readyPreview.status);
                    Assert.AreEqual("ready", readyPreview.packagePreview.status);
                    Assert.IsTrue(readyPreview.packagePreview.requiresReplace);

                    var noReplace = TrustedRequest(trust, "lesson.package.apply");
                    noReplace.packageJson = replaceJson; noReplace.approved = true; ids.Add(noReplace.id);
                    var refusedReplace = Send(noReplace);
                    Assert.AreEqual("ERROR", refusedReplace.status);
                    CollectionAssert.AreEqual(originalLocal, File.ReadAllBytes(localPath), "Blocked replacement must leave the local lesson untouched.");

                    var confirmReplace = TrustedRequest(trust, "lesson.package.apply");
                    confirmReplace.packageJson = replaceJson; confirmReplace.approved = true; confirmReplace.replaceExisting = true; ids.Add(confirmReplace.id);
                    var replaced = Send(confirmReplace);
                    Assert.AreEqual("OK", replaced.status, replaced.detail);
                    Assert.IsTrue(replaced.packageApply.applied && replaced.packageApply.backups.Length >= 1);
                    string backupPath = Path.Combine(ProjectRoot, replaced.packageApply.backups[0].Replace('/', Path.DirectorySeparatorChar));
                    CollectionAssert.AreEqual(originalLocal, File.ReadAllBytes(backupPath));
                    Assert.AreEqual(progressBefore, ProgressSnapshot());
                    Lessons.Reload();
                    Assert.AreEqual(selectionBefore, CurrentSelection());
                }
                Assert.AreEqual(progressBefore, ProgressSnapshot());
            }
            finally
            {
                foreach (string id in ids) CleanupResponse(id);
                if (LocalBridge.ReadsEnabled != oldReads) LocalBridge.Toggle();
                if (LocalBridge.ActionsEnabled != oldActions) LocalBridge.ToggleActions();
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldTrust;
                try { if (File.Exists(trustFile)) File.Delete(trustFile); } catch { }
                try { Lessons.Reload(); Lessons.UseDeveloper(""); } catch { }
                TutorAutomation.PublishDiscovery();
                try { string request = Path.Combine(LocalBridge.Root, "request.json"); if (File.Exists(request)) File.Delete(request); } catch { }
            }
        }
    }
}
