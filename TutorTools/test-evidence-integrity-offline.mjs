import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');
let passed = 0, failed = 0;
function check(name, fn) {
  try { const detail = fn(); passed++; console.log('PASS ' + name + (detail ? ' (' + detail + ')' : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ': ' + (e && e.message || e)); }
}
function need(condition, message) { if (!condition) throw new Error(message); }

const evidence = read('Assets/Editor/TutorStudy/TutorLessonEvidence.cs');
const teaching = read('Assets/Editor/TutorStudy/TutorTeaching.cs');
const guide = read('Assets/Editor/TutorStudy/TutorLessonGuide.cs');
const panel = read('Assets/Editor/TutorStudy/TutorLearningPanel.cs');
const adaptive = read('Assets/Editor/TutorStudy/TutorAdaptiveTeaching.cs');
const policy = read('Assets/Editor/TutorStudy/TutorAdaptivePolicy.cs');
const bridge = read('Assets/Editor/TutorStudy/LocalBridge.cs');
const automation = read('Assets/Editor/TutorStudy/TutorAutomation.cs');
const lessons = read('Assets/Editor/TutorStudy/Lessons.cs');
const flow = read('Assets/Editor/TutorStudy/TutorLessonFlow.cs');
const tests = read('Assets/Editor/Tests/TutorV141TeachingEvidenceRegression.cs');
const uiTests = read('Assets/Editor/Tests/TutorV141UiRegression.cs');
const evidenceDoc = read('docs/tutor-lesson-evidence.md');
const guideDoc = read('docs/tutor-teaching-guide.md');

check('evidence model separates setup, implementation stub, runtime and review attestation', () => {
  need(evidence.includes('tutor-lesson-evidence-state-1') && evidence.includes('tutor-runtime-evidence-1'), 'schemas missing');
  need(evidence.includes('review confirmation is never gameplay proof'), 'boundary missing');
  need(evidence.includes('Empty lifecycle methods compile but do not implement behavior'), 'stub summary missing');
  need(evidence.includes('implementationEvidence = allVerified ? "verified" : anyStub ? "stub" : "not-verified"'), 'stub classification missing');
  need(evidence.includes('evidence.runtimeVerified = false') && evidence.includes('evidence.runtimeEvidence = "verified"'), 'runtime gating missing');
  need(evidence.includes('MaxRecords = 64') && evidence.includes('MaxChecks = 16'), 'bounded store missing');
  need(evidence.includes('StorePathOverride') && evidence.includes('TutorRuntimeEvidence-'), 'per-profile store path missing');
  return 'schemas, stub and runtime gates present';
});

check('assessment reports evidence-pending instead of unconditional completion', () => {
  need(teaching.includes('stepsComplete = progress.index >= total') && teaching.includes('evidence = TutorLessonEvidence.Assess(pack, progress)'), 'assess wiring missing');
  need(teaching.includes('complete = stepsComplete && evidence.verified'), 'completion must require verified evidence');
  need(teaching.includes('evidence-pending'), 'evidence-pending status missing');
  need(teaching.includes('evidenceBoundary') && teaching.includes('evidenceSummary') && teaching.includes('missingEvidence'), 'assessment fields missing');
  need(teaching.includes('implementation-guidance-missing') && teaching.includes('runtime-verification-missing') && teaching.includes('explanation-checkpoint-missing'), 'authoring advisories missing');
  need(teaching.includes('authoringAdvisory=true;blocking=false') && teaching.includes('hintsRedacted=true'), 'advisory items missing');
  return 'assess and advisories wired';
});

check('learning view, adaptive plans and learning contract expose separated labels', () => {
  need(panel.includes('Stub or empty implementation (needs work)') && panel.includes('not gameplay or mastery proof'), 'evidence labels missing');
  need(panel.includes('evidence-pending') && panel.includes('implementationEvidence') && panel.includes('runtimeEvidence'), 'view evidence fields missing');
  need(adaptive.includes('lessonEvidence') && adaptive.includes('implementation-evidence-required') && adaptive.includes('runtime-evidence-required'), 'plan evidence classification missing');
  need(adaptive.includes('review confirmation is not gameplay proof') || adaptive.includes('review confirmation is not implementation/runtime proof'), 'plan review boundary missing');
  need(policy.includes('reviewConfirmationIsNotRuntimeProof') && policy.includes('emptyScriptIsNotImplementation'), 'contract additive flags missing');
  return 'labels, plan classification and contract present';
});

check('runtime evidence hooks are wired for runtime.assert and verify.run', () => {
  need(bridge.includes('RecordRuntimeForActiveLesson(q.action, r.status, r.checks, q.lesson)'), 'runtime.assert hook missing');
  need(bridge.includes('action == "verify.run" || action == "runtime.assert"') && bridge.includes('TutorLessonEvidence.RecordRuntimeForActiveLesson(action, status, checks, null)'), 'automation hook missing');
  need(automation.includes('string action = driver.action;') && automation.includes('CompleteAutomation(id, status, detail, checks, trusted, trustedClientId, action)'), 'automation action forwarding missing');
  return 'runtime hooks present';
});

check('representative PlayerMovement lesson teaches concrete implementation and keeps runtime proof boundary', () => {
  need(guide.includes('Implement the behavior inside the class: in Update, read the Move input as a Vector2'), 'implementation step guidance missing');
  need(guide.includes('empty lifecycle methods compile but do nothing'), 'stub warning missing');
  need(guide.includes('learner attestation, not gameplay proof'), 'review boundary missing');
  const start = guide.indexOf('PlayerMovement(');
  const end = guide.indexOf('static string[] DerivedHowTo', start + 10);
  const slice = guide.slice(start, end < 0 ? guide.length : end);
  need(slice.includes('kind="scriptAsset"') && slice.includes('reviewCheckpoint'), 'representative lesson steps missing');
  return 'guide updated';
});

check('auto-advance capture is exception-safe and transient failures retry without stopping tick', () => {
  const captureStart = lessons.indexOf('public static bool TryCaptureFlowObservation');
  const captureEnd = lessons.indexOf('private static string PackHash', captureStart);
  const capture = lessons.slice(captureStart, captureEnd);
  need(capture.includes('try{') && capture.includes('EvaluateWithPrerequisites') && capture.includes('BuildLessonControlState') && capture.includes('}catch{'), 'TryCaptureFlowObservation not fully guarded');
  need(flow.includes('transient capture failure') && flow.includes('nextTickAt=now+TickIdleSeconds;'), 'TickAt retry missing');
  need(!flow.slice(flow.indexOf('static void TickAt'), flow.indexOf('static bool CommitPending')).includes('ResetInactive()'), 'TickAt must not deactivate view on transient capture failure');
  need(flow.includes('state=viewActive?"idle":"inactive"'), 'honest reload state missing');
  return 'exception boundary and retry semantics verified';
});

check('regression tests cover owner bug, valid implementation, manual lessons and UI reload behavior', () => {
  for (const name of ['SourceInspectionDistinguishesEmptyStubsFromExecutableMethodBodies', 'EmptyAttachedMovementScriptAndConfirmedReviewDoNotCompleteGameplayLesson', 'ValidImplementationNeedsSeparateRuntimeEvidenceBeforeGameplayLessonCompletes', 'ManualNonGameplayLessonsCompleteWithoutRuntimeOrScriptRequirements', 'AuthoringAuditAdvisoriesPreservePortableFlexibleFormatsAndTeachImplementation', 'RuntimeEvidenceStoreIsPersistentReadOnlyBoundedAndPerProfile', 'ReloadAndTransientCaptureFailuresDoNotStallScriptStepAutoAdvance'])
    need(tests.includes(name), 'missing test ' + name);
  need(tests.includes('V141EmptyMovement') && tests.includes('V141ValidMovement') && tests.includes('RequestReviewCheckpointConfirmation') && tests.includes('ConfirmPendingReview'), 'fixture or review confirmation flow missing');
  need(uiTests.includes('progressViewActive=false') && uiTests.includes('progressState=inactive'), 'UI reload state test not updated');
  need(evidenceDoc.includes('evidence-pending') && evidenceDoc.includes('review confirmation') && guideDoc.includes('teaching-guide'), 'documentation missing');
  return 'regressions and docs present';
});

check('package allowlist and release metadata include v1.41 evidence source and docs', () => {
  const pkg = read('TutorTools/package.mjs');
  need(/version:'1\.41\.0'/.test(pkg), 'package version not 1.41.0');
  need(pkg.includes("'TutorTeaching.cs','TutorLessonEvidence.cs'"), 'TutorLessonEvidence missing from package allowlist');
  need(pkg.includes('# Tutor Study 1.41.0') && pkg.includes('## v1.41.0 private integration release'), 'README release section missing');
  need(read('TutorTools/tutor-mcp.mjs').includes("const VERSION = '1.41.0';"), 'MCP version not 1.41.0');
  need(read('CHANGELOG.md').includes('## v1.41.0 -'), 'changelog entry missing');
  need(read('TutorTools/release-audit.mjs').includes('tutor-lesson-evidence.md') && read('TutorTools/release-audit.mjs').includes('tutor-teaching-guide.md'), 'release docs list missing entries');
  return 'package, MCP, changelog and release audit wired';
});

console.log('EVIDENCE_INTEGRITY_TESTS passed=' + passed + ' failed=' + failed);
if (failed) process.exit(1);
