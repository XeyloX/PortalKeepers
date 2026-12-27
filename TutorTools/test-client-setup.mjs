#!/usr/bin/env node
// Offline config setup lifecycle tests against an isolated temporary config root.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const server = process.env.TUTOR_MCP_SERVER || path.join(here, 'tutor-mcp.mjs');
const expectedVersion = (fs.readFileSync(path.join(here, 'tutor-mcp.mjs'), 'utf8').match(/const VERSION = '([^']+)'/) || [])[1];
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-mcp-config-'));
let passed = 0, failed = 0;
async function check(name, fn) {
  try { const v = await fn(); if (v === false) throw new Error('false'); passed++; console.log('PASS ' + name + (typeof v === 'string' ? ' :: ' + v : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : e)); }
}
function assert(cond, msg) { if (!cond) throw new Error(msg || 'assertion failed'); }
function textOf(r) { return (r.content || []).map(c => c.text || '').join('\n'); }
class McpClient {
  constructor(args) {
    this.child = spawn(process.execPath, [server, ...args], {cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true});
    this.id = 1; this.pending = new Map(); this.buf = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', c => { this.buf += c; let i; while ((i = this.buf.indexOf('\n')) >= 0) { const line = this.buf.slice(0, i).trim(); this.buf = this.buf.slice(i + 1); if (!line) continue; let m; try { m = JSON.parse(line); } catch { continue; } if (m.id !== undefined && this.pending.has(m.id)) { const p = this.pending.get(m.id); this.pending.delete(m.id); m.error ? p.reject(new Error(m.error.message)) : p.resolve(m.result); } } });
  }
  req(method, params = {}) { const id = this.id++; return new Promise((resolve, reject) => { this.pending.set(id, {resolve, reject}); this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n'); }); }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', method, params}) + '\n'); }
  call(name, args) { return this.req('tools/call', {name, arguments: args}); }
  close() { try { this.child.stdin.end(); } catch {} try { this.child.kill(); } catch {} }
}
async function main() {
  const c = new McpClient(['--config-root', root, '--allow-config-write']);
  try {
    const init = await c.req('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'tutor-config-test', version: '1.0.0'}});
    c.notify('notifications/initialized');
    await check('initialize reports current version and opt-in config write mode', () => { assert(init.serverInfo.version === expectedVersion); return init.serverInfo.version; });
    await check('discover finds candidates under isolated root without writing', async () => {
      const r = await c.call('tutor_client_setup', {operation: 'discover'}); assert(!r.isError, textOf(r)); const o = JSON.parse(textOf(r));
      const expectedClients = ['claude-desktop', 'claude-code', 'cursor', 'vscode', 'windsurf', 'opencode', 'codex', 'gemini-cli', 'generic-stdio'];
      assert(o.configRoot === root && o.configWriteEnabled === true && o.clients.length === 9); assert(o.clients.every(x => x.configPresent === false));
      assert(JSON.stringify(o.supportedClients) === JSON.stringify(expectedClients), 'supportedClients mismatch: ' + JSON.stringify(o.supportedClients));
      assert(JSON.stringify(o.readOnlyOperations) === JSON.stringify(['discover', 'plan', 'validate']) && JSON.stringify(o.writeOperations) === JSON.stringify(['apply', 'rollback']), 'operation boundaries missing');
      assert(Array.isArray(o.writeRequirements) && o.writeRequirements.includes('--allow-config-write') && o.writeRequirements.includes('approved=true'), 'write requirements missing');
      assert(o.commandConfiguredClients.includes('claude-code') && o.portableTemplateClient === 'generic-stdio', 'client setup notes missing');
      return o.clients.length + ' clients';
    });
    await check('json apply preserves unrelated keys, validation, backup and rollback', async () => {
      const target = 'existing-cursor.json'; const original = JSON.stringify({keep: true, mcpServers: {other: {command: 'other'}}}, null, 2) + '\n';
      fs.writeFileSync(path.join(root, target), original);
      const before = await c.call('tutor_client_setup', {operation: 'validate', client: 'cursor', target});
      assert(!before.isError); assert(JSON.parse(textOf(before)).valid === false);
      const denied = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target});
      assert(denied.isError && /approved=true/i.test(textOf(denied)));
      const applied = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target, project: 'X:/Example Project', approved: true});
      assert(!applied.isError, textOf(applied)); const a = JSON.parse(textOf(applied)); assert(a.validated === true && a.backupPath && fs.existsSync(a.backupPath));
      const doc = JSON.parse(fs.readFileSync(path.join(root, target), 'utf8'));
      assert(doc.keep === true && doc.mcpServers.other.command === 'other' && doc.mcpServers['tutor-study'].command === 'node');
      assert(doc.mcpServers['tutor-study'].args.includes('--project') && doc.mcpServers['tutor-study'].args.some(x => x.endsWith('tutor-mcp.mjs')));
      const good = JSON.parse(textOf(await c.call('tutor_client_setup', {operation: 'validate', client: 'cursor', target})));
      assert(good.exists === true && good.valid === true);
      const rolled = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target, approved: true});
      assert(!rolled.isError, textOf(rolled)); assert(JSON.parse(textOf(rolled)).restored === true);
      assert(fs.readFileSync(path.join(root, target), 'utf8') === original, 'rollback must restore exact original');
      assert(!fs.existsSync(path.join(root, target + '.tutor-backup')) && !fs.existsSync(path.join(root, target + '.tutor-rollback.json')));
      const secondRollback = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target, approved: true});
      assert(secondRollback.isError === true);
      return 'exact original restored';
    });
    await check('rollback refuses overwriting later config changes', async () => {
      const target = 'subsequent-cursor.json';
      const original = JSON.stringify({keep: true}, null, 2) + '\n';
      fs.writeFileSync(path.join(root, target), original);
      const applied = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target, project: 'X:/Tutor', approved: true});
      assert(!applied.isError, textOf(applied));
      const modified = JSON.stringify({keep: true, learnerSubsequentChange: 42}, null, 2) + '\n';
      fs.writeFileSync(path.join(root, target), modified);
      const rollback = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target, approved: true});
      assert(rollback.isError === true && /changed after Tutor apply/i.test(textOf(rollback)), textOf(rollback));
      assert(fs.readFileSync(path.join(root, target), 'utf8') === modified, 'rollback must not overwrite subsequent changes');
      return 'subsequent config change preserved';
    });
    await check('legacy rollback marker without integrity metadata is refused and preserves later changes', async () => {
      const target = 'legacy-cursor.json';
      const original = JSON.stringify({keep: true}, null, 2) + '\n';
      fs.writeFileSync(path.join(root, target), original);
      const applied = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target, project: 'X:/Tutor Legacy', approved: true});
      assert(!applied.isError, textOf(applied));
      const markerPath = path.join(root, target + '.tutor-rollback.json');
      const marker = JSON.parse(fs.readFileSync(markerPath, 'utf8'));
      const legacy = {target: marker.target, backupPath: marker.backupPath, hadOriginal: true, createdUtc: marker.createdUtc};
      fs.writeFileSync(markerPath, JSON.stringify(legacy, null, 2) + '\n');
      const modified = JSON.stringify({keep: true, learnerSubsequentChange: 'legacy-marker'}, null, 2) + '\n';
      fs.writeFileSync(path.join(root, target), modified);
      const rollback = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target, approved: true});
      assert(rollback.isError === true && /refus|legacy|integrity|missing|manual/i.test(textOf(rollback)), textOf(rollback));
      assert(fs.readFileSync(path.join(root, target), 'utf8') === modified, 'legacy rollback must not overwrite later changes');
      assert(fs.existsSync(path.join(root, target + '.tutor-backup')), 'legacy refusal must preserve backup');
      assert(fs.existsSync(markerPath), 'legacy refusal must preserve marker');
      return 'legacy marker refused; later edit preserved';
    });
    await check('legacy marker for created config is refused instead of deleting later content', async () => {
      const target = 'legacy-created-cursor.json';
      const applied = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target, project: 'X:/Tutor Legacy', approved: true});
      assert(!applied.isError, textOf(applied));
      const markerPath = path.join(root, target + '.tutor-rollback.json');
      const marker = JSON.parse(fs.readFileSync(markerPath, 'utf8'));
      const legacy = {target: marker.target, backupPath: null, hadOriginal: false, createdUtc: marker.createdUtc};
      fs.writeFileSync(markerPath, JSON.stringify(legacy, null, 2) + '\n');
      const modified = JSON.stringify({keep: true, learnerSubsequentChange: 'legacy-created'}, null, 2) + '\n';
      fs.writeFileSync(path.join(root, target), modified);
      const rollback = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target, approved: true});
      assert(rollback.isError === true && /refus|legacy|integrity|missing|manual/i.test(textOf(rollback)), textOf(rollback));
      assert(fs.readFileSync(path.join(root, target), 'utf8') === modified, 'legacy rollback must not delete later content');
      assert(fs.existsSync(markerPath), 'legacy refusal must preserve marker');
      return 'legacy created-file marker refused; later content preserved';
    });
    await check('new vscode config apply creates stdio entry and rollback removes created file', async () => {
      const target = '.vscode/mcp.json';
      const applied = await c.call('tutor_client_setup', {operation: 'apply', client: 'vscode', target, approved: true});
      assert(!applied.isError, textOf(applied)); const a = JSON.parse(textOf(applied)); assert(a.created === true && a.backupPath === null);
      const doc = JSON.parse(fs.readFileSync(path.join(root, target), 'utf8'));
      assert(doc.servers['tutor-study'].type === 'stdio' && doc.servers['tutor-study'].command === 'node');
      const rolled = await c.call('tutor_client_setup', {operation: 'rollback', client: 'vscode', target, approved: true});
      assert(!rolled.isError, textOf(rolled)); assert(!fs.existsSync(path.join(root, target))); assert(!fs.existsSync(path.join(root, target + '.tutor-rollback.json')));
      return 'created then removed';
    });
    await check('opencode and claude-desktop JSON shapes validate with expected map keys', async () => {
      for (const [client, target, mapKey, checkFn] of [
        ['opencode', '.config/opencode/opencode.json', 'mcp', e => e.type === 'local' && Array.isArray(e.command)],
        ['claude-desktop', 'claude/claude_desktop_config.json', 'mcpServers', e => e.command === 'node' && Array.isArray(e.args)],
        ['gemini-cli', '.gemini/settings.json', 'mcpServers', e => e.command === 'node'],
        ['windsurf', '.codeium/windsurf/mcp_config.json', 'mcpServers', e => e.command === 'node'],
        ['generic-stdio', '.tutor-study-mcp.json', 'mcpServers', e => e.command === 'node']
      ]) {
        const a = await c.call('tutor_client_setup', {operation: 'apply', client, target, approved: true});
        assert(!a.isError, client + ': ' + textOf(a));
        const doc = JSON.parse(fs.readFileSync(path.join(root, target), 'utf8'));
        assert(doc[mapKey] && checkFn(doc[mapKey]['tutor-study']), client + ' entry mismatch');
        const v = JSON.parse(textOf(await c.call('tutor_client_setup', {operation: 'validate', client, target})));
        assert(v.valid === true, client + ' invalid');
        const rb = await c.call('tutor_client_setup', {operation: 'rollback', client, target, approved: true}); assert(!rb.isError, client + ' rollback');
      }
      return '5 client mappings';
    });
    await check('codex TOML managed block applies idempotently and rolls back exactly', async () => {
      const target = '.codex/config.toml'; fs.mkdirSync(path.join(root, path.dirname(target)), {recursive: true});
      const original = 'model = "example"\napproval_policy = "on-request"\n';
      fs.writeFileSync(path.join(root, target), original);
      const plan = JSON.parse(textOf(await c.call('tutor_client_setup', {operation: 'plan', client: 'codex', target, project: 'Example'})));
      assert(plan.config.toml.includes('[mcp_servers.tutor-study]') && plan.config.toml.includes('tutor-mcp.mjs'));
      for (let i = 0; i < 2; i++) { const a = await c.call('tutor_client_setup', {operation: 'apply', client: 'codex', target, approved: true}); assert(!a.isError, textOf(a)); }
      const text = fs.readFileSync(path.join(root, target), 'utf8');
      assert(text.startsWith(original.trimEnd())); assert((text.match(/\[mcp_servers\.tutor-study\]/g) || []).length === 1);
      const v = JSON.parse(textOf(await c.call('tutor_client_setup', {operation: 'validate', client: 'codex', target}))); assert(v.valid === true);
      const rb = await c.call('tutor_client_setup', {operation: 'rollback', client: 'codex', target, approved: true}); assert(!rb.isError, textOf(rb));
      assert(fs.readFileSync(path.join(root, target), 'utf8') === original);
      return 'single managed block';
    });
    await check('symlinked or junction parent target is refused without writing outside root', async () => {
      const outside = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-mcp-outside-'));
      const link = path.join(root, 'junction-parent');
      try { fs.symlinkSync(outside, link, process.platform === 'win32' ? 'junction' : 'dir'); }
      catch (e) { try { fs.rmSync(outside, {recursive: true, force: true}); } catch {} return 'skipped: ' + e.message; }
      try {
        for (const operation of ['plan', 'validate', 'apply']) {
          const r = await c.call('tutor_client_setup', {operation, client: 'cursor', target: 'junction-parent/config.json', approved: true});
          assert(r.isError && /symbolic-link/i.test(textOf(r)), operation + ': ' + textOf(r));
        }
        assert(!fs.existsSync(path.join(outside, 'config.json')), 'symlinked parent must not be written through');
        return 'plan/validate/apply refused';
      } finally {
        try { fs.unlinkSync(link); } catch {}
        try { fs.rmSync(outside, {recursive: true, force: true}); } catch {}
      }
    });
    await check('oversized config, marker and backup are rejected with bounded reads', async () => {
      const target = 'oversized-config.json'; const abs = path.join(root, target);
      const huge = '{"padding":"' + 'x'.repeat(131080) + '"}';
      fs.writeFileSync(abs, huge);
      const apply = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target, approved: true});
      assert(apply.isError && /exceeds 131072 bytes/i.test(textOf(apply)), textOf(apply));
      assert(fs.readFileSync(abs, 'utf8') === huge && !fs.existsSync(abs + '.tutor-rollback.json'));
      const validate = await c.call('tutor_client_setup', {operation: 'validate', client: 'cursor', target});
      const v = JSON.parse(textOf(validate)); assert(v.exists === true && v.valid === false && v.issues.join('; ').includes('exceeds 131072 bytes'));
      const markerTarget = 'oversized-marker.json'; const markerAbs = path.join(root, markerTarget);
      fs.writeFileSync(markerAbs, JSON.stringify({keep: true}) + '\n');
      const appliedMarker = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target: markerTarget, approved: true});
      assert(!appliedMarker.isError, textOf(appliedMarker));
      const marker = markerAbs + '.tutor-rollback.json';
      fs.writeFileSync(marker, '{"padding":"' + 'y'.repeat(131080) + '"}');
      const markerBefore = fs.readFileSync(marker, 'utf8');
      const rbMarker = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target: markerTarget, approved: true});
      assert(rbMarker.isError && /unreadable or corrupt/i.test(textOf(rbMarker)), textOf(rbMarker));
      assert(fs.readFileSync(marker, 'utf8') === markerBefore && fs.existsSync(markerAbs));
      const backupTarget = 'oversized-backup.json'; const backupAbs = path.join(root, backupTarget);
      fs.writeFileSync(backupAbs, JSON.stringify({keep: true}) + '\n');
      const appliedBackup = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target: backupTarget, approved: true});
      assert(!appliedBackup.isError, textOf(appliedBackup));
      const backup = backupAbs + '.tutor-backup';
      fs.writeFileSync(backup, '{"padding":"' + 'z'.repeat(131080) + '"}');
      const appliedText = fs.readFileSync(backupAbs, 'utf8');
      const rbBackup = await c.call('tutor_client_setup', {operation: 'rollback', client: 'cursor', target: backupTarget, approved: true});
      assert(rbBackup.isError && /unreadable or oversized/i.test(textOf(rbBackup)), textOf(rbBackup));
      assert(fs.readFileSync(backupAbs, 'utf8') === appliedText && fs.existsSync(backup) && fs.existsSync(backupAbs + '.tutor-rollback.json'));
      const leftovers = fs.readdirSync(root).filter(n => n.startsWith('oversized-') && /\.tutor-(tmp|old)-/.test(n));
      assert(leftovers.length === 0, 'unexpected temp artifacts: ' + leftovers.join(', '));
      return 'config/marker/backup rejected';
    });
    await check('path traversal, command client apply, invalid JSON and unsupported client fail safely', async () => {
      const outside = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target: '../escape.json', approved: true});
      assert(outside.isError && /inside the configured root/i.test(textOf(outside))); assert(!fs.existsSync(path.join(root, '..', 'escape.json')));
      const cmd = await c.call('tutor_client_setup', {operation: 'apply', client: 'claude-code', approved: true});
      assert(cmd.isError && /command-configured|command/i.test(textOf(cmd)));
      fs.writeFileSync(path.join(root, 'bad.json'), '{not json');
      const bad = await c.call('tutor_client_setup', {operation: 'apply', client: 'cursor', target: 'bad.json', approved: true});
      assert(bad.isError && /not valid JSON/i.test(textOf(bad))); assert(fs.readFileSync(path.join(root, 'bad.json'), 'utf8') === '{not json');
      assert(!fs.existsSync(path.join(root, 'bad.json.tutor-rollback.json')));
      const unsupported = await c.call('tutor_client_setup', {operation: 'plan', client: 'unknown-client'});
      assert(unsupported.isError && /Unsupported client/i.test(textOf(unsupported)));
      return '4 rejections';
    });
  } finally { c.close(); }
  try { fs.rmSync(root, {recursive: true, force: true}); } catch {}
  console.log('CLIENT_SETUP_TESTS passed=' + passed + ' failed=' + failed);
  if (failed) process.exitCode = 1;
}
main().catch(e => { console.error(e && e.stack ? e.stack : e); process.exitCode = 1; });
