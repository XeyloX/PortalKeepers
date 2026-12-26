using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV122Regression
    {
        [Test]
        public void LessonSharingBundlesArePortableIntegrityCheckedRedactedAndNonMutating()
        {
            string dev = "v122-" + Guid.NewGuid().ToString("N");
            var temp = new GameObject("ShareTarget");
            string profilePath = null, tempStorage = null;
            try
            {
                Lessons.UseDeveloper(dev);
                profilePath = Lessons.ActiveDeveloperStorage;
                tempStorage = Lessons.ActiveTemporaryStorage;
                var pack = new Lessons.Pack {
                    id = "share-demo-" + Guid.NewGuid().ToString("N").Substring(0, 6),
                    title = "Shared demo lesson",
                    steps = new[] {new Lessons.Step {text = "Verify ShareTarget.", kind = "exists", target = "ShareTarget",
                        hint = "PRIVATE_SHARED_HINT_TEXT"}}
                };
                Assert.AreEqual(pack.id, Lessons.SetTemporary(pack));
                int before = Lessons.ProgressFor(pack).index;
                Assert.IsTrue(LocalBridge.IsReadOnly("lesson.share.preview"));
                Assert.IsTrue(LocalBridge.IsRoutine("lesson.share.export"));
                var bundle = TutorLessonSharing.CreateBundle(pack.id, "author-1");
                Assert.AreEqual("tutor-lesson-share-1", bundle.schema);
                Assert.AreEqual(LocalBridge.Version, bundle.version);
                Assert.AreEqual(64, bundle.packSha256.Length);
                Assert.IsTrue(bundle.portable);
                string json = TutorLessonSharing.SerializeBundle(bundle);
                Assert.IsTrue(json.Length <= TutorLessonSharing.MaxBundleChars);
                var preview = TutorLessonSharing.InspectPreview(json);
                Assert.IsTrue(preview.valid && preview.portable);
                Assert.AreEqual("ready", preview.status);
                Assert.AreEqual(1, preview.stepCount);
                Assert.AreEqual(1, preview.hintCount);
                Assert.IsTrue(preview.hintsRedacted && !preview.progressMutation);
                Assert.IsFalse(JsonUtility.ToJson(preview).Contains("PRIVATE_SHARED_HINT_TEXT"));
                Assert.IsFalse(string.Join("\n", preview.items).Contains("PRIVATE_SHARED_HINT_TEXT"));
                Assert.IsTrue(preview.items.Any(i => i.StartsWith("share.schema=tutor-lesson-share-1")));
                var tampered = json.Replace("Shared demo lesson", "Tampered title in packJson marker");
                Assert.AreNotEqual(json, tampered);
                var badJson = JsonUtility.FromJson<TutorLessonSharing.Bundle>(json);
                badJson.packJson = badJson.packJson.Replace("Shared demo lesson", "Tampered");
                var bad = TutorLessonSharing.InspectPreview(TutorLessonSharing.SerializeBundle(badJson));
                Assert.IsFalse(bad.valid);
                Assert.IsTrue(bad.issues.Any(i => i.StartsWith("checksum")));
                Assert.AreEqual("invalid", bad.status);
                Assert.Throws<ArgumentException>(() => TutorLessonSharing.CreateBundle(pack.id, "password=leak"));
                Assert.Throws<InvalidDataException>(() => TutorLessonSharing.WriteSharedBundle("{}", out _));
                var inspect = LocalBridge.Inspect(new LocalBridge.Request {id = "v122-share", action = "lesson.share.preview", lessonJson = json});
                Assert.AreEqual("OK", inspect.status, inspect.detail);
                Assert.IsNotNull(inspect.share);
                Assert.AreEqual("tutor-lesson-share-1", inspect.share.schema);
                Assert.IsTrue(inspect.share.valid && inspect.share.hintsRedacted);
                Assert.IsFalse(JsonUtility.ToJson(inspect).Contains("PRIVATE_SHARED_HINT_TEXT"));
                Assert.AreEqual(before, Lessons.ProgressFor(pack).index);
                var trust = TutorAutomation.LoadTrust();
                if (trust != null) Assert.IsFalse(JsonUtility.ToJson(inspect).Contains(trust.trustKey));
                string file = null;
                try
                {
                    TutorLessonSharing.Preview previewOut;
                    TutorLessonSharing.WriteSharedBundle(json, out previewOut);
                    file = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), previewOut.file.Replace('/', Path.DirectorySeparatorChar));
                    Assert.IsTrue(previewOut.file.StartsWith("Library/TutorStudy/Shared/"));
                    Assert.IsFalse(Path.IsPathRooted(previewOut.file));
                    Assert.IsTrue(File.Exists(file));
                    Assert.IsTrue(previewOut.items.Any(i => i.StartsWith("share.file=Library/TutorStudy/Shared/")));
                    Assert.IsFalse(NewFileContains(file, "PRIVATE_SHARED_HINT_TEXT") == false); // shared bundle carries author hint content for import
                }
                finally
                {
                    if(!string.IsNullOrEmpty(file) && File.Exists(file)) File.Delete(file);
                }
                bool blocked = false;
                try { TutorLessonSharing.CreateBundle("missing-lesson-" + Guid.NewGuid().ToString("N")); }
                catch(ArgumentException) { blocked = true; }
                Assert.IsTrue(blocked);
                Assert.Throws<ArgumentException>(() => TutorLessonSharing.ExportToShared(pack.id, "token=bad", out _));
            }
            finally
            {
                try { Lessons.UseDeveloper(dev); Lessons.ClearTemporary(); } catch { }
                try { Lessons.UseDeveloper(""); } catch { }
                foreach(string path in new[] {profilePath, tempStorage})
                {
                    if(string.IsNullOrEmpty(path)) continue;
                    foreach(string candidate in new[] {path, path + ".tmp", path + ".previous"})
                    {
                        try { if(File.Exists(candidate)) File.Delete(candidate); } catch { }
                    }
                }
                UnityEngine.Object.DestroyImmediate(temp);
            }
        }

        private static bool NewFileContains(string path, string value) => File.ReadAllText(path).Contains(value);
    }
}
