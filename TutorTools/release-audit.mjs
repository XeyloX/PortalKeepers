#!/usr/bin/env node
// Read-only audit of the private development release manifest and archives.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {gunzipSync} from 'node:zlib';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const failures = [];
const rows = [];
function fail(message) { failures.push(message); }
function need(condition, message) { if (!condition) fail(message); }
function versionParts(v) { return v.split('.').map(n => Number(n)); }
function versionAtLeast(v, min) {
  const a = versionParts(v), b = versionParts(min);
  for (let i = 0; i < Math.max(a.length, b.length); i++) {
    const d = (a[i] || 0) - (b[i] || 0);
    if (d) return d > 0;
  }
  return true;
}

function parseTar(gzipBytes) {
  const tar = gunzipSync(gzipBytes);
  const entries = new Map();
  let offset = 0;
  let zeros = 0;
  while (offset + 512 <= tar.length) {
    const header = tar.subarray(offset, offset + 512);
    if (header.every(b => b === 0)) { zeros++; offset += 512; if (zeros >= 2) break; continue; }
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
    const data = tar.subarray(offset, offset + size);
    if (type === '0' || type === '\0') entries.set(name, data);
    offset += Math.ceil(size / 512) * 512;
  }
  return entries;
}

const manifestPath = path.join(root, 'TutorTools', 'release-manifest.json');
let manifest;
try { manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8')); }
catch (e) { fail('manifest unreadable: ' + e.message); }
if (manifest) {
  need(manifest.schema === 'tutor-release-manifest-1', 'unexpected manifest schema');
  need(manifest.package === 'com.tutorstudy.editor', 'unexpected manifest package');
  need(manifest.channel === 'private-development', 'manifest channel must be private-development');
  need(manifest.publicRegistryPublished === false, 'manifest must remain unpublished');
  need(Array.isArray(manifest.releases) && manifest.releases.length > 0, 'manifest has no releases');
  const seen = new Set();
  let previousVersion = '';
  for (const rel of manifest.releases || []) {
    const label = rel.version || '<missing version>';
    need(/^\d+\.\d+\.\d+$/.test(rel.version || ''), label + ': invalid semver');
    need(!seen.has(rel.version), label + ': duplicate version');
    seen.add(rel.version);
    if (previousVersion) need(versionParts(rel.version).some((n, i) => n !== (versionParts(previousVersion)[i] || 0)
      ? n > (versionParts(previousVersion)[i] || 0) : false), label + ': releases not ascending');
    previousVersion = rel.version;
    need(/^[0-9a-f]{40}$/.test(rel.commit || ''), label + ': invalid commit hash');
    if (rel.commit) {
      const exists = spawnSync('git', ['cat-file', '-e', rel.commit + '^{commit}'], {cwd: root, encoding: 'utf8'});
      need(exists.status === 0, label + ': commit not found in repository');
      const reachable = spawnSync('git', ['merge-base', '--is-ancestor', rel.commit, 'HEAD'], {cwd: root, encoding: 'utf8'});
      need(reachable.status === 0, label + ': commit not reachable from HEAD');
    }
    const expectedArchive = 'TutorTools/Releases/com.tutorstudy.editor-' + rel.version + '.tgz';
    need(rel.archive === expectedArchive, label + ': unexpected archive path ' + rel.archive);
    const full = path.resolve(root, rel.archive || '');
    need(full.startsWith(path.resolve(root, 'TutorTools', 'Releases') + path.sep), label + ': archive path escapes Releases');
    if (!fs.existsSync(full)) { fail(label + ': archive missing ' + rel.archive); rows.push(label + ' MISSING'); continue; }
    const bytes = fs.readFileSync(full);
    const hash = crypto.createHash('sha256').update(bytes).digest('hex');
    need(bytes.length === rel.bytes, label + ': byte size mismatch (' + bytes.length + ' != ' + rel.bytes + ')');
    need(hash === rel.sha256, label + ': sha256 mismatch (' + hash + ' != ' + rel.sha256 + ')');
    let entries = null;
    try { entries = parseTar(bytes); }
    catch (e) { fail(label + ': archive unreadable: ' + e.message); }
    if (entries) {
      need(entries.size > 0 && entries.size <= 512, label + ': archive entry count out of bounds (' + entries.size + ')');
      let totalBytes = 0;
      for (const [name, data] of entries) {
        totalBytes += data.length;
        need(!name.startsWith('/') && !name.includes('\\') && !name.split('/').includes('..'),
          label + ': unsafe archive path ' + name);
        if (/\.(js|mjs|cjs|cs|json|md|asmdef|meta)$/i.test(name)) {
          const text = data.toString('utf8');
          need(!/-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----/.test(text), label + ': private key material in ' + name);
          need(!/\bAKIA[0-9A-Z]{16}\b/.test(text), label + ': AWS access key shape in ' + name);
          need(!/\bgh[pousr]_[A-Za-z0-9]{36,}\b/.test(text), label + ': GitHub token shape in ' + name);
          need(!/trustKey\s*[:=]\s*['"][0-9a-f]{48,}['"]/i.test(text), label + ': hard-coded trust key shape in ' + name);
        }
      }
      need(totalBytes <= 6 * 1024 * 1024, label + ': archive uncompressed size exceeds 6 MiB');
      const pkgData = entries.get('package/package.json');
      need(!!pkgData, label + ': package/package.json missing');
      if (pkgData) {
        try {
          const pkg = JSON.parse(pkgData.toString('utf8'));
          need(pkg.name === 'com.tutorstudy.editor', label + ': package name mismatch');
          need(pkg.version === rel.version, label + ': package version mismatch (' + pkg.version + ')');
        } catch (e) { fail(label + ': package.json invalid: ' + e.message); }
      }
      need(entries.has('package/README.md'), label + ': README.md missing');
      const layered = [
        ['1.6.0', 'package/Editor/TutorInspection.cs'],
        ['1.6.1', 'package/Editor/TutorEvidence.cs'],
        ['1.6.3', 'package/Editor/TutorProjectInspection.cs'],
        ['1.6.4', 'package/Editor/TutorPerformanceInspection.cs'],
        ['1.6.5', 'package/Editor/TutorEditorInspection.cs'],
        ['1.6.6', 'package/Editor/TutorSubsystemInspection.cs'],
        ['1.7.0', 'package/Editor/TutorTeaching.cs'],
        ['1.8.0', 'package/Tools/tutor-mcp.mjs'],
        ['1.12.0', 'package/Editor/TutorEnvironment.cs'],
        ['1.14.0', 'package/Editor/TutorContext.cs'],
        ['1.15.0', 'package/Editor/TutorAdaptiveTeaching.cs'],
        ['1.16.0', 'package/Editor/TutorLearningPanel.cs'],
        ['1.17.0', 'package/Editor/TutorCodeAnalysis.cs'],
        ['1.18.0', 'package/Editor/TutorGameplayVerification.cs'],
        ['1.19.0', 'package/Editor/TutorAdapterHub.cs'],
        ['1.20.0', 'package/Editor/TutorVisualEvidence.cs'],
        ['1.21.0', 'package/Editor/TutorCollaborationLearning.cs'],
        ['1.22.0', 'package/Editor/TutorLessonSharing.cs'],
    ['1.23.0', 'package/Editor/TutorMasteryAssessment.cs'],
        ['1.24.0', 'package/Editor/TutorControlledEditing.cs'],
      ['1.25.0', 'package/Editor/TutorCompatibility.cs'],
        ['1.27.0', 'package/Editor/TutorSecurityPrivacy.cs'],
        ['1.28.0', 'package/Editor/TutorDistribution.cs'],
        ['1.30.0', 'package/Editor/TutorCodeAnalysis.cs'],
        ['1.29.0', 'package/Editor/TutorAcceptanceMatrix.cs'],
        ['1.32.0', 'package/Editor/TutorAttemptLedger.cs']
      ];
      for (const [minVersion, file] of layered)
        if (versionAtLeast(rel.version, minVersion)) need(entries.has(file), label + ': expected packaged file ' + file);
      rows.push(label + ' OK ' + bytes.length + ' bytes ' + entries.size + ' files ' + hash.slice(0, 12));
    } else rows.push(label + ' ERROR');
  }
  const currentSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
  const currentVersion = (currentSource.match(/version:\s*'([^']+)'/) || [])[1];
  const mcpSource = fs.readFileSync(path.join(root, 'TutorTools', 'tutor-mcp.mjs'), 'utf8');
  const mcpVersion = (mcpSource.match(/const VERSION = '([^']+)'/) || [])[1];
  need(!!currentVersion, 'cannot read current package.mjs version');
  need(currentVersion === mcpVersion, 'package.mjs and tutor-mcp.mjs versions differ (' + currentVersion + ' != ' + mcpVersion + ')');
  const currentInManifest = (manifest.releases || []).some(r => r.version === currentVersion);
  need(currentInManifest, 'current version ' + currentVersion + ' is not in release manifest');
}
for (const doc of ['tutor-mcp.md', 'tutor-protocol.md', 'tutor-units-semantics.md', 'tutor-compatibility.md',
  'tutor-known-limitations.md', 'tutor-release-checklist.md', 'tutor-environment.md', 'tutor-connectivity.md', 'tutor-context.md', 'tutor-adaptive-teaching.md', 'tutor-learning-ui.md', 'tutor-code-analysis.md', 'tutor-gameplay-verification.md', 'tutor-visual-capture.md', 'tutor-adapters.md', 'tutor-visual-evidence.md', 'tutor-collab-learning.md', 'tutor-lesson-sharing.md', 'tutor-mastery-assessment.md', 'tutor-controlled-editing.md', 'tutor-compatibility-architecture.md', 'tutor-compatibility-harness.md', 'tutor-performance-context.md', 'tutor-security-recovery.md', 'tutor-distribution.md', 'tutor-acceptance-matrix.md', 'tutor-remediation-checklist.md', 'tutor-attempt-history.md', 'tutor-lesson-packs.md', 'tutor-mcp-playmode-acceptance.md', 'tutor-physical-observation-procedure.md', 'tutor-uninstall-independence.md', 'tutor-project-intelligence.md', 'tutor-primitive-identity.md', 'tutor-teaching-guide.md', 'tutor-lesson-evidence.md'])
  need(fs.existsSync(path.join(root, 'docs', doc)), 'missing documentation: docs/' + doc);

for (const row of rows) console.log(row);
if (failures.length) {
  for (const f of failures) console.error('RELEASE_AUDIT_FAIL ' + f);
  console.error('Release audit failed with ' + failures.length + ' issue(s).');
  process.exit(1);
}
console.log('Release audit passed: ' + manifest.releases.length + ' private development archives verified; no public publication.');
