#!/usr/bin/env node
// Offline project-intelligence regression. Compiles the Unity-free core with
// the local dotnet SDK in a disposable temp project and verifies observed vs
// inferred evidence, retrieval, relationships, affected systems and bounds.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '..');
const studyDir = path.join(repoRoot, 'Assets', 'Editor', 'TutorStudy');
const files = [
  'TutorSourceIndexModels.cs',
  'TutorProjectIntelligence.cs'
];
const probe = spawnSync('dotnet', ['--version'], {encoding: 'utf8', timeout: 30000, windowsHide: true});
if (probe.status !== 0) {
  console.error('PROJECT_INTELLIGENCE_OFFLINE_FAIL dotnet SDK is required for this offline C# regression.');
  process.exit(1);
}
const fixture = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-project-intelligence-offline-'));
const xml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const csproj = `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
${files.map(f => `    <Compile Include="${xml(path.join(studyDir, f))}" />`).join('\n')}
  </ItemGroup>
</Project>
`;
const program = String.raw`using System;
using System.Collections.Generic;
using System.Linq;
using TutorStudy;

internal static class Program
{
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("ASSERT: " + message);
    }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("ASSERT: expected " + typeof(T).Name + ": " + message);
    }

    private static TutorProjectIntelligenceAffected Affected(TutorProjectIntelligenceReport report, string id)
    {
        return report.affected.FirstOrDefault(a => a.id == id);
    }

    private static SourceIndexReport SyntheticSource()
    {
        var source = new SourceIndexReport { revision = 2, filesIndexed = 3, typeCount = 3, bounded = true, readOnly = true };
        source.changes = new[] {
            new SourceIndexChange { kind = "added", path = "Assets/Scripts/HUDController.cs", revision = 1, afterSha256 = "a", bytesAfter = 10 },
            new SourceIndexChange { kind = "modified", path = "Assets/Scripts/PlayerStats.cs", revision = 2, afterSha256 = "b", bytesAfter = 20 }
        };
        source.types = new[] {
            new SourceIndexType { key = "Game.PlayerStats", fullName = "Game.PlayerStats", name = "PlayerStats", kind = "class", sourceFiles = new[] { "Assets/Scripts/PlayerStats.cs" }, referencedBy = new[] { "Game.PlayerController" }, memberCount = 2 },
            new SourceIndexType { key = "Game.PlayerController", fullName = "Game.PlayerController", name = "PlayerController", kind = "class", isUnityBehaviour = true,
                baseChain = new[] { "UnityEngine.MonoBehaviour", "UnityEngine.Rigidbody" }, sourceFiles = new[] { "Assets/Scripts/PlayerController.cs" },
                dependsOn = new[] { "Game.PlayerStats" }, referencedBy = new[] { "Game.HUDController" }, lifecycleHooks = new[] { "Update" }, memberCount = 3,
                members = new[] { new SourceIndexSymbol { name = "Jump" }, new SourceIndexSymbol { name = "Move" } } },
            new SourceIndexType { key = "Game.HUDController", fullName = "Game.HUDController", name = "HUDController", kind = "class", isUnityBehaviour = true,
                baseChain = new[] { "UnityEngine.MonoBehaviour" }, sourceFiles = new[] { "Assets/Scripts/HUDController.cs" }, dependsOn = new[] { "Game.PlayerController" }, memberCount = 1 }
        };
        source.references = new[] {
            new SourceIndexReference { fromType = "Game.PlayerController", toType = "Game.PlayerStats", confidence = "resolved", resolved = true, kind = "type", line = 7 },
            new SourceIndexReference { fromType = "Game.HUDController", toType = "Game.PlayerController", confidence = "resolved", resolved = true, kind = "type", line = 4 }
        };
        return source;
    }

    private static List<TutorProjectIntelligenceWiring> SyntheticWiring()
    {
        return new List<TutorProjectIntelligenceWiring> {
            new TutorProjectIntelligenceWiring { scriptPath = "Assets/Scripts/PlayerController.cs", assetPath = "Assets/Prefabs/Player.prefab", assetKind = "prefab", line = 12 },
            new TutorProjectIntelligenceWiring { scriptPath = "Assets/Scripts/PlayerController.cs", assetPath = "Assets/Scenes/Game.unity", assetKind = "scene", line = 5 },
            new TutorProjectIntelligenceWiring { scriptPath = "Assets/Scripts/PlayerStats.cs", assetPath = "Assets/Prefabs/Player.prefab", assetKind = "prefab", line = 22 }
        };
    }

    private static List<TutorProjectIntelligenceLiveComponent> SyntheticLive()
    {
        return new List<TutorProjectIntelligenceLiveComponent> {
            new TutorProjectIntelligenceLiveComponent { objectPath = "Player", prefabPath = "Assets/Prefabs/Player.prefab", componentType = "PlayerController",
                fullName = "Game.PlayerController", typeKey = "Game.PlayerController", sourcePath = "Assets/Scripts/PlayerController.cs", enabled = true },
            new TutorProjectIntelligenceLiveComponent { objectPath = "Main Camera", componentType = "Camera", fullName = "UnityEngine.Camera", enabled = true }
        };
    }

    private static TutorProjectIntelligenceReport Synthetic()
    {
        return TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "all", "", SyntheticWiring(), SyntheticLive(), "offline", "2026-01-01T00:00:00.0000000Z");
    }

    public static int Main()
    {
        var report = Synthetic();
        Assert(report.schema == "tutor-project-intelligence-1", "schema constant");
        Assert(report.readOnly && report.bounded && report.sourceRevision == 2, "read-only bounded source revision");
        Assert(report.affectedBasis == "latest-change-revision" && report.latestChangeRevision == 2 && report.changes.Length == 1, "latest change window");
        Assert(report.changes[0].path == "Assets/Scripts/PlayerStats.cs", "latest change path");
        Assert(report.evidenceObserved > 0 && report.evidenceInferred > 0, "observed and inferred evidence counts");
        Assert(report.evidence.All(e => e.evidence == "observed" || e.evidence == "inferred"), "evidence basis labels");

        var changed = Affected(report, "changed-scripts");
        Assert(changed != null && changed.evidence == "observed" && changed.basis == "source-change-tracker" && changed.subjects.Any(s => s.StartsWith("Game.PlayerStats")), "changed script observed");
        var dependent = Affected(report, "dependent-scripts");
        Assert(dependent != null && dependent.evidence == "inferred" && dependent.basis == "source-name-resolution" && dependent.subjects.Any(s => s.StartsWith("Game.PlayerController")), "dependent script inferred");
        Assert(!dependent.subjects.Any(s => s.Contains("HUDController")), "one-hop affected limit");
        Assert(Affected(report, "prefab-assets") != null && Affected(report, "prefab-assets").evidence == "observed", "affected prefab observed");
        Assert(Affected(report, "scene-assets") != null && Affected(report, "scene-assets").evidence == "observed", "affected scene observed");
        var liveChanged = Affected(report, "live-components");
        Assert(liveChanged != null && liveChanged.evidence == "observed" && liveChanged.subjects.Any(s => s.Contains("Game.PlayerController")) && !liveChanged.subjects.Any(s => s.Contains("Camera")), "affected live component observed only");
        var domain = Affected(report, "domain.physics-movement");
        Assert(domain != null && domain.evidence == "inferred" && domain.confidence == "low" && domain.basis == "component-type-hint", "domain hint explicitly inferred low confidence");
        Assert(report.affected.All(a => !string.IsNullOrEmpty(a.reason)), "affected reasons present");

        Assert(report.relationships.Any(r => r.kind == "script-component" && r.evidence == "observed" && r.to == "Game.PlayerController"), "script component relationship");
        Assert(report.relationships.Any(r => r.kind == "script-prefab" && r.evidence == "observed" && r.basis == "saved-asset-guid" && r.to == "Assets/Prefabs/Player.prefab"), "script prefab relationship");
        Assert(report.relationships.Any(r => r.kind == "script-scene" && r.evidence == "observed" && r.to == "Assets/Scenes/Game.unity"), "script scene relationship");
        Assert(report.relationships.Any(r => r.kind == "component-object" && r.evidence == "observed" && r.basis == "live-editor" && r.to == "Player"), "live component relationship");
        Assert(report.relationships.Any(r => r.kind == "prefab-object" && r.evidence == "observed" && r.to == "Player"), "live prefab relationship");
        Assert(report.relationships.Any(r => r.kind == "type-dependency" && r.evidence == "inferred" && r.from == "Game.PlayerController" && r.to == "Game.PlayerStats"), "inferred dependency relationship");
        Assert(report.evidence.Any(e => e.kind == "live-component" && e.subject.Contains("UnityEngine.Camera")), "unaffected camera observed in all scope");

        var member = TutorProjectIntelligenceCore.Build(SyntheticSource(), "Jump", "all", "", null, null, "offline", "t");
        Assert(member.query == "Jump" && member.evidence.Any(e => e.subject == "Game.PlayerController"), "member query retrieves declaring script");
        var miss = TutorProjectIntelligenceCore.Build(SyntheticSource(), "NoSuchSymbol140", "all", "", null, null, "offline", "t");
        Assert(miss.evidence.Length == 0 && miss.relationships.Length == 0 && miss.affected.Length == 0 && miss.changes.Length == 1, "unmatched query yields bounded empty retrieval");
        var scripts = TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "scripts", "", SyntheticWiring(), SyntheticLive(), "offline", "t");
        Assert(scripts.evidence.All(e => e.kind != "live-component"), "scripts scope excludes live components");
        var prefabs = TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "prefabs", "", SyntheticWiring(), SyntheticLive(), "offline", "t");
        Assert(prefabs.relationships.Any(r => r.kind == "script-prefab") && prefabs.relationships.All(r => r.kind != "script-scene"), "prefabs scope relationship filter");
        var affectedScope = TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "affected", "", SyntheticWiring(), SyntheticLive(), "offline", "t");
        Assert(affectedScope.evidence.All(e => e.path != "" || e.kind != "live-component" || e.subject.Contains("PlayerController")), "affected scope excludes unaffected live camera");
        Assert(!affectedScope.evidence.Any(e => e.subject.Contains("UnityEngine.Camera")), "unaffected camera excluded from affected scope");
        Assert(affectedScope.affected.Length > 0 && affectedScope.evidence.All(e => e.kind == "script-wiring" || e.kind == "live-component" || e.kind == "source-dependency" || e.kind == "script-type"), "affected scope evidence limited to affected-related kinds");

        var since = TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "all", "1", SyntheticWiring(), SyntheticLive(), "offline", "t");
        Assert(since.affectedBasis == "since-revision" && since.sinceRevision == "1" && since.changes.Length == 1 && since.changes[0].revision == 2, "sinceRevision window");
        var none = TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "all", "2", SyntheticWiring(), SyntheticLive(), "offline", "t");
        Assert(none.affectedBasis == "since-revision" && none.changes.Length == 0 && none.affected.Length == 0, "up-to-date sinceRevision has no affected claims");
        Assert(Synthetic().initialIndex == false, "non-initial revision");

        var initialSource = new SourceIndexReport { revision = 1, filesIndexed = 1, bounded = true, readOnly = true };
        initialSource.types = new[] { new SourceIndexType { key = "A", fullName = "A", name = "A", isUnityBehaviour = true, sourceFiles = new[] { "Assets/A.cs" } } };
        var initial = TutorProjectIntelligenceCore.Build(initialSource, "", "all", "", null, null, "offline", "t");
        Assert(initial.initialIndex && initial.affectedBasis == "initial-index" && initial.affected.Length == 0 && initial.limitations.Any(l => l.Contains("Initial source index")), "initial index has no affected claims");

        var unsafeWiring = new List<TutorProjectIntelligenceWiring> { new TutorProjectIntelligenceWiring { scriptPath = "../Outside.cs", assetPath = "Assets/Bad.prefab", assetKind = "prefab" } };
        var unsafeReport = TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "all", "", unsafeWiring, null, "offline", "t");
        Assert(unsafeReport.relationships.All(r => r.kind != "script-prefab") && unsafeReport.limitations.Any(l => l.Contains("Unsafe or non-relative")), "unsafe wiring rejected");

        Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "buttons", "", null, null, "offline", "t"), "invalid scope");
        Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "all", "abc", null, null, "offline", "t"), "invalid sinceRevision");
        Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(SyntheticSource(), "", "all", "99", null, null, "offline", "t"), "sinceRevision newer than source");
        Throws<ArgumentException>(() => TutorProjectIntelligenceCore.Build(SyntheticSource(), new string('x', 129), "all", "", null, null, "offline", "t"), "query too long");

        var huge = new SourceIndexReport { revision = 1, bounded = true, readOnly = true };
        var hugeTypes = new List<SourceIndexType>();
        for (int i = 0; i < 90; i++)
            hugeTypes.Add(new SourceIndexType { key = "Demo.Type" + i, fullName = "Demo.Type" + i, name = "Type" + i, isUnityBehaviour = true, sourceFiles = new[] { "Assets/Demo/Type" + i + ".cs" } });
        huge.types = hugeTypes.ToArray();
        var bounded = TutorProjectIntelligenceCore.Build(huge, "", "all", "", null, null, "offline", "t");
        Assert(bounded.evidence.Length == 64 && bounded.truncated && bounded.limitations.Any(l => l.Contains("bounded")), "evidence cap and explicit truncation");
        Assert(bounded.items.Length <= 160 && bounded.items.Any(i => i.StartsWith("project.intelligence.schema=tutor-project-intelligence-1")), "items bounded and labeled");

        Console.WriteLine("OFFLINE_PROJECT_INTELLIGENCE_PASS observed=" + report.evidenceObserved + " inferred=" + report.evidenceInferred +
            " relationships=" + report.relationships.Length + " affected=" + report.affected.Length + " changes=" + report.changes.Length + " boundedEvidence=64");
        return 0;
    }
}
`;
try {
  fs.writeFileSync(path.join(fixture, 'Harness.csproj'), csproj);
  fs.writeFileSync(path.join(fixture, 'Program.cs'), program);
  const run = spawnSync('dotnet', ['run', '--project', path.join(fixture, 'Harness.csproj'), '-c', 'Release'], {encoding: 'utf8', timeout: 300000, maxBuffer: 8 * 1024 * 1024, windowsHide: true});
  const output = (run.stdout || '') + '\n' + (run.stderr || '');
  const line = output.split(/\r?\n/).find(l => l.includes('OFFLINE_PROJECT_INTELLIGENCE_PASS'));
  if (run.status !== 0 || !line) {
    console.error('PROJECT_INTELLIGENCE_OFFLINE_FAIL ' + (line || output.trim().split(/\r?\n/).slice(-16).join(' | ')));
    process.exitCode = 1;
  } else {
    console.log(line.trim());
    console.log('PROJECT_INTELLIGENCE_OFFLINE_OK dotnet=' + probe.stdout.trim().split(/\r?\n/)[0]);
  }
} finally {
  try { fs.rmSync(fixture, {recursive: true, force: true}); } catch {}
}
