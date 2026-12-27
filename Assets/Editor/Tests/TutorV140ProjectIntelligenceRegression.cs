using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;

namespace TutorStudy.Tests
{
    public sealed class TutorV140ProjectIntelligenceRegression
    {
        private static SourceIndexReport Source()
        {
            var source = new SourceIndexReport { revision = 2, filesIndexed = 2, bounded = true, readOnly = true };
            source.changes = new[] { new SourceIndexChange { kind = "modified", path = "Assets/Scripts/ScoreState.cs", revision = 2 } };
            source.types = new[] {
                new SourceIndexType { key = "Game.ScoreState", fullName = "Game.ScoreState", name = "ScoreState", sourceFiles = new[] { "Assets/Scripts/ScoreState.cs" }, referencedBy = new[] { "Game.ScoreView" } },
                new SourceIndexType { key = "Game.ScoreView", fullName = "Game.ScoreView", name = "ScoreView", isUnityBehaviour = true,
                    baseChain = new[] { "UnityEngine.MonoBehaviour", "UnityEngine.UI.Image" }, sourceFiles = new[] { "Assets/Scripts/ScoreView.cs" },
                    dependsOn = new[] { "Game.ScoreState" }, lifecycleHooks = new[] { "Update" }, members = new[] { new SourceIndexSymbol { name = "RefreshLabel" } } }
            };
            source.references = new[] {
                new SourceIndexReference { fromType = "Game.ScoreView", toType = "Game.ScoreState", resolved = true, confidence = "resolved", line = 9, kind = "type" }
            };
            return source;
        }

        private static TutorProjectIntelligenceReport Build()
        {
            var wiring = new[] { new TutorProjectIntelligenceWiring { scriptPath = "Assets/Scripts/ScoreView.cs", assetPath = "Assets/Prefabs/HUD.prefab", assetKind = "prefab", line = 14 } };
            var live = new[] { new TutorProjectIntelligenceLiveComponent { objectPath = "HUD/Score", prefabPath = "Assets/Prefabs/HUD.prefab",
                componentType = "ScoreView", fullName = "Game.ScoreView", typeKey = "Game.ScoreView", sourcePath = "Assets/Scripts/ScoreView.cs" } };
            return TutorProjectIntelligenceCore.Build(Source(), "", "all", "", wiring, live, "1.40.0-test", "2026-12-27T00:00:00.0000000Z");
        }

        [Test]
        public void CoreRelationshipsDistinguishObservedAndInferredEvidenceAndBoundAffectedSystems()
        {
            var report = Build();
            Assert.AreEqual(TutorProjectIntelligence.Schema, report.schema);
            Assert.IsTrue(report.readOnly && report.bounded);
            Assert.AreEqual("latest-change-revision", report.affectedBasis);
            Assert.AreEqual(2, report.latestChangeRevision);
            Assert.Greater(report.evidenceObserved, 0);
            Assert.Greater(report.evidenceInferred, 0);
            Assert.IsTrue(report.evidence.All(e => e.evidence == "observed" || e.evidence == "inferred"));
            Assert.IsTrue(report.relationships.Any(r => r.kind == "script-component" && r.evidence == "observed" && r.to == "Game.ScoreView"));
            Assert.IsTrue(report.relationships.Any(r => r.kind == "script-prefab" && r.evidence == "observed" && r.basis == "saved-asset-guid"));
            Assert.IsTrue(report.relationships.Any(r => r.kind == "component-object" && r.evidence == "observed" && r.basis == "live-editor"));
            Assert.IsTrue(report.relationships.Any(r => r.kind == "type-dependency" && r.evidence == "inferred" && r.from == "Game.ScoreView" && r.to == "Game.ScoreState"));
            Assert.IsTrue(report.affected.Any(a => a.id == "changed-scripts" && a.evidence == "observed"));
            Assert.IsTrue(report.affected.Any(a => a.id == "dependent-scripts" && a.evidence == "inferred" && a.subjects.Any(s => s.StartsWith("Game.ScoreView"))));
            Assert.IsTrue(report.affected.Any(a => a.id == "prefab-assets" && a.evidence == "observed"));
            Assert.IsTrue(report.affected.Any(a => a.id == "live-components" && a.evidence == "observed"));
            Assert.IsTrue(report.affected.Any(a => a.id == "domain.ui" && a.evidence == "inferred" && a.confidence == "low" && a.basis == "component-type-hint"));
            Assert.IsTrue(report.limitations.Any(l => l.Contains("not prove compilation") && l.Contains("runtime")));
            Assert.AreEqual(1, report.changes.Length);
            Assert.LessOrEqual(report.items.Length, TutorProjectIntelligence.MaxItems);
            Assert.IsTrue(report.items.Any(i => i.StartsWith("project.intelligence.schema=", StringComparison.Ordinal)));
            Assert.IsFalse(report.evidence.Any(e => e.path.Contains(":\\")));
        }

        [Test]
        public void CoreRetrievalScopesAndSinceRevisionAreBoundedAndReadOnly()
        {
            var member = TutorProjectIntelligenceCore.Build(Source(), "RefreshLabel", "all", "", null, null, "test", "now");
            Assert.IsTrue(member.evidence.Any(e => e.kind == "script-type" && e.subject == "Game.ScoreView"));
            var none = TutorProjectIntelligenceCore.Build(Source(), "NoSuchSymbolXYZ_140", "all", "", null, null, "test", "now");
            Assert.AreEqual(0, none.evidence.Length);
            Assert.AreEqual(0, none.relationships.Length);
            Assert.AreEqual(0, none.affected.Length);
            var scripts = TutorProjectIntelligenceCore.Build(Source(), "", "scripts", "", null, null, "test", "now");
            Assert.IsTrue(scripts.evidence.All(e => e.kind != "live-component"));
            var since = TutorProjectIntelligenceCore.Build(Source(), "", "all", "2", null, null, "test", "now");
            Assert.AreEqual("since-revision", since.affectedBasis);
            Assert.AreEqual(0, since.changes.Length);
            Assert.AreEqual(0, since.affected.Length);
            Assert.Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(Source(), "", "buttons", "", null, null, "test", "now"));
            Assert.Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(Source(), new string('x', 129), "all", "", null, null, "test", "now"));
            Assert.Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(Source(), "", "all", "not-a-revision", null, null, "test", "now"));
        }

        [Test]
        public void CoreBoundsLargeReportsAndRejectsUnsafeRelationships()
        {
            var source = new SourceIndexReport { revision = 1, bounded = true, readOnly = true };
            var types = new List<SourceIndexType>();
            for(int i = 0; i < 90; i++)
                types.Add(new SourceIndexType { key = "Demo.T" + i, fullName = "Demo.T" + i, name = "T" + i, isUnityBehaviour = true, sourceFiles = new[] { "Assets/Demo/T" + i + ".cs" } });
            source.types = types.ToArray();
            var wiring = new[] { new TutorProjectIntelligenceWiring { scriptPath = "../Outside.cs", assetPath = "Assets/Bad.prefab", assetKind = "prefab" } };
            var report = TutorProjectIntelligenceCore.Build(source, "", "all", "", wiring, null, "test", "now");
            Assert.AreEqual(TutorProjectIntelligence.MaxEvidence, report.evidence.Length);
            Assert.IsTrue(report.truncated);
            Assert.IsTrue(report.initialIndex);
            Assert.AreEqual(0, report.affected.Length);
            Assert.IsTrue(report.limitations.Any(l => l.Contains("bounded")));
            Assert.IsTrue(report.limitations.Any(l => l.Contains("Unsafe or non-relative")));
            Assert.IsFalse(report.relationships.Any(r => r.kind == "script-prefab"));
        }

        [Test]
        public void WrapperCaptureAndReadOnlyBridgeActionAreBoundedAndDoNotLeakAbsolutePaths()
        {
            Assert.IsTrue(LocalBridge.IsReadOnly("project.intelligence"));
            CollectionAssert.Contains(LocalBridge.CapabilityList(), "project.intelligence");
            string oldTrust = TutorAutomation.TrustPathOverride;
            string trustFile = Path.Combine(Path.GetTempPath(), "tutor-v140-trust-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                TutorAutomation.TrustPathOverride = trustFile;
                string dev = "v140-project-intelligence";
                string trustKey = TutorAutomation.EnableTrust(dev).trustKey;
                Lessons.UseDeveloper(dev);
                var response = LocalBridge.Inspect(new LocalBridge.Request {
                    id = "v140-project-intelligence-read", action = "project.intelligence", clientId = dev, trustKey = trustKey,
                    query = "NoSuchSymbolXYZ_140", scope = "all"
                });
                Assert.AreEqual("OK", response.status, response.detail);
                var report = response.projectIntelligence;
                Assert.IsNotNull(report);
                Assert.AreEqual(TutorProjectIntelligence.Schema, report.schema);
                Assert.IsTrue(report.readOnly && report.bounded);
                Assert.AreEqual("NoSuchSymbolXYZ_140", report.query);
                Assert.AreEqual("all", report.scope);
                Assert.AreEqual(0, report.evidence.Length);
                Assert.AreEqual(0, report.relationships.Length);
                Assert.AreEqual(0, report.affected.Length);
                Assert.Greater(report.sourceRevision, 0);
                Assert.GreaterOrEqual(report.typeCount, 0);
                Assert.IsTrue(report.limitations.Length > 0);
                string serialized = UnityEngine.JsonUtility.ToJson(report);
                Assert.IsFalse(serialized.Contains(UnityEngine.Application.dataPath.Replace('\\', '/')), "absolute project path leaked");
                Assert.IsFalse(serialized.Contains("v140-project-intelligence"), "client identifier leaked");
                Assert.IsFalse(serialized.Contains(trustKey), "trust key leaked");
            }
            finally
            {
                TutorAutomation.TrustPathOverride = oldTrust;
                foreach(string suffix in new[] { "", ".previous", ".tmp", ".corrupt" })
                    try { if(File.Exists(trustFile + suffix)) File.Delete(trustFile + suffix); } catch { }
            }
            var direct = TutorProjectIntelligence.Capture("NoSuchSymbolXYZ_140", "scripts", "");
            Assert.AreEqual(TutorProjectIntelligence.Schema, direct.schema);
            Assert.IsTrue(direct.bounded && direct.limitations.Any(l => l.Contains("do not prove compilation")));
            Assert.Throws<ArgumentException>(() => TutorProjectIntelligence.Capture("", "buttons"));
            Assert.Throws<ArgumentException>(() => TutorProjectIntelligence.Capture("", "all", "bad"));
        }

        [Test]
        public void ContextProjectSectionReportsBoundedSourceChangeSignalWithinFactCap()
        {
            var context = TutorContext.Capture(null, null, "v140-context-learner");
            var project = context.sections.First(s => s.name == "project");
            Assert.LessOrEqual(project.facts.Length, TutorContext.MaxFactsPerSection);
            Assert.IsTrue(project.facts.Any(f => f.StartsWith("source.files=", StringComparison.Ordinal) &&
                (f.Contains(";changed=true") || f.Contains(";changed=false"))));
            Assert.IsTrue(project.facts.Any(f => f.StartsWith("source.files=", StringComparison.Ordinal) && f.Contains(";changes=")));
            Assert.IsTrue(project.attributes.Any(a => a.key == "project.source.files" && System.Text.RegularExpressions.Regex.IsMatch(a.revision, "^[0-9a-f]{16}$")));
        }
    }
}
