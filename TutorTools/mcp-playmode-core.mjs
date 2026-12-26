#!/usr/bin/env node
// Pure request/response classification, control validation, timeout helpers and
// result verification for the dedicated-MCP Play Mode acceptance harness (v1.37).
// No Unity Editor, network, physical capture or third-party dependency is used.
import crypto from 'node:crypto';

export const EVIDENCE_SCHEMA = 'tutor-evidence-1';
export const PHYSICAL_SCHEMA = 'tutor-physical-input-1';
export const BRIDGE_PROTOCOL = 'tutor-study-bridge-2';
export const MAX_PHASES = 64;
export const MAX_SEQUENCE_SECONDS = 25;
export const MAX_PHASE_SECONDS = 5;
export const MIN_PHASE_SECONDS = 0.05;
export const MAX_TASK_TTL_SECONDS = 3600;
export const MAX_OBSERVE_SECONDS = 10;
export const MIN_OBSERVE_SECONDS = 0.1;
export const MAX_PHYSICAL_SAMPLES = 64;
export const MAX_PHYSICAL_DEVICES = 8;

export const MOUSE_BUTTONS = new Set(['left', 'right', 'middle']);
export const GAMEPAD_BUTTONS = new Set([
  'dpadup', 'dpaddown', 'dpadleft', 'dpadright', 'north', 'east', 'south', 'west',
  'leftstick', 'rightstick', 'leftshoulder', 'rightshoulder', 'start', 'select'
]);

export function sha256Hex(value) {
  const hash = crypto.createHash('sha256');
  if (Buffer.isBuffer(value) || value instanceof Uint8Array) hash.update(value);
  else hash.update(String(value ?? ''), 'utf8');
  return hash.digest('hex');
}

export function isPlainObject(value) {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

export function redactSecret(text, secret) {
  let out = String(text ?? '');
  if (typeof secret === 'string' && secret.length >= 16) out = out.split(secret).join('[redacted-key]');
  out = out.replace(/("trustKey"\s*:\s*")[0-9a-fA-F]{64}(")/g, '$1[redacted-key]$2');
  out = out.replace(/\btrustKey\s*[=:]\s*[0-9a-fA-F]{64}\b/g, 'trustKey=[redacted-key]');
  return out;
}

export function containsSecret(value, secret) {
  if (typeof secret !== 'string' || secret.length < 16) return false;
  const text = typeof value === 'string' ? value : (() => { try { return JSON.stringify(value); } catch { return ''; } })();
  return text.includes(secret);
}

export function sanitizeForEvidence(value, secret = '') {
  let text;
  try { text = JSON.stringify(value); } catch { text = String(value); }
  text = redactSecret(text, secret);
  try { return JSON.parse(text); } catch { return text; }
}

// ---------------------------------------------------------------------------
// Timeout helpers
// ---------------------------------------------------------------------------
export function timeoutError(label, ms) {
  const error = new Error(`TIMEOUT: ${label} exceeded ${ms}ms`);
  error.code = 'ETIMEDOUT';
  error.label = label;
  error.timeoutMs = ms;
  return error;
}

export function isTimeoutError(error) {
  return !!error && (error.code === 'ETIMEDOUT' || /^TIMEOUT:/.test(String(error.message || '')));
}

export function withTimeout(promise, ms, label = 'operation') {
  if (!Number.isFinite(ms) || ms < 0) return Promise.reject(new Error('timeout must be a finite non-negative number'));
  let timer;
  const timeout = new Promise((_, reject) => {
    timer = setTimeout(() => reject(timeoutError(label, ms)), ms);
    if (timer && typeof timer.unref === 'function') timer.unref();
  });
  return Promise.race([Promise.resolve(promise), timeout]).finally(() => clearTimeout(timer));
}

export function classifyTimeout(error) {
  if (isTimeoutError(error)) return { outcome: 'timeout', terminal: false, retryable: false, detail: error.message };
  return { outcome: 'no-response', terminal: false, retryable: false, detail: String(error?.message || error || 'no response') };
}

// ---------------------------------------------------------------------------
// Control validation (mirrors MCP/bridge bounds so invalid requests never send)
// ---------------------------------------------------------------------------
function boundedNumber(value, label, min, max, issues) {
  if (typeof value !== 'number' || !Number.isFinite(value) || value < min || value > max)
    issues.push(`${label} must be a finite number from ${min} to ${max}`);
  return typeof value === 'number' && Number.isFinite(value) ? value : 0;
}

export function validateInputPhasesBounds(phases) {
  const issues = [];
  if (!Array.isArray(phases) || phases.length < 1 || phases.length > MAX_PHASES) {
    return { ok: false, issues: [`phases must contain 1-${MAX_PHASES} input phases`], totalSeconds: 0 };
  }
  let total = 0;
  phases.forEach((raw, index) => {
    const at = `phases[${index}]`;
    if (!isPlainObject(raw)) { issues.push(`${at} must be an object`); return; }
    const duration = boundedNumber(raw.duration, `${at}.duration`, MIN_PHASE_SECONDS, MAX_PHASE_SECONDS, issues);
    total += duration;
    if (raw.label !== undefined && (typeof raw.label !== 'string' || raw.label.length > 80))
      issues.push(`${at}.label must be a string <=80 characters`);
    if (raw.keys !== undefined) {
      if (!Array.isArray(raw.keys) || raw.keys.length > 64) issues.push(`${at}.keys must be an array of at most 64 names`);
      else raw.keys.forEach((k, i) => { if (typeof k !== 'string' || !k.trim() || k.length > 80) issues.push(`${at}.keys[${i}] is invalid`); });
    }
    for (const key of ['dx', 'dy', 'scroll']) {
      if (raw[key] !== undefined) boundedNumber(raw[key], `${at}.${key}`, -10000, 10000, issues);
    }
    if (raw.buttons !== undefined) {
      if (!Array.isArray(raw.buttons) || raw.buttons.length > 3) issues.push(`${at}.buttons must be an array of at most 3 mouse buttons`);
      else {
        const seen = new Set();
        raw.buttons.forEach((b, i) => {
          const name = typeof b === 'string' ? b.trim().toLowerCase() : '';
          if (!MOUSE_BUTTONS.has(name)) issues.push(`${at}.buttons[${i}] is not a supported mouse button`);
          else if (seen.has(name)) issues.push(`${at}.buttons[${i}] duplicates ${name}`);
          seen.add(name);
        });
      }
    }
    if (raw.gamepadButtons !== undefined) {
      if (!Array.isArray(raw.gamepadButtons) || raw.gamepadButtons.length > 14) issues.push(`${at}.gamepadButtons must be an array of at most 14 names`);
      else {
        const seen = new Set();
        raw.gamepadButtons.forEach((b, i) => {
          const name = typeof b === 'string' ? b.trim().toLowerCase() : '';
          if (!GAMEPAD_BUTTONS.has(name)) issues.push(`${at}.gamepadButtons[${i}] is not a canonical gamepad button`);
          else if (seen.has(name)) issues.push(`${at}.gamepadButtons[${i}] duplicates ${name}`);
          seen.add(name);
        });
      }
    }
    for (const key of ['leftStickX', 'leftStickY', 'rightStickX', 'rightStickY']) {
      if (raw[key] !== undefined) boundedNumber(raw[key], `${at}.${key}`, -1, 1, issues);
    }
    for (const key of ['leftTrigger', 'rightTrigger']) {
      if (raw[key] !== undefined) boundedNumber(raw[key], `${at}.${key}`, 0, 1, issues);
    }
    if (raw.touches !== undefined) {
      if (!Array.isArray(raw.touches) || raw.touches.length > 10) issues.push(`${at}.touches must be an array of at most 10 points`);
      else {
        const ids = new Set();
        raw.touches.forEach((t, i) => {
          if (!isPlainObject(t)) { issues.push(`${at}.touches[${i}] must be an object`); return; }
          if (!Number.isInteger(t.id) || t.id < 1 || t.id > 64) issues.push(`${at}.touches[${i}].id must be an integer 1-64`);
          else if (ids.has(t.id)) issues.push(`${at}.touches[${i}].id duplicates ${t.id}`);
          ids.add(t.id);
          boundedNumber(t.x, `${at}.touches[${i}].x`, 0, 1, issues);
          boundedNumber(t.y, `${at}.touches[${i}].y`, 0, 1, issues);
        });
      }
    }
    for (const key of ['assertions', 'until']) {
      if (raw[key] !== undefined) {
        if (!Array.isArray(raw[key]) || raw[key].length > 100 || raw[key].some(x => !isPlainObject(x)))
          issues.push(`${at}.${key} must be an array of at most 100 check objects`);
      }
    }
  });
  if (total > MAX_SEQUENCE_SECONDS) issues.push(`sequence duration ${total.toFixed(2)}s exceeds ${MAX_SEQUENCE_SECONDS}s`);
  return { ok: issues.length === 0, issues, totalSeconds: total };
}

export function validateTaskControls({ operation, approved, capabilities, ttlSeconds } = {}) {
  const issues = [];
  const op = operation ?? 'begin';
  if (approved !== true) issues.push('explicit approved=true is required for task controls');
  if (op === 'begin') {
    if (!Array.isArray(capabilities) || capabilities.length < 1 || capabilities.length > 2 ||
        capabilities.some(c => c !== 'playmode' && c !== 'input') || new Set(capabilities).size !== capabilities.length)
      issues.push('capabilities must be a non-empty unique subset of playmode/input (0-2 entries)');
    const ttl = ttlSeconds === undefined ? 300 : ttlSeconds;
    if (!Number.isInteger(ttl) || ttl < 1 || ttl > MAX_TASK_TTL_SECONDS) issues.push(`ttlSeconds must be an integer 1-${MAX_TASK_TTL_SECONDS}`);
  } else if (op === 'end') {
    // capabilities/ttl are ignored by task.end
  } else issues.push('operation must be begin or end');
  return { ok: issues.length === 0, issues };
}

export function validateInputRequestControls({ operation, approved, phases, durationSeconds, target } = {}) {
  const issues = [];
  const op = operation ?? 'status';
  if (!['status', 'sequence', 'start', 'cancel', 'observe'].includes(op)) issues.push('operation must be status, sequence, start, cancel or observe');
  if (op === 'sequence' || op === 'start') {
    if (approved !== true) issues.push('explicit approved=true is required for virtual input');
    issues.push(...validateInputPhasesBounds(phases).issues);
    if (target !== undefined && (typeof target !== 'string' || target.length > 120)) issues.push('target must be a string <=120 characters');
  } else if (op === 'observe') {
    if (approved !== true) issues.push('explicit approved=true is required for physical observation');
    const d = durationSeconds === undefined ? 2 : durationSeconds;
    if (typeof d !== 'number' || !Number.isFinite(d) || d < MIN_OBSERVE_SECONDS || d > MAX_OBSERVE_SECONDS)
      issues.push(`durationSeconds must be a finite number from ${MIN_OBSERVE_SECONDS} to ${MAX_OBSERVE_SECONDS}`);
  }
  return { ok: issues.length === 0, issues };
}

// ---------------------------------------------------------------------------
// Classification
// ---------------------------------------------------------------------------
export function classifyResponse(response) {
  if (response === null || response === undefined)
    return { outcome: 'no-response', terminal: false, retryable: false, status: '', detail: 'no response object' };
  if (!isPlainObject(response))
    return { outcome: 'malformed', terminal: false, retryable: false, status: '', detail: 'response is not an object' };
  const status = typeof response.status === 'string' ? response.status : '';
  const detail = typeof response.detail === 'string' ? response.detail : '';
  const errorCode = typeof response.errorCode === 'string' ? response.errorCode : '';
  if (response.state === 'timeout' || response.deliveryState === 'timeout')
    return { outcome: 'timeout', terminal: false, retryable: false, status, detail: detail || 'request timed out without terminal response' };
  if (response.deliveryState === 'pending' || response.state === 'pending' || status === 'RUNNING')
    return { outcome: 'in-progress', terminal: false, retryable: true, status, detail: detail || 'request is still running' };
  if (response.deliveryState === 'conflict' || errorCode === 'ID_CONFLICT')
    return { outcome: 'conflict', terminal: true, retryable: false, status, errorCode, detail: detail || 'request id conflict' };
  if (response.state === 'no-response')
    return { outcome: 'no-response', terminal: false, retryable: false, status, errorCode, detail: detail || 'no response' };
  if (response.protocolVersion && response.protocolVersion !== BRIDGE_PROTOCOL)
    return { outcome: 'protocol-incompatible', terminal: true, retryable: false, status, errorCode, detail: `protocol ${response.protocolVersion} is not ${BRIDGE_PROTOCOL}` };
  if (status === 'OK')
    return { outcome: 'ok', terminal: true, retryable: false, status, errorCode, detail };
  if (status === 'ERROR') {
    const blockedCodes = new Set(['AUTH_FAILED', 'SCOPE_REQUIRED', 'APPROVAL_REQUIRED', 'UNAUTHORIZED', 'COLLABORATION_BLOCKED', 'TRUST_REQUIRED', 'TRUST_MIGRATION_REQUIRED', 'TRUST_STORE_INVALID', 'TRUST_CLIENT_REQUIRED', 'TRUST_CLIENT_UNKNOWN', 'TRUST_CLIENT_CONFLICT', 'TRUST_REQUIRED']);
    if (blockedCodes.has(errorCode) || response.retryable === true && /scope|approval|auth|trust|collaboration/i.test(errorCode))
      return { outcome: 'blocked', terminal: true, retryable: response.retryable === true, status, errorCode, detail };
    if (/Play mode required/i.test(detail))
      return { outcome: 'blocked', terminal: true, retryable: false, status, errorCode, detail };
    return { outcome: 'error', terminal: true, retryable: response.retryable === true, status, errorCode, detail };
  }
  if (status === 'FAIL')
    return { outcome: 'failed', terminal: true, retryable: false, status, errorCode, detail };
  if (status === 'CANCELLED')
    return { outcome: 'cancelled', terminal: true, retryable: false, status, errorCode, detail };
  if (status === 'UNSUPPORTED')
    return { outcome: 'unsupported', terminal: true, retryable: false, status, errorCode, detail };
  return { outcome: 'unclassified', terminal: true, retryable: false, status, errorCode, detail: detail || 'unrecognized response status' };
}

export function parseMcpResult(result) {
  if (!isPlainObject(result)) return { text: '', isError: true, parsed: null, parseError: 'result is not an object' };
  const text = Array.isArray(result.content) ? result.content.map(c => typeof c?.text === 'string' ? c.text : '').join('\n') : '';
  const isError = result.isError === true;
  let parsed = null;
  let parseError = '';
  try { parsed = JSON.parse(text); } catch (error) { parseError = error.message; }
  return { text, isError, parsed, parseError };
}

export function classifyMcpResult(result) {
  const parsedResult = parseMcpResult(result);
  const { text, isError, parsed, parseError } = parsedResult;
  if (isError) {
    // Tool calls such as tutor_runtime_assert return the bridge JSON as text
    // with isError=true for ERROR/FAIL statuses. Classify structured bridge
    // responses first so "Play mode required" is blocked rather than generic.
    if (isPlainObject(parsed) && typeof parsed.status === 'string')
      return { ...classifyResponse(parsed), parsed };
    if (/approved=true|Explicit approval|requires explicit learner approval|approval/i.test(text))
      return { outcome: 'control-rejected', terminal: true, retryable: false, parsed: null, text };
    if (/must be|Invalid|Unknown|exceeds|requires|is required/i.test(text))
      return { outcome: 'invalid-request', terminal: true, retryable: false, parsed: null, text };
    if (/Bridge returned no JSON response|NO_ACTIVE_EDITOR|no-response|timed out|timeout|REQUEST_PENDING/i.test(text))
      return { outcome: 'no-response', terminal: false, retryable: false, parsed: null, text };
    return { outcome: 'mcp-error', terminal: true, retryable: false, parsed: null, text };
  }
  if (parsed === null) {
    if (/Bridge returned no JSON response|no-response|timed out|timeout/i.test(text))
      return { outcome: 'no-response', terminal: false, retryable: false, parsed: null, text };
    return { outcome: 'malformed', terminal: true, retryable: false, parsed: null, text, parseError };
  }
  return { ...classifyResponse(parsed), parsed };
}

// ---------------------------------------------------------------------------
// Result verification. Every verifier returns a structured verdict and never
// treats empty evidence, Edit mode or an unverified claim as a pass.
// ---------------------------------------------------------------------------
function verdict(issues, extra = {}) {
  const ok = issues.length === 0;
  return { pass: ok, outcome: ok ? (extra.outcome || 'passed') : (extra.failureOutcome || 'regression'), issues, ...extra };
}

function checkTrustAndIdentity(issues, response, { requireTrusted = true, trustedClientHash = '' } = {}) {
  if (requireTrusted) {
    if (response.trusted !== true) issues.push('response is not authenticated as a trusted per-client request');
    if (trustedClientHash && response.trustedClientHash !== trustedClientHash)
      issues.push('trustedClientHash does not match the harness client identity hash');
  }
  if (response.protocolVersion && response.protocolVersion !== BRIDGE_PROTOCOL)
    issues.push(`bridge protocol ${response.protocolVersion} is not ${BRIDGE_PROTOCOL}`);
}

function checkEvidenceEnvelope(issues, response, expectedAction, { requireBounded = true, requirePrerequisites = true, expectedStatuses = ['OK'] } = {}) {
  const ev = response.evidence;
  if (!isPlainObject(ev)) { issues.push('missing tutor-evidence-1 report'); return null; }
  if (ev.schema !== EVIDENCE_SCHEMA) issues.push(`evidence schema ${ev.schema || '(missing)'} is not ${EVIDENCE_SCHEMA}`);
  if (expectedAction && ev.action !== expectedAction) issues.push(`evidence action ${ev.action || '(missing)'} is not ${expectedAction}`);
  if (!expectedStatuses.includes(ev.status)) issues.push(`evidence status ${ev.status || '(missing)'} is not ${expectedStatuses.join('/')}`);
  if (requireBounded && ev.bounded !== true) issues.push('evidence report is not marked bounded=true');
  if (requirePrerequisites) {
    if (!Array.isArray(ev.prerequisites)) issues.push('evidence prerequisites are missing');
    else {
      for (const p of ev.prerequisites) {
        if (p && p.required === true && p.satisfied !== true) issues.push(`required prerequisite ${p.name || '(unnamed)'} is not satisfied`);
      }
      const play = ev.prerequisites.find(p => p && p.name === 'playmode');
      if (!play || play.satisfied !== true) issues.push('evidence does not prove Play mode prerequisite satisfied');
    }
    if (Array.isArray(ev.blockedDependents) && ev.blockedDependents.length > 0)
      issues.push(`evidence reports ${ev.blockedDependents.length} blocked dependent(s)`);
  }
  return ev;
}

function checkCleanup(issues, cleanup, { requireFull = true, requiredItems = [] } = {}) {
  if (!isPlainObject(cleanup)) { issues.push('missing cleanup report'); return; }
  if (requireFull && cleanup.overall !== 'full') issues.push(`cleanup overall is ${cleanup.overall || '(missing)'}, expected full`);
  if (!Array.isArray(cleanup.items) || cleanup.items.length === 0) { issues.push('cleanup items are empty'); return; }
  const failed = cleanup.items.filter(i => !i || i.restored !== true).map(i => i?.name || '(unnamed)');
  if (failed.length > 0) issues.push(`cleanup items not restored: ${failed.join(', ')}`);
  for (const name of requiredItems) {
    const item = cleanup.items.find(i => i && i.name === name);
    if (!item) issues.push(`cleanup item ${name} is missing`);
    else if (item.restored !== true) issues.push(`cleanup item ${name} is not restored`);
  }
}

function checkChecks(issues, response, evidence) {
  if (!Array.isArray(response.checks) || response.checks.length === 0) {
    issues.push('response checks are missing or empty');
  } else {
    const failed = response.checks.filter(c => !c || c.passed !== true).map(c => c?.label || '(unnamed)');
    if (failed.length > 0) issues.push(`response checks failed: ${failed.join(', ')}`);
  }
  if (!evidence) return;
  if (!Array.isArray(evidence.checks) || evidence.checks.length === 0) {
    issues.push('evidence checks are missing or empty');
  } else {
    const failed = evidence.checks.filter(c => !c || c.passed !== true).map(c => c?.label || '(unnamed)');
    if (failed.length > 0) issues.push(`evidence checks failed: ${failed.join(', ')}`);
  }
  if (Array.isArray(response.checks) && Array.isArray(evidence.checks) && evidence.checks.length > 0 &&
      response.checks.length !== evidence.checks.length)
    issues.push('response checks and evidence checks disagree in count');
}

export function verifyInputSequenceResult(response, opts = {}) {
  const issues = [];
  const expectedAction = opts.expectedAction || 'input.sequence';
  const classified = classifyResponse(response);
  if (classified.outcome !== 'ok') {
    return { pass: false, outcome: classified.outcome === 'cancelled' ? 'cancelled' : 'regression', classification: classified,
      issues: [`response is not terminal OK (outcome=${classified.outcome}${classified.errorCode ? ', errorCode=' + classified.errorCode : ''}${classified.detail ? ', detail=' + classified.detail : ''})`] };
  }
  const r = response;
  if (r.playing !== true) issues.push('response does not prove active Play mode (playing must be true; Edit mode summaries never pass)');
  if (r.status !== 'OK') issues.push(`status ${r.status} is not OK`);
  if (r.busy !== false) issues.push('response busy flag is not false after completion');
  if (r.supported !== true) issues.push('input support is not reported as supported=true');
  checkTrustAndIdentity(issues, r, opts);
  const ev = checkEvidenceEnvelope(issues, r, expectedAction, opts);
  checkChecks(issues, r, ev);
  const expectedCount = opts.expectedPhaseCount;
  const phases = Array.isArray(ev?.phases) ? ev.phases : null;
  if (!phases || phases.length === 0) {
    issues.push('evidence phases are missing or empty');
  } else {
    if (expectedCount !== undefined && phases.length !== expectedCount)
      issues.push(`evidence phase count ${phases.length} does not equal expected ${expectedCount}`);
    phases.forEach((p, i) => {
      if (!isPlainObject(p)) { issues.push(`phase ${i} is malformed`); return; }
      if (p.closed !== true) issues.push(`phase ${p.index ?? i + 1} is not closed`);
      if (!Number.isInteger(p.index) || p.index < 1) issues.push(`phase ${i} index is invalid`);
      if (opts.requirePhaseInput !== false && (typeof p.input !== 'string' || !p.input.trim()))
        issues.push(`phase ${p.index ?? i + 1} is missing sanitized input summary`);
      if (opts.expectedInputs && typeof opts.expectedInputs[i] === 'string' && !String(p.input || '').includes(opts.expectedInputs[i]))
        issues.push(`phase ${p.index ?? i + 1} input does not contain expected ${opts.expectedInputs[i]}`);
    });
  }
  checkCleanup(issues, r.cleanup, { requireFull: true, requiredItems: opts.requiredCleanupItems || ['virtualDevices', 'independentRestoration'] });
  return {
    pass: issues.length === 0,
    outcome: issues.length === 0 ? 'passed' : 'regression',
    classification: classified,
    issues,
    summary: {
      status: r.status, playing: r.playing, busy: r.busy,
      phaseCount: phases ? phases.length : 0,
      checkCount: Array.isArray(r.checks) ? r.checks.length : 0,
      cleanup: r.cleanup?.overall || '',
      evidenceSchema: ev?.schema || '',
      action: ev?.action || ''
    }
  };
}

export function verifyCancellationResult(finalResponse, cancelResponse, opts = {}) {
  const issues = [];
  const finalClassified = classifyResponse(finalResponse);
  if (finalClassified.outcome !== 'cancelled') issues.push(`cancelled sequence did not end with CANCELLED (outcome=${finalClassified.outcome})`);
  const cancelClassified = classifyResponse(cancelResponse);
  if (cancelClassified.outcome !== 'ok') issues.push(`input.cancel did not return OK (outcome=${cancelClassified.outcome})`);
  else if (!/cancel|idle/i.test(String(cancelResponse.detail || ''))) issues.push('input.cancel response detail is not Cancelled/Idle');
  if (!isPlainObject(finalResponse)) issues.push('missing final response for cancelled sequence');
  else {
    if (finalResponse.playing !== true) issues.push('cancelled result does not prove Play mode');
    if (finalResponse.busy !== false) issues.push('cancelled result still reports busy=true');
    if (opts.requireTrusted !== false) checkTrustAndIdentity(issues, finalResponse, opts);
    const ev = checkEvidenceEnvelope(issues, finalResponse, opts.expectedAction || 'input.sequence', { requireBounded: true, expectedStatuses: ['CANCELLED', 'OK'] });
    if (ev) {
      const phases = Array.isArray(ev.phases) ? ev.phases : [];
      if (phases.length === 0) issues.push('cancelled evidence phases are missing');
      for (const p of phases) if (!p || p.closed !== true) issues.push(`cancelled evidence phase ${p?.index ?? '?'} is not closed`);
    }
    if (finalResponse.checks && !Array.isArray(finalResponse.checks)) issues.push('cancelled response checks are malformed');
    checkCleanup(issues, finalResponse.cleanup, { requireFull: true, requiredItems: opts.requiredCleanupItems || ['virtualDevices', 'independentRestoration'] });
  }
  return { pass: issues.length === 0, outcome: issues.length === 0 ? 'cancelled-cleanup-verified' : 'regression', issues };
}

export function verifyRuntimeAssertResult(response, opts = {}) {
  const issues = [];
  const classified = classifyResponse(response);
  if (classified.outcome !== 'ok') {
    issues.push(`runtime.assert is not terminal OK (outcome=${classified.outcome}${classified.detail ? ', detail=' + classified.detail : ''})`);
    return { pass: false, outcome: classified.outcome === 'blocked' ? 'blocked' : 'regression', issues };
  }
  const r = response;
  if (r.playing !== true) issues.push('runtime.assert does not prove Play mode (playing must be true)');
  if (opts.requireTrusted !== false) checkTrustAndIdentity(issues, r, opts);
  const checks = Array.isArray(r.checks) ? r.checks : [];
  if (checks.length === 0) issues.push('runtime.assert returned zero checks');
  const failed = checks.filter(c => !c || c.passed !== true).map(c => c?.label || '(unnamed)');
  if (failed.length > 0) issues.push(`runtime.assert checks failed: ${failed.join(', ')}`);
  if (opts.expectedCheckCount !== undefined && checks.length !== opts.expectedCheckCount)
    issues.push(`runtime.assert check count ${checks.length} does not equal expected ${opts.expectedCheckCount}`);
  const detailMatch = /^(\d+)\/(\d+) runtime checks passed$/.exec(String(r.detail || ''));
  if (!detailMatch) issues.push('runtime.assert detail does not report passed/total checks');
  else {
    const passed = Number(detailMatch[1]), total = Number(detailMatch[2]);
    if (total < 1 || passed !== total || total !== checks.length)
      issues.push(`runtime.assert detail ${r.detail} disagrees with checks (${checks.length})`);
  }
  if (r.evidence) {
    const ev = checkEvidenceEnvelope(issues, r, 'runtime.assert', { requirePrerequisites: true });
    if (ev) checkChecks(issues, r, ev);
  } else issues.push('runtime.assert evidence report is missing');
  if (r.cleanup) checkCleanup(issues, r.cleanup, { requireFull: true });
  return { pass: issues.length === 0, outcome: issues.length === 0 ? 'passed' : 'regression', issues, checkCount: checks.length };
}

export function verifyStatusResult(response, opts = {}) {
  const issues = [];
  const classified = classifyResponse(response);
  if (classified.outcome !== 'ok') issues.push(`input.status is not OK (outcome=${classified.outcome})`);
  if (!isPlainObject(response)) return { pass: false, outcome: 'regression', issues };
  if (opts.expectPlaying === true && response.playing !== true) issues.push('status does not report active Play mode (playing=true)');
  if (response.playing === false) issues.push('status reports Edit mode (playing=false); Play Mode acceptance cannot pass');
  if (response.supported !== true) issues.push('optional Input System virtual input is not supported');
  if (response.busy !== false) issues.push('input runner is busy before the harness run');
  if (opts.requireTrusted !== false) checkTrustAndIdentity(issues, response, opts);
  const caps = Array.isArray(response.capabilities) ? response.capabilities : [];
  for (const cap of opts.requiredCapabilities || ['input.sequence', 'input.status', 'input.cancel']) {
    if (!caps.includes(cap)) issues.push(`required capability ${cap} is missing`);
  }
  return { pass: issues.length === 0, outcome: issues.length === 0 ? 'ready' : 'regression', issues, capabilities: caps.filter(c => String(c).startsWith('input.')) };
}

export function verifyTaskResult(response, opts = {}) {
  const issues = [];
  const classified = classifyResponse(response);
  if (classified.outcome !== 'ok') issues.push(`task response is not OK (outcome=${classified.outcome}${classified.errorCode ? ', errorCode=' + classified.errorCode : ''})`);
  if (!isPlainObject(response)) return { pass: false, outcome: 'regression', issues };
  if (opts.requireTrusted !== false) checkTrustAndIdentity(issues, response, opts);
  if (opts.operation !== 'end') {
    const scopes = Array.isArray(response.taskScopes) ? response.taskScopes : [];
    for (const cap of opts.capabilities || []) {
      const found = scopes.find(s => s && s.capability === cap);
      if (!found) issues.push(`taskScopes missing capability ${cap}`);
      else if (opts.clientId && found.clientId !== opts.clientId) issues.push(`task scope ${cap} belongs to a different client`);
      else if (!(found.expiresInSeconds > 0)) issues.push(`task scope ${cap} has no remaining bounded TTL`);
    }
  } else if (ARRAY_IS_EMPTY(response.taskScopes)) {
    // task.end response may not include taskScopes; absence is not an error.
  } else if (Array.isArray(response.taskScopes) && response.taskScopes.some(s => s && s.clientId === opts.clientId)) {
    issues.push('task.end left scopes for this client');
  }
  return { pass: issues.length === 0, outcome: issues.length === 0 ? 'authorized' : 'regression', issues };
}

function ARRAY_IS_EMPTY(value) { return value === undefined || value === null || (Array.isArray(value) && value.length === 0); }

// ---------------------------------------------------------------------------
// Physical observation verification. This is evidence of a focused, bounded,
// approved observation session only; it is never hardware acceptance.
// ---------------------------------------------------------------------------
export function verifyPhysicalObservationResult(response, opts = {}) {
  const issues = [];
  const classified = classifyResponse(response);
  if (classified.outcome !== 'ok') {
    return { pass: false, outcome: classified.outcome === 'error' || classified.outcome === 'blocked' ? 'blocked' : 'regression',
      hardwareAcceptance: false, actualHardwareAcceptance: false, hardwareIdentityVerified: false,
      issues: [`observation did not complete OK (outcome=${classified.outcome}${classified.detail ? ', detail=' + classified.detail : ''})`] };
  }
  const r = response;
  const physical = r.physical;
  if (!isPlainObject(physical)) {
    return { pass: false, outcome: 'regression', hardwareAcceptance: false, actualHardwareAcceptance: false, hardwareIdentityVerified: false, issues: ['physical observation report is missing'] };
  }
  if (r.playing !== true) issues.push('observation does not prove active Play mode');
  if (opts.requireTrusted !== false) checkTrustAndIdentity(issues, r, opts);
  if (physical.schema !== PHYSICAL_SCHEMA) issues.push(`physical schema ${physical.schema || '(missing)'} is not ${PHYSICAL_SCHEMA}`);
  if (physical.approved !== true) issues.push('physical report does not have approved=true');
  if (physical.focusedOnly !== true) issues.push('physical report is not focusedOnly=true');
  if (physical.backgroundCapture !== false) issues.push('physical report must have backgroundCapture=false');
  if (physical.activeOnlyWhileFocused !== true) issues.push('physical report must have activeOnlyWhileFocused=true');
  if (physical.virtualDevicesExcluded !== true) issues.push('physical report must have virtualDevicesExcluded=true');
  if (physical.hardwareIdentityVerified !== false) issues.push('physical report must keep hardwareIdentityVerified=false');
  if (physical.progressMutation !== false) issues.push('physical report must keep progressMutation=false');
  if (physical.status !== 'OK') issues.push(`physical status ${physical.status || '(missing)'} is not OK`);
  if (physical.stopReason !== 'completed') issues.push(`physical stopReason ${physical.stopReason || '(missing)'} is not completed`);
  const duration = physical.requestedDurationSeconds;
  if (!(typeof duration === 'number' && duration >= MIN_OBSERVE_SECONDS && duration <= MAX_OBSERVE_SECONDS))
    issues.push('requested observation duration is outside the 0.1-10s bound');
  const sampleCount = physical.sampleCount;
  if (!Number.isInteger(sampleCount) || sampleCount < 1 || sampleCount > MAX_PHYSICAL_SAMPLES)
    issues.push(`sampleCount ${sampleCount} is outside 1-${MAX_PHYSICAL_SAMPLES}`);
  const deviceCount = physical.deviceCount;
  if (!Number.isInteger(deviceCount) || deviceCount < 1 || deviceCount > MAX_PHYSICAL_DEVICES)
    issues.push(`deviceCount ${deviceCount} is outside 1-${MAX_PHYSICAL_DEVICES}`);
  const devices = Array.isArray(physical.devices) ? physical.devices : [];
  if (devices.some(d => typeof d === 'string' && d.startsWith('TutorStudyVirtual')))
    issues.push('physical report includes Tutor-owned virtual devices');
  if (!Array.isArray(physical.samples) || physical.samples.length !== sampleCount)
    issues.push('physical samples array is missing or does not match sampleCount');
  if (!Array.isArray(physical.limitations) || physical.limitations.length === 0)
    issues.push('physical report limitations are missing');
  if (Array.isArray(r.checks) && r.checks.some(c => c && c.passed === false)) issues.push('physical response reports failed checks');
  checkCleanup(issues, r.cleanup, { requireFull: true, requiredItems: ['observationSession', 'backgroundCapture', 'virtualDevices', 'independentRestoration'] });
  const pass = issues.length === 0;
  return {
    pass,
    outcome: pass ? 'observation-verified' : 'regression',
    hardwareAcceptance: false,
    actualHardwareAcceptance: false,
    hardwareIdentityVerified: false,
    issues,
    limitations: [
      'Physical observation reads live Input System devices only while the Game view is focused and unpaused.',
      'Hardware model/provenance is not verified; synthetic devices may appear as Input System devices.',
      'Passing observation is candidate evidence of delivered input, not gameplay consumption and not hardware acceptance.'
    ]
  };
}

export function verifyFixtureResultText(text, secret = '') {
  const issues = [];
  const value = String(text ?? '').trim();
  if (!value.startsWith('OK')) issues.push('fixture did not report OK');
  if (/FAIL|Timed out|Exception/i.test(value)) issues.push('fixture result contains failure text');
  if (containsSecret(value, secret)) issues.push('fixture result leaked the trust key');
  return { pass: issues.length === 0, issues };
}

// Summarizes an overall live run. A run only passes when every required case
// passed and Play mode + cleanup proof was present in each evidence check.
export function summarizeAcceptanceRun(cases, { secret = '', leakedTexts = [] } = {}) {
  const issues = [];
  if (!Array.isArray(cases) || cases.length === 0) issues.push('no acceptance cases were executed');
  const list = Array.isArray(cases) ? cases : [];
  for (const item of list) {
    if (!item || item.required === false) continue;
    if (item.pass !== true) issues.push(`required case ${item?.name || '(unnamed)'} did not pass (${item?.outcome || 'unclassified'})`);
  }
  if (!list.some(c => c && c.required !== false && c.kind === 'input-sequence' && c.pass === true))
    issues.push('no passing input sequence evidence was collected');
  for (const text of leakedTexts) if (containsSecret(text, secret)) issues.push('trust key material leaked into transcript/evidence');
  if (containsSecret(JSON.stringify(list), secret)) issues.push('trust key material leaked into acceptance summary');
  return { pass: issues.length === 0, outcome: issues.length === 0 ? 'passed' : 'regression', issues, caseCount: list.length };
}
