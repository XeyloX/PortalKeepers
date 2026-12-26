#!/usr/bin/env node
// Generate/check the private acceptance matrix from source-controlled snapshots.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const outDir = path.join(root, 'docs');
const requirements = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'requirements.json'), 'utf8'));
const roadmap = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'overnight-requirements.json'), 'utf8'));
const manifest = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'release-manifest.json'), 'utf8'));
const bench = JSON.parse(fs.readFileSync(path.join(root, 'docs', 'tutor-benchmark-results.json'), 'utf8'));
const failures = [];
function need(ok, m) { if (!ok) failures.push(m); }
const expectedCounts = {'Verified complete': 132, 'Implemented, awaiting acceptance': 7, 'Partially implemented': 0, 'Not started': 0, 'Blocked by external acceptance': 3};
const actualCounts = {'Partially implemented': 0, 'Not started': 0};
for (const r of requirements.requirements) actualCounts[r.status] = (actualCounts[r.status] || 0) + 1;
need(requirements.total === 142 && requirements.requirements.length === 142, 'original requirement count != 142');
for (const [k, v] of Object.entries(expectedCounts)) need((actualCounts[k] || 0) === v, 'count mismatch ' + k + ': ' + (actualCounts[k] || 0) + ' != ' + v);
need(requirements.requirements.every(r => r.status === 'Verified complete' || /await|pending|blocked|partial|not performed|unchecked|unavailable|untested|future|remain|not authorized|requires|independent|cannot/i.test((r.limitations || '') + ' ' + (r.evidence || ''))), 'non-verified requirement lacks explicit limitation');
const nonVerified = requirements.requirements.filter(r => r.status !== 'Verified complete');
const expectedNonVerified = ['A09', 'A10', 'D01', 'D03', 'D04', 'D09', 'D10', 'S01', 'S09', 'UX10'];
need(JSON.stringify(nonVerified.map(r => r.id).sort()) === JSON.stringify(expectedNonVerified.slice().sort()), 'non-verified ID set drift');
const reqs = roadmap.requirements || [];
need(reqs.length === 18 && reqs.every((r, i) => r.id === 'X' + String(i + 1).padStart(2, '0')), 'expansion roadmap must contain X01-X18');
need(reqs.every(r => r.status === 'verified-local' && r.implemented === true && r.verified === true), 'expansion not all verified-local');
need(reqs.every(r => r.release && r.title && r.implementation && r.verification), 'expansion missing evidence fields');
const latest = manifest.releases[manifest.releases.length - 1];
need(manifest.releases.length >= 31, 'release manifest has fewer than 31 archives');
need(latest.version === '1.29.0' && latest.archive.endsWith('com.tutorstudy.editor-1.29.0.tgz'), 'manifest tip is not v1.29.0');
const latestBytes = fs.readFileSync(path.join(root, latest.archive));
need(latestBytes.length === latest.bytes && crypto.createHash('sha256').update(latestBytes).digest('hex') === latest.sha256, 'latest manifest archive bytes/hash mismatch');
need(bench.schema === 'tutor-benchmark-1' && Array.isArray(bench.checks) && bench.checks.length === 9 && bench.checks.every(c => c.passed), 'benchmark checks not all passed');
const rows = [
  {id: 'original', area: 'Original 142 requirements', total: 142, complete: 132, pending: 10, status: 'local-audited-external-pending', boundary: 'External acceptance/testing and public-release decisions remain external'},
  {id: 'expansion', area: 'X01-X18 expansion', total: 18, complete: 18, pending: 0, status: 'verified-local', boundary: 'Per-milestone external boundaries documented'},
  {id: 'fixtures', area: 'Benchmark fixture corpus', total: 9, complete: 9, pending: 0, status: 'local-corpus', boundary: 'Synthetic fixtures do not replace customer/legacy projects'},
  {id: 'benchmark', area: 'Benchmark envelope checks', total: bench.checks.length, complete: bench.checks.filter(c => c.passed).length, pending: 0, status: 'measured-local', boundary: 'Single-host point-in-time observations'},
  {id: 'release', area: 'Private release archive manifest', total: manifest.releases.length, complete: manifest.releases.length, pending: 0, status: 'private-integrity-verified', boundary: 'No registry publication; LICENSE absent'},
  {id: 'external', area: 'External acceptance blockers', total: 4, complete: 0, pending: 4, status: 'blocked-external', boundary: 'Independent new-user/UX10, live AI clients/A09/A10, Scene Fusion/S01/S09, cross-platform/public/legal review'}
];
const output = {
  schema: 'tutor-acceptance-matrix-1', generatedUtc: new Date().toISOString(), version: '1.29.0', privateOnly: true, publicReady: false, externalAcceptanceRequired: true,
  original: {total: 142, counts: actualCounts, nonVerified: nonVerified.map(r => ({id: r.id, status: r.status, limitations: r.limitations}))},
  expansion: {total: reqs.length, verifiedLocal: reqs.filter(r => r.status === 'verified-local').length, items: reqs.map(r => ({id: r.id, release: r.release, title: r.title, status: r.status, sha256: r.sha256 || (r.evidence && r.evidence.archiveSha256) || ''}))},
  fixtures: {categories: 9, generator: 'TutorTools/test-fixtures.mjs', corpusSchema: 'tutor-fixture-corpus-1'},
  benchmark: {schema: bench.schema, checks: bench.checks, startupMedianMs: bench.offline.startupAndInitializeMs.median, minimalOnboardingChars: bench.aiContext.minimalOnboardingChars, compactStatusChars: bench.aiContext.compactStatusChars, liveCalls: bench.live.calls, liveMedianMs: bench.live.ms.median, liveMaxResponseChars: bench.live.responseChars.max, externalNetworkCalls: bench.network.externalNetworkCalls},
  releases: {count: manifest.releases.length, latest: {version: latest.version, bytes: latest.bytes, sha256: latest.sha256, commit: latest.commit}},
  rows,
  checks: failures.slice()
};
for (const f of failures) console.error('FAIL ' + f);
if (failures.length) process.exit(1);
fs.mkdirSync(outDir, {recursive: true});
fs.writeFileSync(path.join(outDir, 'tutor-acceptance-matrix.json'), JSON.stringify(output, null, 2) + '\n');
const md = ['# Tutor Study acceptance matrix (v1.29.0)', '',
  'Generated from source-controlled snapshots by `node TutorTools/acceptance-matrix.mjs`. Private development only; not a public release or readiness claim.', '',
  '## Snapshot summary', '',
  '- Original 142 requirements: 132 verified complete; 7 implemented awaiting external acceptance; 0 partial/not started; 3 blocked by external acceptance.',
  '- Expansion X01-X18: 18 verified-local private milestones.',
  '- Private archives: ' + manifest.releases.length + ' through v' + latest.version + '; latest SHA-256 `' + latest.sha256 + '`.',
  '- Benchmark envelope: 9/9 checks passed; startup median ' + output.benchmark.startupMedianMs + ' ms; compact onboarding ' + output.benchmark.minimalOnboardingChars + ' chars; compact status ' + output.benchmark.compactStatusChars + ' chars; 0 external network calls.',
  '- Fixture corpus: 9 category generator (`TutorTools/test-fixtures.mjs`).',
  '', '## Matrix', '', '| ID | Area | Total | Local evidence complete | Pending/external | Status | Boundary |', '| --- | --- | --- | --- | --- | --- | --- |'];
for (const r of rows) md.push('| ' + r.id + ' | ' + r.area + ' | ' + r.total + ' | ' + r.complete + ' | ' + r.pending + ' | ' + r.status + ' | ' + r.boundary + ' |');
md.push('', '## Non-verified original requirements (10)', '', '| ID | Status | Limitation |', '| --- | --- | --- |');
for (const r of output.original.nonVerified) md.push('| ' + r.id + ' | ' + r.status + ' | ' + String(r.limitations).replace(/\|/g, '/').replace(/\r?\n/g, ' ') + ' |');
md.push('', '## Expansion milestones (18)', '', '| ID | Release | Title | Status |', '| --- | --- | --- | --- |');
for (const x of output.expansion.items) md.push('| ' + x.id + ' | ' + x.release + ' | ' + x.title + ' | ' + x.status + ' |');
md.push('', '## Boundary', '',
  'External acceptance remains deferred: independent fresh-human/UX10 and live AI-client testing, two-developer Scene Fusion collaboration, non-Windows/older Unity validation, independent security review and owner LICENSE selection before any public release. Synthetic fixtures and local benchmarks do not replace those activities.', '');
fs.writeFileSync(path.join(outDir, 'tutor-acceptance-matrix.md'), md.join('\n'));
console.log('ACCEPTANCE_MATRIX original=142/132/7/0/3 expansion=18/18 fixtures=9 checks=' + bench.checks.length + ' archives=' + manifest.releases.length + ' latest=' + latest.version + ' sha=' + latest.sha256.slice(0, 12));
