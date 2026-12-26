#!/usr/bin/env node
// Portable path and live compatibility verification for Tutor Study.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn, spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const server = process.env.TUTOR_MCP_SERVER || path.join(here, 'tutor-mcp.mjs');
const argv = process.argv.slice(2);
function arg(name) { const i = argv.indexOf('--' + name); return i >= 0 && i < argv.length - 1 ? argv[i + 1] : ''; }
const project = arg('project');
let passed = 0, failed = 0;
async function check(name, fn) {
  try { const r = await fn(); passed++; console.log('PASS ' + name + (typeof r === 'string' ? ' :: ' + r : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : e)); }
}
function assert(x, m) { if (!x) throw new Error(m || 'assertion failed'); }
const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'Tutor Compatibility שלום '));

class Client {
  constructor(args) {
    this.child = spawn(process.execPath, [server, ...args], {cwd: root, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true});
    this.id = 1; this.pending = new Map(); this.buf = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', d => {
      this.buf += d; let i;
      while ((i = this.buf.indexOf('\n')) >= 0) {
        const line = this.buf.slice(0, i).trim(); this.buf = this.buf.slice(i + 1); if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) { const p = this.pending.get(msg.id); this.pending.delete(msg.id); msg.error ? p.reject(new Error(msg.error.message)) : p.resolve(msg.result); }
      }
    });
  }
  req(method, params = {}) { const id = this.id++; return new Promise((resolve, reject) => { this.pending.set(id, {resolve, reject}); this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n'); }); }
  close() { try { this.child.stdin.end(); } catch {} try { this.child.kill(); } catch {} }
}
const textOf = r => (r.content || []).map(x => x.text || '').join('\n');

async function main() {
  try {
    await check('offline client config preserves Unicode and spaces path', () => {
      const r = spawnSync(process.execPath, [server, '--print-config', '--client', 'vscode', '--project', temp], {encoding: 'utf8'});
      assert(r.status === 0, r.stderr || r.stdout); const cfg = JSON.parse(r.stdout);
      assert(cfg.client === 'vscode' && /mcp\.json$/.test(cfg.target)); const s = cfg.config.servers['tutor-study'];
      assert(s.type === 'stdio' && s.command === 'node'); assert(s.args.includes(path.resolve(temp)));
      assert(s.args.some(a => /tutor-mcp\.mjs$/.test(a))); assert(!r.stdout.includes('trustKey'));
      return 'unicode/space args preserved';
    });
    await check('archive/docs record verified and unverified compatibility matrix', () => {
      const matrix = fs.readFileSync(path.join(root, 'docs', 'tutor-compatibility.md'), 'utf8');
      const arch = fs.readFileSync(path.join(root, 'docs', 'tutor-compatibility-architecture.md'), 'utf8');
      for (const token of ['Windows', 'macOS', 'Linux', '6000.3.28f1']) assert(matrix.includes(token), 'matrix missing ' + token);
      for (const token of ['tutor-compatibility-1', 'WindowsEditor', '6000.3.28f1', 'TUTOR_STUDY_RUNTIME_PATH', 'NODE_RUNTIME_UNSUPPORTED']) assert(arch.includes(token), 'architecture missing ' + token);
      return 'documented boundaries';
    });
    if (project) {
      const c = new Client(['--project', project]);
      try {
        await c.req('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'compat-test', version: '1'}});
        const live = await c.req('tools/call', {name: 'tutor_compatibility', arguments: {project}});
        await check('live tutor_compatibility compact report has verified matrix and no secrets', () => {
          const t = textOf(live); assert(!live.isError, t.slice(0, 500)); assert(t.length <= 24000, 'too large ' + t.length);
          const r = JSON.parse(t), x = r.compatibility;
          assert(x.schema === 'tutor-compatibility-1' && /^\d+\.\d+\.\d+$/.test(x.version) && x.readOnly === true && x.bounded === true && x.optionalIsolation === true && x.degradationSafe === true);
          assert(x.unityCompatibility === 'verified' && x.platformCompatibility === 'verified' && x.verifiedPlatforms.includes('WindowsEditor'));
          assert(x.matrix.length >= 6 && x.capabilities.length >= 10 && x.capabilities.length <= 24 && x.paths.length <= 8);
          assert(x.paths.some(p => p.kind === 'runtime-storage' && p.valid === true)); assert(x.paths.every(p => p.normalized === undefined));
          assert(x.errorManifest.length === 10 && x.errorManifest.every(e => e.code && e.recovery)); assert(x.runtimePathOverrideProvided === false);
          assert(!/trustKey/.test(t) && !t.includes(project) && !/F:\\UnityProjects/.test(t));
          return 'version=' + x.version + ' overall=' + x.overall + ' chars=' + t.length;
        });
        const overridePath = path.join(temp, 'runtime storage');
        const override = await c.req('tools/call', {name: 'tutor_compatibility', arguments: {runtimePath: overridePath, project}});
        await check('live runtimePath override validates Unicode/spaces without creating directory', () => {
          const t = textOf(override); assert(!override.isError, t.slice(0, 400)); const x = JSON.parse(t).compatibility;
          const rp = x.paths.find(p => p.kind === 'runtime-storage'); assert(rp && rp.valid === true && rp.spaces === true && rp.unicode === true, JSON.stringify(rp));
          assert(x.runtimePathMode === 'configurable-override' && x.runtimePathOverrideProvided === true);
          assert(!fs.existsSync(overridePath)); assert(!t.includes(project) && !/trustKey/.test(t));
          return 'unicode/spaces path valid, no directory created';
        });
        const bad = await c.req('tools/call', {name: 'tutor_compatibility', arguments: {runtimePath: 'C:/Temp/../escape', project}});
        await check('live invalid runtime path reports invalid check without mutation', () => {
          const t = textOf(bad); assert(!bad.isError, t.slice(0, 400)); const x = JSON.parse(t).compatibility;
          const rp = x.paths.find(p => p.kind === 'runtime-storage'); assert(rp && rp.valid === false); return 'invalid path reported';
        });
      } finally { c.close(); }
    }
  } finally {
    try { fs.rmSync(temp, {recursive: true, force: true}); } catch {}
  }
  console.log('COMPATIBILITY_TESTS passed=' + passed + ' failed=' + failed + (project ? ' project=' + project : ' offline'));
  if (failed) process.exitCode = 1;
}
main().catch(e => { console.error(e && e.stack ? e.stack : e); process.exitCode = 1; });
