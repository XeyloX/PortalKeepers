#!/usr/bin/env node
// Portable compatibility helpers shared by the offline tests and standalone verifier.
// This file never launches Unity, installs software or changes editor/project settings.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';
import crypto from 'node:crypto';
import {spawnSync} from 'node:child_process';

export const MINIMUM_NODE_MAJOR = 18;
export const MATRIX_SCHEMA = 'tutor-compatibility-capability-matrix-1';

export function sha256File(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

export function parseProjectVersionText(text) {
  const version = String(text || '').match(/^m_EditorVersion:\s*(\S+)\s*$/m);
  const revision = String(text || '').match(/^m_EditorRevision:\s*(\S+)\s*$/m);
  return {editorVersion: version ? version[1] : '', editorRevision: revision ? revision[1] : ''};
}

export function projectVersionText(version, revision = '') {
  if (!/^\d+\.\d+\.\d+(?:[abfp]\d+)?$/.test(String(version || ''))) {
    throw new Error('Invalid Unity Editor version: ' + version);
  }
  return 'm_EditorVersion: ' + version + '\n' +
    (revision ? 'm_EditorRevision: ' + revision + '\n' : '');
}

export function nodeMajor(version) {
  const match = String(version || '').trim().match(/^v?(\d+)\./);
  return match ? Number(match[1]) : -1;
}

export function nodeVersionSupported(version) {
  return nodeMajor(version) >= MINIMUM_NODE_MAJOR;
}

function unityExecutableName(platform) {
  if (platform === 'win32') return 'Unity.exe';
  if (platform === 'darwin') return 'Unity.app/Contents/MacOS/Unity';
  return 'Unity';
}

export function unityExecutableRelative(version, platform = process.platform) {
  if (platform === 'darwin') return path.join(version, 'Unity.app', 'Contents', 'MacOS', 'Unity');
  if (platform === 'win32') return path.join(version, 'Editor', 'Unity.exe');
  return path.join(version, 'Editor', 'Unity');
}

export function hubRoots({platform = process.platform, env = process.env, home = os.homedir()} = {}) {
  const roots = [];
  if (platform === 'win32') {
    if (env.ProgramFiles) roots.push(path.join(env.ProgramFiles, 'Unity', 'Hub', 'Editor'));
    if (env['ProgramFiles(x86)']) roots.push(path.join(env['ProgramFiles(x86)'], 'Unity', 'Hub', 'Editor'));
    if (env.LOCALAPPDATA) roots.push(path.join(env.LOCALAPPDATA, 'Programs', 'Unity', 'Hub', 'Editor'));
    if (env.UNITY_HUB_EDITOR_PATH) roots.push(env.UNITY_HUB_EDITOR_PATH);
  } else if (platform === 'darwin') {
    roots.push('/Applications/Unity/Hub/Editor', path.join(home, 'Applications', 'Unity', 'Hub', 'Editor'));
  } else {
    roots.push(path.join(home, 'Unity', 'Hub', 'Editor'), '/opt/unity/editors', '/opt/Unity/Hub/Editor');
  }
  return [...new Set(roots.map(value => path.normalize(value)))];
}

export function unityCandidates(version, options = {}) {
  if (!version) return [];
  return hubRoots(options).map(root => path.join(root, unityExecutableRelative(version, options.platform)));
}

export function inferUnityVersionFromPath(executable) {
  const parts = String(executable || '').split(/[\\/]+/).filter(Boolean);
  for (let i = parts.length - 1; i >= 0; i--) {
    if (/^\d+\.\d+\.\d+(?:[abfp]\d+)?$/.test(parts[i])) return parts[i];
  }
  return '';
}

export function inspectInstalledEditors(options = {}) {
  const platform = options.platform || process.platform;
  const found = [];
  for (const root of hubRoots(options)) {
    let names = [];
    try { names = fs.readdirSync(root, {withFileTypes: true}).filter(e => e.isDirectory()).map(e => e.name); }
    catch { continue; }
    for (const version of names.filter(name => /^\d+\.\d+\.\d+(?:[abfp]\d+)?$/.test(name)).sort()) {
      const executable = path.join(root, unityExecutableRelative(version, platform));
      let isFile = false;
      try { isFile = fs.statSync(executable).isFile(); } catch { }
      if (isFile) found.push({version, path: executable, hubRoot: root, installed: true});
    }
  }
  const byPath = new Map();
  for (const item of found) {
    const key = path.resolve(item.path);
    if (!byPath.has(key)) byPath.set(key, item);
  }
  return [...byPath.values()];
}

function isExecutableFile(file, platform) {
  try {
    if (!fs.statSync(file).isFile()) return false;
    if (platform !== 'win32') fs.accessSync(file, fs.constants.X_OK);
    return true;
  } catch { return false; }
}

export function resolveUnityTarget({version = '', unityPath = '', env = process.env, platform = process.platform, home = os.homedir()} = {}) {
  const requested = String(version || '').trim();
  if (requested && !/^\d+\.\d+\.\d+(?:[abfp]\d+)?$/.test(requested)) {
    throw new Error('Invalid --editor-version: ' + requested);
  }
  const explicit = String(unityPath || '').trim();
  if (explicit) {
    const resolved = path.resolve(explicit);
    if (!isExecutableFile(resolved, platform)) throw new Error('Unity Editor executable not found or not executable: ' + resolved);
    const inferred = inferUnityVersionFromPath(resolved);
    if (requested && inferred && inferred !== requested) {
      throw new Error('Requested Unity ' + requested + ' but executable path identifies ' + inferred + ': ' + resolved);
    }
    return {path: resolved, version: requested || inferred || 'explicit-unidentified', requestedVersion: requested,
      source: 'explicit', inferredVersion: inferred, checked: [resolved]};
  }
  const fromEnv = String(env.UNITY_PATH || '').trim();
  if (fromEnv) {
    return resolveUnityTarget({version: requested, unityPath: fromEnv, env, platform, home});
  }
  if (!requested) throw new Error('Pass --unity <path>, --editor-version <version> or set UNITY_PATH.');
  const checked = unityCandidates(requested, {env, platform, home});
  const found = checked.find(candidate => isExecutableFile(candidate, platform));
  if (!found) {
    throw new Error('No installed Unity ' + requested + ' executable found for this platform. Checked: ' + checked.join('; ') +
      '. Pass --unity <path> for an existing installation; this harness never installs editors.');
  }
  return {path: path.resolve(found), version: requested, requestedVersion: requested, source: 'installed-hub',
    inferredVersion: requested, checked};
}

export function nodeExecutableName(platform = process.platform) {
  return platform === 'win32' ? 'node.exe' : 'node';
}

export function nodeCandidates({env = process.env, platform = process.platform, home = os.homedir(), includeCurrent = true} = {}) {
  const candidates = [];
  if (includeCurrent) candidates.push(process.execPath);
  if (env.TUTOR_NODE_PATH) candidates.push(String(env.TUTOR_NODE_PATH).trim().replace(/^"|"$/g, ''));
  for (const part of String(env.PATH || env.Path || '').split(path.delimiter)) {
    if (part.trim()) candidates.push(path.join(part.trim().replace(/^"|"$/g, ''), nodeExecutableName(platform)));
  }
  if (platform === 'win32') {
    if (env.ProgramFiles) candidates.push(path.join(env.ProgramFiles, 'nodejs', 'node.exe'));
    if (env.LOCALAPPDATA) candidates.push(path.join(env.LOCALAPPDATA, 'Programs', 'nodejs', 'node.exe'));
  } else if (platform === 'darwin') {
    candidates.push('/opt/homebrew/bin/node', '/usr/local/bin/node', path.join(home, '.volta', 'bin', 'node'));
  } else {
    candidates.push('/usr/local/bin/node', '/usr/bin/node', '/snap/bin/node', path.join(home, '.volta', 'bin', 'node'));
  }
  const seen = new Set();
  return candidates.filter(candidate => {
    if (!candidate || !path.isAbsolute(candidate)) return false;
    const key = path.resolve(candidate);
    if (seen.has(key)) return false;
    seen.add(key);
    return true;
  }).slice(0, 24);
}

export function probeNode({candidates = nodeCandidates()} = {}) {
  for (const candidate of candidates) {
    if (!isExecutableFile(candidate, process.platform)) continue;
    const result = spawnSync(candidate, ['--version'], {encoding: 'utf8', timeout: 3000, windowsHide: true});
    if (result.error || result.status !== 0) continue;
    const version = String(result.stdout || '').trim().split(/\r?\n/)[0].slice(0, 40);
    if (!/^v?\d+\.\d+/.test(version)) continue;
    return {found: true, path: path.resolve(candidate), version, supported: nodeVersionSupported(version),
      status: nodeVersionSupported(version) ? 'available' : 'unsupported'};
  }
  return {found: false, path: '', version: '', supported: false, status: 'missing'};
}

export function parseTarEntries(tar) {
  const entries = [];
  let offset = 0;
  while (offset + 512 <= tar.length) {
    const header = tar.subarray(offset, offset + 512);
    if (header.every(byte => byte === 0)) break;
    const field = (start, end) => header.toString('utf8', start, end).replace(/\0.*$/s, '').trim();
    const name = field(0, 100);
    const prefix = field(345, 500);
    const sizeText = field(124, 136);
    const type = field(156, 157) || '0';
    if (!/^[0-7]+$/.test(sizeText)) throw new Error('Invalid tar size at offset ' + offset);
    const size = parseInt(sizeText, 8);
    const dataStart = offset + 512;
    const dataEnd = dataStart + size;
    if (!Number.isFinite(size) || dataEnd > tar.length) throw new Error('Truncated tar entry ' + name);
    const fullName = prefix ? prefix + '/' + name : name;
    if (!/^(?:[A-Za-z0-9._-]+\/)*[A-Za-z0-9._-]+$/.test(fullName) || /(^|\/)\.\.?(\/|$)/.test(fullName)) {
      throw new Error('Unsafe tar entry name: ' + fullName);
    }
    entries.push({name: fullName, size, type, data: tar.subarray(dataStart, dataEnd)});
    offset = dataStart + Math.ceil(size / 512) * 512;
  }
  return entries;
}

export function inspectPackageArchive(archive, {expectedName = 'com.tutorstudy.editor'} = {}) {
  const bytes = fs.readFileSync(archive);
  const tar = zlib.gunzipSync(bytes);
  const entries = parseTarEntries(tar);
  const pkgEntry = entries.find(entry => entry.name === 'package/package.json' || entry.name === 'package.json');
  if (!pkgEntry) throw new Error('Archive has no package.json at the package root: ' + archive);
  let pkg;
  try { pkg = JSON.parse(pkgEntry.data.toString('utf8')); }
  catch (error) { throw new Error('Archive package.json is unreadable: ' + error.message); }
  if (!pkg || pkg.name !== expectedName) throw new Error('Unexpected package name in archive: ' + (pkg && pkg.name));
  if (!/^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/.test(String(pkg.version || ''))) {
    throw new Error('Invalid package version in archive: ' + pkg.version);
  }
  return {schema: 'tutor-archive-inspection-1', archive: path.resolve(archive), packageName: pkg.name,
    packageVersion: pkg.version, unity: pkg.unity || '', sha256: crypto.createHash('sha256').update(bytes).digest('hex'),
    bytes: bytes.length, entries: entries.length};
}

export function extractCompilationErrors(logText, {limit = 200} = {}) {
  const lines = String(logText || '').split(/\r?\n/);
  const found = [];
  const seen = new Set();
  for (const raw of lines) {
    if (!/\berror\s+CS\d{3,5}\b/.test(raw) && !/Scripts have compiler errors/i.test(raw) &&
        !/Compilation failed/i.test(raw)) continue;
    const trimmed = raw.replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F]/g, '').trim();
    const clean = trimmed.length > 320 ? trimmed.slice(0, 160) + ' ... ' + trimmed.slice(-155) : trimmed;
    if (!clean || seen.has(clean)) continue;
    seen.add(clean);
    found.push(clean);
    if (found.length >= limit) break;
  }
  return found;
}

export function readCompatibilityMatrix(root) {
  const file = path.join(root, 'TutorTools', 'compatibility-matrix.json');
  return {file, matrix: JSON.parse(fs.readFileSync(file, 'utf8'))};
}

export function verifyCompatibilityMatrix(root) {
  const {matrix} = readCompatibilityMatrix(root);
  if (matrix.schema !== MATRIX_SCHEMA) throw new Error('Unexpected compatibility matrix schema: ' + matrix.schema);
  const statuses = new Set(['verified-local', 'compatible-unverified', 'outside-declared-range', 'unverified',
    'supported-built-in', 'supported-urp-observed', 'supported-hdrp-unverified', 'custom-pipeline-unverified',
    'optional-verified-in-fixtures', 'optional-reflection-only', 'optional-inventory-only', 'portable-checked-offline',
    'supported-unverified-other-versions']);
  if (!Array.isArray(matrix.rows) || matrix.rows.length < 10) throw new Error('Compatibility matrix rows missing');
  const ids = new Set();
  for (const row of matrix.rows) {
    if (!row.id || ids.has(row.id)) throw new Error('Duplicate/missing matrix row id: ' + row.id);
    ids.add(row.id);
    if (!statuses.has(row.status)) throw new Error('Unknown matrix status for ' + row.id + ': ' + row.status);
    if (!row.area || !row.detail || !row.limitation) throw new Error('Matrix row incomplete: ' + row.id);
    if (row.status === 'verified-local' && !row.evidence) throw new Error('Verified-local row lacks evidence: ' + row.id);
  }
  const pkgSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
  const declaredUnity = (pkgSource.match(/unity:\s*'([^']+)'/) || [])[1];
  if (!declaredUnity || declaredUnity !== matrix.declaredUnity) throw new Error('Matrix declaredUnity differs from package.mjs');
  const compatSource = fs.readFileSync(path.join(root, 'Assets', 'Editor', 'TutorStudy', 'TutorCompatibility.cs'), 'utf8');
  const verifiedUnity = (compatSource.match(/VerifiedUnity\s*=\s*"([^"]+)"/) || [])[1];
  if (!verifiedUnity || verifiedUnity !== matrix.verified.editor) throw new Error('Matrix verified editor differs from TutorCompatibility');
  const project = parseProjectVersionText(fs.readFileSync(path.join(root, 'ProjectSettings', 'ProjectVersion.txt'), 'utf8'));
  if (!project.editorVersion) throw new Error('ProjectVersion.txt editor version missing');
  const manifest = JSON.parse(fs.readFileSync(path.join(root, 'Packages', 'manifest.json'), 'utf8'));
  const deps = manifest.dependencies || {};
  for (const dependency of matrix.optionalDependencies) {
    if (!dependency.name || !dependency.role || !dependency.status) throw new Error('Optional dependency row incomplete');
    if (dependency.projectManifestVersion && deps[dependency.name] !== dependency.projectManifestVersion) {
      throw new Error('Optional dependency version drifted for ' + dependency.name + ': ' +
        deps[dependency.name] + ' != ' + dependency.projectManifestVersion);
    }
  }
  const dependencyBlock = (pkgSource.match(/dependencies:\{([\s\S]*?)\}/) || [])[1] || '';
  const packageDependencies = [...dependencyBlock.matchAll(/'([^']+)'\s*:/g)].map(m => m[1]);
  for (const requiredModule of ['com.unity.modules.physics', 'com.unity.modules.ai', 'com.unity.modules.screencapture', 'com.unity.modules.imageconversion']) {
    if (!packageDependencies.includes(requiredModule)) throw new Error('Package dependency inventory changed: ' + requiredModule);
  }
  if (matrix.packageDependencies.length !== packageDependencies.length) throw new Error('Matrix package dependency count differs from package.mjs');
  return {schema: MATRIX_SCHEMA, declaredUnity, verifiedEditor: verifiedUnity, projectEditor: project.editorVersion,
    rows: matrix.rows.length, optionalDependencies: matrix.optionalDependencies.length,
    packageDependencies: packageDependencies.length, targetMatrix: matrix.targets.map(target => ({version: target.version, status: target.status}))};
}
