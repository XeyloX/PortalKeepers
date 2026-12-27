#!/usr/bin/env node
// Offline negative regression suite for the disposable uninstall independence gate.
// Uses only temporary fixture directories; never launches Unity or touches host configs.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {
  parseArgs,
  readCurrentVersion,
  validateArchive,
  detectStandaloneSupport,
  blockedReason,
  validateDisposable,
  isSafeRemovalTarget,
  validateFixtureSetup,
  validateTutorProbe,
  validateReferenceReport,
  validateBuildReport,
  validateSmokeResult,
  compareSmokeResults,
  snapshotGameAssets,
  compareAssetSnapshots,
  compareManifestAfterUninstall,
  scanBuildOutputs,
  compareManagedAssemblies,
  findProjectTutorResidue,
  cleanupFixtureTutorData,
  validateBuildReport as checkBuild,
  renderSummary,
  EVIDENCE_SCHEMA
} from './verify-uninstall-independence.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '..');
const harness = path.join(here, 'verify-uninstall-independence.mjs');
const version = readCurrentVersion(repoRoot);
const archive = path.join(repoRoot, 'TutorTools', 'Releases', 'com.tutorstudy.editor-' + version + '.tgz');
const stamp = new Date().toISOString().replace(/[-:]/g, '').replace(/\.\d+Z$/, 'Z') + '-' + crypto.randomBytes(4).toString('hex');
const tempRoot = path.join(os.tmpdir(), 'tutor-uninstall-gate-offline-' + stamp);

let passed = 0;
const failures = [];
function test(name, fn) {
  try {
    fn();
    passed++;
    console.log('PASS ' + name);
  } catch (error) {
    failures.push({name, error});
    console.error('FAIL ' + name + ': ' + error.message);
  }
}
function fresh(name) {
  const dir = path.join(tempRoot, name);
  fs.mkdirSync(dir, {recursive: true});
  return dir;
}
function write(file, content) {
  fs.mkdirSync(path.dirname(file), {recursive: true});
  fs.writeFileSync(file, content);
}
function writeJson(file, value) {
  write(file, JSON.stringify(value, null, 2) + '\n');
}
function validSmoke(prefix = 'check') {
  const checks = Array.from({length: 21}, (_, i) => ({
    name: prefix + '.' + i,
    passed: true,
    expected: 'e' + i,
    actual: 'a' + i
  }));
  return {
    schema: 'tutor-uninstall-smoke-1',
    allAssertionsPassed: true,
    totalChecks: checks.length,
    failedChecks: 0,
    scene: 'Gameplay',
    summary: 'ALL_PASS ' + checks.length + '/' + checks.length,
    checks
  };
}
function validBuild(output) {
  return {
    schema: 'tutor-uninstall-build-1',
    status: 'succeeded',
    unityVersion: '6000.3.28f1',
    scenePath: 'Assets/Scenes/Gameplay.unity',
    buildTarget: 'StandaloneWindows64',
    buildSupportAvailable: true,
    result: 'Succeeded',
    totalErrors: 0,
    totalWarnings: 0,
    totalSizeBytes: 100,
    executablePath: output,
    executableExists: true,
    error: ''
  };
}
function validProbe() {
  const runtimeChecks = Array.from({length: 10}, (_, i) => ({
    label: 'check ' + i, passed: true, kind: 'exists', target: 'Player',
    component: '', expected: 'x', actual: 'x', detail: 'Verified - ' + i
  }));
  return {
    schema: 'tutor-uninstall-tutor-probe-1',
    ok: true,
    unityVersion: '6000.3.28f1',
    tutorVersion: version,
    projectSchema: 'tutor-project-settings-1',
    packageRecord: 'com.tutorstudy.editor@' + version + ';source=Local;direct=true;dependencies=',
    packagePresent: true,
    editorSchema: 'tutor-inspection-1',
    editorScope: 'inspect.editor',
    hierarchyCount: 7,
    missingScriptCount: 0,
    brokenReferenceCount: 0,
    prefabAssetPath: 'Assets/Prefabs/CrystalPickup.prefab',
    prefabInstanceCount: 1,
    assetsSchema: 'tutor-inspection-1',
    assetsItemCount: 4,
    settingsSchema: 'tutor-inspection-1',
    settingsUnityVersionItem: 'application.unityVersion=6000.3.28f1',
    runtimeCheckCount: runtimeChecks.length,
    runtimeChecks,
    checks: [{name: 'probe', passed: true, detail: 'ok'}],
    error: ''
  };
}
function validReference() {
  const checks = Array.from({length: 25}, (_, i) => ({name: 'ref' + i, passed: true, expected: 'x', actual: 'x'}));
  return {
    schema: 'tutor-uninstall-reference-1',
    ok: true,
    unityVersion: '6000.3.28f1',
    scenePath: 'Assets/Scenes/Gameplay.unity',
    prefabPath: 'Assets/Prefabs/CrystalPickup.prefab',
    missingScriptCount: 0,
    brokenReferenceCount: 0,
    checkCount: checks.length,
    prefabInstanceLinked: true,
    prefabAssetPath: 'Assets/Prefabs/CrystalPickup.prefab',
    error: '',
    hierarchy: ['Player', 'LevelRoot/CrystalPickup'],
    checks
  };
}

try {
  test('CLI --help exits zero without launching Unity', () => {
    const r = spawnSync(process.execPath, [harness, '--help'], {encoding: 'utf8', timeout: 15000});
    assert.equal(r.status, 0);
    assert.match(r.stdout, /disposable uninstall independence gate/i);
    assert.equal(r.stderr, '');
  });

  test('CLI rejects repository/unsafe work root before launching Unity', () => {
    const r = spawnSync(process.execPath, [harness, '--work', repoRoot], {encoding: 'utf8', timeout: 15000});
    assert.notEqual(r.status, 0);
    assert.match(r.stderr, /UNSAFE_ROOTS|outside the repository|protected directory/i);
  });

  test('parseArgs accepts supported flags and rejects unknown/missing values', () => {
    const parsed = parseArgs(['--unity', 'u', '--archive', 'a', '--work', 'w', '--evidence', 'e', '--keep']);
    assert.deepEqual(parsed, {unity: 'u', archive: 'a', work: 'w', evidence: 'e', keep: true, help: false});
    assert.equal(parseArgs(['--help']).help, true);
    assert.throws(() => parseArgs(['--unknown']), /Unknown argument/);
    assert.throws(() => parseArgs(['--work']), /Missing value/);
  });

  test('validateDisposable rejects repo, sensitive, root, and mis-nested paths', () => {
    const base = path.join(tempRoot, 'disposable');
    const run = path.join(base, 'run-1');
    const project = path.join(run, 'project');
    const config = path.join(run, 'config');
    const backup = path.join(run, 'backups');
    const ok = validateDisposable({repoRoot, baseWork: base, runRoot: run, projectRoot: project,
      configRoot: config, backupRoot: backup});
    assert.equal(ok.ok, true, ok.failures.join('; '));
    const bad = [
      {baseWork: repoRoot},
      {baseWork: path.join(repoRoot, 'TutorTools')},
      {baseWork: path.join(tempRoot, 'UnityTutorSandbox')},
      {baseWork: path.join(tempRoot, 'PortalKeepers')},
      {baseWork: path.join(tempRoot, 'Gates')},
      {runRoot: path.join(tempRoot, 'outside')},
      {projectRoot: path.join(tempRoot, 'outside-project')},
      {configRoot: path.join(project, 'config')},
      {backupRoot: path.join(config, 'backups')}
    ];
    for (const override of bad) {
      const result = validateDisposable({repoRoot, baseWork: base, runRoot: run, projectRoot: project,
        configRoot: config, backupRoot: backup, ...override});
      assert.equal(result.ok, false, 'expected rejection for ' + JSON.stringify(override));
      assert.ok(result.failures.length > 0);
    }
  });

  test('isSafeRemovalTarget rejects parent/outside/repo/sensitive targets', () => {
    const parent = fresh('safe-removal-parent');
    const inside = path.join(parent, 'child');
    fs.mkdirSync(inside);
    assert.equal(isSafeRemovalTarget(inside, {allowedParent: parent, repoRoot}), true);
    assert.equal(isSafeRemovalTarget(parent, {allowedParent: parent, repoRoot}), false);
    assert.equal(isSafeRemovalTarget(path.join(parent, '..', 'other'), {allowedParent: parent, repoRoot}), false);
    assert.equal(isSafeRemovalTarget(path.join(parent, 'UnityTutorSandbox', 'x'), {allowedParent: parent, repoRoot}), false);
    assert.equal(isSafeRemovalTarget(path.join(repoRoot, 'Library', 'x'), {allowedParent: parent, repoRoot}), false);
  });

  test('validateArchive accepts the actual release archive and rejects tampering', () => {
    const ok = validateArchive(archive, {expectedVersion: version});
    assert.equal(ok.ok, true, ok.failures.join('; '));
    assert.equal(ok.manifestRecorded, true);
    assert.equal(ok.version, version);
    assert.equal(ok.bytes, 589957);
    assert.equal(ok.sha256, 'bfcd7fffd7fb5903f4b874cd5542ab7ddee102de3acd01d577ac06da3db6ad4c');
    const missing = validateArchive(path.join(tempRoot, 'missing.tgz'), {expectedVersion: version});
    assert.equal(missing.ok, false);
    const wrongVersion = validateArchive(archive, {expectedVersion: '9.9.9'});
    assert.equal(wrongVersion.ok, false);
    const manifest = JSON.parse(fs.readFileSync(path.join(repoRoot, 'TutorTools', 'release-manifest.json'), 'utf8'));
    const badManifest = JSON.parse(JSON.stringify(manifest));
    const release = badManifest.releases.find(r => r.version === version);
    release.sha256 = '0'.repeat(64);
    const badManifestPath = path.join(fresh('bad-archive-manifest'), 'manifest.json');
    writeJson(badManifestPath, badManifest);
    const mismatch = validateArchive(archive, {expectedVersion: version, manifestPath: badManifestPath});
    assert.equal(mismatch.ok, false);
    assert.ok(mismatch.failures.some(f => /sha256 mismatch/.test(f)));
    const tampered = path.join(fresh('tampered-archive'), 'archive.tgz');
    const bytes = fs.readFileSync(archive);
    bytes[bytes.length - 1] ^= 0xff;
    fs.writeFileSync(tampered, bytes);
    assert.equal(validateArchive(tampered, {expectedVersion: version}).ok, false);
  });

  test('missing editor or build support classifies as blocked', () => {
    const fakeDir = fresh('blocked-unity');
    const missingExe = path.join(fakeDir, 'Unity.exe');
    const missing = detectStandaloneSupport(missingExe);
    assert.equal(missing.editorExists, false);
    assert.equal(missing.buildSupportPresent, false);
    assert.match(blockedReason({unityExe: missingExe, ...missing}), /not found/i);
    write(missingExe, 'fake editor');
    const noSupport = detectStandaloneSupport(missingExe);
    assert.equal(noSupport.editorExists, true);
    assert.equal(noSupport.buildSupportPresent, false);
    assert.match(blockedReason({unityExe: missingExe, ...noSupport}), /build support module/i);
    fs.mkdirSync(path.join(fakeDir, 'Data', 'PlaybackEngines', 'windowsstandalonesupport'), {recursive: true});
    const supported = detectStandaloneSupport(missingExe);
    assert.equal(supported.buildSupportPresent, true);
    assert.equal(blockedReason({unityExe: missingExe, ...supported}), '');
  });

  test('CLI reports blocked with evidence when editor is missing', () => {
    const blockedWork = fresh('cli-blocked-work');
    const blockedEvidence = fresh('cli-blocked-evidence');
    const r = spawnSync(process.execPath, [
      harness,
      '--unity', path.join(tempRoot, 'no-such-editor', 'Unity.exe'),
      '--work', blockedWork,
      '--evidence', blockedEvidence
    ], {encoding: 'utf8', timeout: 30000});
    assert.equal(r.status, 2, r.stdout + r.stderr);
    const evidenceFile = path.join(blockedEvidence, 'uninstall-independence-evidence.json');
    assert.equal(fs.existsSync(evidenceFile), true);
    const evidence = JSON.parse(fs.readFileSync(evidenceFile, 'utf8'));
    assert.equal(evidence.schema, EVIDENCE_SCHEMA);
    assert.equal(evidence.status, 'blocked');
    assert.match(evidence.blocker, /not found/i);
    assert.equal(evidence.cleanup.runRootRemoved, false);
    assert.equal(fs.readdirSync(blockedWork).length, 0);
    assert.match(fs.readFileSync(path.join(blockedEvidence, 'summary.txt'), 'utf8'), /status: blocked/);
  });

  test('CLI reports blocked when editor exists without standalone build support', () => {
    const fakeEditorRoot = fresh('cli-fake-editor');
    const fakeExe = path.join(fakeEditorRoot, 'Unity.exe');
    write(fakeExe, 'fake');
    const blockedWork = fresh('cli-support-work');
    const blockedEvidence = fresh('cli-support-evidence');
    const r = spawnSync(process.execPath, [
      harness, '--unity', fakeExe, '--work', blockedWork, '--evidence', blockedEvidence
    ], {encoding: 'utf8', timeout: 30000});
    assert.equal(r.status, 2, r.stdout + r.stderr);
    const evidence = JSON.parse(fs.readFileSync(
      path.join(blockedEvidence, 'uninstall-independence-evidence.json'), 'utf8'));
    assert.equal(evidence.status, 'blocked');
    assert.match(evidence.blocker, /build support module/i);
    assert.equal(evidence.environment.unity.buildSupportPresent, false);
    assert.equal(fs.readdirSync(blockedWork).length, 0);
  });

  test('fixture setup validation rejects failure/missing fields', () => {
    const good = {
      schema: 'tutor-uninstall-fixture-setup-1', ok: true, unityVersion: '6000.3.28f1',
      scenePath: 'Assets/Scenes/Gameplay.unity', prefabPath: 'Assets/Prefabs/CrystalPickup.prefab',
      objectCount: 5, error: ''
    };
    assert.equal(validateFixtureSetup(good).ok, true);
    assert.equal(validateFixtureSetup({...good, ok: false}).ok, false);
    assert.equal(validateFixtureSetup({...good, objectCount: 1}).ok, false);
    assert.equal(validateFixtureSetup(null).ok, false);
  });

  test('Tutor probe validation rejects broken/missing evidence', () => {
    const good = validProbe();
    assert.equal(validateTutorProbe(good, version).ok, true, validateTutorProbe(good, version).failures.join('; '));
    assert.equal(validateTutorProbe({...good, ok: false}, version).ok, false);
    assert.equal(validateTutorProbe({...good, missingScriptCount: 1}, version).ok, false);
    assert.equal(validateTutorProbe({...good, tutorVersion: '0.0.1'}, version).ok, false);
    const badRuntime = JSON.parse(JSON.stringify(good));
    badRuntime.runtimeChecks[3].passed = false;
    assert.equal(validateTutorProbe(badRuntime, version).ok, false);
    assert.equal(validateTutorProbe({...good, packageRecord: 'com.other@1.0.0', packagePresent: false}, version).ok, false);
  });

  test('reference verification rejects missing scripts/broken references', () => {
    const good = validReference();
    assert.equal(validateReferenceReport(good).ok, true);
    assert.equal(validateReferenceReport({...good, missingScriptCount: 2}).ok, false);
    assert.equal(validateReferenceReport({...good, brokenReferenceCount: 1}).ok, false);
    assert.equal(validateReferenceReport({...good, prefabInstanceLinked: false}).ok, false);
    const badChecks = JSON.parse(JSON.stringify(good));
    badChecks.checks[5].passed = false;
    assert.equal(validateReferenceReport(badChecks).ok, false);
  });

  test('build report validation accepts only succeeded executable output', () => {
    const out = path.join(tempRoot, 'build', 'IndependenceFixture.exe');
    const good = validBuild(out);
    assert.equal(checkBuild(good, out).ok, true);
    assert.equal(checkBuild({...good, status: 'failed'}, out).ok, false);
    assert.equal(checkBuild({...good, status: 'blocked', buildSupportAvailable: false}, out).ok, false);
    assert.equal(checkBuild({...good, totalErrors: 1}, out).ok, false);
    assert.equal(checkBuild({...good, executableExists: false}, out).ok, false);
    assert.equal(checkBuild(good, path.join(tempRoot, 'build', 'Other.exe')).ok, false);
  });

  test('smoke validation and equivalence detect changed/missing/extra checks', () => {
    const good = validSmoke();
    assert.equal(validateSmokeResult(good).ok, true);
    assert.equal(validateSmokeResult({...good, allAssertionsPassed: false}).ok, false);
    const failed = JSON.parse(JSON.stringify(good));
    failed.checks[2].passed = false;
    failed.failedChecks = 1;
    failed.allAssertionsPassed = false;
    failed.summary = 'FAILED 20/21';
    assert.equal(validateSmokeResult(failed).ok, false);
    assert.equal(validateSmokeResult({...good, totalChecks: 3, checks: good.checks.slice(0, 3),
      summary: 'ALL_PASS 3/3'}).ok, false);
    assert.equal(compareSmokeResults(good, JSON.parse(JSON.stringify(good))).ok, true);
    const changed = JSON.parse(JSON.stringify(good));
    changed.checks[4].actual = 'changed';
    const cmpChanged = compareSmokeResults(good, changed);
    assert.equal(cmpChanged.ok, false);
    assert.ok(cmpChanged.failures.some(f => /check changed/.test(f)));
    const missingCheck = JSON.parse(JSON.stringify(good));
    missingCheck.checks.pop();
    missingCheck.totalChecks--;
    missingCheck.summary = 'ALL_PASS ' + missingCheck.totalChecks + '/' + missingCheck.totalChecks;
    assert.equal(compareSmokeResults(good, missingCheck).ok, false);
    const extra = JSON.parse(JSON.stringify(good));
    extra.checks.push({name: 'extra', passed: true, expected: 'e', actual: 'a'});
    extra.totalChecks++;
    extra.summary = 'ALL_PASS ' + extra.totalChecks + '/' + extra.totalChecks;
    assert.equal(compareSmokeResults(good, extra).ok, false);
  });

  test('game asset hash snapshots detect changed/missing/added files', () => {
    const project = fresh('asset-snapshot-project');
    write(path.join(project, 'Assets', 'Gameplay', 'PlayerMotor.cs'), 'class A {}\n');
    write(path.join(project, 'Assets', 'Scenes', 'Gameplay.unity'), 'scene\n');
    write(path.join(project, 'Assets', 'Prefabs', 'CrystalPickup.prefab'), 'prefab\n');
    const before = snapshotGameAssets(project);
    assert.equal(before.totalFiles, 3);
    const same = compareAssetSnapshots(before, snapshotGameAssets(project));
    assert.equal(same.ok, true);
    write(path.join(project, 'Assets', 'Gameplay', 'PlayerMotor.cs'), 'class A { int changed; }\n');
    const changed = compareAssetSnapshots(before, snapshotGameAssets(project));
    assert.equal(changed.ok, false);
    assert.ok(changed.changed.includes('Assets/Gameplay/PlayerMotor.cs'));
    fs.rmSync(path.join(project, 'Assets', 'Scenes', 'Gameplay.unity'));
    const missing = compareAssetSnapshots(before, snapshotGameAssets(project));
    assert.equal(missing.ok, false);
    assert.ok(missing.missing.includes('Assets/Scenes/Gameplay.unity'));
    write(path.join(project, 'Assets', 'Prefabs', 'Extra.prefab'), 'extra\n');
    const added = compareAssetSnapshots(before, snapshotGameAssets(project));
    assert.equal(added.ok, false);
    assert.ok(added.added.includes('Assets/Prefabs/Extra.prefab'));
  });

  test('manifest diff requires removing only Tutor dependency and preserving all else', () => {
    const before = {dependencies: {
      'com.tutorstudy.editor': 'file:C:/scoped/archive.tgz',
      'com.unity.modules.physics': '1.0.0',
      'com.unity.modules.ai': '1.0.0'
    }};
    const after = {dependencies: {
      'com.unity.modules.physics': '1.0.0',
      'com.unity.modules.ai': '1.0.0'
    }};
    assert.equal(compareManifestAfterUninstall(before, after).ok, true);
    assert.equal(compareManifestAfterUninstall(before, before).ok, false);
    assert.equal(compareManifestAfterUninstall(before, {dependencies: {
      'com.unity.modules.physics': '1.0.0'
    }}).ok, false);
    assert.equal(compareManifestAfterUninstall(before, {dependencies: {
      'com.unity.modules.physics': '1.0.0',
      'com.unity.modules.ai': '1.0.1'
    }}).ok, false);
    assert.equal(compareManifestAfterUninstall(before, {dependencies: {
      'com.unity.modules.physics': '1.0.0',
      'com.unity.modules.ai': '1.0.0',
      'com.unity.modules.extra': '1.0.0'
    }}).ok, false);
    assert.equal(compareManifestAfterUninstall(before, {dependencies: {
      'com.unity.modules.physics': '1.0.0',
      'com.unity.modules.ai': '1.0.0',
      'com.tutorstudy.editor': 'file:C:/scoped/archive.tgz'
    }}).ok, false);
    assert.equal(compareManifestAfterUninstall(
      {...before, testables: ['x']},
      {...after, testables: ['y']}).ok, false);
  });

  test('build scan detects Tutor paths/content and synthetic canaries in ASCII or UTF-16', () => {
    const canary = 'synthetic-tutor-canary-abc123';
    const clean = fresh('build-scan-clean');
    const dll = path.join(clean, 'IndependenceFixture_Data', 'Managed', 'Assembly-CSharp.dll');
    write(dll, Buffer.from('ordinary game assembly content'));
    const ok = scanBuildOutputs(clean, {canaries: [canary]});
    assert.equal(ok.ok, true, JSON.stringify(ok.findings));
    assert.equal(ok.filesScanned, 1);
    assert.deepEqual(ok.managedAssemblies.map(a => path.basename(a.file)), ['Assembly-CSharp.dll']);
    const missing = scanBuildOutputs(path.join(tempRoot, 'does-not-exist-build'));
    assert.equal(missing.ok, false);

    const tutorPath = fresh('build-scan-path');
    write(path.join(tutorPath, 'IndependenceFixture_Data', 'Managed', 'TutorStudy.Editor.dll'), 'assembly');
    const pathScan = scanBuildOutputs(tutorPath);
    assert.equal(pathScan.ok, false);
    assert.ok(pathScan.findings.some(f => f.type === 'path'));

    const tutorContent = fresh('build-scan-content');
    write(path.join(tutorContent, 'IndependenceFixture_Data', 'Managed', 'Assembly-CSharp.dll'),
      Buffer.from('prefix TutorStudy.Editor suffix'));
    const contentScan = scanBuildOutputs(tutorContent);
    assert.equal(contentScan.ok, false);
    assert.ok(contentScan.findings.some(f => f.type === 'content' && /TutorStudy/.test(f.detail)));

    const utf16 = fresh('build-scan-utf16');
    write(path.join(utf16, 'IndependenceFixture_Data', 'Managed', 'Assembly-CSharp.dll'),
      Buffer.from('x' + canary + 'y', 'utf16le'));
    const utf16Scan = scanBuildOutputs(utf16, {canaries: [canary]});
    assert.equal(utf16Scan.ok, false);
    assert.ok(utf16Scan.findings.some(f => f.type === 'content-utf16' && f.detail.includes(canary)));

    const canaryFile = fresh('build-scan-canary-file');
    write(path.join(canaryFile, canary + '.txt'), 'secret');
    const canaryPathScan = scanBuildOutputs(canaryFile, {canaries: [canary]});
    assert.equal(canaryPathScan.ok, false);
    assert.ok(canaryPathScan.findings.some(f => f.type === 'path' && f.file.includes(canary)));
  });

  test('managed assembly comparison detects missing/extra/game assembly/Tutor assembly', () => {
    const a = [{file: 'Fixture_Data/Managed/Assembly-CSharp.dll'}, {file: 'Fixture_Data/Managed/UnityEngine.CoreModule.dll'}];
    const b = JSON.parse(JSON.stringify(a));
    assert.equal(compareManagedAssemblies(a, b).ok, true);
    assert.equal(compareManagedAssemblies(a, [a[0]]).ok, false);
    assert.equal(compareManagedAssemblies(a, [...b, {file: 'Fixture_Data/Managed/Extra.dll'}]).ok, false);
    assert.equal(compareManagedAssemblies(a, [...b, {file: 'Fixture_Data/Managed/TutorStudy.Editor.dll'}]).ok, false);
    assert.equal(compareManagedAssemblies([a[1]], [...b.slice(1)]).ok, false);
  });

  test('project Tutor residue detector catches manifest/cache/assembly/stale paths', () => {
    const cleanProject = fresh('residue-clean-project');
    writeJson(path.join(cleanProject, 'Packages', 'manifest.json'), {dependencies: {
      'com.unity.modules.physics': '1.0.0'
    }});
    writeJson(path.join(cleanProject, 'Packages', 'packages-lock.json'), {dependencies: {
      'com.unity.modules.physics': {version: '1.0.0'}
    }});
    write(path.join(cleanProject, 'Library', 'ScriptAssemblies', 'Assembly-CSharp.dll'),
      Buffer.from('ordinary assembly'));
    assert.equal(findProjectTutorResidue(cleanProject).ok, true);

    const dirtyManifest = fresh('residue-dirty-manifest');
    writeJson(path.join(dirtyManifest, 'Packages', 'manifest.json'), {dependencies: {
      'com.tutorstudy.editor': 'file:C:/x.tgz'
    }});
    assert.equal(findProjectTutorResidue(dirtyManifest).ok, false);

    const dirtyLock = fresh('residue-dirty-lock');
    writeJson(path.join(dirtyLock, 'Packages', 'manifest.json'), {dependencies: {}});
    writeJson(path.join(dirtyLock, 'Packages', 'packages-lock.json'), {dependencies: {
      'com.tutorstudy.editor': {version: '1.37.1'}
    }});
    assert.equal(findProjectTutorResidue(dirtyLock).ok, false);

    const dirtyCache = fresh('residue-dirty-cache');
    writeJson(path.join(dirtyCache, 'Packages', 'manifest.json'), {dependencies: {}});
    fs.mkdirSync(path.join(dirtyCache, 'Library', 'PackageCache', 'com.tutorstudy.editor@abc'), {recursive: true});
    assert.equal(findProjectTutorResidue(dirtyCache).ok, false);

    const dirtyAssembly = fresh('residue-dirty-assembly');
    writeJson(path.join(dirtyAssembly, 'Packages', 'manifest.json'), {dependencies: {}});
    write(path.join(dirtyAssembly, 'Library', 'ScriptAssemblies', 'Assembly-CSharp-Editor.dll'),
      Buffer.from('stale TutorStudy.Editor reference'));
    assert.equal(findProjectTutorResidue(dirtyAssembly).ok, false);

    const dirtyPath = fresh('residue-dirty-path');
    writeJson(path.join(dirtyPath, 'Packages', 'manifest.json'), {dependencies: {}});
    fs.mkdirSync(path.join(dirtyPath, 'Assets', 'TutorGateProbe'), {recursive: true});
    assert.equal(findProjectTutorResidue(dirtyPath).ok, false);
  });

  test('fixture cleanup removes only transient Tutor artifacts and preserves game files', () => {
    const project = fresh('cleanup-project');
    const gameFile = path.join(project, 'Assets', 'Gameplay', 'PlayerMotor.cs');
    write(gameFile, 'class Gameplay {}\n');
    writeJson(path.join(project, 'Packages', 'manifest.json'), {dependencies: {}});
    for (const relative of ['Assets/TutorGateProbe/Editor/TutorGateProbe.cs', 'Assets/TutorGateProbe.meta',
      'Library/PackageCache/com.tutorstudy.editor@x/a', 'Library/PackageManager/projectState.json',
      'Library/ScriptAssemblies/Assembly-CSharp.dll', 'Library/Bee/state', 'Library/TutorStudy/gate-canary.txt',
      'Library/UnityTutor/evidence.txt', 'UserSettings/TutorStudy/gate-canary.json',
      'Packages/packages-lock.json']) write(path.join(project, relative), 'x');
    const result = cleanupFixtureTutorData(project);
    assert.equal(fs.readFileSync(gameFile, 'utf8'), 'class Gameplay {}\n');
    assert.equal(fs.existsSync(path.join(project, 'Packages', 'manifest.json')), true);
    for (const relative of ['Assets/TutorGateProbe', 'Assets/TutorGateProbe.meta',
      'Library/PackageCache', 'Library/PackageManager', 'Library/ScriptAssemblies', 'Library/Bee',
      'Library/TutorStudy', 'Library/UnityTutor', 'UserSettings/TutorStudy',
      'Packages/packages-lock.json']) {
      assert.equal(fs.existsSync(path.join(project, relative)), false, relative + ' should be removed');
      assert.ok(result.removed.includes(relative), relative + ' should be recorded removed');
    }
    assert.equal(fs.existsSync(gameFile), true);
  });

  test('summary renderer reports blocked/failed and scope exclusions honestly', () => {
    const summary = renderSummary({
      schema: EVIDENCE_SCHEMA, status: 'blocked', generatedUtc: 't', completedUtc: 't',
      blocker: 'build support missing', summary: 'BLOCKED: build support missing',
      checkSummary: {total: 2, passed: 1, failed: 1},
      checks: [], failures: ['editor.buildSupport: blocked'],
      cleanup: {retained: false, removed: []},
      scope: {excluded: ['No public registry or distribution publication.']},
      environment: {}, fixture: {}
    });
    assert.match(summary, /status: blocked/);
    assert.match(summary, /blocker: build support missing/);
    assert.match(summary, /No public registry or distribution publication/);
  });
} finally {
  try { fs.rmSync(tempRoot, {recursive: true, force: true}); } catch {}
}

console.log('Offline uninstall independence tests: ' + passed + ' passed, ' + failures.length + ' failed.');
if (failures.length) {
  for (const failure of failures) console.error('FAILED ' + failure.name + ': ' + failure.error.stack);
  process.exitCode = 1;
}
