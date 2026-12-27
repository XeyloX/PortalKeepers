using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;

namespace TutorStudy.Tests
{
    // M02 compiler-validated semantic resolution regression coverage. The
    // compiler backend is optional: when Roslyn or Unity reference assemblies
    // are not discoverable these tests fail loudly rather than silently
    // exercising only the fallback path.
    public sealed class TutorV135SemanticCompilerRegression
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

        private static string TempRoot()
        {
            string root = Path.Combine(Path.GetTempPath(), "tutor-v135-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static string FindUnityDataRoot()
        {
            string env = Environment.GetEnvironmentVariable("TUTOR_UNITY_DATA");
            if(!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env.Replace('\\', '/').TrimEnd('/');
            try
            {
                Type appType = Type.GetType("UnityEditor.EditorApplication, UnityEditor.CoreModule") ?? Type.GetType("UnityEditor.EditorApplication, UnityEditor");
                var prop = appType != null ? appType.GetProperty("applicationContentsPath", BindingFlags.Public | BindingFlags.Static) : null;
                string exe = prop != null ? Convert.ToString(prop.GetValue(null, null)) : "";
                if(!string.IsNullOrEmpty(exe) && File.Exists(Path.Combine(exe, "DotNetSdkRoslyn", "Microsoft.CodeAnalysis.CSharp.dll")))
                    return exe.Replace('\\', '/').TrimEnd('/');
            }
            catch { }
            try
            {
                string hub = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unity", "Hub", "Editor");
                if(Directory.Exists(hub))
                {
                    foreach(var version in Directory.EnumerateDirectories(hub).OrderByDescending(d => d, StringComparer.Ordinal))
                    {
                        string data = Path.Combine(version, "Editor", "Data");
                        if(File.Exists(Path.Combine(data, "DotNetSdkRoslyn", "Microsoft.CodeAnalysis.CSharp.dll")) &&
                           File.Exists(Path.Combine(data, "NetStandard", "ref", "2.1.0", "netstandard.dll")))
                            return data.Replace('\\', '/').TrimEnd('/');
                    }
                }
            }
            catch { }
            return "";
        }

        private static SourceIndexCompilerContext CompilerContext(string[] files, params string[] extraRefs)
        {
            string data = FindUnityDataRoot();
            Assert.IsTrue(data.Length > 0, "A Unity Editor Data folder with Roslyn and NetStandard references is required for compiler tests.");
            string roslyn = Environment.GetEnvironmentVariable("TUTOR_ROSLYN_DIR");
            string mono = data + "/MonoBleedingEdge/lib/mono/4.5";
            if(string.IsNullOrEmpty(roslyn)) roslyn = File.Exists(mono + "/Microsoft.CodeAnalysis.CSharp.dll")
                ? mono : data + "/DotNetSdkRoslyn";
            var refs = new List<string> {
                data + "/NetStandard/ref/2.1.0/netstandard.dll",
                data + "/Managed/UnityEngine/UnityEngine.CoreModule.dll"
            };
            if(extraRefs != null) refs.AddRange(extraRefs);
            var unit = new SourceIndexCompilationUnit {
                name = "TutorV135Tests",
                sourceFiles = files,
                metadataReferences = refs.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                preprocessorSymbols = Array.Empty<string>()
            };
            return new SourceIndexCompilerContext {
                units = new[] { unit }, roslynDirectory = roslyn, allowLoadedAssemblies = false, maxDiagnostics = 24
            };
        }

        private static SourceIndexCompilerContext WithUnits(SourceIndexCompilerContext template, params SourceIndexCompilationUnit[] units)
        {
            var copy = new SourceIndexCompilerContext {
                units = units, roslynDirectory = template.roslynDirectory, allowLoadedAssemblies = template.allowLoadedAssemblies,
                maxDiagnostics = template.maxDiagnostics, maxCompilerOccurrences = template.maxCompilerOccurrences,
                maxCompilationUnits = template.maxCompilationUnits, maxMetadataReferences = template.maxMetadataReferences
            };
            return copy;
        }

        [Test]
        public void CompilerValidatesInternalSymbolsAndUpgradesExternalUnityAndBclTargets()
        {
            string root = TempRoot();
            try
            {
                WriteFiles(root, new Dictionary<string, string> {
                    { "Enemy.cs", @"using UnityEngine;
namespace Demo
{
    public class Enemy : MonoBehaviour
    {
        private Target target = new Target();
        public void Tick()
        {
            Debug.Log(""t"");
            target.Ping();
        }
    }
}" },
                    { "Target.cs", @"namespace Demo
{
    public class Target
    {
        public void Ping() { }
    }
}" }
                });
                var tracker = new TutorSourceChangeTracker(root, "");
                tracker.Refresh();
                var ctx = CompilerContext(new[] { "Enemy.cs", "Target.cs" });
                var report = tracker.Capture("", "v135-test", ctx);

                Assert.AreEqual("roslyn-compiler", report.semanticBackend);
                Assert.AreEqual("compiler-validated", report.semanticStatus);
                Assert.IsFalse(report.fallback, "compiler ran successfully");
                Assert.AreEqual("", report.fallbackReason);
                Assert.IsTrue(report.compilerAvailable);
                Assert.IsTrue(report.compilerVersion.StartsWith("3.", StringComparison.Ordinal) || report.compilerVersion.StartsWith("4.", StringComparison.Ordinal), "locally available Unity Roslyn version recorded: " + report.compilerVersion);
                Assert.AreEqual(1, report.compilerUnitsCompiled);
                Assert.AreEqual(2, report.compilerFilesCovered);
                Assert.AreEqual(2, report.compilerFilesTotal);
                Assert.AreEqual(0, report.compilerErrorCount);
                Assert.IsTrue(report.provenance.Any(p => p.StartsWith("roslyn-compiler:", StringComparison.Ordinal)));
                Assert.IsFalse(report.limitations.Any(l => l.Contains("Source-only name resolution")), "compiler pass replaces the source-only limitation");
                Assert.AreEqual(0, report.items[0].IndexOf("source.schema=tutor-source-index-1", StringComparison.Ordinal));
                Assert.AreEqual(0, report.items[1].IndexOf("source.backend=roslyn-compiler", StringComparison.Ordinal));
                Assert.IsTrue(report.items.Any(i => i.Contains("provenance=")), "resolved reference items carry provenance");

                var enemy = report.types.Single(t => t.fullName == "Demo.Enemy");
                Assert.IsTrue(enemy.compilerVerified);
                Assert.AreEqual("verified", enemy.compilerStatus);
                Assert.IsTrue(enemy.compilerUnityBehaviourKnown);
                Assert.IsTrue(enemy.compilerUnityBehaviour);
                Assert.IsTrue(enemy.isUnityBehaviour);
                Assert.AreEqual("UnityEngine.MonoBehaviour", enemy.compilerBaseClass);
                var monoRef = report.references.First(r => r.target.Contains("MonoBehaviour"));
                Assert.IsTrue(monoRef.resolved, "compiler upgraded external base reference");
                Assert.AreEqual("external", monoRef.compilerStatus);
                Assert.AreEqual("roslyn-compiler", monoRef.provenance);
                Assert.IsTrue(monoRef.compilerVerified);
                Assert.AreEqual("UnityEngine.MonoBehaviour", monoRef.toType);
                Assert.IsTrue(monoRef.compilerTarget.Contains("MonoBehaviour"));
                Assert.IsTrue(report.compilerExternalReferenceCount > 0);
                var ping = report.references.FirstOrDefault(r => r.toType == "Demo.Target" && r.toMember == "Ping");
                Assert.IsNotNull(ping, "cross-file member reference");
                Assert.IsTrue(ping.resolved);
                Assert.AreEqual("verified", ping.compilerStatus);
                Assert.IsTrue(ping.compilerVerified);
                Assert.AreEqual("source-index+roslyn-compiler", ping.provenance);
                Assert.IsTrue(report.compilerValidatedReferenceCount > 0);
                Assert.AreEqual(report.referenceCount, report.resolvedReferenceCount + report.unresolvedReferenceCount);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Test]
        public void FallbackIsExplicitAndDeterministicWhenCompilerDirectoryIsUnavailable()
        {
            string root = TempRoot();
            try
            {
                WriteFiles(root, new Dictionary<string, string> {
                    { "Enemy.cs", @"using UnityEngine;
namespace Demo { public class Enemy : MonoBehaviour { public void Tick() { } } }" }
                });
                var tracker = new TutorSourceChangeTracker(root, "");
                tracker.Refresh();
                var missing = new SourceIndexCompilerContext {
                    roslynDirectory = Path.Combine(root, "no-roslyn-here"), allowLoadedAssemblies = true
                };
                var report = tracker.Capture("", "v135-test", missing);
                Assert.AreEqual("source-only", report.semanticBackend);
                Assert.AreEqual("fallback", report.semanticStatus);
                Assert.IsTrue(report.fallback);
                Assert.IsFalse(report.compilerAvailable);
                Assert.IsTrue(report.fallbackReason.Length > 0);
                Assert.IsFalse(report.fallbackReason.Contains(root), "fallback reason must not expose the absolute local compiler path");
                Assert.IsFalse(string.Join("\n", report.provenance).Contains(root), "provenance must not expose the absolute local compiler path");
                Assert.IsFalse(string.Join("\n", report.items).Contains(root), "items must not expose the absolute local compiler path");
                Assert.IsTrue(report.limitations.Any(l => l.Contains("unsaved Editor buffers")), "disk-only source snapshot limitation missing");
                Assert.IsTrue(report.limitations.Any(l => l.Contains("Compiler fallback:")));
                Assert.IsTrue(report.provenance.Any(p => p.StartsWith("compiler-fallback:", StringComparison.Ordinal)));
                Assert.IsTrue(report.references.Any(r => !r.resolved && r.target == "MonoBehaviour"), "fallback preserves source-only unresolved external base");
                Assert.IsTrue(report.references.All(r => r.provenance == "source-index"));
                Assert.IsTrue(report.types.All(t => !t.compilerVerified && t.compilerStatus == "not-observed"));
                Assert.AreEqual(0, report.items[0].IndexOf("source.schema=tutor-source-index-1", StringComparison.Ordinal));
                Assert.AreEqual(0, report.items[1].IndexOf("source.backend=source-only;status=fallback", StringComparison.Ordinal));
                // Capture without a context uses the same source-only fallback.
                var none = tracker.Capture("", "v135-test");
                Assert.AreEqual("fallback", none.semanticStatus);
                Assert.IsTrue(none.limitations.Any(l => l.Contains("Source-only name resolution")));
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Test]
        public void CompilerReportsDiagnosticsPartialCoverageAndHonorsPreprocessorSymbols()
        {
            string root = TempRoot();
            try
            {
                WriteFiles(root, new Dictionary<string, string> {
                    { "Good.cs", @"using UnityEngine;
namespace Demo { public class Good : MonoBehaviour { public int Value; } }" },
                    { "Bad.cs", @"using Missing.Namespace;
namespace Demo { public class Bad : NotAType { public void M() { Nope(); } } }" },
                    { "Conditional.cs", @"namespace Demo
{
#if FEATURE_ON
    public class Enabled { }
#else
    public class Disabled { }
#endif
}" }
                });
                var tracker = new TutorSourceChangeTracker(root, "");
                tracker.Refresh();

                // Partial coverage: only Good is in the unit.
                var partial = tracker.Capture("", "", CompilerContext(new[] { "Good.cs" }));
                Assert.AreEqual("compiler-partial", partial.semanticStatus);
                Assert.IsTrue(partial.fallback == false);
                Assert.AreEqual(1, partial.compilerFilesCovered);
                Assert.AreEqual(3, partial.compilerFilesTotal);
                Assert.IsTrue(partial.truncated);
                Assert.IsTrue(partial.limitations.Any(l => l.Contains("Compiler validation is partial")));
                var badRef = partial.references.FirstOrDefault(r => r.file == "Bad.cs" || (r.target != null && r.target.Contains("NotAType")));
                Assert.IsNotNull(badRef);
                Assert.AreEqual("not-covered", badRef.compilerStatus);
                Assert.IsFalse(badRef.compilerVerified);

                // Compiler diagnostics are surfaced, bounded and classify partial.
                var withBad = tracker.Capture("", "", CompilerContext(new[] { "Good.cs", "Bad.cs", "Conditional.cs" }));
                Assert.AreEqual("compiler-partial", withBad.semanticStatus);
                Assert.IsTrue(withBad.compilerErrorCount > 0, "missing namespace/base/type should produce compiler errors");
                Assert.IsTrue(withBad.compilerDiagnostics.Length > 0 && withBad.compilerDiagnostics.Length <= 24);
                Assert.IsTrue(withBad.compilerDiagnostics.Any(d => d.Contains("CS")));
                Assert.IsTrue(withBad.limitations.Any(l => l.Contains("Compiler validation is partial")));
                var good = withBad.types.Single(t => t.fullName == "Demo.Good");
                Assert.IsTrue(good.compilerVerified);
                Assert.AreEqual("UnityEngine.MonoBehaviour", good.compilerBaseClass);
                // Both branches remain in the source index, while compiler
                // evidence covers only the active branch for this unit.
                Assert.IsTrue(withBad.types.Any(t => t.fullName == "Demo.Enabled"));
                Assert.IsTrue(withBad.types.Any(t => t.fullName == "Demo.Disabled"));
                // With no preprocessor symbols the #else branch is active.
                Assert.IsTrue(withBad.types.Single(t => t.fullName == "Demo.Disabled").compilerVerified);
                Assert.AreEqual("not-observed", withBad.types.Single(t => t.fullName == "Demo.Enabled").compilerStatus);
                Assert.IsFalse(withBad.types.Single(t => t.fullName == "Demo.Enabled").compilerVerified);

                // Per-unit defines change which branch the compiler validates.
                var defined = CompilerContext(new[] { "Conditional.cs" });
                defined.units[0].preprocessorSymbols = new[] { "FEATURE_ON" };
                var definedReport = tracker.Capture("", "", defined);
                Assert.IsTrue(definedReport.types.Single(t => t.fullName == "Demo.Enabled").compilerVerified);
                Assert.IsFalse(definedReport.types.Single(t => t.fullName == "Demo.Disabled").compilerVerified);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        [Test]
        public void IncrementalCompilerTrackingReusesUnitsAndSyntaxTreesAndSupportsFiltering()
        {
            string root = TempRoot();
            try
            {
                WriteFiles(root, new Dictionary<string, string> {
                    { "A.cs", @"using UnityEngine;
namespace Demo { public class A : MonoBehaviour { public B b = new B(); } }" },
                    { "B.cs", @"namespace Demo { public class B { public void Run() { } } }" }
                });
                var tracker = new TutorSourceChangeTracker(root, "");
                tracker.Refresh();
                var ctx = CompilerContext(new[] { "A.cs", "B.cs" });
                var first = tracker.Capture("", "", ctx);
                Assert.AreEqual("compiler-validated", first.semanticStatus);
                Assert.AreEqual(1, first.compilerUnitsCompiled);
                Assert.AreEqual(0, first.compilerUnitsReused);
                Assert.AreEqual(2, first.compilerSyntaxTreesParsed);
                Assert.AreEqual(0, first.compilerSyntaxTreesReused);

                // Unchanged capture is served by the cached compiled report.
                var same = tracker.Capture("", "", ctx);
                Assert.AreEqual(1, same.compilerRunCount);
                Assert.AreEqual(1, same.compilerUnitsCompiled);
                Assert.AreEqual(2, same.compilerSyntaxTreesParsed);

                // Modify one file: unit recompiles, unchanged tree is reused.
                File.WriteAllText(Path.Combine(root, "B.cs"), @"namespace Demo { public class B { public int Value; public void Run() { } } }", Encoding.UTF8);
                tracker.Refresh();
                var changed = tracker.Capture("", "", ctx);
                Assert.AreEqual("compiler-validated", changed.semanticStatus);
                Assert.AreEqual(1, changed.compilerRunCount);
                Assert.AreEqual(1, changed.compilerUnitsCompiled);
                Assert.AreEqual(0, changed.compilerUnitsReused);
                Assert.AreEqual(1, changed.compilerSyntaxTreesParsed);
                Assert.AreEqual(1, changed.compilerSyntaxTreesReused, "unchanged A tree should be reused");
                Assert.IsTrue(changed.types.Single(t => t.fullName == "Demo.B").members.Any(m => m.name == "Value"));

                // Unchanged capture is served by the cached compiled report.
                var sameAgain = tracker.Capture("", "", ctx);
                Assert.AreEqual(1, sameAgain.compilerRunCount);
                Assert.AreEqual(1, sameAgain.compilerUnitsCompiled);
                Assert.AreEqual(1, sameAgain.compilerSyntaxTreesParsed);
                Assert.AreEqual(1, sameAgain.compilerSyntaxTreesReused);
                // A different context verifies the bounded unit cache independently:
                // the same immutable unit is reused without recompilation/parsing.
                var ctxVariant = WithUnits(ctx, ctx.units[0]);
                ctxVariant.maxDiagnostics = 12;
                var reused = tracker.Capture("", "", ctxVariant);
                Assert.AreEqual(1, reused.compilerRunCount);
                Assert.AreEqual(1, reused.compilerUnitsReused);
                Assert.AreEqual(0, reused.compilerUnitsCompiled);
                Assert.AreEqual(2, reused.compilerSyntaxTreesReused);
                Assert.AreEqual(0, reused.compilerSyntaxTreesParsed);

                // Two compilation units on a fresh tracker: changing A
                // recompiles only its unit. UnitA contains both files so its
                // cross-file reference resolves; UnitB compiles B independently
                // and stays cached after A changes.
                tracker = new TutorSourceChangeTracker(root, "");
                tracker.Refresh();
                var unitA = new SourceIndexCompilationUnit { name = "UnitA", sourceFiles = new[] { "A.cs", "B.cs" }, metadataReferences = ctx.units[0].metadataReferences };
                var unitB = new SourceIndexCompilationUnit { name = "UnitB", sourceFiles = new[] { "B.cs" }, metadataReferences = ctx.units[0].metadataReferences };
                var units = WithUnits(ctx, unitA, unitB);
                var multi = tracker.Capture("", "", units);
                Assert.AreEqual(2, multi.compilerUnitsCompiled);
                Assert.AreEqual("compiler-validated", multi.semanticStatus);
                File.WriteAllText(Path.Combine(root, "A.cs"), @"using UnityEngine;
namespace Demo { public class A : MonoBehaviour { public B b = new B(); public void Act() { b.Run(); } } }", Encoding.UTF8);
                tracker.Refresh();
                var multi2 = tracker.Capture("", "", units);
                Assert.AreEqual(1, multi2.compilerUnitsCompiled);
                Assert.AreEqual(1, multi2.compilerUnitsReused);
                Assert.AreEqual(1, multi2.compilerSyntaxTreesParsed);
                Assert.AreEqual(2, multi2.compilerSyntaxTreesReused);
                Assert.AreEqual("compiler-validated", multi2.semanticStatus);

                // Filtered view preserves compiler provenance and recomputes counters.
                var filtered = tracker.Capture("Demo.A", "", units);
                Assert.AreEqual("Demo.A", filtered.filter);
                Assert.AreEqual("roslyn-compiler", filtered.semanticBackend);
                Assert.AreEqual("compiler-validated", filtered.semanticStatus);
                Assert.IsTrue(filtered.provenance.Length > 0);
                Assert.AreEqual(0, filtered.items[0].IndexOf("source.schema=", StringComparison.Ordinal));
                Assert.IsTrue(filtered.items[1].StartsWith("source.backend=roslyn-compiler", StringComparison.Ordinal));
                Assert.AreEqual(filtered.references.Count(r => r.compilerStatus == "verified"), filtered.compilerValidatedReferenceCount);
                Assert.AreEqual(filtered.references.Count(r => r.compilerStatus == "upgraded"), filtered.compilerUpgradedReferenceCount);
                Assert.AreEqual(filtered.references.Count(r => r.compilerStatus == "external"), filtered.compilerExternalReferenceCount);
                Assert.AreEqual(filtered.references.Count(r => r.compilerStatus == "conflict"), filtered.compilerConflictCount);
                Assert.IsTrue(filtered.types.Any(t => t.fullName == "Demo.A" && t.compilerVerified));
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }
    }
}
