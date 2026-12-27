#!/usr/bin/env node
// Offline synthetic large-project source-index regression. Compiles the
// Unity-free source-index engine files with the local dotnet SDK in a
// disposable temp project (no Unity launch, no repo build artifacts) and
// exercises 512-file metadata reuse, periodic full content verification and
// deterministic bounds.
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
  'TutorSourceLexer.cs',
  'TutorSourceSyntax.cs',
  'TutorSourceIndexResolver.cs',
  'TutorSourceIndexReferences.cs',
  'TutorSourceIndexCompiler.cs',
  'TutorSourceIndexTracker.cs'
];
const probe = spawnSync('dotnet', ['--version'], {encoding: 'utf8', timeout: 30000, windowsHide: true});
if (probe.status !== 0) {
  console.error('SOURCE_INDEX_OFFLINE_FAIL dotnet SDK is required for this offline C# regression.');
  process.exit(1);
}
const fixture = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-source-index-offline-'));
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
using System.Diagnostics;
using System.IO;
using System.Text;
using TutorStudy;

internal static class Program
{
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("ASSERT: " + message);
    }

    private static string FileText(int i)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("namespace Synthetic.LargeProject {");
        sb.AppendLine("  public class Component" + i.ToString("D4") + " {");
        for (int m = 0; m < 8; m++) sb.AppendLine("    public int Value" + m + " { get; set; }");
        sb.AppendLine("    public void Update" + i.ToString("D4") + "() { Value0 = Value1 + Value2; }");
        sb.AppendLine("    public string Describe() { return \"" + new string('x', 4000) + "\"; }");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "tutor-source-offline-" + Guid.NewGuid().ToString("N"));
        string boundsRoot = Path.Combine(Path.GetTempPath(), "tutor-source-offline-bounds-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var utf8 = new UTF8Encoding(false);
            for (int i = 0; i < 512; i++) File.WriteAllText(Path.Combine(root, "F" + i.ToString("D4") + ".cs"), FileText(i), utf8);
            var tracker = new TutorSourceChangeTracker(root, "Assets");
            var sw = Stopwatch.StartNew();
            var initial = tracker.Refresh();
            sw.Stop();
            long initialMs = sw.ElapsedMilliseconds;
            Assert(initial.changed && initial.added == 512 && initial.trackedFiles == 512 && initial.revision == 1, "initial refresh counters");
            var initialReport = tracker.Capture("", "offline");
            Assert(initialReport.filesRehashed == 512 && initialReport.filesStatReused == 0 && !initialReport.fullContentVerification, "initial report telemetry");
            Assert(initialReport.totalBytes > 2000000, "synthetic workload should span multiple MB");

            sw.Restart();
            var unchanged = tracker.Refresh();
            sw.Stop();
            long unchangedMs = sw.ElapsedMilliseconds;
            var unchangedReport = tracker.Capture("", "offline");
            Assert(!unchanged.changed && unchanged.revision == 1, "unchanged refresh should not change revision");
            Assert(unchangedReport.filesRehashed == 0 && unchangedReport.filesStatReused == 512, "unchanged refresh should reuse metadata for all files");
            Assert(!unchangedReport.fullContentVerification, "unchanged refresh should not force full verification");
            Assert(unchangedReport.filesIndexed == 512 && unchangedReport.files.Length == 512, "unchanged report should retain all files");

            string changedPath = Path.Combine(root, "F0001.cs");
            string oldText = File.ReadAllText(changedPath);
            string newText = oldText.Replace("Update0001", "Update9999");
            Assert(oldText.Length == newText.Length && oldText != newText, "same-length edit fixture");
            File.WriteAllText(changedPath, newText, utf8);
            var modified = tracker.Refresh();
            var modifiedReport = tracker.Capture("", "offline");
            Assert(modified.changed && modified.modified == 1 && modified.revision == 2, "normal metadata edit should be detected");
            Assert(modifiedReport.filesRehashed == 1 && modifiedReport.filesStatReused == 511, "only edited file should be rehashed");

            for (int i = 0; i < 6; i++)
            {
                var steady = tracker.Refresh();
                Assert(!steady.changed, "steady refresh should not report changes");
            }
            string hiddenPath = Path.Combine(root, "F0002.cs");
            DateTime oldWrite = File.GetLastWriteTimeUtc(hiddenPath);
            string hiddenOld = File.ReadAllText(hiddenPath);
            string hiddenNew = hiddenOld.Replace("Update0002", "Update8888");
            Assert(hiddenOld.Length == hiddenNew.Length && hiddenOld != hiddenNew, "hidden same-stat edit fixture");
            File.WriteAllText(hiddenPath, hiddenNew, utf8);
            File.SetLastWriteTimeUtc(hiddenPath, oldWrite);
            var forced = tracker.Refresh();
            var forcedReport = tracker.Capture("", "offline");
            Assert(forced.changed && forced.modified == 1 && forced.revision == 3, "10th refresh should detect same-size/same-timestamp edit");
            Assert(forcedReport.fullContentVerification && forcedReport.filesRehashed == 512 && forcedReport.filesStatReused == 0, "10th refresh should force full verification");

            string lockedPath = Path.Combine(root, "F0003.cs");
            bool lockedReadErrors;
            bool lockedChanged;
            int lockedRevision;
            using (var locked = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var lockedBatch = tracker.Refresh();
                lockedReadErrors = lockedBatch.readErrors;
                lockedChanged = lockedBatch.changed;
                lockedRevision = lockedBatch.revision;
            }
            Assert(lockedReadErrors && !lockedChanged && lockedRevision == 3, "locked unchanged file should retain prior entry and report read error");
            var lockedReport = tracker.Capture("", "offline");
            Assert(lockedReport.filesIndexed == 512 && lockedReport.filesRehashed == 0 && lockedReport.filesStatReused == 511, "locked file should not be rehashed or removed");

            Directory.CreateDirectory(boundsRoot);
            for (int i = 1; i <= 600; i++)
                File.WriteAllText(Path.Combine(boundsRoot, "C" + i.ToString("D4") + ".cs"),
                    "namespace Bounds { public class C" + i.ToString("D4") + " { } }", utf8);
            var bounds = new TutorSourceChangeTracker(boundsRoot, "Assets");
            var boundsBatch = bounds.Refresh();
            var boundsReport = bounds.Capture();
            Assert(boundsBatch.added == 512 && boundsBatch.truncated && boundsReport.filesSkipped == 88 && boundsReport.filesIndexed == 512, "600-file bounds should index first 512 deterministically");

            Console.WriteLine("OFFLINE_SOURCE_INDEX_PASS initialMs=" + initialMs + " unchangedMs=" + unchangedMs +
                " files=512 totalBytes=" + initialReport.totalBytes + " rehashed=512->0 reused=0->512 skipped=88 fullVerification=true");
            return 0;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
            try { Directory.Delete(boundsRoot, true); } catch { }
        }
    }
}
`;
try {
  fs.writeFileSync(path.join(fixture, 'Harness.csproj'), csproj);
  fs.writeFileSync(path.join(fixture, 'Program.cs'), program);
  const run = spawnSync('dotnet', ['run', '--project', path.join(fixture, 'Harness.csproj'), '-c', 'Release'], {encoding: 'utf8', timeout: 300000, maxBuffer: 8 * 1024 * 1024, windowsHide: true});
  const output = (run.stdout || '') + '\n' + (run.stderr || '');
  const line = output.split(/\r?\n/).find(l => l.includes('OFFLINE_SOURCE_INDEX_PASS'));
  if (run.status !== 0 || !line) {
    console.error('SOURCE_INDEX_OFFLINE_FAIL ' + (line || output.trim().split(/\r?\n/).slice(-12).join(' | ')));
    process.exitCode = 1;
  } else {
    console.log(line.trim());
    console.log('SOURCE_INDEX_OFFLINE_OK dotnet=' + probe.stdout.trim().split(/\r?\n/)[0]);
  }
} finally {
  try { fs.rmSync(fixture, {recursive: true, force: true}); } catch {}
}
