using System.Linq;
using NUnit.Framework;
namespace TutorStudy.Tests
{
    public sealed class TutorV130Regression
    {
        [Test]
        public void CodeAnalysisFindingsIncludeDeterministicTeachingConceptExplanationVerification()
        {
            string concept, explanation, verification;
            TutorCodeAnalysis.Teaching("hot-path-component-lookup", out concept, out explanation, out verification);
            Assert.AreEqual("Frame-loop allocations and lookups", concept);
            Assert.IsTrue(explanation.Contains("per-frame"));
            Assert.IsTrue(verification.Contains("Profiler"));
            TutorCodeAnalysis.Teaching("unknown-future-code", out concept, out explanation, out verification);
            Assert.AreEqual("Heuristic structural review", concept);
            Assert.IsFalse(string.IsNullOrEmpty(explanation) || string.IsNullOrEmpty(verification));
            string source = "using UnityEngine;\npublic class Probe : MonoBehaviour {\n  void Update() { var c = Camera.main; if (tag == \"Player\") Debug.Log(c); }\n}\n";
            var analysis = TutorCodeAnalysis.AnalyzeSource("Assets/Scripts/Probe.cs", source);
            Assert.Greater(analysis.findings.Length, 0);
            foreach (var f in analysis.findings)
            {
                Assert.IsFalse(string.IsNullOrEmpty(f.concept), f.code);
                Assert.IsFalse(string.IsNullOrEmpty(f.explanation), f.code);
                Assert.IsFalse(string.IsNullOrEmpty(f.verification), f.code);
                Assert.IsFalse(f.concept == "Heuristic structural review", f.code);
            }
            var projectReport = TutorCodeAnalysis.Capture();
            Assert.IsTrue(projectReport.schema.Contains("tutor-code-analysis-1"));
            Assert.IsTrue(projectReport.findings.All(f => !string.IsNullOrEmpty(f.concept) && !string.IsNullOrEmpty(f.explanation) && !string.IsNullOrEmpty(f.verification)));
            if (projectReport.findings.Length > 0)
                Assert.IsTrue(projectReport.items.Any(i => i.Contains(";concept=") && i.Contains(";explanation=") && i.Contains(";verification=")));
        }
    }
}
