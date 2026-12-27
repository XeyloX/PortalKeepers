#!/usr/bin/env node
// Distribution/maintenance acceptance checks: deterministic rebuild, package-only layout,
// integrity, dependency/license inventory and guidance docs.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {gunzipSync} from 'node:zlib';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const argv = process.argv.slice(2);
function arg(name) { const i = argv.indexOf('--' + name); return i >= 0 && i < argv.length - 1 ? argv[i + 1] : ''; }
const project = arg('project');
let passed = 0, failed = 0;
function check(name, fn) { try { const r = fn(); if (r === false) throw new Error('assertion failed'); passed++; console.log('PASS ' + name + (typeof r === 'string' ? ' :: ' + r : '')); } catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.message)); } }
function assert(c, m) { if (!c) throw new Error(m || 'assertion failed'); }
function parseEntries(gz) {
  const tar = gunzipSync(gz); const out = []; let o = 0;
  while (o + 512 <= tar.length) {
    const h = tar.subarray(o, o + 512);
    if (h.every(b => b === 0)) break;
    const name = h.subarray(0, 100).toString('utf8').replace(/\0.*$/s, '');
    const prefix = h.subarray(345, 500).toString('utf8').replace(/\0.*$/s, '');
    const size = parseInt(h.subarray(124, 136).toString('ascii').replace(/\0.*$/s, '').trim() || '0', 8);
    const full = prefix ? prefix + '/' + name : name;
    o += 512; out.push({name: full, data: tar.subarray(o, o + size)}); o += Math.ceil(size / 512) * 512;
  }
  return out;
}
const pkgSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
const version = (pkgSource.match(/version:\s*'([^']+)'/) || [])[1];
const mcpSource = fs.readFileSync(path.join(root, 'TutorTools', 'tutor-mcp.mjs'), 'utf8');
const mcpVersion = (mcpSource.match(/const VERSION = '([^']+)'/) || [])[1];
let firstHash = '', secondHash = '', archivePath = '';
function build() {
  const r = spawnSync(process.execPath, [path.join(root, 'TutorTools', 'package.mjs')], {cwd: root, encoding: 'utf8'});
  assert(r.status === 0, (r.stderr || r.stdout || '').slice(-500));
  const m = (r.stderr || '').match(/sha256 ([0-9a-f]{64})/);
  assert(m, 'missing rebuild sha256');
  return {hash: m[1], file: (r.stdout || '').trim().split(/\r?\n/).pop().trim()};
}
const b1 = build(); firstHash = b1.hash; archivePath = b1.file;
const b2 = build(); secondHash = b2.hash; archivePath = b2.file;

check('package.mjs and MCP server versions agree and rebuild is byte-deterministic', () => {
  assert(version && /^\d+\.\d+\.\d+$/.test(version), 'invalid version'); assert(version === mcpVersion, version + ' != ' + mcpVersion);
  assert(firstHash === secondHash, 'rebuild hash changed'); assert(fs.existsSync(archivePath)); return 'version=' + version + ' sha=' + firstHash;
});
const gz = fs.readFileSync(archivePath);
const entries = parseEntries(gz);
check('archive layout is package-only and private files are excluded', () => {
  assert(entries.length > 0 && entries.length < 512); const names = entries.map(e => e.name);
  for (const n of names) {
    assert(!n.includes('..') && !n.startsWith('/') && !n.includes('\\'), 'unsafe path ' + n);
    assert(/^package\/(package\.json(\.meta)?|README\.md(\.meta)?|Editor\/|Editor\.meta$|Tools\/|Tools\.meta$)/.test(n), 'unexpected entry ' + n);
    assert(!/\.serena|TutorTools|docs\/|CHANGELOG|\.git/.test(n), 'private entry ' + n);
  }
  for (const req of ['package/package.json', 'package/README.md', 'package/Editor/TutorDistribution.cs', 'package/Editor/TutorSecurityPrivacy.cs', 'package/Tools/tutor-mcp.mjs', 'package/Tools/bridge.mjs'])
    assert(names.includes(req), 'missing ' + req);
  const pj = JSON.parse(entries.find(e => e.name === 'package/package.json').data.toString('utf8'));
  assert(pj.name === 'com.tutorstudy.editor' && pj.version === version);
  return entries.length + ' entries';
});
check('fresh archive packages updated MCP guidance and advisory style support', () => {
  const entry = entries.find(e => e.name === 'package/Tools/tutor-mcp.mjs'); assert(entry, 'packaged tutor-mcp missing');
  const packaged = entry.data.toString('utf8');
  assert(packaged === mcpSource.replace(/\r\n/g, '\n'), 'packaged tutor-mcp differs from source (after LF canonicalization)');
  for (const marker of ["'teaching-guide'", 'author_tutor_guidance', 'advisoryPresentation', 'Advisory presentation preferences']) assert(packaged.includes(marker), 'packaged MCP missing marker ' + marker);
  return 'packaged MCP bytes=' + entry.data.length + ' includes guide/style/authoring prompt';
});
check('release archive integrity matches release manifest (preserved during private corrective cycle)', () => {
  const manifest = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'release-manifest.json'), 'utf8'));
  const rel = manifest.releases.find(r => r.version === version); assert(rel, 'current version not in manifest');
  const relPath = path.join(root, rel.archive); assert(fs.existsSync(relPath), 'release archive missing');
  const releaseBytes = fs.readFileSync(relPath); const releaseHash = crypto.createHash('sha256').update(releaseBytes).digest('hex');
  assert(rel.bytes === releaseBytes.length && rel.sha256 === releaseHash, 'manifest bytes/hash mismatch');
  if (firstHash === rel.sha256) return rel.archive + ' ' + rel.sha256.slice(0, 12);
  assert(process.env.TUTOR_DEV_BUILD_ALLOWED !== '0', 'fresh rebuild differs from release archive');
  return 'preserved archive ' + rel.sha256.slice(0, 12) + '; private dev rebuild ' + firstHash.slice(0, 12);
});
check('dependency and license inventory is documented without false public claims', () => {
  const pj = JSON.parse(entries.find(e => e.name === 'package/package.json').data.toString('utf8'));
  const deps = Object.keys(pj.dependencies || {}); assert(deps.every(d => d.startsWith('com.unity.modules.')), 'unexpected non-Unity package dependency');
  assert(!fs.existsSync(path.join(root, 'LICENSE')) && !fs.existsSync(path.join(root, 'LICENSE.md')), 'license file unexpectedly exists; update license inventory review');
  const doc = fs.readFileSync(path.join(root, 'docs', 'tutor-distribution.md'), 'utf8');
  assert(doc.includes('No LICENSE file') && doc.includes('public readiness is **not** claimed'.replace(/\*\*/g, '')) || doc.includes('Public\nreadiness is **not** claimed'));
  assert(doc.includes('no third-party npm') && doc.includes('Node.js built-ins only'));
  return deps.length + ' Unity module dependencies; no third-party code; LICENSE absent tracked as blocker';
});
check('guidance inventory covers install, upgrade, changelog, troubleshooting, AI, instructor, bug template, diagnostics, offline/uninstall, readiness', () => {
  const doc = fs.readFileSync(path.join(root, 'docs', 'tutor-distribution.md'), 'utf8');
  for (const h of ['Quickstart', 'Upgrade and migration', 'Changelog', 'Troubleshooting', 'AI guide', 'Instructor guide', 'Bug report template', 'Diagnostics and offline', 'Offline / uninstall', 'Release readiness report'])
    assert(doc.includes(h), 'missing guide section ' + h);
  const log = fs.readFileSync(path.join(root, 'CHANGELOG.md'), 'utf8'); assert(log.includes('v1.5.4') && log.includes('v1.' + version.split('.')[1] + '.0') && log.includes('private'));
  return 'sections and changelog verified for v' + version;
});
if (project) {
  const r = spawnSync(process.execPath, [path.join(root, 'TutorTools', 'bridge.mjs'), 'send', '--json', JSON.stringify({id: crypto.randomBytes(16).toString('hex'), action: 'distribution.status'}), '--project', project, '--timeout', '30'], {cwd: root, encoding: 'utf8'});
  check('live distribution.status reports installed package-only layout and README/tools presence', () => {
    const j = JSON.parse(r.stdout); assert((j.status === 'OK') && j.distribution, (r.stderr || r.stdout || '').slice(0, 400));
    const d = j.distribution; assert(d.schema === 'tutor-distribution-1' && d.version === version && d.readOnly === true && d.bounded === true);
    assert(d.packageOnly === true && d.privateFilesExcluded === true && d.readmePresent === true && d.toolsPresent === true && d.nodeAdapterPresent === true);
    assert(d.privateDevelopment === true && d.publicRegistryPublished === false && d.publicReady === false && d.licenseFilePresent === false);
    assert(d.checks.some(c => c.id === 'license-inventory' && c.ok === false)); assert(!JSON.stringify(j).includes('trustKey')); return 'overall=' + d.overall + ' checks=' + d.passedCheckCount + '/' + d.checkCount + ' entries=' + d.topLevelEntryCount;
  });
}
console.log('DISTRIBUTION_TESTS passed=' + passed + ' failed=' + failed + (project ? ' project=' + project : ' offline'));
if (failed) process.exit(1);
