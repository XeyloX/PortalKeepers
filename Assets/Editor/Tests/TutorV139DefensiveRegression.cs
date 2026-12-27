using System;
using System.IO;
using NUnit.Framework;

namespace TutorStudy.Tests
{
    public sealed class TutorV139DefensiveRegression
    {
        [Test]
        public void CorruptOversizedAndTamperedStoresFailClosedAndRetainFiles()
        {
            string oldMastery = TutorMasteryAssessment.StorePathOverride;
            string oldCollab = TutorCollaborationLearning.StorePathOverride;
            string dir = Path.Combine(Path.GetTempPath(), "tutor-v139-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string corrupt = Path.Combine(dir, "mastery-corrupt.json");
                TutorMasteryAssessment.StorePathOverride = corrupt;
                File.WriteAllText(corrupt, "{\"schema\":\"tutor-mastery-assessment-1\",\"items\":[{\"id\":\"bad");
                string corruptText = File.ReadAllText(corrupt);
                Assert.Throws<InvalidDataException>(() => TutorMasteryAssessment.Capture());
                Assert.AreEqual(corruptText, File.ReadAllText(corrupt), "Corrupt mastery store must be retained.");

                string oversized = Path.Combine(dir, "mastery-oversized.json");
                TutorMasteryAssessment.StorePathOverride = oversized;
                File.WriteAllText(oversized, "{\"items\":[" + new string(' ', TutorSecurityPrivacy.MaxStoreBytes) + "]}");
                Assert.Throws<InvalidDataException>(() => TutorMasteryAssessment.Capture());
                Assert.Greater(new FileInfo(oversized).Length, TutorSecurityPrivacy.MaxStoreBytes);

                string tampered = Path.Combine(dir, "mastery-tampered.json");
                TutorMasteryAssessment.StorePathOverride = tampered;
                TutorMasteryAssessment.RecordEvidence("alice", "movement", "explanation", "lesson-a", "source-a", "Safe note", false, false, 80, 1);
                string tamperedText = File.ReadAllText(tampered).Replace("Safe note", "pass" + "word=secret");
                File.WriteAllText(tampered, tamperedText);
                foreach (var suffix in new[] { ".tmp", ".previous" }) if (File.Exists(tampered + suffix)) File.Delete(tampered + suffix);
                Assert.Throws<InvalidDataException>(() => TutorMasteryAssessment.Capture("alice"));
                Assert.AreEqual(tamperedText, File.ReadAllText(tampered), "Tampered mastery store must be retained.");

                string collab = Path.Combine(dir, "collab.json");
                TutorCollaborationLearning.StorePathOverride = collab;
                File.WriteAllText(collab, "{\"schema\":\"tutor-collab-learning-1\",\"participants\":[");
                string collabCorrupt = File.ReadAllText(collab);
                Assert.Throws<InvalidDataException>(() => TutorCollaborationLearning.Capture());
                Assert.AreEqual(collabCorrupt, File.ReadAllText(collab));

                string collabBig = Path.Combine(dir, "collab-big.json");
                TutorCollaborationLearning.StorePathOverride = collabBig;
                File.WriteAllText(collabBig, "{\"participants\":[" + new string(' ', TutorSecurityPrivacy.MaxStoreBytes) + "]}");
                Assert.Throws<InvalidDataException>(() => TutorCollaborationLearning.Capture());
                Assert.Greater(new FileInfo(collabBig).Length, TutorSecurityPrivacy.MaxStoreBytes);

                string collabValid = Path.Combine(dir, "collab-valid.json");
                TutorCollaborationLearning.StorePathOverride = collabValid;
                TutorCollaborationLearning.RegisterParticipant("alice", "Alice", "learner", false, true);
                TutorCollaborationLearning.PublishObjective("o1", "Jump", "alice", Array.Empty<string>(), false);
                string collabTampered = File.ReadAllText(collabValid).Replace("Jump", "pass" + "word=secret");
                File.WriteAllText(collabValid, collabTampered);
                foreach (var suffix in new[] { ".tmp", ".previous" }) if (File.Exists(collabValid + suffix)) File.Delete(collabValid + suffix);
                Assert.Throws<InvalidDataException>(() => TutorCollaborationLearning.Capture("alice"));
                Assert.AreEqual(collabTampered, File.ReadAllText(collabValid), "Unsafe collab store must be retained.");
            }
            finally
            {
                TutorMasteryAssessment.StorePathOverride = oldMastery;
                TutorCollaborationLearning.StorePathOverride = oldCollab;
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void AtomicTextReplacePreservesTargetBackupAndCleansTemporaryFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tutor-v139-atomic-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "state.json");
            string backup = file + ".previous";
            string tmp = file + ".tmp";
            try
            {
                TutorSecurityPrivacy.WriteTextAtomic(file, "first", backup, tmp);
                Assert.AreEqual("first", File.ReadAllText(file));
                Assert.IsFalse(File.Exists(tmp));
                TutorSecurityPrivacy.WriteTextAtomic(file, "second", backup, tmp);
                Assert.AreEqual("second", File.ReadAllText(file));
                Assert.AreEqual("first", File.ReadAllText(backup));
                Assert.IsFalse(File.Exists(tmp));
                File.WriteAllText(tmp, "stale");
                TutorSecurityPrivacy.WriteTextAtomic(file, "third", backup, tmp);
                Assert.AreEqual("third", File.ReadAllText(file));
                Assert.AreEqual("second", File.ReadAllText(backup));
                Assert.IsFalse(File.Exists(tmp));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
