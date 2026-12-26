using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV117Regression
    {
        [Test]
        public void PortableCodeAnalysisClassifiesStructuralHeuristicsLiteralsAndSyntaxImbalance()
        {
            string source = @"using UnityEngine;
namespace Sample
{
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private Rigidbody body;
        public string decoy = ""Camera.main GetComponent<Rigidbody>() Debug.Log new List<int>()"";
        public event System.Action Jumped;
        private async void Reload() { }
        private void Update()
        {
            var rb = GetComponent<Rigidbody>();
            if (Camera.main != null) { }
            if (tag == ""Enemy"") { }
            Debug.Log(""tick"");
            var list = new System.Collections.Generic.List<int>();
        }
    }
}";
            var analysis = TutorCodeAnalysis.AnalyzeSource("Assets/Scripts/PlayerController.cs", source);
            Assert.AreEqual("Assets/Scripts/PlayerController.cs", analysis.path);
            Assert.IsTrue(analysis.syntaxBalanced, "Valid source should balance braces and parentheses after literals/comments are stripped.");
            Assert.AreEqual(64, analysis.sha256.Length);
            Assert.GreaterOrEqual(analysis.lines, 18);
            var type = analysis.types.FirstOrDefault(t => t.name == "PlayerController");
            Assert.IsNotNull(type);
            Assert.AreEqual("class", type.kind);
            Assert.AreEqual("MonoBehaviour", type.baseList);
            Assert.IsTrue(type.unityBehaviour);
            Assert.Greater(type.line, 0);
            Assert.IsTrue(analysis.lifecycleHooks.Contains("Update"));
            Assert.IsTrue(analysis.serializedFields.Any(f => f.Contains("Rigidbody body")), string.Join("|", analysis.serializedFields));
            Assert.IsTrue(analysis.events.Contains("Jumped"));
            var codes = analysis.findings.Select(f => f.code).ToArray();
            CollectionAssert.Contains(codes, "serialized-reference-uninitialized");
            CollectionAssert.Contains(codes, "async-void");
            CollectionAssert.Contains(codes, "hot-path-component-lookup");
            CollectionAssert.Contains(codes, "hot-path-camera-main");
            CollectionAssert.Contains(codes, "hot-path-debug-log");
            CollectionAssert.Contains(codes, "hot-path-allocation");
            CollectionAssert.Contains(codes, "tag-string-comparison");
            Assert.AreEqual(1, analysis.findings.Count(f => f.code == "hot-path-camera-main"), "Decoy string literal must not produce a duplicate camera finding.");
            Assert.AreEqual(1, analysis.findings.Count(f => f.code == "hot-path-component-lookup"));
            foreach (var finding in analysis.findings)
            {
                Assert.IsFalse(string.IsNullOrEmpty(finding.message), finding.code);
                Assert.IsFalse(string.IsNullOrEmpty(finding.alternative), finding.code);
                Assert.IsFalse(string.IsNullOrEmpty(finding.analysisLevel), finding.code);
                Assert.GreaterOrEqual(finding.line, 0, finding.code);
                Assert.IsTrue(new[] {"structural", "heuristic", "runtime-boundary"}.Contains(finding.analysisLevel), finding.analysisLevel);
            }

            var broken = TutorCodeAnalysis.AnalyzeSource("Assets/Scripts/Broken.cs", "public class Broken { void Run( { }");
            Assert.IsFalse(broken.syntaxBalanced);
            Assert.IsTrue(broken.findings.Any(f => f.code == "syntax-balance" && f.analysisLevel == "structural"));
        }

        [Test]
        public void CodeAnalysisBridgeSnapshotIsBoundedRedactedHeuristicAndFiltersSymbols()
        {
            Assert.IsTrue(LocalBridge.IsReadOnly("code.analyze"));
            var trust = TutorAutomation.LoadTrust();
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v117-code", action = "code.analyze", target = "TutorCodeAnalysis"});
            Assert.AreEqual("OK", response.status, response.detail);
            var report = response.code;
            Assert.IsNotNull(report);
            Assert.AreEqual("tutor-code-analysis-1", report.schema);
            Assert.AreEqual(LocalBridge.Version, report.version);
            Assert.IsTrue(report.readOnly);
            Assert.IsTrue(report.bounded);
            Assert.AreEqual("heuristic-structural", report.mode);
            Assert.GreaterOrEqual(report.filesScanned, 1);
            Assert.GreaterOrEqual(report.files.Length, 1);
            Assert.LessOrEqual(report.files.Length, TutorCodeAnalysis.MaxFiles);
            var analysisFile = report.files.FirstOrDefault(f => f.path == "Assets/Editor/TutorStudy/TutorCodeAnalysis.cs");
            Assert.IsNotNull(analysisFile);
            Assert.AreEqual(64, analysisFile.sha256.Length);
            Assert.IsTrue(analysisFile.types.Any(t => t.name == "TutorCodeAnalysis"));
            CollectionAssert.Contains(report.analysisLevels, "structural");
            CollectionAssert.Contains(report.analysisLevels, "heuristic");
            CollectionAssert.Contains(report.analysisLevels, "runtime-boundary");
            Assert.IsTrue(report.limitations.Any(l => l.IndexOf("heuristic", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("compiler", StringComparison.OrdinalIgnoreCase) >= 0));
            Assert.IsTrue(report.limitations.Any(l => l.IndexOf("Roslyn", StringComparison.OrdinalIgnoreCase) >= 0));
            Assert.IsTrue(report.runtimeNextSteps.Any(s => s.IndexOf("runtime.assert", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("compile", StringComparison.OrdinalIgnoreCase) >= 0));
            string json = JsonUtility.ToJson(report);
            Assert.IsFalse(json.Contains(Application.dataPath), "Code report must not disclose absolute project paths.");
            if (trust != null)
                Assert.IsFalse(json.Contains(trust.trustKey), "Code report must never expose trust credentials.");
            var text = string.Join("\n", response.items);
            StringAssert.Contains("code.schema=tutor-code-analysis-1", text);
            StringAssert.Contains("code.mode=heuristic-structural", text);
            StringAssert.Contains("code.file[", text);
            StringAssert.Contains("code.limitation=", text);
            Assert.IsNotNull(response.evidence);

            var none = LocalBridge.Inspect(new LocalBridge.Request {id = "v117-none", action = "code.analyze", target = "NoSuchSymbolXYZ_117"});
            Assert.AreEqual("OK", none.status, none.detail);
            Assert.IsNotNull(none.code);
            Assert.AreEqual(0, none.code.filesScanned);
            Assert.AreEqual(0, none.code.findingCount);
            Assert.IsTrue(none.code.limitations.Any(l => l.IndexOf("matching", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("No project", StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }
}
