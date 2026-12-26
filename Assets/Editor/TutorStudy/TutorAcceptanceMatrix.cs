using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // X18 / corrective audit: read-only acceptance bookkeeping derived from
    // source-controlled evidence snapshots when available. Counts are never
    // hardcoded and installed-package mode reports snapshot unavailability
    // rather than inventing verified totals.
    public static class TutorAcceptanceMatrix
    {
        public const string Schema = "tutor-acceptance-matrix-1";
        public const int MaxItems = 140;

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
            public string schema = Schema, version, generatedUtc, overall, evidenceMode;
            public bool readOnly = true, bounded = true, privateDevelopment = true, publicReady = false, externalAcceptanceRequired = true;
            public bool requirementsSnapshotAvailable, expansionSnapshotAvailable, benchmarkResultsAvailable;
            public int originalRequirementCount, verifiedCompleteCount, awaitingAcceptanceCount, partialOrNotStartedCount, externalBlockedCount;
            public int expansionTotalCount, expansionVerifiedLocalCount, benchmarkTargetCount, benchmarkPassedCount, fixtureCategoryCount, rowCount, harnessCount, blockerCount;
            public string[] fixtureCategories, blockers, limitations, items;
            public Row[] rows;
            public Harness[] harnesses;
        }

        public static Report Capture()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string remediationPath = Path.Combine(projectRoot, "TutorTools", "remediation-ledger.json");
            string remediationText = ReadBounded(remediationPath, 1048576);
            bool reqAvailable, expAvailable, benchAvailable;
            int originalTotal, expTotal, expVerified, benchTotal, benchPassed;
            Dictionary<string, int> counts;
            if(remediationText.Length > 0) counts = ParseRemediationOriginal(remediationText, out reqAvailable, out originalTotal);
            else counts = ParseRequirementCounts(Path.Combine(projectRoot, "TutorTools", "requirements.json"), out reqAvailable, out originalTotal);
            if(remediationText.Length > 0) ParseRemediationExpansion(remediationText, out expAvailable, out expTotal, out expVerified);
            else ParseExpansion(Path.Combine(projectRoot, "TutorTools", "overnight-requirements.json"), out expAvailable, out expTotal, out expVerified);
            ParseBenchmark(Path.Combine(projectRoot, "docs", "tutor-benchmark-results.json"), out benchAvailable, out benchTotal, out benchPassed);
            int verified = Count(counts, "Verified complete");
            int awaiting = Count(counts, "Implemented, awaiting acceptance");
            int partial = Count(counts, "Partially implemented") + Count(counts, "Not started");
            int blocked = Count(counts, "Blocked by external acceptance");
            int originalCount = reqAvailable ? originalTotal : 0;
            string evidenceMode = remediationText.Length > 0 ? "remediation-ledger-derived" : reqAvailable ? "snapshot-derived" : "snapshot-unavailable";
            string overall = reqAvailable && expAvailable && benchAvailable ? "evidence-derived-external-pending" :
                reqAvailable ? "partial-snapshot-external-pending" : "snapshot-unavailable-external-pending";
            string originalEvidence;
            if(!reqAvailable) originalEvidence = "Requirements/remediation snapshot unavailable in this installation; no verified totals are claimed.";
            else if(remediationText.Length > 0) originalEvidence = "Derived from corrective remediation-ledger.json: " + verified + " verified, " + awaiting + " awaiting acceptance, " + partial + " partial/not started, " + blocked + " external-blocked (historical optimistic snapshot preserved but superseded).";
            else originalEvidence = "Derived from requirements.json: " + verified + " verified, " + awaiting + " awaiting acceptance, " + partial + " partial/not started, " + blocked + " external-blocked.";
            string expansionEvidence = expAvailable
                ? (remediationText.Length > 0 ? "Derived from corrective remediation-ledger.json: " : "Derived from overnight-requirements.json: ") + expVerified + "/" + expTotal + " marked verified-local; independent audit still governs feature acceptance."
                : "Expansion roadmap snapshot unavailable in this installation; no expansion completion total is claimed.";
            string benchEvidence = benchAvailable
                ? "Derived from docs/tutor-benchmark-results.json: " + benchPassed + "/" + benchTotal + " envelope checks passed."
                : "Benchmark results snapshot unavailable in this installation; no performance result is claimed.";
            var rows = new[] {
                new Row {id = "original-142", area = "Original requirements snapshot", localEvidence = originalEvidence, externalBoundary = "External acceptance/testing and public-release decisions remain outside local automation", status = reqAvailable ? "snapshot-derived-external-pending" : "snapshot-unavailable"},
                new Row {id = "X01-X18", area = "Expansion roadmap snapshot", localEvidence = expansionEvidence, externalBoundary = "Each milestone retains documented unverified platform/market/client boundaries", status = expAvailable ? "snapshot-derived-external-pending" : "snapshot-unavailable"},
                new Row {id = "fixtures", area = "Benchmark fixture corpus", localEvidence = "Deterministic generated C#/lesson/Unicode/optional-package/corrupt/large fixtures with manifest hashes", externalBoundary = "Synthetic fixtures do not replace real customer/legacy Unity projects", status = "local-corpus"},
                new Row {id = "benchmarks", area = "Bounded overhead benchmarks", localEvidence = benchEvidence, externalBoundary = "Single-host observations are not universal performance guarantees", status = benchAvailable ? "measured-local" : "snapshot-unavailable"},
                new Row {id = "acceptance", area = "Acceptance matrix", localEvidence = "Automated checks are evidence sources, not independent acceptance", externalBoundary = "Independent new-user, live AI clients, two-developer Scene Fusion, non-Windows/older Unity and public licensing review deferred", status = "automated-local-external-pending"},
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
                reqAvailable ? "Original counts are derived from the current ledger snapshot; audit classifications and external acceptance still apply." : "Source snapshot unavailable in installed package; counts are zero/unavailable and must not be read as verified completion.",
                "Harness checks confirm only local file presence; passing behavior evidence is recorded separately by actual test runs.",
                "External acceptance and public v2.0 readiness are explicitly not claimed."
            };
            var items = new List<string> {
                "acceptance.schema=" + Schema,
                "acceptance.version=" + LocalBridge.Version,
                "acceptance.overall=" + overall + ";readOnly=true;bounded=true;privateDevelopment=true;publicReady=false",
                "acceptance.evidenceMode=" + evidenceMode + ";requirementsSnapshot=" + Bool(reqAvailable) + ";expansionSnapshot=" + Bool(expAvailable) + ";benchmarkResults=" + Bool(benchAvailable),
                "acceptance.original=" + originalCount + ";verified=" + verified + ";awaiting=" + awaiting + ";partialOrNotStarted=" + partial + ";externalBlocked=" + blocked,
                "acceptance.expansion=" + expVerified + "/" + expTotal + ";benchmarkTargets=" + benchPassed + "/" + benchTotal + ";fixtureCategories=" + fixtureCategories.Length,
                "acceptance.harnesses=" + harnesses.Count(h => h.present) + "/" + harnesses.Length + ";rows=" + rows.Length + ";blockers=" + blockers.Length,
                "acceptance.mcpPlaymodeAcceptanceSchema=tutor-mcp-playmode-acceptance-1;offlineSuite=TutorTools/test-mcp-playmode.mjs;liveHarness=TutorTools/verify-mcp-playmode.mjs;explicitApprovalRequired=true;physicalHardwareAcceptance=false",
                "acceptance.lessonPackSchema=tutor-lesson-pack-1;previewSchema=tutor-lesson-pack-preview-1;applySchema=tutor-lesson-pack-apply-1;draftSchema=tutor-lesson-draft-1;progressMutation=false"
            };
            items.AddRange(rows.Select(r => "acceptance.row." + r.id + "=" + r.status + ";external=" + r.externalBoundary));
            items.AddRange(fixtureCategories.Select(f => "acceptance.fixture=" + f));
            items.AddRange(harnesses.Select(h => "acceptance.harness=" + h.file + ";present=" + (h.present ? "true" : "false")));
            items.AddRange(blockers.Select((b, i) => "acceptance.blocker." + i + "=" + b));
            return new Report {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                overall = overall, evidenceMode = evidenceMode,
                requirementsSnapshotAvailable = reqAvailable, expansionSnapshotAvailable = expAvailable, benchmarkResultsAvailable = benchAvailable,
                originalRequirementCount = originalCount, verifiedCompleteCount = verified,
                awaitingAcceptanceCount = awaiting, partialOrNotStartedCount = partial, externalBlockedCount = blocked,
                expansionTotalCount = expAvailable ? expTotal : 0, expansionVerifiedLocalCount = expAvailable ? expVerified : 0,
                benchmarkTargetCount = benchAvailable ? benchTotal : 0, benchmarkPassedCount = benchAvailable ? benchPassed : 0,
                fixtureCategoryCount = fixtureCategories.Length, rowCount = rows.Length, harnessCount = harnesses.Length, blockerCount = blockers.Length,
                fixtureCategories = fixtureCategories, blockers = blockers, limitations = limitations,
                items = items.Take(MaxItems).ToArray(), rows = rows, harnesses = harnesses
            };
        }

        private static Dictionary<string, int> ParseRemediationOriginal(string text, out bool available, out int total)
        {
            available = false; total = 0;
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                int start = text.IndexOf("\"originalRequirements\": [", StringComparison.Ordinal);
                int end = text.IndexOf("\"defects\":", start, StringComparison.Ordinal);
                if(start < 0 || end <= start) return counts;
                string part = text.Substring(start, end - start);
                foreach(Match m in Regex.Matches(part, "\"currentStatus\"\\s*:\\s*\"([^\"]+)\""))
                {
                    string key = m.Groups[1].Value;
                    counts[key] = Count(counts, key) + 1;
                    total++;
                }
                available = total > 0 && counts.Values.Sum() == total;
            }
            catch { available = false; total = 0; counts.Clear(); }
            return counts;
        }
        private static void ParseRemediationExpansion(string text, out bool available, out int total, out int verified)
        {
            available = false; total = 0; verified = 0;
            try
            {
                int start = text.IndexOf("\"expansions\": [", StringComparison.Ordinal);
                int end = text.IndexOf("\"sections\":", start, StringComparison.Ordinal);
                if(start < 0 || end <= start) return;
                string part = text.Substring(start, end - start);
                foreach(Match m in Regex.Matches(part, "\"currentStatus\"\\s*:\\s*\"([^\"]+)\""))
                {
                    total++;
                    if(string.Equals(m.Groups[1].Value, "verified-local", StringComparison.OrdinalIgnoreCase)) verified++;
                }
                available = total > 0;
            }
            catch { available = false; total = 0; verified = 0; }
        }
        private static int Count(Dictionary<string, int> counts, string status) => counts.TryGetValue(status, out int value) ? value : 0;
        private static string Bool(bool value) => value ? "true" : "false";
        private static string ReadBounded(string path, int max)
        {
            if(!File.Exists(path)) return "";
            using var reader = new StreamReader(path);
            var buffer = new char[max];
            int read = reader.ReadBlock(buffer, 0, max);
            return new string(buffer, 0, read);
        }
        private static Dictionary<string, int> ParseRequirementCounts(string path, out bool available, out int total)
        {
            available = false; total = 0;
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string text = ReadBounded(path, 524288);
                if(text.Length == 0) return counts;
                foreach(Match m in Regex.Matches(text, "\"status\"\\s*:\\s*\"([^\"]+)\""))
                {
                    string key = m.Groups[1].Value;
                    counts[key] = Count(counts, key) + 1;
                }
                var tm = Regex.Match(text, "\"total\"\\s*:\\s*(\\d+)");
                if(!tm.Success) return counts;
                total = int.Parse(tm.Groups[1].Value, CultureInfo.InvariantCulture);
                available = total > 0 && counts.Values.Sum() == total;
            }
            catch { available = false; total = 0; counts.Clear(); }
            return counts;
        }
        private static void ParseExpansion(string path, out bool available, out int total, out int verified)
        {
            available = false; total = 0; verified = 0;
            try
            {
                string text = ReadBounded(path, 524288);
                if(text.Length == 0) return;
                foreach(Match m in Regex.Matches(text, "\"id\"\\s*:\\s*\"(X\\d{2})\"[\\s\\S]{0,600}?\"status\"\\s*:\\s*\"([^\"]+)\""))
                {
                    total++;
                    if(string.Equals(m.Groups[2].Value, "verified-local", StringComparison.OrdinalIgnoreCase)) verified++;
                }
                available = total > 0;
            }
            catch { available = false; total = 0; verified = 0; }
        }
        private static void ParseBenchmark(string path, out bool available, out int total, out int passed)
        {
            available = false; total = 0; passed = 0;
            try
            {
                string text = ReadBounded(path, 524288);
                if(text.Length == 0 || !text.Contains("tutor-benchmark-1")) return;
                foreach(Match m in Regex.Matches(text, "\"passed\"\\s*:\\s*(true|false)"))
                {
                    total++;
                    if(m.Groups[1].Value == "true") passed++;
                }
                available = total > 0;
            }
            catch { available = false; total = 0; passed = 0; }
        }

        private static Harness[] BuildHarnesses(string projectRoot)
        {
            string tools = Path.Combine(projectRoot, "TutorTools");
            string tests = Path.Combine(projectRoot, "Assets", "Editor", "Tests");
            string ev = Path.Combine(projectRoot, "TutorTools", "Verification", "README.md");
            return new[] {
                H("TutorTools/requirements-audit.mjs", "Original requirement checklist audit", Path.Combine(tools, "requirements-audit.mjs")),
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
                H("TutorTools/mcp-playmode-core.mjs", "Dedicated MCP PlayMode classification/evidence verifier", Path.Combine(tools, "mcp-playmode-core.mjs")),
                H("TutorTools/verify-mcp-playmode.mjs", "Explicitly approved disposable dedicated-MCP PlayMode acceptance harness", Path.Combine(tools, "verify-mcp-playmode.mjs")),
                H("TutorTools/test-mcp-playmode.mjs", "Offline dedicated-MCP PlayMode harness suite", Path.Combine(tools, "test-mcp-playmode.mjs")),
                H("TutorTools/verify-physical-observation.mjs", "Manual opt-in physical observation procedure harness", Path.Combine(tools, "verify-physical-observation.mjs")),
                H("Assets/Editor/Tests (EditMode suite)", "Regression/NUnit suite source presence", tests),
                H("TutorTools/Verification/README.md", "Verification coverage record", ev)
            };
        }
        private static Harness H(string file, string purpose, string path) =>
            new Harness {file = file, purpose = purpose, present = File.Exists(path) || Directory.Exists(path)};
    }
}
