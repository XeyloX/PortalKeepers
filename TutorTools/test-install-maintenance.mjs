#!/usr/bin/env node
// Focused isolated tests for TutorTools/install-maintenance.mjs (M03).
// Uses only temporary fixture directories; never touches real host configs or Unity.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import {gzipSync} from 'node:zlib';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const SCRIPT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'install-maintenance.mjs');
const TOML_START = '# >>> tutor-study managed MCP >>>';
const TOML_END = '# <<< tutor-study managed MCP <<<';
const ROOT = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-install-maint-'));
let passed = 0, failed = 0;
const failures = [];
function check(name, cond, detail) {
  if (cond) { passed++; console.log('ok - ' + name); }
  else { failed++; failures.push(name + (detail ? ': ' + detail : '')); console.error('not ok - ' + name + (detail ? ': ' + detail : '')); }
}
function eq(name, actual, expected) { check(name, Object.is(actual, expected), 'got ' + JSON.stringify(actual) + ' expected ' + JSON.stringify(expected)); }
function sha(buf) { return crypto.createHash('sha256').update(buf).digest('hex'); }
function shaText(text) { return sha(Buffer.from(text, 'utf8')); }
function writeFile(file, content) { fs.mkdirSync(path.dirname(file), {recursive: true}); fs.writeFileSync(file, content); }
function writeJson(file, value) { writeFile(file, JSON.stringify(value, null, 2) + '\n'); }
function readText(file) { return fs.readFileSync(file, 'utf8'); }
function exists(file) { try { fs.lstatSync(file); return true; } catch { return false; } }
function fileRef(abs) { return 'file:' + abs.replace(/\\/g, '/'); }
function clientTarget(configRoot, client) {
  const map = {
    cursor: '.cursor/mcp.json',
    opencode: '.config/opencode/opencode.json',
    codex: '.codex/config.toml',
    windsurf: '.codeium/windsurf/mcp_config.json',
    'gemini-cli': '.gemini/settings.json',
    'generic-stdio': '.tutor-study-mcp.json',
    'claude-desktop': process.platform === 'win32' ? 'AppData/Roaming/Claude/claude_desktop_config.json' : process.platform === 'darwin' ? 'Library/Application Support/Claude/claude_desktop_config.json' : '.config/Claude/claude_desktop_config.json',
    vscode: process.platform === 'win32' ? 'AppData/Roaming/Code/User/mcp.json' : process.platform === 'darwin' ? 'Library/Application Support/Code/User/mcp.json' : '.config/Code/User/mcp.json'
  };
  return path.join(configRoot, ...map[client].split('/'));
}
function run(args) {
  const r = spawnSync(process.execPath, [SCRIPT, ...args], {encoding: 'utf8', timeout: 30000});
  let json = null;
  try { json = JSON.parse(r.stdout); } catch {}
  return {status: r.status, stdout: r.stdout || '', stderr: r.stderr || '', json};
}
function tarHeader(name, size) {
  const h = Buffer.alloc(512, 0);
  h.write(name, 0, 100, 'utf8');
  h.write('0000644\0', 100, 8, 'ascii');
  h.write('0000000\0', 108, 8, 'ascii');
  h.write('0000000\0', 116, 8, 'ascii');
  h.write(size.toString(8).padStart(11, '0') + '\0', 124, 12, 'ascii');
  h.write('00000000000\0', 136, 12, 'ascii');
  h.write('        ', 148, 8, 'ascii');
  h.write('0', 156, 1, 'ascii');
  h.write('ustar\0', 257, 6, 'ascii');
  h.write('00', 263, 2, 'ascii');
  let sum = 0; for (const b of h) sum += b;
  h.write(sum.toString(8).padStart(6, '0') + '\0 ', 148, 8, 'ascii');
  return h;
}
function makeArchive(file, version = '1.32.0', pkgName = 'com.tutorstudy.editor') {
  const entries = [
    ['package/package.json', Buffer.from(JSON.stringify({name: pkgName, version}), 'utf8')],
    ['package/Tools/tutor-mcp.mjs', Buffer.from('// fixture\n', 'utf8')]
  ];
  const parts = [];
  for (const [name, data] of entries) {
    parts.push(tarHeader(name, data.length));
    parts.push(data);
    const pad = (512 - (data.length % 512)) % 512;
    if (pad) parts.push(Buffer.alloc(pad, 0));
  }
  parts.push(Buffer.alloc(1024, 0));
  fs.mkdirSync(path.dirname(file), {recursive: true});
  fs.writeFileSync(file, gzipSync(Buffer.concat(parts)));
  return file;
}
function newCase(name) {
  const base = path.join(ROOT, name);
  const c = {base, project: path.join(base, 'project'), config: path.join(base, 'config'), backups: path.join(base, 'backups'), archives: path.join(base, 'archives'), tools: path.join(base, 'tools')};
  for (const d of [c.project, c.config, c.backups, c.archives, c.tools]) fs.mkdirSync(d, {recursive: true});
  c.oldTgz = makeArchive(path.join(c.archives, 'old.tgz'), '1.31.0');
  c.newTgz = makeArchive(path.join(c.archives, 'new.tgz'), '1.32.0');
  c.mcpScript = path.join(c.tools, 'tutor-mcp.mjs'); writeFile(c.mcpScript, '// local fixture tutor-mcp.mjs\n');
  c.manifestPath = path.join(c.project, 'Packages', 'manifest.json');
  c.lockPath = path.join(c.project, 'Packages', 'packages-lock.json');
  return c;
}
function makeProject(c, opts = {}) {
  const oldRef = opts.oldRef || c.oldTgz;
  const deps = {'com.unity.modules.physics': '1.0.0', 'com.user.existing': 'file:existing.tgz', 'com.tutorstudy.editor': fileRef(oldRef)};
  if (opts.legacy !== false) deps['com.xeylox.tutor-study'] = 'file:legacy-old.tgz';
  if (opts.unmanagedDep) deps['com.user.custom'] = 'file:custom.tgz';
  const manifest = {dependencies: deps};
  writeJson(c.manifestPath, manifest);
  const lock = {dependencies: {
    'com.unity.modules.physics': {version: '1.0.0'},
    'com.user.existing': {version: '1.0.0', source: 'file:existing.tgz'},
    'com.tutorstudy.editor': {version: opts.lockVersion || '1.31.0', source: fileRef(c.oldTgz)}
  }};
  writeJson(c.lockPath, lock);
  c.userData = {
    trust: path.join(c.project, 'UserSettings', 'TutorStudy', 'trust.json'),
    lessons: path.join(c.project, 'UserSettings', 'TutorLessons-v1.json'),
    attempts: path.join(c.project, 'UserSettings', 'TutorAttempts-v1.json'),
    reviews: path.join(c.project, 'UserSettings', 'TutorReviews-v1.json')
  };
  writeJson(c.userData.trust, {clients: [{clientId: 'fixture-client', trustKey: 'TRUST_SECRET_SHOULD_NOT_LEAK'}]});
  writeJson(c.userData.lessons, {lessons: [{id: 'l1', note: 'PRIVATE_PROGRESS_DATA_9f3'}]});
  writeJson(c.userData.attempts, {attempts: [{id: 'a1', note: 'PRIVATE_ATTEMPT_DATA_7b2'}]});
  writeJson(c.userData.reviews, {reviews: [{id: 'r1'}]});
  writeFile(path.join(c.project, 'Library', 'PackageCache', 'com.tutorstudy.editor@abc', 'package.json'), '{"name":"com.tutorstudy.editor@cache"}\n');
  return c;
}
const OTHER_SECRET = 'OTHER_SECRET_TOKEN_44a1';
function otherServer(client) {
  if (client === 'opencode') return {type: 'remote', url: 'https://example.invalid', headers: {Authorization: 'Bearer ' + OTHER_SECRET}};
  if (client === 'codex') return null;
  return {command: 'node', args: ['other-server.js'], env: {TOKEN: OTHER_SECRET}};
}
function preConfigText(client) {
  if (client === 'cursor') return JSON.stringify({mcpServers: {other: otherServer(client)}, theme: 'dark'}, null, 2) + '\n';
  if (client === 'opencode') return JSON.stringify({theme: 'user-theme', mcp: {other: otherServer(client)}}, null, 2) + '\n';
  if (client === 'vscode') return JSON.stringify({servers: {other: otherServer(client)}, workbench: {colorTheme: 'Default Dark'}}, null, 2) + '\n';
  if (client === 'codex') return 'model = "gpt-user"\n# user comment\n# trailing user setting = "PRIVATE_TRAILING"\n';
  return JSON.stringify({mcpServers: {other: otherServer(client)}, colorTheme: 'Default'}, null, 2) + '\n';
}
function oldScript() { return 'F:/old/missing/tutor-mcp.mjs'; }
function managedEntry(client, oldProj = 'F:/old/project') {
  if (client === 'opencode') return {type: 'local', command: ['node', oldScript(), '--project', oldProj], enabled: true};
  if (client === 'vscode') return {type: 'stdio', command: 'node', args: [oldScript(), '--project', oldProj]};
  return {command: 'node', args: [oldScript(), '--project', oldProj]};
}
function managedConfigText(client) {
  if (client === 'codex') {
    return 'model = "gpt-user"\n# user comment\n' + TOML_START + '\n[mcp_servers.tutor-study]\ncommand = "node"\nargs = ["' + oldScript() + '", "--project", "F:/old/project"]\n' + TOML_END + '\n# trailing user setting = "PRIVATE_TRAILING"\n';
  }
  const pre = JSON.parse(preConfigText(client));
  if (client === 'cursor') pre.mcpServers['tutor-study'] = managedEntry(client);
  else if (client === 'opencode') pre.mcp['tutor-study'] = managedEntry(client);
  else if (client === 'vscode') pre.servers['tutor-study'] = managedEntry(client);
  else pre.mcpServers['tutor-study'] = managedEntry(client);
  return JSON.stringify(pre, null, 2) + '\n';
}
function installManagedClient(c, client, opts = {}) {
  const target = clientTarget(c.config, client);
  const backup = target + '.tutor-backup';
  const marker = target + '.tutor-rollback.json';
  const hadOriginal = opts.hadOriginal !== false;
  const targetText = opts.targetText !== undefined ? opts.targetText : managedConfigText(client);
  const backupText = opts.backupText !== undefined ? opts.backupText : (hadOriginal ? preConfigText(client) : null);
  if (targetText !== null) writeFile(target, targetText);
  if (backupText !== null) writeFile(backup, backupText);
  const markerObj = {target, backupPath: backup, hadOriginal, appliedSha256: opts.markerSha || shaText(targetText || 'deleted-target'), createdUtc: '2026-01-01T00:00:00.000Z'};
  if (opts.markerText !== undefined) writeFile(marker, opts.markerText);
  else writeFile(marker, JSON.stringify(markerObj, null, 2) + '\n');
  return {target, backup, marker, targetText, backupText, markerObj};
}
function snapshot(paths) {
  const out = {};
  for (const p of paths) out[p] = exists(p) ? fs.readFileSync(p).toString('base64') : null;
  return out;
}
function sameSnapshot(a, b) { return JSON.stringify(a) === JSON.stringify(b); }
function assertNoLeak(name, text) {
  check(name + ' hides fixture absolute paths', !text.includes(ROOT), 'output leaked temp root');
  for (const secret of ['TRUST_SECRET_SHOULD_NOT_LEAK', 'PRIVATE_PROGRESS_DATA_9f3', 'PRIVATE_ATTEMPT_DATA_7b2', OTHER_SECRET]) {
    if (text.includes(secret)) { check(name + ' hides sensitive fixture content (' + secret + ')', false, 'secret leaked'); return; }
  }
  check(name + ' hides sensitive fixture content', true);
}

try {
  // 1. CLI basics / explicit roots
  {
    const h = run(['--help']);
    eq('help exit', h.status, 0);
    check('help lists operations', /inspect[\s\S]*repair[\s\S]*migrate[\s\S]*uninstall[\s\S]*rollback[\s\S]*history/.test(h.stdout));
    const nr = run(['inspect', '--json']);
    eq('inspect without roots exit', nr.status, 1);
    eq('inspect without roots code', nr.json && nr.json.error && nr.json.error.code, 'ROOT_REQUIRED');
    const nf = run(['inspect', '--project', path.join(ROOT, 'does-not-exist'), '--json']);
    eq('missing project code', nf.json && nf.json.error && nf.json.error.code, 'PROJECT_NOT_FOUND');
    const cf = run(['inspect', '--config-root', SCRIPT, '--json']);
    eq('file config root code', cf.json && cf.json.error && cf.json.error.code, 'CONFIG_ROOT_INVALID');
    const cc = run(['uninstall', '--config-root', path.join(ROOT, 'cli-case', 'config'), '--client', 'claude-code', '--approved', '--json']);
    check('command client mutation rejected', cc.status === 1 || (cc.json && cc.json.error && cc.json.error.code === 'COMMAND_CLIENT_MANUAL'), cc.stdout);
  }

  // 2. Read-only inspect, privacy, no backup writes
  {
    const c = newCase('inspect-case');
    makeProject(c, {legacy: true, lockVersion: '1.30.0'});
    installManagedClient(c, 'cursor');
    const before = snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, clientTarget(c.config, 'cursor')]);
    const r = run(['inspect', '--project', c.project, '--config-root', c.config, '--json']);
    eq('inspect exit', r.status, 0);
    check('inspect reports json schema', r.json && r.json.schema === 'tutor-install-maintenance-1' && r.json.readOnly === true && r.json.applied === false);
    check('inspect finds stale lockfile + legacy', (r.json.report.findings || []).some(f => f.code === 'LOCKFILE_NEEDS_RESOLVE') && (r.json.report.findings || []).some(f => f.code === 'LEGACY_PACKAGE_PRESENT'));
    check('inspect reports managed cursor', r.json.report.clients.some(x => x.client === 'cursor' && x.state === 'managed-current'));
    check('inspect metadata-only user data', r.json.report.project.userData && r.json.report.project.userData.trustContentRead === false && r.json.report.project.userData.preserved === true);
    check('inspect policy flags', r.json.report.policy && r.json.report.policy.trustContentRead === false && r.json.report.policy.userDataPreserved === true && r.json.report.policy.archivesPreserved === true);
    assertNoLeak('inspect', r.stdout + r.stderr);
    check('inspect leaves files untouched', sameSnapshot(before, snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, clientTarget(c.config, 'cursor')])));
    check('inspect creates no backup dir', fs.readdirSync(c.backups).length === 0 && !exists(path.join(c.project, 'Library', 'TutorStudy')));
  }

  // 3. Migrate dry-run, apply, journal rollback, history, conflict
  {
    const c = newCase('migrate-case');
    makeProject(c, {legacy: true, lockVersion: '1.31.0'});
    const cur = installManagedClient(c, 'cursor');
    const orig = snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, c.userData.attempts, cur.target, cur.marker, cur.backup, c.oldTgz, c.newTgz]);
    const plan = run(['migrate', '--project', c.project, '--config-root', c.config, '--archive', c.newTgz, '--mcp-script', c.mcpScript, '--backup-root', c.backups, '--json']);
    eq('migrate dry-run exit', plan.status, 0);
    check('migrate dry-run requires approval', plan.json.dryRun === true && plan.json.applied === false && plan.json.requiresApproval === true && plan.json.plannedChangeCount >= 3);
    check('migrate dry-run no writes', sameSnapshot(orig, snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, c.userData.attempts, cur.target, cur.marker, cur.backup, c.oldTgz, c.newTgz])) && fs.readdirSync(c.backups).length === 0);
    assertNoLeak('migrate dry-run', plan.stdout);

    const ap = run(['migrate', '--project', c.project, '--config-root', c.config, '--archive', c.newTgz, '--mcp-script', c.mcpScript, '--backup-root', c.backups, '--approved', '--json']);
    eq('migrate apply exit', ap.status, 0);
    check('migrate applied', ap.json.ok === true && ap.json.applied === true && typeof ap.json.journalId === 'string' && ap.json.changedCount >= 3);
    const manifest = JSON.parse(readText(c.manifestPath));
    eq('migrate manifest updated to new archive', manifest.dependencies['com.tutorstudy.editor'], fileRef(c.newTgz));
    check('migrate removed legacy dependency', !Object.prototype.hasOwnProperty.call(manifest.dependencies, 'com.xeylox.tutor-study'));
    eq('migrate preserved unrelated dependency', manifest.dependencies['com.user.existing'], 'file:existing.tgz');
    eq('migrate froze lockfile untouched', readText(c.lockPath), Buffer.from(orig[c.lockPath], 'base64').toString('utf8'));
    eq('migrate preserved user data', readText(c.userData.trust), Buffer.from(orig[c.userData.trust], 'base64').toString('utf8'));
    check('migrate follow-up mentions Unity resolve', (ap.json.followUps || []).some(x => /packages-lock\.json/.test(x)) && (ap.json.warnings || []).some(w => w.code === 'LOCKFILE_NEEDS_RESOLVE'));

    const curJson = JSON.parse(readText(cur.target));
    const args = curJson.mcpServers['tutor-study'].args;
    eq('migrate updated client script path', args[0], c.mcpScript);
    eq('migrate updated client project arg', args[2], c.project);
    check('migrate preserved unrelated client keys', curJson.theme === 'dark' && curJson.mcpServers.other.env.TOKEN === OTHER_SECRET && curJson.mcpServers['tutor-study'].command === 'node');
    const markerAfter = JSON.parse(readText(cur.marker));
    eq('migrate refreshed marker applied hash', markerAfter.appliedSha256, shaText(readText(cur.target)));
    eq('migrate marker preserves createdUtc', markerAfter.createdUtc, '2026-01-01T00:00:00.000Z');
    eq('migrate marker preserves original backup', readText(cur.backup), cur.backupText);
    check('migrate journal persisted', exists(path.join(c.backups, ap.json.journalId, 'journal.json')));
    assertNoLeak('migrate apply', ap.stdout);

    const hist = run(['history', '--backup-root', c.backups, '--json']);
    eq('history exit', hist.status, 0);
    check('history lists applied journal without roots', hist.json.ok === true && hist.json.report.journals.some(j => j.journalId === ap.json.journalId && j.operation === 'migrate' && j.status === 'applied' && j.entryCount >= 3));
    check('history hides absolute paths', !hist.stdout.includes(ROOT) && !hist.stdout.includes(c.project) && !hist.stdout.includes(c.config));

    const after = snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, c.userData.attempts, cur.target, cur.marker, cur.backup, c.oldTgz, c.newTgz]);
    const rbPlan = run(['rollback', '--backup-root', c.backups, '--journal', ap.json.journalId, '--json']);
    eq('rollback dry-run exit', rbPlan.status, 0);
    check('rollback dry-run planned only', rbPlan.json.dryRun === true && rbPlan.json.applied === false && rbPlan.json.requiresApproval === true && sameSnapshot(after, snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, c.userData.attempts, cur.target, cur.marker, cur.backup, c.oldTgz, c.newTgz])));
    const rb = run(['rollback', '--backup-root', c.backups, '--journal', ap.json.journalId, '--approved', '--json']);
    eq('rollback apply exit', rb.status, 0);
    check('rollback restored exact pre-migrate files', rb.json.applied === true && sameSnapshot(orig, snapshot([c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, c.userData.attempts, cur.target, cur.marker, cur.backup, c.oldTgz, c.newTgz])));
    assertNoLeak('rollback apply', rb.stdout);
    const rb2 = run(['rollback', '--backup-root', c.backups, '--journal', ap.json.journalId, '--approved', '--json']);
    eq('rollback twice no-op exit', rb2.status, 0);
    check('rollback twice no-op', rb2.json.alreadyRolledBack === true && rb2.json.applied === false);
    const hist2 = run(['history', '--backup-root', c.backups, '--json']);
    check('history marks rolled-back', hist2.json.report.journals.some(j => j.journalId === ap.json.journalId && j.status === 'rolled-back' && j.rolledBackUtc));

    // conflict after apply
    const ap2 = run(['migrate', '--project', c.project, '--config-root', c.config, '--archive', c.newTgz, '--mcp-script', c.mcpScript, '--backup-root', c.backups, '--approved', '--json']);
    eq('migrate second apply exit', ap2.status, 0);
    const userEdited = JSON.parse(readText(c.manifestPath));
    userEdited.dependencies['com.user.after'] = 'file:user-added.tgz';
    writeJson(c.manifestPath, userEdited);
    const manifestEdited = readText(c.manifestPath);
    const targetEdited = readText(cur.target);
    const conflict = run(['rollback', '--backup-root', c.backups, '--journal', ap2.json.journalId, '--approved', '--json']);
    eq('rollback conflict exit 2', conflict.status, 2);
    check('rollback conflict blocks all changes', conflict.json.ok === false && conflict.json.blockers.some(b => b.code === 'ROLLBACK_CONFLICT') && conflict.json.applied === false);
    eq('rollback conflict leaves user manifest change', readText(c.manifestPath), manifestEdited);
    eq('rollback conflict leaves target unchanged', readText(cur.target), targetEdited);
    check('rollback conflict message has no abs path', !JSON.stringify(conflict.json.blockers).includes(ROOT));
    const hist3 = run(['history', '--backup-root', c.backups, '--json']);
    check('conflicted journal still applied', hist3.json.report.journals.some(j => j.journalId === ap2.json.journalId && j.status === 'applied'));
  }

  // 4. TOML + opencode migration, preservation, modified refusal, idempotency
  {
    const c = newCase('clients-migrate-case');
    makeProject(c, {legacy: false});
    const codex = installManagedClient(c, 'codex');
    const open = installManagedClient(c, 'opencode');
    const codexPre = preConfigText('codex');
    const openPre = preConfigText('opencode');
    const mg = run(['migrate', '--project', c.project, '--config-root', c.config, '--mcp-script', c.mcpScript, '--backup-root', c.backups, '--approved', '--json']);
    eq('client migrate exit', mg.status, 0);
    check('client migrate applied', mg.json.applied === true && mg.json.changedCount >= 4);
    const codexText = readText(codex.target);
    check('toml migrate preserves outside text byte-exact', codexText.startsWith('model = "gpt-user"\n# user comment\n' + TOML_START) && codexText.endsWith(TOML_END + '\n# trailing user setting = "PRIVATE_TRAILING"\n'));
    check('toml migrate updates args', codexText.includes(JSON.stringify(c.mcpScript)) && codexText.includes(JSON.stringify(c.project)) && !codexText.includes('F:/old/missing'));
    eq('toml backup preserved', readText(codex.backup), codexPre);
    eq('toml marker refreshed', JSON.parse(readText(codex.marker)).appliedSha256, shaText(codexText));
    const openJson = JSON.parse(readText(open.target));
    check('opencode migrate preserves shape and unrelated keys', openJson.theme === 'user-theme' && openJson.mcp.other.url === 'https://example.invalid' && openJson.mcp.other.headers.Authorization === 'Bearer ' + OTHER_SECRET && openJson.mcp['tutor-study'].type === 'local' && openJson.mcp['tutor-study'].enabled === true);
    check('opencode migrate updates command array', openJson.mcp['tutor-study'].command[0] === 'node' && openJson.mcp['tutor-study'].command[1] === c.mcpScript && openJson.mcp['tutor-study'].command[2] === '--project' && openJson.mcp['tutor-study'].command[3] === c.project);
    eq('opencode backup preserved', readText(open.backup), openPre);
    eq('opencode marker refreshed', JSON.parse(readText(open.marker)).appliedSha256, shaText(readText(open.target)));
    assertNoLeak('client migrate', mg.stdout);

    const idem = run(['migrate', '--project', c.project, '--config-root', c.config, '--mcp-script', c.mcpScript, '--backup-root', c.backups, '--approved', '--json']);
    eq('migrate idempotent exit', idem.status, 0);
    check('migrate idempotent no changes', idem.json.ok === true && idem.json.applied === false && idem.json.noChanges === true && (idem.json.actions || []).length === 0);

    // user edit after apply blocks migrate + uninstall for that client
    const edited = JSON.parse(readText(open.target)); edited.userAdded = true; writeFile(open.target, JSON.stringify(edited, null, 2) + '\n');
    const editedText = readText(open.target);
    const blockedM = run(['migrate', '--project', c.project, '--config-root', c.config, '--mcp-script', c.mcpScript, '--client', 'opencode', '--backup-root', c.backups, '--approved', '--json']);
    eq('modified client migrate exit 2', blockedM.status, 2);
    check('modified client migrate LOCAL_CHANGES', blockedM.json.blockers.some(b => b.code === 'LOCAL_CHANGES') && blockedM.json.applied === false);
    eq('modified client untouched by migrate', readText(open.target), editedText);
    const blockedU = run(['uninstall', '--project', c.project, '--config-root', c.config, '--client', 'opencode', '--backup-root', c.backups, '--approved', '--json']);
    eq('modified client uninstall exit 2', blockedU.status, 2);
    check('modified client uninstall LOCAL_CHANGES', blockedU.json.blockers.some(b => b.code === 'LOCAL_CHANGES') && blockedU.json.applied === false);
    eq('modified client untouched by uninstall', readText(open.target), editedText);
  }

  // 5. Repair cases
  {
    const c = newCase('repair-temp-case');
    makeProject(c, {legacy: false});
    const cur = installManagedClient(c, 'cursor');
    const tmpFiles = [cur.target + '.tutor-tmp-123', cur.target + '.tutor-old-456', cur.marker + '.tmp-789'];
    for (const f of tmpFiles) writeFile(f, 'stale-junk');
    const origTarget = readText(cur.target), origMarker = readText(cur.marker), origBackup = readText(cur.backup);
    const plan = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--json']);
    eq('repair temp dry-run exit', plan.status, 0);
    check('repair temp dry-run plans deletes', plan.json.requiresApproval === true && plan.json.actions.filter(a => a.action === 'delete').length === 3 && tmpFiles.every(exists));
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair temp apply exit', ap.status, 0);
    check('repair temp deletes artifacts only', ap.json.applied === true && tmpFiles.every(f => !exists(f)) && readText(cur.target) === origTarget && readText(cur.marker) === origMarker && readText(cur.backup) === origBackup);
    const rb = run(['rollback', '--backup-root', c.backups, '--journal', ap.json.journalId, '--approved', '--json']);
    check('repair temp journal rollback restores artifacts', rb.status === 0 && tmpFiles.every(f => exists(f) && readText(f) === 'stale-junk'));
  }
  {
    const c = newCase('repair-missing-target-case');
    makeProject(c, {legacy: false});
    const cur = installManagedClient(c, 'cursor');
    fs.unlinkSync(cur.target);
    const ins = run(['inspect', '--config-root', c.config, '--json']);
    check('inspect classifies missing target with backup', ins.json.report.clients.some(x => x.client === 'cursor' && x.state === 'missing-target-backup-present'));
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair missing target exit', ap.status, 0);
    check('repair restores backup and removes marker/backup', ap.json.applied === true && readText(cur.target) === cur.backupText && !exists(cur.marker) && !exists(cur.backup));
    const after = run(['inspect', '--config-root', c.config, '--client', 'cursor', '--json']);
    check('repaired client returns to pre-Tutor unmanaged state', after.json.report.clients[0].state === 'present-no-tutor-entry' && after.json.report.clients[0].configured === false);
  }
  {
    const c = newCase('repair-stale-created-case');
    makeProject(c, {legacy: false});
    const vsc = installManagedClient(c, 'vscode', {hadOriginal: false});
    fs.unlinkSync(vsc.target);
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair stale created marker exit', ap.status, 0);
    check('repair removes stale marker', ap.json.applied === true && !exists(vsc.marker) && !exists(vsc.target) && !exists(vsc.backup));
  }
  {
    const c = newCase('repair-interrupted-case');
    makeProject(c, {legacy: false});
    const target = clientTarget(c.config, 'cursor');
    const backup = target + '.tutor-backup';
    const markerTemp = target + '.tutor-rollback.json.tmp-777';
    const appliedText = managedConfigText('cursor');
    const pre = preConfigText('cursor');
    writeFile(target, appliedText);
    writeFile(backup, pre);
    writeJson(markerTemp, {target, backupPath: backup, hadOriginal: true, appliedSha256: shaText(appliedText), createdUtc: '2026-01-01T00:00:00.000Z'});
    writeFile(target + '.tutor-tmp-888', 'partial');
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair interrupted apply exit', ap.status, 0);
    check('repair reverts interrupted apply to pre-apply backup', ap.json.applied === true && readText(target) === pre && !exists(backup) && !exists(markerTemp) && !exists(target + '.tutor-tmp-888'));
  }
  {
    const c = newCase('repair-oldfile-case');
    makeProject(c, {legacy: false});
    const target = clientTarget(c.config, 'cursor');
    const markerTemp = target + '.tutor-rollback.json.tmp-555';
    const backup = target + '.tutor-backup';
    const oldText = preConfigText('cursor');
    writeFile(target + '.tutor-old-555', oldText);
    writeJson(markerTemp, {target, backupPath: backup, hadOriginal: true, appliedSha256: shaText('new-content-never-committed'), createdUtc: '2026-01-01T00:00:00.000Z'});
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair mid-swap exit', ap.status, 0);
    check('repair restores old file from interrupted atomic write', ap.json.applied === true && readText(target) === oldText && !exists(markerTemp) && !exists(target + '.tutor-old-555'));
  }
  {
    const c = newCase('repair-tmp-only-case');
    makeProject(c, {legacy: false});
    const target = clientTarget(c.config, 'cursor');
    writeFile(target + '.tutor-tmp-111', 'partial');
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair tmp-only exit', ap.status, 0);
    check('repair removes orphan temp file', ap.json.applied === true && !exists(target + '.tutor-tmp-111') && !exists(target));
  }
  {
    const c = newCase('repair-modified-case');
    makeProject(c, {legacy: false});
    const cur = installManagedClient(c, 'cursor');
    const edited = JSON.parse(readText(cur.target)); edited.userChange = 'keep'; writeFile(cur.target, JSON.stringify(edited, null, 2) + '\n');
    const editedText = readText(cur.target);
    writeFile(cur.target + '.tutor-tmp-444', 'junk');
    const ap = run(['repair', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair modified client exit 2', ap.status, 2);
    check('repair refuses modified client and preserves file/temp', ap.json.ok === false && ap.json.blockers.some(b => b.code === 'LOCAL_CHANGES') && readText(cur.target) === editedText && exists(cur.target + '.tutor-tmp-444'));
  }
  {
    const c = newCase('repair-manifest-case');
    makeProject(c, {legacy: false, oldRef: path.join(c.archives, 'gone.tgz')});
    const lockBefore = readText(c.lockPath);
    const dry = run(['repair', '--project', c.project, '--archive', c.newTgz, '--backup-root', c.backups, '--json']);
    eq('repair manifest dry-run exit', dry.status, 0);
    check('repair manifest plans archive fix', dry.json.requiresApproval === true && JSON.parse(readText(c.manifestPath)).dependencies['com.tutorstudy.editor'] === fileRef(path.join(c.archives, 'gone.tgz')));
    const ap = run(['repair', '--project', c.project, '--archive', c.newTgz, '--backup-root', c.backups, '--approved', '--json']);
    eq('repair manifest apply exit', ap.status, 0);
    eq('repair manifest fixes archive ref', JSON.parse(readText(c.manifestPath)).dependencies['com.tutorstudy.editor'], fileRef(c.newTgz));
    eq('repair manifest leaves lockfile untouched', readText(c.lockPath), lockBefore);
    check('repair manifest adds lock follow-up', (ap.json.followUps || []).some(x => /packages-lock\.json/.test(x)));
    // fresh broken project without --archive
    const c2 = newCase('repair-manifest-broken-case');
    makeProject(c2, {legacy: false, oldRef: path.join(c2.archives, 'gone.tgz')});
    const manBefore = readText(c2.manifestPath);
    const blocked = run(['repair', '--project', c2.project, '--backup-root', c2.backups, '--approved', '--json']);
    eq('repair broken archive without --archive exit 2', blocked.status, 2);
    check('repair broken archive blocked and untouched', blocked.json.blockers.some(b => b.code === 'ARCHIVE_MISSING') && readText(c2.manifestPath) === manBefore && fs.readdirSync(c2.backups).length === 0);
    const dryBroken = run(['repair', '--project', c2.project, '--archive', c2.newTgz, '--backup-root', c2.backups, '--json']);
    eq('repair broken archive dry-run with --archive exit', dryBroken.status, 0);
    check('repair broken archive dry-run leaves manifest', dryBroken.json.requiresApproval === true && readText(c2.manifestPath) === manBefore);
  }

  // 6. Uninstall dry-run/apply/rollback/keep-package/all-or-nothing
  {
    const c = newCase('uninstall-case');
    makeProject(c, {legacy: true, lockVersion: '1.31.0'});
    const cur = installManagedClient(c, 'cursor');
    const vsc = installManagedClient(c, 'vscode', {hadOriginal: false});
    const codex = installManagedClient(c, 'codex');
    const watch = [c.manifestPath, c.lockPath, c.userData.trust, c.userData.lessons, c.userData.attempts, c.userData.reviews, cur.target, cur.backup, cur.marker, vsc.target, vsc.marker, codex.target, codex.backup, codex.marker, c.oldTgz, c.newTgz];
    const orig = snapshot(watch);
    const plan = run(['uninstall', '--project', c.project, '--config-root', c.config, '--backup-root', c.backups, '--json']);
    eq('uninstall dry-run exit', plan.status, 0);
    check('uninstall dry-run plans approval and changes', plan.json.dryRun === true && plan.json.applied === false && plan.json.requiresApproval === true && plan.json.plannedChangeCount >= 6 && sameSnapshot(orig, snapshot(watch)));
    check('uninstall dry-run mentions policy', plan.json.report.policy.userDataPreserved === true && plan.json.report.policy.archivesPreserved === true && plan.json.report.policy.lockfileNotEdited === true);
    const ap = run(['uninstall', '--project', c.project, '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('uninstall apply exit', ap.status, 0);
    check('uninstall applied', ap.json.ok === true && ap.json.applied === true && typeof ap.json.journalId === 'string');
    const manifest = JSON.parse(readText(c.manifestPath));
    check('uninstall removes tutor + legacy deps', !Object.prototype.hasOwnProperty.call(manifest.dependencies, 'com.tutorstudy.editor') && !Object.prototype.hasOwnProperty.call(manifest.dependencies, 'com.xeylox.tutor-study'));
    check('uninstall preserves other manifest deps', manifest.dependencies['com.unity.modules.physics'] === '1.0.0' && manifest.dependencies['com.user.existing'] === 'file:existing.tgz');
    eq('uninstall never edits lockfile', readText(c.lockPath), Buffer.from(orig[c.lockPath], 'base64').toString('utf8'));
    for (const key of ['trust', 'lessons', 'attempts', 'reviews']) eq('uninstall preserves user data ' + key, readText(c.userData[key]), Buffer.from(orig[c.userData[key]], 'base64').toString('utf8'));
    eq('uninstall preserves old archive', readText(c.oldTgz), Buffer.from(orig[c.oldTgz], 'base64').toString('utf8'));
    eq('uninstall preserves new archive', readText(c.newTgz), Buffer.from(orig[c.newTgz], 'base64').toString('utf8'));
    check('uninstall restores cursor pre-Tutor config and removes marker/backup', readText(cur.target) === cur.backupText && !exists(cur.marker) && !exists(cur.backup));
    check('uninstall deletes created vscode config + marker', !exists(vsc.target) && !exists(vsc.marker));
    check('uninstall restores codex backup and removes marker/backup', readText(codex.target) === codex.backupText && !exists(codex.marker) && !exists(codex.backup));
    check('uninstall follow-up for Unity resolve', (ap.json.followUps || []).some(x => /packages-lock\.json/.test(x)));
    assertNoLeak('uninstall apply', ap.stdout);
    const ins = run(['inspect', '--project', c.project, '--config-root', c.config, '--json']);
    check('inspect after uninstall sees absent package/clients', !ins.json.report.project.manifest.current.present && ins.json.report.clients.filter(x => ['cursor', 'vscode', 'codex'].includes(x.client)).every(x => !x.configured && x.markerPresent === false));

    const rb = run(['rollback', '--backup-root', c.backups, '--journal', ap.json.journalId, '--approved', '--json']);
    eq('uninstall rollback exit', rb.status, 0);
    check('uninstall rollback restores exact pre-uninstall snapshot', rb.json.applied === true && sameSnapshot(orig, snapshot(watch)));
    const rb2 = run(['rollback', '--backup-root', c.backups, '--journal', ap.json.journalId, '--approved', '--json']);
    check('uninstall rollback second run no-op', rb2.status === 0 && rb2.json.alreadyRolledBack === true);

    const manBefore = readText(c.manifestPath);
    const keep = run(['uninstall', '--project', c.project, '--config-root', c.config, '--keep-package', '--backup-root', c.backups, '--approved', '--json']);
    eq('uninstall keep-package exit', keep.status, 0);
    eq('uninstall keep-package leaves manifest exact', readText(c.manifestPath), manBefore);
    check('uninstall keep-package still cleans clients', keep.json.applied === true && readText(cur.target) === cur.backupText && !exists(cur.marker) && !exists(vsc.target));
  }
  {
    const c = newCase('uninstall-blocked-case');
    makeProject(c, {legacy: false});
    const cur = installManagedClient(c, 'cursor');
    const open = installManagedClient(c, 'opencode');
    const edited = JSON.parse(readText(open.target)); edited.userChange = true; writeFile(open.target, JSON.stringify(edited, null, 2) + '\n');
    const watch = [c.manifestPath, cur.target, cur.marker, cur.backup, open.target, open.marker, open.backup];
    const before = snapshot(watch);
    const blocked = run(['uninstall', '--project', c.project, '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    eq('uninstall blocked exit 2', blocked.status, 2);
    check('uninstall all-or-nothing on blocker', blocked.json.ok === false && blocked.json.applied === false && blocked.json.blockers.some(b => b.code === 'LOCAL_CHANGES') && sameSnapshot(before, snapshot(watch)) && fs.readdirSync(c.backups).length === 0);
  }
  {
    const c = newCase('uninstall-client-only-case');
    makeProject(c, {legacy: false});
    const cur = installManagedClient(c, 'cursor');
    const ap = run(['uninstall', '--config-root', c.config, '--approved', '--json']);
    eq('client-only uninstall uses default backup root exit', ap.status, 0);
    check('client-only uninstall restores client and creates config backup dir', ap.json.applied === true && readText(cur.target) === cur.backupText && !exists(cur.marker) && fs.readdirSync(path.join(c.config, '.tutor-install-backups')).length === 1);
    const hist = run(['history', '--config-root', c.config, '--json']);
    check('client-only history uses default backup root without abs root', hist.status === 0 && hist.json.report.journalCount === 1 && !hist.stdout.includes(c.config));
  }

  // 7. Rejections, malformed inputs, safety guards
  {
    const c = newCase('reject-case');
    makeProject(c, {legacy: false});
    const cur = installManagedClient(c, 'cursor');
    const bw = run(['repair', '--project', c.project, '--config-root', c.config, '--backup-root', path.join(c.project, 'Assets', 'bk'), '--json']);
    eq('backup root inside Assets rejected', bw.status, 1);
    eq('backup root inside Assets code', bw.json && bw.json.error && bw.json.error.code, 'INVALID_BACKUP_ROOT');
    const bw2 = run(['repair', '--config-root', c.config, '--backup-root', c.config, '--json']);
    eq('backup root equals config root rejected', bw2.json && bw2.json.error && bw2.json.error.code, 'INVALID_BACKUP_ROOT');
    const badJ = run(['rollback', '--backup-root', c.backups, '--journal', '../escape', '--json']);
    eq('rollback traversal journal rejected', badJ.status, 1);
    eq('rollback traversal code', badJ.json && badJ.json.error && badJ.json.error.code, 'INVALID_JOURNAL_ID');
    const noJ = run(['rollback', '--backup-root', c.backups, '--journal', 'missing-journal', '--json']);
    eq('rollback missing journal code', noJ.json && noJ.json.error && noJ.json.error.code, 'JOURNAL_NOT_FOUND');

    // bad archives
    const badArchive = path.join(c.archives, 'bad.tgz'); writeFile(badArchive, 'not a gzip archive');
    const badA = run(['migrate', '--project', c.project, '--config-root', c.config, '--archive', badArchive, '--backup-root', c.backups, '--approved', '--json']);
    eq('corrupt archive blocked exit 2', badA.status, 2);
    check('corrupt archive blocker and no writes', badA.json.blockers.some(b => b.code === 'ARCHIVE_INVALID') && fs.readdirSync(c.backups).length === 0 && readText(c.manifestPath).includes('old.tgz'));
    const wrongPkg = makeArchive(path.join(c.archives, 'wrong.tgz'), '1.32.0', 'com.other.package');
    const wrongA = run(['migrate', '--project', c.project, '--archive', wrongPkg, '--backup-root', c.backups, '--approved', '--json']);
    check('wrong archive package blocked', wrongA.status === 2 && wrongA.json.blockers.some(b => b.code === 'ARCHIVE_INVALID'));
    const badScript = path.join(c.tools, 'not-mcp.js'); writeFile(badScript, '// no');
    const badS = run(['migrate', '--config-root', c.config, '--project', c.project, '--mcp-script', badScript, '--backup-root', c.backups, '--approved', '--json']);
    check('invalid mcp script blocked', badS.status === 2 && badS.json.blockers.some(b => b.code === 'MCP_SCRIPT_INVALID'));
    const needTarget = run(['migrate', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    check('migrate without target blocked', needTarget.status === 2 && needTarget.json.blockers.some(b => b.code === 'MIGRATION_TARGET_REQUIRED'));

    // malformed client config/marker/oversized/unmanaged
    const badJsonClient = clientTarget(c.config, 'windsurf'); writeFile(badJsonClient, '{not json');
    const ins = run(['inspect', '--config-root', c.config, '--json']);
    check('inspect flags invalid client config', ins.json.report.findings.some(f => f.code === 'CONFIG_INVALID' && f.client === 'windsurf'));
    const uBlocked = run(['uninstall', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    check('uninstall blocks invalid client config', uBlocked.status === 2 && uBlocked.json.blockers.some(b => b.code === 'CONFIG_INVALID') && readText(badJsonClient) === '{not json');
    fs.unlinkSync(badJsonClient);

    const gem = clientTarget(c.config, 'gemini-cli');
    writeFile(gem, JSON.stringify({mcpServers: {'tutor-study': {command: 'node', args: ['x/tutor-mcp.mjs']}}, extra: true}, null, 2) + '\n');
    const ins2 = run(['inspect', '--config-root', c.config, '--json']);
    check('inspect flags unmanaged Tutor entry', ins2.json.report.findings.some(f => f.code === 'UNMANAGED_CLIENT_ENTRY' && f.client === 'gemini-cli'));
    const unman = run(['uninstall', '--config-root', c.config, '--backup-root', c.backups, '--approved', '--json']);
    check('uninstall blocks unmanaged client', unman.status === 2 && unman.json.blockers.some(b => b.code === 'UNMANAGED_CLIENT_ENTRY') && exists(gem));
    fs.unlinkSync(gem);

    const badMarkerClient = 'claude-desktop';
    const bm = installManagedClient(c, badMarkerClient, {markerText: '{broken-marker'});
    const bmIns = run(['inspect', '--config-root', c.config, '--client', badMarkerClient, '--json']);
    eq('invalid marker state classified', bmIns.json.report.clients[0].state, 'marker-invalid');
    const bmRep = run(['repair', '--config-root', c.config, '--client', badMarkerClient, '--backup-root', c.backups, '--approved', '--json']);
    check('repair blocks invalid marker', bmRep.status === 2 && bmRep.json.blockers.some(b => b.code === 'MARKER_INVALID'));
    const bmUn = run(['uninstall', '--config-root', c.config, '--client', badMarkerClient, '--backup-root', c.backups, '--approved', '--json']);
    check('uninstall blocks invalid marker', bmUn.status === 2 && bmUn.json.blockers.some(b => b.code === 'MARKER_INVALID'));
    fs.unlinkSync(bm.target); fs.unlinkSync(bm.marker); fs.unlinkSync(bm.backup);

    const nhTarget = clientTarget(c.config, 'generic-stdio');
    const nhText = JSON.stringify({mcpServers: {'tutor-study': {command: 'node', args: ['x/tutor-mcp.mjs']}}}, null, 2) + '\n';
    writeFile(nhTarget, nhText);
    writeFile(nhTarget + '.tutor-rollback.json', JSON.stringify({target: nhTarget, backupPath: nhTarget + '.tutor-backup', hadOriginal: true, createdUtc: 'x'}, null, 2) + '\n');
    const nh = run(['repair', '--config-root', c.config, '--client', 'generic-stdio', '--backup-root', c.backups, '--approved', '--json']);
    check('marker missing hash blocked', nh.status === 2 && nh.json.blockers.some(b => b.code === 'MARKER_MISSING_HASH'));
    fs.unlinkSync(nhTarget); fs.unlinkSync(nhTarget + '.tutor-rollback.json');

    const big = clientTarget(c.config, 'windsurf');
    writeFile(big, JSON.stringify({mcpServers: {}, pad: 'x'.repeat(140000)}));
    const bigUn = run(['uninstall', '--config-root', c.config, '--client', 'windsurf', '--backup-root', c.backups, '--approved', '--json']);
    check('oversized client blocked', bigUn.status === 2 && bigUn.json.blockers.some(b => b.code === 'CONFIG_TOO_LARGE') && fs.statSync(big).size > 131072);
    fs.unlinkSync(big);

    const badManifestCase = newCase('reject-manifest-case');
    makeProject(badManifestCase, {legacy: false});
    writeFile(badManifestCase.manifestPath, '{invalid manifest');
    const mres = run(['repair', '--project', badManifestCase.project, '--backup-root', badManifestCase.backups, '--approved', '--json']);
    check('invalid manifest blocked', mres.status === 2 && mres.json.blockers.some(b => b.code === 'MANIFEST_INVALID') && fs.readdirSync(badManifestCase.backups).length === 0);
    const manPlan = run(['migrate', '--project', badManifestCase.project, '--backup-root', badManifestCase.backups, '--json']);
    check('dry-run with blockers ok false but exit 0 and no writes', manPlan.status === 0 && manPlan.json.ok === false && manPlan.json.applied === false && fs.readdirSync(badManifestCase.backups).length === 0);
  }

  console.log(`\nINSTALL_MAINTENANCE_TESTS ${passed} passed, ${failed} failed`);
  if (failed) console.log('FAILURES:\n' + failures.map(f => ' - ' + f).join('\n'));
  process.exitCode = failed ? 1 : 0;
} finally {
  try { fs.rmSync(ROOT, {recursive: true, force: true}); } catch {}
}
