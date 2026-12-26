#!/usr/bin/env node
// Offline tests for the v1.37 dedicated-MCP Play Mode acceptance harness.
// No Unity Editor is launched, no shared project/sandbox is touched and no
// network or OS input capture is used. Covers classification, timeouts,
// controls, result verification, negative cases (EditMode/empty evidence/
// cleanup), physical observation opt-in guards and real MCP/bridge offline
// transport against a fake bridge responder.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import {
  sha256Hex, redactSecret, containsSecret, sanitizeForEvidence, withTimeout, isTimeoutError, classifyTimeout,
  classifyResponse, classifyMcpResult, parseMcpResult,
  validateInputPhasesBounds, validateInputRequestControls, validateTaskControls,
  verifyInputSequenceResult, verifyCancellationResult, verifyRuntimeAssertResult,
  verifyStatusResult, verifyTaskResult, verifyPhysicalObservationResult,
  verifyFixtureResultText, summarizeAcceptanceRun
} from './mcp-playmode-core.mjs';
import { validateOptInOptions, evaluateObservationOutcome, buildEvidenceRecord } from './verify-physical-observation.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-mcp-playmode-offline-'));
let passed = 0, failed = 0;
const spawned = [];

async function check(name, fn) {
  try {
    const value = await fn();
    if (value === false) throw new Error('assertion returned false');
    passed++;
    console.log('PASS ' + name + (typeof value === 'string' ? ' :: ' + value : ''));
  } catch (error) {
    failed++;
    console.log('FAIL ' + name + ' :: ' + (error && error.stack ? error.stack.split('\n').slice(0, 3).join(' | ') : error));
  }
}
function assert(cond, message) { if (!cond) throw new Error(message || 'assertion failed'); }
function clone(value) { return JSON.parse(JSON.stringify(value)); }
function sleep(ms) { return new Promise(resolve => setTimeout(resolve, ms)); }
function writeJson(file, value) { fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, JSON.stringify(value, null, 2) + '\n'); }
function futureUtc() { return '2026-01-01T00:00:00.0000000Z'; }

const CLIENT = 'client-a';
const CLIENT_HASH = sha256Hex(CLIENT);
const FULL_CLEANUP = () => ({ overall: 'full', items: [
  { name: 'virtualDevices', restored: true, status: 'restored', detail: 'ok' },
  { name: 'independentRestoration', restored: true, status: 'restored', detail: 'ok' }
]});

function goodInputResponse() {
  return {
    id: 'a'.repeat(32), status: 'OK', detail: 'ok', playing: true, supported: true, busy: false,
    trusted: true, trustedClientHash: CLIENT_HASH, protocolVersion: 'tutor-study-bridge-2',
    cleanup: FULL_CLEANUP(),
    checks: [{ label: 'Player moved', passed: true, kind: 'movement', target: 'Player', detail: 'Verified - moved' }],
    evidence: {
      schema: 'tutor-evidence-1', action: 'input.sequence', status: 'OK', bounded: true,
      phases: [{ index: 1, label: 'keyboard', input: 'keys=W', closed: true, before: ['Player;position=(0,0,0)'], after: ['Player;position=(0,0,1)'] }],
      checks: [{ label: 'Player moved', passed: true, kind: 'movement', category: 'movement' }],
      prerequisites: [{ name: 'playmode', required: true, satisfied: true }, { name: 'trusted-request', required: true, satisfied: true }],
      blockedDependents: []
    }
  };
}
function goodRuntimeResponse() {
  return {
    id: 'b'.repeat(32), status: 'OK', detail: '2/2 runtime checks passed', playing: true,
    trusted: true, trustedClientHash: CLIENT_HASH, protocolVersion: 'tutor-study-bridge-2',
    cleanup: FULL_CLEANUP(),
    checks: [{ label: 'Player exists', passed: true, kind: 'exists' }, { label: 'Player active', passed: true, kind: 'active' }],
    evidence: {
      schema: 'tutor-evidence-1', action: 'runtime.assert', status: 'OK', bounded: true,
      checks: [{ label: 'Player exists', passed: true, kind: 'exists' }, { label: 'Player active', passed: true, kind: 'active' }],
      prerequisites: [{ name: 'playmode', required: true, satisfied: true }], blockedDependents: [], phases: []
    }
  };
}
function goodStatusResponse() {
  return {
    id: 'c'.repeat(32), status: 'OK', detail: 'Idle', playing: true, supported: true, busy: false,
    trusted: true, trustedClientHash: CLIENT_HASH, protocolVersion: 'tutor-study-bridge-2',
    capabilities: ['input.sequence', 'input.status', 'input.cancel', 'input.observe'], cleanup: FULL_CLEANUP()
  };
}
function goodPhysicalResponse() {
  return {
    status: 'OK', detail: 'completed', playing: true, trusted: true, trustedClientHash: CLIENT_HASH,
    protocolVersion: 'tutor-study-bridge-2',
    cleanup: { overall: 'full', items: [
      { name: 'observationSession', restored: true }, { name: 'backgroundCapture', restored: true },
      { name: 'virtualDevices', restored: true }, { name: 'independentRestoration', restored: true }
    ]},
    checks: [],
    physical: {
      schema: 'tutor-physical-input-1', version: 'test', status: 'OK', detail: 'completed', stopReason: 'completed',
      approved: true, focusedOnly: true, backgroundCapture: false, activeOnlyWhileFocused: true,
      virtualDevicesExcluded: true, hardwareIdentityVerified: false, progressMutation: false, bounded: true,
      requestedDurationSeconds: 1, observedDurationSeconds: 1, sampleCount: 2, maxSamples: 64,
      deviceCount: 1, maxDevices: 8, devices: ['Gamepad#1'],
      samples: ['0.00s|gamepad(pressed=none)', '0.20s|gamepad(pressed=South)'],
      limitations: ['Focused-only observation; hardware identity is not verified.']
    }
  };
}

async function coreTests() {
  await check('classification distinguishes OK/FAIL/ERROR/blocked/unsupported/cancelled/nonterminal/malformed', () => {
    assert(classifyResponse({ status: 'OK', detail: 'ok' }).outcome === 'ok');
    assert(classifyResponse({ status: 'FAIL', detail: 'no' }).outcome === 'failed');
    assert(classifyResponse({ status: 'ERROR', errorCode: 'SCOPE_REQUIRED' }).outcome === 'blocked');
    assert(classifyResponse({ status: 'ERROR', errorCode: 'APPROVAL_REQUIRED' }).outcome === 'blocked');
    assert(classifyResponse({ status: 'ERROR', errorCode: 'AUTH_FAILED' }).outcome === 'blocked');
    assert(classifyResponse({ status: 'ERROR', errorCode: 'COLLABORATION_BLOCKED' }).outcome === 'blocked');
    assert(classifyResponse({ status: 'ERROR', detail: 'Play mode required' }).outcome === 'blocked');
    assert(classifyResponse({ status: 'ERROR', detail: 'boom' }).outcome === 'error');
    assert(classifyResponse({ status: 'UNSUPPORTED' }).outcome === 'unsupported');
    assert(classifyResponse({ status: 'CANCELLED' }).outcome === 'cancelled');
    assert(classifyResponse({ status: 'RUNNING' }).outcome === 'in-progress');
    assert(classifyResponse({ state: 'timeout' }).outcome === 'timeout');
    assert(classifyResponse({ deliveryState: 'pending', status: 'OK' }).outcome === 'in-progress');
    assert(classifyResponse({ deliveryState: 'conflict', status: 'ERROR' }).outcome === 'conflict');
    assert(classifyResponse({ protocolVersion: 'old', status: 'OK' }).outcome === 'protocol-incompatible');
    assert(classifyResponse(null).outcome === 'no-response');
    assert(classifyResponse('text').outcome === 'malformed');
    assert(classifyResponse({ status: 'WEIRD' }).outcome === 'unclassified');
    return '18 classifications';
  });

  await check('MCP result classification handles client-side rejections, malformed JSON and structured errors', () => {
    assert(classifyMcpResult({ isError: true, content: [{ text: 'Virtual input sequence requires explicit learner approved=true; ask the learner first.' }] }).outcome === 'control-rejected');
    assert(classifyMcpResult({ isError: true, content: [{ text: 'Unknown input key Foo' }] }).outcome === 'invalid-request');
    assert(classifyMcpResult({ isError: false, content: [{ text: 'not json' }] }).outcome === 'malformed');
    assert(classifyMcpResult({ isError: true, content: [{ text: JSON.stringify({ status: 'ERROR', detail: 'Play mode required' }) }] }).outcome === 'blocked');
    assert(classifyMcpResult({ isError: true, content: [{ text: 'Bridge returned no JSON response. NO_ACTIVE_EDITOR' }] }).outcome === 'no-response');
    assert(parseMcpResult({ content: [{ text: '{"a":1}' }] }).parsed.a === 1);
    return 'control-rejected/invalid/malformed/blocked/no-response';
  });

  await check('timeout helper resolves fast work and rejects slow work with ETIMEDOUT classification', async () => {
    const fast = await withTimeout(Promise.resolve('ok'), 500, 'fast');
    assert(fast === 'ok');
    let timeoutError = null;
    try { await withTimeout(new Promise(resolve => setTimeout(() => resolve('late'), 250)), 30, 'slow'); }
    catch (e) { timeoutError = e; }
    assert(timeoutError && isTimeoutError(timeoutError), 'slow operation should time out');
    assert(classifyTimeout(timeoutError).outcome === 'timeout');
    assert(classifyTimeout(new Error('other')).outcome === 'no-response');
    return 'fast resolved; slow timed out';
  });

  await check('real bridge timeout without responder classifies as timeout (offline, 1s)', () => {
    const root = fs.mkdtempSync(path.join(tempRoot, 'timeout-'));
    const project = path.join(root, 'project');
    const library = path.join(project, 'Library', 'TutorStudy');
    fs.mkdirSync(library, { recursive: true });
    writeJson(path.join(library, 'bridge.json'), {
      protocolVersion: 'tutor-study-bridge-2', schema: 'tutor-study-bridge-1', packageName: 'com.tutorstudy.editor',
      version: 'offline', projectPath: project, projectName: 'timeout', state: 'ready',
      heartbeatUnix: Math.floor(Date.now() / 1000), editorPid: process.pid, editorId: 'offline-timeout',
      requestDirectory: library, capabilities: ['input.status'], pendingRequests: [], readsEnabled: true, actionsEnabled: true
    });
    const r = spawnSync(process.execPath, [path.join(here, 'bridge.mjs'), 'send', '--json', '{"action":"input.status"}', '--project', project, '--anonymous', '--timeout', '1', '--json'], { encoding: 'utf8', timeout: 10000, env: { ...process.env, UNITYTUTOR_REGISTRY: path.join(root, 'registry') } });
    assert(r.status === 2, 'timeout send should exit 2: ' + r.status + ' ' + r.stdout + r.stderr);
    const payload = JSON.parse(r.stdout);
    assert(payload.state === 'no-response', JSON.stringify(payload));
    const timeoutClass = classifyResponse(payload);
    assert(timeoutClass.outcome === 'no-response' && timeoutClass.terminal === false);
    assert(classifyResponse({ state: 'timeout' }).outcome === 'timeout');
    return 'bridge no-response after 1s; timeout state classified separately';
  });

  await check('input request control validation enforces approval and bounds', () => {
    const ok = validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.5, keys: ['W'], dx: 10, buttons: ['left'], gamepadButtons: ['south'], leftStickY: 1, touches: [{ id: 1, x: 0.5, y: 0.5 }] }] });
    assert(ok.ok, ok.issues.join('; '));
    assert(!validateInputRequestControls({ operation: 'sequence', approved: false, phases: [{ duration: 0.5 }] }).ok);
    assert(!validateInputRequestControls({ operation: 'observe', approved: false, durationSeconds: 1 }).ok);
    assert(!validateInputRequestControls({ operation: 'observe', approved: true, durationSeconds: 0.05 }).ok);
    assert(!validateInputRequestControls({ operation: 'observe', approved: true, durationSeconds: 10.1 }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.01 }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 5 }, { duration: 5 }, { duration: 5 }, { duration: 5 }, { duration: 5 }, { duration: 1 }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, keys: [''] }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, buttons: ['left', 'left'] }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, buttons: ['side'] }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, gamepadButtons: ['triangle'] }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, leftStickX: 1.5 }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, touches: [{ id: 1, x: 0.5, y: 0.5 }, { id: 1, x: 0.2, y: 0.2 }] }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, touches: [{ id: 1, x: 2, y: 0.5 }] }] }).ok);
    assert(!validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.2, assertions: new Array(101).fill({}) }] }).ok);
    assert(!validateInputPhasesBounds(new Array(65).fill({ duration: 0.1 })).ok);
    assert(validateInputPhasesBounds([{ duration: 0.05 }, { duration: 5 }]).ok);
    assert(validateInputRequestControls({ operation: 'status' }).ok);
    assert(validateInputRequestControls({ operation: 'cancel' }).ok);
    return 'approval/bounds/keys/buttons/gamepad/touch/assertions verified';
  });

  await check('task control validation enforces approval, capability subset and TTL bounds', () => {
    assert(validateTaskControls({ operation: 'begin', approved: true, capabilities: ['playmode', 'input'], ttlSeconds: 300 }).ok);
    assert(validateTaskControls({ operation: 'end', approved: true }).ok);
    assert(!validateTaskControls({ operation: 'begin', approved: false, capabilities: ['playmode'], ttlSeconds: 300 }).ok);
    assert(!validateTaskControls({ operation: 'begin', approved: true, capabilities: [], ttlSeconds: 300 }).ok);
    assert(!validateTaskControls({ operation: 'begin', approved: true, capabilities: ['edit'], ttlSeconds: 300 }).ok);
    assert(!validateTaskControls({ operation: 'begin', approved: true, capabilities: ['playmode', 'playmode'], ttlSeconds: 300 }).ok);
    assert(!validateTaskControls({ operation: 'begin', approved: true, capabilities: ['playmode'], ttlSeconds: 0 }).ok);
    assert(!validateTaskControls({ operation: 'begin', approved: true, capabilities: ['playmode'], ttlSeconds: 3601 }).ok);
    assert(!validateTaskControls({ operation: 'bogus', approved: true }).ok);
    return 'begin/end controls verified';
  });

  await check('valid input sequence evidence passes with full Play Mode/checks/cleanup/trust proof', () => {
    const v = verifyInputSequenceResult(goodInputResponse(), { expectedAction: 'input.sequence', expectedPhaseCount: 1, expectedInputs: ['keys=W'], requireTrusted: true, trustedClientHash: CLIENT_HASH });
    assert(v.pass, v.issues.join('; '));
    assert(v.outcome === 'passed');
    return v.summary.phaseCount + ' phase, ' + v.summary.checkCount + ' check';
  });

  await check('EditMode response never passes (playing=false, missing playing, unsatisfied playmode prerequisite)', () => {
    const edit = goodInputResponse(); edit.playing = false;
    assert(!verifyInputSequenceResult(edit, {}).pass, 'playing=false must fail even with valid evidence');
    const missing = goodInputResponse(); delete missing.playing;
    assert(!verifyInputSequenceResult(missing, {}).pass, 'missing playing must fail');
    const prereq = goodInputResponse(); prereq.evidence.prerequisites[0].satisfied = false;
    const v = verifyInputSequenceResult(prereq, {});
    assert(!v.pass && v.issues.some(i => /prerequisite playmode|Play mode prerequisite/i.test(i)), v.issues.join(';'));
    return 'EditMode/spoof rejected';
  });

  await check('empty evidence, missing evidence, zero checks and failed checks never pass', () => {
    const empty = goodInputResponse(); empty.evidence.phases = []; empty.evidence.checks = []; empty.checks = [];
    const v1 = verifyInputSequenceResult(empty, {});
    assert(!v1.pass && v1.issues.some(i => /phases are missing or empty/.test(i)) && v1.issues.some(i => /checks are missing or empty/.test(i)), v1.issues.join(';'));
    const noEv = goodInputResponse(); delete noEv.evidence;
    assert(!verifyInputSequenceResult(noEv, {}).pass);
    const noChecks = goodInputResponse(); noChecks.checks = []; noChecks.evidence.checks = [];
    assert(!verifyInputSequenceResult(noChecks, {}).pass);
    const failed = goodInputResponse(); failed.checks[0].passed = false;
    assert(!verifyInputSequenceResult(failed, {}).pass);
    const evFailed = goodInputResponse(); evFailed.evidence.checks[0].passed = false;
    assert(!verifyInputSequenceResult(evFailed, {}).pass);
    const mismatch = goodInputResponse(); mismatch.evidence.checks.push({ label: 'extra', passed: true });
    assert(!verifyInputSequenceResult(mismatch, {}).pass);
    return 'empty/missing/zero/failed/mismatched rejected';
  });

  await check('unclosed phases, wrong phase count, missing sanitized input and wrong action/schema/bounds reject', () => {
    const open = goodInputResponse(); open.evidence.phases[0].closed = false;
    assert(!verifyInputSequenceResult(open, {}).pass);
    const count = verifyInputSequenceResult(goodInputResponse(), { expectedPhaseCount: 2 });
    assert(!count.pass && count.issues.some(i => /phase count/.test(i)), count.issues.join(';'));
    const input = goodInputResponse(); input.evidence.phases[0].input = '';
    assert(!verifyInputSequenceResult(input, {}).pass);
    const expected = verifyInputSequenceResult(goodInputResponse(), { expectedInputs: ['keys=Z'] });
    assert(!expected.pass);
    const schema = goodInputResponse(); schema.evidence.schema = 'other';
    assert(!verifyInputSequenceResult(schema, {}).pass);
    const action = goodInputResponse(); action.evidence.action = 'runtime.assert';
    assert(!verifyInputSequenceResult(action, {}).pass);
    const unbounded = goodInputResponse(); unbounded.evidence.bounded = false;
    assert(!verifyInputSequenceResult(unbounded, {}).pass);
    const blocked = goodInputResponse(); blocked.evidence.blockedDependents = [{ label: 'x' }];
    assert(!verifyInputSequenceResult(blocked, {}).pass);
    const evStatus = goodInputResponse(); evStatus.evidence.status = 'FAIL';
    assert(!verifyInputSequenceResult(evStatus, {}).pass);
    return 'phase/evidence envelope negatives rejected';
  });

  await check('cleanup partial/failed/missing/items/busy and trust/hash/protocol mismatches reject', () => {
    const partial = goodInputResponse(); partial.cleanup.overall = 'partial';
    assert(!verifyInputSequenceResult(partial, {}).pass);
    const failedItem = goodInputResponse(); failedItem.cleanup.items[0].restored = false;
    assert(!verifyInputSequenceResult(failedItem, {}).pass);
    const missing = goodInputResponse(); delete missing.cleanup;
    assert(!verifyInputSequenceResult(missing, {}).pass);
    const emptyItems = goodInputResponse(); emptyItems.cleanup.items = [];
    assert(!verifyInputSequenceResult(emptyItems, {}).pass);
    const missingName = goodInputResponse(); missingName.cleanup.items = missingName.cleanup.items.filter(i => i.name !== 'independentRestoration');
    assert(!verifyInputSequenceResult(missingName, {}).pass);
    const busy = goodInputResponse(); busy.busy = true;
    assert(!verifyInputSequenceResult(busy, {}).pass);
    const untrusted = goodInputResponse(); untrusted.trusted = false;
    assert(!verifyInputSequenceResult(untrusted, {}).pass);
    const wrongHash = verifyInputSequenceResult(goodInputResponse(), { trustedClientHash: sha256Hex('other') });
    assert(!wrongHash.pass);
    const protocol = goodInputResponse(); protocol.protocolVersion = 'tutor-study-bridge-1';
    assert(!verifyInputSequenceResult(protocol, {}).pass);
    const cancelled = goodInputResponse(); cancelled.status = 'CANCELLED';
    assert(!verifyInputSequenceResult(cancelled, {}).pass);
    const error = goodInputResponse(); error.status = 'ERROR'; error.errorCode = 'SCOPE_REQUIRED';
    assert(!verifyInputSequenceResult(error, {}).pass);
    return 'cleanup/trust/status negatives rejected';
  });

  await check('cancellation verification requires CANCELLED final response, OK cancel, full cleanup and Play Mode', () => {
    const final = goodInputResponse();
    final.status = 'CANCELLED'; final.detail = 'Cancelled';
    final.evidence.status = 'CANCELLED';
    final.evidence.phases = [{ index: 1, label: 'long', input: 'keys=W', closed: true, before: [], after: [] }];
    const cancel = { status: 'OK', detail: 'Cancelled' };
    const v = verifyCancellationResult(final, cancel, { expectedAction: 'input.sequence', trustedClientHash: CLIENT_HASH });
    assert(v.pass, v.issues.join('; '));
    assert(v.outcome === 'cancelled-cleanup-verified');
    const notCancelled = goodInputResponse();
    assert(!verifyCancellationResult(notCancelled, cancel, {}).pass);
    const cancelDenied = verifyCancellationResult(final, { status: 'ERROR', errorCode: 'SCOPE_REQUIRED' }, {});
    assert(!cancelDenied.pass);
    const partial = clone(final); partial.cleanup.overall = 'partial';
    assert(!verifyCancellationResult(partial, cancel, {}).pass);
    const open = clone(final); open.evidence.phases[0].closed = false;
    assert(!verifyCancellationResult(open, cancel, {}).pass);
    const edit = clone(final); edit.playing = false;
    assert(!verifyCancellationResult(edit, cancel, {}).pass);
    return 'cancelled cleanup verified';
  });

  await check('runtime.assert verification requires Play Mode, non-empty passing checks and matching detail/evidence', () => {
    const v = verifyRuntimeAssertResult(goodRuntimeResponse(), { expectedCheckCount: 2, trustedClientHash: CLIENT_HASH });
    assert(v.pass, v.issues.join('; '));
    const edit = goodRuntimeResponse(); edit.playing = false;
    assert(!verifyRuntimeAssertResult(edit, {}).pass);
    const zero = goodRuntimeResponse(); zero.checks = []; zero.evidence.checks = []; zero.detail = '0/0 runtime checks passed';
    const zv = verifyRuntimeAssertResult(zero, {});
    assert(!zv.pass && zv.issues.some(i => /zero checks/.test(i)), zv.issues.join(';'));
    const failed = goodRuntimeResponse(); failed.checks[0].passed = false; failed.status = 'FAIL'; failed.detail = '1/2 runtime checks passed';
    assert(!verifyRuntimeAssertResult(failed, {}).pass);
    const wrongDetail = goodRuntimeResponse(); wrongDetail.detail = '1/2 runtime checks passed';
    assert(!verifyRuntimeAssertResult(wrongDetail, {}).pass);
    const noEv = goodRuntimeResponse(); delete noEv.evidence;
    assert(!verifyRuntimeAssertResult(noEv, {}).pass);
    const blocked = { status: 'ERROR', detail: 'Play mode required', playing: false };
    const bv = verifyRuntimeAssertResult(blocked, {});
    assert(!bv.pass && bv.outcome === 'blocked', JSON.stringify(bv));
    const countMismatch = verifyRuntimeAssertResult(goodRuntimeResponse(), { expectedCheckCount: 3 });
    assert(!countMismatch.pass);
    return 'runtime assert positives/negatives verified';
  });

  await check('status and task verification enforce trust, hash, Play Mode, capabilities and bounded scopes', () => {
    assert(verifyStatusResult(goodStatusResponse(), { expectPlaying: true, trustedClientHash: CLIENT_HASH, requiredCapabilities: ['input.sequence', 'input.status', 'input.cancel', 'input.observe'] }).pass);
    const edit = goodStatusResponse(); edit.playing = false;
    assert(!verifyStatusResult(edit, { expectPlaying: true }).pass);
    const busy = goodStatusResponse(); busy.busy = true;
    assert(!verifyStatusResult(busy, {}).pass);
    const nocap = goodStatusResponse(); nocap.capabilities = ['input.sequence'];
    assert(!verifyStatusResult(nocap, { requiredCapabilities: ['input.observe'] }).pass);
    const untrusted = goodStatusResponse(); untrusted.trusted = false;
    assert(!verifyStatusResult(untrusted, {}).pass);
    const goodTask = {
      status: 'OK', detail: 'Task scopes updated', playing: true, trusted: true, trustedClientHash: CLIENT_HASH,
      protocolVersion: 'tutor-study-bridge-2',
      taskScopes: [{ capability: 'playmode', clientId: CLIENT, expiresInSeconds: 299 }, { capability: 'input', clientId: CLIENT, expiresInSeconds: 299 }]
    };
    assert(verifyTaskResult(goodTask, { operation: 'begin', capabilities: ['playmode', 'input'], clientId: CLIENT, trustedClientHash: CLIENT_HASH }).pass);
    const missingScope = clone(goodTask); missingScope.taskScopes = missingScope.taskScopes.slice(0, 1);
    assert(!verifyTaskResult(missingScope, { operation: 'begin', capabilities: ['playmode', 'input'], clientId: CLIENT }).pass);
    const expired = clone(goodTask); expired.taskScopes[0].expiresInSeconds = 0;
    assert(!verifyTaskResult(expired, { operation: 'begin', capabilities: ['playmode'], clientId: CLIENT }).pass);
    const wrongClient = clone(goodTask); wrongClient.taskScopes[0].clientId = 'other';
    assert(!verifyTaskResult(wrongClient, { operation: 'begin', capabilities: ['playmode'], clientId: CLIENT }).pass);
    const endBad = clone(goodTask); endBad.taskScopes = [{ capability: 'input', clientId: CLIENT, expiresInSeconds: 10 }];
    assert(!verifyTaskResult(endBad, { operation: 'end', clientId: CLIENT }).pass);
    const endGood = { status: 'OK', detail: 'Task scopes cleared', playing: true, trusted: true, trustedClientHash: CLIENT_HASH, taskScopes: [] };
    assert(verifyTaskResult(endGood, { operation: 'end', clientId: CLIENT }).pass);
    const blocked = { status: 'ERROR', errorCode: 'SCOPE_REQUIRED', detail: 'no scope' };
    assert(!verifyTaskResult(blocked, { operation: 'begin', capabilities: ['input'] }).pass);
    return 'status/task controls verified';
  });

  await check('physical observation verification is bounded, focused-only and never hardware acceptance', () => {
    const v = verifyPhysicalObservationResult(goodPhysicalResponse(), { trustedClientHash: CLIENT_HASH });
    assert(v.pass, v.issues.join('; '));
    assert(v.hardwareAcceptance === false && v.actualHardwareAcceptance === false && v.hardwareIdentityVerified === false);
    const evalV = evaluateObservationOutcome(goodPhysicalResponse(), { trustedClientHash: CLIENT_HASH });
    assert(evalV.pass && evalV.actualHardwareAcceptance === false && evalV.hardwareAcceptance === false);
    const cases = [
      r => { r.physical.backgroundCapture = true; },
      r => { r.physical.hardwareIdentityVerified = true; },
      r => { r.physical.approved = false; },
      r => { r.physical.focusedOnly = false; },
      r => { r.physical.activeOnlyWhileFocused = false; },
      r => { r.physical.virtualDevicesExcluded = false; },
      r => { r.physical.progressMutation = true; },
      r => { r.physical.devices.push('TutorStudyVirtualGamepad'); },
      r => { r.physical.sampleCount = 65; r.physical.samples = new Array(65).fill('x'); },
      r => { r.physical.samples = []; },
      r => { r.physical.deviceCount = 9; },
      r => { r.physical.stopReason = 'focus-lost'; r.physical.status = 'CANCELLED'; },
      r => { r.physical.limitations = []; },
      r => { r.physical.schema = 'other'; },
      r => { r.physical.requestedDurationSeconds = 11; },
      r => { r.cleanup.overall = 'partial'; },
      r => { delete r.physical; },
      r => { r.playing = false; }
    ];
    let rejected = 0;
    for (const mutate of cases) {
      const response = goodPhysicalResponse(); mutate(response);
      const verdict = verifyPhysicalObservationResult(response, { trustedClientHash: CLIENT_HASH });
      assert(!verdict.pass, 'negative physical case unexpectedly passed');
      assert(verdict.hardwareAcceptance === false && verdict.actualHardwareAcceptance === false);
      rejected++;
    }
    return rejected + ' negative physical cases rejected; hardwareAcceptance always false';
  });

  await check('physical observation opt-in guard refuses automation/non-TTY/bad duration/bad confirmation', () => {
    const project = path.join(tempRoot, 'physical-guard-project');
    fs.mkdirSync(path.join(project, 'Library', 'TutorStudy'), { recursive: true });
    writeJson(path.join(project, 'Library', 'TutorStudy', 'bridge.json'), { protocolVersion: 'tutor-study-bridge-2' });
    const base = { optInHuman: true, tty: true, project, clientId: 'human-client', duration: 2, confirmation: 'I AM PRESENT AND CONSENT' };
    const ok = validateOptInOptions(base);
    assert(ok.ok, ok.issues.join('; '));
    const negatives = [
      { ...base, optInHuman: false },
      { ...base, tty: false },
      { ...base, nonInteractive: true },
      { ...base, batchmode: true },
      { ...base, auto: true },
      { ...base, ci: '1' },
      { ...base, project: path.join(tempRoot, 'missing-project') },
      { ...base, project: '' },
      { ...base, clientId: 'bad id' },
      { ...base, duration: 0.01 },
      { ...base, duration: 10.5 },
      { ...base, duration: 'nope' },
      { ...base, confirmation: '' },
      { ...base, confirmation: 'yes' }
    ];
    for (const args of negatives) assert(!validateOptInOptions(args).ok, 'opt-in guard accepted: ' + JSON.stringify(args));
    return negatives.length + ' guard negatives rejected';
  });

  await check('physical evidence record never claims hardware acceptance and redacts trust keys', () => {
    const secret = 'f'.repeat(64);
    const response = goodPhysicalResponse();
    response.physical.detail = 'observed with ' + secret;
    response.detail = 'completed ' + secret;
    const record = buildEvidenceRecord({ response, verdict: evaluateObservationOutcome(response, { trustedClientHash: CLIENT_HASH }), options: { duration: 1 }, secret });
    assert(record.hardwareAcceptance === false && record.actualHardwareAcceptance === false && record.hardwareIdentityVerified === false);
    assert(!containsSecret(record, secret), 'record leaked key');
    assert(JSON.stringify(record).includes('[redacted-key]'), 'record did not redact key');
    return 'redacted and non-acceptance flagged';
  });

  await check('secret handling redacts trustKey fields and fixture result rejects FAIL/leaks', () => {
    const secret = crypto.randomBytes(32).toString('hex');
    const raw = '{"trustKey":"' + secret + '","note":"x ' + secret + '"}';
    assert(containsSecret(raw, secret));
    const redacted = redactSecret(raw, secret);
    assert(!containsSecret(redacted, secret) && !redacted.includes(secret));
    assert(redacted.includes('[redacted-key]'));
    const sanitized = sanitizeForEvidence({ nested: raw }, secret);
    assert(!containsSecret(sanitized, secret));
    assert(verifyFixtureResultText('OK cleanup=full busy=false leakedVirtualDevices=0 stopReason=requested', secret).pass);
    assert(!verifyFixtureResultText('FAIL cleanup failed', secret).pass);
    assert(!verifyFixtureResultText('OK leaked ' + secret, secret).pass);
    assert(!verifyFixtureResultText('OK but Exception happened', secret).pass);
    return 'redaction/leak checks verified';
  });

  await check('summary requires non-empty required cases, passing input sequence evidence and no leaks', () => {
    assert(!summarizeAcceptanceRun([]).pass);
    const good = [{ name: 'seq', kind: 'input-sequence', required: true, pass: true, outcome: 'passed' }];
    assert(summarizeAcceptanceRun(good).pass);
    assert(!summarizeAcceptanceRun([{ name: 'seq', kind: 'input-sequence', required: true, pass: false, outcome: 'regression' }]).pass);
    assert(!summarizeAcceptanceRun([{ name: 'status', kind: 'status', required: true, pass: true, outcome: 'passed' }]).pass);
    const secret = 'a'.repeat(64);
    assert(!summarizeAcceptanceRun(good, { secret, leakedTexts: ['leaked ' + secret] }).pass);
    assert(!summarizeAcceptanceRun(good.concat([{ name: 'leak', kind: 'security', required: true, pass: true, outcome: 'passed', details: { text: secret } }]), { secret }).pass);
    const optionalFailing = good.concat([{ name: 'optional', kind: 'info', required: false, pass: false }]);
    assert(summarizeAcceptanceRun(optionalFailing).pass);
    return 'summary rules verified';
  });

  await check('CLI guards: MCP Play Mode harness refuses without --approved; help exits 0', () => {
    const refused = spawnSync(process.execPath, [path.join(here, 'verify-mcp-playmode.mjs')], { encoding: 'utf8', timeout: 15000 });
    assert(refused.status === 2 && /Refusing live MCP Play Mode acceptance/.test(refused.stderr), refused.stdout + refused.stderr);
    const help = spawnSync(process.execPath, [path.join(here, 'verify-mcp-playmode.mjs'), '--help'], { encoding: 'utf8', timeout: 15000 });
    assert(help.status === 0 && /Usage:/.test(help.stdout) && /--approved/.test(help.stdout));
    const approvedHelp = spawnSync(process.execPath, [path.join(here, 'verify-mcp-playmode.mjs'), '--help'], { encoding: 'utf8', timeout: 15000 });
    assert(approvedHelp.status === 0);
    return 'refusal exit 2; help exit 0';
  });

  await check('CLI guard: physical observation harness refuses non-interactive invocation', () => {
    const r = spawnSync(process.execPath, [path.join(here, 'verify-physical-observation.mjs')], { encoding: 'utf8', timeout: 15000 });
    assert(r.status === 2 && /Refusing physical observation/.test(r.stderr), 'status=' + r.status + ' ' + r.stdout + r.stderr);
    const r2 = spawnSync(process.execPath, [path.join(here, 'verify-physical-observation.mjs'), '--opt-in-human', '--non-interactive', '--project', tempRoot, '--trust-client', 'x'], { encoding: 'utf8', timeout: 15000 });
    assert(r2.status === 2 && /Refusing physical observation/.test(r2.stderr));
    const help = spawnSync(process.execPath, [path.join(here, 'verify-physical-observation.mjs'), '--help'], { encoding: 'utf8', timeout: 15000 });
    assert(help.status === 0 && /NOT hardware acceptance/i.test(help.stdout));
    return 'non-interactive refusal verified';
  });
}

// ---------------------------------------------------------------------------
// Real MCP stdio + bridge.mjs offline transport against a fake bridge responder
// ---------------------------------------------------------------------------
class McpClient {
  constructor(project, clientId) {
    this.child = spawn(process.execPath, [path.join(here, 'tutor-mcp.mjs'), '--project', project, '--trust-client', clientId], { cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
    spawned.push(this.child);
    this.nextId = 1; this.pending = new Map(); this.buffer = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', chunk => {
      this.buffer += chunk; let i;
      while ((i = this.buffer.indexOf('\n')) >= 0) {
        const line = this.buffer.slice(0, i).trim(); this.buffer = this.buffer.slice(i + 1); if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) {
          const p = this.pending.get(msg.id); this.pending.delete(msg.id);
          if (msg.error) p.reject(new Error(msg.error.message)); else p.resolve(msg.result);
        }
      }
    });
    this.child.on('exit', () => { for (const p of this.pending.values()) p.reject(new Error('MCP exited')); this.pending.clear(); });
  }
  request(method, params = {}) {
    const id = this.nextId++;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n');
    });
  }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({ jsonrpc: '2.0', method, params }) + '\n'); }
  close() { try { this.child.stdin.end(); } catch { } try { this.child.kill(); } catch { } }
}

const FAKE_EDITOR = String.raw`
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const project = process.argv[2], controlFile = process.argv[3], logFile = process.argv[4];
const dir = path.join(project, 'Library', 'TutorStudy');
const trust = JSON.parse(fs.readFileSync(path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'), 'utf8'));
const credential = trust.clients[0];
const scopes = new Set();
function scenario() { try { return JSON.parse(fs.readFileSync(controlFile, 'utf8')); } catch { return {}; } }
function hash() { return crypto.createHash('sha256').update(credential.clientId, 'utf8').digest('hex'); }
function fullCleanup() { return { overall: 'full', items: [ { name: 'virtualDevices', restored: true, status: 'restored', detail: 'ok' }, { name: 'independentRestoration', restored: true, status: 'restored', detail: 'ok' } ] }; }
function base(req, status, detail) {
  return { id: req.id, status, detail, protocolVersion: 'tutor-study-bridge-2', playing: true, supported: true, busy: false,
    trusted: true, trustedClientHash: hash(), capabilities: ['input.sequence','input.status','input.cancel','input.observe'],
    cleanup: fullCleanup(), taskScopes: [...scopes].map(c => ({ capability: c, clientId: credential.clientId, requestId: req.id, expiresInSeconds: 299 })) };
}
function phaseInput(p) {
  const parts = [];
  if (Array.isArray(p.keys) && p.keys.length) parts.push('keys=' + p.keys.join('+'));
  if (p.gamepadButtons || p.leftStickY || p.leftStickX) parts.push('gamepad=buttons:' + (p.gamepadButtons || []).join('+') + ',ls:' + (p.leftStickX || 0) + ',' + (p.leftStickY || 0));
  if (Array.isArray(p.touches)) parts.push('touches=' + (p.touches.length ? p.touches.map(t => t.id + '@' + t.x.toFixed(2) + ',' + t.y.toFixed(2)).join(';') : 'release'));
  if (p.dx || p.dy || p.scroll || (p.buttons && p.buttons.length)) parts.push('mouse=dx:' + (p.dx || 0) + ',dy:' + (p.dy || 0) + ',scroll:' + (p.scroll || 0) + ',buttons:' + (p.buttons || []).join('+'));
  return parts.join('|') || 'input';
}
function goodEvidence(req, action, checks) {
  return { schema: 'tutor-evidence-1', action, status: 'OK', bounded: true,
    phases: action === 'input.sequence' ? (req.phases || []).map((p, i) => ({ index: i + 1, label: p.label || '', input: phaseInput(p), closed: true, startedScaled: 0, endedScaled: 1, before: ['Player;position=(0,0,0)'], after: ['Player;position=(0,0,1)'] })) : [],
    checks, prerequisites: [ { name: 'playmode', required: true, satisfied: true }, { name: 'trusted-request', required: true, satisfied: true } ],
    blockedDependents: [], values: [], observations: [], logs: [] };
}
function handle(req) {
  const sc = scenario();
  const log = { action: req.action, approved: req.approved, clientId: req.clientId, credentialLength: typeof req.trustKey === 'string' ? req.trustKey.length : 0, credentialMatches: req.clientId === credential.clientId && req.trustKey === credential.trustKey, capabilities: req.capabilities, ttlSeconds: req.ttlSeconds, phaseCount: Array.isArray(req.phases) ? req.phases.length : 0 };
  fs.appendFileSync(logFile, JSON.stringify(log) + '\n');
  if (req.protocolVersion !== 'tutor-study-bridge-2') return { status: 'ERROR', detail: 'protocol', errorCode: 'PROTOCOL_INCOMPATIBLE' };
  if (req.clientId !== credential.clientId || req.trustKey !== credential.trustKey) return { status: 'ERROR', detail: 'Authorization failed: supplied local trust credentials are invalid or not authorized.', errorCode: 'AUTH_FAILED' };
  const playing = sc.playing !== false;
  if (req.action === 'input.status') {
    const r = base(req, 'OK', 'Idle'); r.playing = playing; r.supported = true; r.busy = false;
    r.evidence = goodEvidence(req, 'input.status', []);
    return r;
  }
  if (req.action === 'task.begin') {
    (req.capabilities || []).forEach(c => scopes.add(c));
    const r = base(req, 'OK', 'Task scopes updated'); r.playing = playing;
    r.taskScopes = [...scopes].map(c => ({ capability: c, clientId: credential.clientId, requestId: req.id, expiresInSeconds: req.ttlSeconds || 300 }));
    return r;
  }
  if (req.action === 'task.end') {
    scopes.clear();
    const r = base(req, 'OK', 'Task scopes cleared'); r.playing = playing; r.taskScopes = [];
    return r;
  }
  if (req.action === 'input.sequence' || req.action === 'input.start') {
    if (!scopes.has('input')) { const r = base(req, 'ERROR', 'Task scope input is not authorized. Send task.begin first.'); r.errorCode = 'SCOPE_REQUIRED'; r.playing = playing; return r; }
    if (req.approved !== true) { const r = base(req, 'ERROR', 'Explicit approval required for virtual input.'); r.errorCode = 'APPROVAL_REQUIRED'; r.playing = playing; return r; }
    const mode = sc.inputMode || 'good';
    if (mode === 'error') { const r = base(req, 'ERROR', 'Simulated failure'); r.errorCode = 'SIMULATED'; r.playing = playing; return r; }
    if (mode === 'editmode-spoof') {
      const r = base(req, 'OK', 'ok'); r.playing = playing; r.busy = false; r.checks = [];
      r.evidence = { schema: 'tutor-evidence-1', action: 'input.sequence', status: 'OK', bounded: true, phases: [], checks: [], prerequisites: [{ name: 'playmode', required: true, satisfied: false }], blockedDependents: [] };
      return r;
    }
    if (mode === 'empty-evidence') {
      const r = base(req, 'OK', 'ok'); r.playing = playing; r.checks = [];
      r.evidence = { schema: 'tutor-evidence-1', action: 'input.sequence', status: 'OK', bounded: true, phases: [], checks: [], prerequisites: [{ name: 'playmode', required: true, satisfied: true }], blockedDependents: [] };
      return r;
    }
    const checks = [{ label: 'Player moved', passed: true, kind: 'movement', target: 'Player', detail: 'Verified - ok' }];
    const r = base(req, 'OK', 'ok'); r.playing = playing; r.busy = false; r.checks = checks;
    r.evidence = goodEvidence(req, req.action, checks.map(c => ({ label: c.label, passed: true, kind: c.kind, category: 'movement' })));
    if (mode === 'partial-cleanup') r.cleanup = { overall: 'partial', items: [ { name: 'virtualDevices', restored: false, status: 'failed', detail: 'leak' }, { name: 'independentRestoration', restored: true, status: 'restored', detail: 'ok' } ] };
    if (mode === 'cleanup-missing') delete r.cleanup;
    if (mode === 'untrusted') { r.trusted = false; r.trustedClientHash = ''; }
    return r;
  }
  if (req.action === 'runtime.assert') {
    if (!playing) return { ...base(req, 'ERROR', 'Play mode required'), playing: false, errorCode: '', checks: [] };
    const fail = sc.failRuntimeCheck === true;
    const checks = (req.steps || []).map(s => ({ label: s.label, passed: !fail, kind: s.kind, target: s.target, detail: fail ? 'failed' : 'ok' }));
    const passed = checks.filter(c => c.passed).length;
    const r = base(req, fail ? 'FAIL' : 'OK', passed + '/' + checks.length + ' runtime checks passed'); r.playing = true; r.checks = checks;
    r.evidence = goodEvidence(req, 'runtime.assert', checks.map(c => ({ label: c.label, passed: c.passed, kind: c.kind })));
    r.evidence.status = r.status;
    return r;
  }
  if (req.action === 'input.cancel') { const r = base(req, 'OK', 'Cancelled'); r.playing = playing; return r; }
  return { status: 'ERROR', detail: 'Unsupported action: ' + req.action };
}
function writeResponse(req, response) {
  if (!response.id) response.id = req.id;
  const out = path.join(dir, req.id + '.json');
  const tmp = path.join(dir, req.id + '.reply.tmp');
  fs.writeFileSync(tmp, JSON.stringify(response));
  fs.renameSync(tmp, out);
}
function tick() {
  try {
    const manifestPath = path.join(dir, 'bridge.json');
    try { const m = JSON.parse(fs.readFileSync(manifestPath, 'utf8')); m.heartbeatUnix = Math.floor(Date.now()/1000); m.state = 'playing'; fs.writeFileSync(manifestPath, JSON.stringify(m)); } catch {}
    const requestFile = path.join(dir, 'request.json');
    if (!fs.existsSync(requestFile)) return;
    const claim = path.join(dir, 'claim-' + crypto.randomBytes(8).toString('hex') + '.tmp');
    try { fs.renameSync(requestFile, claim); } catch { return; }
    let req; try { req = JSON.parse(fs.readFileSync(claim, 'utf8')); } catch { fs.rmSync(claim, { force: true }); return; }
    fs.rmSync(claim, { force: true });
    const response = handle(req);
    writeResponse(req, response);
  } catch (error) {
    fs.appendFileSync(logFile, JSON.stringify({ fakeEditorError: String(error && error.message || error) }) + '\n');
  }
}
setInterval(tick, 25);
`;

function fakeProject(name, clientId, secret) {
  const dir = path.join(tempRoot, name);
  const library = path.join(dir, 'Library', 'TutorStudy');
  fs.mkdirSync(library, { recursive: true });
  writeJson(path.join(dir, 'UserSettings', 'TutorStudy', 'trust.json'), {
    schema: 'tutor-trust-2', revision: 1, clients: [{ clientId, trustKey: secret, createdUtc: futureUtc() }]
  });
  writeJson(path.join(library, 'bridge.json'), {
    protocolVersion: 'tutor-study-bridge-2', schema: 'tutor-study-bridge-1', packageName: 'com.tutorstudy.editor',
    version: 'offline', projectPath: dir, projectName: name, state: 'playing',
    heartbeatUnix: Math.floor(Date.now() / 1000), editorPid: process.pid, editorId: 'offline-fake-editor',
    requestDirectory: library, capabilities: ['input.sequence', 'input.status', 'input.cancel', 'input.observe'],
    pendingRequests: [], readsEnabled: false, actionsEnabled: false, trustConfigured: 'true',
    trustedClientId: clientId, trustState: 'active', trustedClientCount: 1
  });
  return { dir, library, controlFile: path.join(dir, 'scenario.json'), requestLog: path.join(dir, 'requests.jsonl') };
}

async function mcpCall(client, name, args) {
  const result = await withTimeout(client.request('tools/call', { name, arguments: args }), 15000, name);
  const text = (result.content || []).map(c => c.text || '').join('\n');
  let parsed = null; try { parsed = JSON.parse(text); } catch { }
  return { result, text, parsed };
}

async function integrationTests() {
  const secret = crypto.randomBytes(32).toString('hex');
  const clientId = 'offline-client';
  const clientHash = sha256Hex(clientId);
  const p = fakeProject('integration-project', clientId, secret);
  const fakeEditorFile = path.join(tempRoot, 'fake-editor.cjs');
  fs.writeFileSync(fakeEditorFile, FAKE_EDITOR);
  writeJson(p.controlFile, { playing: true, inputMode: 'good' });
  const fakeEditor = spawn(process.execPath, [fakeEditorFile, p.dir, p.controlFile, p.requestLog], { stdio: 'ignore', windowsHide: true });
  spawned.push(fakeEditor);
  await sleep(200);
  const client = new McpClient(p.dir, clientId);
  try {
    const init = await client.request('initialize', { protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'offline-test', version: '1.0.0' } });
    client.notify('notifications/initialized');
    assert(init.protocolVersion === '2025-06-18');

    await check('real MCP offline transport: status, scope denial, task scope, good sequence, runtime assert and task end', async () => {
      const status = await mcpCall(client, 'tutor_input', { operation: 'status', detail: 'full' });
      const sv = verifyStatusResult(status.parsed, { expectPlaying: true, requireTrusted: true, trustedClientHash: clientHash, requiredCapabilities: ['input.sequence', 'input.status', 'input.cancel', 'input.observe'] });
      assert(sv.pass, sv.issues.join('; '));

      const denied = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, phases: [{ duration: 0.2, keys: ['W'] }] });
      assert(denied.parsed && denied.parsed.status === 'ERROR' && denied.parsed.errorCode === 'SCOPE_REQUIRED', JSON.stringify(denied.parsed));
      assert(!verifyInputSequenceResult(denied.parsed, {}).pass);

      const task = await mcpCall(client, 'tutor_task', { operation: 'begin', approved: true, capabilities: ['playmode', 'input'], ttlSeconds: 300 });
      const tv = verifyTaskResult(task.parsed, { operation: 'begin', capabilities: ['playmode', 'input'], clientId, trustedClientHash: clientHash });
      assert(tv.pass, tv.issues.join('; '));

      const seq = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 0.3, label: 'k', keys: ['W'] }] });
      assert(seq.parsed && seq.parsed.status === 'OK', JSON.stringify(seq.parsed));
      const iv = verifyInputSequenceResult(seq.parsed, { expectedPhaseCount: 1, expectedInputs: ['keys=W'], trustedClientHash: clientHash });
      assert(iv.pass, iv.issues.join('; '));

      const runtime = await mcpCall(client, 'tutor_runtime_assert', { steps: [{ label: 'Player exists', kind: 'exists', target: 'Player' }] });
      const rv = verifyRuntimeAssertResult(runtime.parsed, { expectedCheckCount: 1, trustedClientHash: clientHash });
      assert(rv.pass, rv.issues.join('; '));

      const end = await mcpCall(client, 'tutor_task', { operation: 'end', approved: true });
      const ev = verifyTaskResult(end.parsed, { operation: 'end', clientId, trustedClientHash: clientHash });
      assert(ev.pass, ev.issues.join('; '));

      const logs = fs.readFileSync(p.requestLog, 'utf8').trim().split(/\r?\n/).map(line => JSON.parse(line));
      assert(logs.some(l => l.action === 'input.sequence' && l.approved === true && l.phaseCount === 1 && l.credentialMatches === true && l.credentialLength === 64), 'sequence request did not carry approved=true + trust credential');
      assert(logs.some(l => l.action === 'task.begin' && l.approved === true && l.capabilities.join(',') === 'playmode,input' && l.ttlSeconds === 300), 'task.begin request scope missing');
      assert(!fs.readFileSync(p.requestLog, 'utf8').includes(secret), 'fake request log must never contain key');
      assert(!JSON.stringify(seq.text).includes(secret), 'MCP output leaked key');
      return logs.length + ' requests, approved/scope/credential verified';
    });

    await check('real MCP offline negative: EditMode spoof response is classified but rejected by verifier', async () => {
      writeJson(p.controlFile, { playing: false, inputMode: 'editmode-spoof' });
      const task = await mcpCall(client, 'tutor_task', { operation: 'begin', approved: true, capabilities: ['playmode', 'input'], ttlSeconds: 120 });
      assert(task.parsed.status === 'OK');
      const seq = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 0.2, keys: ['W'] }] });
      assert(seq.parsed && seq.parsed.status === 'OK' && seq.parsed.playing === false);
      const verdict = verifyInputSequenceResult(seq.parsed, { trustedClientHash: clientHash });
      assert(!verdict.pass && verdict.issues.some(i => /Play mode/.test(i)), verdict.issues.join(';'));
      assert(classifyMcpResult(seq.result).outcome === 'ok' && verdict.pass === false, 'raw OK classification must not imply acceptance pass');
      return 'raw OK + playing=false rejected by verifier';
    });

    await check('real MCP offline negative: empty evidence / zero checks rejected', async () => {
      writeJson(p.controlFile, { playing: true, inputMode: 'empty-evidence' });
      const seq = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 0.2, keys: ['W'] }] });
      assert(seq.parsed && seq.parsed.status === 'OK');
      const verdict = verifyInputSequenceResult(seq.parsed, {});
      assert(!verdict.pass && verdict.issues.some(i => /phases are missing or empty/.test(i)) && verdict.issues.some(i => /checks are missing or empty/.test(i)), verdict.issues.join(';'));
      return 'empty evidence rejected';
    });

    await check('real MCP offline negative: partial cleanup / missing cleanup / untrusted rejected', async () => {
      writeJson(p.controlFile, { playing: true, inputMode: 'partial-cleanup' });
      let seq = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 0.2, keys: ['W'] }] });
      let verdict = verifyInputSequenceResult(seq.parsed, { trustedClientHash: clientHash });
      assert(!verdict.pass && verdict.issues.some(i => /cleanup overall is partial/.test(i)), verdict.issues.join(';'));
      writeJson(p.controlFile, { playing: true, inputMode: 'cleanup-missing' });
      seq = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 0.2, keys: ['W'] }] });
      verdict = verifyInputSequenceResult(seq.parsed, { trustedClientHash: clientHash });
      assert(!verdict.pass && verdict.issues.some(i => /missing cleanup report/.test(i)), verdict.issues.join(';'));
      writeJson(p.controlFile, { playing: true, inputMode: 'untrusted' });
      seq = await mcpCall(client, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 0.2, keys: ['W'] }] });
      verdict = verifyInputSequenceResult(seq.parsed, { trustedClientHash: clientHash });
      assert(!verdict.pass && verdict.issues.some(i => /not authenticated as a trusted/.test(i)), verdict.issues.join(';'));
      return 'cleanup/untrusted negatives rejected';
    });

    await check('real MCP offline negative: runtime.assert in Edit Mode is blocked (status ERROR / Play mode required)', async () => {
      writeJson(p.controlFile, { playing: false, inputMode: 'good' });
      const rt = await mcpCall(client, 'tutor_runtime_assert', { steps: [{ label: 'Player exists', kind: 'exists', target: 'Player' }] });
      assert(rt.result.isError === true && rt.parsed && rt.parsed.status === 'ERROR' && /Play mode required/.test(rt.parsed.detail), rt.text);
      const cls = classifyMcpResult(rt.result);
      assert(cls.outcome === 'blocked', JSON.stringify(cls));
      const verdict = verifyRuntimeAssertResult(rt.parsed, {});
      assert(!verdict.pass && verdict.outcome === 'blocked', JSON.stringify(verdict));
      return 'EditMode runtime.assert blocked and rejected';
    });
  } finally {
    client.close();
    fakeEditor.kill();
  }
}

try {
  await coreTests();
  await integrationTests();
} catch (error) {
  failed++;
  console.log('FAIL offline suite crashed :: ' + (error && error.stack ? error.stack.split('\n').slice(0, 4).join(' | ') : error));
} finally {
  for (const child of spawned) { try { child.kill(); } catch { } }
  try { fs.rmSync(tempRoot, { recursive: true, force: true }); } catch { }
}
console.log(`${passed} passed, ${failed} failed`);
if (failed > 0) process.exitCode = 1;
