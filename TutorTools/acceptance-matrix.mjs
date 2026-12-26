#!/usr/bin/env node
// Generate/check the private acceptance matrix from source-controlled snapshots.
// All counts/statuses are evidence-derived; no acceptance totals or versions are hardcoded.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const outDir = path.join(root, 'docs');
const requirements = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'requirements.json'), 'utf8'));
const remediationPath = path.join(root, 'TutorTools', 'remediation-ledger.json');
const remediation = fs.existsSync(remediationPath) ? JSON.parse(fs.readFileSync(remediationPath, 'utf8')) : null;
const roadmap = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'overnight-requirements.json'), 'utf8'));
const manifest = JSON.parse(fs.readFileSync(path.join(root, 'TutorTools', 'release-manifest.json'), 'utf8'));
const bench = JSON.parse(fs.readFileSync(path.join(root, 'docs', 'tutor-benchmark-results.json'), 'utf8'));
const packageSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
const mcpSource = fs.readFileSync(path.join(root, 'TutorTools', 'tutor-mcp.mjs'), 'utf8');
const packageVersion = (packageSource.match(/version:'([^']+)'/) || [])[1];
const serverVersion = (mcpSource.match(/const VERSION = '([^']+)'/) || [])[1];
const fixtureSource = fs.readFileSync(path.join(root, 'TutorTools', 'test-fixtures.mjs'), 'utf8');
const fixtureMatch = fixtureSource.match(/categories:\s*\[([^\]]+)\]/);
const fixtureCategories = fixtureMatch ? [...fixtureMatch[1].matchAll(/'([^']+)'/g)].map(m => m[1]) : [];
const failures = [];
function need(ok, m) { if (!ok) failures.push(m); }
const allowedStatuses = ['Verified complete', 'Implemented, awaiting acceptance', 'Partially implemented', 'Not started', 'Blocked by external acceptance'];
const originalSource = remediation && Array.isArray(remediation.originalRequirements) ? remediation.originalRequirements.map(r => ({id: r.id, status: r.currentStatus, limitations: (r.currentStatus || '') + ' — ' + (r.correctiveNote || '')})) : requirements.requirements;
const actualCounts = Object.fromEntries(allowedStatuses.map(s => [s, 0]));
for (const r of originalSource) {
  need(allowedStatuses.includes(r.status), 'invalid requirement status ' + r.id + ': ' + r.status);
  if (allowedStatuses.includes(r.status)) actualCounts[r.status]++;
}
need(requirements.total === requirements.requirements.length, 'historical requirements total mismatch: ' + requirements.total + ' != ' + requirements.requirements.length);
need(originalSource.length === requirements.requirements.length, 'reconciliation original count mismatch: ' + originalSource.length + ' != ' + requirements.requirements.length);
need(new Set(originalSource.map(r => r.id)).size === originalSource.length, 'duplicate original requirement ids');
need(originalSource.every(r => r.status === 'Verified complete' || /await|pending|blocked|partial|not performed|unchecked|unavailable|untested|future|remain|not authorized|requires|independent|cannot|superseded|re-audit|corrective/i.test((r.limitations || '') + ' ' + (r.historicalEvidence || ''))), 'non-verified requirement lacks explicit limitation');
const nonVerified = originalSource.filter(r => r.status !== 'Verified complete');
const reqs = remediation && Array.isArray(remediation.expansions) ? remediation.expansions : (roadmap.requirements || []);
need(reqs.length > 0 && reqs.every((r, i) => r.id === 'X' + String(i + 1).padStart(2, '0')), 'expansion roadmap ids must be sequential X01..');
const verifiedLocal = reqs.filter(r => (r.currentStatus || r.status) === 'verified-local');
need(reqs.every(r => r.release && r.title), 'expansion missing release/title fields');
need(packageVersion === serverVersion, 'package/MCP version mismatch: ' + packageVersion + ' != ' + serverVersion);
need(manifest.releases.length > 0, 'release manifest empty');
const latest = manifest.releases[manifest.releases.length - 1];
need(latest.version === packageVersion, 'manifest tip ' + latest.version + ' does not match package ' + packageVersion);
const latestBytes = fs.readFileSync(path.join(root, latest.archive));
need(latestBytes.length === latest.bytes && crypto.createHash('sha256').update(latestBytes).digest('hex') === latest.sha256, 'latest manifest archive bytes/hash mismatch');
need(bench.schema === 'tutor-benchmark-1' && Array.isArray(bench.checks) && bench.checks.length > 0 && bench.checks.every(c => c.passed), 'benchmark checks missing/not all passed');
const benchPassed = bench.checks.filter(c => c.passed).length;
need(fixtureCategories.length > 0, 'fixture categories not found');
const originalVerified = actualCounts['Verified complete'];
const originalPending = requirements.total - originalVerified;
const externalBlockers = [
  'Independent fresh-human/new-user and live AI-client acceptance (A09/A10/UX10/D09)',
  'Two-developer Scene Fusion collaborative acceptance (S01/S09)',
  'Non-Windows, older/other Unity versions and public registry distribution audits (D01/D03/D04/D10)',
  'Owner LICENSE selection and independent security review before public release'
];
const rows = [
  {id: 'original', area: 'Original requirements reconciliation', total: originalSource.length, complete: originalVerified, pending: originalPending, status: remediation ? 'corrective-ledger-external-pending' : 'snapshot-derived-external-pending', boundary: 'Independent audit supersedes historical optimistic counts; external acceptance/testing decisions remain external'},
  {id: 'expansion', area: 'X01-X' + String(reqs.length).padStart(2, '0') + ' corrective reconciliation', total: reqs.length, complete: verifiedLocal.length, pending: reqs.length - verifiedLocal.length, status: remediation ? 'corrective-ledger-external-pending' : 'snapshot-derived-external-pending', boundary: 'Milestone status is derived from corrective roadmap/remediation ledger; independent acceptance remains external'},
  {id: 'fixtures', area: 'Benchmark fixture corpus', total: fixtureCategories.length, complete: fixtureCategories.length, pending: 0, status: 'local-corpus', boundary: 'Synthetic fixtures do not replace customer/legacy projects'},
  {id: 'benchmark', area: 'Benchmark envelope checks', total: bench.checks.length, complete: benchPassed, pending: bench.checks.length - benchPassed, status: 'measured-local', boundary: 'Single-host point-in-time observations'},
  {id: 'release', area: 'Private release archive manifest', total: manifest.releases.length, complete: manifest.releases.length, pending: 0, status: 'private-integrity-verified', boundary: 'No registry publication; LICENSE absent'},
  {id: 'external', area: 'External acceptance blockers', total: externalBlockers.length, complete: 0, pending: externalBlockers.length, status: 'blocked-external', boundary: externalBlockers.join('; ')}
];
const output = {
  schema: 'tutor-acceptance-matrix-1', generatedUtc: new Date().toISOString(), version: latest.version, evidenceDerived: true, privateOnly: true, publicReady: false, externalAcceptanceRequired: true,
  original: {total: originalSource.length, source: remediation ? 'TutorTools/remediation-ledger.json' : 'TutorTools/requirements.json', authoritativeAudit: remediation ? remediation.auditAggregate : null, counts: actualCounts, nonVerified: nonVerified.map(r => ({id: r.id, status: r.status, limitations: r.limitations}))},
  expansion: {total: reqs.length, verifiedLocal: verifiedLocal.length, items: reqs.map(r => ({id: r.id, release: r.release, title: r.title, status: r.currentStatus || r.status, sha256: r.sha256 || (r.evidence && r.evidence.archiveSha256) || ''}))},
  fixtures: {categories: fixtureCategories.length, categoryNames: fixtureCategories, generator: 'TutorTools/test-fixtures.mjs', corpusSchema: 'tutor-fixture-corpus-1'},
  benchmark: {schema: bench.schema, checks: bench.checks, passed: benchPassed, startupMedianMs: bench.offline.startupAndInitializeMs.median, minimalOnboardingChars: bench.aiContext.minimalOnboardingChars, compactStatusChars: bench.aiContext.compactStatusChars, liveCalls: bench.live.calls, liveMedianMs: bench.live.ms.median, liveMaxResponseChars: bench.live.responseChars.max, externalNetworkCalls: bench.network.externalNetworkCalls},
  releases: {count: manifest.releases.length, latest: {version: latest.version, bytes: latest.bytes, sha256: latest.sha256, commit: latest.commit}},
  mcpPlaymodeAcceptance: {
    schema: 'tutor-mcp-playmode-acceptance-1',
    offlineSuite: 'TutorTools/test-mcp-playmode.mjs',
    liveHarness: 'TutorTools/verify-mcp-playmode.mjs',
    liveExplicitApprovalRequired: true,
    physicalObservationProcedure: 'docs/tutor-physical-observation-procedure.md',
    acceptanceDoc: 'docs/tutor-mcp-playmode-acceptance.md',
    lessonPacksDoc: 'docs/tutor-lesson-packs.md',
    fixtureOnly: true,
    disposableProject: true,
    physicalHardwareAcceptance: false,
    sharedSandboxAuthorizationRequired: true
  },
  rows,
  checks: failures.slice()
};
for (const f of failures) console.error('FAIL ' + f);
if (failures.length) process.exit(1);
fs.mkdirSync(outDir, {recursive: true});
fs.writeFileSync(path.join(outDir, 'tutor-acceptance-matrix.json'), JSON.stringify(output, null, 2) + '\n');
const md = ['# Tutor Study acceptance matrix (v' + latest.version + ')', '',
  'Generated from source-controlled snapshots by `node TutorTools/acceptance-matrix.mjs`. Counts and version are rewritten from evidence each run; private development only, not a public release or readiness claim.', '',
  '## Snapshot summary', '',
  '- Original requirements (' + originalSource.length + '): ' + originalVerified + ' verified complete; ' + (originalSource.length - originalVerified) + ' pending, partial or externally blocked. ' + (remediation ? 'Current classifications come from the corrective remediation ledger; historical optimistic completions are preserved in historicalStatus.' : 'Snapshot statuses are evidence-derived and still subject to independent audit.'),
  '- Expansion roadmap: ' + verifiedLocal.length + '/' + reqs.length + ' entries currently marked verified-local in the corrective ledger.',
  '- Private archives: ' + manifest.releases.length + ' through v' + latest.version + '; latest SHA-256 `' + latest.sha256 + '`.',
  '- Benchmark envelope: ' + benchPassed + '/' + bench.checks.length + ' checks passed; startup median ' + output.benchmark.startupMedianMs + ' ms; compact onboarding ' + output.benchmark.minimalOnboardingChars + ' chars; compact status ' + output.benchmark.compactStatusChars + ' chars; ' + bench.network.externalNetworkCalls + ' external network calls.',
  '- Fixture corpus: ' + fixtureCategories.length + ' categories (`TutorTools/test-fixtures.mjs`).',
  '', '## Matrix', '', '| ID | Area | Total | Snapshot complete | Pending/external | Status | Boundary |', '| --- | --- | --- | --- | --- | --- | --- |'];
for (const r of rows) md.push('| ' + r.id + ' | ' + r.area + ' | ' + r.total + ' | ' + r.complete + ' | ' + r.pending + ' | ' + r.status + ' | ' + r.boundary + ' |');
md.push('', '## Non-verified original requirements (' + nonVerified.length + ')', '', '| ID | Status | Limitation |', '| --- | --- | --- |');
for (const r of output.original.nonVerified) md.push('| ' + r.id + ' | ' + r.status + ' | ' + String(r.limitations).replace(/\|/g, '/').replace(/\r?\n/g, ' ') + ' |');
md.push('', '## Expansion milestones (' + reqs.length + ')', '', '| ID | Release | Title | Status |', '| --- | --- | --- | --- |');
for (const x of output.expansion.items) md.push('| ' + x.id + ' | ' + x.release + ' | ' + x.title + ' | ' + x.status + ' |');
md.push('', '## Dedicated-MCP Play Mode acceptance (tutor-mcp-playmode-acceptance-1)', '',
  '- Offline protocol/evidence suite: `' + output.mcpPlaymodeAcceptance.offlineSuite + '`.',
  '- Live fixture-only harness: `' + output.mcpPlaymodeAcceptance.liveHarness + '`; requires explicit `--approved`, creates a disposable project under the temp directory and never targets the primary checkout or shared sandbox.',
  '- Evidence checks virtual keyboard/mouse, gamepad and touch reports plus runtime assertions, cancellation and full cleanup/restoration; it is Input System simulation, not physical-hardware acceptance.',
  '- Physical observation remains a separate manual TTY procedure (`' + output.mcpPlaymodeAcceptance.physicalObservationProcedure + '`). See `' + output.mcpPlaymodeAcceptance.acceptanceDoc + '` and `' + output.mcpPlaymodeAcceptance.lessonPacksDoc + '`.', '');
md.push('## Boundary', '',
  'External acceptance remains deferred: independent fresh-human/UX10 and live AI-client testing, two-developer Scene Fusion collaboration, non-Windows/older Unity validation, independent security review and owner LICENSE selection before any public release. Synthetic fixtures, local benchmarks and snapshot counts do not replace those activities.', '');
fs.writeFileSync(path.join(outDir, 'tutor-acceptance-matrix.md'), md.join('\n'));
console.log('ACCEPTANCE_MATRIX original=' + originalSource.length + '/' + originalVerified + '/' + originalPending + ' expansion=' + verifiedLocal.length + '/' + reqs.length + ' fixtures=' + fixtureCategories.length + ' checks=' + benchPassed + '/' + bench.checks.length + ' archives=' + manifest.releases.length + ' latest=' + latest.version + ' sha=' + latest.sha256.slice(0, 12));
