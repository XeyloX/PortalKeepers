#!/usr/bin/env node
// Tutor Study dedicated MCP server (stdio, JSON-RPC 2.0). No third-party packages.
// It is an independent adapter over the local Tutor file bridge and never prints trust keys.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const VERSION = '1.12.0';
const SERVER = 'tutor-study';
const PROTOCOLS = ['2025-06-18', '2025-03-26', '2024-11-05'];
const MAX_RESULT = 24000;
const MAX_DOC = 12000;
const here = path.dirname(fileURLToPath(import.meta.url));
const argv = process.argv.slice(2);
function arg(name, fallback) { const i = argv.indexOf('--' + name); return i >= 0 && i + 1 < argv.length ? argv[i + 1] : fallback; }
function flag(name) { return argv.includes('--' + name); }
const projectArg = arg('project', '');
function resolveBridge() {
  const candidates = [path.join(here, 'bridge.mjs'), path.join(here, '..', 'TutorTools', 'bridge.mjs')];
  return candidates.find(p => fs.existsSync(p)) || candidates[0];
}
const bridgePath = resolveBridge();
const state = {protocolVersion: PROTOCOLS[0], initialized: false, requests: 0};

const INSTRUCTIONS = [
  'Tutor Study is a local, read-only-first Unity teaching and diagnostics companion.',
  'Start with tutor_status, then tutor_guide with topic=quickstart and depth=summary. Use tutor_environment for read-only package, Node runtime, MCP script, bridge and dependency diagnostics and self-service next steps.',
  'Use tutor_lesson_info catalog/current/assessment before suggesting a lesson step; never bypass hidden hints or claim a learner completed a step without evidence.',
  'Use tutor_inspect for bounded read-only Unity diagnostics (input, camera, performance, editor, assets, subsystems, collaboration).',
  'State-changing actions (task authorization, lesson selection, temporary lessons, deferred issues, window controls) require explicit learner approval passed as approved=true and remain constrained by local bridge authorization, Scene Fusion collaboration guards and task scopes.',
  'If no live Editor is discovered, explain setup with tutor_guide topic=troubleshooting or topic=fallback. Never invent Unity observations.'
].join(' ');

const TOPICS = ['overview', 'quickstart', 'teaching', 'inspection', 'evidence', 'collaboration', 'troubleshooting', 'environment', 'fallback', 'client-config', 'handoff', 'bridge-protocol'];
const DOCS = {
  environment: {
    title: 'Environment, dependency and self-service diagnostics',
    summary: 'tutor_environment reports the installed package path/version, manifest/lock consistency, Node runtime, MCP script path, bridge freshness/state/protocol, trust/read/action configuration flags, dependency inventory and read-only checks with next steps. No secrets are printed.',
    full: ['Use tutor_environment when onboarding, troubleshooting startup, connection, stale bridge or missing optional dependencies.', 'Report package version/path, Node runtime version/support, MCP script presence and bridge state/freshness. Never ask the learner to paste credentials or trust keys.', 'Explain each failed check with its nextStep. Config templates and client setup remain learner-controlled; no MCP tool here edits project manifests, trust files or client configuration.', 'Dependency entries report listed version and runtime/reflection availability separately. Optional dependency absence is a documented limitation, not proof of a broken project.', 'Suggested next steps are self-service guidance only: inspect/confirm before any approved=true state-changing action. No network service is contacted.'].join('\n')
  },
  overview: {
    title: 'Tutor Study overview',
    summary: 'Local Unity teaching companion: guided lessons, read-only Unity inspection, structured evidence, collaboration-safe automation. Package requires no external service.',
    full: ['Tutor Study is a local Unity Editor package and file bridge. AI clients speak to it through this optional dedicated MCP stdio server.', 'Core flow: discover status -> choose a guided lesson -> inspect project state -> run bounded checks -> explain measured facts separately from likely causes -> let the learner confirm external review.', 'Capabilities are read-only-first. Project mutations are not exposed by this MCP server. Runtime automation requires local trust and bounded task scopes.'].join('\n')
  },
  quickstart: {
    title: 'Quickstart for an AI tutor',
    summary: '1) tutor_status  2) tutor_guide quickstart  3) tutor_lesson_info catalog  4) tutor_lesson_info current/assessment  5) tutor_inspect input|camera|editor as relevant  6) propose one small next step and ask before state changes; use approved=true only after explicit learner approval.',
    full: ['Call tutor_status and report whether an Editor is live, its version/state and whether reads/actions/trust are configured.', 'Call tutor_guide with topic=quickstart depth=summary; avoid dumping full documentation unless asked.', 'List lessons with tutor_lesson_info operation=catalog; inspect the current lesson with operation=current and operation=assessment.', 'Before judging a step, call tutor_inspect for relevant diagnostics (for example input, camera, performance, editor, assets, subsystems). Cite actual values and evidence timestamps.', 'Run tutor_runtime_assert only while Unity is in Play Mode; checks are read-only and return structured checks/evidence.', 'Ask the learner to perform one small step. Use approved=true only after the learner explicitly approves a state-changing tool call such as lesson.select or task.begin.', 'Never reveal a hidden hint unless the learner explicitly asks or it is already revealed through window state. Never claim success without tool evidence.'].join('\n')
  },
  teaching: {
    title: 'Teaching workflow and assessment boundaries',
    summary: 'Lessons are validated step packs with protected hints. Implementation (editor/test check passed) and learner knowledge (explanation/review) are assessed separately. Temporary diagnostic lessons do not advance normal progress.',
    full: ['Use tutor_lesson_info operation=audit for portable authoring issues and operation=diagnostic for non-advancing evaluation.', 'operation=assessment separates implementation from knowledge. Statuses include not-started, in-progress, partial, ready-to-advance, complete and prerequisite-blocked.', 'A reviewCheckpoint step requires learner confirmation outside mere evidence; do not auto-advance it.', 'Deferred gameplay/content/tutor issues can be recorded and resolved separately from learner progress using tutor_deferred_issue with explicit approval.', 'Input and camera observations are evidence of what the Editor/device reported, not proof that gameplay consumed the input.'].join('\n')
  },
  inspection: {
    title: 'Read-only inspection scopes',
    summary: 'inspect.input, camera, performance, editor, assets, settings, subsystems, collaboration, capabilities, all. Every scope is bounded and read-only; inspect.all is wider and larger.',
    full: ['tutor_inspect accepts one scope without the inspect. prefix.', 'input: cursor/focus, Input System presence, PlayerInput schemes/runtime actions and bounded mouse/motion snapshots.', 'camera: Camera list and optional reflection-only Cinemachine brain/virtual camera fields.', 'performance: frame timing, memory, GC, draw/triangle counts, scene physics counts and bounded samples with comparison.', 'editor: scene hierarchy (bounded), console ring, Game/Scene view, selection, undo, serialized properties, assets and prefab relationship diagnostics.', 'assets/settings/subsystems/collaboration: bounded project inventory, settings, optional subsystem adapters and safety policy.', 'Prefer a narrow scope first. Output is capped; inspect.all may truncate.'].join('\n')
  },
  evidence: {
    title: 'Structured evidence interpretation',
    summary: 'Reports contain items (compact text), evidence (category/subject/observation/actual/expected/unit/status/source/timestampUtc) and may include checks, measurements, limitations and blockedDependents.',
    full: ['Treat measured/observed values as facts with the reported source and timestamp. Treat inferred explanations and hypothesis fields as candidates to test.', 'Respect limitations and observation bounds; absence of evidence is not evidence of absence.', 'For runtime assertions read passed, kind, component, property, actual, expected, unit, tolerance, explanationBasis and likelyCause.', 'Before/after phases, measurements and logs are bounded samples, not continuous traces.', 'Cite concrete values rather than only saying something looks correct.'].join('\n')
  },
  collaboration: {
    title: 'Collaboration and permission safety',
    summary: 'Scene Fusion/collaboration guard blocks unsafe Play mode/input/verify actions while other developers may be present. Project mutations are absent from MCP; task scopes and local trust are required for gated actions.',
    full: ['Use tutor_inspect scope=collaboration to read mode, connected state, play owner, blocked actions, safe operations and policy.', 'Never attempt to bypass COLLABORATION_BLOCKED, AUTH_FAILED or SCOPE_REQUIRED responses; explain the boundary and use read-only alternatives or ask the learner.', 'tutor_task requires local trust plus approved=true. Scopes are capability-based (playmode, input), client-bound and time-bounded (1-3600 seconds). task.end removes the client scopes.', 'Do not repeat mutating requests after an interruption; recover by request id or ask the learner.', 'Never request or print trust keys.'].join('\n')
  },
  troubleshooting: {
    title: 'Troubleshooting connection and verification',
    summary: 'Check tutor_status. If no Editor: open the Unity project with Tutor Study installed and wait for bridge heartbeat. If protocol/auth errors: use bridge diagnostics and local Trust settings; never edit trust files manually.',
    full: ['No project path: pass --project to the MCP server or configure one Editor. status lists discovered Editors and heartbeat age.', 'Protocol mismatch: this server supports MCP protocols ' + PROTOCOLS.join(', ') + ' and negotiates a compatible version with the client. The file bridge protocol is versioned separately.', 'Editor reads/actions disabled or AUTH_FAILED/SCOPE_REQUIRED: ask the learner to enable the needed permission in Tutor Study Trust/Settings or begin an approved bounded task scope.', 'Stale or pending request: inspect tutor_status and use bridge recovery by id; do not resend a mutating request with a new id.', 'If a tool result is truncated, narrow the inspection scope or use documented summaries.'].join('\n')
  },
  fallback: {
    title: 'Fallback onboarding for partial MCP clients',
    summary: 'Clients without MCP can use the bundled local bridge CLI (node bridge.mjs discover/status/send/recover) or a handoff document. Partial MCP clients can use only tutor_status and tutor_guide, then follow bridge CLI steps.',
    full: ['MCP-capable clients: run this script from any MCP client configuration or use --print-config --client <client> --project <path>. Supported config templates: claude-desktop, claude-code, cursor, vscode, windsurf, opencode.', 'Partial MCP clients that only support tools: use tutor_status, tutor_guide, tutor_inspect and tutor_lesson_info; skip resources and prompts.', 'No MCP support: from the package Tools folder run `node bridge.mjs discover --json`, then `node bridge.mjs status --json`. Send read-only actions such as {"action":"inspect.input"} with `node bridge.mjs send --json <json> --project <path>`. Read-only lesson actions include catalog, lesson.current, lesson.assessment, lesson.issues, lesson.diagnostic and window.state.', 'Handoff prompt: "You are helping me use Tutor Study in my local Unity project. Read tutor_guide quickstart if MCP is available; otherwise use bridge.mjs status and read-only inspect/lesson requests. Wait for my approval before state-changing actions."', 'Never place trust keys in prompts, logs, config templates or shared documents.'].join('\n')
  },
  'client-config': {
    title: 'MCP client configuration guide',
    summary: 'Generate client-specific JSON with `node tutor-mcp.mjs --print-config --client <claude-desktop|claude-code|cursor|vscode|windsurf|opencode> --project <unity-project>` or call tutor_guide with topic=client-config and client=<name>.',
    full: ['All supported clients launch this stdio server with Node and pass the Unity project path if configured. If the project is omitted, the server discovers the single live Tutor Editor.', 'claude-desktop/cursor/windsurf use an mcpServers entry with command and args.', 'vscode uses .vscode/mcp.json with servers and type=stdio.', 'claude-code prints a `claude mcp add` command.', 'opencode uses an mcp entry with type=local and a command array.', 'Copy the printed path to the packaged Tools/tutor-mcp.mjs or the repository TutorTools/tutor-mcp.mjs. Restart the AI client after changing config. Local trust remains separate from client configuration.'].join('\n')
  },
  handoff: {
    title: 'Fresh-conversation handoff prompt',
    summary: 'Copy this prompt into a new AI conversation with the Tutor MCP configured: You are helping me learn Unity with Tutor Study. Start by calling tutor_status and tutor_guide(topic=quickstart, depth=summary). Use read-only tools first; never claim completion without evidence; ask before any approved/show approved=true action.',
    full: ['You are pairing with me as a Unity tutor using the Tutor Study MCP server. I may be new to the project.', 'Start with tutor_status. If no Editor is live, explain how to start it using tutor_guide troubleshooting and stop guessing.', 'Read tutor_guide quickstart (summary depth) and tutor_lesson_info current/assessment. If there is no current lesson, show the catalog and help me choose.', 'For each step: inspect only relevant scopes, state one concrete next action for me, wait for me to do it, then re-check with evidence. Separate measured facts from hypotheses.', 'Use state-changing tools only when I explicitly approve; pass approved=true only then. Respect collaboration/auth/scope errors. Never ask for or print trust keys, never reveal unrevealed hints, and never claim success without tool evidence.'].join('\n')
  },
  'bridge-protocol': {
    title: 'Bridge and MCP protocol compatibility',
    summary: 'MCP transport: stdio, newline-delimited JSON-RPC 2.0. MCP protocol versions: ' + PROTOCOLS.join(', ') + '. Tutor file bridge manifests carry protocolVersion and capabilities; this server reports both negotiated versions in tutor_status.',
    full: ['MCP initialize negotiates protocolVersion and advertises tools, resources, prompts and logging capabilities. tools/list, resources/list/read/templates/list and prompts/list/get are supported. Notifications receive no reply.', 'Tool results are bounded to 24000 characters; guide documents to 12000. Errors use MCP tool result isError=true for expected tool failures.', 'The lower file bridge is versioned independently (tutor-study-bridge-2) and validates requests in the Unity Editor. This server never bypasses bridge authorization.', 'Dynamic capability discovery: tutor_status returns this server\'s tool/resource/prompt names, negotiated MCP protocol, supported versions and the live bridge capabilities/state.'].join('\n')
  }
};

function clientConfig(client, project) {
  const script = path.resolve(fileURLToPath(import.meta.url));
  const args = [script]; if (project) args.push('--project', path.resolve(project));
  const entry = {command: 'node', args};
  const c = String(client || '').toLowerCase();
  if (c === 'claude-code') return {client: c, command: 'claude mcp add tutor-study -- node ' + args.map(a => JSON.stringify(a)).join(' '), note: 'Run once; restart the conversation afterward.'};
  if (c === 'vscode') return {client: c, target: '.vscode/mcp.json', config: {servers: {'tutor-study': {type: 'stdio', ...entry}}}};
  if (c === 'opencode') return {client: c, target: 'opencode.json', config: {mcp: {'tutor-study': {type: 'local', command: ['node', ...args], enabled: true}}}};
  if (c === 'claude-desktop' || c === 'cursor' || c === 'windsurf') return {client: c, target: c === 'claude-desktop' ? 'claude_desktop_config.json' : c === 'cursor' ? '~/.cursor/mcp.json' : 'mcp_config.json', config: {mcpServers: {'tutor-study': entry}}};
  throw new Error('Unsupported client. Choose claude-desktop, claude-code, cursor, vscode, windsurf or opencode.');
}

if (flag('help') || flag('h')) {
  console.log('Tutor Study MCP stdio server ' + VERSION + '\nUsage: node tutor-mcp.mjs [--project <UnityProject>] [--print-config --client <name> [--project <path>]]\nSpeaks MCP JSON-RPC over stdio. No trust key is ever printed.');
  process.exit(0);
}
if (flag('print-config')) {
  try { console.log(JSON.stringify(clientConfig(arg('client', 'claude-desktop'), projectArg), null, 2)); process.exit(0); }
  catch (e) { console.error(e.message); process.exit(1); }
}

function clip(text, limit) { const s = String(text ?? ''); if (s.length <= limit) return s; const note = '\n[tutor-mcp truncated at ' + limit + ' chars; narrow the request or use a summary]'; return s.slice(0, Math.max(0, limit - note.length)) + note; }
function makeId() { return crypto.randomBytes(16).toString('hex'); }
function runBridge(argv) {
  if (!fs.existsSync(bridgePath)) return {exitCode: 2, stdout: '', stderr: 'bridge.mjs not found beside tutor-mcp.mjs'};
  const r = spawnSync(process.execPath, [bridgePath, ...argv], {encoding: 'utf8', timeout: 70000, maxBuffer: 4 * 1024 * 1024, windowsHide: true});
  return {exitCode: r.status ?? 1, stdout: r.stdout || '', stderr: r.stderr || ''};
}
function parseJson(text) { try { return JSON.parse(text); } catch { return null; } }
function bridgeStatus(project) {
  const a = ['status', '--json']; if (project || projectArg) a.push('--project', project || projectArg);
  const r = runBridge(a); const data = parseJson(r.stdout);
  return data || {health: 'unavailable', error: (r.stderr || r.stdout || 'Bridge status unavailable').trim()};
}
function sendBridge(payload, project) {
  const a = ['send', '--json', JSON.stringify(payload), '--timeout', '45'];
  const p = project || projectArg; if (p) a.push('--project', p);
  const r = runBridge(a); const data = parseJson(r.stdout);
  return {exitCode: r.exitCode, response: data, stderr: r.stderr};
}
function compactResponse(obj, originalChars) {
  const pick = {};
  for (const k of ['id','status','detail','unity','tutorVersion','projectPath','protocolVersion','errorCode','state','playing','dirty','busy','supported','readsEnabled','actionsEnabled','trusted','retryable'])
    if (obj[k] !== undefined) pick[k] = obj[k];
  pick.compacted = true;
  pick.originalChars = originalChars;
  pick.note = 'Response exceeded the MCP result bound; this is a valid-JSON bounded summary. Re-run a narrower scope or use tutor_guide summaries.';
  if (Array.isArray(obj.items)) { pick.itemCount = obj.items.length; pick.items = obj.items.slice(0, 120); }
  if (Array.isArray(obj.capabilities)) pick.capabilities = obj.capabilities.slice(0, 64);
  if (obj.inspection && typeof obj.inspection === 'object') {
    const i = obj.inspection;
    pick.inspection = {schema: i.schema, version: i.version, scope: i.scope, editorState: i.editorState,
      capabilities: i.capabilities, limitations: (i.limitations || []).slice(0, 24), blockedDependents: (i.blockedDependents || []).slice(0, 24),
      itemCount: (i.items || []).length, evidenceCount: (i.evidence || []).length,
      items: (i.items || []).slice(0, 120), evidence: (i.evidence || []).slice(0, 48)};
    if (i.performance) pick.inspection.performanceSummary = {schema: i.performance.schema, fps: i.performance.fps, frame: i.performance.frame, managedBytes: i.performance.managedBytes, sampleCount: i.performance.sampleCount, comparison: i.performance.comparison};
    if (i.editorDetails) pick.inspection.editorSummary = {schema: i.editorDetails.schema, hierarchyCount: i.editorDetails.hierarchyCount, hierarchyTruncated: i.editorDetails.hierarchyTruncated, missingScriptCount: i.editorDetails.missingScriptCount, brokenReferenceCount: i.editorDetails.brokenReferenceCount};
    if (i.subsystems) pick.inspection.subsystemSummary = {schema: i.subsystems.schema, adapters: (i.subsystems.adapters || []).map(a => ({name: a.name, status: a.status, objectCount: a.objectCount, summary: a.summary}))};
  }
  if (obj.evidence && typeof obj.evidence === 'object' && !Array.isArray(obj.evidence)) {
    const e = obj.evidence;
    pick.evidence = {schema: e.schema, action: e.action, status: e.status, bounded: e.bounded, summary: e.summary,
      bounds: e.bounds, categories: e.categories, values: (e.values || []).slice(0, 16), observations: (e.observations || []).slice(0, 16),
      explanations: (e.explanations || []).slice(0, 16), hypotheses: (e.hypotheses || []).slice(0, 16),
      prereqCount: (e.prerequisites || []).length, blockedCount: (e.blockedDependents || []).length, followUpCount: (e.followUpChecks || []).length, logCount: (e.logs || []).length};
  }
  if (obj.checks) pick.checks = obj.checks.slice(0, 16);
  if (obj.environment && typeof obj.environment === 'object') { const v = obj.environment; pick.environment = {schema: v.schema, packageVersion: v.packageVersion, packageSource: v.packageSource, packageResolved: v.packageResolved, packageResolvedPath: v.packageResolvedPath, nodeFound: v.nodeFound, nodeVersion: v.nodeVersion, nodeVersionSupported: v.nodeVersionSupported, mcpScriptPath: v.mcpScriptPath, mcpScriptExists: v.mcpScriptExists, bridgeFresh: v.bridgeFresh, bridgeVersion: v.bridgeVersion, trustConfigured: v.trustConfigured, readsEnabled: v.readsEnabled, actionsEnabled: v.actionsEnabled, checks: (v.checks || []).slice(0, 12), nextSteps: (v.nextSteps || []).slice(0, 8), limitations: (v.limitations || []).slice(0, 8), dependencies: (v.dependencies || []).slice(0, 12)}; }
  return pick;
}
function environmentText(result) {
  if (!result.response) return responseText(result);
  const r = result.response, e = r.environment;
  if (!e || typeof e !== 'object') return responseText(result);
  const full = JSON.stringify(r);
  const compact = {id: r.id, status: r.status, detail: r.detail, tutorVersion: r.tutorVersion, compacted: true, originalChars: full.length,
    note: 'Environment summary; call tutor_environment detail=full for checks, dependencies and next steps.',
    environment: {schema: e.schema, packageVersion: e.packageVersion, packageSource: e.packageSource, packageResolved: e.packageResolved,
      nodeFound: e.nodeFound, nodeVersion: e.nodeVersion, nodeVersionSupported: e.nodeVersionSupported,
      mcpScriptPath: e.mcpScriptPath, mcpScriptExists: e.mcpScriptExists, bridgeFresh: e.bridgeFresh, bridgeVersion: e.bridgeVersion,
      trustConfigured: e.trustConfigured, readsEnabled: e.readsEnabled, actionsEnabled: e.actionsEnabled,
      checkCount: (e.checks || []).length, passedChecks: (e.checks || []).filter(c => c.ok).length,
      checks: (e.checks || []).slice(0, 12).map(c => ({id: c.id, ok: c.ok, status: c.status}))}};
  return JSON.stringify(compact);
}
function responseText(result) {
  if (!result.response) return 'Bridge returned no JSON response. ' + (result.stderr || '').trim() + '\n' + (result.exitCode === 0 ? '' : 'Check Unity Editor connection with tutor_status.');
  const full = JSON.stringify(result.response);
  if (full.length <= MAX_RESULT) return full;
  try {
    const compact = compactResponse(result.response, full.length);
    let text = JSON.stringify(compact);
    for (let i = 0; text.length > MAX_RESULT && i < 20; i++) {
      const target = compact.inspection || compact;
      if (Array.isArray(target.items) && target.items.length > 1) target.items = target.items.slice(0, Math.max(1, Math.floor(target.items.length / 2)));
      else if (Array.isArray(target.evidence) && target.evidence.length > 1) target.evidence = target.evidence.slice(0, Math.max(1, Math.floor(target.evidence.length / 2)));
      else if (Array.isArray(compact.checks) && compact.checks.length > 1) compact.checks = compact.checks.slice(0, Math.max(1, Math.floor(compact.checks.length / 2)));
      else if (target.performanceSummary) delete target.performanceSummary;
      else if (target.editorSummary) delete target.editorSummary;
      else if (target.subsystemSummary) delete target.subsystemSummary;
      else if (compact.evidence) delete compact.evidence;
      else if (compact.capabilities) delete compact.capabilities;
      else if (Array.isArray(target.items) && target.items.length) target.items = [];
      else break;
      text = JSON.stringify(compact);
    }
    if (text.length <= MAX_RESULT) return text;
  } catch {}
  return clip(full, MAX_RESULT);
}
function responseError(result) {
  if (!result.response) return true;
  const s = result.response.status;
  return result.exitCode !== 0 || s === 'ERROR' || s === 'UNSUPPORTED';
}

const scopes = ['all', 'capabilities', 'input', 'camera', 'settings', 'performance', 'editor', 'assets', 'subsystems', 'collaboration'];
const TOOLS = [
  {
    name: 'tutor_environment', description: 'Read-only package, dependency, Node/MCP runtime, bridge freshness and self-service diagnostics with actionable next steps. Never returns secrets. Read-only.', readOnlyHint: true, destructiveHint: false, idempotentHint: true, openWorldHint: false,
    inputSchema: {type: 'object', properties: {project: {type: 'string'}, detail: {type: 'string', enum: ['summary', 'full'], default: 'summary'}}, additionalProperties: false}
  },
  {
    name: 'tutor_status', description: 'Discover live Tutor Editors, bridge health/version/capabilities, negotiated MCP protocol and this server\'s dynamic tools/resources/prompts. Read-only.', readOnlyHint: true, destructiveHint: false, idempotentHint: true, openWorldHint: false,
    inputSchema: {type: 'object', properties: {project: {type: 'string', description: 'Optional Unity project path when multiple Editors are live.'}}, additionalProperties: false}
  },
  {
    name: 'tutor_guide', description: 'Retrieve progressive Tutor Study documentation. Use depth=summary first to minimize context; full only when needed. Read-only.', readOnlyHint: true, destructiveHint: false,
    inputSchema: {type: 'object', properties: {topic: {type: 'string', enum: TOPICS, default: 'quickstart'}, depth: {type: 'string', enum: ['summary', 'full'], default: 'summary'}, client: {type: 'string', description: 'Optional client for client-config topic.'}, project: {type: 'string'}}, additionalProperties: false}
  },
  {
    name: 'tutor_inspect', description: 'Run a bounded read-only Unity inspection scope: input, camera, performance, editor, assets, settings, subsystems, collaboration, capabilities or all. Returns structured items/evidence/limitations. Read-only.', readOnlyHint: true, destructiveHint: false,
    inputSchema: {type: 'object', properties: {scope: {type: 'string', enum: scopes.map(s => s)}, project: {type: 'string'}}, required: ['scope'], additionalProperties: false}
  },
  {
    name: 'tutor_lesson_info', description: 'Read lesson catalog, current lesson, assessment (implementation vs knowledge), deferred issues, developer scope, portable audit, non-advancing diagnostic, or check one step. Read-only; never advances progress.', readOnlyHint: true, destructiveHint: false,
    inputSchema: {type: 'object', properties: {operation: {type: 'string', enum: ['catalog', 'current', 'assessment', 'audit', 'diagnostic', 'issues', 'developer', 'check'], default: 'current'}, lesson: {type: 'string', description: 'Lesson id, or JSON only for audit/diagnostic'}, lessonJson: {type: 'string', description: 'Optional portable lesson JSON for audit/diagnostic (max 65536 chars).'}, index: {type: 'integer', minimum: 0}, project: {type: 'string'}}, required: ['operation'], additionalProperties: false}
  },
  {
    name: 'tutor_window_state', description: 'Read whether the Tutor Study window is open, its current view (lessons/review), focus and filtered current-lesson lines. Hidden hint text is never returned. Read-only.', readOnlyHint: true, destructiveHint: false,
    inputSchema: {type: 'object', properties: {project: {type: 'string'}}, additionalProperties: false}
  },
  {
    name: 'tutor_runtime_assert', description: 'Evaluate read-only RuntimeChecks in the live Unity Play Mode (position, rotation yaw/pitch/roll, cameraMovement, input/focus, performance thresholds, projectSetting, etc.). Returns structured checks/evidence.', readOnlyHint: true, destructiveHint: false,
    inputSchema: {type: 'object', properties: {steps: {type: 'array', items: {type: 'object'}, description: 'RuntimeChecks.Step array.'}, project: {type: 'string'}}, required: ['steps'], additionalProperties: false}
  },
  {
    name: 'tutor_window_control', description: 'Control the Tutor Study window view: lessons, review, focus or refresh. Routine local UI action; no project or progress mutation.', readOnlyHint: false, destructiveHint: false, idempotentHint: true,
    inputSchema: {type: 'object', properties: {command: {type: 'string', enum: ['lessons', 'review', 'focus', 'refresh']}, project: {type: 'string'}}, required: ['command'], additionalProperties: false}
  },
  {
    name: 'tutor_lesson_action', description: 'Select the active lesson (changes current selection; requires learner approved=true). Checking a step is read-only. Does not reveal hidden hints.',
    readOnlyHint: false, destructiveHint: false,
    inputSchema: {type: 'object', properties: {operation: {type: 'string', enum: ['select', 'check']}, lesson: {type: 'string'}, index: {type: 'integer', minimum: 0}, approved: {type: 'boolean'}, project: {type: 'string'}}, required: ['operation'], additionalProperties: false}
  },
  {
    name: 'tutor_temp_lesson', description: 'Set (validate and activate) or clear a bounded temporary diagnostic lesson without advancing normal progress. Requires explicit learner approved=true.',
    readOnlyHint: false, destructiveHint: false,
    inputSchema: {type: 'object', properties: {operation: {type: 'string', enum: ['set', 'clear']}, lessonJson: {type: 'string'}, approved: {type: 'boolean'}, project: {type: 'string'}}, required: ['operation', 'approved'], additionalProperties: false}
  },
  {
    name: 'tutor_deferred_issue', description: 'Record or resolve a deferred gameplay/content/tutor issue without changing learner progress. Requires explicit learner approved=true.',
    readOnlyHint: false, destructiveHint: false,
    inputSchema: {type: 'object', properties: {operation: {type: 'string', enum: ['add', 'resolve']}, category: {type: 'string', enum: ['gameplay', 'tutor', 'lesson', 'content']}, summary: {type: 'string'}, lesson: {type: 'string'}, index: {type: 'integer', minimum: 0}, id: {type: 'string'}, resolution: {type: 'string'}, approved: {type: 'boolean'}, project: {type: 'string'}}, required: ['operation', 'approved'], additionalProperties: false}
  },
  {
    name: 'tutor_task', description: 'Begin or end a client-bound, time-bounded automation task scope for playmode/input capabilities. Requires local trust on the Editor and explicit learner approved=true; ttlSeconds 1-3600.',
    readOnlyHint: false, destructiveHint: false,
    inputSchema: {type: 'object', properties: {operation: {type: 'string', enum: ['begin', 'end']}, capabilities: {type: 'array', items: {type: 'string', enum: ['playmode', 'input']}, maxItems: 8}, ttlSeconds: {type: 'integer', minimum: 1, maximum: 3600}, approved: {type: 'boolean'}, project: {type: 'string'}}, required: ['operation', 'approved'], additionalProperties: false}
  }
];
const RESOURCE_DOCS = ['index', ...TOPICS];
function resources() {
  return RESOURCE_DOCS.map(topic => ({uri: 'tutor://docs/' + topic, name: 'tutor-' + topic, title: topic === 'index' ? 'Tutor Study documentation index' : DOCS[topic].title, description: topic === 'index' ? 'Lightweight progressive index; read one topic at a time.' : DOCS[topic].summary, mimeType: 'text/markdown'}));
}
const PROMPTS = [
  {name: 'start_tutor_lesson', title: 'Start a guided Tutor Study lesson', description: 'Onboard an AI tutor to discover status and guide the current Unity lesson.', arguments: [{name: 'lesson', description: 'Optional lesson id.', required: false}]},
  {name: 'diagnose_unity_issue', title: 'Diagnose a Unity issue with evidence', description: 'Guide bounded inspection and separate measured facts from hypotheses.', arguments: [{name: 'symptom', description: 'What the learner observes.', required: true}]},
  {name: 'review_unity_work', title: 'Review learner work before confirmation', description: 'Check implementation and ask the learner to explain before any review checkpoint confirmation.', arguments: [{name: 'focus', description: 'Optional focus area.', required: false}]}
];

function promptText(name, a) {
  if (name === 'start_tutor_lesson') return 'You are helping me learn Unity with Tutor Study. Start with tutor_status and tutor_guide(topic=quickstart, depth=summary).' + (a.lesson ? ' Select or inspect lesson "' + a.lesson + '".' : ' Read the lesson catalog/current lesson and assessment.') + ' Explain one small next step, wait for me to try it, then verify with read-only tools and evidence. Ask before any approved=true action; never reveal hidden hints or claim success without evidence.';
  if (name === 'diagnose_unity_issue') return 'Help me diagnose this Unity issue using Tutor Study: "' + String(a.symptom || '').slice(0, 500) + '". First check tutor_status. Run only relevant bounded read-only inspections, cite actual values/evidence, separate measured facts from inferred hypotheses, consider collaboration/focus/input limits, and propose one small test. Ask before any approved=true action.';
  if (name === 'review_unity_work') return 'Review my current Tutor Study work' + (a.focus ? ' with focus on ' + String(a.focus).slice(0, 200) : '') + '. Use read-only assessment, diagnostic and relevant inspection scopes; distinguish implementation checks from my knowledge. Ask me to explain key choices. Do not auto-confirm a reviewCheckpoint; I must confirm external review. Ask before any approved=true action.';
  return '';
}

const lessonOps = {
  catalog: {action: 'catalog'}, current: {action: 'lesson.current'}, issues: {action: 'lesson.issues'}, developer: {action: 'lesson.developer'}
};
async function callTool(name, a = {}) {
  const project = a.project || '';
  if (name === 'tutor_status') {
    const st = bridgeStatus(project);
    const bridge = {health: st.health, error: st.error, version: st.version, protocolVersion: st.protocolVersion, state: st.state, projectPath: st.projectPath, projectName: st.projectName, editorPid: st.editorPid, heartbeatAgeSeconds: st.heartbeatAgeSeconds, readsEnabled: st.readsEnabled, actionsEnabled: st.actionsEnabled, capabilities: st.capabilities, optionalDependencies: st.optionalDependencies, pendingRequestCount: (st.pendingRequests || []).length, trusted: st.auth ? !!st.auth.localTrustFile : undefined};
    const mem = process.memoryUsage(); const cpu = process.cpuUsage();
    return {text: JSON.stringify({server: {name: SERVER, version: VERSION, protocolVersion: state.protocolVersion, supportedProtocols: PROTOCOLS, initialized: state.initialized, requests: state.requests, memory: {rssBytes: mem.rss, heapUsedBytes: mem.heapUsed, externalBytes: mem.external}, cpu: {userMs: Math.round(cpu.user / 1000), systemMs: Math.round(cpu.system / 1000)}}, bridge, tools: TOOLS.map(t => t.name), resources: RESOURCE_DOCS.map(t => 'tutor://docs/' + t), prompts: PROMPTS.map(p => p.name), dynamicCapabilities: true}), error: false};
  }
  if (name === 'tutor_environment') { const r = sendBridge({id: makeId(), action: 'environment.status'}, project); return {text: a.detail === 'full' ? responseText(r) : environmentText(r), error: responseError(r)}; }
  if (name === 'tutor_guide') {
    const topic = String(a.topic || 'quickstart'); if (!DOCS[topic]) throw new Error('Unknown topic. Choose: ' + TOPICS.join(', '));
    const depth = a.depth === 'full' ? 'full' : 'summary';
    let text = '# ' + DOCS[topic].title + '\n\n' + (depth === 'full' ? DOCS[topic].full : DOCS[topic].summary) + '\n';
    if (topic === 'client-config' && a.client) text += '\n```json\n' + JSON.stringify(clientConfig(a.client, a.project || projectArg), null, 2) + '\n```\n';
    return {text: clip(text, MAX_DOC), error: false};
  }
  if (name === 'tutor_inspect') {
    const scope = String(a.scope || '').replace(/^inspect\./, ''); if (!scopes.includes(scope)) throw new Error('Invalid scope. Choose: ' + scopes.join(', '));
    const r = sendBridge({id: makeId(), action: 'inspect.' + scope}, project);
    return {text: responseText(r), error: responseError(r)};
  }
  if (name === 'tutor_lesson_info') {
    const op = String(a.operation || 'current'); let payload;
    if (lessonOps[op]) payload = {id: makeId(), action: lessonOps[op].action};
    else if (op === 'assessment') payload = {id: makeId(), action: 'lesson.assessment', lesson: a.lesson, index: a.index || 0};
    else if (op === 'audit' || op === 'diagnostic') payload = {id: makeId(), action: 'lesson.' + op, lesson: a.lesson, lessonJson: a.lessonJson, index: a.index || 0};
    else if (op === 'check') payload = {id: makeId(), action: 'check', lesson: a.lesson, index: a.index || 0};
    else throw new Error('Invalid lesson info operation');
    if (payload.lessonJson && payload.lessonJson.length > 65536) throw new Error('lessonJson exceeds 65536 characters');
    const r = sendBridge(payload, project);
    return {text: responseText(r), error: responseError(r)};
  }
  if (name === 'tutor_window_state') { const r = sendBridge({id: makeId(), action: 'window.state'}, project); return {text: responseText(r), error: responseError(r)}; }
  if (name === 'tutor_runtime_assert') {
    if (!Array.isArray(a.steps)) throw new Error('steps must be an array');
    const r = sendBridge({id: makeId(), action: 'runtime.assert', steps: a.steps}, project);
    return {text: responseText(r), error: responseError(r)};
  }
  if (name === 'tutor_window_control') {
    const c = String(a.command || ''); if (!['lessons', 'review', 'focus', 'refresh'].includes(c)) throw new Error('Invalid window command');
    const r = sendBridge({id: makeId(), action: 'window.control', target: c}, project);
    return {text: responseText(r), error: responseError(r)};
  }
  if (name === 'tutor_lesson_action') {
    const op = String(a.operation || ''); let payload;
    if (op === 'select') {
      if (a.approved !== true) throw new Error('Lesson selection changes state. Ask the learner, then retry with approved=true.');
      if (!a.lesson) throw new Error('lesson is required');
      payload = {id: makeId(), action: 'lesson.select', lesson: a.lesson, approved: true};
    } else if (op === 'check') payload = {id: makeId(), action: 'check', lesson: a.lesson, index: a.index || 0};
    else throw new Error('Invalid lesson action');
    const r = sendBridge(payload, project); return {text: responseText(r), error: responseError(r)};
  }
  if (name === 'tutor_temp_lesson') {
    if (a.approved !== true) throw new Error('Temporary lesson changes require explicit learner approval; retry with approved=true only after approval.');
    const op = String(a.operation || '');
    if (op === 'set') { if (!a.lessonJson || a.lessonJson.length > 65536) throw new Error('lessonJson is required and must be <=65536 chars'); const r = sendBridge({id: makeId(), action: 'lesson.temporary', lessonJson: a.lessonJson, approved: true}, project); return {text: responseText(r), error: responseError(r)}; }
    if (op === 'clear') { const r = sendBridge({id: makeId(), action: 'lesson.clearTemporary', approved: true}, project); return {text: responseText(r), error: responseError(r)}; }
    throw new Error('Invalid temporary lesson operation');
  }
  if (name === 'tutor_deferred_issue') {
    if (a.approved !== true) throw new Error('Recording or resolving deferred issues requires explicit learner approval; retry with approved=true only after approval.');
    const op = String(a.operation || '');
    if (op === 'add') {
      const r = sendBridge({id: makeId(), action: 'lesson.issue.add', category: a.category, summary: a.summary, lesson: a.lesson, index: a.index || 0, approved: true}, project);
      return {text: responseText(r), error: responseError(r)};
    }
    if (op === 'resolve') {
      if (!a.id) throw new Error('id is required');
      const r = sendBridge({id: makeId(), action: 'lesson.issue.resolve', target: a.id, summary: a.resolution || 'resolved', approved: true}, project);
      return {text: responseText(r), error: responseError(r)};
    }
    throw new Error('Invalid deferred issue operation');
  }
  if (name === 'tutor_task') {
    if (a.approved !== true) throw new Error('Task authorization requires explicit learner approval; retry with approved=true only after approval.');
    const op = String(a.operation || '');
    if (op === 'begin') {
      const caps = Array.isArray(a.capabilities) ? a.capabilities : []; if (!caps.length || caps.some(c => c !== 'playmode' && c !== 'input')) throw new Error('capabilities must contain playmode and/or input');
      const ttl = Number(a.ttlSeconds || 300); if (!Number.isInteger(ttl) || ttl < 1 || ttl > 3600) throw new Error('ttlSeconds must be 1-3600');
      const r = sendBridge({id: makeId(), action: 'task.begin', capabilities: caps, ttlSeconds: ttl, approved: true}, project);
      return {text: responseText(r), error: responseError(r)};
    }
    if (op === 'end') { const r = sendBridge({id: makeId(), action: 'task.end', approved: true}, project); return {text: responseText(r), error: responseError(r)}; }
    throw new Error('Invalid task operation');
  }
  throw new Error('Unknown tool: ' + name);
}

function send(msg) { process.stdout.write(JSON.stringify(msg) + '\n'); }
function ok(id, result) { send({jsonrpc: '2.0', id, result}); }
function fail(id, code, message) { send({jsonrpc: '2.0', id, error: {code, message}}); }
function readResource(uri) {
  const m = /^tutor:\/\/docs\/([a-z-]+)$/.exec(uri || ''); if (!m) throw new Error('Unknown resource URI');
  const topic = m[1];
  if (topic === 'index') return {contents: [{uri, mimeType: 'text/markdown', text: '# Tutor Study progressive docs\nUse tutor_guide(topic, depth=summary) first; choose one topic when needed.\n\n' + TOPICS.map(t => '- tutor://docs/' + t + ' — ' + DOCS[t].summary).join('\n') + '\n'}]};
  if (!DOCS[topic]) throw new Error('Unknown document topic');
  return {contents: [{uri, mimeType: 'text/markdown', text: clip('# ' + DOCS[topic].title + '\n\n' + DOCS[topic].full + '\n', MAX_DOC)}]};
}

async function handle(msg) {
  if (!msg || typeof msg !== 'object' || msg.jsonrpc !== '2.0' || typeof msg.method !== 'string') { if (msg && msg.id !== undefined) fail(msg.id, -32600, 'Invalid Request'); return; }
  const {id, method, params = {}} = msg; const isNotification = id === undefined;
  if (method === 'initialize') {
    const requested = params.protocolVersion; const negotiated = PROTOCOLS.includes(requested) ? requested : PROTOCOLS[0];
    state.protocolVersion = negotiated; state.initialized = true;
    ok(id, {protocolVersion: negotiated, capabilities: {tools: {listChanged: false}, resources: {subscribe: false, listChanged: false}, prompts: {listChanged: false}, logging: {}}, serverInfo: {name: SERVER, title: 'Tutor Study', version: VERSION}, instructions: INSTRUCTIONS});
    return;
  }
  if (isNotification) return;
  if (method === 'ping') return ok(id, {});
  if (method === 'tools/list') return ok(id, {tools: TOOLS});
  if (method === 'resources/list') return ok(id, {resources: resources()});
  if (method === 'resources/templates/list') return ok(id, {resourceTemplates: [{uriTemplate: 'tutor://docs/{topic}', name: 'tutor-doc-topic', description: 'One progressive Tutor Study topic from tutor://docs/index.', mimeType: 'text/markdown'}]});
  if (method === 'resources/read') { try { return ok(id, readResource(params.uri)); } catch (e) { return fail(id, -32002, e.message); } }
  if (method === 'prompts/list') return ok(id, {prompts: PROMPTS});
  if (method === 'prompts/get') {
    const p = PROMPTS.find(x => x.name === params.name); if (!p) return fail(id, -32602, 'Unknown prompt');
    const a = params.arguments || {};
    if (params.name === 'diagnose_unity_issue' && !a.symptom) return fail(id, -32602, 'symptom is required');
    return ok(id, {description: p.description, messages: [{role: 'user', content: {type: 'text', text: promptText(params.name, a)}}]});
  }
  if (method === 'logging/setLevel') return ok(id, {});
  if (method === 'tools/call') {
    state.requests++;
    const tool = TOOLS.find(t => t.name === params.name); if (!tool) return fail(id, -32602, 'Unknown tool: ' + params.name);
    try {
      const r = await callTool(tool.name, params.arguments || {});
      ok(id, {content: [{type: 'text', text: clip(r.text, MAX_RESULT)}], isError: !!r.error});
    } catch (e) {
      ok(id, {content: [{type: 'text', text: 'Tutor MCP tool error: ' + (e && e.message ? e.message : String(e)) + '\nSee tutor_guide topic=troubleshooting.'}], isError: true});
    }
    return;
  }
  fail(id, -32601, 'Method not found: ' + method);
}

let buffer = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', chunk => {
  buffer += chunk;
  let i;
  while ((i = buffer.indexOf('\n')) >= 0) {
    const line = buffer.slice(0, i).trim(); buffer = buffer.slice(i + 1);
    if (!line) continue;
    let msg; try { msg = JSON.parse(line); } catch { fail(null, -32700, 'Parse error'); continue; }
    handle(msg).catch(e => { if (msg && msg.id !== undefined) fail(msg.id, -32603, e && e.message ? e.message : String(e)); });
  }
});
process.stdin.on('end', () => { process.exit(0); });
