#!/usr/bin/env node
// Dedicated local installation maintenance for Tutor Study (M03):
// read-only inspection, repair of interrupted setup, archive/reference migration,
// safe uninstall and journaled rollback. Local filesystem only; no network.
//
// Safety model:
// - Explicit --project/--config-root only; never guesses the user's home directory.
// - Every mutating operation is a dry-run unless --approved is supplied.
// - Any changed/created/deleted file is copied into a backup journal first and
//   restored only when current content still matches the recorded after hash.
// - Existing client rollback markers/backups remain compatible; locally modified
//   configs are never overwritten automatically.
// - UserSettings/trust content is inventoried by metadata only and never read,
//   printed, hashed or deleted. Release archives are never deleted.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {gunzipSync} from 'node:zlib';
import {fileURLToPath} from 'node:url';

const SCHEMA = 'tutor-install-maintenance-1';
const JOURNAL_SCHEMA = 'tutor-install-journal-1';
const PACKAGE_NAME = 'com.tutorstudy.editor';
const LEGACY_PACKAGES = ['com.xeylox.tutor-study'];
const MAX_CONFIG_BYTES = 131072;
const MAX_TEMP_BYTES = 2 * 1024 * 1024;
const MAX_MANIFEST_BYTES = 1048576;
const MAX_LOCK_BYTES = 4 * 1048576;
const MAX_ARCHIVE_BYTES = 32 * 1024 * 1024;
const TOML_START = '# >>> tutor-study managed MCP >>>';
const TOML_END = '# <<< tutor-study managed MCP <<<';
const LOCKFILE_FOLLOWUP = 'Packages/packages-lock.json and Library/PackageCache were not edited; reopen Unity or let Package Manager resolve to refresh them.';

const CLIENT_META = {
  'claude-desktop': {format: 'json', mapKey: 'mcpServers', target: process.platform === 'win32' ? 'AppData/Roaming/Claude/claude_desktop_config.json' : process.platform === 'darwin' ? 'Library/Application Support/Claude/claude_desktop_config.json' : '.config/Claude/claude_desktop_config.json'},
  'claude-code': {format: 'command', target: null},
  'cursor': {format: 'json', mapKey: 'mcpServers', target: '.cursor/mcp.json'},
  'vscode': {format: 'json', mapKey: 'servers', target: process.platform === 'win32' ? 'AppData/Roaming/Code/User/mcp.json' : process.platform === 'darwin' ? 'Library/Application Support/Code/User/mcp.json' : '.config/Code/User/mcp.json'},
  'windsurf': {format: 'json', mapKey: 'mcpServers', target: '.codeium/windsurf/mcp_config.json'},
  'opencode': {format: 'json', mapKey: 'mcp', target: '.config/opencode/opencode.json'},
  'codex': {format: 'toml', mapKey: null, target: '.codex/config.toml'},
  'gemini-cli': {format: 'json', mapKey: 'mcpServers', target: '.gemini/settings.json'},
  'generic-stdio': {format: 'json', mapKey: 'mcpServers', target: '.tutor-study-mcp.json'}
};
const FILE_CLIENTS = Object.keys(CLIENT_META).filter(c => CLIENT_META[c].format !== 'command');
const USAGE = [
  'Tutor Study installation maintenance',
  'Usage: node TutorTools/install-maintenance.mjs <operation> [options]',
  '',
  'Operations:',
  '  inspect     Read-only project/client diagnostics (no writes)',
  '  repair      Dry-run repair plan; add --approved to apply',
  '  migrate     Dry-run package reference/client launch migration; add --approved to apply',
  '  uninstall   Dry-run safe uninstall; add --approved to apply',
  '  rollback    Roll back one journal (dry-run unless --approved)',
  '  history     List maintenance journals (read-only)',
  '',
  'Options:',
  '  --project <dir>       Explicit Unity project root (never guessed)',
  '  --config-root <dir>   Explicit AI client config root (never guessed)',
  '  --backup-root <dir>   Journal/backup root (default under project Library or config root)',
  '  --archive <file.tgz>  Verified package archive for migrate/repair',
  '  --mcp-script <file>   Existing tutor-mcp.mjs path for client launch migration',
  '  --client <id>         Restrict to one client: ' + Object.keys(CLIENT_META).join(', '),
  '  --journal <id>        Journal id for rollback',
  '  --keep-package        Uninstall: leave Packages/manifest.json untouched',
  '  --approved            Apply the reviewed plan (otherwise dry-run only)',
  '  --json                Print machine-readable JSON',
  '  --help                Show this help'
].join('\n');

class MaintenanceError extends Error {
  constructor(code, message) {
    super(message);
    this.name = 'MaintenanceError';
    this.code = code;
  }
}

function safeLstat(file) {
  try { return fs.lstatSync(file); } catch { return null; }
}
function isPlainObject(value) {
  return Boolean(value) && typeof value === 'object' && !Array.isArray(value);
}
function sha256(buf) {
  return crypto.createHash('sha256').update(buf).digest('hex');
}
function sha256Text(text) {
  return sha256(Buffer.from(String(text), 'utf8'));
}
function posixRel(root, abs) {
  const rel = path.relative(root, abs);
  if (!rel || rel === '.' || rel.startsWith('..') || path.isAbsolute(rel)) {
    throw new MaintenanceError('PATH_OUTSIDE_ROOT', 'Path must remain inside the configured root.');
  }
  return rel.split(path.sep).join('/');
}
function fromPosixRel(root, rel) {
  if (!rel || typeof rel !== 'string' || rel.startsWith('/') || rel.includes('\\') || rel.split('/').includes('..')) {
    throw new MaintenanceError('INVALID_RELATIVE_PATH', 'Journal path is invalid.');
  }
  return path.join(root, ...rel.split('/'));
}
function isInside(parent, child) {
  const rel = path.relative(parent, child);
  return rel === '' || (!rel.startsWith('..') && !path.isAbsolute(rel));
}
function readBoundedBuffer(file, max, label) {
  const st = fs.lstatSync(file);
  if (st.isSymbolicLink()) throw new MaintenanceError('UNSAFE_PATH', label + ' is a symbolic link.');
  if (!st.isFile()) throw new MaintenanceError('NOT_A_FILE', label + ' is not a regular file.');
  if (st.size > max) throw new MaintenanceError('FILE_TOO_LARGE', label + ' exceeds the safe size limit.');
  return fs.readFileSync(file);
}

// ---- argument parsing and root validation ----
function parseCli(argv) {
  const opts = {approved: false, json: false, keepPackage: false, help: false};
  let cmd = null;
  const valueFlags = new Set(['project', 'config-root', 'backup-root', 'archive', 'mcp-script', 'client', 'journal']);
  const boolFlags = new Set(['approved', 'json', 'keep-package', 'help', 'h']);
  for (let i = 0; i < argv.length; i++) {
    const lexeme = argv[i];
    if (!lexeme.startsWith('--')) {
      if (cmd) throw new MaintenanceError('BAD_ARGUMENTS', 'Unexpected argument: ' + lexeme);
      cmd = lexeme;
      continue;
    }
    let name = lexeme.slice(2), value = null;
    const eq = name.indexOf('=');
    if (eq >= 0) { value = name.slice(eq + 1); name = name.slice(0, eq); }
    if (boolFlags.has(name)) { value = true; }
    else if (valueFlags.has(name)) {
      if (value === null) { i++; if (i >= argv.length) throw new MaintenanceError('BAD_ARGUMENTS', '--' + name + ' requires a value.'); value = argv[i]; }
    } else throw new MaintenanceError('BAD_ARGUMENTS', 'Unknown option: --' + name);
    if (name === 'approved') opts.approved = value === true || value === 'true';
    else if (name === 'json') opts.json = true;
    else if (name === 'keep-package') opts.keepPackage = true;
    else if (name === 'help' || name === 'h') opts.help = true;
    else if (name === 'config-root') opts.configRoot = value;
    else if (name === 'backup-root') opts.backupRoot = value;
    else if (name === 'mcp-script') opts.mcpScript = value;
    else opts[name] = value;
  }
  if (opts.client) opts.client = String(opts.client).toLowerCase();
  return {cmd, opts};
}
function resolveRoots(opts, requireAny) {
  const roots = {project: null, configRoot: null};
  if (opts.project) {
    roots.project = path.resolve(String(opts.project));
    const st = safeLstat(roots.project);
    if (!st || !st.isDirectory()) throw new MaintenanceError('PROJECT_NOT_FOUND', 'Project root was not found or is not a directory.');
  }
  if (opts.configRoot) {
    roots.configRoot = path.resolve(String(opts.configRoot));
    const st = safeLstat(roots.configRoot);
    if (st && (!st.isDirectory() || st.isSymbolicLink())) throw new MaintenanceError('CONFIG_ROOT_INVALID', 'Config root must be a directory, not a symbolic link or file.');
  }
  if (requireAny && !roots.project && !roots.configRoot) {
    throw new MaintenanceError('ROOT_REQUIRED', 'Provide an explicit --project and/or --config-root (no home-directory default is used).');
  }
  return roots;
}
function defaultBackupRoot(roots) {
  if (roots.project) return path.join(roots.project, 'Library', 'TutorStudy', 'InstallBackups');
  if (roots.configRoot) return path.join(roots.configRoot, '.tutor-install-backups');
  return null;
}
function resolveBackupRoot(opts, roots) {
  if (opts.backupRoot) {
    const br = path.resolve(String(opts.backupRoot));
    const st = safeLstat(br);
    if (st && (!st.isDirectory() || st.isSymbolicLink())) throw new MaintenanceError('INVALID_BACKUP_ROOT', 'Backup root must be a directory, not a symbolic link or file.');
    return br;
  }
  return defaultBackupRoot(roots);
}
function validateBackupRoot(br, roots) {
  if (!br) throw new MaintenanceError('BACKUP_ROOT_REQUIRED', 'Provide --backup-root or --project/--config-root.');
  if (roots.project) {
    for (const sub of ['Assets', 'Packages']) {
      const forbidden = path.join(roots.project, sub);
      if (isInside(forbidden, br)) throw new MaintenanceError('INVALID_BACKUP_ROOT', 'Backup root must not be inside ' + sub + '/.');
    }
    if (path.resolve(br) === path.resolve(roots.project)) throw new MaintenanceError('INVALID_BACKUP_ROOT', 'Backup root must be a subdirectory, not the project root.');
  }
  if (roots.configRoot && path.resolve(br) === path.resolve(roots.configRoot)) throw new MaintenanceError('INVALID_BACKUP_ROOT', 'Backup root must be a subdirectory, not the config root.');
  return br;
}

// ---- archive inspection (bounded, local, no extraction) ----
function inspectArchiveFile(archivePath) {
  const result = {provided: true, name: path.basename(archivePath), valid: false};
  try {
    const st = fs.lstatSync(archivePath);
    if (st.isSymbolicLink()) return {...result, error: 'Archive path is a symbolic link.'};
    if (!st.isFile()) return {...result, error: 'Archive path is not a regular file.'};
    if (st.size > MAX_ARCHIVE_BYTES) return {...result, error: 'Archive exceeds the safe size limit.'};
    const packed = fs.readFileSync(archivePath);
    const tar = gunzipSync(packed, {maxOutputLength: MAX_ARCHIVE_BYTES * 4});
    let offset = 0, pkgText = null, entries = 0;
    while (offset + 512 <= tar.length && entries < 4096) {
      const h = tar.subarray(offset, offset + 512);
      if (h.every(b => b === 0)) break;
      const name = h.subarray(0, 100).toString('utf8').replace(/\0.*$/s, '');
      const prefix = h.subarray(345, 500).toString('utf8').replace(/\0.*$/s, '');
      const size = parseInt(h.subarray(124, 136).toString('ascii').replace(/\0.*$/s, '').trim() || '0', 8);
      if (!Number.isFinite(size) || size < 0 || size > MAX_ARCHIVE_BYTES) throw new Error('bad size');
      const full = prefix ? prefix + '/' + name : name;
      if (full === 'package/package.json') pkgText = tar.subarray(offset + 512, offset + 512 + size).toString('utf8');
      offset += 512 + Math.ceil(size / 512) * 512;
      entries++;
    }
    if (!pkgText) return {...result, error: 'Archive is missing package/package.json.'};
    let doc;
    try { doc = JSON.parse(pkgText); } catch { return {...result, error: 'Archive package/package.json is not valid JSON.'}; }
    if (!isPlainObject(doc) || doc.name !== PACKAGE_NAME) return {...result, error: 'Archive package name must be ' + PACKAGE_NAME + '.'};
    if (typeof doc.version !== 'string' || !/^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$/.test(doc.version)) return {...result, error: 'Archive package version is invalid.'};
    return {...result, valid: true, version: doc.version, bytes: packed.length, sha256: sha256(packed), entryCount: entries};
  } catch {
    return {...result, error: 'Archive could not be read as a valid package tarball.'};
  }
}

// ---- project inspection (metadata-only UserSettings inventory) ----
function inspectUserData(project) {
  const base = path.join(project, 'UserSettings');
  const out = {relativePath: 'UserSettings', present: false, preserved: true, trustContentRead: false, entries: [], totalBytes: 0};
  const st = safeLstat(base);
  if (!st || !st.isDirectory()) return out;
  out.present = true;
  let dirs = [];
  try { dirs = fs.readdirSync(base, {withFileTypes: true}); } catch { return out; }
  for (const ent of dirs.filter(e => /^Tutor/i.test(e.name)).sort((a, b) => a.name.localeCompare(b.name)).slice(0, 64)) {
    const abs = path.join(base, ent.name);
    const l = safeLstat(abs);
    if (!l) continue;
    if (l.isSymbolicLink()) { out.entries.push({name: ent.name, type: 'symlink', bytes: 0}); continue; }
    if (l.isFile()) {
      out.entries.push({name: ent.name, type: 'file', bytes: l.size});
      out.totalBytes += l.size;
    } else if (l.isDirectory()) {
      let files = 0, bytes = 0;
      try {
        for (const c of fs.readdirSync(abs, {withFileTypes: true}).slice(0, 256)) {
          if (!c.isFile()) continue;
          files++;
          const cl = safeLstat(path.join(abs, c.name));
          if (cl && cl.isFile()) bytes += cl.size;
        }
      } catch {}
      out.entries.push({name: ent.name, type: 'directory', files, bytes});
      out.totalBytes += bytes;
    }
  }
  return out;
}
function loadManifest(project) {
  const file = path.join(project, 'Packages', 'manifest.json');
  const info = {file, exists: false, safe: true, valid: false, bytes: null, doc: null, error: null};
  const st = safeLstat(file);
  if (!st) return info;
  info.exists = true;
  if (st.isSymbolicLink() || !st.isFile()) { info.safe = false; info.error = 'Manifest is not a regular file.'; return info; }
  if (st.size > MAX_MANIFEST_BYTES) { info.safe = false; info.error = 'Manifest exceeds the safe size limit.'; return info; }
  try {
    info.bytes = fs.readFileSync(file);
    const doc = JSON.parse(info.bytes.toString('utf8'));
    if (!isPlainObject(doc)) { info.error = 'Manifest JSON must be an object.'; return info; }
    info.doc = doc;
    info.valid = true;
  } catch { info.error = 'Manifest is not valid JSON.'; }
  return info;
}
function resolveFileReference(value, project, manifestFile) {
  if (typeof value !== 'string') return {kind: 'other', archiveExists: false};
  const trimmed = value.trim();
  if (!trimmed.startsWith('file:')) return {kind: 'other', archiveExists: false};
  const raw = trimmed.slice(5);
  const candidates = path.isAbsolute(raw) ? [raw] : [path.resolve(project, raw), path.resolve(path.dirname(manifestFile), raw)];
  const archiveAbs = candidates.find(c => safeLstat(c)) || candidates[0];
  const st = safeLstat(archiveAbs);
  const archiveExists = Boolean(st && st.isFile() && !st.isSymbolicLink());
  return {kind: 'file', ref: trimmed, archiveAbs, archiveExists};
}
function projectReportInternal(project) {
  const manifest = loadManifest(project);
  const pub = {
    rootName: path.basename(project),
    manifest: {relativePath: 'Packages/manifest.json', present: manifest.exists, safe: manifest.safe, valid: manifest.valid, bytes: manifest.bytes ? manifest.bytes.length : 0, dependenciesCount: 0, current: {present: false}, legacyKeys: [], error: manifest.error || null},
    lockfile: {relativePath: 'Packages/packages-lock.json', present: false, valid: false, entryPresent: false, entryVersion: null, entrySource: null, needsResolve: false, reasons: []},
    packageCacheDirs: 0,
    embeddedPackage: false,
    userData: inspectUserData(project)
  };
  const cacheDir = path.join(project, 'Library', 'PackageCache');
  try {
    pub.packageCacheDirs = fs.readdirSync(cacheDir, {withFileTypes: true}).filter(e => e.isDirectory() && e.name.startsWith(PACKAGE_NAME + '@')).length;
  } catch {}
  const embedded = safeLstat(path.join(project, 'Packages', PACKAGE_NAME, 'package.json'));
  pub.embeddedPackage = Boolean(embedded && embedded.isFile() && !embedded.isSymbolicLink());
  let deps = null;
  let currentValue = undefined;
  if (manifest.valid) {
    const d = manifest.doc.dependencies;
    if (isPlainObject(d)) {
      deps = d;
      pub.manifest.dependenciesCount = Object.keys(d).length;
      pub.manifest.legacyKeys = LEGACY_PACKAGES.filter(k => Object.prototype.hasOwnProperty.call(d, k));
      if (Object.prototype.hasOwnProperty.call(d, PACKAGE_NAME)) currentValue = d[PACKAGE_NAME];
    }
  }
  let archiveFromManifest = null;
  if (currentValue !== undefined) {
    const refInfo = resolveFileReference(currentValue, project, manifest.file);
    if (refInfo.kind === 'file') {
      const a = refInfo.archiveExists ? inspectArchiveFile(refInfo.archiveAbs) : {valid: false, name: path.basename(refInfo.archiveAbs), error: 'Referenced archive file was not found.'};
      archiveFromManifest = a.valid ? a : null;
      pub.manifest.current = {present: true, sourceKind: 'file', archive: {name: a.name || path.basename(refInfo.archiveAbs), exists: Boolean(refInfo.archiveExists), valid: Boolean(a.valid), version: a.version || null, bytes: a.bytes || null, sha256: a.sha256 || null, error: a.error || null}};
    } else {
      pub.manifest.current = {present: true, sourceKind: 'other', archive: null};
    }
  }
  // Lockfile metadata only; never modified by this tool.
  const lockPath = path.join(project, 'Packages', 'packages-lock.json');
  const lockSt = safeLstat(lockPath);
  if (lockSt) {
    pub.lockfile.present = true;
    if (!lockSt.isFile() || lockSt.isSymbolicLink()) {
      pub.lockfile.reasons.push('Lockfile is not a regular file.');
    } else if (lockSt.size > MAX_LOCK_BYTES) {
      pub.lockfile.reasons.push('Lockfile exceeds the safe size limit.');
    } else {
      try {
        const lockDoc = JSON.parse(fs.readFileSync(lockPath, 'utf8'));
        const lockDeps = lockDoc && isPlainObject(lockDoc.dependencies) ? lockDoc.dependencies : null;
        if (!lockDeps) throw new Error('missing dependencies');
        pub.lockfile.valid = true;
        const entry = lockDeps[PACKAGE_NAME];
        if (isPlainObject(entry)) {
          pub.lockfile.entryPresent = true;
          pub.lockfile.entryVersion = typeof entry.version === 'string' ? entry.version : null;
          pub.lockfile.entrySource = typeof entry.source === 'string' ? entry.source : null;
        }
      } catch { pub.lockfile.reasons.push('Lockfile is not valid package lock JSON.'); }
    }
  }
  const currentPresent = pub.manifest.current.present;
  if (manifest.valid && isPlainObject(manifest.doc.dependencies)) {
    if (currentPresent) {
      if (!pub.lockfile.present) pub.lockfile.reasons.push('Lockfile is missing.');
      else if (!pub.lockfile.valid) { /* already recorded */ }
      else if (!pub.lockfile.entryPresent) pub.lockfile.reasons.push('Lockfile has no ' + PACKAGE_NAME + ' entry.');
      else if (archiveFromManifest && pub.lockfile.entryVersion && pub.lockfile.entryVersion !== archiveFromManifest.version) pub.lockfile.reasons.push('Lockfile version differs from the referenced archive version.');
    } else if (pub.lockfile.valid && pub.lockfile.entryPresent) {
      pub.lockfile.reasons.push('Lockfile still lists ' + PACKAGE_NAME + ' but the manifest does not.');
    }
    pub.lockfile.needsResolve = pub.lockfile.reasons.length > 0;
  }
  return {pub, manifest};
}
function manifestFindings(pub) {
  const list = [];
  const add = (severity, code, message) => list.push({severity, code, scope: 'project', path: 'Packages/manifest.json', message});
  if (!pub.manifest.present) { add('error', 'MANIFEST_MISSING', 'Packages/manifest.json is missing.'); return list; }
  if (!pub.manifest.safe) { add('error', 'MANIFEST_UNSAFE', 'Packages/manifest.json is not a safe regular file.'); return list; }
  if (!pub.manifest.valid) { add('error', 'MANIFEST_INVALID', 'Packages/manifest.json is not valid JSON.'); return list; }
  if (!pub.manifest.current.present) add('warning', 'PACKAGE_NOT_INSTALLED', 'Package is not referenced in Packages/manifest.json.');
  else if (pub.manifest.current.sourceKind !== 'file') add('warning', 'PACKAGE_SOURCE_NOT_LOCAL_FILE', 'Package reference is not a local tarball file: reference.');
  else if (!pub.manifest.current.archive.exists) add('error', 'ARCHIVE_MISSING', 'Referenced package archive is missing.');
  else if (!pub.manifest.current.archive.valid) add('error', 'ARCHIVE_INVALID', pub.manifest.current.archive.error || 'Referenced package archive is invalid.');
  if (pub.manifest.legacyKeys.length) add('warning', 'LEGACY_PACKAGE_PRESENT', 'Legacy package keys are still in Packages/manifest.json: ' + pub.manifest.legacyKeys.join(', ') + '.');
  if (pub.lockfile.needsResolve) add('warning', 'LOCKFILE_NEEDS_RESOLVE', pub.lockfile.reasons.join(' '));
  return list;
}

// ---- client config inspection and managed-entry migration helpers ----
function tempArtifacts(target, marker) {
  const dir = path.dirname(target);
  const base = path.basename(target);
  const mbase = path.basename(marker);
  const st = safeLstat(dir);
  if (!st || !st.isDirectory()) return [];
  const out = [];
  try {
    for (const ent of fs.readdirSync(dir, {withFileTypes: true})) {
      if (!ent.isFile()) continue;
      let role = null, suffix = null;
      if (ent.name.startsWith(base + '.tutor-tmp-')) { role = 'tmp'; suffix = ent.name.slice((base + '.tutor-tmp-').length); }
      else if (ent.name.startsWith(base + '.tutor-old-')) { role = 'old'; suffix = ent.name.slice((base + '.tutor-old-').length); }
      else if (ent.name.startsWith(mbase + '.tmp-')) { role = 'marker-temp'; suffix = ent.name.slice((mbase + '.tmp-').length); }
      if (role && /^\d+$/.test(suffix)) out.push({role, abs: path.join(dir, ent.name), name: ent.name});
    }
  } catch {}
  return out.sort((a, b) => a.name.localeCompare(b.name));
}
function jsonEntryInfo(meta, doc) {
  if (!isPlainObject(doc)) return {parsed: false, configured: false, valid: false};
  const container = doc[meta.mapKey];
  const entry = isPlainObject(container) ? container['tutor-study'] : undefined;
  const configured = Object.prototype.hasOwnProperty.call(isPlainObject(container) ? container : {}, 'tutor-study') && entry !== undefined;
  let valid = false;
  if (configured) {
    try { valid = JSON.stringify(entry).includes('tutor-mcp.mjs'); } catch {}
  }
  return {parsed: true, configured, valid, entry};
}
function tomlEntryInfo(text) {
  const a = text.indexOf(TOML_START), b = a >= 0 ? text.indexOf(TOML_END, a + TOML_START.length) : -1;
  const marked = a >= 0 && b >= 0 && b > a;
  const configured = text.includes('[mcp_servers.tutor-study]');
  const valid = marked && configured && text.includes('tutor-mcp.mjs');
  return {parsed: true, configured, valid};
}
function loadClientState(client, configRoot) {
  const meta = CLIENT_META[client];
  if (!meta || meta.format === 'command') {
    return {client, fileBased: false, format: meta ? meta.format : 'unknown', target: null, relativePath: null, state: 'command-configured'};
  }
  let relRaw;
  try { relRaw = posixRel(configRoot, path.resolve(configRoot, meta.target)); }
  catch { relRaw = null; }
  if (!relRaw) return {client, fileBased: true, format: meta.format, relativePath: null, target: null, state: 'unsafe-target'};
  const target = fromPosixRel(configRoot, relRaw);
  const marker = target + '.tutor-rollback.json';
  const backup = target + '.tutor-backup';
  const state = {client, fileBased: true, format: meta.format, meta, configRoot, target, marker, backup,
    relativePath: relRaw, markerRelativePath: posixRel(configRoot, marker), backupRelativePath: posixRel(configRoot, backup),
    targetPresent: false, targetUnsafe: false, oversized: false, targetText: null, targetBuffer: null, targetSha: null, parsed: false, configured: false, valid: false,
    markerPresent: false, markerValid: false, markerObj: null, markerText: null, backupPresent: false, backupUnsafe: false, backupBytes: null,
    tempFiles: tempArtifacts(target, marker), state: 'absent'};
  const tl = safeLstat(target);
  if (tl) {
    if (tl.isSymbolicLink()) { state.targetUnsafe = true; state.state = 'unsafe-target'; return state; }
    if (!tl.isFile()) { state.targetUnsafe = true; state.state = 'unsafe-target'; return state; }
    state.targetPresent = true;
    if (tl.size > MAX_CONFIG_BYTES) { state.oversized = true; state.state = 'oversized'; return state; }
    state.targetBuffer = fs.readFileSync(target);
    state.targetText = state.targetBuffer.toString('utf8');
    state.targetSha = sha256(state.targetBuffer);
  }
  const ml = safeLstat(marker);
  if (ml) {
    if (ml.isSymbolicLink() || !ml.isFile() || ml.size > 65536) { state.markerInvalid = true; state.markerPresent = true; }
    else {
      state.markerPresent = true;
      try {
        const obj = JSON.parse(fs.readFileSync(marker, 'utf8'));
        const badHash = obj && obj.appliedSha256 !== undefined && (typeof obj.appliedSha256 !== 'string' || !/^[0-9a-f]{64}$/.test(obj.appliedSha256));
        const badOriginal = !obj || typeof obj.hadOriginal !== 'boolean';
        const badBackup = obj && obj.hadOriginal === true && (typeof obj.backupPath !== 'string' || !obj.backupPath);
        const okBackupPath = !badBackup && (!obj.backupPath || path.resolve(String(obj.backupPath)) === path.resolve(backup));
        if (!isPlainObject(obj) || badHash || badOriginal || badBackup || !okBackupPath) state.markerInvalid = true;
        else { state.markerObj = obj; state.markerText = fs.readFileSync(marker, 'utf8'); state.markerValid = true; }
      } catch { state.markerInvalid = true; }
    }
  }
  const bl = safeLstat(backup);
  if (bl) {
    if (bl.isSymbolicLink() || !bl.isFile() || bl.size > MAX_CONFIG_BYTES * 2) state.backupUnsafe = true;
    else { state.backupPresent = true; try { state.backupBytes = fs.readFileSync(backup); } catch { state.backupPresent = false; } }
  }
  if (state.targetPresent && state.targetText !== null) {
    if (meta.format === 'toml') {
      Object.assign(state, tomlEntryInfo(state.targetText));
      state.parsed = true;
    } else {
      try {
        const doc = JSON.parse(state.targetText);
        Object.assign(state, jsonEntryInfo(meta, doc));
        state.parsed = true;
      } catch { state.parsed = false; state.configured = false; state.valid = false; }
    }
  }
  if (state.markerPresent) {
    if (state.markerInvalid) state.state = 'marker-invalid';
    else if (!state.targetPresent) {
      if (state.markerObj.hadOriginal) state.state = state.backupPresent ? 'missing-target-backup-present' : 'missing-target-backup-missing';
      else state.state = 'stale-created-marker';
    } else if (!state.markerObj.appliedSha256) state.state = 'marker-missing-hash';
    else if (state.targetSha === state.markerObj.appliedSha256) state.state = 'managed-current';
    else state.state = 'modified-after-apply';
  } else if (!state.targetPresent) state.state = 'absent';
  else if (!state.parsed) state.state = 'present-invalid';
  else if (state.configured && state.valid) state.state = 'unmanaged-configured';
  else if (state.configured) state.state = 'unmanaged-invalid-entry';
  else state.state = 'present-no-tutor-entry';
  return state;
}
function publicClientReport(st) {
  if (!st.fileBased) return {client: st.client, fileBased: false, format: st.format, state: st.state || 'command-configured', note: 'Command-configured client; no config file is edited.'};
  return {client: st.client, fileBased: true, format: st.format, relativePath: st.relativePath, state: st.state,
    targetPresent: st.targetPresent, configured: st.configured, valid: st.valid,
    markerPresent: st.markerPresent, markerValid: st.markerValid, hadOriginal: st.markerObj ? st.markerObj.hadOriginal : null,
    backupPresent: st.backupPresent, tempArtifacts: st.tempFiles.map(t => t.relativePath || posixRel(st.configRoot, t.abs))};
}
function clientFindings(st) {
  const add = (severity, code, message) => ({severity, code, scope: 'config', client: st.client, path: st.relativePath || null, message});
  switch (st.state) {
    case 'managed-current': return st.tempFiles.length ? [add('warning', 'TEMPORARY_ARTIFACTS_PRESENT', 'Stale Tutor temporary artifacts exist; run repair.')] : [];
    case 'modified-after-apply': return [add('error', 'LOCAL_CHANGES', 'Client config changed after Tutor apply; inspect and merge manually.')];
    case 'missing-target-backup-present': return [add('warning', 'INTERRUPTED_MISSING_TARGET', 'Tutor-managed config is missing; run repair to restore the backup.')];
    case 'missing-target-backup-missing': return [add('error', 'BACKUP_MISSING', 'Tutor-managed config is missing and its backup is unavailable; manual restore required.')];
    case 'stale-created-marker': return [add('warning', 'STALE_ROLLBACK_MARKER', 'Stale rollback marker for a removed Tutor-created config; run repair cleanup.')];
    case 'unmanaged-configured': case 'unmanaged-invalid-entry': return [add('warning', 'UNMANAGED_CLIENT_ENTRY', 'Client config has a tutor-study entry without a Tutor rollback marker; edit manually.')];
    case 'marker-invalid': return [add('error', 'MARKER_INVALID', 'Tutor rollback marker is invalid; manual inspection required.')];
    case 'marker-missing-hash': return [add('error', 'MARKER_MISSING_HASH', 'Tutor rollback marker lacks an applied config hash; manual inspection required.')];
    case 'unsafe-target': return [add('error', 'UNSAFE_TARGET', 'Client config target is not a safe regular file.')];
    case 'oversized': return [add('error', 'CONFIG_TOO_LARGE', 'Client config exceeds the safe size limit.')];
    case 'present-invalid': return [add('warning', 'CONFIG_INVALID', 'Client config could not be parsed; it is left untouched.')];
    default: return [];
  }
}

function isTutorMcpToken(lexeme) {
  return typeof lexeme === 'string' && lexeme.replace(/\\/g, '/').toLowerCase().endsWith('tutor-mcp.mjs');
}
function migrateLaunchArgs(args, desired) {
  const out = args.slice();
  const idx = out.findIndex(isTutorMcpToken);
  if (idx < 0) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Tutor MCP script argument was not found in the managed entry.');
  if (desired.script) out[idx] = desired.script;
  if (desired.project) {
    const pi = out.indexOf('--project');
    if (pi >= 0) {
      if (pi + 1 < out.length && !out[pi + 1].startsWith('--')) out[pi + 1] = desired.project;
      else out.splice(pi + 1, 0, desired.project);
    } else out.push('--project', desired.project);
  }
  return out;
}
function sameArray(a, b) { return a.length === b.length && a.every((x, i) => x === b[i]); }
function migrateClientText(st, desired) {
  const meta = st.meta, text = st.targetText;
  if (meta.format === 'toml') {
    const a = text.indexOf(TOML_START), b = a >= 0 ? text.indexOf(TOML_END, a + TOML_START.length) : -1;
    if (a < 0 || b < 0 || b < a) throw new MaintenanceError('CLIENT_NOT_MANAGED', 'Managed TOML block markers were not found.');
    const block = text.slice(a, b + TOML_END.length);
    if (!block.includes('[mcp_servers.tutor-study]')) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Managed TOML block does not contain [mcp_servers.tutor-study].');
    const m = /^([ \t]*args[ \t]*=[ \t]*)(\[[^\r\n]*\])[ \t]*$/m.exec(block);
    if (!m) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Managed TOML block has no parsable args line.');
    let args;
    try { args = JSON.parse(m[2]); } catch { throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Managed TOML args are not valid JSON-style strings.'); }
    if (!Array.isArray(args) || !args.every(x => typeof x === 'string')) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Managed TOML args must be an array of strings.');
    const nextArgs = migrateLaunchArgs(args, desired);
    if (sameArray(args, nextArgs)) return text;
    const replacement = m[1] + '[' + nextArgs.map(x => JSON.stringify(x)).join(', ') + ']';
    const newBlock = block.slice(0, m.index) + replacement + block.slice(m.index + m[0].length);
    return text.slice(0, a) + newBlock + text.slice(b + TOML_END.length);
  }
  let doc;
  try { doc = JSON.parse(text); } catch { throw new MaintenanceError('CLIENT_CONFIG_INVALID', 'Client config is not valid JSON.'); }
  if (!isPlainObject(doc)) throw new MaintenanceError('CLIENT_CONFIG_INVALID', 'Client config JSON must be an object.');
  const container = doc[meta.mapKey];
  if (!isPlainObject(container) || !isPlainObject(container['tutor-study'])) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Managed Tutor client entry is missing.');
  const entry = container['tutor-study'];
  if (st.client === 'opencode') {
    if (!Array.isArray(entry.command) || entry.command.length < 2 || !entry.command.every(x => typeof x === 'string')) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'OpenCode Tutor entry command must be an array of strings.');
    const exec = entry.command[0];
    const launch = entry.command.slice(1);
    const next = migrateLaunchArgs(launch, desired);
    if (sameArray(launch, next)) return text;
    entry.command = [exec, ...next];
  } else {
    if (!Array.isArray(entry.args) || !entry.args.every(x => typeof x === 'string')) throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Tutor client entry args must be an array of strings.');
    if (entry.command !== undefined && typeof entry.command !== 'string') throw new MaintenanceError('CLIENT_ENTRY_INVALID', 'Tutor client entry command must be a string.');
    const next = migrateLaunchArgs(entry.args, desired);
    if (sameArray(entry.args, next)) return text;
    entry.args = next;
  }
  return JSON.stringify(doc, null, 2) + '\n';
}
function markerUpdateText(oldText, markerObj, newText, now) {
  const updated = {...markerObj, appliedSha256: sha256Text(newText), updatedUtc: now, updatedBy: 'install-maintenance-1'};
  return JSON.stringify(updated, null, 2) + '\n';
}

// ---- plan builder, backups and journal application ----
function makeBuilder(operation) {
  const changes = [], blockers = [], warnings = [], followUps = [], actions = [];
  const keys = new Set();
  return {
    operation, changes, blockers, warnings, followUps, actions,
    block(code, scope, relPath, message) { blockers.push({code, scope, path: relPath || null, message: String(message)}); },
    warn(code, scope, relPath, message) { warnings.push({code, scope, path: relPath || null, message: String(message)}); },
    followUp(message) { if (!followUps.includes(message)) followUps.push(message); },
    addChange(change) {
      const {scope, relativePath, absPath, after, summary} = change;
      const key = scope + ':' + relativePath;
      if (keys.has(key)) throw new MaintenanceError('DUPLICATE_CHANGE', 'Duplicate planned change for ' + relativePath + '.');
      const st = safeLstat(absPath);
      if (st && (st.isSymbolicLink() || !st.isFile())) {
        blockers.push({code: 'UNSAFE_TARGET', scope, path: relativePath, message: 'Refusing to edit a path that is not a safe regular file.'});
        return false;
      }
      const before = st ? fs.readFileSync(absPath) : null;
      const next = after === null || after === undefined ? null : Buffer.from(after);
      if ((before === null && next === null) || (before && next && before.equals(next))) return false;
      keys.add(key);
      const action = before === null ? 'create' : next === null ? 'delete' : 'update';
      changes.push({scope, relativePath, absPath, before, after: next, summary: String(summary || action)});
      actions.push({scope, path: relativePath, action, bytesBefore: before ? before.length : 0, bytesAfter: next ? next.length : 0, summary: String(summary || action)});
      return true;
    }
  };
}
function planManifestChange(b, project, manifest, opts) {
  if (!manifest.safe) return;
  if (!manifest.exists) { b.block('MANIFEST_MISSING', 'project', 'Packages/manifest.json', 'Project manifest is missing; create/open the Unity project first.'); return; }
  if (!manifest.valid) { b.block('MANIFEST_INVALID', 'project', 'Packages/manifest.json', 'Packages/manifest.json is not valid JSON; repair it manually before continuing.'); return; }
  const doc = JSON.parse(JSON.stringify(manifest.doc));
  if (!isPlainObject(doc.dependencies)) doc.dependencies = {};
  const deps = doc.dependencies;
  let touched = false;
  if (opts.desiredArchiveAbs) {
    deps[PACKAGE_NAME] = 'file:' + path.resolve(opts.desiredArchiveAbs).replace(/\\/g, '/');
    touched = true;
  }
  if (opts.removePackage) {
    for (const key of [PACKAGE_NAME, ...LEGACY_PACKAGES]) {
      if (Object.prototype.hasOwnProperty.call(deps, key)) { delete deps[key]; touched = true; }
    }
  } else if (opts.removeLegacy) {
    for (const key of LEGACY_PACKAGES) {
      if (Object.prototype.hasOwnProperty.call(deps, key)) { delete deps[key]; touched = true; }
    }
  }
  if (!touched) return;
  const after = Buffer.from(JSON.stringify(doc, null, 2) + '\n', 'utf8');
  const added = b.addChange({scope: 'project', relativePath: 'Packages/manifest.json', absPath: manifest.file, after, summary: opts.summary || 'Update package manifest'});
  if (added) {
    b.followUp(LOCKFILE_FOLLOWUP);
    b.warn('LOCKFILE_NEEDS_RESOLVE', 'project', 'Packages/packages-lock.json', 'Manifest changed; reopen Unity or let Package Manager resolve to refresh the lockfile and package cache.');
  }
}

function ensureDirSafe(dir) {
  const st = safeLstat(dir);
  if (st && (st.isSymbolicLink() || !st.isDirectory())) throw new MaintenanceError('UNSAFE_BACKUP_ROOT', 'Backup root is not a safe directory.');
  fs.mkdirSync(dir, {recursive: true});
}
function writeFileAtomic(abs, buf) {
  fs.mkdirSync(path.dirname(abs), {recursive: true});
  const lexeme = process.pid + '-' + crypto.randomBytes(4).toString('hex');
  const tmp = abs + '.tutor-maint-tmp-' + lexeme;
  fs.writeFileSync(tmp, buf, {flag: 'wx'});
  try {
    fs.renameSync(tmp, abs);
  } catch (err) {
    try { fs.unlinkSync(tmp); } catch {}
    throw err;
  }
}
function journalTimestamp(date) {
  return date.toISOString().replace(/[-:.]/g, '').replace('T', '-').replace('Z', '');
}
function applyJournal(opts, roots, backupRoot, operation, changes, now) {
  validateBackupRoot(backupRoot, roots);
  ensureDirSafe(backupRoot);
  const dir = path.join(backupRoot, journalTimestamp(now) + '-' + crypto.randomBytes(4).toString('hex'));
  const filesDir = path.join(dir, 'files');
  ensureDirSafe(dir);
  ensureDirSafe(filesDir);
  const entries = changes.map((c, i) => {
    const backupFile = String(i).padStart(4, '0') + '.bin';
    if (c.before) fs.writeFileSync(path.join(filesDir, backupFile), c.before, {flag: 'wx'});
    return {
      index: i, scope: c.scope, relativePath: c.relativePath, summary: c.summary,
      existedBefore: c.before !== null, existsAfter: c.after !== null,
      beforeSha256: c.before ? sha256(c.before) : null, afterSha256: c.after ? sha256(c.after) : null,
      beforeBytes: c.before ? c.before.length : 0, afterBytes: c.after ? c.after.length : 0,
      backupFile: c.before ? backupFile : null
    };
  });
  const journal = {schema: JOURNAL_SCHEMA, id: path.basename(dir), operation, status: 'prepared', createdUtc: now.toISOString(), appliedUtc: null, rolledBackUtc: null,
    roots: {project: roots.project, configRoot: roots.configRoot}, entries};
  const journalFile = path.join(dir, 'journal.json');
  fs.writeFileSync(journalFile, JSON.stringify(journal, null, 2) + '\n');
  const applied = [];
  try {
    for (const c of changes) {
      if (c.after === null) {
        const st = safeLstat(c.absPath);
        if (st) {
          if (st.isSymbolicLink() || !st.isFile()) throw new MaintenanceError('UNSAFE_TARGET', 'Refusing to remove a non-regular file.');
          fs.unlinkSync(c.absPath);
        }
      } else writeFileAtomic(c.absPath, c.after);
      applied.push(c);
    }
    journal.status = 'applied';
    journal.appliedUtc = new Date().toISOString();
    fs.writeFileSync(journalFile, JSON.stringify(journal, null, 2) + '\n');
    return {journalId: journal.id, journalDir: dir, journal};
  } catch (err) {
    for (const c of applied.reverse()) {
      try {
        if (c.before === null) { if (safeLstat(c.absPath)) fs.unlinkSync(c.absPath); }
        else writeFileAtomic(c.absPath, c.before);
      } catch {}
    }
    journal.status = 'failed-rolled-back';
    try { fs.writeFileSync(journalFile, JSON.stringify(journal, null, 2) + '\n'); } catch {}
    throw new MaintenanceError('APPLY_FAILED', 'Apply failed and changes were rolled back: ' + (err && err.message ? err.message : 'unknown error'));
  }
}
function loadJournal(backupRoot, journalId) {
  if (typeof journalId !== 'string' || !/^[A-Za-z0-9._-]+$/.test(journalId) || journalId.includes('..')) {
    throw new MaintenanceError('INVALID_JOURNAL_ID', 'Journal id must be a simple timer/journal name.');
  }
  const dir = path.join(backupRoot, journalId);
  const st = safeLstat(dir);
  if (!st || !st.isDirectory() || st.isSymbolicLink()) throw new MaintenanceError('JOURNAL_NOT_FOUND', 'Journal was not found.');
  const file = path.join(dir, 'journal.json');
  let journal;
  try { journal = JSON.parse(readBoundedBuffer(file, 1048576, 'Journal').toString('utf8')); }
  catch (err) { if (err instanceof MaintenanceError) throw err; throw new MaintenanceError('JOURNAL_INVALID', 'Journal metadata is not valid JSON.'); }
  if (!isPlainObject(journal) || journal.schema !== JOURNAL_SCHEMA || journal.id !== journalId || !Array.isArray(journal.entries) || !isPlainObject(journal.roots)) {
    throw new MaintenanceError('JOURNAL_INVALID', 'Journal metadata schema is invalid.');
  }
  return {dir, journal};
}
function verifyJournalPaths(journal) {
  for (const e of journal.entries) {
    if (!isPlainObject(e) || (e.scope !== 'project' && e.scope !== 'config')) throw new MaintenanceError('JOURNAL_INVALID', 'Journal entry scope is invalid.');
    const root = e.scope === 'project' ? journal.roots.project : journal.roots.configRoot;
    if (!root || typeof root !== 'string') throw new MaintenanceError('JOURNAL_INVALID', 'Journal is missing its root for ' + e.scope + ' entries.');
    const abs = fromPosixRel(root, e.relativePath);
    if (!isInside(root, abs)) throw new MaintenanceError('JOURNAL_INVALID', 'Journal path escapes its root.');
    if (typeof e.existsAfter !== 'boolean' || typeof e.existedBefore !== 'boolean') throw new MaintenanceError('JOURNAL_INVALID', 'Journal entry flags are invalid.');
    if (e.existsAfter && !/^[0-9a-f]{64}$/.test(e.afterSha256 || '')) throw new MaintenanceError('JOURNAL_INVALID', 'Journal entry hash is invalid.');
    if (e.existedBefore) {
      if (!/^[0-9a-f]{64}$/.test(e.beforeSha256 || '') || typeof e.backupFile !== 'string' || !/^\d{4}\.bin$/.test(e.backupFile)) throw new MaintenanceError('JOURNAL_INVALID', 'Journal backup metadata is invalid.');
    }
  }
}
function planRollback(b, journalState) {
  const {dir, journal} = journalState;
  verifyJournalPaths(journal);
  if (journal.status === 'rolled-back' || journal.status === 'failed-rolled-back') return {alreadyRolledBack: true, restore: []};
  if (journal.status !== 'applied') {
    b.block('JOURNAL_STATUS', 'journal', journal.id, 'Journal status does not permit rollback.');
    return {alreadyRolledBack: false, restore: []};
  }
  const restore = [];
  for (const e of journal.entries) {
    const root = e.scope === 'project' ? journal.roots.project : journal.roots.configRoot;
    const abs = fromPosixRel(root, e.relativePath);
    const st = safeLstat(abs);
    if (st && (st.isSymbolicLink() || !st.isFile())) { b.block('UNSAFE_TARGET', e.scope, e.relativePath, 'Rollback target is not a safe regular file.'); continue; }
    if (e.existsAfter) {
      if (!st) { b.block('ROLLBACK_CONFLICT', e.scope, e.relativePath, 'Rollback target is missing; inspect and merge manually.'); continue; }
      const current = fs.readFileSync(abs);
      if (sha256(current) !== e.afterSha256) { b.block('ROLLBACK_CONFLICT', e.scope, e.relativePath, 'Refusing rollback: ' + e.scope + ':' + e.relativePath + ' changed after the Tutor operation; inspect and merge manually.'); continue; }
    } else if (st) {
      b.block('ROLLBACK_CONFLICT', e.scope, e.relativePath, 'Rollback target was created after the Tutor operation; inspect and merge manually.'); continue;
    }
    let beforeBytes = null;
    if (e.existedBefore) {
      const backupAbs = path.join(dir, 'files', e.backupFile);
      let buf;
      try { buf = readBoundedBuffer(backupAbs, MAX_MANIFEST_BYTES + MAX_CONFIG_BYTES + 1024, 'Journal backup'); }
      catch { b.block('BACKUP_MISSING', e.scope, e.relativePath, 'Journal backup file is missing or invalid.'); continue; }
      if (sha256(buf) !== e.beforeSha256) { b.block('BACKUP_CORRUPT', e.scope, e.relativePath, 'Journal backup hash does not match metadata.'); continue; }
      beforeBytes = buf;
    }
    restore.push({abs, relativePath: e.relativePath, scope: e.scope, before: beforeBytes});
    b.actions.push({scope: e.scope, path: e.relativePath, action: e.existedBefore ? (e.existsAfter ? 'restore-update' : 'restore-create') : 'restore-delete', bytesBefore: e.existsAfter ? e.afterBytes : 0, bytesAfter: e.existedBefore ? e.beforeBytes : 0, summary: 'Rollback journal ' + journal.id});
  }
  return {alreadyRolledBack: false, restore};
}
function applyRestoreList(restore) {
  for (const r of restore) {
    if (r.before === null) { if (safeLstat(r.abs)) fs.unlinkSync(r.abs); }
    else writeFileAtomic(r.abs, r.before);
  }
}

// ---- operation helpers ----
function selectClients(roots, opts, forMutation) {
  if (!roots.configRoot) {
    if (opts.client) throw new MaintenanceError('CONFIG_ROOT_REQUIRED', '--client requires an explicit --config-root.');
    return [];
  }
  if (opts.client) {
    if (!CLIENT_META[opts.client]) throw new MaintenanceError('UNSUPPORTED_CLIENT', 'Unsupported client: ' + opts.client);
    if (forMutation && CLIENT_META[opts.client].format === 'command') throw new MaintenanceError('COMMAND_CLIENT_MANUAL', 'Command-configured clients must be updated manually.');
    return [opts.client];
  }
  return forMutation ? FILE_CLIENTS : Object.keys(CLIENT_META);
}
function addTargetChange(b, st, after, summary) {
  return b.addChange({scope: 'config', relativePath: st.relativePath, absPath: st.target, after, summary});
}
function addMarkerChange(b, st, after, summary) {
  return b.addChange({scope: 'config', relativePath: posixRel(st.configRoot, st.marker), absPath: st.marker, after, summary});
}
function addBackupChange(b, st, after, summary) {
  return b.addChange({scope: 'config', relativePath: posixRel(st.configRoot, st.backup), absPath: st.backup, after, summary});
}
function addTempCleanup(b, st, summary) {
  for (const t of st.tempFiles) {
    b.addChange({scope: 'config', relativePath: posixRel(st.configRoot, t.abs), absPath: t.abs, after: null, summary});
  }
}
function validateTempMarker(file, expectedBackupPath) {
  try {
    const buf = readBoundedBuffer(file, 65536, 'Temp marker');
    const obj = JSON.parse(buf.toString('utf8'));
    if (!isPlainObject(obj)) return null;
    if (typeof obj.hadOriginal !== 'boolean') return null;
    if (typeof obj.appliedSha256 !== 'string' || !/^[0-9a-f]{64}$/.test(obj.appliedSha256)) return null;
    if (obj.backupPath !== undefined && path.resolve(String(obj.backupPath)) !== path.resolve(expectedBackupPath)) return null;
    return obj;
  } catch { return null; }
}
function validateArchiveOption(b, opts) {
  if (!opts.archive) return null;
  const abs = path.resolve(String(opts.archive));
  const info = inspectArchiveFile(abs);
  if (!info.valid) {
    b.block('ARCHIVE_INVALID', 'project', path.basename(abs), 'Archive failed validation: ' + (info.error || 'invalid package archive') + '.');
    return null;
  }
  return {abs, info};
}
function blockManifestBase(b, manifest) {
  if (!manifest.exists) { b.block('MANIFEST_MISSING', 'project', 'Packages/manifest.json', 'Project manifest is missing.'); return true; }
  if (!manifest.safe) { b.block('MANIFEST_UNSAFE', 'project', 'Packages/manifest.json', manifest.error || 'Manifest is not a safe regular file.'); return true; }
  if (!manifest.valid) { b.block('MANIFEST_INVALID', 'project', 'Packages/manifest.json', 'Packages/manifest.json is not valid JSON.'); return true; }
  return false;
}

// ---- inspect ----
function cmdInspect(opts) {
  const roots = resolveRoots(opts, true);
  const report = {project: null, clients: [], archive: null, findings: []};
  if (roots.project) {
    const pub = projectReportInternal(roots.project).pub;
    report.project = pub;
    report.findings.push(...manifestFindings(pub));
  }
  for (const client of selectClients(roots, opts, false)) {
    const st = loadClientState(client, roots.configRoot);
    report.clients.push(publicClientReport(st));
    report.findings.push(...clientFindings(st));
  }
  if (opts.archive) report.archive = inspectArchiveFile(path.resolve(String(opts.archive)));
  let clean = report.findings.length === 0;
  report.policy = {userDataPreserved: true, trustContentRead: false, archivesPreserved: true, lockfileNotEdited: true};
  return {schema: SCHEMA, operation: 'inspect', readOnly: true, dryRun: true, approved: false, applied: false,
    ok: true, clean, actions: [], blockers: [], warnings: report.findings.filter(f => f.severity === 'warning'),
    followUps: [], report};
}

// ---- repair ----
function planRepairClients(b, roots, opts, nowIso) {
  for (const client of selectClients(roots, opts, true)) {
    const st = loadClientState(client, roots.configRoot);
    const rel = st.relativePath;
    if (st.markerPresent) {
      if (st.backupUnsafe) b.block('BACKUP_UNSAFE', 'config', rel, 'Tutor rollback backup is not a safe regular file.');
      if (st.state === 'managed-current') {
        addTempCleanup(b, st, 'Remove stale Tutor temp artifact');
      } else if (st.state === 'missing-target-backup-present') {
        if (!st.backupUnsafe && st.backupBytes) {
          addTargetChange(b, st, st.backupBytes, 'Restore missing client config from Tutor backup');
          addMarkerChange(b, st, null, 'Remove completed Tutor rollback marker');
          addBackupChange(b, st, null, 'Remove completed Tutor rollback backup');
          addTempCleanup(b, st, 'Remove stale Tutor temp artifact');
        } else if (!st.backupUnsafe) {
          b.block('BACKUP_MISSING', 'config', rel, 'Tutor backup content is unavailable; restore manually.');
        }
      } else if (st.state === 'missing-target-backup-missing') {
        b.block('BACKUP_MISSING', 'config', rel, 'Tutor-managed config and its backup are missing; restore manually.');
      } else if (st.state === 'stale-created-marker') {
        if (!st.backupUnsafe) {
          addMarkerChange(b, st, null, 'Remove stale Tutor rollback marker');
          if (st.backupPresent) addBackupChange(b, st, null, 'Remove stale Tutor rollback backup');
          addTempCleanup(b, st, 'Remove stale Tutor temp artifact');
        }
      } else if (st.state === 'modified-after-apply') {
        b.block('LOCAL_CHANGES', 'config', rel, 'Client config changed after Tutor apply; repair would overwrite local changes. Inspect and merge manually.');
      } else if (st.state === 'marker-invalid') {
        b.block('MARKER_INVALID', 'config', rel, 'Tutor rollback marker is invalid; manual inspection required.');
      } else if (st.state === 'marker-missing-hash') {
        b.block('MARKER_MISSING_HASH', 'config', rel, 'Tutor rollback marker lacks an applied hash; manual inspection required.');
      } else if (st.state === 'unsafe-target') {
        b.block('UNSAFE_TARGET', 'config', rel, 'Client config target is not a safe regular file.');
      } else if (st.state === 'oversized') {
        b.block('CONFIG_TOO_LARGE', 'config', rel, 'Client config exceeds the safe size limit.');
      }
      continue;
    }
    const hasTemps = st.tempFiles.length > 0;
    if (hasTemps) {
      if (st.backupUnsafe) { b.block('BACKUP_UNSAFE', 'config', rel, 'Tutor backup file is not a safe regular file.'); continue; }
      const markerTemps = st.tempFiles.filter(t => t.role === 'marker-temp');
      const olds = st.tempFiles.filter(t => t.role === 'old');
      const deleteTemps = () => addTempCleanup(b, st, 'Remove stale Tutor temp artifact after repair');
      if (markerTemps.length) {
        const parsed = markerTemps.map(t => ({t, obj: validateTempMarker(t.abs, st.backup)}));
        if (parsed.some(p => !p.obj)) { b.block('INTERRUPTED_APPLY_MANUAL', 'config', rel, 'Interrupted marker was found but could not be validated; inspect manually.'); continue; }
        if (new Set(parsed.map(p => JSON.stringify(p.obj))).size > 1) { b.block('INTERRUPTED_APPLY_MANUAL', 'config', rel, 'Multiple conflicting temporary markers were found; inspect manually.'); continue; }
        const mt = parsed[0].obj;
        const backupOk = st.backupPresent && st.backupBytes;
        if (st.targetPresent && st.targetText !== null && st.targetSha === mt.appliedSha256) {
          if (mt.hadOriginal) {
            if (!backupOk) { b.block('BACKUP_MISSING', 'config', rel, 'Interrupted apply cannot be reverted because the backup is missing.'); continue; }
            addTargetChange(b, st, st.backupBytes, 'Revert client config after interrupted apply');
            addBackupChange(b, st, null, 'Remove rollback backup after interrupted apply');
            deleteTemps();
          } else {
            addTargetChange(b, st, null, 'Remove created client config after interrupted apply');
            if (st.backupPresent) addBackupChange(b, st, null, 'Remove rollback backup after interrupted apply');
            deleteTemps();
          }
        } else if (!st.targetPresent) {
          if (mt.hadOriginal) {
            if (olds.length === 1) {
              const stOld = safeLstat(olds[0].abs);
              if (!stOld || stOld.isSymbolicLink() || !stOld.isFile() || stOld.size > MAX_TEMP_BYTES) { b.block('INTERRUPTED_APPLY_MANUAL', 'config', rel, 'Interrupted config artifact is not a safe file.'); continue; }
              addTargetChange(b, st, fs.readFileSync(olds[0].abs), 'Restore previous client config after interrupted atomic write');
              if (st.backupPresent) addBackupChange(b, st, null, 'Remove stale rollback backup after interrupted apply');
              deleteTemps();
            } else if (olds.length > 1) {
              b.block('INTERRUPTED_APPLY_MANUAL', 'config', rel, 'Multiple interrupted config artifacts were found; inspect manually.');
            } else if (backupOk) {
              addTargetChange(b, st, st.backupBytes, 'Restore client config after interrupted apply');
              addBackupChange(b, st, null, 'Remove rollback backup after interrupted apply');
              deleteTemps();
            } else b.block('BACKUP_MISSING', 'config', rel, 'Interrupted apply left no config and no usable backup.');
          } else {
            if (st.backupPresent) addBackupChange(b, st, null, 'Remove stale rollback backup after interrupted apply');
            deleteTemps();
          }
        } else {
          if (mt.hadOriginal && backupOk && st.targetSha === sha256(st.backupBytes)) {
            addBackupChange(b, st, null, 'Remove stale rollback backup after interrupted apply');
            deleteTemps();
          } else {
            b.block('INTERRUPTED_APPLY_MANUAL', 'config', rel, 'Interrupted apply state has user or ambiguous content; inspect and merge manually.');
          }
        }
      } else {
        if (!st.targetPresent && olds.length === 1) {
          const stOld = safeLstat(olds[0].abs);
          if (!stOld || stOld.isSymbolicLink() || !stOld.isFile() || stOld.size > MAX_TEMP_BYTES) { b.block('TEMPORARY_ARTIFACTS_MANUAL', 'config', rel, 'Interrupted config artifact is not a safe file.'); continue; }
          addTargetChange(b, st, fs.readFileSync(olds[0].abs), 'Restore client config from interrupted atomic write');
          deleteTemps();
        } else if (!st.targetPresent && olds.length > 1) {
          b.block('TEMPORARY_ARTIFACTS_MANUAL', 'config', rel, 'Multiple interrupted config artifacts were found; inspect manually.');
        } else {
          deleteTemps();
        }
      }
      continue;
    }
    if (st.state === 'modified-after-apply') b.warn('LOCAL_CHANGES', 'config', rel, 'Client config changed after Tutor apply; repair left it untouched.');
    else if (st.state === 'marker-invalid') b.warn('MARKER_INVALID', 'config', rel, 'Tutor rollback marker is invalid; inspect manually.');
    else if (st.state === 'missing-target-backup-missing') b.warn('BACKUP_MISSING', 'config', rel, 'Tutor-managed config and backup are missing; inspect manually.');
    else if (st.state === 'unsafe-target') b.block('UNSAFE_TARGET', 'config', rel, 'Client config target is not a safe regular file.');
    else if (st.state === 'oversized') b.block('CONFIG_TOO_LARGE', 'config', rel, 'Client config exceeds the safe size limit.');
    else if (st.state === 'present-invalid') b.warn('CONFIG_INVALID', 'config', rel, 'Client config could not be parsed; left untouched.');
  }
}
function planRepairProject(b, roots, opts, nowIso) {
  if (!roots.project) return;
  const manifest = loadManifest(roots.project);
  if (blockManifestBase(b, manifest)) return;
  const pub = projectReportInternal(roots.project).pub;
  const archiveOpt = validateArchiveOption(b, opts);
  const cur = pub.manifest.current;
  const rawDep = manifest.doc.dependencies ? manifest.doc.dependencies[PACKAGE_NAME] : undefined;
  const refInfo = cur.present && cur.sourceKind === 'file' ? resolveFileReference(rawDep, roots.project, manifest.file) : null;
  const desiredAbs = archiveOpt ? path.resolve(archiveOpt.abs) : null;
  if (archiveOpt) {
    const sameRef = Boolean(cur.present && cur.sourceKind === 'file' && refInfo && refInfo.archiveExists && path.resolve(refInfo.archiveAbs) === desiredAbs);
    if (!sameRef) planManifestChange(b, roots.project, manifest, {desiredArchiveAbs: desiredAbs, summary: 'Repair package archive reference'});
  } else if (!cur.present) {
    b.block('PACKAGE_NOT_INSTALLED', 'project', 'Packages/manifest.json', 'Tutor package is not installed; supply --archive to configure/repair the local archive reference.');
  } else if (cur.sourceKind !== 'file') {
    b.block('PACKAGE_SOURCE_NOT_LOCAL_FILE', 'project', 'Packages/manifest.json', 'Package source is not a local file archive; supply --archive to repair it.');
  } else if (!cur.archive || !cur.archive.exists) {
    b.block('ARCHIVE_MISSING', 'project', 'Packages/manifest.json', 'Referenced package archive is missing; supply --archive with the current archive.');
  } else if (!cur.archive.valid) {
    b.block('ARCHIVE_INVALID', 'project', 'Packages/manifest.json', 'Referenced package archive is invalid; supply --archive with a valid archive.');
  }
  if (pub.lockfile.needsResolve) {
    b.warn('LOCKFILE_NEEDS_RESOLVE', 'project', 'Packages/packages-lock.json', pub.lockfile.reasons.join(' ') || 'Unity Package Manager resolve is required.');
    b.followUp(LOCKFILE_FOLLOWUP);
  }
  if (pub.manifest.legacyKeys.length) b.warn('LEGACY_PACKAGE_PRESENT', 'project', 'Packages/manifest.json', 'Legacy Tutor package entries remain; run migrate to remove them.');
}

// ---- migrate ----
function planMigrateProject(b, roots, opts) {
  if (!roots.project) return;
  const manifest = loadManifest(roots.project);
  if (blockManifestBase(b, manifest)) return;
  const pub = projectReportInternal(roots.project).pub;
  const archiveOpt = validateArchiveOption(b, opts);
  if (opts.archive && !archiveOpt) return;
  const cur = pub.manifest.current;
  const legacyKeys = pub.manifest.legacyKeys;
  const rawDep = manifest.doc.dependencies ? manifest.doc.dependencies[PACKAGE_NAME] : undefined;
  if (archiveOpt) {
    const desiredAbs = path.resolve(archiveOpt.abs);
    const refInfo = cur.present && cur.sourceKind === 'file' ? resolveFileReference(rawDep, roots.project, manifest.file) : null;
    const sameRef = Boolean(cur.present && cur.sourceKind === 'file' && refInfo && refInfo.archiveExists && path.resolve(refInfo.archiveAbs) === desiredAbs);
    if (!sameRef || legacyKeys.length) {
      planManifestChange(b, roots.project, manifest, {desiredArchiveAbs: desiredAbs, removeLegacy: true, summary: 'Migrate package archive reference and remove legacy keys'});
    }
  } else if (!cur.present) {
    b.block('PACKAGE_NOT_INSTALLED', 'project', 'Packages/manifest.json', 'Tutor package is not installed; supply --archive to configure the local archive reference.');
  } else if (cur.sourceKind !== 'file') {
    b.block('PACKAGE_SOURCE_NOT_LOCAL_FILE', 'project', 'Packages/manifest.json', 'Package source is not a local file archive; supply --archive to replace it.');
  } else if (!cur.archive || !cur.archive.exists) {
    b.block('ARCHIVE_MISSING', 'project', 'Packages/manifest.json', 'Referenced package archive is missing; supply --archive with the new archive.');
  } else if (!cur.archive.valid) {
    b.block('ARCHIVE_INVALID', 'project', 'Packages/manifest.json', 'Referenced package archive is invalid; supply --archive with a valid archive.');
  } else if (legacyKeys.length) {
    planManifestChange(b, roots.project, manifest, {removeLegacy: true, summary: 'Remove legacy Tutor package entries'});
  }
  if (pub.lockfile.needsResolve) {
    b.warn('LOCKFILE_NEEDS_RESOLVE', 'project', 'Packages/packages-lock.json', pub.lockfile.reasons.join(' ') || 'Unity Package Manager resolve is required.');
    b.followUp(LOCKFILE_FOLLOWUP);
  }
}
function planMigrateClients(b, roots, opts, nowIso) {
  if (!roots.configRoot) return;
  let desired = null;
  if (opts.mcpScript) {
    const s = path.resolve(String(opts.mcpScript));
    const st = safeLstat(s);
    if (!st || st.isSymbolicLink() || !st.isFile() || path.basename(s).toLowerCase() !== 'tutor-mcp.mjs') {
      b.block('MCP_SCRIPT_INVALID', 'config', path.basename(s), '--mcp-script must be an existing regular tutor-mcp.mjs file.');
    } else desired = {script: s, project: roots.project || null};
  } else if (roots.project) desired = {script: null, project: roots.project};
  else {
    b.block('MIGRATION_TARGET_REQUIRED', 'config', null, 'Client migration needs --project and/or an existing --mcp-script.');
    return;
  }
  if (!desired) return;
  for (const client of selectClients(roots, opts, true)) {
    const st = loadClientState(client, roots.configRoot);
    const rel = st.relativePath;
    if (st.state === 'managed-current') {
      let newText;
      try { newText = migrateClientText(st, desired); }
      catch (err) {
        if (err instanceof MaintenanceError) { b.block(err.code, 'config', rel, err.message); continue; }
        throw err;
      }
      if (newText === st.targetText) continue;
      addTargetChange(b, st, Buffer.from(newText, 'utf8'), 'Migrate managed Tutor launch entry');
      const markerText = markerUpdateText(st.targetText, st.markerObj, newText, nowIso);
      addMarkerChange(b, st, Buffer.from(markerText, 'utf8'), 'Refresh Tutor rollback marker hash');
    } else if (st.state === 'modified-after-apply') {
      b.block('LOCAL_CHANGES', 'config', rel, 'Client config changed after Tutor apply; migrate would overwrite local changes. Inspect and merge manually.');
    } else if (st.state === 'unmanaged-configured' || st.state === 'unmanaged-invalid-entry') {
      b.block('UNMANAGED_CLIENT_ENTRY', 'config', rel, 'Tutor entry has no rollback marker; edit this client config manually.');
    } else if (st.state === 'missing-target-backup-present' || st.state === 'missing-target-backup-missing' || st.state === 'stale-created-marker') {
      b.block('INTERRUPTED_STATE', 'config', rel, 'Client config needs repair before migration; run repair first.');
    } else if (st.state === 'marker-invalid') b.block('MARKER_INVALID', 'config', rel, 'Tutor rollback marker is invalid; manual inspection required.');
    else if (st.state === 'marker-missing-hash') b.block('MARKER_MISSING_HASH', 'config', rel, 'Tutor rollback marker lacks an applied hash; manual inspection required.');
    else if (st.state === 'unsafe-target') b.block('UNSAFE_TARGET', 'config', rel, 'Client config target is not a safe regular file.');
    else if (st.state === 'oversized') b.block('CONFIG_TOO_LARGE', 'config', rel, 'Client config exceeds the safe size limit.');
    else if (st.state === 'present-invalid') b.block('CONFIG_INVALID', 'config', rel, 'Client config could not be parsed; manual inspection required.');
    if (st.backupUnsafe) b.block('BACKUP_UNSAFE', 'config', rel, 'Tutor backup file is not a safe regular file.');
  }
}

// ---- uninstall ----
function planUninstallProject(b, roots, opts) {
  if (!roots.project || opts.keepPackage) return;
  const manifest = loadManifest(roots.project);
  if (blockManifestBase(b, manifest)) return;
  const pub = projectReportInternal(roots.project).pub;
  if (pub.manifest.current.present || pub.manifest.legacyKeys.length) {
    planManifestChange(b, roots.project, manifest, {removePackage: true, summary: 'Remove Tutor package dependencies from manifest'});
  }
  if (pub.lockfile.needsResolve || pub.manifest.current.present) {
    b.warn('LOCKFILE_NEEDS_RESOLVE', 'project', 'Packages/packages-lock.json', pub.lockfile.reasons.join(' ') || LOCKFILE_FOLLOWUP);
    b.followUp(LOCKFILE_FOLLOWUP);
  }
}
function planUninstallClients(b, roots, opts, nowIso) {
  if (!roots.configRoot) return;
  for (const client of selectClients(roots, opts, true)) {
    const st = loadClientState(client, roots.configRoot);
    const rel = st.relativePath;
    if (st.state === 'absent' || st.state === 'present-no-tutor-entry') continue;
    if (st.state === 'managed-current') {
      if (st.backupUnsafe) { b.block('BACKUP_UNSAFE', 'config', rel, 'Tutor rollback backup is not a safe regular file.'); continue; }
      if (st.markerObj.hadOriginal) {
        if (!st.backupPresent || !st.backupBytes) { b.block('BACKUP_MISSING', 'config', rel, 'Original client config backup is missing; restore manually.'); continue; }
        addTargetChange(b, st, st.backupBytes, 'Restore pre-Tutor client config from backup');
        addBackupChange(b, st, null, 'Remove Tutor rollback backup');
        addMarkerChange(b, st, null, 'Remove Tutor rollback marker');
      } else {
        addTargetChange(b, st, null, 'Remove Tutor-created client config');
        if (st.backupPresent) addBackupChange(b, st, null, 'Remove Tutor rollback backup');
        addMarkerChange(b, st, null, 'Remove Tutor rollback marker');
      }
      addTempCleanup(b, st, 'Remove stale Tutor temp artifact');
    } else if (st.state === 'stale-created-marker') {
      if (st.backupUnsafe) { b.block('BACKUP_UNSAFE', 'config', rel, 'Tutor rollback backup is not a safe regular file.'); continue; }
      addMarkerChange(b, st, null, 'Remove stale Tutor rollback marker');
      if (st.backupPresent) addBackupChange(b, st, null, 'Remove stale Tutor rollback backup');
      addTempCleanup(b, st, 'Remove stale Tutor temp artifact');
    } else if (st.state === 'modified-after-apply') {
      b.block('LOCAL_CHANGES', 'config', rel, 'Client config changed after Tutor apply; uninstall would overwrite local changes. Inspect and remove the Tutor entry manually.');
    } else if (st.state === 'unmanaged-configured' || st.state === 'unmanaged-invalid-entry') {
      b.block('UNMANAGED_CLIENT_ENTRY', 'config', rel, 'Tutor entry has no rollback marker; remove this client config entry manually.');
    } else if (st.state === 'missing-target-backup-present' || st.state === 'missing-target-backup-missing' || st.state === 'stale-created-marker') {
      b.block('INTERRUPTED_STATE', 'config', rel, 'Client config needs repair before uninstall; run repair first.');
    } else if (st.state === 'marker-invalid') b.block('MARKER_INVALID', 'config', rel, 'Tutor rollback marker is invalid; manual inspection required.');
    else if (st.state === 'marker-missing-hash') b.block('MARKER_MISSING_HASH', 'config', rel, 'Tutor rollback marker lacks an applied hash; manual inspection required.');
    else if (st.state === 'unsafe-target') b.block('UNSAFE_TARGET', 'config', rel, 'Client config target is not a safe regular file.');
    else if (st.state === 'oversized') b.block('CONFIG_TOO_LARGE', 'config', rel, 'Client config exceeds the safe size limit.');
    else if (st.state === 'present-invalid') b.block('CONFIG_INVALID', 'config', rel, 'Client config could not be parsed; manual inspection required.');
    if (st.backupUnsafe) b.block('BACKUP_UNSAFE', 'config', rel, 'Tutor backup file is not a safe regular file.');
  }
}



// ---- command execution, results and CLI ----
function attachReport(b, roots, opts) {
  const report = {project: null, clients: [], archive: null, findings: [],
    policy: {userDataPreserved: true, trustContentRead: false, archivesPreserved: true, lockfileNotEdited: true}};
  if (roots.project) {
    const pub = projectReportInternal(roots.project).pub;
    report.project = pub;
    report.findings.push(...manifestFindings(pub));
  }
  for (const client of selectClients(roots, opts, false)) {
    const st = loadClientState(client, roots.configRoot);
    report.clients.push(publicClientReport(st));
    report.findings.push(...clientFindings(st));
  }
  if (opts.archive) report.archive = inspectArchiveFile(path.resolve(String(opts.archive)));
  b.report = report;
}
function mutationResult(b, opts, cmd, journalId, applied, extra) {
  const hasBlockers = b.blockers.length > 0;
  const planned = b.changes.length;
  const result = {
    schema: SCHEMA, operation: cmd, dryRun: !opts.approved, approved: Boolean(opts.approved), applied: Boolean(applied),
    ok: !hasBlockers, noChanges: planned === 0 && !hasBlockers,
    canApply: planned > 0 && !hasBlockers, requiresApproval: planned > 0 && !hasBlockers && !opts.approved,
    actions: b.actions, blockers: b.blockers, warnings: b.warnings, followUps: b.followUps, report: b.report || null
  };
  if (journalId) result.journalId = journalId;
  if (planned > 0) result[applied ? 'changedCount' : 'plannedChangeCount'] = planned;
  if (extra) Object.assign(result, extra);
  return result;
}
function finishMutation(b, opts, roots, backupRoot, cmd, now, extra) {
  const hasBlockers = b.blockers.length > 0;
  let journalId = null, applied = false;
  if (b.changes.length > 0 && opts.approved && !hasBlockers) {
    const j = applyJournal(opts, roots, backupRoot, cmd, b.changes, now);
    journalId = j.journalId;
    applied = true;
  }
  return mutationResult(b, opts, cmd, journalId, applied, extra);
}
function requireProjectForArchive(roots, opts) {
  if (opts.archive && !roots.project) throw new MaintenanceError('PROJECT_REQUIRED', '--archive requires an explicit --project.');
  if (opts.mcpScript && !roots.configRoot) throw new MaintenanceError('CONFIG_ROOT_REQUIRED', '--mcp-script requires an explicit --config-root.');
}
function cmdRepair(opts) {
  const roots = resolveRoots(opts, true);
  const backupRoot = resolveBackupRoot(opts, roots);
  validateBackupRoot(backupRoot, roots);
  requireProjectForArchive(roots, opts);
  const now = new Date(), nowIso = now.toISOString();
  const b = makeBuilder('repair');
  attachReport(b, roots, opts);
  planRepairProject(b, roots, opts, nowIso);
  planRepairClients(b, roots, opts, nowIso);
  return finishMutation(b, opts, roots, backupRoot, 'repair', now);
}
function cmdMigrate(opts) {
  const roots = resolveRoots(opts, true);
  const backupRoot = resolveBackupRoot(opts, roots);
  validateBackupRoot(backupRoot, roots);
  requireProjectForArchive(roots, opts);
  const now = new Date(), nowIso = now.toISOString();
  const b = makeBuilder('migrate');
  attachReport(b, roots, opts);
  planMigrateProject(b, roots, opts);
  planMigrateClients(b, roots, opts, nowIso);
  return finishMutation(b, opts, roots, backupRoot, 'migrate', now);
}
function cmdUninstall(opts) {
  const roots = resolveRoots(opts, true);
  const backupRoot = resolveBackupRoot(opts, roots);
  validateBackupRoot(backupRoot, roots);
  if (opts.archive) throw new MaintenanceError('BAD_ARGUMENTS', '--archive is not used by uninstall.');
  if (opts.mcpScript) throw new MaintenanceError('BAD_ARGUMENTS', '--mcp-script is not used by uninstall.');
  const now = new Date(), nowIso = now.toISOString();
  const b = makeBuilder('uninstall');
  attachReport(b, roots, opts);
  planUninstallProject(b, roots, opts);
  planUninstallClients(b, roots, opts, nowIso);
  return finishMutation(b, opts, roots, backupRoot, 'uninstall', now);
}
function cmdRollback(opts) {
  if (!opts.journal) throw new MaintenanceError('JOURNAL_REQUIRED', 'Provide --journal <id> for rollback.');
  const roots = resolveRoots(opts, false);
  const backupRoot = resolveBackupRoot(opts, roots);
  if (!backupRoot) throw new MaintenanceError('BACKUP_ROOT_REQUIRED', 'Provide --backup-root or a root to locate journals.');
  validateBackupRoot(backupRoot, roots);
  const js = loadJournal(backupRoot, opts.journal);
  const b = makeBuilder('rollback');
  b.report = {journalId: js.journal.id, journalOperation: js.journal.operation, journalStatus: js.journal.status, entryCount: js.journal.entries.length};
  const plan = planRollback(b, js);
  const hasBlockers = b.blockers.length > 0;
  if (plan.alreadyRolledBack) {
    return mutationResult(b, opts, 'rollback', js.journal.id, false, {alreadyRolledBack: true, noChanges: true, canApply: false, requiresApproval: false});
  }
  let applied = false;
  if (opts.approved && !hasBlockers && plan.restore.length > 0) {
    try { applyRestoreList(plan.restore); }
    catch { throw new MaintenanceError('ROLLBACK_FAILED', 'Rollback could not be applied; inspect journal and files manually.'); }
    js.journal.status = 'rolled-back';
    js.journal.rolledBackUtc = new Date().toISOString();
    writeFileAtomic(path.join(js.dir, 'journal.json'), Buffer.from(JSON.stringify(js.journal, null, 2) + '\n', 'utf8'));
    applied = true;
  }
  const extra = {requiresApproval: !opts.approved && !hasBlockers && plan.restore.length > 0 && !plan.alreadyRolledBack,
    canApply: !hasBlockers && plan.restore.length > 0 && !plan.alreadyRolledBack};
  if (!applied && plan.restore.length > 0) { extra.plannedChangeCount = plan.restore.length; extra.noChanges = false; }
  if (applied) { extra.changedCount = plan.restore.length; extra.noChanges = false; }
  return mutationResult(b, opts, 'rollback', js.journal.id, applied, extra);
}
function cmdHistory(opts) {
  const roots = resolveRoots(opts, false);
  const backupRoot = resolveBackupRoot(opts, roots);
  if (!backupRoot) throw new MaintenanceError('BACKUP_ROOT_REQUIRED', 'Provide --backup-root or a root to locate journals.');
  validateBackupRoot(backupRoot, roots);
  const journals = [];
  let skipped = 0;
  const st = safeLstat(backupRoot);
  if (st) {
    if (st.isSymbolicLink() || !st.isDirectory()) throw new MaintenanceError('INVALID_BACKUP_ROOT', 'Backup root is not a safe directory.');
    for (const ent of fs.readdirSync(backupRoot, {withFileTypes: true})) {
      if (!ent.isDirectory() || !/^[A-Za-z0-9._-]+$/.test(ent.name) || ent.name.includes('..')) continue;
      try {
        const {journal} = loadJournal(backupRoot, ent.name);
        journals.push({journalId: journal.id, operation: journal.operation, status: journal.status,
          createdUtc: journal.createdUtc, appliedUtc: journal.appliedUtc || null, rolledBackUtc: journal.rolledBackUtc || null,
          entryCount: journal.entries.length});
      } catch { skipped++; }
    }
  }
  journals.sort((a, b) => String(b.createdUtc).localeCompare(String(a.createdUtc)));
  return {schema: SCHEMA, operation: 'history', readOnly: true, dryRun: true, approved: false, applied: false, ok: true,
    actions: [], blockers: [], warnings: [], followUps: [],
    report: {journalCount: journals.length, skippedInvalidJournals: skipped, journals}};
}
function renderHuman(result) {
  const lines = [];
  if (result.operation === 'inspect') {
    lines.push('Tutor Study installation inspection (read-only)');
    const p = result.report && result.report.project;
    if (p) lines.push('  project ' + p.rootName + ': package ' + (p.manifest.current.present ? 'present' : 'absent') + ', archive ' + (p.manifest.current.archive ? (p.manifest.current.archive.valid ? 'valid ' + (p.manifest.current.archive.version || '') : 'invalid') : 'none') + ', lock resolve ' + (p.lockfile.needsResolve ? 'needed' : 'ok') + ', legacy entries ' + p.manifest.legacyKeys.length + ', user data entries ' + (p.userData.files || 0));
    for (const c of (result.report && result.report.clients) || []) lines.push('  client ' + c.client + ': ' + c.state + (c.relativePath ? ' [' + c.relativePath + ']' : ''));
    for (const f of (result.report && result.report.findings) || []) lines.push('  ' + (f.severity === 'error' ? 'ERROR' : 'warning') + ' ' + f.code + ' ' + (f.scope === 'config' && f.client ? f.client + ':' : f.scope + ':') + (f.path || '') + ' - ' + f.message);
    return lines.join('\n');
  }
  if (result.operation === 'history') {
    const r = result.report || {};
    lines.push('Tutor Study maintenance journals: ' + (r.journalCount || 0));
    for (const j of r.journals || []) lines.push('  ' + j.journalId + ' ' + j.operation + ' ' + j.status + ' ' + j.createdUtc + ' entries=' + j.entryCount);
    return lines.join('\n');
  }
  const mode = result.applied ? 'applied' : result.dryRun ? 'dry-run' : 'no changes';
  lines.push('Tutor Study ' + result.operation + ' (' + mode + ')');
  if (result.alreadyRolledBack) lines.push('  Journal was already rolled back; no action taken.');
  for (const a of result.actions || []) lines.push('  ' + a.action + ' ' + a.scope + ':' + a.path + ' (' + a.bytesBefore + '->' + a.bytesAfter + ' bytes) ' + (a.summary || ''));
  for (const b of result.blockers || []) lines.push('  BLOCKED ' + b.code + ' ' + b.scope + ':' + (b.path || '') + ' - ' + b.message);
  for (const w of result.warnings || []) lines.push('  warning ' + w.code + ' ' + w.scope + ':' + (w.path || '') + ' - ' + w.message);
  for (const f of result.followUps || []) lines.push('  next: ' + f);
  if (result.journalId) lines.push('  journal: ' + result.journalId);
  if (result.requiresApproval) lines.push('  Dry-run only. Review the plan, then re-run with --approved to apply.');
  return lines.join('\n');
}
function run(argv) {
  try {
    const {cmd, opts} = parseCli(argv);
    if (opts.help || cmd === 'help' || !cmd) return {exitCode: 0, text: USAGE + '\n', result: null};
    let result;
    if (cmd === 'inspect') result = cmdInspect(opts);
    else if (cmd === 'repair') result = cmdRepair(opts);
    else if (cmd === 'migrate') result = cmdMigrate(opts);
    else if (cmd === 'uninstall') result = cmdUninstall(opts);
    else if (cmd === 'rollback') result = cmdRollback(opts);
    else if (cmd === 'history') result = cmdHistory(opts);
    else throw new MaintenanceError('UNKNOWN_OPERATION', 'Unknown operation: ' + cmd);
    const blocked = result.blockers && result.blockers.length > 0 && opts.approved && !result.alreadyRolledBack;
    const exitCode = blocked ? 2 : 0;
    const text = opts.json ? JSON.stringify(result) + '\n' : renderHuman(result) + '\n';
    return {exitCode, result, text};
  } catch (err) {
    const isKnown = err instanceof MaintenanceError;
    const code = isKnown ? err.code : 'INTERNAL_ERROR';
    const message = isKnown ? err.message : 'Unexpected maintenance failure.';
    const wantsJson = argv.includes('--json') || argv.some(a => typeof a === 'string' && a.startsWith('--json'));
    const errorObj = {schema: SCHEMA, operation: null, ok: false, error: {code, message}};
    const text = wantsJson ? JSON.stringify(errorObj) + '\n' : 'Error [' + code + ']: ' + message + '\n';
    return {exitCode: 1, text, result: errorObj, error: isKnown ? err : null};
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(fileURLToPath(import.meta.url))) {
  const out = run(process.argv.slice(2));
  if (out.text) process.stdout.write(out.text);
  process.exitCode = out.exitCode;
}
export {run};
