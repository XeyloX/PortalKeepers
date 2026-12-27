using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace TutorStudy.Tests
{
    public sealed class TutorV132SourceIndexRegression
    {
        private static void WriteFiles(string root, Dictionary<string, string> files)
        {
            foreach(var kv in files)
            {
                string path = Path.Combine(root, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, kv.Value, Encoding.UTF8);
            }
        }

        [Test]
        public void SourceIndexParsesRawStringsPreprocessorCommentsAndBrokenRecovery()
        {
            string source = @"using System;
namespace Demo
{
    // class FakeComment { void Nope() {} }
    #region Helpers
    public class Real
    {
        private string a = ""class FakeString { } \"" still"";
        private string b = @""class FakeVerbatim """"quoted"""" { }"";
        private string c = """"""class FakeRaw { }"""""";
        private string d = @""""items""\s*:\s*\["";
        private string e = $""value {Compute(""x"")} and {{literal}}"";
        private int Compute(int x) => x + 1;
    }
    #endregion
}";
            var report = TutorCodeAnalysis.AnalyzeSourceIndex("Assets/Demo/Real.cs", source);
            Assert.AreEqual("tutor-source-index-1", report.schema);
            Assert.AreEqual("semantic-source-index", report.mode);
            Assert.AreEqual(LocalBridge.Version, report.version);
            Assert.IsTrue(report.readOnly && report.bounded);
            Assert.AreEqual(1, report.filesIndexed);
            Assert.AreEqual(1, report.typeCount);
            Assert.IsTrue(report.files[0].syntaxBalanced);
            Assert.AreEqual(0, report.files[0].diagnostics.Length);
            var real = report.types.Single();
            Assert.AreEqual("Demo.Real", real.fullName);
            Assert.AreEqual(6, real.memberCount);
            Assert.IsTrue(real.members.Any(m => m.name == "Compute" && m.kind == "method"));
            Assert.IsFalse(report.references.Any(r => r.toType.Contains("Fake")));

            var broken = TutorCodeAnalysis.AnalyzeSourceIndex("Assets/Demo/Broken.cs",
                "namespace Demo { public class Broken { public void Run( { }");
            Assert.IsFalse(broken.files[0].syntaxBalanced);
            Assert.IsTrue(broken.files[0].diagnostics.Length > 0, "broken source must keep diagnostics");
            Assert.IsTrue(broken.types.Any(t => t.fullName == "Demo.Broken"), "partial recovery should retain type");
            Assert.IsTrue(broken.types.Any(t => t.members.Any(m => m.name == "Run")), "partial recovery should retain member");
        }

        [Test]
        public void SourceIndexCapturesSignaturesFieldsInterfacesEventsAndLifecycleOrder()
        {
            string source = @"using System;
namespace Demo
{
    public enum Mode { Idle = 0, Run = 1 }
    public interface IHurt { void Hurt(int amount); }
    public struct Point { public int X; public int Y; }
    [Serializable]
    public class Actor : MonoBehaviour, IHurt
    {
        [SerializeField] private int secret;
        [SerializeField] private readonly int frozen;
        [NonSerialized] public int ignored;
        public int visible;
        private int hidden;
        [SerializeField] public System.Collections.Generic.List<int> items = new System.Collections.Generic.List<int>();
        public event Action Died;
        public int Value { get; private set; }
        public Actor() { }
        public Actor(int value) : this() { Value = value; }
        public void Hurt(int amount) { Value -= amount; }
        public T Convert<T>(T input) where T : class { return input; }
        public int this[int index] { get { return index; } }
        public static Actor operator +(Actor a, Actor b) { return a; }
        public static implicit operator int(Actor a) { return a.Value; }
        void Awake() { }
        void OnEnable() { }
        void Update() { }
        static void Update(int x) { }
        void HiddenUpdate(int a, int b) { }
    }
}";
            var report = TutorCodeAnalysis.AnalyzeSourceIndex("Assets/Demo/Actor.cs", source);
            Assert.AreEqual(4, report.typeCount);
            Assert.AreEqual(1, report.eventCount);
            var actor = report.types.Single(t => t.fullName == "Demo.Actor");
            Assert.IsTrue(actor.isUnityBehaviour);
            Assert.AreEqual("Demo.IHurt", string.Join(",", actor.interfaces));
            CollectionAssert.Contains(actor.baseTypes, "MonoBehaviour");
            CollectionAssert.Contains(actor.attributes, "Serializable");
            Assert.IsTrue(actor.members.Any(m => m.kind == "field" && m.name == "secret" && m.isSerializedField));
            Assert.IsTrue(actor.members.Any(m => m.kind == "field" && m.name == "frozen" && !m.isSerializedField));
            Assert.IsTrue(actor.members.Any(m => m.kind == "field" && m.name == "ignored" && !m.isSerializedField));
            Assert.IsTrue(actor.members.Any(m => m.kind == "field" && m.name == "visible" && m.isSerializedField));
            Assert.IsTrue(actor.members.Any(m => m.kind == "field" && m.name == "hidden" && !m.isSerializedField));
            var prop = actor.members.Single(m => m.kind == "property" && m.name == "Value");
            StringAssert.Contains("get", prop.signature);
            Assert.IsTrue(actor.members.Any(m => m.kind == "event" && m.name == "Died" && m.isEvent));
            var generic = actor.members.Single(m => m.kind == "method" && m.name == "Convert");
            Assert.AreEqual(1, generic.genericArity);
            CollectionAssert.Contains(generic.typeParameters, "T");
            Assert.IsTrue(generic.isPublic);
            Assert.AreEqual(2, actor.members.Count(m => m.kind == "constructor"));
            Assert.AreEqual(1, actor.members.Count(m => m.kind == "indexer"));
            Assert.AreEqual(2, actor.members.Count(m => m.kind == "operator"));
            Assert.AreEqual("Awake,OnEnable,Update", string.Join(",", actor.lifecycleHooks));
            Assert.IsFalse(actor.members.Single(m => m.kind == "method" && m.name == "Update" && m.isStatic).isLifecycleHook);
            Assert.IsFalse(actor.members.Single(m => m.kind == "method" && m.name == "HiddenUpdate").isLifecycleHook);
            Assert.IsTrue(actor.members.All(m => !string.IsNullOrEmpty(m.signature)));
        }

        [Test]
        public void SourceIndexResolvesCrossFileSymbolsPartialsAliasesAndDependencies()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-source-index-" + Guid.NewGuid().ToString("N"));
            try
            {
                WriteFiles(root, new Dictionary<string, string> {
                    { "Scripts/Core/Health.cs", "namespace Game.Core {\n  public class Health {\n    public int Value;\n    public void TakeDamage(int amount) { Value -= amount; }\n  }\n}\n" },
                    { "Scripts/Core/IDamageable.cs", "namespace Game.Core {\n  public interface IDamageable { void TakeDamage(int amount); }\n}\n" },
                    { "Scripts/Core/BaseEnemy.cs", "using UnityEngine;\nnamespace Game.Core {\n  public abstract class BaseEnemy : MonoBehaviour, IDamageable {\n    protected Health health;\n    public abstract void TakeDamage(int amount);\n  }\n}\n" },
                    { "Scripts/Core/Outer.cs", "namespace Game.Core {\n  public class Outer {\n    public class Inner { }\n  }\n}\n" },
                    { "Scripts/Game/Player.cs", "using Game.Core;\nusing Hp = Game.Core.Health;\nnamespace Game.Logic {\n  public partial class Player : BaseEnemy {\n    [SerializeField] private Hp hp;\n    private Health other;\n    private void Awake() { }\n    public void Hurt() {\n      hp.TakeDamage(1);\n      other.TakeDamage(2);\n      var probe = new Probe();\n      probe.Ping();\n    }\n  }\n}\n" },
                    { "Scripts/Game/Player.Part.cs", "using System;\nusing Game.Core;\nnamespace Game.Logic {\n  public partial class Player {\n    public event Action Died;\n    private int Heal(int v) { return v; }\n    public void Raise() { Died?.Invoke(); }\n    void Update() { Raise(); }\n  }\n}\n" },
                    { "Scripts/Game/Probe.cs", "namespace Game.Logic {\n  public class Probe {\n    public void Ping() { }\n  }\n}\n" },
                    { "Scripts/Game/Inventory.cs", "using System.Collections.Generic;\nusing Game.Core;\nnamespace Game.Logic {\n  public class Inventory {\n    private List<Health> items = new List<Health>();\n    private Dictionary<string, Health> map;\n    private Outer.Inner nested;\n    private Nullable<Probe> optional;\n  }\n}\n" }
                });
                var tracker = new TutorSourceChangeTracker(root, "Assets");
                var batch = tracker.Refresh();
                Assert.IsTrue(batch.changed);
                Assert.AreEqual(1, batch.revision);
                Assert.AreEqual(8, batch.added);
                var report = tracker.Capture("", "test-version");
                Assert.AreEqual("tutor-source-index-1", report.schema);
                Assert.AreEqual("semantic-source-index", report.mode);
                Assert.AreEqual("test-version", report.version);
                Assert.AreEqual(8, report.filesIndexed);
                Assert.AreEqual(8, report.typeCount);
                var player = report.types.Single(t => t.fullName == "Game.Logic.Player");
                Assert.IsTrue(player.partial);
                Assert.AreEqual(2, player.declarationCount);
                Assert.AreEqual(2, player.sourceFiles.Length);
                Assert.AreEqual("Game.Core.BaseEnemy", player.baseClass);
                Assert.IsTrue(player.isUnityBehaviour);
                CollectionAssert.Contains(player.baseChain, "Game.Core.BaseEnemy");
                CollectionAssert.Contains(player.baseChain, "Game.Core.IDamageable");
                Assert.AreEqual("Awake,Update", string.Join(",", player.lifecycleHooks));
                var hp = player.members.Single(m => m.name == "hp");
                Assert.IsTrue(hp.isSerializedField);
                Assert.AreEqual("Game.Core.Health", hp.resolvedReturnType);
                var other = player.members.Single(m => m.name == "other");
                Assert.IsFalse(other.isSerializedField);
                Assert.AreEqual("Game.Core.Health", other.resolvedReturnType);
                CollectionAssert.Contains(player.members.Select(m => m.name).ToList(), "Heal");
                CollectionAssert.Contains(player.members.Select(m => m.name).ToList(), "Died");
                CollectionAssert.Contains(player.dependsOn, "Game.Core.BaseEnemy");
                CollectionAssert.Contains(player.dependsOn, "Game.Core.Health");
                CollectionAssert.Contains(player.dependsOn, "Game.Logic.Probe");
                var hurt = report.references.Where(r => r.fromType == "Game.Logic.Player" && r.fromMember == "Hurt" && r.resolved).ToList();
                var damage = hurt.FirstOrDefault(r => r.toType == "Game.Core.Health" && r.toMember == "TakeDamage" && r.kind == "call");
                Assert.IsNotNull(damage);
                Assert.IsTrue(damage.crossFile);
                Assert.AreEqual("Assets/Scripts/Game/Player.cs", damage.file);
                Assert.IsTrue(hurt.Any(r => r.toType == "Game.Logic.Probe" && r.kind == "type"));
                Assert.IsTrue(hurt.Any(r => r.toType == "Game.Logic.Probe" && r.toMember == "Ping" && r.kind == "call"));
                var raise = report.references.Where(r => r.fromType == "Game.Logic.Player" && r.fromMember == "Raise" && r.resolved).ToList();
                Assert.IsTrue(raise.Any(r => r.toType == "Game.Logic.Player" && r.toMember == "Died" && r.kind == "event"));
                var probe = report.types.Single(t => t.fullName == "Game.Logic.Probe");
                CollectionAssert.Contains(probe.referencedBy, "Game.Logic.Player");
                var baseEnemy = report.types.Single(t => t.fullName == "Game.Core.BaseEnemy");
                Assert.IsTrue(baseEnemy.isAbstract && baseEnemy.isUnityBehaviour);
                CollectionAssert.Contains(baseEnemy.interfaces, "Game.Core.IDamageable");
                var inventory = report.types.Single(t => t.fullName == "Game.Logic.Inventory");
                Assert.AreEqual("Game.Core.Outer.Inner", inventory.members.Single(m => m.name == "nested").resolvedReturnType);
                CollectionAssert.Contains(inventory.dependsOn, "Game.Core.Health");
                CollectionAssert.Contains(inventory.dependsOn, "Game.Core.Outer.Inner");
                Assert.AreEqual("", inventory.members.Single(m => m.name == "map").resolvedReturnType);
                StringAssert.StartsWith("Dictionary", inventory.members.Single(m => m.name == "map").returnType);
                Assert.IsTrue(report.crossFileReferenceCount > 0);
                Assert.IsTrue(report.references.Any(r => !r.resolved && r.target == "MonoBehaviour"));
                CollectionAssert.Contains(report.types.Single(t => t.fullName == "Game.Core.Health").referencedBy, "Game.Logic.Inventory");
                Assert.IsTrue(report.items.Length > 0 && report.items[0].StartsWith("source.schema=tutor-source-index-1"));
                Assert.IsTrue(report.limitations.Any(l => l.Contains("Source-only name resolution")));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [Test]
        public void SourceIndexTrackerTracksChangesWithoutCompilationAndHonorsFilter()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-source-tracker-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var tracker = new TutorSourceChangeTracker(root, "Assets");
                var empty = tracker.Refresh();
                Assert.IsFalse(empty.changed);
                Assert.AreEqual(0, empty.revision);
                Assert.AreEqual(0, tracker.TrackedFileCount);

                string aPath = Path.Combine(root, "A.cs");
                File.WriteAllText(aPath, "namespace T { public class Alpha { public void One() { } } }", Encoding.UTF8);
                var added = tracker.Refresh();
                Assert.IsTrue(added.changed);
                Assert.AreEqual(1, added.added);
                Assert.AreEqual(1, added.revision);
                Assert.AreEqual("added", added.changes[0].kind);
                var report = tracker.Capture("", "v");
                Assert.AreEqual("Assets/A.cs", report.files[0].path);
                Assert.AreEqual(64, report.files[0].sha256.Length);
                Assert.AreEqual(1, report.revision);
                string firstSha = report.files[0].sha256;

                var unchanged = tracker.Refresh();
                Assert.IsFalse(unchanged.changed);
                Assert.AreEqual(1, unchanged.revision);
                Assert.AreEqual(1, tracker.Capture().revision);

                File.WriteAllText(aPath, "namespace T { public class Alpha { public void One() { } public void Two() { } } }", Encoding.UTF8);
                var modified = tracker.Refresh();
                Assert.IsTrue(modified.changed);
                Assert.AreEqual(1, modified.modified);
                Assert.AreEqual(2, modified.revision);
                Assert.AreEqual(firstSha, modified.changes[0].beforeSha256);
                Assert.AreNotEqual(firstSha, modified.changes[0].afterSha256);
                Assert.AreEqual(2, tracker.Capture().types.Single().members.Length);
                Assert.AreEqual(2, tracker.Capture().changeCount);

                File.WriteAllText(aPath, "namespace T { public class Alpha { public void Broken( { }", Encoding.UTF8);
                var broken = tracker.Refresh();
                Assert.IsTrue(broken.changed);
                Assert.AreEqual(3, broken.revision);
                report = tracker.Capture();
                Assert.IsFalse(report.files[0].syntaxBalanced);
                Assert.IsTrue(report.files[0].diagnostics.Length > 0);

                File.WriteAllText(aPath, "namespace T { public class Alpha { public Shared field; } }", Encoding.UTF8);
                string sharedPath = Path.Combine(root, "Shared.cs");
                File.WriteAllText(sharedPath, "namespace T { public class Shared { public void Ping() { } } }", Encoding.UTF8);
                var mixed = tracker.Refresh();
                Assert.IsTrue(mixed.changed);
                Assert.AreEqual(1, mixed.modified);
                Assert.AreEqual(1, mixed.added);
                Assert.AreEqual(4, mixed.revision);
                report = tracker.Capture();
                Assert.AreEqual(2, report.filesIndexed);
                Assert.IsTrue(report.references.Any(r => r.resolved && r.fromType == "T.Alpha" && r.fromMember == "field" &&
                    r.toType == "T.Shared" && r.crossFile));
                var filtered = tracker.Capture("Shared");
                Assert.AreEqual("Shared", filtered.filter);
                Assert.AreEqual(1, filtered.typeCount);
                Assert.AreEqual("T.Shared", filtered.types[0].fullName);
                Assert.IsTrue(filtered.files.Any(f => f.path == "Assets/Shared.cs"));
                Assert.IsTrue(filtered.references.All(r => r.fromType == "T.Shared" || r.toType == "T.Shared" ||
                    r.file.Contains("Shared") || r.toMember.Contains("Shared") || r.kind.Contains("Shared")));

                File.Delete(sharedPath);
                var removed = tracker.Refresh();
                Assert.IsTrue(removed.changed);
                Assert.AreEqual(1, removed.removed);
                Assert.AreEqual(5, removed.revision);
                report = tracker.Capture();
                Assert.AreEqual(1, report.filesIndexed);
                Assert.AreEqual("removed", report.changes[report.changes.Length - 1].kind);

                tracker.Reset();
                Assert.AreEqual(0, tracker.Revision);
                Assert.AreEqual(0, tracker.TrackedFileCount);
                var afterReset = tracker.Refresh();
                Assert.AreEqual(1, afterReset.added);
                Assert.AreEqual(1, afterReset.revision);
                Assert.AreEqual(1, tracker.TotalChangeCount);

                var missing = new TutorSourceChangeTracker(Path.Combine(root, "missing-root"), "Assets");
                var missingBatch = missing.Refresh();
                Assert.IsFalse(missingBatch.changed);
                Assert.AreEqual(0, missing.TrackedFileCount);
                Assert.IsTrue(missing.Capture().limitations.Any(l => l.Contains("root unavailable")));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [Test]
        public void SourceIndexTrackerReusesUnchangedMetadataAndPeriodicallyRehashesContent()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-source-reuse-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string aPath = Path.Combine(root, "A.cs");
                string original = "namespace T { public class Alpha { public int Value; } }";
                File.WriteAllText(aPath, original, Encoding.UTF8);
                var tracker = new TutorSourceChangeTracker(root, "Assets");
                var first = tracker.Refresh();
                Assert.AreEqual(1, first.added);
                var firstReport = tracker.Capture();
                Assert.AreEqual(1, firstReport.filesRehashed);
                Assert.AreEqual(0, firstReport.filesStatReused);
                Assert.IsFalse(firstReport.fullContentVerification);

                var reused = tracker.Refresh();
                var reusedReport = tracker.Capture();
                Assert.IsFalse(reused.changed);
                Assert.AreEqual(0, reusedReport.filesRehashed);
                Assert.AreEqual(1, reusedReport.filesStatReused);

                // Generations 1-9 use metadata reuse; generation 10 forces a full
                // content verification so same-size/same-timestamp edits are bounded.
                for(int i = 0; i < 7; i++) Assert.IsFalse(tracker.Refresh().changed);
                DateTime oldWrite = File.GetLastWriteTimeUtc(aPath);
                string changed = original.Replace("Value", "Valu3");
                Assert.AreEqual(original.Length, changed.Length);
                File.WriteAllText(aPath, changed, Encoding.UTF8);
                File.SetLastWriteTimeUtc(aPath, oldWrite);
                var verified = tracker.Refresh();
                var verifiedReport = tracker.Capture();
                Assert.IsTrue(verified.changed);
                Assert.AreEqual(1, verified.modified);
                Assert.IsTrue(verifiedReport.fullContentVerification);
                Assert.AreEqual(1, verifiedReport.filesRehashed);
                Assert.AreEqual(0, verifiedReport.filesStatReused);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [Test]
        public void SourceIndexTrackerBoundsCandidatesRetainsEntriesOnReadAndEnumerationFailures()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-source-bounds-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                // 600 files exceed MaxFiles (512) and the bounded candidate window (576).
                for(int i = 1; i <= 600; i++)
                    File.WriteAllText(Path.Combine(root, "F" + i.ToString("D4") + ".cs"),
                        "namespace Bounds { public class C" + i.ToString("D4") + " { } }", Encoding.UTF8);
                var tracker = new TutorSourceChangeTracker(root, "Assets");
                var batch = tracker.Refresh();
                Assert.IsTrue(batch.changed);
                Assert.IsTrue(batch.truncated);
                Assert.AreEqual(TutorSourceIndex.MaxFiles, batch.added);
                Assert.AreEqual(TutorSourceIndex.MaxFiles, batch.trackedFiles);
                Assert.AreEqual(600 - TutorSourceIndex.MaxFiles, tracker.Capture().filesSkipped);
                Assert.AreEqual(1, batch.revision);
                var full = tracker.Capture();
                Assert.AreEqual(TutorSourceIndex.MaxFiles, full.filesIndexed);
                Assert.AreEqual(TutorSourceIndex.MaxFiles, full.files.Length);
                Assert.IsTrue(full.truncated);
                Assert.AreEqual(600 - TutorSourceIndex.MaxFiles, full.filesSkipped);
                Assert.AreEqual("Assets/F0001.cs", full.files[0].path);
                Assert.AreEqual("Assets/F0512.cs", full.files[full.files.Length - 1].path);

                // A transient read failure keeps the prior parsed entry and revision.
                string smallRoot = Path.Combine(Path.GetTempPath(), "tutor-source-read-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(smallRoot);
                try
                {
                    File.WriteAllText(Path.Combine(smallRoot, "A.cs"), "namespace T { public class A { } }", Encoding.UTF8);
                    File.WriteAllText(Path.Combine(smallRoot, "B.cs"), "namespace T { public class B { } }", Encoding.UTF8);
                    var small = new TutorSourceChangeTracker(smallRoot, "Assets");
                    var firstSmall = small.Refresh();
                    Assert.AreEqual(2, firstSmall.added);
                    string lockedPath = Path.Combine(smallRoot, "A.cs");
                    using(var lockedFile = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        var readFailed = small.Refresh();
                        Assert.IsFalse(readFailed.changed);
                        Assert.IsTrue(readFailed.readErrors);
                        Assert.AreEqual(0, readFailed.removed);
                        Assert.AreEqual(firstSmall.revision, readFailed.revision);
                        Assert.AreEqual(2, readFailed.trackedFiles);
                        var readFailedReport = small.Capture();
                        Assert.AreEqual(2, readFailedReport.filesIndexed);
                        Assert.AreEqual("Assets/A.cs", readFailedReport.files[0].path);
                        Assert.IsTrue(readFailedReport.limitations.Any(l => l.Contains("could not be read")));
                    }
                }
                finally { try { Directory.Delete(smallRoot, true); } catch { } }

                // A transient enumeration failure must retain every prior entry
                // (the limitation text promises retention) and keep the revision.
                int revisionBefore = tracker.Revision;
                tracker.EnumerateOverride = _ => { throw new IOException("simulated enumeration failure"); };
                var enumerationFailed = tracker.Refresh();
                Assert.IsFalse(enumerationFailed.changed);
                Assert.IsTrue(enumerationFailed.readErrors);
                Assert.AreEqual(0, enumerationFailed.removed);
                Assert.AreEqual(0, enumerationFailed.changeCount);
                Assert.AreEqual(revisionBefore, enumerationFailed.revision);
                Assert.AreEqual(TutorSourceIndex.MaxFiles, tracker.TrackedFileCount);
                var failedReport = tracker.Capture();
                Assert.AreEqual(revisionBefore, failedReport.revision);
                Assert.AreEqual(TutorSourceIndex.MaxFiles, failedReport.filesIndexed);
                Assert.IsTrue(failedReport.limitations.Any(l => l.Contains("previous entries were retained")));

                // Recovery clears the transient limitation without inventing changes.
                tracker.EnumerateOverride = null;
                var recovered = tracker.Refresh();
                Assert.IsFalse(recovered.changed);
                Assert.IsFalse(recovered.readErrors);
                Assert.AreEqual(revisionBefore, recovered.revision);
                Assert.IsFalse(tracker.Capture().limitations.Any(l => l.Contains("previous entries were retained")));
                Assert.IsFalse(tracker.Capture().limitations.Any(l => l.Contains("could not be read")));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [Test]
        public void ExistingHeuristicSchemaAndAdditiveSourceIndexApiRemainCompatible()
        {
            Assert.AreEqual("tutor-code-analysis-1", TutorCodeAnalysis.Schema);
            Assert.AreEqual("tutor-source-index-1", TutorCodeAnalysis.SourceIndexSchema);
            var parsed = TutorCodeAnalysis.AnalyzeSourceIndex("Assets/One.cs", "public class One { public int X; }");
            Assert.AreEqual("tutor-source-index-1", parsed.schema);
            Assert.AreEqual("semantic-source-index", parsed.mode);
            Assert.AreEqual(LocalBridge.Version, parsed.version);
            Assert.IsTrue(parsed.readOnly && parsed.bounded);
            Assert.AreEqual(1, parsed.typeCount);
            Assert.AreEqual(1, parsed.serializedFieldCount);
            Assert.AreEqual("One.X", parsed.types[0].fullName + "." + parsed.types[0].members[0].name);
        }
    }
}
