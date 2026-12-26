using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TutorStudy
{
    // X18 read-only benchmark fixture / acceptance matrix summary. Counts mirror
    // the audited 142 original requirements and X01-X18 expansion snapshot; this
    // is local evidence bookkeeping, never a public readiness or external
    // acceptance claim.
    public static class TutorAcceptanceMatrix
    {
        public const string Schema = "tutor-acceptance-matrix-1";
        public const int OriginalRequirementCount = 142, VerifiedCompleteCount = 132, AwaitingAcceptanceCount = 7;
        public const int PartialOrNotStartedCount = 0, ExternalBlockedCount = 3, ExpansionVerifiedLocalCount = 18;
        public const int BenchmarkTargetCount = 9, FixtureCategoryCount = 9, MaxItems = 140;

        [Serializable] public class Row
        {
            public string id, area, localEvidence, externalBoundary, status;
        }
        [Serializable] public class Harness
        {
            public string file, purpose;
            public bool present;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, overall;
            public bool readOnly = true, bounded = true, privateDevelopment = true, publicReady = false, externalAcceptanceRequired = true;
            public int originalRequirementCount, verifiedCompleteCount, awaitingAcceptanceCount, partialOrNotStartedCount, externalBlockedCount;
            public int expansionVerifiedLocalCount, benchmarkTargetCount, fixtureCategoryCount, rowCount, harnessCount, blockerCount;
            public string[] fixtureCategories, blockers, limitations, items;
            public Row[] rows;
            public Harness[] harnesses;
        }

        public static Report Capture()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var rows = new[] {
                new Row {id = "original-142", area = "Original requirements audit", localEvidence = "requirements-audit snapshot: 132 verified, 7 awaiting acceptance, 0 partial/not-started, 3 external-blocked", externalBoundary = "External acceptance/testing and public-release decisions remain outside local automation", status = "local-audited-external-pending"},
                new Row {id = "X01-X18", area = "Expansion roadmap", localEvidence = "18 verified-local milestones v1.12.0-v1.29.0 with EditMode/MCP/standalone/analyzer/release evidence", externalBoundary = "Each milestone retains documented unverified platform/market/client boundaries", status = "verified-local"},
                new Row {id = "fixtures", area = "Benchmark fixture corpus", localEvidence = "Deterministic generated C#/lesson/Unicode/optional-package/corrupt/large fixtures with manifest hashes", externalBoundary = "Synthetic fixtures do not replace real customer/legacy Unity projects", status = "local-corpus"},
                new Row {id = "benchmarks", area = "Bounded overhead benchmarks", localEvidence = "Startup, onboarding/status tokens, latency, memory, response caps, Editor WS/CPU point-in-time observations and 0 network", externalBoundary = "Single-host observations are not universal performance guarantees", status = "measured-local"},
                new Row {id = "acceptance", area = "Acceptance matrix", localEvidence = "Automated EditMode/MCP/fresh/standalone/analyzer/distribution/release/requirements checks", externalBoundary = "Independent new-user, live AI clients, two-developer Scene Fusion, non-Windows/older Unity and public licensing review deferred", status = "automated-local-external-pending"},
                new Row {id = "public-release", area = "Public release readiness", localEvidence = "Private tarballs only; no registry publication or publish automation", externalBoundary = "No LICENSE file, independent security review, public distribution audit or v2.0 public-ready claim", status = "blocked-external"}
            };
            var harnesses = BuildHarnesses(projectRoot);
            var fixtureCategories = new[] {
                "clean-script", "compile-error-script", "large-project-60-sources", "unicode-space-path", "lesson-valid",
                "lesson-injected", "lesson-credential", "corrupt-json", "optional-package-stubs"
            };
            var blockers = new[] {
                "Independent fresh-human/new-user and live AI-client acceptance (A09/A10/UX10/D09)",
                "Two-developer Scene Fusion collaborative acceptance (S01/S09)",
                "Non-Windows, older/other Unity versions and public registry distribution audits (D01/D03/D04/D10)",
                "Owner LICENSE selection and independent security review before public release"
            };
            var limitations = new[] {
                "Read-only local acceptance bookkeeping; does not execute tests, modify files or publish anything.",
                "Counts are the audited snapshot for this private release; keep synchronized with requirements-audit and acceptance-matrix.mjs.",
                "Synthetic fixtures and local harness presence check files only; passing test evidence remains in release reports/checklists.",
                "External acceptance and public v2.0 readiness are explicitly not claimed."
            };
            var items = new List<string> {
                "acceptance.schema=" + Schema,
                "acceptance.version=" + LocalBridge.Version,
                "acceptance.overall=local-verified-external-pending;readOnly=true;bounded=true;privateDevelopment=true;publicReady=false",
                "acceptance.original=" + OriginalRequirementCount + ";verified=" + VerifiedCompleteCount + ";awaiting=" + AwaitingAcceptanceCount +
                    ";partialOrNotStarted=" + PartialOrNotStartedCount + ";externalBlocked=" + ExternalBlockedCount,
                "acceptance.expansion=" + ExpansionVerifiedLocalCount + ";benchmarkTargets=" + BenchmarkTargetCount + ";fixtureCategories=" + FixtureCategoryCount,
                "acceptance.harnesses=" + harnesses.Count(h => h.present) + "/" + harnesses.Length + ";rows=" + rows.Length + ";blockers=" + blockers.Length
            };
            items.AddRange(rows.Select(r => "acceptance.row." + r.id + "=" + r.status + ";external=" + r.externalBoundary));
            items.AddRange(fixtureCategories.Select(f => "acceptance.fixture=" + f));
            items.AddRange(harnesses.Select(h => "acceptance.harness=" + h.file + ";present=" + (h.present ? "true" : "false")));
            items.AddRange(blockers.Select((b, i) => "acceptance.blocker." + i + "=" + b));
            return new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                overall = "local-verified-external-pending",
                originalRequirementCount = OriginalRequirementCount, verifiedCompleteCount = VerifiedCompleteCount,
                awaitingAcceptanceCount = AwaitingAcceptanceCount, partialOrNotStartedCount = PartialOrNotStartedCount,
                externalBlockedCount = ExternalBlockedCount, expansionVerifiedLocalCount = ExpansionVerifiedLocalCount,
                benchmarkTargetCount = BenchmarkTargetCount, fixtureCategoryCount = fixtureCategories.Length,
                rowCount = rows.Length, harnessCount = harnesses.Length, blockerCount = blockers.Length,
                fixtureCategories = fixtureCategories, blockers = blockers, limitations = limitations,
                items = items.Take(MaxItems).ToArray(), rows = rows, harnesses = harnesses
            };
        }

        private static Harness[] BuildHarnesses(string projectRoot)
        {
            string tools = Path.Combine(projectRoot, "TutorTools");
            string tests = Path.Combine(projectRoot, "Assets", "Editor", "Tests");
            string ev = Path.Combine(projectRoot, "TutorTools", "Verification", "README.md");
            return new[] {
                H("TutorTools/requirements-audit.mjs", "Original 142 requirement checklist audit", Path.Combine(tools, "requirements-audit.mjs")),
                H("TutorTools/release-audit.mjs", "Archive manifest/integrity/secret/layout audit", Path.Combine(tools, "release-audit.mjs")),
                H("TutorTools/check-analyzers.mjs", "Analyzer baseline gate", Path.Combine(tools, "check-analyzers.mjs")),
                H("TutorTools/test-mcp.mjs", "MCP protocol/offline/live tool checks", Path.Combine(tools, "test-mcp.mjs")),
                H("TutorTools/test-fresh-onboarding.mjs", "Fresh conversation onboarding/token harness", Path.Combine(tools, "test-fresh-onboarding.mjs")),
                H("TutorTools/test-client-setup.mjs", "Isolated client configuration harness", Path.Combine(tools, "test-client-setup.mjs")),
                H("TutorTools/test-compatibility.mjs", "Portable path/live compatibility harness", Path.Combine(tools, "test-compatibility.mjs")),
                H("TutorTools/test-distribution.mjs", "Reproducible package/distribution harness", Path.Combine(tools, "test-distribution.mjs")),
                H("TutorTools/test-fixtures.mjs", "Deterministic benchmark fixture corpus harness", Path.Combine(tools, "test-fixtures.mjs")),
                H("TutorTools/acceptance-matrix.mjs", "Acceptance matrix generator/checker", Path.Combine(tools, "acceptance-matrix.mjs")),
                H("TutorTools/benchmark.mjs", "Bounded overhead benchmark", Path.Combine(tools, "benchmark.mjs")),
                H("TutorTools/verify-standalone.mjs", "Disposable Unity PlayMode/lifecycle verifier", Path.Combine(tools, "verify-standalone.mjs")),
                H("Assets/Editor/Tests (EditMode suite)", "Regression/NUnit suite (144+ tests in source checkout)", tests),
                H("TutorTools/Verification/README.md", "Verification coverage record", ev)
            };
        }
        private static Harness H(string file, string purpose, string path) =>
            new Harness {file = file, purpose = purpose, present = File.Exists(path) || Directory.Exists(path)};
    }
}
