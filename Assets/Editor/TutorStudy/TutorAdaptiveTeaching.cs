using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace TutorStudy
{
    // Read-only adaptive teaching planner for Stage C/X04. It never advances
    // learner progress, auto-confirms reviews or discloses unrevealed hints.
    public static class TutorAdaptiveTeaching
    {
        public const string Schema = "tutor-teaching-plan-1";
        public const int MinAssistance = 0, MaxAssistance = 5, MaxHistory = 8, MaxHistoryLength = 120;
        public static readonly string[] Modes = {"teaching", "practice", "diagnostic", "review", "implement"};
        public static readonly string[] AssistanceLabels = {
            "level 0 - no hint; Socratic objective only",
            "level 1 - concept cue only",
            "level 2 - targeted nudge toward the relevant control or concept",
            "level 3 - guided check; ask learner to report observed value",
            "level 4 - partial worked sub-step without completing the task",
            "level 5 - full verbal walkthrough; learner still performs and verifies"
        };

        [Serializable] public class HintPlan
        {
            public bool available, revealed, rawHintDisclosed, redacted = true;
            public int maxLevel;
            public string learnerAction;
            public string[] progressiveSteps;
        }
        [Serializable] public class Plan
        {
            public string schema = Schema, version, generatedUtc, lesson, title, mode, assistanceLabel;
            public int assistanceLevel, stepIndex, total;
            public bool readOnly = true, automaticProgressMutation, automaticAdvance, learnerControlledAdvancement = true;
            public bool independent, aiAssisted, partialObjective, complete, prerequisiteBlocked;
            public string objective, stepKind, target, status, implementation, knowledge, prerequisite;
            public string oneNextStep, classification, assessmentBoundary, adaptiveDifficulty, practiceExercise;
            public string explanationBoundary;
            public HintPlan hint;
            public bool attemptHistoryAvailable;
            public string attemptRevision, resumeGuidance;
            public TutorAttemptLedger.LessonContinuity attemptContinuity;
            public string[] durableAttempts, durableMistakes;
            public string[] alternatives, progressiveSupport, recurringMistakes, priorAttempts, observedFailures, items, limitations;
            // v1.40 additive adaptive fields. Existing fields keep v1.15/v1.35 semantics.
            public string assistancePreference, assistanceRecommendation, assistanceBoundary;
            public int recommendedAssistanceLevel;
            public string[] repeatedMistakes, validSolutions, failurePossibilities;
            public string repeatedMistakeSummary, prerequisiteTitle, prerequisiteRecommendation, prerequisiteAction;
            public string failureExplanation, failureHypothesis, failureNextCheck;
            public TutorAdaptivePolicy.MistakePlan mistakePlan;
            public TutorAdaptivePolicy.AssistancePlan assistanceAdaptation;
            public TutorAdaptivePolicy.PrerequisitePlan prerequisitePlan;
            public TutorAdaptivePolicy.EvidencePlan evidence;
            public TutorAdaptivePolicy.FailureExplanation failure;
            public TutorAdaptivePolicy.LearningContract learningContract;
            public TutorMasteryAssessment.LessonEvidenceSummary masteryEvidence;
            // v1.41 additive lesson evidence state: setup checks, static script
            // inspection, persisted runtime checks and review attestation stay
            // distinct and are never collapsed into mastery or gameplay proof.
            public TutorLessonEvidence.LessonEvidence lessonEvidence;
        }

        public static Plan Create(string lessonId = null, int index = -1, string mode = "teaching",
            int assistanceLevel = 2, bool independent = false, string[] reportedHistory = null, string learner = null,
            string assistancePreference = null)
        {
            string requestedMode = (mode ?? "teaching").Trim().ToLowerInvariant();
            if(!Modes.Contains(requestedMode)) throw new ArgumentException("Teaching mode must be teaching, practice, diagnostic, review or implement.");
            if(assistanceLevel < MinAssistance || assistanceLevel > MaxAssistance)
                throw new ArgumentException("assistanceLevel must be between 0 and 5.");
            string preference = TutorAdaptivePolicy.NormalizePreference(assistancePreference);
            if(string.IsNullOrWhiteSpace(lessonId))
            {
                var current = Lessons.Current();
                lessonId = current.items.FirstOrDefault(x => x.StartsWith("id=", StringComparison.Ordinal))?.Substring(3);
                if(string.IsNullOrEmpty(lessonId) || lessonId == "none")
                    return NoLessonPlan(requestedMode, assistanceLevel, independent, reportedHistory, learner, preference);
            }
            var pack = Lessons.FindPack(lessonId);
            int total = pack.steps.Length;
            int stepIndex = index < 0 ? Mathf.Clamp(Lessons.ProgressFor(pack).index, 0, total - 1) : Mathf.Clamp(index, 0, total - 1);
            var progress = Lessons.ProgressFor(pack);
            var assessment = TutorTeaching.Assess(pack.id, stepIndex);
            var step = pack.steps[stepIndex];
            bool blocked = assessment.blocked;
            bool complete = assessment.complete;
            bool partial = assessment.partial;

            string classification;
            if(blocked) classification = "prerequisite-gap";
            else if(requestedMode == "diagnostic") classification = "diagnostic-observation-only";
            else if(complete) classification = "complete-awaiting-independent-review";
            else if(assessment.stepsComplete && assessment.evidencePending)
                classification = assessment.implementationRequired && !assessment.implementationVerified ? "implementation-evidence-required" :
                    assessment.runtimeRequired && !assessment.runtimeVerified ? "runtime-evidence-required" : "evidence-pending";
            else if(step.kind == "reviewCheckpoint") classification = "knowledge-evidence-required";
            else if(assessment.implementation == "needs-work") classification = "implementation-practice-needed";
            else if(assessment.implementation == "verified" && assessment.knowledge == "not-assessed") classification = "implementation-verified-knowledge-pending";
            else classification = "ready-to-apply";

            string next;
            if(blocked) next = "Complete prerequisite '" + pack.requires + "' first, then return to this objective.";
            else if(complete) next = "Ask the learner to explain one design decision and apply it to a small variation without help.";
            else if(assessment.stepsComplete && assessment.evidencePending)
                next = assessment.implementationRequired && !assessment.implementationVerified
                    ? "Teach the missing implementation step so the script contains real behavior, then re-check before treating setup steps as proof of gameplay. Review confirmation is not implementation or runtime proof."
                    : "Run or guide an actual Play Mode runtime check on the lesson targets; setup checks and a learner review confirmation are not gameplay proof.";
            else if(step.kind == "reviewCheckpoint") next = "Ask the learner to explain the implementation in their own words; keep review learner-confirmed. A review confirmation is not gameplay proof.";
            else if(requestedMode == "diagnostic") next = "Ask the learner to observe the current scene or component and describe what happens; do not change progress.";
            else if(requestedMode == "review") next = "Ask the learner to justify why the current implementation meets or misses this objective before editing.";
            else if(requestedMode == "implement" && assessment.implementation == "verified")
                next = "Compare the current implementation with one alternative valid approach and explain the trade-off.";
            else if(requestedMode == "implement")
                next = "Make one small implementation change toward this objective, re-check it, then explain why it worked.";
            else if(requestedMode == "practice" && assessment.implementation == "verified")
                next = "Repeat a small variation of this objective without assistance, then explain the result.";
            else if(assessment.implementation == "verified")
                next = "Ask the learner to state the rule they used; Tutor Study handles verified automatic progression unless the learner turned it off in Settings.";
            else
                next = "Ask the learner to predict the expected result, inspect the relevant control, make one small change and check again.";

            var hint = new HintPlan {
                available = !string.IsNullOrWhiteSpace(step.hint),
                revealed = progress.hint,
                rawHintDisclosed = false,
                maxLevel = MaxAssistance,
                learnerAction = assessment.implementation == "verified" && !complete
                    ? "Verified observable steps advance in Tutor Study after a short DONE pulse when automatic progression is on; review checkpoints still need learner confirmation."
                    : "A hidden hint can only be revealed by the learner through the Tutor Study Hint control.",
                progressiveSteps = AssistanceLabels.Take(assistanceLevel + 1).ToArray()
            };

            var alternatives = new List<string>();
            string kind = step.kind;
            if(step.kind == "reviewCheckpoint")
            {
                alternatives.Add("Ask the learner to explain the code or scene setup in their own words.");
                alternatives.Add("Ask the learner to predict what changes if one setting or line is modified.");
                alternatives.Add("Ask the learner to compare the current approach with one simpler valid alternative.");
            }
            else if(kind == "position" || kind == "rotation" || kind == "scale" || kind == "movement" || kind == "cameraMovement")
            {
                alternatives.Add("Compare the Inspector transform values with the expected world-space behavior.");
                alternatives.Add("Ask the learner to predict which transform or camera axis changes before editing.");
                alternatives.Add("Try a tiny reversible change, re-check the measurement, and restore if it regresses.");
            }
            else if(kind == "component" || kind == "trigger" || kind == "enabled" || kind == "componentEnabled" || kind == "componentAbsent")
            {
                alternatives.Add("Locate the component by its responsibility, not just its name.");
                alternatives.Add("Check component presence and enabled state before changing values.");
                alternatives.Add("Ask the learner what gameplay behavior would change if that component were removed.");
            }
            else if(kind == "property" || kind == "layer" || kind == "tag" || kind == "script" || kind == "mesh")
            {
                alternatives.Add("Identify the owning object and serialized property, then compare expected and actual.");
                alternatives.Add("Ask the learner to explain why this property belongs to this component.");
                alternatives.Add("Check one property at a time to isolate the mismatch.");
            }
            else if(kind == "inputAction" || kind == "inputBinding" || kind == "inputComposite")
            {
                alternatives.Add("Verify the Input Action asset binding and expected control type before testing behavior.");
            }
            else
            {
                alternatives.Add("Ask the learner to describe the current scene state before changing anything.");
                alternatives.Add("Use one small reversible experiment and re-run the lesson check.");
                alternatives.Add("Ask the learner to explain the observed result versus the goal.");
            }
            if(alternatives.Count < 3) alternatives.Add("Open the relevant Unity window and inspect before editing.");
            if(alternatives.Count < 3) alternatives.Add("Use a second explanation path if the first does not fit the project.");

            var observedFailures = new List<string>();
            try
            {
                foreach(var check in VirtualInput.Evidence.Where(c => c != null && !c.passed).Take(8))
                    observedFailures.Add(Sanitize(check.label + ": " + check.detail));
            }
            catch { }

            var history = new List<string>();
            foreach(var raw in reportedHistory ?? Array.Empty<string>())
            {
                if(history.Count >= MaxHistory) break;
                string value = Sanitize(raw);
                if(!string.IsNullOrEmpty(value)) history.Add(value);
            }
            var recurring = history.GroupBy(x => x.ToLowerInvariant()).Where(g => g.Count() > 1).Select(g => g.Key).Take(4).ToList();

            string activeLearner = string.IsNullOrWhiteSpace(learner) ? Lessons.ActiveDeveloper : learner.Trim();
            TutorAttemptLedger.LessonContinuity continuity = null;
            try { continuity = TutorAttemptLedger.GetLessonContinuity(activeLearner, pack.id); }
            catch { }
            TutorMasteryAssessment.LessonEvidenceSummary masteryEvidence = null;
            try { masteryEvidence = TutorMasteryAssessment.GetLessonEvidence(activeLearner, pack.id); }
            catch { }
            var durableAttempts = continuity != null ? continuity.recent : Array.Empty<string>();
            var durableMistakes = continuity != null
                ? continuity.mistakes.Select(m => m.kind + ":" + m.count).ToArray()
                : Array.Empty<string>();
            string resumeGuidance = continuity != null ? continuity.guidance
                : "Durable attempt history is unavailable; use current observed lesson state and ask before changes.";
            bool durableFailure = continuity != null && (continuity.failed + continuity.blocked) > 0;

            var mistakeInputs = new List<TutorAdaptivePolicy.MistakeInput>();
            if(continuity != null && continuity.failureGroups != null)
            {
                foreach(var group in continuity.failureGroups)
                    mistakeInputs.Add(new TutorAdaptivePolicy.MistakeInput {
                        source = "durable", kind = group.kind, summary = "step " + group.stepIndex + " " + group.kind,
                        stepIndex = group.stepIndex, count = group.count,
                        independentCount = group.independentCount, assistedCount = group.assistedOrUnmarkedCount
                    });
            }
            foreach(var group in history.GroupBy(x => x.ToLowerInvariant()).Where(g => g.Count() > 1))
                mistakeInputs.Add(new TutorAdaptivePolicy.MistakeInput {
                    source = "reported", kind = "reported", summary = group.Key, count = group.Count()
                });
            var mistakePlan = TutorAdaptivePolicy.BuildMistakePlan(mistakeInputs.ToArray());

            var stepInput = new TutorAdaptivePolicy.StepInput {
                kind = step.kind ?? "", target = step.target ?? "", component = step.component ?? "",
                property = step.property ?? "", value = step.value ?? "", expected = step.expected,
                alternatives = step.alternatives != null ? (string[])step.alternatives.Clone() : Array.Empty<string>()
            };
            bool observedFailure = observedFailures.Count > 0;
            var assistancePlan = TutorAdaptivePolicy.BuildAssistancePlan(assistanceLevel, preference, blocked,
                mistakePlan.repeatedCount > 0, durableFailure, observedFailure, assessment.implementation == "verified");
            string prerequisiteTitle = "";
            if(!string.IsNullOrWhiteSpace(pack.requires))
            {
                try { var prerequisitePack = Lessons.FindPack(pack.requires); if(prerequisitePack != null) prerequisiteTitle = prerequisitePack.title ?? ""; }
                catch { }
            }
            var prerequisitePlan = TutorAdaptivePolicy.BuildPrerequisitePlan(pack.requires, prerequisiteTitle, blocked,
                !string.IsNullOrWhiteSpace(pack.requires) && !blocked, mistakePlan, durableFailure);
            var evidenceInput = new TutorAdaptivePolicy.EvidenceInput {
                attemptHistoryAvailable = continuity != null,
                masteryAvailable = masteryEvidence != null,
                independentAttempts = continuity != null ? continuity.independentCount : 0,
                assistedOrUnmarkedAttempts = continuity != null ? continuity.assistedOrUnmarkedCount : 0,
                independentPassed = continuity != null ? continuity.independentPassed : 0,
                assistedPassed = continuity != null ? continuity.assistedOrUnmarkedPassed : 0,
                independentFailedOrBlocked = continuity != null ? continuity.independentFailedOrBlocked : 0,
                assistedFailedOrBlocked = continuity != null ? continuity.assistedOrUnmarkedFailedOrBlocked : 0,
                masteryTotal = masteryEvidence != null ? masteryEvidence.total : 0,
                masteryIndependentCount = masteryEvidence != null ? masteryEvidence.independentCount : 0,
                masteryAiAssistedCount = masteryEvidence != null ? masteryEvidence.aiAssistedCount : 0,
                masteryAssistedPractice = masteryEvidence != null ? masteryEvidence.aiAssistedPracticeEvidence : 0,
                masteryIndependentLearningEvidence = masteryEvidence != null ? masteryEvidence.independentLearningEvidence : 0,
                masteryIndependentUnderstanding = masteryEvidence != null ? masteryEvidence.independentUnderstandingEvidence : 0,
                masteryIndependentApplication = masteryEvidence != null ? masteryEvidence.independentApplicationEvidence : 0,
                masteryImplementationChecks = masteryEvidence != null ? masteryEvidence.implementationCheckEvidence : 0,
                masteryDiagnostics = masteryEvidence != null ? masteryEvidence.diagnosticTestEvidence : 0,
                masteryCompletionOrTime = masteryEvidence != null ? masteryEvidence.completionOrTimeEvidence : 0,
                masteryIndependentBelowThreshold = masteryEvidence != null ? masteryEvidence.independentBelowThresholdEvidence : 0
            };
            var evidencePlan = TutorAdaptivePolicy.BuildEvidencePlan(evidenceInput);
            var validSolutionItems = TutorAdaptivePolicy.BuildValidSolutions(stepInput);
            var failurePlan = TutorAdaptivePolicy.BuildFailureExplanation(stepInput, assessment.detail, assessment.checkPassed, observedFailures.ToArray());
            var learningContract = TutorAdaptivePolicy.BuildLearningContract();

            var combinedAlternatives = new List<string>();
            foreach(var solution in validSolutionItems)
            {
                string detail = Sanitize(solution.detail);
                if(detail.Length > 0 && !combinedAlternatives.Contains(detail, StringComparer.OrdinalIgnoreCase)) combinedAlternatives.Add(detail);
            }
            foreach(var generic in alternatives)
                if(!combinedAlternatives.Contains(generic, StringComparer.OrdinalIgnoreCase)) combinedAlternatives.Add(generic);
            if(combinedAlternatives.Count < 3) combinedAlternatives.Add("Open the relevant Unity window and inspect before editing.");
            if(combinedAlternatives.Count < 3) combinedAlternatives.Add("Use a second explanation path if the first does not fit the project.");
            alternatives = combinedAlternatives;

            string difficulty;
            if(blocked || recurring.Count > 0 || durableFailure) difficulty = "foundational-guided-support";
            else if(assessment.implementation == "needs-work") difficulty = "guided-practice";
            else if(assessment.implementation == "verified" && assessment.knowledge == "not-assessed") difficulty = "explanation-check";
            else if(assessment.implementation == "verified") difficulty = "independent-application";
            else difficulty = "guided-observation";

            string practice = blocked
                ? "Before this lesson, practise the prerequisite objective in the current project and verify it."
                : "In the current project, attempt a small variation of '" + step.text + "'" +
                  (string.IsNullOrWhiteSpace(step.target) ? "" : " on '" + step.target + "'") +
                  " and explain the observed result before checking.";

            var support = new List<string>();
            for(int i = 0; i <= assistanceLevel && i < AssistanceLabels.Length; i++) support.Add(AssistanceLabels[i]);
            if(recurring.Count > 0) support.Add("Caller-reported repeated attempts noted; lower difficulty and ask a smaller sub-question first.");
            if(durableFailure) support.Add("Durable lesson attempts include failed or blocked outcomes; revisit the same objective with smaller support before advancing.");

            var plan = new Plan {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                lesson = pack.id, title = pack.title, mode = requestedMode, assistanceLevel = assistanceLevel,
                assistanceLabel = AssistanceLabels[assistanceLevel], stepIndex = stepIndex, total = total,
                automaticProgressMutation = false, automaticAdvance = false,
                independent = independent, aiAssisted = !independent, partialObjective = partial, complete = complete,
                prerequisiteBlocked = blocked, objective = step.text, stepKind = step.kind, target = step.target ?? "",
                status = assessment.status, implementation = assessment.implementation, knowledge = assessment.knowledge,
                prerequisite = assessment.prerequisite, oneNextStep = next, classification = classification,
                assessmentBoundary = "Automated checks measure setup and implementation evidence; they do not by themselves prove understanding or a learning deficiency. Setup checks, script implementation inspection, Play Mode runtime checks and learner review confirmation are separate evidence; review confirmation is never gameplay proof, and runtime or understanding remain separate assessments.",
                adaptiveDifficulty = difficulty, practiceExercise = practice,
                explanationBoundary = independent ? "Independent evidence: count this attempt as independent learning evidence only after the learner explains and verifies it."
                    : "AI-assisted practice: use for scaffolding and do not count as independent mastery evidence without a later unaided check.",
                hint = hint, alternatives = alternatives.Take(3).ToArray(), progressiveSupport = support.ToArray(),
                recurringMistakes = recurring.ToArray(), priorAttempts = history.ToArray(), observedFailures = observedFailures.ToArray(),
                attemptHistoryAvailable = continuity != null, attemptRevision = continuity != null ? continuity.revision : "",
                attemptContinuity = continuity, durableAttempts = durableAttempts, durableMistakes = durableMistakes,
                resumeGuidance = resumeGuidance,
                assistancePreference = preference, assistanceRecommendation = assistancePlan.reason,
                assistanceBoundary = assistancePlan.learnerAction, recommendedAssistanceLevel = assistancePlan.recommendedLevel,
                repeatedMistakes = mistakePlan.repeated, repeatedMistakeSummary = mistakePlan.summary,
                prerequisiteTitle = prerequisitePlan.prerequisiteTitle,
                prerequisiteRecommendation = prerequisitePlan.recommendation, prerequisiteAction = prerequisitePlan.action,
                validSolutions = validSolutionItems.Select(s => s.detail).ToArray(),
                failureExplanation = failurePlan.available ? failurePlan.summary : "",
                failureHypothesis = failurePlan.hypothesis, failureNextCheck = failurePlan.nextCheck,
                failurePossibilities = failurePlan.possibilities, mistakePlan = mistakePlan,
                assistanceAdaptation = assistancePlan, prerequisitePlan = prerequisitePlan, evidence = evidencePlan,
                failure = failurePlan, learningContract = learningContract, masteryEvidence = masteryEvidence,
                lessonEvidence = assessment.evidence,
                limitations = new[]
                {
                    "Plan is read-only and never advances or resets lesson progress.",
                    "Hidden hint text is never disclosed; learner must use the Hint control.",
                    "Caller-reported history is unverified; durable attempts are read-only candidate evidence and neither proves mastery.",
                    "Safe-resume guidance never replays actions or mutates progress, scene state or attempt history.",
                    "Adaptive difficulty is a recommendation, not a mastery judgment.",
                    "Assistance adaptation is a bounded learner-controlled recommendation; requested level is unchanged and no hint is revealed automatically.",
                    "Repeated-mistake, prerequisite and failure explanations are advisory; hypotheses are unproven and checks or assisted work never prove mastery."
                }
            };
            var items = new List<string> {
                "schema=" + Schema, "lesson=" + plan.lesson, "mode=" + plan.mode,
                "assistanceLevel=" + plan.assistanceLevel + "/" + MaxAssistance, "independent=" + (plan.independent ? "true" : "false"),
                "aiAssisted=" + (plan.aiAssisted ? "true" : "false"), "classification=" + plan.classification,
                "implementation=" + plan.implementation, "knowledge=" + plan.knowledge,
                "adaptiveDifficulty=" + plan.adaptiveDifficulty, "automaticProgressMutation=false",
                "learnerControlledAdvancement=true", "hint.available=" + (plan.hint.available ? "true" : "false"),
                "hint.revealed=" + (plan.hint.revealed ? "true" : "false"), "hint.rawHintDisclosed=false",
                "hint.redacted=true", "recurringMistakes=" + plan.recurringMistakes.Length,
                "observedFailures=" + plan.observedFailures.Length,
                "attempt.revision=" + plan.attemptRevision,
                "attempt.total=" + (continuity != null ? continuity.total : 0),
                "attempt.resume=" + (continuity != null ? continuity.resumeMode : "unavailable"),
                "durableAttempts=" + plan.durableAttempts.Length, "durableMistakes=" + plan.durableMistakes.Length,
                "oneNextStep=" + plan.oneNextStep, "assessmentBoundary=" + plan.assessmentBoundary,
                "assistance.preference=" + assistancePlan.preference,
                "assistance.requested=" + assistancePlan.requestedLevel + "/" + MaxAssistance,
                "assistance.recommended=" + assistancePlan.recommendedLevel,
                "assistance.bounded=true;maxChange=1;automaticChange=false;learnerControlled=true",
                "repeatedMistakes=" + mistakePlan.repeatedCount,
                "mistake.evidence=" + mistakePlan.evidence.Length,
                "prerequisite.id=" + (prerequisitePlan.hasPrerequisite ? prerequisitePlan.prerequisiteId : "none"),
                "prerequisite.blocked=" + (prerequisitePlan.blocked ? "true" : "false"),
                "prerequisite.recommended=" + (prerequisitePlan.blocked || (mistakePlan.repeatedCount > 0 || durableFailure) ? "true" : "false"),
                "prerequisite.progressMutation=false",
                "validSolutions=" + validSolutionItems.Length,
                "failure.available=" + (failurePlan.available ? "true" : "false"),
                "evidence.independentAttempts=" + evidencePlan.independentAttempts,
                "evidence.assistedOrUnmarkedAttempts=" + evidencePlan.assistedOrUnmarkedAttempts,
                "evidence.masteryIndependent=" + evidencePlan.masteryIndependentCount,
                "evidence.masteryAiAssisted=" + evidencePlan.masteryAiAssistedCount,
                "evidence.recommendation=" + evidencePlan.recommendation,
                "learningContract.schema=" + learningContract.schema,
                "learningContract.checksNeverProveMastery=true;rawHintDisclosed=false;progressMutation=false",
                "lessonEvidence.stepsComplete=" + (assessment != null && assessment.stepsComplete ? "true" : "false") +
                    ";pending=" + (assessment != null && assessment.evidencePending ? "true" : "false") +
                    ";setup=" + (assessment?.setupEvidence ?? "") + ";implementation=" + (assessment?.implementationEvidence ?? "") +
                    ";runtime=" + (assessment?.runtimeEvidence ?? "") + ";review=" + (assessment?.knowledgeEvidence ?? ""),
                "reviewConfirmationIsNotGameplayProof=true;evidenceSeparated=true;progressMutation=false"
            };
            plan.items = items.ToArray();
            return plan;
        }

        private static Plan NoLessonPlan(string mode, int assistanceLevel, bool independent, string[] reportedHistory, string learner, string preference)
        {
            string next = "Ask the learner what they want to learn in this project, then help them start or choose a lesson with their AI tutor.";
            var emptyMistakes = TutorAdaptivePolicy.BuildMistakePlan(null);
            var noLessonAssistance = new TutorAdaptivePolicy.AssistancePlan {
                preference = preference, label = AssistanceLabels[assistanceLevel], requestedLevel = assistanceLevel,
                recommendedLevel = assistanceLevel, bounded = true, automaticChange = false, learnerControlled = true,
                reason = "No lesson is active; requested assistance level is unchanged.",
                learnerAction = "Start or resume a lesson before requesting assistance; hidden hints remain unavailable.",
                lines = new[] {
                    "assistance.preference=" + preference, "assistance.requested=" + assistanceLevel,
                    "assistance.recommended=" + assistanceLevel, "assistance.bounded=true;maxChange=1;automaticChange=false;learnerControlled=true",
                    "assistance.reason=No lesson is active; requested assistance level is unchanged."
                },
                limitations = new[] {
                    "No lesson is active; no assistance adaptation, hint or progress change is applied.",
                    "Learner controls assistance level once a lesson is active."
                }
            };
            var emptyPrerequisite = TutorAdaptivePolicy.BuildPrerequisitePlan("", "", false, false, emptyMistakes, false);
            var emptyEvidence = TutorAdaptivePolicy.BuildEvidencePlan(new TutorAdaptivePolicy.EvidenceInput());
            var noFailure = TutorAdaptivePolicy.BuildFailureExplanation(null, "", false, null);
            var contract = TutorAdaptivePolicy.BuildLearningContract();
            var plan = new Plan {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                lesson = "none", title = "No lesson active", mode = mode, assistanceLevel = assistanceLevel,
                assistanceLabel = AssistanceLabels[assistanceLevel], stepIndex = 0, total = 0,
                automaticProgressMutation = false, automaticAdvance = false, independent = independent, aiAssisted = !independent,
                prerequisiteBlocked = false, objective = "Start or resume a lesson with your AI tutor.", stepKind = "none",
                status = "no-lesson", implementation = "not-assessed", knowledge = "not-assessed", prerequisite = "none",
                oneNextStep = next, classification = "no-lesson",
                assessmentBoundary = "No lesson is selected, so there is no implementation or knowledge evidence to assess.",
                adaptiveDifficulty = "guided-observation", practiceExercise = next,
                explanationBoundary = "No attempt or review is recorded without an active lesson.",
                hint = new HintPlan {available = false, revealed = false, rawHintDisclosed = false, maxLevel = MaxAssistance,
                    learnerAction = "Start or resume a lesson before requesting hints.", progressiveSteps = AssistanceLabels.Take(assistanceLevel + 1).ToArray()},
                alternatives = new[] {"Ask the learner what they want to make or understand in this project.", "Open the optional lesson library to see available practice lessons."},
                progressiveSupport = AssistanceLabels.Take(assistanceLevel + 1).ToArray(), recurringMistakes = Array.Empty<string>(),
                priorAttempts = Array.Empty<string>(), observedFailures = Array.Empty<string>(), attemptHistoryAvailable = false,
                attemptRevision = "", durableAttempts = Array.Empty<string>(), durableMistakes = Array.Empty<string>(),
                resumeGuidance = "No lesson is active; start or resume one before applying teaching evidence.",
                assistancePreference = preference, assistanceRecommendation = noLessonAssistance.reason,
                assistanceBoundary = noLessonAssistance.learnerAction, recommendedAssistanceLevel = assistanceLevel,
                repeatedMistakes = Array.Empty<string>(), repeatedMistakeSummary = emptyMistakes.summary,
                prerequisiteTitle = "", prerequisiteRecommendation = emptyPrerequisite.recommendation,
                prerequisiteAction = emptyPrerequisite.action, validSolutions = Array.Empty<string>(),
                failureExplanation = "", failureHypothesis = "", failureNextCheck = "", failurePossibilities = Array.Empty<string>(),
                mistakePlan = emptyMistakes, assistanceAdaptation = noLessonAssistance, prerequisitePlan = emptyPrerequisite,
                evidence = emptyEvidence, failure = noFailure, learningContract = contract, masteryEvidence = null,
                lessonEvidence = new TutorLessonEvidence.LessonEvidence { lesson = "none", evidenceStatus = "not-assessed",
                    boundary = TutorLessonEvidence.Boundary, setupEvidence = "not-checked", implementationEvidence = "not-checked", runtimeEvidence = "not-checked", knowledgeEvidence = "not-assessed", summary = "No lesson is selected, so no setup, implementation, runtime or knowledge evidence is assessed." },
                limitations = new[] {
                    "Plan is read-only and never selects, creates or advances a lesson.",
                    "No lesson is selected; no assessment is inferred from built-in demos or defaults.",
                    "Hidden hint text is never disclosed.",
                    "No-lesson plans apply no assistance adaptation, prerequisite recommendation or mastery inference."
                }
            };
            plan.items = new[] {
                "schema=" + Schema, "lesson=none", "mode=" + plan.mode, "assistanceLevel=" + plan.assistanceLevel + "/" + MaxAssistance,
                "independent=" + (plan.independent ? "true" : "false"), "aiAssisted=" + (plan.aiAssisted ? "true" : "false"),
                "classification=" + plan.classification, "implementation=not-assessed", "knowledge=not-assessed",
                "adaptiveDifficulty=" + plan.adaptiveDifficulty, "automaticProgressMutation=false", "learnerControlledAdvancement=true",
                "hint.available=false", "hint.revealed=false", "hint.rawHintDisclosed=false", "hint.redacted=true",
                "attempt.resume=no-lesson", "oneNextStep=" + plan.oneNextStep, "assessmentBoundary=" + plan.assessmentBoundary,
                "assistance.preference=" + preference, "assistance.requested=" + assistanceLevel + "/" + MaxAssistance,
                "assistance.recommended=" + assistanceLevel,
                "assistance.bounded=true;maxChange=1;automaticChange=false;learnerControlled=true",
                "repeatedMistakes=0", "prerequisite.id=none", "prerequisite.blocked=false", "prerequisite.progressMutation=false",
                "validSolutions=0", "failure.available=false", "evidence.independentAttempts=0",
                "evidence.assistedOrUnmarkedAttempts=0", "evidence.recommendation=" + emptyEvidence.recommendation,
                "learningContract.schema=" + contract.schema,
                "learningContract.checksNeverProveMastery=true;rawHintDisclosed=false;progressMutation=false"
            };
            return plan;
        }

        private static string Sanitize(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw)) return "";
            string cleaned = new string((raw ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            if(cleaned.Length > MaxHistoryLength) cleaned = cleaned.Substring(0, MaxHistoryLength - 3) + "...";
            return cleaned;
        }
    }
}
