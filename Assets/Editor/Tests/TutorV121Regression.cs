using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV121Regression
    {
        [Test]
        public void CollaborativeLearningProfilesConsentObjectivesConflictsAndIsolationAreBoundedAndSafe()
        {
            string old = TutorCollaborationLearning.StorePathOverride;
            string file = Path.Combine(Path.GetTempPath(), "tutor-collab-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                TutorCollaborationLearning.StorePathOverride = file;
                Assert.IsTrue(LocalBridge.IsReadOnly("collab.learning"));
                Assert.IsTrue(LocalBridge.IsRoutine("collab.participant"));
                Assert.IsTrue(LocalBridge.IsRoutine("collab.objective"));
                var alice = TutorCollaborationLearning.RegisterParticipant("alice", "Alice", "learner", true, false);
                Assert.IsTrue(alice.independentAi && !alice.consentToShare);
                var bob = TutorCollaborationLearning.RegisterParticipant("bob", "Bob", "peer", false, true);
                Assert.IsTrue(bob.consentToShare);
                Assert.Throws<InvalidOperationException>(() => TutorCollaborationLearning.PublishObjective("o1", "Jump", "alice", new[] {"bob"}, false));
                alice = TutorCollaborationLearning.RegisterParticipant("alice", "Alice", "learner", true, true);
                Assert.IsTrue(alice.consentToShare);
                Assert.Throws<ArgumentException>(() => TutorCollaborationLearning.PublishObjective("o2", "Bad", "alice", new[] {"unknown"}, false));
                var objective = TutorCollaborationLearning.PublishObjective("o1", "Jump", "alice", new[] {"bob"}, false);
                Assert.AreEqual("shared", objective.status);
                Assert.AreEqual(1, objective.sharedWith.Length);
                Assert.IsTrue(File.Exists(file));
                var bobObjective = TutorCollaborationLearning.PublishObjective("o2", "jump", "bob", new[] {"alice"}, false);
                Assert.AreEqual("shared", bobObjective.status);
                var aliceView = TutorCollaborationLearning.Capture("alice");
                Assert.AreEqual("tutor-collab-learning-1", aliceView.schema);
                Assert.AreEqual(LocalBridge.Version, aliceView.version);
                Assert.IsTrue(aliceView.readOnly && aliceView.bounded && !aliceView.progressMutation);
                Assert.AreEqual(2, aliceView.participantCount);
                Assert.AreEqual(2, aliceView.objectiveCount);
                Assert.AreEqual(2, aliceView.sharedObjectiveCount);
                Assert.AreEqual(1, aliceView.conflictCount);
                Assert.AreEqual("duplicate-title=jump;objectives=o1,o2", aliceView.conflicts[0]);
                Assert.IsTrue(aliceView.objectives.Any(o => o.id == "o1" && o.ownedByViewer && !o.sharedWithViewer));
                Assert.IsTrue(aliceView.objectives.Any(o => o.id == "o2" && !o.ownedByViewer && o.sharedWithViewer));
                Assert.IsTrue(aliceView.twoDeveloperProcedure.Length >= 5 && aliceView.twoDeveloperProcedure.Any(s => s.Contains("never share trust keys")));
                Assert.IsTrue(aliceView.items.Any(i => i.StartsWith("collab.schema=tutor-collab-learning-1")));
                Assert.IsTrue(aliceView.items.Any(i => i.StartsWith("collab.conflict=duplicate-title=jump")));
                var charlieView = TutorCollaborationLearning.Capture("charlie");
                Assert.AreEqual(0, charlieView.objectives.Length);
                Assert.AreEqual(2, charlieView.participantCount);
                Assert.Throws<InvalidOperationException>(() => TutorCollaborationLearning.CompleteObjective("o1", "bob"));
                var complete = TutorCollaborationLearning.CompleteObjective("o1", "alice");
                Assert.IsTrue(complete.completed && complete.status == "completed");
                Assert.Throws<ArgumentException>(() => TutorCollaborationLearning.RegisterParticipant("bad id!", "Bad", "learner", false, true));
                Assert.Throws<ArgumentException>(() => TutorCollaborationLearning.RegisterParticipant("alice2", "password=secret", "learner", false, true));
                Assert.Throws<ArgumentException>(() => TutorCollaborationLearning.PublishObjective("bad id", "x", "alice", Array.Empty<string>(), false));
                Assert.Throws<ArgumentException>(() => TutorCollaborationLearning.PublishObjective("o3", new string('x', 121), "alice", Array.Empty<string>(), false));
                Assert.Throws<ArgumentException>(() => TutorCollaborationLearning.CompleteObjective("missing", "alice"));

                var inspect = LocalBridge.Inspect(new LocalBridge.Request {id = "v121-collab", action = "collab.learning", participantId = "alice"});
                Assert.AreEqual("OK", inspect.status, inspect.detail);
                Assert.IsNotNull(inspect.collab);
                Assert.AreEqual("tutor-collab-learning-1", inspect.collab.schema);
                Assert.IsTrue(inspect.collab.readOnly && !inspect.collab.progressMutation);
                Assert.AreEqual("alice", inspect.collab.viewer);
                Assert.AreEqual(2, inspect.collab.participants.Length);
                Assert.AreEqual(2, inspect.collab.objectives.Length);
                Assert.IsTrue(inspect.items.Any(i => i.StartsWith("collab.schema=")));
                Assert.IsTrue(inspect.evidence.items.Any(i => i.StartsWith("collab.")));
                var trust = TutorAutomation.LoadTrust();
                if (trust != null) Assert.IsFalse(JsonUtility.ToJson(inspect).Contains(trust.trustKey));
                Assert.IsTrue(File.Exists(file + ".previous"), "second save should retain previous backup atomically");
            }
            finally
            {
                TutorCollaborationLearning.StorePathOverride = old;
                foreach (var path in new[] {file, file + ".previous", file + ".tmp"})
                    if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
