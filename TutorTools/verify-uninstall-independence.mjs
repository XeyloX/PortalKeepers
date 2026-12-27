#!/usr/bin/env node
// Reproducible, disposable-project uninstall independence release gate.
// Uses Node builtins only, one headless Unity process at a time, and never
// touches real learner data, host client configs, or non-fixture projects.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import {gunzipSync} from 'node:zlib';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {run as runMaintenance} from './install-maintenance.mjs';

const MODULE_FILE = fileURLToPath(import.meta.url);
const MODULE_DIR = path.dirname(MODULE_FILE);
const REPO_ROOT = path.resolve(MODULE_DIR, '..');

export const EVIDENCE_SCHEMA = 'tutor-uninstall-independence-evidence-1';
export const SMOKE_SCHEMA = 'tutor-uninstall-smoke-1';
export const BUILD_SCHEMA = 'tutor-uninstall-build-1';

export const USAGE = `Tutor Study disposable uninstall independence gate

Usage:
  node TutorTools/verify-uninstall-independence.mjs [options]

Options:
  --unity <path>      Unity editor executable (default: installed Hub editor for ProjectVersion.txt)
  --archive <path>    Package archive (default: TutorTools/Releases/com.tutorstudy.editor-<current version>.tgz)
  --work <dir>        Safe parent directory for the disposable run (default: OS temp directory)
  --evidence <dir>    Evidence output directory (default: Library/UnityTutor/Verification/uninstall-independence-<stamp>)
  --keep              Keep the disposable run directory after a passing run
  --help              Show this help

The gate creates a disposable project, installs the archive, runs Tutor inspection/verification,
builds and runs a local Windows player smoke, applies approved safe uninstall to that project only,
clears fixture-owned transient Tutor/package/compile caches, reimports/recompiles/rebuilds, and
compares deterministic smoke results, game asset hashes, dependencies, builds, and canaries.

Exit codes: 0 passed, 1 failed, 2 blocked (missing Unity editor or Windows standalone build support).
`;

export function stableStringify(value) {
  if (value === null || typeof value !== 'object') return JSON.stringify(value);
  if (Array.isArray(value)) return '[' + value.map(stableStringify).join(',') + ']';
  return '{' + Object.keys(value).sort().map(k => JSON.stringify(k) + ':' + stableStringify(value[k])).join(',') + '}';
}

export function readCurrentVersion(root = REPO_ROOT) {
  const source = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
  const match = source.match(/version:\s*'([^']+)'/);
  if (!match) throw new Error('Cannot read current package version from TutorTools/package.mjs');
  return match[1];
}

export function readProjectVersion(root = REPO_ROOT) {
  const file = path.join(root, 'ProjectSettings', 'ProjectVersion.txt');
  const text = fs.readFileSync(file, 'utf8');
  const match = text.match(/m_EditorVersion:\s*([^\s]+)/);
  if (!match) throw new Error('Cannot read m_EditorVersion from ProjectSettings/ProjectVersion.txt');
  return match[1];
}

export function parseArgs(argv) {
  const opts = {unity: null, archive: null, work: null, evidence: null, keep: false, help: false};
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === '--help' || arg === '-h') opts.help = true;
    else if (arg === '--keep') opts.keep = true;
    else if (arg === '--unity' || arg === '--archive' || arg === '--work' || arg === '--evidence') {
      if (i + 1 >= argv.length || argv[i + 1].startsWith('--')) throw new Error('Missing value for ' + arg);
      opts[arg.slice(2)] = argv[++i];
    } else throw new Error('Unknown argument: ' + arg);
  }
  return opts;
}

function parseTarEntries(gzipBytes) {
  const tar = gunzipSync(gzipBytes);
  const entries = new Map();
  let offset = 0;
  let zeros = 0;
  while (offset + 512 <= tar.length) {
    const header = tar.subarray(offset, offset + 512);
    if (header.every(b => b === 0)) {
      zeros++;
      offset += 512;
      if (zeros >= 2) break;
      continue;
    }
    zeros = 0;
    const text = (start, end) => header.subarray(start, end).toString('utf8').replace(/\0.*$/s, '');
    let name = text(0, 100);
    const prefix = text(345, 500);
    if (prefix) name = prefix + '/' + name;
    const sizeText = text(124, 136).trim();
    const size = sizeText ? parseInt(sizeText, 8) : 0;
    if (!Number.isFinite(size) || size < 0) throw new Error('invalid tar size for ' + name);
    offset += 512;
    if (offset + size > tar.length) throw new Error('truncated tar entry ' + name);
    const type = text(156, 157) || '0';
    if (type === '0' || type === '\0') entries.set(name, tar.subarray(offset, offset + size));
    offset += Math.ceil(size / 512) * 512;
  }
  return entries;
}

export function validateArchive(archivePath, options = {}) {
  const expectedVersion = options.expectedVersion || readCurrentVersion();
  const manifestPath = options.manifestPath || path.join(REPO_ROOT, 'TutorTools', 'release-manifest.json');
  const failures = [];
  const result = {
    schema: 'tutor-uninstall-archive-check-1',
    ok: false,
    path: archivePath ? path.resolve(archivePath) : '',
    expectedVersion,
    bytes: 0,
    sha256: '',
    packageName: '',
    version: '',
    entryCount: 0,
    totalUncompressedBytes: 0,
    manifestRecorded: false,
    manifestArchive: '',
    failures
  };
  const fail = message => failures.push(message);
  if (!archivePath || !fs.existsSync(result.path || '')) {
    fail('archive is missing: ' + (archivePath || '<empty>'));
  }
  let bytes = null;
  if (result.path && fs.existsSync(result.path)) {
    try {
      bytes = fs.readFileSync(result.path);
      result.bytes = bytes.length;
      result.sha256 = crypto.createHash('sha256').update(bytes).digest('hex');
      if (bytes.length === 0) fail('archive is empty');
    } catch (error) {
      fail('archive unreadable: ' + error.message);
    }
  }
  if (bytes) {
    try {
      const entries = parseTarEntries(bytes);
      result.entryCount = entries.size;
      if (entries.size === 0 || entries.size > 512) fail('archive entry count out of bounds: ' + entries.size);
      let totalBytes = 0;
      for (const [name, data] of entries) {
        totalBytes += data.length;
        if (!name || name.startsWith('/') || name.includes('\\') || name.split('/').includes('..'))
          fail('unsafe archive path: ' + name);
      }
      result.totalUncompressedBytes = totalBytes;
      if (totalBytes > 6 * 1024 * 1024) fail('archive uncompressed size exceeds 6 MiB');
      const packageData = entries.get('package/package.json');
      if (!packageData) fail('package/package.json missing from archive');
      else {
        try {
          const pkg = JSON.parse(packageData.toString('utf8'));
          result.packageName = pkg.name || '';
          result.version = pkg.version || '';
          if (pkg.name !== 'com.tutorstudy.editor') fail('unexpected package name: ' + result.packageName);
          if (pkg.version !== expectedVersion)
            fail('package version mismatch: ' + result.version + ' != ' + expectedVersion);
        } catch (error) {
          fail('package/package.json invalid: ' + error.message);
        }
      }
      for (const required of ['package/Editor/TutorInspection.cs', 'package/Editor/TutorStudy.Editor.asmdef',
        'package/Tools/install-maintenance.mjs', 'package/README.md']) {
        if (!entries.has(required)) fail('expected archive entry missing: ' + required);
      }
    } catch (error) {
      fail('archive unreadable: ' + error.message);
    }
  }
  try {
    const manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));
    const release = (manifest.releases || []).find(r => r && r.version === expectedVersion);
    if (!release) fail('release manifest has no entry for ' + expectedVersion);
    else {
      result.manifestRecorded = true;
      result.manifestArchive = release.archive || '';
      const expectedArchive = 'TutorTools/Releases/com.tutorstudy.editor-' + expectedVersion + '.tgz';
      if (result.manifestArchive !== expectedArchive)
        fail('release manifest archive path mismatch: ' + result.manifestArchive);
      if (release.bytes !== result.bytes)
        fail('release manifest byte size mismatch: ' + release.bytes + ' != ' + result.bytes);
      if (release.sha256 !== result.sha256)
        fail('release manifest sha256 mismatch: ' + release.sha256 + ' != ' + result.sha256);
    }
  } catch (error) {
    fail('release manifest unreadable: ' + error.message);
  }
  result.ok = failures.length === 0;
  return result;
}

export function detectStandaloneSupport(unityExe) {
  const executable = unityExe ? path.resolve(unityExe) : '';
  const supportDir = executable
    ? path.join(path.dirname(executable), 'Data', 'PlaybackEngines', 'windowsstandalonesupport')
    : '';
  let editorExists = false;
  let buildSupportPresent = false;
  try { editorExists = Boolean(executable) && fs.existsSync(executable) && fs.statSync(executable).isFile(); } catch {}
  try { buildSupportPresent = Boolean(supportDir) && fs.existsSync(supportDir) && fs.statSync(supportDir).isDirectory(); } catch {}
  return {unityExe: executable, editorExists, supportDir, buildSupportPresent};
}

export function blockedReason({unityExe, editorExists, buildSupportPresent}) {
  if (!editorExists) return 'Unity editor executable not found: ' + (unityExe || '<unset>');
  if (!buildSupportPresent)
    return 'Windows Standalone build support module (Data/PlaybackEngines/windowsstandalonesupport) is not installed beside ' +
      (unityExe || '<unset>') + '; installed-player build verification is blocked.';
  return '';
}

export function isInside(parent, child) {
  if (!parent || !child) return false;
  const rel = path.relative(path.resolve(parent), path.resolve(child));
  return rel === '' || (!rel.startsWith('..' + path.sep) && rel !== '..' && !path.isAbsolute(rel));
}

export function isStrictlyInside(parent, child) {
  if (!parent || !child) return false;
  return path.resolve(parent).toLowerCase() !== path.resolve(child).toLowerCase() && isInside(parent, child);
}

function isFilesystemRoot(target) {
  const resolved = path.resolve(target);
  return resolved.toLowerCase() === path.parse(resolved).root.toLowerCase();
}

function containsSensitiveComponent(target) {
  return path.resolve(target).split(/[\\/]+/).some(segment =>
    /^(unitytutorsandbox|portalkeepers|gates)$/i.test(segment));
}

export function validateDisposable({repoRoot, baseWork, runRoot, projectRoot, configRoot, backupRoot}) {
  const failures = [];
  const entries = [
    ['repoRoot', repoRoot], ['baseWork', baseWork], ['runRoot', runRoot],
    ['projectRoot', projectRoot], ['configRoot', configRoot], ['backupRoot', backupRoot]
  ];
  const paths = {};
  for (const [name, value] of entries) {
    if (!value) { failures.push(name + ' is required'); paths[name] = ''; }
    else paths[name] = path.resolve(value);
  }
  const {repoRoot: repo, baseWork: base, runRoot: run, projectRoot: project,
    configRoot: config, backupRoot: backup} = paths;
  if (repo && base && (isInside(repo, base) || isInside(base, repo)))
    failures.push('base work must be outside the repository');
  if (base && isFilesystemRoot(base)) failures.push('base work must not be a filesystem or drive root');
  if (base && base.toLowerCase() === path.resolve(os.homedir()).toLowerCase())
    failures.push('base work must not be the user home directory');
  for (const [name, value] of [['baseWork', base], ['runRoot', run], ['projectRoot', project],
    ['configRoot', config], ['backupRoot', backup]]) {
    if (value && containsSensitiveComponent(value))
      failures.push(name + ' refers to a protected directory');
  }
  if (base && run && !isStrictlyInside(base, run))
    failures.push('run root must be strictly inside base work');
  if (run && project && !isStrictlyInside(run, project))
    failures.push('project root must be strictly inside run root');
  for (const [name, value] of [['configRoot', config], ['backupRoot', backup]]) {
    if (run && value && !isStrictlyInside(run, value))
      failures.push(name + ' must be strictly inside run root');
  }
  for (const [name, value] of [['configRoot', config], ['backupRoot', backup]]) {
    if (project && value && (isInside(project, value) || isInside(value, project)))
      failures.push(name + ' must be separate from project root');
  }
  if (config && backup && (isInside(config, backup) || isInside(backup, config)))
    failures.push('config and backup roots must be separate');
  if (project && containsSensitiveComponent(project))
    failures.push('project root refers to a protected directory');
  return {ok: failures.length === 0, failures};
}

export function isSafeRemovalTarget(target, {allowedParent, repoRoot = REPO_ROOT} = {}) {
  if (!target || !allowedParent) return false;
  const resolved = path.resolve(target);
  if (!isStrictlyInside(allowedParent, resolved)) return false;
  if (repoRoot && isInside(repoRoot, resolved)) return false;
  if (containsSensitiveComponent(resolved)) return false;
  if (isFilesystemRoot(resolved)) return false;
  return true;
}

function validatePassedChecks(name, failures, checks) {
  if (!Array.isArray(checks) || checks.length === 0) failures.push(name + ': checks missing');
  else {
    const failed = checks.filter(c => !c || c.passed !== true);
    if (failed.length) failures.push(name + ': ' + failed.length + ' check(s) failed');
  }
}

export function validateFixtureSetup(result) {
  const failures = [];
  if (!result || result.schema !== 'tutor-uninstall-fixture-setup-1') failures.push('setup schema mismatch');
  if (!result || result.ok !== true) failures.push('setup did not report ok');
  if (!result || result.scenePath !== 'Assets/Scenes/Gameplay.unity') failures.push('setup scene path mismatch');
  if (!result || result.prefabPath !== 'Assets/Prefabs/CrystalPickup.prefab') failures.push('setup prefab path mismatch');
  if (!result || !result.unityVersion) failures.push('setup unityVersion missing');
  if (!result || !(result.objectCount >= 5)) failures.push('setup object count too small');
  if (result && result.error) failures.push('setup error: ' + result.error);
  return {ok: failures.length === 0, failures};
}

export function validateTutorProbe(result, expectedVersion = null) {
  const failures = [];
  if (!result || result.schema !== 'tutor-uninstall-tutor-probe-1') failures.push('probe schema mismatch');
  if (!result || result.ok !== true) failures.push('probe did not report ok');
  if (!result || !result.unityVersion) failures.push('probe unityVersion missing');
  if (!result || !result.tutorVersion) failures.push('probe tutorVersion missing');
  if (expectedVersion && result && result.tutorVersion !== expectedVersion)
    failures.push('probe tutorVersion mismatch: ' + result.tutorVersion + ' != ' + expectedVersion);
  if (!result || result.projectSchema !== 'tutor-project-settings-1') failures.push('project inspection schema mismatch');
  if (!result || result.packagePresent !== true ||
    !String(result.packageRecord || '').startsWith('com.tutorstudy.editor@'))
    failures.push('Tutor package not reported by project inspection');
  if (!result || result.editorSchema !== 'tutor-inspection-1' || result.editorScope !== 'inspect.editor')
    failures.push('editor inspection schema/scope mismatch');
  if (!result || result.missingScriptCount !== 0) failures.push('probe reported missing scripts');
  if (!result || result.brokenReferenceCount !== 0) failures.push('probe reported broken references');
  if (!result || result.prefabAssetPath !== 'Assets/Prefabs/CrystalPickup.prefab')
    failures.push('probe did not verify prefab link');
  if (!result || !(result.prefabInstanceCount >= 1)) failures.push('probe found no prefab instance');
  if (!result || result.assetsSchema !== 'tutor-inspection-1' || !(result.assetsItemCount > 0))
    failures.push('assets inspection evidence missing');
  if (!result || result.settingsSchema !== 'tutor-inspection-1' ||
    result.settingsUnityVersionItem !== 'application.unityVersion=' + (result ? result.unityVersion : ''))
    failures.push('settings inspection evidence missing');
  if (!result || !(result.runtimeCheckCount >= 10)) failures.push('runtime check count too small');
  if (!result || !Array.isArray(result.runtimeChecks) ||
    result.runtimeChecks.length !== result.runtimeCheckCount) failures.push('runtime check array mismatch');
  else if (result.runtimeChecks.some(c => !c || c.passed !== true))
    failures.push('one or more runtime checks failed');
  validatePassedChecks('probe', failures, result ? result.checks : null);
  if (result && result.error) failures.push('probe error: ' + result.error);
  return {ok: failures.length === 0, failures};
}

export function validateReferenceReport(result) {
  const failures = [];
  if (!result || result.schema !== 'tutor-uninstall-reference-1') failures.push('reference schema mismatch');
  if (!result || result.ok !== true) failures.push('reference verification did not report ok');
  if (!result || !result.unityVersion) failures.push('reference unityVersion missing');
  if (!result || result.missingScriptCount !== 0) failures.push('reference missing script count is not zero');
  if (!result || result.brokenReferenceCount !== 0) failures.push('reference broken reference count is not zero');
  if (!result || result.prefabInstanceLinked !== true || result.prefabAssetPath !== 'Assets/Prefabs/CrystalPickup.prefab')
    failures.push('reference prefab link not verified');
  if (!result || !(result.checkCount >= 20)) failures.push('reference check count too small');
  if (!result || !Array.isArray(result.checks) || result.checks.length !== result.checkCount)
    failures.push('reference check array mismatch');
  else if (result.checks.some(c => !c || c.passed !== true)) failures.push('one or more reference checks failed');
  if (result && result.error) failures.push('reference error: ' + result.error);
  return {ok: failures.length === 0, failures};
}

export function validateBuildReport(result, expectedOutput = null) {
  const failures = [];
  if (!result || result.schema !== BUILD_SCHEMA) failures.push('build schema mismatch');
  if (!result || result.status !== 'succeeded') failures.push('build status is not succeeded: ' + (result ? result.status : '<missing>'));
  if (!result || result.buildSupportAvailable !== true) failures.push('build support not reported available');
  if (!result || result.result !== 'Succeeded') failures.push('build result is not Succeeded: ' + (result ? result.result : '<missing>'));
  if (!result || result.totalErrors !== 0) failures.push('build reported errors');
  if (!result || result.executableExists !== true) failures.push('build executable missing');
  if (expectedOutput && result && path.resolve(String(result.executablePath || '')).toLowerCase() !==
    path.resolve(expectedOutput).toLowerCase()) failures.push('build executable path mismatch');
  if (result && result.error) failures.push('build error: ' + result.error);
  return {ok: failures.length === 0, failures};
}

export function validateSmokeResult(result) {
  const failures = [];
  if (!result || result.schema !== SMOKE_SCHEMA) failures.push('smoke schema mismatch');
  if (!result || result.allAssertionsPassed !== true) failures.push('smoke assertions did not all pass');
  if (!result || result.failedChecks !== 0) failures.push('smoke reported failed checks');
  if (!result || !(result.totalChecks >= 20)) failures.push('smoke check count too small');
  if (!result || result.scene !== 'Gameplay') failures.push('smoke scene mismatch');
  if (!result || !Array.isArray(result.checks) || result.checks.length !== result.totalChecks)
    failures.push('smoke check array mismatch');
  else {
    if (result.checks.some(c => !c || c.passed !== true)) failures.push('smoke contains failed checks');
    const names = result.checks.map(c => c && c.name);
    if (new Set(names).size !== names.length) failures.push('smoke has duplicate check names');
    if (result.checks.some(c => !c || !c.expected || !c.actual)) failures.push('smoke has empty expected/actual');
  }
  if (!result || !String(result.summary || '').startsWith('ALL_PASS '))
    failures.push('smoke summary is not ALL_PASS');
  if (result && result.failedChecks === 0 && result.totalChecks >= 20 &&
    result.summary !== 'ALL_PASS ' + result.totalChecks + '/' + result.totalChecks)
    failures.push('smoke summary count mismatch');
  return {ok: failures.length === 0, failures};
}

function canonicalSmoke(result) {
  return stableStringify({
    schema: result.schema,
    allAssertionsPassed: result.allAssertionsPassed,
    totalChecks: result.totalChecks,
    failedChecks: result.failedChecks,
    scene: result.scene,
    summary: result.summary,
    checks: (result.checks || []).map(c => ({
      name: c.name,
      passed: c.passed,
      expected: c.expected,
      actual: c.actual
    }))
  });
}

export function compareSmokeResults(before, after) {
  const failures = [];
  const b = validateSmokeResult(before);
  const a = validateSmokeResult(after);
  for (const f of b.failures) failures.push('installed smoke: ' + f);
  for (const f of a.failures) failures.push('removed smoke: ' + f);
  let equal = false;
  if (b.ok && a.ok) {
    equal = canonicalSmoke(before) === canonicalSmoke(after);
    if (!equal) {
      const beforeMap = new Map((before.checks || []).map(c => [c.name, c]));
      const afterMap = new Map((after.checks || []).map(c => [c.name, c]));
      for (const [name, c] of beforeMap) {
        const other = afterMap.get(name);
        if (!other) failures.push('removed smoke missing check ' + name);
        else if (c.passed !== other.passed || c.expected !== other.expected || c.actual !== other.actual)
          failures.push('smoke check changed: ' + name + ' (' + c.actual + ' -> ' + other.actual + ')');
      }
      for (const name of afterMap.keys()) if (!beforeMap.has(name))
        failures.push('removed smoke has extra check ' + name);
    }
  }
  return {
    ok: failures.length === 0 && equal,
    equal,
    failures,
    beforeSummary: before ? before.summary : '',
    afterSummary: after ? after.summary : ''
  };
}

function listFilesRecursive(root) {
  const files = [];
  if (!root || !fs.existsSync(root)) return files;
  const visit = (dir) => {
    const entries = fs.readdirSync(dir, {withFileTypes: true})
      .sort((a, b) => a.name.localeCompare(b.name));
    for (const entry of entries) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) visit(full);
      else if (entry.isFile()) files.push(full);
    }
  };
  visit(root);
  return files;
}

export function snapshotGameAssets(projectRoot,
  dirs = ['Assets/Gameplay', 'Assets/Scenes', 'Assets/Prefabs']) {
  const files = [];
  const missingDirs = [];
  for (const dir of dirs) {
    const abs = path.join(projectRoot, dir);
    if (!fs.existsSync(abs) || !fs.statSync(abs).isDirectory()) {
      missingDirs.push(dir);
      continue;
    }
    for (const file of listFilesRecursive(abs)) {
      const relative = path.relative(projectRoot, file).split(path.sep).join('/');
      const bytes = fs.readFileSync(file);
      files.push({
        file: relative,
        bytes: bytes.length,
        sha256: crypto.createHash('sha256').update(bytes).digest('hex')
      });
    }
  }
  files.sort((a, b) => a.file.localeCompare(b.file));
  return {schema: 'tutor-uninstall-assets-1', dirs: [...dirs], totalFiles: files.length, missingDirs, files};
}

export function compareAssetSnapshots(before, after) {
  const failures = [];
  const missing = [];
  const added = [];
  const changed = [];
  if (!before || !Array.isArray(before.files)) failures.push('before asset snapshot missing');
  if (!after || !Array.isArray(after.files)) failures.push('after asset snapshot missing');
  if (before && before.missingDirs && before.missingDirs.length)
    failures.push('before snapshot missing dirs: ' + before.missingDirs.join(','));
  if (after && after.missingDirs && after.missingDirs.length)
    failures.push('after snapshot missing dirs: ' + after.missingDirs.join(','));
  if (before && !(before.totalFiles > 0)) failures.push('before asset snapshot is empty');
  if (before && after && Array.isArray(before.files) && Array.isArray(after.files)) {
    const bmap = new Map(before.files.map(f => [f.file, f]));
    const amap = new Map(after.files.map(f => [f.file, f]));
    for (const [file, f] of bmap) {
      const other = amap.get(file);
      if (!other) { missing.push(file); failures.push('asset missing after: ' + file); }
      else if (other.sha256 !== f.sha256 || other.bytes !== f.bytes) {
        changed.push(file);
        failures.push('asset changed: ' + file);
      }
    }
    for (const file of amap.keys()) if (!bmap.has(file)) {
      added.push(file);
      failures.push('asset added after: ' + file);
    }
  }
  return {
    ok: failures.length === 0,
    failures,
    beforeFiles: before ? before.totalFiles : 0,
    afterFiles: after ? after.totalFiles : 0,
    missing,
    added,
    changed
  };
}

export function compareManifestAfterUninstall(before, after) {
  const failures = [];
  if (!before || typeof before !== 'object' || Array.isArray(before)) failures.push('before manifest invalid');
  if (!after || typeof after !== 'object' || Array.isArray(after)) failures.push('after manifest invalid');
  const bDeps = before && before.dependencies && typeof before.dependencies === 'object' ? before.dependencies : null;
  const aDeps = after && after.dependencies && typeof after.dependencies === 'object' ? after.dependencies : null;
  if (!bDeps) failures.push('before manifest dependencies missing');
  if (!aDeps) failures.push('after manifest dependencies missing');
  if (bDeps && !Object.prototype.hasOwnProperty.call(bDeps, 'com.tutorstudy.editor'))
    failures.push('before manifest does not contain com.tutorstudy.editor');
  if (bDeps && aDeps) {
    for (const key of Object.keys(bDeps)) {
      if (key === 'com.tutorstudy.editor') continue;
      if (!Object.prototype.hasOwnProperty.call(aDeps, key))
        failures.push('dependency removed unexpectedly: ' + key);
      else if (stableStringify(bDeps[key]) !== stableStringify(aDeps[key]))
        failures.push('dependency changed unexpectedly: ' + key);
    }
    for (const key of Object.keys(aDeps)) {
      if (key === 'com.tutorstudy.editor' || /^com\.tutorstudy(\.|$)/i.test(key))
        failures.push('Tutor dependency remains: ' + key);
      else if (!Object.prototype.hasOwnProperty.call(bDeps, key))
        failures.push('unexpected dependency added: ' + key);
    }
  }
  if (before && after && typeof before === 'object' && typeof after === 'object') {
    const bOther = {...before}; delete bOther.dependencies;
    const aOther = {...after}; delete aOther.dependencies;
    if (stableStringify(bOther) !== stableStringify(aOther))
      failures.push('manifest fields other than dependencies changed unexpectedly');
  }
  return {
    ok: failures.length === 0,
    failures,
    remainingDependencies: aDeps ? Object.keys(aDeps).sort() : []
  };
}

export function scanBuildOutputs(buildDir, options = {}) {
  const canaries = (options.canaries || []).filter(Boolean);
  const markers = [
    'com.tutorstudy.editor', 'TutorStudy', 'TutorInspection', 'TutorAutomation',
    'UnityTutor', 'tutor-mcp', 'install-maintenance.mjs', 'TutorGateProbe', ...canaries
  ];
  const asciiMarkers = markers.map(m => ({marker: m, bytes: Buffer.from(m, 'utf8')}));
  const utf16Markers = markers.map(m => ({marker: m, bytes: Buffer.from(m, 'utf16le')}));
  const pathPattern = /(com\.tutorstudy|tutorstudy|tutor-study|tutor-mcp|unitytutor|install-maintenance|tutorgate|tutor-gate)/i;
  const findings = [];
  const managedAssemblies = [];
  let filesScanned = 0;
  if (!buildDir || !fs.existsSync(buildDir) || !fs.statSync(buildDir).isDirectory()) {
    return {ok: false, buildDir: buildDir || '', filesScanned: 0, findings: [{type: 'missing-build-dir', file: '', detail: 'build directory missing'}], managedAssemblies};
  }
  let bytesScanned = 0;
  for (const file of listFilesRecursive(buildDir)) {
    const relative = path.relative(buildDir, file).split(path.sep).join('/');
    filesScanned++;
    if (pathPattern.test(relative) || canaries.some(c => relative.includes(c)))
      findings.push({type: 'path', file: relative, detail: 'Tutor-related or canary path in build'});
    if (/(^|\/)[^/]+_Data\/Managed\/[^/]+\.dll$/i.test(relative)) {
      const stat = fs.statSync(file);
      managedAssemblies.push({file: relative, bytes: stat.size});
    }
    let bytes;
    try { bytes = fs.readFileSync(file); } catch (error) {
      findings.push({type: 'unreadable', file: relative, detail: error.message});
      continue;
    }
    bytesScanned += bytes.length;
    for (const {marker, bytes: needle} of asciiMarkers) {
      if (bytes.indexOf(needle) !== -1) {
        findings.push({type: 'content', file: relative, detail: 'contains marker: ' + marker});
        if (findings.length > 200) break;
      }
    }
    for (const {marker, bytes: needle} of utf16Markers) {
      if (bytes.indexOf(needle) !== -1) {
        findings.push({type: 'content-utf16', file: relative, detail: 'contains UTF-16 marker: ' + marker});
        if (findings.length > 200) break;
      }
    }
    if (findings.length > 200) break;
  }
  managedAssemblies.sort((a, b) => a.file.localeCompare(b.file));
  return {
    ok: findings.length === 0,
    buildDir,
    filesScanned,
    bytesScanned,
    findings,
    managedAssemblies
  };
}

export function compareManagedAssemblies(beforeList, afterList) {
  const failures = [];
  const toMap = list => new Map((list || []).map(a => [a && a.file, a]));
  const bmap = toMap(beforeList);
  const amap = toMap(afterList);
  const missing = [];
  const extra = [];
  if (!Array.isArray(beforeList) || beforeList.length === 0) failures.push('installed managed assembly list is empty');
  if (!Array.isArray(afterList) || afterList.length === 0) failures.push('removed managed assembly list is empty');
  for (const file of bmap.keys()) if (!amap.has(file)) { missing.push(file); failures.push('managed assembly missing after uninstall: ' + file); }
  for (const file of amap.keys()) if (!bmap.has(file)) { extra.push(file); failures.push('managed assembly added after uninstall: ' + file); }
  for (const file of [...bmap.keys(), ...amap.keys()]) {
    if (/tutorstudy/i.test(path.basename(file || '')))
      failures.push('Tutor assembly present: ' + file);
  }
  const hasGameAssembly = list => (list || []).some(a => a && path.basename(a.file || '').toLowerCase() === 'assembly-csharp.dll');
  if (!hasGameAssembly(beforeList)) failures.push('installed build missing Assembly-CSharp.dll');
  if (!hasGameAssembly(afterList)) failures.push('removed build missing Assembly-CSharp.dll');
  return {
    ok: failures.length === 0,
    failures,
    missing,
    extra,
    beforeCount: bmap.size,
    afterCount: amap.size
  };
}

function scanTextFilesForMarker(root, marker, maxFileBytes = 2 * 1024 * 1024) {
  const hits = [];
  if (!root || !fs.existsSync(root)) return hits;
  const needle = Buffer.from(marker, 'utf8');
  const needleLower = Buffer.from(marker.toLowerCase(), 'utf8');
  for (const file of listFilesRecursive(root)) {
    try {
      if (fs.statSync(file).size > maxFileBytes) continue;
      const bytes = fs.readFileSync(file);
      if (bytes.indexOf(needle) !== -1 || bytes.indexOf(needleLower) !== -1)
        hits.push(file);
    } catch {}
  }
  return hits;
}

export function findProjectTutorResidue(projectRoot) {
  const findings = [];
  const add = (type, detail) => findings.push({type, detail});
  const manifestFile = path.join(projectRoot, 'Packages', 'manifest.json');
  if (fs.existsSync(manifestFile)) {
    try {
      const text = fs.readFileSync(manifestFile, 'utf8');
      const parsed = JSON.parse(text);
      const deps = parsed && parsed.dependencies && typeof parsed.dependencies === 'object' ? parsed.dependencies : {};
      for (const key of Object.keys(deps))
        if (/^com\.tutorstudy(\.|$)/i.test(key)) add('manifest-dependency', key);
      if (/tutorstudy/i.test(text)) add('manifest-content', 'Tutor marker remains in Packages/manifest.json');
    } catch (error) { add('manifest-unreadable', error.message); }
  } else add('manifest-missing', 'Packages/manifest.json is missing');
  const lockFile = path.join(projectRoot, 'Packages', 'packages-lock.json');
  if (fs.existsSync(lockFile)) {
    try {
      const text = fs.readFileSync(lockFile, 'utf8');
      if (/tutorstudy/i.test(text)) add('lockfile', 'Tutor marker remains in Packages/packages-lock.json');
    } catch (error) { add('lockfile-unreadable', error.message); }
  }
  const packageCache = path.join(projectRoot, 'Library', 'PackageCache');
  if (fs.existsSync(packageCache)) {
    for (const entry of fs.readdirSync(packageCache))
      if (/tutorstudy/i.test(entry)) add('package-cache', 'Library/PackageCache/' + entry);
  }
  const scriptAssemblies = path.join(projectRoot, 'Library', 'ScriptAssemblies');
  if (fs.existsSync(scriptAssemblies)) {
    for (const file of listFilesRecursive(scriptAssemblies)) {
      const relative = path.relative(projectRoot, file).split(path.sep).join('/');
      if (/tutorstudy/i.test(path.basename(file))) add('script-assembly-name', relative);
      try {
        const bytes = fs.readFileSync(file);
        if (bytes.indexOf(Buffer.from('TutorStudy', 'utf8')) !== -1 ||
          bytes.indexOf(Buffer.from('TutorStudy', 'utf16le')) !== -1)
          add('script-assembly-content', relative);
      } catch {}
    }
  }
  for (const relative of ['Assets/TutorStudy', 'Assets/TutorGateProbe', 'Library/TutorStudy',
    'Library/UnityTutor', 'UserSettings/TutorStudy']) {
    if (fs.existsSync(path.join(projectRoot, relative))) add('residue-path', relative);
  }
  const packageManager = path.join(projectRoot, 'Library', 'PackageManager');
  if (fs.existsSync(packageManager)) {
    for (const hit of scanTextFilesForMarker(packageManager, 'tutorstudy'))
      add('package-manager', path.relative(projectRoot, hit).split(path.sep).join('/'));
  }
  return {ok: findings.length === 0, findings};
}

export function cleanupFixtureTutorData(projectRoot, runRoot = null) {
  const removed = [];
  const skipped = [];
  const notes = [
    'Only the disposable fixture project is cleaned; game scripts, scene, prefab, and remaining manifest dependencies are preserved.',
    'Clean import uses removal of generated package cache/manager state, lockfile, and compiled script/build caches so Unity resolves and recompiles from the post-uninstall manifest.'
  ];
  const removeRelative = (relative) => {
    const target = path.join(projectRoot, relative);
    if (!isSafeRemovalTarget(target, {allowedParent: projectRoot, repoRoot: REPO_ROOT}))
      throw new Error('Refusing unsafe cleanup target: ' + target);
    if (!fs.existsSync(target)) { skipped.push(relative); return; }
    fs.rmSync(target, {recursive: true, force: true});
    if (fs.existsSync(target)) throw new Error('Cleanup target still exists: ' + target);
    removed.push(relative);
  };
  for (const relative of [
    'Assets/TutorGateProbe',
    'Assets/TutorGateProbe.meta',
    'Library/TutorStudy',
    'Library/UnityTutor',
    'UserSettings/TutorStudy',
    'Packages/packages-lock.json',
    'Library/PackageCache',
    'Library/PackageManager',
    'Library/ScriptAssemblies',
    'Library/Bee'
  ]) removeRelative(relative);
  return {removed, skipped, notes, runRoot};
}

export function renderSummary(evidence) {
  const lines = [];
  lines.push('Tutor Study uninstall independence gate');
  lines.push('status: ' + evidence.status);
  lines.push('schema: ' + evidence.schema);
  lines.push('generatedUtc: ' + evidence.generatedUtc);
  lines.push('completedUtc: ' + (evidence.completedUtc || ''));
  if (evidence.environment && evidence.environment.archive) {
    const a = evidence.environment.archive;
    lines.push('archive: ' + (a.path || '') + ' bytes=' + (a.bytes || 0) + ' sha256=' + (a.sha256 || '') +
      ' version=' + (a.version || '') + ' manifestRecorded=' + Boolean(a.manifestRecorded));
  }
  if (evidence.environment && evidence.environment.unity)
    lines.push('unity: ' + evidence.environment.unity.executable + ' version=' +
      (evidence.environment.unity.projectVersion || '') + ' buildSupport=' +
      Boolean(evidence.environment.unity.buildSupportPresent));
  if (evidence.summary) lines.push('summary: ' + evidence.summary);
  if (evidence.blocker) lines.push('blocker: ' + evidence.blocker);
  if (evidence.checkSummary)
    lines.push('checks: passed=' + evidence.checkSummary.passed + ' failed=' + evidence.checkSummary.failed +
      ' total=' + evidence.checkSummary.total);
  if (evidence.smoke && evidence.smoke.comparison)
    lines.push('smoke: installed=' + evidence.smoke.comparison.beforeSummary + ' removed=' +
      evidence.smoke.comparison.afterSummary + ' equivalent=' + Boolean(evidence.smoke.comparison.equal));
  if (evidence.assets && evidence.assets.comparison)
    lines.push('gameAssets: before=' + evidence.assets.comparison.beforeFiles + ' after=' +
      evidence.assets.comparison.afterFiles + ' unchanged=' + Boolean(evidence.assets.comparison.ok));
  if (evidence.builds) {
    lines.push('buildInstalled: files=' + (evidence.builds.installed ? evidence.builds.installed.filesScanned : 0) +
      ' tutorFindings=' + (evidence.builds.installed ? evidence.builds.installed.findings.length : 'n/a'));
    lines.push('buildRemoved: files=' + (evidence.builds.removed ? evidence.builds.removed.filesScanned : 0) +
      ' tutorFindings=' + (evidence.builds.removed ? evidence.builds.removed.findings.length : 'n/a'));
    if (evidence.builds.managedComparison)
      lines.push('managedAssemblies: installed=' + evidence.builds.managedComparison.beforeCount +
        ' removed=' + evidence.builds.managedComparison.afterCount +
        ' equal=' + Boolean(evidence.builds.managedComparison.ok));
  }
  if (evidence.cleanup)
    lines.push('disposableRunRetained: ' + Boolean(evidence.cleanup.retained) +
      ' removedEntries=' + ((evidence.cleanup.removed || []).length));
  if (evidence.scope && Array.isArray(evidence.scope.excluded) && evidence.scope.excluded.length) {
    lines.push('scope.excluded:');
    for (const item of evidence.scope.excluded) lines.push('  - ' + item);
  }
  if (evidence.failures && evidence.failures.length) {
    lines.push('failures:');
    for (const failure of evidence.failures) lines.push('  - ' + failure);
  }
  return lines.join('\n') + '\n';
}

function readJsonFile(file) {
  if (!file || !fs.existsSync(file)) return null;
  try { return JSON.parse(fs.readFileSync(file, 'utf8')); } catch { return null; }
}

function sha256File(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

function tailFile(file, maxChars = 3500) {
  if (!file || !fs.existsSync(file)) return '';
  try {
    const text = fs.readFileSync(file, 'utf8');
    return text.length <= maxChars ? text : text.slice(-maxChars);
  } catch { return ''; }
}

function runProcess(executable, args, {cwd, timeoutMs = 300000} = {}) {
  const started = Date.now();
  const result = spawnSync(executable, args, {
    cwd,
    encoding: 'utf8',
    timeout: timeoutMs,
    windowsHide: true,
    maxBuffer: 16 * 1024 * 1024
  });
  return {
    status: result.status,
    signal: result.signal || null,
    error: result.error ? String(result.error.message || result.error) : '',
    stdout: result.stdout || '',
    stderr: result.stderr || '',
    seconds: Number(((Date.now() - started) / 1000).toFixed(3))
  };
}

class BlockedError extends Error {}

export function main(argv = process.argv.slice(2)) {
  let opts;
  try { opts = parseArgs(argv); }
  catch (error) {
    console.error('UNINSTALL_GATE_ARG_ERROR: ' + error.message);
    return 1;
  }
  if (opts.help) {
    process.stdout.write(USAGE);
    return 0;
  }

  const startedAt = new Date().toISOString();
  const stamp = startedAt.replace(/[-:]/g, '').replace(/\.\d+Z$/, 'Z') + '-' +
    crypto.randomBytes(3).toString('hex');
  const version = readCurrentVersion();
  const projectVersion = readProjectVersion();
  const archivePath = path.resolve(opts.archive ||
    path.join(REPO_ROOT, 'TutorTools', 'Releases', 'com.tutorstudy.editor-' + version + '.tgz'));
  const unityExe = path.resolve(opts.unity ||
    (process.platform === 'win32'
      ? path.join(process.env.ProgramFiles || 'C:/Program Files', 'Unity', 'Hub', 'Editor',
        projectVersion, 'Editor', 'Unity.exe')
      : path.join('/opt', 'Unity', 'Hub', 'Editor', projectVersion, 'Editor', 'Unity')));
  const baseWork = path.resolve(opts.work || path.join(os.tmpdir(), 'tutor-uninstall-gate-work'));
  const runRoot = path.join(baseWork, 'run-' + stamp);
  const projectRoot = path.join(runRoot, 'project');
  const configRoot = path.join(runRoot, 'config');
  const backupRoot = path.join(runRoot, 'backups');
  const buildInstalledDir = path.join(runRoot, 'build-installed');
  const buildRemovedDir = path.join(runRoot, 'build-removed');
  const evidenceDir = path.resolve(opts.evidence ||
    path.join(REPO_ROOT, 'Library', 'UnityTutor', 'Verification', 'uninstall-independence-' + stamp));
  const stagesDir = path.join(evidenceDir, 'stages');

  const roots = validateDisposable({repoRoot: REPO_ROOT, baseWork, runRoot, projectRoot,
    configRoot, backupRoot});
  if (!roots.ok) {
    console.error('UNINSTALL_GATE_UNSAFE_ROOTS:\n' + roots.failures.join('\n'));
    return 1;
  }

  const evidencePath = path.join(evidenceDir, 'uninstall-independence-evidence.json');
  const summaryPath = path.join(evidenceDir, 'summary.txt');
  const failures = [];
  const checks = [];
  const check = (name, passed, detail) => {
    const ok = Boolean(passed);
    checks.push({name, passed: ok, detail: String(detail == null ? '' : detail)});
    if (!ok) failures.push(name + ': ' + String(detail == null ? '' : detail));
    return ok;
  };
  const ensure = (name, condition, detail) => {
    if (!check(name, condition, detail)) throw new Error(name + ' failed');
    return true;
  };

  let gitHead = '';
  try {
    const git = spawnSync('git', ['-C', REPO_ROOT, 'rev-parse', 'HEAD'], {encoding: 'utf8', windowsHide: true});
    if (git.status === 0) gitHead = git.stdout.trim();
  } catch {}

  const canaryToken = 'synthetic-tutor-canary-' + crypto.randomBytes(12).toString('hex');
  const canaryLocations = [
    'Library/TutorStudy/gate-canary.txt',
    'UserSettings/TutorStudy/gate-canary.json'
  ];
  const evidence = {
    schema: EVIDENCE_SCHEMA,
    status: 'running',
    generatedUtc: startedAt,
    completedUtc: null,
    summary: '',
    environment: {
      repoRoot: REPO_ROOT,
      gitHead,
      node: process.version,
      platform: process.platform,
      archive: {
        expectedVersion: version,
        path: archivePath,
        bytes: 0,
        sha256: '',
        version: '',
        manifestRecorded: false
      },
      unity: {
        executable: unityExe,
        projectVersion,
        editorPathVersion: path.basename(path.dirname(path.dirname(unityExe))),
        supportDir: path.join(path.dirname(unityExe), 'Data', 'PlaybackEngines', 'windowsstandalonesupport'),
        editorExists: false,
        buildSupportPresent: false
      }
    },
    fixture: {
      projectRoot,
      scenePath: 'Assets/Scenes/Gameplay.unity',
      prefabPath: 'Assets/Prefabs/CrystalPickup.prefab',
      sourceRoot: 'TutorTools/Verification/UninstallIndependence/Assets',
      gameplayScripts: [
        'Assets/Gameplay/PlayerMotor.cs',
        'Assets/Gameplay/Pickup.cs',
        'Assets/Gameplay/ScoreKeeper.cs',
        'Assets/Gameplay/FixtureLevel.cs',
        'Assets/Gameplay/FixtureSmokeRunner.cs'
      ],
      canary: {
        synthetic: true,
        token: canaryToken,
        locations: [...canaryLocations]
      }
    },
    stages: {},
    checks,
    checkSummary: {total: 0, passed: 0, failed: 0},
    cleanup: {runRoot, removed: [], skipped: [], notes: [], retained: false, runRootRemoved: false},
    scope: {
      included: [
        'Disposable Unity project created under an isolated run directory from the actual private development archive.',
        'Ordinary gameplay scripts, serialized references, prefab instance, and scene inspected/verified by installed Tutor package.',
        'Real local StandaloneWindows64 (Mono) player build and deterministic in-player smoke execution before and after uninstall.',
        'Safe uninstall applied with explicit --project/--config-root/--backup-root/--approved to the disposable project only.',
        'Fixture-owned transient Tutor probe, package cache/manager state, lockfile, and compile caches cleared for clean import.',
        'Deterministic smoke equivalence, game asset hashes, manifest dependency diff, managed assembly set, build content scan, and synthetic canary checks.'
      ],
      excluded: [
        'No public registry or distribution publication; no package version, archive, manifest, or licensing changes.',
        'No installs into system Unity, no host client config changes, no use of real credentials, real learner data, UnityTutorSandbox, PortalKeepers, or Gates.',
        'No cross-platform, IL2CPP, GPU/graphics, UI, network, or non-fixture project coverage.',
        'No claim that unrelated Tutor features, external packages, or host maintenance rollback are covered by this gate.'
      ]
    },
    limitations: [
      'Coverage is one local Windows x64 Mono player fixture using built-in Unity modules and the ' + version + ' development archive.',
      'The uninstall maintenance command deliberately leaves packages-lock.json/PackageCache untouched; this gate clears generated project caches/lockfile as fixture cleanup to prove clean reimport.',
      'Synthetic canaries are planted only in fixture-owned Tutor transient folders and never contain real credentials.',
      'Build content scanning covers Tutor/canary markers in the disposable player output, not every possible obfuscated payload.',
      'The gate requires the installed Unity editor and Windows standalone support module; absence reports blocked with exit code 2.'
    ],
    smoke: {installed: null, removed: null, comparison: null},
    assets: {before: null, after: null, comparison: null},
    builds: {installed: null, removed: null, managedComparison: null},
    uninstall: null,
    reference: null,
    residue: null,
    failures
  };

  const writeEvidence = (status) => {
    evidence.status = status;
    evidence.completedUtc = new Date().toISOString();
    evidence.failures = [...new Set(failures)];
    evidence.checkSummary = {
      total: checks.length,
      passed: checks.filter(c => c.passed).length,
      failed: checks.filter(c => !c.passed).length
    };
    fs.mkdirSync(evidenceDir, {recursive: true});
    fs.writeFileSync(evidencePath, JSON.stringify(evidence, null, 2) + '\n');
    fs.writeFileSync(summaryPath, renderSummary(evidence));
  };

  const finishEarly = (status) => {
    evidence.cleanup.retained = false;
    evidence.cleanup.runRootRemoved = false;
    evidence.cleanup.notes.push('Disposable run directory was not created because preflight ' + status + '.');
    writeEvidence(status);
    console.log(renderSummary(evidence).trimEnd());
    console.log('Evidence: ' + evidencePath);
    return status === 'blocked' ? 2 : status === 'passed' ? 0 : 1;
  };

  // Preflight: archive, editor, and build support are validated before creating a fixture project.
  const archiveCheck = validateArchive(archivePath, {expectedVersion: version});
  evidence.environment.archive = {
    expectedVersion: version,
    path: archivePath,
    bytes: archiveCheck.bytes,
    sha256: archiveCheck.sha256,
    version: archiveCheck.version,
    packageName: archiveCheck.packageName,
    entryCount: archiveCheck.entryCount,
    manifestRecorded: archiveCheck.manifestRecorded,
    check: archiveCheck
  };
  if (!check('archive.integrity', archiveCheck.ok,
    archiveCheck.ok ? 'version ' + version + ' bytes ' + archiveCheck.bytes + ' sha256 ' + archiveCheck.sha256
      : archiveCheck.failures.join('; '))) {
    return finishEarly('failed');
  }
  const support = detectStandaloneSupport(unityExe);
  evidence.environment.unity.editorExists = support.editorExists;
  evidence.environment.unity.buildSupportPresent = support.buildSupportPresent;
  evidence.environment.unity.supportDir = support.supportDir;
  if (evidence.environment.unity.editorPathVersion.toLowerCase() !== projectVersion.toLowerCase())
    check('editor.versionPath', false, 'Unity path version ' + evidence.environment.unity.editorPathVersion +
      ' does not match ProjectVersion.txt ' + projectVersion);
  else check('editor.versionPath', true, projectVersion);
  const blocked = blockedReason({unityExe, editorExists: support.editorExists,
    buildSupportPresent: support.buildSupportPresent});
  if (blocked) {
    evidence.blocker = blocked;
    evidence.summary = 'BLOCKED: ' + blocked;
    check('editor.buildSupport', false, blocked);
    return finishEarly('blocked');
  }
  check('editor.buildSupport', true, 'windowsstandalonesupport present');
  if (!evidence.checks.every(c => c.passed)) return finishEarly('failed');

  let status = 'failed';
  let stage = 'setup';
  evidence.summary = 'Fixture project prepared; stage execution started.';

  try {
    fs.mkdirSync(stagesDir, {recursive: true});
    fs.mkdirSync(runRoot, {recursive: true});
    fs.mkdirSync(projectRoot, {recursive: true});
    fs.mkdirSync(configRoot, {recursive: true});
    fs.mkdirSync(path.join(projectRoot, 'Assets'), {recursive: true});
    fs.mkdirSync(path.join(projectRoot, 'Packages'), {recursive: true});
    fs.mkdirSync(path.join(projectRoot, 'ProjectSettings'), {recursive: true});
    fs.cpSync(path.join(REPO_ROOT, 'TutorTools', 'Verification', 'UninstallIndependence', 'Assets'),
      path.join(projectRoot, 'Assets'), {recursive: true});
    fs.copyFileSync(path.join(REPO_ROOT, 'ProjectSettings', 'ProjectVersion.txt'),
      path.join(projectRoot, 'ProjectSettings', 'ProjectVersion.txt'));

    const dependencies = {
      'com.tutorstudy.editor': 'file:' + archivePath.replace(/\\/g, '/'),
      'com.unity.modules.physics': '1.0.0',
      'com.unity.modules.ai': '1.0.0',
      'com.unity.modules.screencapture': '1.0.0',
      'com.unity.modules.imageconversion': '1.0.0',
      'com.unity.modules.imgui': '1.0.0',
      'com.unity.modules.jsonserialize': '1.0.0',
      'com.unity.modules.uielements': '1.0.0'
    };
    const manifestFile = path.join(projectRoot, 'Packages', 'manifest.json');
    fs.writeFileSync(manifestFile, JSON.stringify({dependencies}, null, 2) + '\n');
    const beforeManifest = JSON.parse(fs.readFileSync(manifestFile, 'utf8'));
    const beforeManifestText = fs.readFileSync(manifestFile, 'utf8');
    evidence.fixture.manifestBefore = beforeManifest;
    evidence.fixture.manifestBeforeSha256 = crypto.createHash('sha256').update(beforeManifestText).digest('hex');
    evidence.fixture.canary.locations.forEach((relative) => {
      const file = path.join(projectRoot, relative);
      fs.mkdirSync(path.dirname(file), {recursive: true});
      const content = relative.endsWith('.json')
        ? JSON.stringify({synthetic: true, token: canaryToken}, null, 2) + '\n'
        : 'synthetic canary token ' + canaryToken + '\n';
      fs.writeFileSync(file, content);
    });

    const unityBase = ['-batchmode', '-nographics', '-projectPath', projectRoot];
    const runUnity = (stageName, method, extraArgs, timeoutMs) => {
      const logFile = path.join(stagesDir, stageName + '.log');
      const started = Date.now();
      const result = runProcess(unityExe,
        [...unityBase, '-executeMethod', method, ...extraArgs, '-logFile', logFile],
        {cwd: runRoot, timeoutMs});
      const meta = {
        type: 'unity',
        method,
        status: result.status,
        signal: result.signal,
        processError: result.error,
        seconds: Number(((Date.now() - started) / 1000).toFixed(3)),
        logFile
      };
      evidence.stages[stageName] = meta;
      if (result.status !== 0) meta.logTail = tailFile(logFile);
      return {...result, meta, logFile};
    };

    // Stage 1: fixture scene/prefab/reference setup.
    stage = 'setup';
    const setupResultPath = path.join(stagesDir, 'setup-result.json');
    const setupRun = runUnity('setup', 'IndependenceFixtureEditor.FixtureGateSetup.Run',
      ['-fixtureSetupResult', setupResultPath], 240000);
    ensure('stage.setup.exit', setupRun.status === 0,
      'exit=' + setupRun.status + (setupRun.error ? ' error=' + setupRun.error : ''));
    const setupReport = readJsonFile(setupResultPath);
    evidence.stages.setup.report = setupReport;
    const setupCheck = validateFixtureSetup(setupReport);
    ensure('stage.setup.result', setupCheck.ok, setupCheck.failures.join('; ') || 'ok');
    ensure('setup.unityVersion', setupReport.unityVersion === projectVersion,
      setupReport.unityVersion + ' vs ' + projectVersion);

    // Stage 2: exercise installed Tutor inspection/verification on the fixture.
    stage = 'tutor-probe';
    const probeResultPath = path.join(stagesDir, 'tutor-probe-result.json');
    const probeRun = runUnity('tutor-probe', 'IndependenceFixtureProbe.TutorGateProbe.Run',
      ['-fixtureProbeResult', probeResultPath], 240000);
    const probeReport = readJsonFile(probeResultPath);
    evidence.stages['tutor-probe'].report = probeReport;
    ensure('stage.tutorProbe.exit', probeRun.status === 0,
      'exit=' + probeRun.status + (probeRun.error ? ' error=' + probeRun.error : ''));
    const probeCheck = validateTutorProbe(probeReport, version);
    ensure('stage.tutorProbe.result', probeCheck.ok, probeCheck.failures.join('; ') || 'ok');
    ensure('tutorProbe.version', probeReport.tutorVersion === version,
      probeReport.tutorVersion + ' expected ' + version);
    ensure('tutorProbe.editorVersion', probeReport.unityVersion === projectVersion,
      probeReport.unityVersion + ' expected ' + projectVersion);
    evidence.summary = 'Installed Tutor inspection/verification passed on the disposable fixture.';

    // Stage 3: installed Windows player build.
    stage = 'build-installed';
    const installedExe = path.join(buildInstalledDir, 'IndependenceFixture.exe');
    const installedBuildReportPath = path.join(stagesDir, 'build-installed-report.json');
    const installedBuildRun = runUnity('build-installed',
      'IndependenceFixtureEditor.FixtureGateBuild.RunInstalled',
      ['-fixtureBuildOutput', installedExe, '-fixtureBuildReport', installedBuildReportPath], 480000);
    const installedBuildReport = readJsonFile(installedBuildReportPath);
    evidence.stages['build-installed'].report = installedBuildReport;
    if ((installedBuildReport && installedBuildReport.status === 'blocked') || installedBuildRun.status === 2) {
      const reason = installedBuildReport && installedBuildReport.error
        ? installedBuildReport.error : 'StandaloneWindows64 build support is unavailable.';
      evidence.blocker = reason;
      check('installed.buildSupport', false, reason);
      throw new BlockedError(reason);
    }
    ensure('stage.buildInstalled.exit', installedBuildRun.status === 0,
      'exit=' + installedBuildRun.status + (installedBuildReport ? ' status=' + installedBuildReport.status : ''));
    const installedBuildCheck = validateBuildReport(installedBuildReport, installedExe);
    ensure('stage.buildInstalled.result', installedBuildCheck.ok,
      installedBuildCheck.failures.join('; ') || 'succeeded');
    ensure('buildInstalled.executable', fs.existsSync(installedExe), installedExe);
    evidence.summary = 'Installed package fixture built as a real local Windows player.';

    // Stage 4: run installed player smoke.
    stage = 'player-installed';
    const runPlayer = (stageName, executable, smokePath) => {
      const logFile = path.join(stagesDir, stageName + '.log');
      const started = Date.now();
      const result = runProcess(executable,
        ['-batchmode', '-nographics', '-logFile', logFile, '-fixtureSmokeResult', smokePath],
        {cwd: path.dirname(executable), timeoutMs: 180000});
      const meta = {
        type: 'player',
        executable,
        status: result.status,
        signal: result.signal,
        processError: result.error,
        seconds: Number(((Date.now() - started) / 1000).toFixed(3)),
        logFile
      };
      evidence.stages[stageName] = meta;
      if (result.status !== 0) meta.logTail = tailFile(logFile);
      return {...result, meta, logFile};
    };
    const installedSmokePath = path.join(stagesDir, 'installed-smoke.json');
    const installedSmokeRun = runPlayer('player-installed', installedExe, installedSmokePath);
    const installedSmoke = readJsonFile(installedSmokePath);
    evidence.smoke.installed = installedSmoke;
    ensure('player.installed.exit', installedSmokeRun.status === 0,
      'exit=' + installedSmokeRun.status + (installedSmokeRun.error ? ' error=' + installedSmokeRun.error : ''));
    const installedSmokeCheck = validateSmokeResult(installedSmoke);
    ensure('player.installed.result', installedSmokeCheck.ok,
      installedSmokeCheck.failures.join('; ') || (installedSmoke ? installedSmoke.summary : 'missing'));

    // Stage 5: baseline game asset snapshot, manifest hash, installed build scan.
    stage = 'installed-baseline';
    const beforeAssets = snapshotGameAssets(projectRoot);
    evidence.assets.before = beforeAssets;
    const beforeAssetCheck = {ok: beforeAssets.totalFiles >= 10 && beforeAssets.missingDirs.length === 0};
    ensure('assets.before', beforeAssetCheck.ok,
      beforeAssets.totalFiles + ' files; missingDirs=' + beforeAssets.missingDirs.join(','));
    const beforeAssetMap = new Map(beforeAssets.files.map(f => [f.file, f]));
    evidence.assets.beforeSummary = {
      totalFiles: beforeAssets.totalFiles,
      missingDirs: beforeAssets.missingDirs,
      files: beforeAssets.files.map(f => ({file: f.file, bytes: f.bytes, sha256: f.sha256}))
    };
    const installedScanRaw = scanBuildOutputs(buildInstalledDir, {canaries: [canaryToken]});
    evidence.builds.installed = {
      filesScanned: installedScanRaw.filesScanned,
      bytesScanned: installedScanRaw.bytesScanned,
      findings: installedScanRaw.findings,
      managedAssemblies: installedScanRaw.managedAssemblies
    };
    ensure('build.installed.scan', installedScanRaw.ok,
      installedScanRaw.findings.map(f => f.file + ' ' + f.detail).join('; ') || 'clean');
    ensure('build.installed.files', installedScanRaw.filesScanned > 0,
      String(installedScanRaw.filesScanned));
    ensure('build.installed.gameAssembly',
      installedScanRaw.managedAssemblies.some(a => path.basename(a.file).toLowerCase() === 'assembly-csharp.dll'),
      installedScanRaw.managedAssemblies.map(a => path.basename(a.file)).join(','));

    // Stage 6: approved safe uninstall of the disposable project only.
    stage = 'uninstall';
    const maintenanceBase = ['uninstall', '--project', projectRoot, '--config-root', configRoot,
      '--backup-root', backupRoot, '--json'];
    const manifestHashBeforeUninstall = sha256File(manifestFile);
    const dryRun = runMaintenance(maintenanceBase);
    const dryResult = dryRun.result || null;
    const dryRunEvidence = {
      exitCode: dryRun.exitCode,
      schema: dryResult ? dryResult.schema : '',
      operation: dryResult ? dryResult.operation : '',
      ok: dryResult ? dryResult.ok : false,
      dryRun: dryResult ? dryResult.dryRun : null,
      applied: dryResult ? dryResult.applied : null,
      requiresApproval: dryResult ? dryResult.requiresApproval : null,
      plannedChangeCount: dryResult ? (dryResult.plannedChangeCount ?? null) : null,
      blockers: dryResult ? dryResult.blockers : null,
      warnings: dryResult ? dryResult.warnings : null,
      actions: dryResult ? dryResult.actions : null,
      followUps: dryResult ? dryResult.followUps : null
    };
    ensure('uninstall.dryRun.exit', dryRun.exitCode === 0 && dryResult && dryResult.ok === true,
      'exit=' + dryRun.exitCode + ' text=' + String(dryRun.text || '').slice(0, 500));
    ensure('uninstall.dryRun.plan',
      dryResult.operation === 'uninstall' && dryResult.dryRun === true && dryResult.applied === false &&
      Array.isArray(dryResult.blockers) && dryResult.blockers.length === 0 &&
      dryResult.requiresApproval === true &&
      ((dryResult.plannedChangeCount || (dryResult.actions || []).length) > 0) &&
      (dryResult.actions || []).some(a => a && a.scope === 'project' && a.path === 'Packages/manifest.json'),
      stableStringify({dryRun: dryResult.dryRun, applied: dryResult.applied, blockers: dryResult.blockers,
        requiresApproval: dryResult.requiresApproval, plannedChangeCount: dryResult.plannedChangeCount,
        actions: dryResult.actions}));
    ensure('uninstall.dryRun.manifestUnchanged', sha256File(manifestFile) === manifestHashBeforeUninstall,
      'manifest changed during dry run');
    const approved = runMaintenance([...maintenanceBase, '--approved']);
    const approvedResult = approved.result || null;
    const approvedEvidence = {
      exitCode: approved.exitCode,
      schema: approvedResult ? approvedResult.schema : '',
      operation: approvedResult ? approvedResult.operation : '',
      ok: approvedResult ? approvedResult.ok : false,
      dryRun: approvedResult ? approvedResult.dryRun : null,
      applied: approvedResult ? approvedResult.applied : null,
      changedCount: approvedResult ? (approvedResult.changedCount ?? null) : null,
      blockers: approvedResult ? approvedResult.blockers : null,
      warnings: approvedResult ? approvedResult.warnings : null,
      actions: approvedResult ? approvedResult.actions : null,
      followUps: approvedResult ? approvedResult.followUps : null,
      journalId: approvedResult ? (approvedResult.journalId ?? null) : null
    };
    evidence.uninstall = {dryRun: dryRunEvidence, approved: approvedEvidence};
    ensure('uninstall.approved.exit', approved.exitCode === 0 && approvedResult && approvedResult.ok === true,
      'exit=' + approved.exitCode + ' text=' + String(approved.text || '').slice(0, 600));
    ensure('uninstall.approved.applied',
      approvedResult.operation === 'uninstall' && approvedResult.dryRun === false && approvedResult.applied === true &&
      Array.isArray(approvedResult.blockers) && approvedResult.blockers.length === 0 &&
      (approvedResult.changedCount || 0) > 0 &&
      (approvedResult.actions || []).some(a => a && a.scope === 'project' && a.path === 'Packages/manifest.json'),
      stableStringify({dryRun: approvedResult.dryRun, applied: approvedResult.applied,
        blockers: approvedResult.blockers, changedCount: approvedResult.changedCount}));
    const afterUninstallManifest = readJsonFile(manifestFile);
    evidence.fixture.manifestAfterUninstall = afterUninstallManifest;
    const manifestCheck = compareManifestAfterUninstall(beforeManifest, afterUninstallManifest);
    ensure('uninstall.manifest', manifestCheck.ok, manifestCheck.failures.join('; ') || 'Tutor dependency removed only');
    evidence.summary = 'Safe uninstall removed only the Tutor package dependency from the disposable project.';

    // Stage 7: fixture-owned transient Tutor/package/compile cache cleanup.
    stage = 'fixture-cleanup';
    const canaryFiles = canaryLocations.map(relative => path.join(projectRoot, relative));
    ensure('canary.presentBeforeCleanup', canaryFiles.every(file => fs.existsSync(file)),
      canaryFiles.map(file => path.basename(file) + '=' + fs.existsSync(file)).join(','));
    const cleanup = cleanupFixtureTutorData(projectRoot, runRoot);
    evidence.cleanup.removed = cleanup.removed;
    evidence.cleanup.skipped = cleanup.skipped;
    evidence.cleanup.notes = cleanup.notes;
    for (const expected of ['Assets/TutorGateProbe', 'Library/PackageCache', 'Library/PackageManager',
      'Library/ScriptAssemblies', 'Library/TutorStudy', 'UserSettings/TutorStudy',
      'Packages/packages-lock.json']) {
      ensure('cleanup.removed.' + expected, cleanup.removed.includes(expected),
        'removed=' + cleanup.removed.join(','));
    }
    ensure('canary.removedFromProject', canaryFiles.every(file => !fs.existsSync(file)),
      'canary files remain in project');

    // Stage 8: clean reimport/recompile, post-uninstall reference verification, and rebuild.
    stage = 'verify-build-removed';
    const removedReferencePath = path.join(stagesDir, 'removed-reference.json');
    const removedBuildReportPath = path.join(stagesDir, 'removed-build-report.json');
    const removedExe = path.join(buildRemovedDir, 'IndependenceFixture.exe');
    const removedBuildRun = runUnity('verify-build-removed',
      'IndependenceFixtureEditor.FixtureGateBuild.RunRemovedVerifyAndBuild',
      ['-fixtureReferenceResult', removedReferencePath,
        '-fixtureBuildOutput', removedExe,
        '-fixtureBuildReport', removedBuildReportPath], 480000);
    const removedReference = readJsonFile(removedReferencePath);
    const removedBuildReport = readJsonFile(removedBuildReportPath);
    evidence.reference = removedReference;
    evidence.stages['verify-build-removed'].report = removedBuildReport;
    if ((removedBuildReport && removedBuildReport.status === 'blocked') || removedBuildRun.status === 2) {
      const reason = removedBuildReport && removedBuildReport.error
        ? removedBuildReport.error : 'StandaloneWindows64 build support is unavailable.';
      evidence.blocker = reason;
      check('removed.buildSupport', false, reason);
      throw new BlockedError(reason);
    }
    ensure('reference.write', Boolean(removedReference), 'removed reference report missing');
    const referenceCheck = validateReferenceReport(removedReference);
    ensure('stage.removedReference.result', referenceCheck.ok,
      referenceCheck.failures.join('; ') || 'zero missing scripts/broken references');
    ensure('stage.verifyBuildRemoved.exit', removedBuildRun.status === 0,
      'exit=' + removedBuildRun.status + (removedBuildReport ? ' status=' + removedBuildReport.status : ''));
    const removedBuildCheck = validateBuildReport(removedBuildReport, removedExe);
    ensure('stage.removedBuild.result', removedBuildCheck.ok,
      removedBuildCheck.failures.join('; ') || 'succeeded');
    ensure('removedBuild.executable', fs.existsSync(removedExe), removedExe);
    evidence.summary = 'Clean reimport/recompile verified zero missing scripts/broken references and rebuilt the player.';

    // Stage 9: run identical player smoke on the removed-package build and compare.
    stage = 'player-removed';
    const removedSmokePath = path.join(stagesDir, 'removed-smoke.json');
    const removedSmokeRun = runPlayer('player-removed', removedExe, removedSmokePath);
    const removedSmoke = readJsonFile(removedSmokePath);
    evidence.smoke.removed = removedSmoke;
    ensure('player.removed.exit', removedSmokeRun.status === 0,
      'exit=' + removedSmokeRun.status + (removedSmokeRun.error ? ' error=' + removedSmokeRun.error : ''));
    const removedSmokeCheck = validateSmokeResult(removedSmoke);
    ensure('player.removed.result', removedSmokeCheck.ok,
      removedSmokeCheck.failures.join('; ') || (removedSmoke ? removedSmoke.summary : 'missing'));
    const smokeComparison = compareSmokeResults(installedSmoke, removedSmoke);
    evidence.smoke.comparison = smokeComparison;
    ensure('smoke.equivalence', smokeComparison.ok,
      smokeComparison.failures.join('; ') ||
      (smokeComparison.beforeSummary + ' == ' + smokeComparison.afterSummary));

    // Stage 10: post-uninstall asset hashes, manifest, residue, build scans, dependencies.
    stage = 'post-checks';
    const afterAssets = snapshotGameAssets(projectRoot);
    evidence.assets.after = afterAssets;
    const assetComparison = compareAssetSnapshots(beforeAssets, afterAssets);
    evidence.assets.comparison = assetComparison;
    ensure('assets.unchanged', assetComparison.ok,
      assetComparison.failures.join('; ') || (assetComparison.beforeFiles + ' files identical'));
    const afterManifest = readJsonFile(manifestFile);
    const finalManifestCheck = compareManifestAfterUninstall(beforeManifest, afterManifest);
    ensure('manifest.final', finalManifestCheck.ok, finalManifestCheck.failures.join('; ') || 'Tutor removed only');
    const lockFile = path.join(projectRoot, 'Packages', 'packages-lock.json');
    evidence.fixture.lockAfterReimport = {
      exists: fs.existsSync(lockFile),
      containsTutor: fs.existsSync(lockFile) && /tutorstudy/i.test(fs.readFileSync(lockFile, 'utf8'))
    };
    ensure('lockfile.noTutorResidue', !evidence.fixture.lockAfterReimport.containsTutor,
      'Tutor marker in reimported packages-lock.json');
    const residue = findProjectTutorResidue(projectRoot);
    evidence.residue = residue;
    ensure('project.noTutorResidue', residue.ok,
      residue.findings.map(f => f.type + '=' + f.detail).join('; ') || 'clean');

    const removedScanRaw = scanBuildOutputs(buildRemovedDir, {canaries: [canaryToken]});
    evidence.builds.removed = {
      filesScanned: removedScanRaw.filesScanned,
      bytesScanned: removedScanRaw.bytesScanned,
      findings: removedScanRaw.findings,
      managedAssemblies: removedScanRaw.managedAssemblies
    };
    ensure('build.removed.scan', removedScanRaw.ok,
      removedScanRaw.findings.map(f => f.file + ' ' + f.detail).join('; ') || 'clean');
    ensure('build.removed.files', removedScanRaw.filesScanned > 0, String(removedScanRaw.filesScanned));
    ensure('build.removed.gameAssembly',
      removedScanRaw.managedAssemblies.some(a => path.basename(a.file).toLowerCase() === 'assembly-csharp.dll'),
      removedScanRaw.managedAssemblies.map(a => path.basename(a.file)).join(','));
    const managedComparison = compareManagedAssemblies(
      installedScanRaw.managedAssemblies, removedScanRaw.managedAssemblies);
    evidence.builds.managedComparison = managedComparison;
    ensure('build.managedAssemblies', managedComparison.ok,
      managedComparison.failures.join('; ') || (managedComparison.beforeCount + ' sets equal'));
    const canaryInBuilds = [...installedScanRaw.findings, ...removedScanRaw.findings]
      .some(f => String(f.detail || '').includes(canaryToken) || String(f.file || '').includes(canaryToken));
    evidence.fixture.canary.inBuilds = canaryInBuilds;
    ensure('canary.absentFromBuilds', !canaryInBuilds, 'synthetic canary found in player build');
    ensure('canary.absentFromProject', canaryFiles.every(file => !fs.existsSync(file)),
      'synthetic canary files remain in project');

    evidence.summary = 'Uninstall independence verified: behavior equivalent, assets unchanged, no missing scripts/broken references, no Tutor build residue or canary leak.';
    status = 'passed';
  } catch (error) {
    if (error instanceof BlockedError) {
      status = 'blocked';
      evidence.blocker = error.message;
      if (!evidence.summary.startsWith('BLOCKED')) evidence.summary = 'BLOCKED: ' + error.message;
    } else {
      status = 'failed';
      evidence.error = error && error.message ? error.message : String(error);
      evidence.summary = 'FAILED at stage ' + stage + ': ' + evidence.error;
      failures.push('stage ' + stage + ': ' + evidence.error);
    }
  }

  if (status === 'passed' && !opts.keep) {
    if (!isSafeRemovalTarget(runRoot, {allowedParent: baseWork, repoRoot: REPO_ROOT})) {
      failures.push('cleanup: refused unsafe disposable run deletion');
      status = 'failed';
    } else {
      try {
        fs.rmSync(runRoot, {recursive: true, force: true});
        evidence.cleanup.runRootRemoved = !fs.existsSync(runRoot);
        evidence.cleanup.retained = fs.existsSync(runRoot);
        if (!evidence.cleanup.runRootRemoved) {
          failures.push('cleanup: disposable run directory still exists');
          status = 'failed';
        }
      } catch (error) {
        failures.push('cleanup: ' + error.message);
        status = 'failed';
        evidence.cleanup.retained = fs.existsSync(runRoot);
      }
    }
  } else {
    evidence.cleanup.retained = fs.existsSync(runRoot);
    if (status === 'passed' && opts.keep) evidence.cleanup.notes.push('Disposable run retained because --keep was supplied.');
    if (status !== 'passed') evidence.cleanup.notes.push('Disposable run retained for diagnosis because the gate did not pass.');
  }

  if (status === 'passed' && failures.length > 0) status = 'failed';
  writeEvidence(status);
  console.log(renderSummary(evidence).trimEnd());
  console.log('Evidence: ' + evidencePath);
  return status === 'passed' ? 0 : status === 'blocked' ? 2 : 1;
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(MODULE_FILE)) {
  process.exitCode = main();
}
