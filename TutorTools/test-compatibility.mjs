#!/usr/bin/env node
// Portable path and live compatibility verification for Tutor Study.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn, spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {
  extractCompilationErrors, inspectPackageArchive, probeNode, resolveUnityTarget, sha256File,
  unityCandidates, verifyCompatibilityMatrix
} from './compatibility-harness.mjs';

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
    await check('source-evidenced capability matrix matches package, project and verified boundary', () => {
      const checked = verifyCompatibilityMatrix(root);
      assert(checked.schema === 'tutor-compatibility-capability-matrix-1' && checked.rows >= 10);
      assert(checked.declaredUnity === '6000.3' && checked.verifiedEditor === '6000.3.28f1' && checked.projectEditor === '6000.3.28f1');
      assert(checked.targetMatrix.some(t => t.version === '6000.3.28f1' && t.status === 'verified-local-baseline'));
      assert(checked.targetMatrix.some(t => t.version === '7000.0.0b2' && t.status === 'installed-beta-isolated-probe'));
      assert(checked.optionalDependencies >= 6 && checked.packageDependencies === 4);
      return 'rows=' + checked.rows + ' optional=' + checked.optionalDependencies + ' targets=' + checked.targetMatrix.length;
    });
    await check('archive inspection reads real package metadata and portable helpers handle paths/errors', () => {
      const pkgSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
      const version = (pkgSource.match(/version:\s*'([^']+)'/) || [])[1];
      const archive = path.join(root, 'TutorTools', 'Releases', `com.tutorstudy.editor-${version}.tgz`);
      const before = sha256File(archive);
      const inspected = inspectPackageArchive(archive);
      assert(inspected.packageName === 'com.tutorstudy.editor' && inspected.packageVersion === version && inspected.unity === '6000.3');
      assert(inspected.entries > 100 && inspected.bytes > 100000 && /^[0-9a-f]{64}$/.test(inspected.sha256));
      assert(inspected.sha256 === before && sha256File(archive) === before, 'registered archive changed during inspection');
      assert(unityCandidates('6000.3.28f1', {platform: 'darwin', home: '/Users/Test User'})
        .some(p => p.includes('Unity.app') && p.includes('6000.3.28f1')));
      assert(unityCandidates('6000.3.28f1', {platform: 'linux', home: '/home/Test User'})
        .some(p => p.includes('Editor') && p.includes('6000.3.28f1')));
      assert(unityCandidates('6000.3.28f1', {platform: 'win32', env: {ProgramFiles: 'C:\\Program Files', LOCALAPPDATA: 'C:\\Users\\Test\\AppData\\Local'}})
        .some(p => p.endsWith(path.join('6000.3.28f1', 'Editor', 'Unity.exe'))));
      const errors = extractCompilationErrors('Assets/A.cs(1,2): error CS1002: ; expected\r\n' +
        'Assets/A.cs(1,2): error CS1002: ; expected\r\nAssets/B.cs(4,5): error CS0103: missing name\r\n' +
        'normal log line\n' + 'x'.repeat(400) + ': error CS9999: overflow');
      assert(errors.length === 3 && errors[0].includes('CS1002') && errors[2].includes('CS9999') && errors.every(e => e.length <= 320));
      const many = Array.from({length: 27}, (_, i) => `Assets/S${i}.cs(1,1): error CS0619: obsolete ${i}`).join('\r\n');
      assert(extractCompilationErrors(many).length === 27, 'default compilation-error extraction must not truncate at 20');
      assert(extractCompilationErrors(many, {limit: 5}).length === 5, 'explicit compilation-error limit must stay bounded');
      const node = probeNode();
      assert(node.found && node.supported && node.version === process.version, 'current Node runtime not detected');
      const fakeRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'Tutor Harness שלום '));
      try {
        const exeDir = path.join(fakeRoot, '7000.0.0b2', 'Editor');
        fs.mkdirSync(exeDir, {recursive: true});
        const fakeExe = path.join(exeDir, process.platform === 'win32' ? 'Unity.exe' : 'Unity');
        fs.writeFileSync(fakeExe, 'fixture placeholder; prepare-only never executes it');
        if (process.platform !== 'win32') fs.chmodSync(fakeExe, 0o755);
        const resolved = resolveUnityTarget({unityPath: fakeExe});
        assert(resolved.version === '7000.0.0b2' && resolved.source === 'explicit' && fs.existsSync(resolved.path));
        let mismatch = false;
        try { resolveUnityTarget({version: '6000.3.28f1', unityPath: fakeExe}); } catch (e) { mismatch = /does not|identifies/.test(e.message) || /7000\.0\.0b2/.test(e.message); }
        assert(mismatch, 'explicit executable version mismatch was not rejected');
      } finally { try { fs.rmSync(fakeRoot, {recursive: true, force: true}); } catch {} }
      return 'tar entries=' + inspected.entries + ' sha=' + inspected.sha256.slice(0, 12) + ' node=' + node.version;
    });
    await check('standalone prepare-only builds fresh private package, selects explicit version and cleans safely', () => {
      const pkgSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
      const version = (pkgSource.match(/version:\s*'([^']+)'/) || [])[1];
      const freshArchive = path.join(root, 'Library', 'UnityTutor', `com.tutorstudy.editor-${version}.tgz`);
      const registered = path.join(root, 'TutorTools', 'Releases', `com.tutorstudy.editor-${version}.tgz`);
      const registeredBefore = sha256File(registered);
      const tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'Tutor Prepare שלום '));
      try {
        const exeDir = path.join(tempRoot, '7000.0.0b2', 'Editor');
        fs.mkdirSync(exeDir, {recursive: true});
        const fakeExe = path.join(exeDir, process.platform === 'win32' ? 'Unity.exe' : 'Unity');
        fs.writeFileSync(fakeExe, 'fixture placeholder; prepare-only never executes it');
        if (process.platform !== 'win32') fs.chmodSync(fakeExe, 0o755);
        const work = path.join(tempRoot, 'Disposable Work שלום');
        const evidence = path.join(tempRoot, 'evidence שלום');
        const run = spawnSync(process.execPath, ['TutorTools/verify-standalone.mjs', '--editor-version', '7000.0.0b2',
          '--unity', fakeExe, '--fresh-package', '--prepare-only', '--work', work, '--evidence', evidence],
          {cwd: root, encoding: 'utf8', timeout: 120000, windowsHide: true});
        assert(run.status === 0, (run.stderr || '') + (run.stdout || ''));
        const meta = JSON.parse(fs.readFileSync(path.join(evidence, 'harness-runtime.json'), 'utf8'));
        assert(meta.schema === 'tutor-portable-harness-1' && meta.preparedOnly === true && meta.result === 'prepared');
        assert(meta.unity.targetEditorVersion === '7000.0.0b2' && !meta.unity.writeToInstall);
        assert(meta.package.source === 'fresh-private-build' && /^[0-9a-f]{64}$/.test(meta.package.sha256));
        assert(meta.package.archive === freshArchive && fs.existsSync(freshArchive));
        assert(meta.nodeProbe.found && meta.nodeProbe.supported);
        assert(meta.commands.length === 0, 'prepare-only must not queue or execute Unity');
        assert(fs.readFileSync(path.join(evidence, 'summary.txt'), 'utf8').startsWith('PREPARED '));
        assert(fs.readFileSync(path.join(evidence, 'summary.txt'), 'utf8').includes('7000.0.0b2'));
        assert(!fs.existsSync(work), 'disposable successful prepare work root was not cleaned');
        assert(sha256File(registered) === registeredBefore, 'registered release archive was overwritten by fresh build');
        const guarded = spawnSync(process.execPath, ['TutorTools/verify-standalone.mjs', '--editor-version', '7000.0.0b2',
          '--unity', fakeExe, '--prepare-only', '--work', root, '--evidence', path.join(tempRoot, 'guarded-evidence')],
          {cwd: root, encoding: 'utf8', timeout: 60000, windowsHide: true});
        assert(guarded.status === 1 && /Refusing/.test(guarded.stderr || ''), 'repo root was not rejected as disposable work directory');
        assert(fs.existsSync(path.join(root, 'TutorTools', 'package.mjs')), 'guard check harmed repository');
      } finally { try { fs.rmSync(tempRoot, {recursive: true, force: true}); } catch {} }
      return 'fresh private package selected 7000.0.0b2 fixture, no Unity launch, registered archive preserved';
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
