#!/usr/bin/env node
// Offline contract tests for v1.40 reusable gameplay scenarios, state/event
// change assertions and regression-aware outcome evidence. No Unity Editor,
// network, learner data or input is touched.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
let passed = 0, failed = 0;
function assert(condition, message) { if (!condition) throw new Error(message || 'assertion failed'); }
function check(name, fn) {
  try { const detail = fn(); passed++; console.log('PASS ' + name + (detail ? ' :: ' + detail : '')); }
  catch (error) { failed++; console.log('FAIL ' + name + ' :: ' + (error && error.message ? error.message : String(error))); }
}
function read(relative) { return fs.readFileSync(path.join(root, relative), 'utf8'); }
function exists(relative) { return fs.existsSync(path.join(root, relative)); }
function includesAll(text, tokens, label) {
  for (const token of tokens) assert(text.includes(token), label + ' missing ' + token);
}

const scenariosSource = 'Assets/Editor/TutorStudy/TutorGameplayScenarios.cs';
const runtimeChecks = 'Assets/Editor/TutorStudy/RuntimeChecks.cs';
const verification = 'Assets/Editor/TutorStudy/TutorGameplayVerification.cs';
const gameplayTakes = 'Assets/Editor/TutorStudy/Actions/GameplayTakes.cs';
const fixtureTests = 'TutorTools/Verification/WithInput/TutorScenarioPlayTests.cs';
const editModeRegression = 'Assets/Editor/Tests/TutorV140GameplayScenarioRegression.cs';

check('scenario source defines bounded generic fixture scenarios without project gameplay hardcoding', () => {
  assert(exists(scenariosSource), 'missing ' + scenariosSource);
  const source = read(scenariosSource);
  includesAll(source, [
    'tutor-gameplay-scenarios-1', 'TutorScenarioFixture', 'interaction-inventory',
    'health-damage-heal', 'ui-toggle', 'gameplay-loop', 'propertyChange',
    'readOnly', 'requiresApproval', 'automaticReplay = false', 'progressMutation = false'
  ], scenariosSource);
  for (const forbidden of ['PlayerPrefs', 'System.IO', 'File.Write', 'UnityWebRequest', 'HttpClient'])
    assert(!source.includes(forbidden), scenariosSource + ' must not write or access external state: ' + forbidden);
  return '4 isolated scenario definitions';
});

check('runtime state/event change assertions reuse serialized-property snapshots', () => {
  const source = read(runtimeChecks);
  includesAll(source, [
    'propertyChange', 'PropertyBaseline', 'SequencePropertyBaseline',
    'PropertyBaselineKey', 'TryCaptureProperty', 'changed', 'unchanged'
  ], runtimeChecks);
  const takes = read(gameplayTakes);
  includesAll(takes, ['propertyBaseline', 'phasePropertyBaseline', 'CapturePhaseProperties',
    'PropertyBaseline =', 'SequencePropertyBaseline ='], gameplayTakes);
  return 'phase and sequence baselines';
});

check('outcomes retain bounded check/measurement evidence and regression comparison detects named drift', () => {
  const source = read(verification);
  includesAll(source, [
    'checkEvidence', 'measurementEvidence', 'missingAssertions', 'baselineId',
    'baselineCompatible', 'checkRegressions', 'checkImprovements',
    'measurementRegressions', 'MaxEvidenceChecks', 'MaxEvidenceMeasurements'
  ], verification);
  return 'bounded labels and deltas';
});

check('fixture harness defines isolated generic content with no save, file or network writes', () => {
  assert(exists(fixtureTests), 'missing ' + fixtureTests);
  const source = read(fixtureTests);
  includesAll(source, [
    'class TutorScenarioFixture', 'PlayerInput', 'Interact', 'Damage', 'Heal', 'ToggleUi',
    'interactionCount', 'inventoryCount', 'health', 'uiVisible',
    'ScenarioPlansAreDeterministicReadOnlyAndPrerequisiteAware',
    'ApprovedGameplayLoopScenarioExecutesChangesStateRestoresAndDoesNotReplay'
  ], fixtureTests);
  for (const forbidden of ['PlayerPrefs', 'System.IO', 'File.Write', 'UnityWebRequest', 'HttpClient', 'Directory.Create'])
    assert(!source.includes(forbidden), fixtureTests + ' must stay isolated: ' + forbidden);
  return 'generic fixture component and PlayMode execution tests';
});

check('standalone harness copies and executes the scenario fixture suite', () => {
  const verify = read('TutorTools/verify-standalone.mjs');
  includesAll(verify, ['TutorScenarioPlayTests.cs', 'TutorInputPlayTests.cs'], 'verify-standalone.mjs');
  const acceptance = read('TutorTools/verify-acceptance.mjs');
  includesAll(acceptance, ['TutorTools/test-gameplay-scenarios.mjs'], 'verify-acceptance.mjs');
  return 'copied into disposable WithInput project';
});

check('execution retains explicit approval, cancellation and single-consumption handoff', () => {
  const bridge = read('Assets/Editor/TutorStudy/LocalBridge.cs');
  includesAll(bridge, ['if(!q.approved)', 'if(!VirtualInput.Available)', 'activeInputId = null;'], 'LocalBridge.cs');
  const mcp = read('TutorTools/tutor-mcp.mjs');
  includesAll(mcp, ["if (a.approved !== true)", "action: op === 'sequence' ? 'input.sequence' : 'input.start'"], 'tutor-mcp.mjs');
  const takes = read(gameplayTakes);
  includesAll(takes, ['Explicit approval required for virtual input.', 'FinishSequence("CANCELLED"'],
    'GameplayTakes.cs');
  return 'no replay or implicit approval';
});

check('v1.40 regression tests and documentation explain scenarios, evidence and limits', () => {
  assert(exists(editModeRegression), 'missing ' + editModeRegression);
  const tests = read(editModeRegression);
  includesAll(tests, ['PropertyChange', 'Scenario', 'MissingAssertion', 'Evidence', 'Compare',
    'Baseline'], editModeRegression);
  const docs = read('docs/tutor-gameplay-verification.md');
  includesAll(docs, ['TutorGameplayScenarios', 'tutor-gameplay-scenarios-1', 'interaction-inventory',
    'health-damage-heal', 'ui-toggle', 'gameplay-loop', 'propertyChange', 'propertyBaseline',
    'checkEvidence', 'missingAssertions', 'checkRegressions', 'baselineId'], 'gameplay docs');
  const fixtureReadme = read('TutorTools/Verification/README.md');
  includesAll(fixtureReadme, ['TutorScenarioPlayTests', 'TutorScenarioFixture', 'TutorGameplayScenarios',
    'test-gameplay-scenarios.mjs'], 'Verification README');
  const inputDocs = read('docs/tutor-input-verification.md');
  includesAll(inputDocs, ['propertyChange', 'propertyBaseline', 'phasePropertyBaseline'], 'input docs');
  return 'documented evidence and limitations';
});

console.log(`${passed}/${passed + failed} gameplay scenario offline checks passed`);
process.exit(failed === 0 ? 0 : 1);
