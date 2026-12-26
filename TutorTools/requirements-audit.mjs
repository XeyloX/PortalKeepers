#!/usr/bin/env node
// Audits all 142 roadmap requirements in the master live checklist against a
// source-controlled snapshot (TutorTools/requirements.json). Run with --sync
// after an intentional checklist update to refresh the snapshot.
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import {fileURLToPath} from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const argv = process.argv.slice(2);
function opt(name, fallback) { const i = argv.indexOf('--' + name); return i >= 0 && i < argv.length - 1 ? argv[i + 1] : fallback; }
const checklist = opt('--checklist', path.join(os.tmpdir(), 'opencode', 'tutor-next-checklist.md'));
const snapshot = path.join(root, 'TutorTools', 'requirements.json');
const sync = argv.includes('--sync');
const statuses = ['Verified complete', 'Implemented, awaiting acceptance', 'Partially implemented', 'Not started', 'Blocked by external acceptance'];
const expectedPrefixCounts = {B: 10, M: 10, I: 14, E: 10, S: 10, T: 10, U: 40, R: 8, A: 10, D: 10, UX: 10};
const issues = [];
function bad(message) { issues.push(message); }

if (!fs.existsSync(checklist)) { console.error('Checklist not found: ' + checklist); process.exit(1); }
const lines = fs.readFileSync(checklist, 'utf8').split(/\r?\n/);
const records = new Map();
const allRows = new Map();
for (let i = 0; i < lines.length; i++) {
  const line = lines[i];
  const cells = line.split('|').map(x => x.trim());
  if (cells.length < 9 || cells[0] !== '') continue;
  const id = cells[1];
  if (!/^(B|M|I|E|S|T|U|R|A|D|UX)\d{2}$/.test(id)) continue;
  const rec = {id, requirement: cells[2], status: cells[3], release: cells[4], implementation: cells[5], evidence: cells[6], limitations: cells[7], line: i + 1};
  if (!allRows.has(id)) allRows.set(id, []);
  allRows.get(id).push(rec);
}
for (const [id, list] of allRows) {
  const first = list[0];
  records.set(id, first);
  if (list.length > 1) {
    for (const other of list.slice(1)) {
      if (other.status !== first.status || other.requirement !== first.requirement || other.evidence !== first.evidence)
        bad(`${id}: duplicate checklist rows disagree (lines ${first.line} vs ${other.line})`);
    }
  }
}
if (records.size !== 142) bad(`Unique requirement count is ${records.size}, expected 142`);
const prefixCounts = {};
for (const id of records.keys()) { const p = id.replace(/\d+$/, ''); prefixCounts[p] = (prefixCounts[p] || 0) + 1; }
for (const [p, n] of Object.entries(expectedPrefixCounts)) if (prefixCounts[p] !== n) bad(`Prefix ${p} count ${prefixCounts[p] || 0}, expected ${n}`);
const badValue = /^(?:tbd|none|not implemented|n\/a|-+|_+)?$/i;
for (const rec of records.values()) {
  if (!statuses.includes(rec.status)) bad(`${rec.id}: invalid status "${rec.status}"`);
  if (!rec.requirement) bad(`${rec.id}: missing requirement description`);
  if (!rec.release || /^(future|cross-cutting)?$/i.test(rec.release)) bad(`${rec.id}: missing release milestone`);
  if (badValue.test(rec.implementation || '')) bad(`${rec.id}: placeholder/empty implementation`);
  if (badValue.test(rec.evidence || '')) bad(`${rec.id}: placeholder/empty evidence`);
  if (badValue.test(rec.limitations || '')) bad(`${rec.id}: placeholder/empty limitation`);
  if (/\bTBD\b/i.test([rec.implementation, rec.evidence, rec.limitations].join(' '))) bad(`${rec.id}: TBD text remains`);
  if (rec.requirement !== firstRequirement(rec.id)) bad(`${rec.id}: requirement mismatch`);
  if (rec.status !== 'Verified complete' && !/await|pending|blocked|partial|not performed|unchecked|unavailable|untested|future|remain|not authorized|requires|independent|cannot/i.test(rec.limitations + ' ' + rec.evidence))
    bad(`${rec.id}: non-verified status lacks an explicit limitation/blocker`);
}
function firstRequirement(id) { return records.get(id)?.requirement || ''; }
const counts = Object.fromEntries(statuses.map(s => [s, [...records.values()].filter(r => r.status === s).length]));
const summaryRows = {};
for (const line of lines) {
  const m = line.match(/^\|\s*(Verified complete|Implemented, awaiting acceptance|Partially implemented|Not started|Blocked by external acceptance|Total)\s*\|\s*(\d+)\s*\|$/);
  if (m) summaryRows[m[1]] = Number(m[2]);
}
for (const s of statuses) if (summaryRows[s] !== counts[s]) bad(`Checklist summary "${s}"=${summaryRows[s]} but unique rows=${counts[s]}`);
if (summaryRows.Total !== 142) bad(`Checklist summary Total=${summaryRows.Total}, expected 142`);
if (Object.values(counts).reduce((a, b) => a + b, 0) !== 142) bad('Status counts do not sum to 142');

const ordered = [...records.values()].sort((a, b) => a.id.localeCompare(b.id)).map(r => ({
  id: r.id, requirement: r.requirement, status: r.status, release: r.release,
  implementation: r.implementation, evidence: r.evidence, limitations: r.limitations,
  checklistLine: r.line
}));
if (sync) {
  if (issues.length) { for (const x of issues) console.error('REQUIREMENTS_AUDIT_FAIL ' + x); console.error('Refusing to sync with issues: ' + issues.length); process.exit(1); }
  fs.writeFileSync(snapshot, JSON.stringify({schema: 'tutor-requirements-audit-1', generatedUtc: new Date().toISOString(), total: ordered.length, counts, requirements: ordered}, null, 2) + '\n');
  console.log('Requirements snapshot synced: 142 entries; ' + JSON.stringify(counts));
} else {
  if (!fs.existsSync(snapshot)) bad('Missing TutorTools/requirements.json; run with --sync');
  else {
    const snap = JSON.parse(fs.readFileSync(snapshot, 'utf8'));
    if (snap.schema !== 'tutor-requirements-audit-1' || snap.total !== 142 || snap.requirements?.length !== 142) bad('Invalid requirements snapshot header/count');
    const snapMap = new Map((snap.requirements || []).map(r => [r.id, r]));
    for (const r of ordered) {
      const s = snapMap.get(r.id);
      if (!s) { bad(`${r.id}: missing from requirements snapshot`); continue; }
      for (const k of ['requirement', 'status', 'release', 'implementation', 'evidence', 'limitations'])
        if (s[k] !== r[k]) bad(`${r.id}: checklist ${k} differs from requirements snapshot (run --sync after intentional update)`);
    }
    for (const [s, n] of Object.entries(snap.counts || {})) if (counts[s] !== n) bad(`Snapshot count ${s}=${n}, checklist unique=${counts[s]}`);
  }
  const nonVerified = ordered.filter(r => r.status !== 'Verified complete');
  console.log('Requirements unique=' + records.size + ' physicalRows=' + [...allRows.values()].reduce((a, l) => a + l.length, 0));
  console.log('Counts: ' + statuses.map(s => s + '=' + counts[s]).join('; ') + '; Total=' + ordered.length);
  console.log('Non-verified (' + nonVerified.length + '): ' + nonVerified.map(r => r.id + '[' + r.status + ']').join(', '));
  if (issues.length) { for (const x of issues) console.error('REQUIREMENTS_AUDIT_FAIL ' + x); console.error('Requirements audit failed: ' + issues.length + ' issue(s).'); process.exit(1); }
  console.log('Requirements audit passed for 142/142 IDs; no TBD, empty fields or status/summary/snapshot drift.');
}
