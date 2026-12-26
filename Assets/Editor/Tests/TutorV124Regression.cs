using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV124Regression
    {
        [Test]
        public void ControlledEditingPreviewApplyConflictAndRollbackStayOwnedAndAuthorized()
        {
            string name = "TutorStudyPractice_X13_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string other = "TutorStudyPractice_X13b_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            TutorControlledEditing.ClearHistory();
            try
            {
                var preview = TutorControlledEditing.Preview("create-fixture", name);
                Assert.IsTrue(preview.allowed, string.Join(" | ", preview.issues));
                Assert.AreEqual(TutorControlledEditing.PlanSchema, preview.schema);
                Assert.IsTrue(preview.dryRun && preview.readOnly && preview.requiresApproval);
                Assert.AreEqual("edit", preview.requiresCapability);
                Assert.AreEqual(64, preview.planId.Length);
                Assert.IsTrue(GameObject.Find(name) == null);

                var unauthorizedTarget = TutorControlledEditing.Preview("create-fixture", "Player");
                Assert.IsFalse(unauthorizedTarget.allowed);
                Assert.IsTrue(unauthorizedTarget.issues.Any(i => i.Contains("TutorStudyPractice_")));
                var unsupported = TutorControlledEditing.Preview("script-edit", name);
                Assert.IsFalse(unsupported.allowed);
                Assert.IsTrue(unsupported.issues.Any(i => i.Contains("Unsupported operation")));

                var denied = TutorControlledEditing.Apply(preview, false, true);
                Assert.IsFalse(denied.applied && denied.denied);
                Assert.IsTrue(denied.denied && !string.IsNullOrEmpty(string.Join(" ", denied.issues)));
                var unapproved = TutorControlledEditing.Apply(preview, true, false);
                Assert.IsFalse(unapproved.applied);
                Assert.IsTrue(unapproved.denied);
                Assert.IsTrue(GameObject.Find(name) == null, "Denied apply must not create objects.");

                var created = TutorControlledEditing.Apply(preview, true, true);
                Assert.IsTrue(created.applied, string.Join(" | ", created.issues));
                Assert.AreEqual("tutor-controlled-edit", created.attribution);
                var go = GameObject.Find(name);
                Assert.IsNotNull(go);
                Assert.IsNotNull(go.GetComponent<TutorStudyOwnedFixture>());
                Assert.IsTrue(created.verification.StartsWith("verified:"));
                Assert.IsFalse(EditorApplication.isPlaying);

                var addPreview = TutorControlledEditing.Preview("add-component", name, "BoxCollider");
                Assert.IsTrue(addPreview.allowed, string.Join(" | ", addPreview.issues));
                var added = TutorControlledEditing.Apply(addPreview, true, true);
                Assert.IsTrue(added.applied, string.Join(" | ", added.issues));
                var box = go.GetComponent<BoxCollider>();
                Assert.IsNotNull(box);
                Assert.IsFalse(box.isTrigger);

                var setPreview = TutorControlledEditing.Preview("set-property", name, "BoxCollider", "m_IsTrigger", "true");
                Assert.IsTrue(setPreview.allowed, string.Join(" | ", setPreview.issues));
                Assert.AreEqual("false", setPreview.currentState);
                var set = TutorControlledEditing.Apply(setPreview, true, true);
                Assert.IsTrue(set.applied, string.Join(" | ", set.issues));
                Assert.IsTrue(box.isTrigger);
                Assert.IsTrue(set.verification.StartsWith("verified:property=true"), set.verification);

                var rollbackProperty = TutorControlledEditing.Rollback(set.entryId, true, true);
                Assert.IsTrue(rollbackProperty.rolledBack, string.Join(" | ", rollbackProperty.issues));
                Assert.IsFalse(box.isTrigger, "Property rollback should restore previous bool.");
                Assert.IsNotNull(go.GetComponent<BoxCollider>());

                var rollbackComponent = TutorControlledEditing.Rollback(added.entryId, true, true);
                Assert.IsTrue(rollbackComponent.rolledBack);
                Assert.IsNull(go.GetComponent<BoxCollider>(), "Component rollback should destroy added allowlisted component.");

                var rollbackFixture = TutorControlledEditing.Rollback(created.entryId, true, true);
                Assert.IsTrue(rollbackFixture.rolledBack);
                Assert.IsTrue(GameObject.Find(name) == null, "Fixture rollback should destroy the owned practice object.");
                Assert.IsFalse(TutorControlledEditing.Rollback(null, false, true).rolledBack);
                Assert.IsTrue(TutorControlledEditing.Rollback(null, false, true).denied);

                var stalePreview = TutorControlledEditing.Preview("create-fixture", other);
                Assert.IsTrue(stalePreview.allowed);
                var first = TutorControlledEditing.Apply(stalePreview, true, true);
                Assert.IsTrue(first.applied);
                var stale = TutorControlledEditing.Apply(stalePreview, true, true);
                Assert.IsFalse(stale.applied);
                Assert.IsTrue(stale.conflict, string.Join(" | ", stale.issues));
                Assert.IsTrue(GameObject.Find(other) != null);
                Assert.IsNotNull(GameObject.Find(other).GetComponent<TutorStudyOwnedFixture>());
                var rollbackOther = TutorControlledEditing.Rollback(first.entryId, true, true);
                Assert.IsTrue(rollbackOther.rolledBack);

                var history = TutorControlledEditing.GetHistory();
                Assert.AreEqual("tutor-controlled-edit-1", history.schema);
                Assert.GreaterOrEqual(history.total, 4);
                Assert.GreaterOrEqual(history.rolledBack, 4);
                Assert.AreEqual(history.total - history.rolledBack, history.active);
                Assert.LessOrEqual(history.entries.Length, TutorControlledEditing.MaxHistory);

                Assert.IsTrue(LocalBridge.IsReadOnly("edit.preview"));
                Assert.IsTrue(LocalBridge.IsReadOnly("edit.history"));
                Assert.IsTrue(LocalBridge.IsGated("edit.apply"));
                Assert.IsTrue(LocalBridge.IsGated("edit.rollback"));
                var scopes = TutorAutomation.AddScopes("edit-test-client", new[] {"edit"}, 30, "edit-test");
                Assert.IsTrue(scopes.Any(s => s.capability == "edit"));
                TutorAutomation.ClearAllScopes();

                var inspected = LocalBridge.Inspect(new LocalBridge.Request {id = "v124-preview", action = "edit.preview",
                    operation = "create-fixture", target = "TutorStudyPractice_PreviewOnly"});
                Assert.AreEqual("OK", inspected.status, inspected.detail);
                Assert.IsNotNull(inspected.editPreview);
                Assert.IsTrue(inspected.editPreview.allowed && inspected.editPreview.dryRun && inspected.editPreview.readOnly);
                Assert.IsTrue(GameObject.Find("TutorStudyPractice_PreviewOnly") == null);
                Assert.IsNotNull(inspected.evidence);
                Assert.IsTrue(inspected.items.Any(i => i.StartsWith("plan.requiresCapability=edit")));
                var trust = TutorAutomation.LoadTrust();
                if(trust != null) Assert.IsFalse(UnityEngine.JsonUtility.ToJson(inspected).Contains(trust.trustKey));
                var hist = LocalBridge.Inspect(new LocalBridge.Request {id = "v124-history", action = "edit.history"});
                Assert.AreEqual("OK", hist.status, hist.detail);
                Assert.IsNotNull(hist.editHistory);
                Assert.AreEqual(hist.editHistory.total, hist.editHistory.entries.Length);
            }
            finally
            {
                foreach(var id in new[] {name, other, "TutorStudyPractice_PreviewOnly"})
                {
                    var go = GameObject.Find(id);
                    if(go != null) UnityEngine.Object.DestroyImmediate(go);
                }
                TutorControlledEditing.ClearHistory();
                TutorAutomation.ClearAllScopes();
            }
        }
    }
}
