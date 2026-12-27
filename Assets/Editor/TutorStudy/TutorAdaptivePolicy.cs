using System;
using System.Collections.Generic;
using System.Linq;

namespace TutorStudy
{
    // Unity-free v1.40 adaptive teaching policy. Pure, deterministic and
    // bounded: it produces read-only recommendations from supplied evidence,
    // never mutates progress/attempts/mastery and never reads hidden hints.
    public static class TutorAdaptivePolicy
    {
        public const string LearningContractSchema = "tutor-learning-contract-1";
        public const string DefaultAssistancePreference = "fixed";
        public const int MinAssistance = 0, MaxAssistance = 5, MaxAssistanceChange = 1;
        public const int MaxHistory = 8, MaxHistoryLength = 120, MaxAlternatives = 3, MaxFailurePossibilities = 4;
        public static readonly string[] AssistancePreferences = {"fixed", "less", "more"};

        [Serializable] public class MistakeInput
        {
            public string source = "", kind = "", summary = "";
            public int stepIndex = -1, count = 1, independentCount, assistedCount;
        }
        [Serializable] public class StepInput
        {
            public string kind = "", target = "", component = "", property = "", value = "";
            public string[] alternatives;
            public bool expected;
        }
        [Serializable] public class EvidenceInput
        {
            public bool attemptHistoryAvailable, masteryAvailable;
            public int independentAttempts, assistedOrUnmarkedAttempts, independentPassed, assistedPassed;
            public int independentFailedOrBlocked, assistedFailedOrBlocked;
            public int masteryTotal, masteryIndependentCount, masteryAiAssistedCount, masteryAssistedPractice;
            public int masteryIndependentLearningEvidence, masteryIndependentUnderstanding, masteryIndependentApplication;
            public int masteryImplementationChecks, masteryDiagnostics, masteryCompletionOrTime, masteryIndependentBelowThreshold;
        }
        [Serializable] public class MistakeEvidence
        {
            public string source, kind, summary;
            public int stepIndex, count, independentCount, assistedCount;
            public bool repeated;
        }
        [Serializable] public class MistakePlan
        {
            public MistakeEvidence[] evidence;
            public string[] repeated;
            public int repeatedCount;
            public string summary;
            public string[] lines;
        }
        [Serializable] public class AssistancePlan
        {
            public string preference, label, reason, learnerAction;
            public int requestedLevel, recommendedLevel;
            public bool bounded = true, automaticChange = false, learnerControlled = true;
            public string[] lines, limitations;
        }
        [Serializable] public class PrerequisitePlan
        {
            public bool blocked, hasPrerequisite;
            public string prerequisiteId, prerequisiteTitle, recommendation, action, reason;
            public string[] lines, limitations;
        }
        [Serializable] public class EvidencePlan
        {
            public bool attemptHistoryAvailable, masteryAvailable;
            public int independentAttempts, assistedOrUnmarkedAttempts, independentPassed, assistedPassed;
            public int independentFailedOrBlocked, assistedFailedOrBlocked;
            public int masteryTotal, masteryIndependentCount, masteryAiAssistedCount, masteryAssistedPractice;
            public int masteryIndependentLearning, masteryIndependentUnderstanding, masteryIndependentApplication;
            public int masteryImplementationChecks, masteryDiagnostics, masteryCompletionOrTime, masteryIndependentBelowThreshold;
            public string independentSummary, assistedSummary, recommendation, boundary;
            public string[] lines, limitations;
        }
        [Serializable] public class ValidSolution
        {
            public string kind, label, detail;
        }
        [Serializable] public class FailureExplanation
        {
            public bool available;
            public string summary, kind, observed, expected, basis, hypothesis, nextCheck, runtimeObservation;
            public string[] possibilities, limitations, lines;
        }
        [Serializable] public class LearningContract
        {
            public string schema = LearningContractSchema, summary;
            public bool readOnly = true, learnerControlled = true, automaticProgressMutation = false, automaticAdvance = false;
            public bool hiddenHintsProtected = true, rawHintDisclosed = false, independentEvidenceSeparated = true;
            public bool checksNeverProveMastery = true, learnerCanDeclineRecommendation = true;
            public bool reviewConfirmationIsNotRuntimeProof = true, setupImplementationRuntimeKnowledgeSeparated = true, prerequisiteMustNotBeInferred = true, emptyScriptIsNotImplementation = true;
            public string evidenceBoundary = "Setup checks, compiled/attached scripts, verified implementation, Play Mode runtime checks and learner review confirmations are separate evidence. Review confirmation is a learner attestation, not gameplay proof, and none of these alone proves durable understanding.";
            public int maxAssistanceLevel = MaxAssistance, maxAssistanceChange = MaxAssistanceChange;
            public int maxHistory = MaxHistory, maxHistoryLength = MaxHistoryLength, maxAlternatives = MaxAlternatives;
            public string[] principles, learnerControls, limitations, lines;
        }

        private static string Sanitize(string raw, int max = 160)
        {
            if(string.IsNullOrWhiteSpace(raw)) return "";
            string cleaned = new string(raw.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if(max < 4) max = 4;
            if(cleaned.Length > max) cleaned = cleaned.Substring(0, max - 3) + "...";
            return cleaned;
        }
        private static int ClampCount(int value) => Math.Max(0, Math.Min(value, 1000));

        public static string NormalizePreference(string preference)
        {
            if(string.IsNullOrWhiteSpace(preference)) return DefaultAssistancePreference;
            string normalized = preference.Trim().ToLowerInvariant();
            if(!AssistancePreferences.Contains(normalized))
                throw new ArgumentException("assistancePreference must be fixed, less or more.");
            return normalized;
        }
        private static string AssistanceLabel(int level)
        {
            switch(level)
            {
                case 0: return "level 0 - no hint; Socratic objective only";
                case 1: return "level 1 - concept cue only";
                case 2: return "level 2 - targeted nudge toward the relevant control or concept";
                case 3: return "level 3 - guided check; ask learner to report observed value";
                case 4: return "level 4 - partial worked sub-step without completing the task";
                default: return "level 5 - full verbal walkthrough; learner still performs and verifies";
            }
        }

        public static MistakePlan BuildMistakePlan(MistakeInput[] inputs)
        {
            var durable = new Dictionary<string, MistakeEvidence>(StringComparer.OrdinalIgnoreCase);
            var reported = new Dictionary<string, KeyValuePair<string, int>>(StringComparer.OrdinalIgnoreCase);
            foreach(var raw in inputs ?? Array.Empty<MistakeInput>())
            {
                if(raw == null) continue;
                string source = Sanitize(raw.source ?? "", 16).ToLowerInvariant();
                if(source.Length == 0) source = "durable";
                string kind = Sanitize(raw.kind ?? "", 24).ToLowerInvariant();
                string note = Sanitize(raw.summary ?? "", 120);
                if(note.Length == 0 || (source != "durable" && source != "reported")) continue;
                int count = Math.Max(1, ClampCount(raw.count));
                if(source == "durable")
                {
                    string key = raw.stepIndex + "|" + kind + "|" + note.ToLowerInvariant();
                    if(!durable.TryGetValue(key, out var entry))
                    {
                        entry = new MistakeEvidence {source = "durable", kind = kind, summary = note, stepIndex = raw.stepIndex,
                            count = 0, independentCount = 0, assistedCount = 0};
                        durable[key] = entry;
                    }
                    entry.count = ClampCount(entry.count + count);
                    entry.independentCount = ClampCount(entry.independentCount + ClampCount(raw.independentCount));
                    entry.assistedCount = ClampCount(entry.assistedCount + ClampCount(raw.assistedCount));
                }
                else if(count > 1)
                {
                    if(reported.TryGetValue(note, out var existing)) reported[note] = new KeyValuePair<string, int>(existing.Key, ClampCount(existing.Value + count));
                    else reported[note] = new KeyValuePair<string, int>(note, count);
                }
            }
            foreach(var entry in durable.Values) entry.repeated = entry.count > 1;
            var evidence = durable.Values.OrderByDescending(e => e.repeated).ThenByDescending(e => e.count)
                .ThenBy(e => e.stepIndex).ThenBy(e => e.kind, StringComparer.Ordinal).ThenBy(e => e.summary, StringComparer.Ordinal).Take(8).ToArray();
            var repeated = new List<string>();
            foreach(var e in evidence.Where(e => e.repeated)) if(!repeated.Any(x => string.Equals(x, e.summary, StringComparison.OrdinalIgnoreCase))) repeated.Add(e.summary);
            foreach(var r in reported.Values.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal))
                if(!repeated.Any(x => string.Equals(x, r.Key, StringComparison.OrdinalIgnoreCase))) repeated.Add(r.Key);
            repeated = repeated.Take(4).ToList();
            var lines = new List<string> {
                "mistake.evidence=" + evidence.Length,
                "mistake.repeated=" + repeated.Count,
                "mistake.durableEvidence=" + durable.Count,
                "mistake.reportedRepeatedNotes=" + reported.Count
            };
            foreach(var e in evidence)
                lines.Add("mistake.durable=step=" + e.stepIndex + ";kind=" + e.kind + ";summary=" + e.summary + ";count=" + e.count +
                    ";independent=" + e.independentCount + ";assistedOrUnmarked=" + e.assistedCount + ";repeated=" + (e.repeated ? "true" : "false"));
            foreach(var r in reported.Values.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Take(4))
                lines.Add("mistake.reported=summary=" + r.Key + ";count=" + r.Value);
            string summary = repeated.Count == 0
                ? (evidence.Length == 0 ? "No durable failure groups or repeated reported attempts were supplied." :
                    "Durable failure groups supplied (" + evidence.Length + "); no repeated pattern yet.")
                : "Repeated mistake evidence: " + string.Join("; ", repeated.Take(4)) + ".";
            return new MistakePlan {evidence = evidence, repeated = repeated.ToArray(), repeatedCount = repeated.Count, summary = summary, lines = lines.Take(16).ToArray()};
        }

        public static AssistancePlan BuildAssistancePlan(int requestedLevel, string preference, bool prerequisiteBlocked,
            bool repeatedMistakes, bool durableFailure, bool observedFailure, bool implementationVerified)
        {
            if(requestedLevel < MinAssistance || requestedLevel > MaxAssistance)
                throw new ArgumentException("assistanceLevel must be between 0 and 5.");
            string pref = NormalizePreference(preference);
            bool struggle = prerequisiteBlocked || repeatedMistakes || durableFailure || observedFailure || !implementationVerified;
            int recommended = requestedLevel;
            string reason;
            if(pref == "more")
            {
                if(requestedLevel >= MaxAssistance)
                {
                    recommended = MaxAssistance;
                    reason = "Struggle evidence noted, but level 5 is the ceiling; keep the requested level.";
                }
                else if(struggle)
                {
                    recommended = Math.Min(MaxAssistance, requestedLevel + MaxAssistanceChange);
                    reason = "Struggle evidence supports a bounded +1 step; learner decides whether to request it.";
                }
                else reason = "No struggle evidence supports raising assistance; keep requested level.";
            }
            else if(pref == "less")
            {
                if(requestedLevel <= MinAssistance)
                {
                    recommended = MinAssistance;
                    reason = "Requested level is already the minimum; keep level 0.";
                }
                else if(implementationVerified && !prerequisiteBlocked && !repeatedMistakes && !durableFailure && !observedFailure)
                {
                    recommended = Math.Max(MinAssistance, requestedLevel - MaxAssistanceChange);
                    reason = "Verified implementation without failure evidence supports a bounded -1 step; learner decides whether to request it.";
                }
                else reason = "Failure or unverified evidence keeps requested level; reduction is not recommended.";
            }
            else
            {
                recommended = requestedLevel;
                reason = struggle ? "Fixed preference keeps requested level despite struggle evidence; support remains available on request."
                    : "Fixed preference keeps requested level with current verified evidence.";
            }
            string learnerAction = "Learner may request level " + recommended + " or keep level " + requestedLevel +
                "; nothing changes automatically and hidden hint text stays hidden until the learner uses the Hint control.";
            return new AssistancePlan {
                preference = pref, label = AssistanceLabel(recommended), reason = reason, learnerAction = learnerAction,
                requestedLevel = requestedLevel, recommendedLevel = recommended,
                lines = new[] {
                    "assistance.preference=" + pref, "assistance.requested=" + requestedLevel, "assistance.recommended=" + recommended,
                    "assistance.bounded=true;maxChange=" + MaxAssistanceChange, "assistance.automaticChange=false;learnerControlled=true",
                    "assistance.label=" + AssistanceLabel(recommended), "assistance.reason=" + reason
                },
                limitations = new[] {
                    "Assistance recommendation is bounded to at most one level within 0-5 and never overrides the learner's explicit request.",
                    "Learner controls whether to accept the suggested level; hidden hints stay hidden until revealed through the existing learner control."
                }
            };
        }

        public static PrerequisitePlan BuildPrerequisitePlan(string prerequisiteId, string prerequisiteTitle, bool blocked,
            bool prerequisiteComplete, MistakePlan mistakes, bool durableFailure)
        {
            string id = Sanitize(prerequisiteId ?? "", 64), title = Sanitize(prerequisiteTitle ?? "", 120);
            bool has = id.Length > 0;
            bool repeated = mistakes != null && (mistakes.repeatedCount > 0 || (mistakes.repeated != null && mistakes.repeated.Length > 0));
            bool revisit = !blocked && (repeated || durableFailure);
            string label = has ? "'" + id + "'" + (title.Length > 0 ? " (" + title + ")" : "") : "the prerequisite objective";
            string recommendation, action, reason;
            if(blocked)
            {
                recommendation = "Complete prerequisite " + label + " first, then return to this objective.";
                action = "Complete prerequisite " + label + " with a small verified example before returning.";
                reason = "Prerequisite status blocks this objective; learner still decides when to act and progress is not changed.";
            }
            else if(revisit)
            {
                if(has)
                {
                    recommendation = "Revisit prerequisite " + label + " with a smaller example, then retry this objective.";
                    action = "Revisit prerequisite '" + id + "'" + (title.Length > 0 ? " (" + title + ")" : "") + " with a smaller example before retrying this objective.";
                }
                else
                {
                    recommendation = "Revisit the foundational sub-skill with a smaller example, then retry this objective.";
                    action = "Revisit the foundational sub-skill with a smaller example before retrying this objective.";
                }
                reason = "Repeated or durable failure evidence suggests checking prerequisite understanding, but this remains a recommendation.";
            }
            else
            {
                recommendation = "No prerequisite gap detected from current state or attempt evidence; continue with this objective.";
                action = "No prerequisite gap detected; continue with the current objective and keep the learner in control.";
                reason = (prerequisiteComplete ? "Prerequisite is marked complete; " : "") + "no blocking status or repeated failure evidence indicates a gap.";
            }
            return new PrerequisitePlan {
                blocked = blocked, hasPrerequisite = has, prerequisiteId = id, prerequisiteTitle = title,
                recommendation = recommendation, action = action, reason = reason,
                lines = new[] {
                    "prerequisite.id=" + (has ? id : "none"), "prerequisite.title=" + (title.Length > 0 ? title : "none"),
                    "prerequisite.blocked=" + (blocked ? "true" : "false") + ";hasPrerequisite=" + (has ? "true" : "false"),
                    "prerequisite.recommended=" + (blocked || revisit ? "true" : "false"), "prerequisite.progressMutation=false",
                    "prerequisite.recommendation=" + recommendation, "prerequisite.action=" + action
                },
                limitations = new[] {
                    "Prerequisite guidance is advisory only; the learner chooses whether to act and lesson progress is never mutated.",
                    "No mastery conclusion is inferred from prerequisite completion or attempt counts."
                }
            };
        }

        public static EvidencePlan BuildEvidencePlan(EvidenceInput input)
        {
            input = input ?? new EvidenceInput();
            int independentAttempts = ClampCount(input.independentAttempts);
            int assistedAttempts = ClampCount(input.assistedOrUnmarkedAttempts);
            int independentPassed = ClampCount(input.independentPassed);
            int assistedPassed = ClampCount(input.assistedPassed);
            int independentFailed = ClampCount(input.independentFailedOrBlocked);
            int assistedFailed = ClampCount(input.assistedFailedOrBlocked);
            int masteryTotal = ClampCount(input.masteryTotal);
            int masteryIndependentCount = ClampCount(input.masteryIndependentCount);
            int masteryAiAssistedCount = ClampCount(input.masteryAiAssistedCount);
            int masteryAssistedPractice = ClampCount(input.masteryAssistedPractice);
            int masteryIndependentLearning = ClampCount(input.masteryIndependentLearningEvidence);
            int masteryUnderstanding = ClampCount(input.masteryIndependentUnderstanding);
            int masteryApplication = ClampCount(input.masteryIndependentApplication);
            int masteryImplementationChecks = ClampCount(input.masteryImplementationChecks);
            int masteryDiagnostics = ClampCount(input.masteryDiagnostics);
            int masteryCompletionOrTime = ClampCount(input.masteryCompletionOrTime);
            int masteryBelowThreshold = ClampCount(input.masteryIndependentBelowThreshold);
            string independentSummary = "Independent attempt evidence: " + independentAttempts + " total (" + independentPassed + " passed, " +
                independentFailed + " failed or blocked). Independent mastery-kind entries: " + masteryIndependentLearning +
                " (understanding " + masteryUnderstanding + ", application " + masteryApplication + ", below threshold " + masteryBelowThreshold + ").";
            string assistedSummary = "Assisted or unmarked attempt evidence: " + assistedAttempts + " total (" + assistedPassed + " passed, " +
                assistedFailed + " failed or blocked). AI-assisted mastery entries: " + masteryAiAssistedCount + "; assisted practice entries: " +
                masteryAssistedPractice + "; these are never counted as independent mastery.";
            string recommendation;
            if((!input.attemptHistoryAvailable && !input.masteryAvailable) ||
               (independentAttempts == 0 && assistedAttempts == 0 && masteryTotal == 0))
                recommendation = "No durable attempt or mastery evidence is available; use current implementation evidence only and ask for an unaided explanation before any mastery claim.";
            else if(independentAttempts == 0 && masteryIndependentCount == 0 && masteryIndependentLearning == 0)
                recommendation = "Only assisted, unmarked or implementation evidence is visible; ask for an unaided explanation or independent application before treating this as independent evidence.";
            else if(!input.masteryAvailable || masteryUnderstanding == 0 || masteryApplication == 0 || masteryBelowThreshold > 0)
                recommendation = "Independent evidence exists but understanding or application evidence is incomplete, below threshold, or mastery evidence is unavailable; checks and single attempts do not prove understanding. Ask for an unaided explanation and a fresh independent application.";
            else
                recommendation = "Independent understanding and application evidence exist; verify a fresh variation and keep assisted practice separate from independent mastery decisions.";
            string boundary = "Automated checks, completion and elapsed time are implementation/activity evidence only; they never prove mastery. AI-assisted or non-independent practice stays separate and is never counted as independent mastery evidence.";
            return new EvidencePlan {
                attemptHistoryAvailable = input.attemptHistoryAvailable, masteryAvailable = input.masteryAvailable,
                independentAttempts = independentAttempts, assistedOrUnmarkedAttempts = assistedAttempts,
                independentPassed = independentPassed, assistedPassed = assistedPassed,
                independentFailedOrBlocked = independentFailed, assistedFailedOrBlocked = assistedFailed,
                masteryTotal = masteryTotal, masteryIndependentCount = masteryIndependentCount,
                masteryAiAssistedCount = masteryAiAssistedCount, masteryAssistedPractice = masteryAssistedPractice,
                masteryIndependentLearning = masteryIndependentLearning, masteryIndependentUnderstanding = masteryUnderstanding,
                masteryIndependentApplication = masteryApplication, masteryImplementationChecks = masteryImplementationChecks,
                masteryDiagnostics = masteryDiagnostics, masteryCompletionOrTime = masteryCompletionOrTime,
                masteryIndependentBelowThreshold = masteryBelowThreshold,
                independentSummary = independentSummary, assistedSummary = assistedSummary,
                recommendation = recommendation, boundary = boundary,
                lines = new[] {
                    "evidence.attemptHistoryAvailable=" + (input.attemptHistoryAvailable ? "true" : "false") +
                        ";masteryAvailable=" + (input.masteryAvailable ? "true" : "false"),
                    "evidence.attempts=independent:" + independentAttempts + ";independentPassed:" + independentPassed +
                        ";independentFailedOrBlocked:" + independentFailed + ";assistedOrUnmarked:" + assistedAttempts +
                        ";assistedPassed:" + assistedPassed + ";assistedOrUnmarkedFailedOrBlocked:" + assistedFailed,
                    "evidence.mastery=total:" + masteryTotal + ";independent:" + masteryIndependentCount + ";aiAssisted:" + masteryAiAssistedCount +
                        ";assistedPractice:" + masteryAssistedPractice + ";independentLearning:" + masteryIndependentLearning +
                        ";understanding:" + masteryUnderstanding + ";application:" + masteryApplication +
                        ";belowThreshold:" + masteryBelowThreshold,
                    "evidence.activity=implementationChecks:" + masteryImplementationChecks + ";diagnostics:" + masteryDiagnostics +
                        ";completionOrTime:" + masteryCompletionOrTime,
                    "evidence.independent=" + independentSummary, "evidence.assisted=" + assistedSummary,
                    "evidence.boundary=" + boundary, "evidence.recommendation=" + recommendation
                },
                limitations = new[] {
                    "Evidence summary is read-only, bounded and excludes notes, learner identifiers and evidence sources.",
                    "Checks, completion, elapsed time and assisted practice never prove mastery; no mastery verdict is inferred by this plan."
                }
            };
        }

        private static string[] Choices(StepInput step)
        {
            var choices = new List<string>();
            foreach(var raw in new[] {step.component}.Concat(step.alternatives ?? Array.Empty<string>()))
            {
                string value = Sanitize(raw ?? "", 64);
                if(value.Length == 0) continue;
                if(!choices.Any(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase))) choices.Add(value);
            }
            return choices.Take(MaxAlternatives).ToArray();
        }
        private static string TargetName(string target) => Sanitize(target ?? "", 64);
        private static string OnOff(StepInput step)
        {
            string v = (step.value ?? "").Trim().ToLowerInvariant();
            return v == "false" || v == "0" || v == "off" ? "off" : "on";
        }

        public static ValidSolution[] BuildValidSolutions(StepInput step)
        {
            if(step == null) return Array.Empty<ValidSolution>();
            string kind = Sanitize(step.kind ?? "", 32).ToLowerInvariant();
            string target = TargetName(step.target);
            string targetLabel = target.Length > 0 ? "'" + target + "'" : "the target object";
            var choices = Choices(step);
            var results = new List<ValidSolution>();
            Action<string, string, string> add = (k, label, detail) =>
            {
                detail = Sanitize(detail, 240);
                if(detail.Length == 0 || results.Any(x => string.Equals(x.detail, detail, StringComparison.OrdinalIgnoreCase))) return;
                results.Add(new ValidSolution {kind = k, label = Sanitize(label, 64), detail = detail});
            };
            if(kind == "component")
            {
                if(choices.Length == 0) add("component", target.Length > 0 ? target : "component", "Add the expected component to " + targetLabel + ".");
                foreach(var choice in choices) add("component", choice, "Add " + choice + " to " + targetLabel + ".");
            }
            else if(kind == "componentabsent")
            {
                if(choices.Length > 0) add("component-absent", "remove accepted components", "Remove all accepted components (" + string.Join(" or ", choices) + ") from " + targetLabel + ".");
            }
            else if(kind == "trigger")
            {
                if(choices.Length == 0) choices = new[] {"the expected 3D collider"};
                foreach(var choice in choices) add("trigger", choice, "On " + targetLabel + ", use " + choice + " and turn Is Trigger " + OnOff(step) + ".");
            }
            else if(kind == "enabled" || kind == "componentenabled")
            {
                string state = OnOff(step) == "off" ? "disabled" : "enabled";
                if(choices.Length == 0) choices = new[] {"the expected component"};
                foreach(var choice in choices) add("enabled", choice, "On " + targetLabel + ", use " + choice + " and set the component " + state + "."); 
            }
            else if(kind == "property")
            {
                string property = Sanitize(step.property ?? "", 80), value = Sanitize(step.value ?? "", 80);
                string owner = choices.Length > 0 ? string.Join(" or ", choices) : (target.Length > 0 ? target : "the relevant component");
                if(property.Length > 0) add("property", property, "Set '" + property + "' on " + owner + " to '" + (value.Length > 0 ? value : "the expected value") + "'.");
            }
            else if(kind == "inputcomposite")
            {
                string action = Sanitize(step.property ?? "", 80);
                if(action.Length == 0) action = target;
                string controlType = Sanitize(step.value ?? "", 48);
                var bindings = (step.alternatives ?? Array.Empty<string>()).Select(b => Sanitize(b ?? "", 80)).Where(b => b.Length > 0).Take(4).ToArray();
                string detail = "Configure input action '" + (action.Length > 0 ? action : "the expected action") + "'" +
                    (controlType.Length > 0 ? " with control type " + controlType : "") +
                    (bindings.Length > 0 ? " and bindings " + string.Join(", ", bindings) : " with the required composite bindings") + ".";
                add("input-composite", action.Length > 0 ? action : "input composite", detail);
            }
            else if(kind == "inputaction" || kind == "inputbinding")
            {
                string action = TargetName(step.target), control = Sanitize(step.value ?? "", 64);
                if(step.property != null && step.property.Trim().Length > 0) action = Sanitize(step.property, 80);
                string detail = "Configure input " + (kind == "inputaction" ? "action" : "binding") + " '" + (action.Length > 0 ? action : "expected input") + "'" +
                    (control.Length > 0 ? " to expected control '" + control + "'" : " with the expected binding") + ".";
                add(kind, action.Length > 0 ? action : "input", detail);
            }
            return results.Take(MaxAlternatives).ToArray();
        }

        public static FailureExplanation BuildFailureExplanation(StepInput step, string checkDetail, bool checkPassed, string[] observedFailures)
        {
            if(step == null || checkPassed)
                return new FailureExplanation {
                    available = false, summary = "No failure observed; no failure explanation is needed.", kind = step != null ? Sanitize(step.kind ?? "", 32).ToLowerInvariant() : "",
                    observed = "", expected = "", basis = "", hypothesis = "", nextCheck = "", runtimeObservation = "",
                    possibilities = Array.Empty<string>(), limitations = new[] {"No failure detail exists for a passing or missing step."}, lines = new[] {"failure.available=false"}
                };
            string detail = Sanitize(checkDetail ?? "", 180);
            string observed = detail.Length > 0 ? "Check reported: " + detail : "Lesson check did not pass; inspect the current scene state.";
            string kind = Sanitize(step.kind ?? "", 32).ToLowerInvariant();
            string target = TargetName(step.target);
            string targetLabel = target.Length > 0 ? "'" + target + "'" : "the target object";
            var choices = Choices(step);
            string choiceText = choices.Length > 0 ? string.Join(" or ", choices) : "the expected component";
            string expected;
            if(kind == "component") expected = "Step expects component " + choiceText + " on scene object " + targetLabel + ".";
            else if(kind == "componentabsent") expected = "Step expects none of " + choiceText + " on scene object " + targetLabel + ".";
            else if(kind == "trigger") expected = "Step expects " + choiceText + " on " + targetLabel + " with Is Trigger " + OnOff(step) + ".";
            else if(kind == "enabled" || kind == "componentenabled") expected = "Step expects " + choiceText + " on " + targetLabel + " to be " + (OnOff(step) == "off" ? "disabled" : "enabled") + ".";
            else if(kind == "property") expected = "Step expects property '" + Sanitize(step.property ?? "", 80) + "' on " + targetLabel + " to equal '" + Sanitize(step.value ?? "", 80) + "'.";
            else if(kind == "exists" || kind == "selected" || kind == "active") expected = "Step expects scene object " + targetLabel + " to exist and satisfy the '" + kind + "' lesson rule.";
            else if(kind == "position" || kind == "rotation" || kind == "scale") expected = "Step expects the transform of " + targetLabel + " to match the measured lesson target within tolerance.";
            else if(kind == "inputcomposite") expected = "Step expects input action '" + Sanitize(step.property ?? step.target ?? "", 80) + "' to match the required composite bindings (" + string.Join(", ", (step.alternatives ?? Array.Empty<string>()).Select(b => Sanitize(b ?? "", 48)).Where(b => b.Length > 0).Take(4)) + ").";
            else if(kind == "inputaction" || kind == "inputbinding") expected = "Step expects input '" + Sanitize(step.property ?? step.target ?? "", 80) + "' to match the lesson's expected control '" + Sanitize(step.value ?? "", 48) + "'.";
            else expected = "Step expects the objective behavior for " + targetLabel + " to satisfy the lesson check.";
            string lower = detail.ToLowerInvariant();
            string hypothesis;
            if(lower.Contains("no matching scene object") || lower.Contains("object not found") || lower.Contains("not found"))
                hypothesis = "Most likely hypothesis (not proven): the target object is absent, renamed, or in a different scene; verify before editing.";
            else if(lower.Contains("more than one") || lower.Contains("multiple") || lower.Contains("duplicate"))
                hypothesis = "Most likely hypothesis (not proven): duplicate objects match this target name; confirm which object the lesson intends.";
            else if(kind == "component" || kind == "componentabsent")
                hypothesis = "Most likely hypothesis (not proven): the expected component or accepted alternative is missing, disabled, or attached to a different object.";
            else if(kind == "trigger") hypothesis = "Most likely hypothesis (not proven): the collider choice is missing or its Is Trigger state differs from the expected value.";
            else if(kind == "enabled" || kind == "componentenabled") hypothesis = "Most likely hypothesis (not proven): the component exists on another object or its enabled state differs from the expected value.";
            else if(kind == "property") hypothesis = "Most likely hypothesis (not proven): the serialized property value differs from the expected value or belongs to a different component instance.";
            else if(kind == "inputaction" || kind == "inputbinding" || kind == "inputcomposite") hypothesis = "Most likely hypothesis (not proven): the Input Action, action map, expected control type or composite binding is missing or differs from the lesson rule.";
            else if(kind == "position" || kind == "rotation" || kind == "scale") hypothesis = "Most likely hypothesis (not proven): the transform value, axis, or reference frame differs from the expected measurement.";
            else hypothesis = "Most likely hypothesis (not proven): one observable precondition differs from the step rule; inspect the expected control first.";
            string runtime = "";
            try { runtime = Sanitize((observedFailures ?? Array.Empty<string>()).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "", 180); } catch { }
            string basis = "Observed: check result and reported detail. Hypothesis: inferred likely cause to verify, not a proven diagnosis.";
            string nextCheck = "Inspect the relevant object and control, make one small reversible change, and re-run the lesson check.";
            var possibilities = new List<string> { "Observed: " + observed, "Expected: " + expected, "Hypothesis to verify: " + hypothesis };
            if(runtime.Length > 0) possibilities.Add("Runtime observation: " + runtime);
            return new FailureExplanation {
                available = true, kind = kind, summary = "Check failed. " + observed + " " + expected + " " + hypothesis,
                observed = observed, expected = expected, basis = basis, hypothesis = hypothesis, nextCheck = nextCheck,
                runtimeObservation = runtime, possibilities = possibilities.Take(MaxFailurePossibilities).ToArray(),
                limitations = new[] {
                    "Failure explanation distinguishes observed check detail from inferred hypotheses; it does not read or disclose hidden hints.",
                    "Hypotheses are advisory candidates to verify against the live scene, not proof of a defect or learner misunderstanding."
                },
                lines = new[] {
                    "failure.available=true", "failure.kind=" + kind, "failure.observed=" + observed, "failure.expected=" + expected,
                    "failure.hypothesis=" + hypothesis, "failure.basis=" + basis, "failure.nextCheck=" + nextCheck,
                    "failure.runtimeObservation=" + (runtime.Length > 0 ? runtime : "none")
                }
            };
        }

        public static LearningContract BuildLearningContract()
        {
            var contract = new LearningContract {
                summary = "Read-only learner-controlled teaching contract: explicit assistance preference, evidence-separated recommendations, hidden hints protected, no automatic progress or mastery claims.",
                principles = new[] {
                    "Learner controls assistance level and whether to accept any recommendation; the tutor never changes level or progress automatically.",
                    "Observed check detail, caller-reported history, durable attempts and mastery evidence stay distinct; hypotheses are labeled as unproven.",
                    "Implementation checks, completion, elapsed time and assisted practice never prove mastery; independent unaided evidence is required.",
                    "Setup checks, compiled/attached scripts, verified implementation, actual Play Mode runtime evidence and learner review confirmations stay separate; review confirmation is never gameplay proof.",
                    "A compiled script with empty lifecycle methods is a stub, not a verified implementation, and must not be marked complete from a confirmed review alone.",
                    "Hidden hint text is never disclosed by planning; only the learner-facing Hint control reveals it.",
                    "Valid alternatives come from the lesson's accepted solution set; one next step is offered at a time."
                },
                learnerControls = new[] {
                    "Keep the requested assistance level or explicitly request the bounded recommendation.",
                    "Use the Hint control to reveal hidden hints when desired.",
                    "Accept, defer or decline prerequisite and practice recommendations.",
                    "Ask for an unaided explanation or independent application before any mastery discussion.",
                    "Turn automatic progression off in Settings; review checkpoints always need learner confirmation."
                },
                limitations = new[] {
                    "Contract and plans are read-only advisory output; no lesson progress, scene, attempts or mastery store is mutated.",
                    "Reports are bounded and omit notes, learner identifiers, hidden hints, secrets and absolute paths.",
                    "No mastery verdict is inferred; recommendations are not grades or proof of understanding."
                }
            };
            contract.lines = new[] {
                "learningContract.schema=" + contract.schema,
                "learningContract.readOnly=true;learnerControlled=true;progressMutation=false;automaticAdvance=false",
                "learningContract.hiddenHintsProtected=true;rawHintDisclosed=false;independentEvidenceSeparated=true;checksNeverProveMastery=true",
                "learningContract.reviewConfirmationIsNotRuntimeProof=true;setupImplementationRuntimeKnowledgeSeparated=true;prerequisiteMustNotBeInferred=true;emptyScriptIsNotImplementation=true",
                "learningContract.evidenceBoundary=" + contract.evidenceBoundary,
                "learningContract.bounds=maxAssistanceLevel=" + contract.maxAssistanceLevel + ";maxAssistanceChange=" + contract.maxAssistanceChange +
                    ";maxHistory=" + contract.maxHistory + ";maxHistoryLength=" + contract.maxHistoryLength + ";maxAlternatives=" + contract.maxAlternatives,
                "learningContract.summary=" + contract.summary
            };
            return contract;
        }
    }
}
