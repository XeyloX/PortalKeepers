#!/usr/bin/env node
// Offline v1.40 adaptive teaching policy regression. Compiles the Unity-free
// policy engine with the local dotnet SDK in a disposable temp project (no
// Unity launch, no repo build artifacts) and verifies source integration wiring.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '..');
const studyDir = path.join(repoRoot, 'Assets', 'Editor', 'TutorStudy');
const policyFile = path.join(studyDir, 'TutorAdaptivePolicy.cs');
if (!fs.existsSync(policyFile)) {
  console.error('ADAPTIVE_TEACHING_OFFLINE_FAIL missing ' + policyFile);
  process.exit(1);
}
const probe = spawnSync('dotnet', ['--version'], {encoding: 'utf8', timeout: 30000, windowsHide: true});
if (probe.status !== 0) {
  console.error('ADAPTIVE_TEACHING_OFFLINE_FAIL dotnet SDK is required for this offline C# regression.');
  process.exit(1);
}
const fixture = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-adaptive-offline-'));
const xml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const csproj = `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="${xml(policyFile)}" />
  </ItemGroup>
</Project>
`;
const program = String.raw`using System;
using System.Linq;
using TutorStudy;

internal static class Program
{
    private static int assertions;
    private static void A(bool ok, string message)
    {
        assertions++;
        if (!ok) throw new Exception("ASSERT: " + message);
    }
    private static bool Throws<T>(Action act) where T : Exception
    {
        try { act(); return false; }
        catch (T) { return true; }
    }

    private static void Main()
    {
        // Preferences are explicit, case-insensitive and bounded to fixed/less/more.
        A(TutorAdaptivePolicy.NormalizePreference(null) == "fixed", "null preference defaults to fixed");
        A(TutorAdaptivePolicy.NormalizePreference(" MORE ") == "more", "trim/lower preference");
        A(Throws<ArgumentException>(() => TutorAdaptivePolicy.NormalizePreference("always-hint")), "unknown preference rejected");
        A(TutorAdaptivePolicy.AssistancePreferences.SequenceEqual(new[] {"fixed", "less", "more"}), "preference list public");

        // Repeated failures are grouped deterministically, durable evidence is separate from reported notes.
        var mistakes = TutorAdaptivePolicy.BuildMistakePlan(new[] {
            new TutorAdaptivePolicy.MistakeInput {source = "durable", kind = "practice", summary = "step 1 trigger", stepIndex = 1, count = 2, independentCount = 1, assistedCount = 1},
            new TutorAdaptivePolicy.MistakeInput {source = "reported", kind = "reported", summary = "ignored trigger", count = 1},
            new TutorAdaptivePolicy.MistakeInput {source = "durable", kind = "diagnostic", summary = "step 0 object", stepIndex = 0, count = 1},
            new TutorAdaptivePolicy.MistakeInput {source = "reported", kind = "reported", summary = "  ", count = 5},
            new TutorAdaptivePolicy.MistakeInput {source = "reported", kind = "reported", summary = "forgot jump", count = 2},
            new TutorAdaptivePolicy.MistakeInput {source = "durable", kind = "practice", summary = "step 1 trigger", stepIndex = 1, count = 2, independentCount = 1, assistedCount = 1}
        });
        A(mistakes.evidence.Length == 2, "duplicate durable groups collapse and blank reported note dropped");
        A(mistakes.evidence[0].summary == "step 1 trigger" && mistakes.evidence[0].count == 4 && mistakes.evidence[0].repeated, "grouped count and repeated marker");
        A(mistakes.evidence[0].independentCount == 2 && mistakes.evidence[0].assistedCount == 2, "independence split preserved");
        A(mistakes.repeatedCount == 2, "repeated evidence count includes durable and reported patterns");
        A(mistakes.repeated.Contains("step 1 trigger") && mistakes.repeated.Contains("forgot jump"), "repeated list contains both evidence sources");
        A(mistakes.evidence[1].summary == "step 0 object" && !mistakes.evidence[1].repeated, "single durable group retained as evidence but not repeated");
        A(mistakes.lines.Any(l => l.Contains("mistake.durable") && l.Contains("independent=2") && l.Contains("assistedOrUnmarked=2")), "bounded lines separate independence");
        A(!NewtonsoftFreeSerialize(mistakes).Contains("ignored trigger"), "blank/duplicate evidence not leaked");

        // Assistance recommendation is learner-controlled and at most +-1; no automatic change.
        var fixedPlan = TutorAdaptivePolicy.BuildAssistancePlan(2, "fixed", true, true, true, true, false);
        A(fixedPlan.recommendedLevel == 2 && fixedPlan.preference == "fixed" && !fixedPlan.automaticChange && fixedPlan.learnerControlled, "fixed keeps requested level");
        var moreStruggle = TutorAdaptivePolicy.BuildAssistancePlan(2, "more", false, true, true, true, false);
        A(moreStruggle.recommendedLevel == 3 && moreStruggle.requestedLevel == 2 && moreStruggle.bounded, "more raises one level only with struggle evidence");
        A(moreStruggle.reason.Contains("evidence") && moreStruggle.learnerAction.Contains("keep") && moreStruggle.learnerAction.ToLowerInvariant().Contains("hint"), "more explains learner control and hidden hints");
        var moreNoEvidence = TutorAdaptivePolicy.BuildAssistancePlan(2, "more", false, false, false, false, true);
        A(moreNoEvidence.recommendedLevel == 2, "more does not raise without struggle evidence");
        var moreCeiling = TutorAdaptivePolicy.BuildAssistancePlan(5, "more", true, true, true, true, false);
        A(moreCeiling.recommendedLevel == 5, "more never exceeds level 5");
        var lessNoEvidence = TutorAdaptivePolicy.BuildAssistancePlan(3, "less", false, false, false, false, false);
        A(lessNoEvidence.recommendedLevel == 3, "less does not lower without verified implementation");
        var lessVerified = TutorAdaptivePolicy.BuildAssistancePlan(3, "less", false, false, false, false, true);
        A(lessVerified.recommendedLevel == 2 && lessVerified.recommendedLevel < 3, "less lowers one level after verified independent-ready work");
        var lessStruggle = TutorAdaptivePolicy.BuildAssistancePlan(3, "less", true, true, true, false, true);
        A(lessStruggle.recommendedLevel == 3 && lessStruggle.reason.Contains("blocked") == false && lessStruggle.reason.Length > 10, "struggle keeps current level");
        var lessFloor = TutorAdaptivePolicy.BuildAssistancePlan(0, "less", false, false, false, false, true);
        A(lessFloor.recommendedLevel == 0, "less never below 0");
        A(Throws<ArgumentException>(() => TutorAdaptivePolicy.BuildAssistancePlan(6, "fixed", false, false, false, false, false)), "level bounds enforced");

        // Prerequisite recommendation is concrete, advisory and only claims a gap from evidence/blocking.
        var prereqBlocked = TutorAdaptivePolicy.BuildPrerequisitePlan("first-object", "Build a checkpoint", true, false, mistakes, true);
        A(prereqBlocked.blocked && prereqBlocked.hasPrerequisite && prereqBlocked.prerequisiteId == "first-object" && prereqBlocked.prerequisiteTitle == "Build a checkpoint", "blocked prerequisite identity");
        A(prereqBlocked.recommendation.Contains("first-object") && prereqBlocked.action.Contains("Build a checkpoint"), "blocked prerequisite concrete recommendation");
        A(prereqBlocked.lines.Any(l => l.Contains("prerequisite.blocked=true")), "prerequisite line");
        var prereqRepeated = TutorAdaptivePolicy.BuildPrerequisitePlan("first-object", "Build a checkpoint", false, true, mistakes, true);
        A(!prereqRepeated.blocked && prereqRepeated.hasPrerequisite && prereqRepeated.action.Contains("first-object") && prereqRepeated.action.Contains("smaller"), "repeated failures recommend revisiting prerequisite");
        var prereqNone = TutorAdaptivePolicy.BuildPrerequisitePlan("", "", false, false, new TutorAdaptivePolicy.MistakePlan {evidence = new TutorAdaptivePolicy.MistakeEvidence[0], repeated = new string[0], lines = new string[0]}, false);
        A(!prereqNone.blocked && !prereqNone.hasPrerequisite && prereqNone.action.Contains("No prerequisite gap"), "no gap is not invented");
        var prereqAdvisory = TutorAdaptivePolicy.BuildPrerequisitePlan("first-object", "Build a checkpoint", false, false, mistakes, false);
        A(prereqAdvisory.lines.Any(l => l.Contains("progressMutation=false")) && prereqAdvisory.limitations.Any(l => l.Contains("advisor")), "prerequisite remains advisory and read-only");

        // Independent vs assisted evidence is separated; checks never prove mastery.
        var evidence = TutorAdaptivePolicy.BuildEvidencePlan(new TutorAdaptivePolicy.EvidenceInput {
            attemptHistoryAvailable = true, masteryAvailable = true,
            independentAttempts = 2, assistedOrUnmarkedAttempts = 1,
            independentPassed = 1, independentFailedOrBlocked = 1, assistedPassed = 1,
            masteryTotal = 3, masteryIndependentCount = 1, masteryAiAssistedCount = 1, masteryAssistedPractice = 1,
            masteryIndependentLearningEvidence = 1, masteryIndependentUnderstanding = 1, masteryIndependentApplication = 0,
            masteryImplementationChecks = 3, masteryDiagnostics = 1, masteryCompletionOrTime = 2,
            masteryIndependentBelowThreshold = 1
        });
        A(evidence.attemptHistoryAvailable && evidence.masteryAvailable, "evidence source availability");
        A(evidence.independentAttempts == 2 && evidence.assistedOrUnmarkedAttempts == 1 && evidence.independentPassed == 1 && evidence.independentFailedOrBlocked == 1, "attempt counts split");
        A(evidence.masteryIndependentLearning == 1 && evidence.masteryAssistedPractice == 1 && evidence.masteryIndependentUnderstanding == 1 && evidence.masteryIndependentApplication == 0 && evidence.masteryIndependentBelowThreshold == 1, "mastery evidence split");
        A(evidence.recommendation.Contains("unaided") && evidence.boundary.Contains("checks") && evidence.boundary.Contains("mastery"), "evidence recommendation and boundary");
        A(evidence.independentSummary.ToLowerInvariant().Contains("independent") && evidence.assistedSummary.ToLowerInvariant().Contains("assisted"), "separate summaries");
        A(!NewtonsoftFreeSerialize(evidence).Contains("student"), "evidence summary has no student identifier");
        var assistedOnly = TutorAdaptivePolicy.BuildEvidencePlan(new TutorAdaptivePolicy.EvidenceInput {masteryAvailable = true, masteryTotal = 2, masteryAiAssistedCount = 2, masteryAssistedPractice = 2, masteryImplementationChecks = 2});
        A(assistedOnly.independentAttempts == 0 && assistedOnly.recommendation.Contains("independent") || assistedOnly.recommendation.Contains("unaided"), "assisted-only asks for independent evidence");
        A(assistedOnly.recommendation != evidence.recommendation, "assisted-only differs from mixed evidence");
        var noEvidence = TutorAdaptivePolicy.BuildEvidencePlan(new TutorAdaptivePolicy.EvidenceInput());
        A(!noEvidence.attemptHistoryAvailable && !noEvidence.masteryAvailable && noEvidence.recommendation.Contains("implementation"), "unavailable evidence explains current-only status");
        A(noEvidence.limitations.Any(l => l.Contains("never")), "evidence limitations honest");
        var clampEvidence = TutorAdaptivePolicy.BuildEvidencePlan(new TutorAdaptivePolicy.EvidenceInput {independentAttempts = -5, assistedOrUnmarkedAttempts = -1});
        A(clampEvidence.independentAttempts >= 0 && clampEvidence.assistedOrUnmarkedAttempts >= 0, "negative counts clamp to zero");

        // Alternative valid solutions use the lesson's actual accepted alternatives, bounded/deduped.
        var componentSolutions = TutorAdaptivePolicy.BuildValidSolutions(new TutorAdaptivePolicy.StepInput {kind = "component", target = "Checkpoint", component = "BoxCollider", alternatives = new[] {"SphereCollider", "BoxCollider", " CubeCollider ", ""}});
        A(componentSolutions.Length == 3, "component solutions bounded to 3");
        A(componentSolutions[0].kind == "component" && componentSolutions[0].detail.Contains("BoxCollider") && componentSolutions[0].detail.Contains("Checkpoint"), "primary component concrete solution");
        A(componentSolutions[1].detail.Contains("SphereCollider") && componentSolutions[2].detail.Contains("CubeCollider"), "accepted alternatives concrete solutions");
        A(!componentSolutions.Any(s => s.detail.Contains("BoxCollider") && s.label == "BoxCollider" && s.detail.IndexOf("BoxCollider") != componentSolutions[0].detail.IndexOf("BoxCollider")), "dedupe stable");
        var triggerSolutions = TutorAdaptivePolicy.BuildValidSolutions(new TutorAdaptivePolicy.StepInput {kind = "trigger", target = "Checkpoint", component = "BoxCollider", alternatives = new[] {"SphereCollider"}, value = "true", expected = true});
        A(triggerSolutions.Length == 2 && triggerSolutions.All(s => s.detail.Contains("Is Trigger") && s.detail.Contains("Checkpoint")), "trigger solutions include concrete control");
        var propertySolutions = TutorAdaptivePolicy.BuildValidSolutions(new TutorAdaptivePolicy.StepInput {kind = "property", target = "Player", component = "Rigidbody", property = "m_Mass", value = "5"});
        A(propertySolutions.Length == 1 && propertySolutions[0].detail.Contains("m_Mass") && propertySolutions[0].detail.Contains("5"), "property solution concrete");
        var inputSolutions = TutorAdaptivePolicy.BuildValidSolutions(new TutorAdaptivePolicy.StepInput {kind = "inputComposite", target = "Move", property = "Move", value = "Vector2", alternatives = new[] {"Up=<Keyboard>/w", "Down=<Keyboard>/s", "Left=<Keyboard>/a"}});
        A(inputSolutions.Length == 1 && inputSolutions[0].kind == "input-composite" && inputSolutions[0].detail.Contains("Move") && inputSolutions[0].detail.Contains("Up=<Keyboard>/w"), "input composite solution concrete and unredacted safe text");
        var unknownSolutions = TutorAdaptivePolicy.BuildValidSolutions(new TutorAdaptivePolicy.StepInput {kind = "mystery", target = "X"});
        A(unknownSolutions.Length == 0, "unknown kind invents no solution");

        // Failure explanation distinguishes observed detail from inferred hypothesis.
        var failure = TutorAdaptivePolicy.BuildFailureExplanation(new TutorAdaptivePolicy.StepInput {kind = "component", target = "Checkpoint", component = "BoxCollider", alternatives = new[] {"SphereCollider"}}, "No matching scene object named Checkpoint", false, new[] {"runtime: collider missing"});
        A(failure.available && failure.observed.Contains("No matching scene object") && failure.expected.Contains("Checkpoint") && failure.expected.Contains("BoxCollider"), "observed and expected separated");
        A(failure.hypothesis.ToLowerInvariant().Contains("absent") || failure.hypothesis.ToLowerInvariant().Contains("renamed"), "missing object hypothesis");
        A(failure.basis.ToLowerInvariant().Contains("observed") && failure.basis.ToLowerInvariant().Contains("hypothesis") && failure.possibilities.Length <= 4, "explanation basis and bounds");
        A(failure.runtimeObservation.Contains("runtime: collider missing") && failure.nextCheck.Contains("re-run"), "runtime observation and next check");
        A(!NewtonsoftFreeSerialize(failure).ToLowerInvariant().Contains("hint") || !NewtonsoftFreeSerialize(failure).Contains("secret"), "failure explanation no hidden hint text");
        var duplicate = TutorAdaptivePolicy.BuildFailureExplanation(new TutorAdaptivePolicy.StepInput {kind = "property", target = "Player", component = "Rigidbody", property = "m_Mass", value = "5"}, "More than one scene object matched Player", false, null);
        A(duplicate.hypothesis.ToLowerInvariant().Contains("duplicate") && duplicate.expected.Contains("m_Mass") && duplicate.expected.Contains("5"), "duplicate hypothesis and property expectation");
        var passed = TutorAdaptivePolicy.BuildFailureExplanation(new TutorAdaptivePolicy.StepInput {kind = "component", target = "Checkpoint", component = "BoxCollider"}, "verified", true, null);
        A(!passed.available && passed.summary.Contains("No failure"), "passed check has no failure explanation");
        var noStep = TutorAdaptivePolicy.BuildFailureExplanation(null, "detail", false, null);
        A(!noStep.available, "null step degrades safely");

        // Learning contract is explicit, read-only and learner-controlled.
        var contract = TutorAdaptivePolicy.BuildLearningContract();
        A(contract.schema == "tutor-learning-contract-1" && contract.readOnly && contract.learnerControlled && !contract.automaticProgressMutation && !contract.automaticAdvance, "contract read-only flags");
        A(contract.hiddenHintsProtected && !contract.rawHintDisclosed && contract.independentEvidenceSeparated && contract.checksNeverProveMastery && contract.learnerCanDeclineRecommendation, "contract pedagogy flags");
        A(contract.maxAssistanceLevel == 5 && contract.maxAssistanceChange == 1 && contract.maxHistory == 8 && contract.maxHistoryLength == 120 && contract.maxAlternatives == 3, "contract bounds");
        A(contract.principles.Length >= 3 && contract.learnerControls.Length >= 3 && contract.limitations.Length >= 2 && contract.lines.Any(l => l.Contains("checksNeverProveMastery=true")), "contract structured content");
        A(contract.lines.Any(l => l.Contains("progressMutation=false")) && contract.summary.Length > 20, "contract line schema");

        Console.WriteLine("ADAPTIVE_TEACHING_OFFLINE_PASS assertions=" + assertions);
    }

    // Dependency-free deterministic serialization for privacy/redaction assertions.
    private static string NewtonsoftFreeSerialize(object value)
    {
        if (value == null) return "";
        var sb = new System.Text.StringBuilder();
        Walk(value, sb);
        return sb.ToString();
    }
    private static void Walk(object value, System.Text.StringBuilder sb)
    {
        if (value == null) return;
        var t = value.GetType();
        if (t.IsPrimitive || value is string || value is decimal) { sb.Append(value).Append('|'); return; }
        if (value is System.Collections.IEnumerable e) { foreach (var item in e) Walk(item, sb); return; }
        foreach (var f in t.GetFields()) { sb.Append(f.Name).Append('='); Walk(f.GetValue(value), sb); }
    }
}
`;
try {
  fs.writeFileSync(path.join(fixture, 'Harness.csproj'), csproj);
  fs.writeFileSync(path.join(fixture, 'Program.cs'), program);
  const run = spawnSync('dotnet', ['run', '--project', path.join(fixture, 'Harness.csproj'), '-c', 'Release'], {encoding: 'utf8', timeout: 300000, maxBuffer: 8 * 1024 * 1024, windowsHide: true});
  const output = (run.stdout || '') + '\n' + (run.stderr || '');
  const line = output.split(/\r?\n/).find(l => l.includes('ADAPTIVE_TEACHING_OFFLINE_PASS'));
  if (run.status !== 0 || !line) {
    console.error('ADAPTIVE_TEACHING_OFFLINE_FAIL ' + (line || output.trim().split(/\r?\n/).slice(-16).join(' | ')));
    process.exitCode = 1;
  } else {
    const read = rel => fs.readFileSync(path.join(repoRoot, rel), 'utf8');
    const checks = [
      ['Assets/Editor/TutorStudy/TutorAdaptiveTeaching.cs', ['TutorAdaptivePolicy.NormalizePreference', 'TutorAdaptivePolicy.BuildMistakePlan', 'TutorAdaptivePolicy.BuildAssistancePlan', 'TutorAdaptivePolicy.BuildPrerequisitePlan', 'TutorAdaptivePolicy.BuildEvidencePlan', 'TutorAdaptivePolicy.BuildValidSolutions', 'TutorAdaptivePolicy.BuildFailureExplanation', 'TutorAdaptivePolicy.BuildLearningContract', 'string assistancePreference = null', 'TutorMasteryAssessment.GetLessonEvidence', 'rawHintDisclosed = false', 'assistanceAdaptation', 'learningContract', 'repeatedMistakes', 'validSolutions']],
      ['Assets/Editor/TutorStudy/TutorAdaptivePolicy.cs', ['rawHintDisclosed = false', 'automaticProgressMutation = false', 'automaticAdvance = false', 'checksNeverProveMastery = true', 'does not read or disclose hidden hints']],
      ['Assets/Editor/TutorStudy/TutorAttemptLedger.cs', ['public class FailureGroup', 'failureGroups', 'assistedOrUnmarked', 'attemptContinuity.independence=', 'attemptContinuity.failureGroup=']],
      ['Assets/Editor/TutorStudy/TutorMasteryAssessment.cs', ['public class LessonEvidenceSummary', 'tutor-lesson-evidence-1', 'GetLessonEvidence', 'independentBelowThresholdEvidence', 'never prove mastery']],
      ['Assets/Editor/TutorStudy/LocalBridge.cs', ['assistancePreference', 'q.assistancePreference', 'teaching.plan']],
      ['TutorTools/tutor-mcp.mjs', ["enum: ['fixed', 'less', 'more']", "assistancePreference must be fixed, less or more", 'assistancePreference: preference', 'assistanceAdaptation', 'learningContract', 'validSolutions']],
      ['docs/tutor-adaptive-teaching.md', ['assistancePreference', 'mistakePlan', 'prerequisitePlan', 'assistanceAdaptation', 'evidence', 'validSolutions', 'learningContract', 'offline', 'v1.40.0']],
      ['docs/tutor-attempt-history.md', ['v1.40.0', 'failureGroups', 'assistedOrUnmarked']],
      ['docs/tutor-mastery-assessment.md', ['v1.40.0', 'GetLessonEvidence', 'tutor-lesson-evidence-1']],
      ['Assets/Editor/Tests/TutorV140TeachingRegression.cs', ['AdaptivePolicyProducesBoundedEvidenceBackedTeachingPlansReadOnly', 'PrerequisiteAndLessPreferenceStayAdvisoryAndValidated', 'LessonContinuitySeparatesIndependenceAndGroupsFailuresWithPrivacy', 'MasteryLessonEvidenceSummaryIsFilteredBoundedAndReadOnly']]
    ];
    for (const [rel, needles] of checks) {
      const text = read(rel);
      for (const needle of needles) {
        if (!text.includes(needle)) {
          console.error('ADAPTIVE_TEACHING_OFFLINE_FAIL source check ' + rel + ' missing ' + JSON.stringify(needle));
          process.exitCode = 1;
        }
      }
    }
    if (!process.exitCode) {
      console.log(line.trim());
      console.log('ADAPTIVE_TEACHING_SOURCE_CHECKS_PASS files=' + checks.length);
      console.log('ADAPTIVE_TEACHING_OFFLINE_OK dotnet=' + probe.stdout.trim().split(/\r?\n/)[0]);
    }
  }
} finally {
  try { fs.rmSync(fixture, {recursive: true, force: true}); } catch {}
}
