#!/usr/bin/env node
// Local discovery and file-bridge client for Tutor Study 1.5.2.
// No network access and no hardcoded project paths.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';

function arg(name, fallback = null) {
  const i = process.argv.indexOf(name);
  return i >= 0 && i + 1 < process.argv.length ? process.argv[i + 1] : fallback;
}
function has(name) { return process.argv.includes(name); }
function registryDir() {
  if (process.env.UNITYTUTOR_REGISTRY) return process.env.UNITYTUTOR_REGISTRY;
  if (process.platform === 'win32') return path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'), 'UnityTutor', 'editors');
  if (process.platform === 'darwin') return path.join(os.homedir(), 'Library', 'Application Support', 'UnityTutor', 'editors');
  return path.join(process.env.XDG_DATA_HOME || path.join(os.homedir(), '.local', 'share'), 'UnityTutor', 'editors');
}
function canonical(p) { return path.resolve(p).replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase(); }
function readJson(file) { try { return JSON.parse(fs.readFileSync(file, 'utf8')); } catch { return null; } }
function projectManifest(project) {
  if (!project) return null;
  return readJson(path.join(path.resolve(project), 'Library', 'TutorStudy', 'bridge.json'));
}
function discoverEditors(project = null) {
  const found = new Map();
  if (project) {
    const m = projectManifest(project);
    if (m) found.set(canonical(m.projectPath), m);
  } else {
    const manifest = projectManifest(process.env.UNITY_PROJECT_PATH || process.cwd());
    if (manifest) found.set(canonical(manifest.projectPath), manifest);
    let files = [];
    try { files = fs.readdirSync(registryDir()).filter(f => f.endsWith('.json')); } catch {}
    for (const file of files) {
      const m = readJson(path.join(registryDir(), file));
      if (!m || !m.projectPath || !m.heartbeatUnix) continue;
      if (Date.now() / 1000 - m.heartbeatUnix > 120) continue;
      const local = projectManifest(m.projectPath);
      if (!local || local.projectPath !== m.projectPath) continue;
      found.set(canonical(m.projectPath), {...m, ...local});
    }
  }
  return [...found.values()].filter(m => Date.now() / 1000 - m.heartbeatUnix <= 120);
}
function chooseEditor() {
  let editors = discoverEditors(arg('--project'));
  if (arg('--project')) {
    const wanted = canonical(arg('--project'));
    editors = editors.filter(m => canonical(m.projectPath) === wanted);
  }
  if (editors.length === 0) throw new Error('No active Tutor Study Editor found. Open the project and enable trust or check that the Editor heartbeat is fresh.');
  if (editors.length > 1) throw new Error('Multiple active Tutor Study Editors found. Pass --project <path> to choose one: ' + editors.map(e => e.projectPath).join(', '));
  return editors[0];
}
function requestId() { return crypto.randomBytes(16).toString('hex'); }
function trustFor(projectPath) {
  const file = path.join(projectPath, 'UserSettings', 'TutorStudy', 'trust.json');
  const t = readJson(file);
  return t && t.enabled && t.clientId && t.trustKey ? {clientId: t.clientId, trustKey: t.trustKey} : null;
}
async function sendRequest(editor, request, timeoutMs = 45000) {
  const dir = editor.requestDirectory || path.join(editor.projectPath, 'Library', 'TutorStudy');
  fs.mkdirSync(dir, {recursive: true});
  const id = requestId();
  const client = {...request, id};
  const trust = has('--anonymous') ? null : trustFor(editor.projectPath);
  if (trust && !client.clientId && !client.trustKey) Object.assign(client, trust);
  const requestFile = path.join(dir, 'request.json');
  const staging = path.join(dir, id + '.request.tmp');
  fs.writeFileSync(staging, JSON.stringify(client));
  try { fs.renameSync(staging, requestFile); }
  catch (e) { try { fs.unlinkSync(staging); } catch {} throw new Error('Request file is busy or already pending in ' + dir + '. Wait and retry with a fresh request.'); }
  const responseFile = path.join(dir, id + '.json');
  const deadline = Date.now() + Number(arg('--timeout', timeoutMs));
  let last = null;
  while (Date.now() < deadline) {
    if (fs.existsSync(responseFile)) {
      const response = readJson(responseFile);
      if (response && response.id === id && response.status !== 'RUNNING') return response;
      last = response;
    }
    await new Promise(r => setTimeout(r, 100));
  }
  if (last) return last;
  throw new Error('Timed out waiting for response ' + id + '. Inspect ' + responseFile + ' and bridge.diagnostics before retrying.');
}
function usage() {
  console.log(`Usage:
  node TutorTools/bridge.mjs discover [--project <path>] [--json]
  node TutorTools/bridge.mjs status [--project <path>] [--anonymous]
  node TutorTools/bridge.mjs send <request.json> [--project <path>] [--anonymous] [--timeout <ms>]
  node TutorTools/bridge.mjs send --json '<json>' [--project <path>] [--anonymous]

The helper reads the Editor manifest at <project>/Library/TutorStudy/bridge.json
or the local machine registry, attaches local trust credentials from
UserSettings/TutorStudy/trust.json when present (unless --anonymous), assigns a
fresh request id, writes request.json atomically and waits for the final
<id>.json response. It never prints the trust credential.`);
}
const command = process.argv[2] || '';
if (command === 'discover') {
  const editors = discoverEditors(arg('--project'));
  if (has('--json')) console.log(JSON.stringify(editors, null, 2));
  else if (editors.length === 0) console.log('No active Tutor Study Editor found.');
  else for (const e of editors) console.log(`${e.projectPath}  version=${e.version}  pid=${e.editorPid}  state=${e.state}  heartbeat=${e.heartbeatUnix}  trusted=${e.trustConfigured}  inputSystem=${e.inputSystem}`);
} else if (command === 'status') {
  const editor = chooseEditor();
  const response = await sendRequest(editor, {action: 'status'});
  console.log(JSON.stringify(response, null, 2));
} else if (command === 'send') {
  const editor = chooseEditor();
  let request;
  const inline = arg('--json');
  if (inline) request = JSON.parse(inline);
  else {
    const file = process.argv[3];
    if (!file || file.startsWith('--')) throw new Error('request JSON file or --json is required');
    request = JSON.parse(fs.readFileSync(file, 'utf8'));
  }
  const response = await sendRequest(editor, request);
  console.log(JSON.stringify(response, null, 2));
} else {
  usage();
  if (command) process.exitCode = 1;
}
