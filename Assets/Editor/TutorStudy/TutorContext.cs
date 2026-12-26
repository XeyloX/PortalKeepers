using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Bounded, private, read-only AI context snapshot for onboarding and resume.
    // No absolute user paths, trust keys, raw client ids or hidden hint text.
    public static class TutorContext
    {
        public const string Schema = "tutor-context-1";
        public const int TtlSeconds = 30, MaxFactsPerSection = 24, MaxReferences = 16, MaxCatalogItems = 8;

        [Serializable] public class Section
        {
            public string name, revision;
            public bool changed, included;
            public string[] facts;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, revision, sinceRevision;
            public int ttlSeconds = TtlSeconds;
            public bool fresh = true, readOnly = true, bounded = true, unchanged;
            public string[] changedSections, notObserved, limitations, items;
            public Section[] sections;
        }

        public static Report Capture(string sinceRevision = null)
        {
            var generated = DateTime.UtcNow;
            var sections = new List<Section>();
            Add(sections, "environment", EnvironmentFacts());
            Add(sections, "project", ProjectFacts());
            Add(sections, "lesson", LessonFacts());
            Add(sections, "issues", IssueFacts());
            Add(sections, "verification", VerificationFacts());
            Add(sections, "preferences", PreferenceFacts());
            string combined = CombinedRevision(sections);
            bool unchanged = !string.IsNullOrWhiteSpace(sinceRevision) &&
                string.Equals(combined, sinceRevision.Trim(), StringComparison.OrdinalIgnoreCase) &&
                !combined.StartsWith("always:", StringComparison.Ordinal);
            foreach(var section in sections)
            {
                section.changed = !unchanged;
                section.included = !unchanged;
            }
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = generated.ToString("O", CultureInfo.InvariantCulture),
                revision = combined,
                sinceRevision = sinceRevision ?? "",
                unchanged = unchanged,
                changedSections = unchanged ? Array.Empty<string>() : sections.Select(s => s.name).ToArray(),
                sections = sections.ToArray(),
                notObserved = new[] {
                    "Learner understanding is not inferred from check passes or elapsed time.",
                    "Hidden hint text is never included; only hintAvailable and hintRevealed.",
                    "Unobserved project intent and future changes are not facts; re-read context before acting.",
                    "Issue summaries are excluded from this compact snapshot by default; read lesson.issues explicitly if appropriate."
                },
                limitations = new[] {
                    "Project facts are point-in-time Editor observations; scene, package or progress changes can make them stale after " + TtlSeconds + " seconds.",
                    "Only bounded project-relative references are included; no absolute paths, trust keys, raw client identifiers or secrets.",
                    "Attempts are not persisted separately from lesson progress; mistakes are represented only by current check state and open deferred issues."
                }
            };
            var items = new List<string> {
                "context.schema=" + Schema,
                "context.revision=" + report.revision,
                "context.unchanged=" + (report.unchanged ? "true" : "false"),
                "context.ttlSeconds=" + TtlSeconds
            };
            foreach(var s in report.sections)
            {
                items.Add("context.section." + s.name + "=revision:" + s.revision + ";included=" + (s.included ? "true" : "false") +
                    ";changed=" + (s.changed ? "true" : "false"));
                if(s.included)
                    foreach(var fact in s.facts) items.Add(s.name + "." + fact);
            }
            report.items = items.Take(TutorInspection.MaxItems).ToArray();
            return report;
        }

        private static void Add(List<Section> sections, string name, List<string> facts)
        {
            var bounded = facts.Where(f => !string.IsNullOrEmpty(f)).Take(MaxFactsPerSection).ToList();
            sections.Add(new Section {
                name = name, revision = SectionRevision(name, bounded),
                changed = false, included = true, facts = bounded.ToArray()
            });
        }

        private static List<string> EnvironmentFacts()
        {
            var r = new List<string>();
            string version = "unknown", platform = Application.platform.ToString(), unity = Application.unityVersion;
            bool nodeSupported = false;
            try
            {
                var env = TutorEnvironment.Capture();
                version = env.packageVersion ?? "source";
                nodeSupported = env.nodeFound && env.nodeVersionSupported;
                r.Add("package.version=" + version);
                r.Add("package.resolved=" + (env.packageResolved ? "true" : "false"));
                r.Add("node.available=" + (env.nodeFound ? "true" : "false"));
                r.Add("node.supported=" + (nodeSupported ? "true" : "false"));
                r.Add("mcp.scriptExists=" + (env.mcpScriptExists ? "true" : "false"));
                r.Add("bridge.version=" + (env.bridgeVersion ?? "unknown"));
                r.Add("bridge.fresh=" + (env.bridgeFresh ? "true" : "false"));
            }
            catch(Exception e)
            {
                r.Add("package.version=" + version);
                r.Add("environment.capture=unavailable:" + e.GetType().Name);
            }
            r.Add("unity.version=" + unity);
            r.Add("platform=" + platform);
            r.Add("editor.state=" + TutorAutomation.EditorState());
            r.Add("editor.playing=" + (EditorApplication.isPlaying ? "true" : "false"));
            r.Add("editor.compiling=" + (EditorApplication.isCompiling ? "true" : "false"));
            r.Add("bridge.protocol=" + LocalBridge.ProtocolVersion);
            r.Add("bridge.trustConfigured=" + (TutorAutomation.TrustConfigured ? "true" : "false"));
            r.Add("bridge.readsEnabled=" + (LocalBridge.ReadsEnabled ? "true" : "false"));
            r.Add("bridge.actionsEnabled=" + (LocalBridge.ActionsEnabled ? "true" : "false"));
            r.Add("collaboration.connected=" + (TutorCollaboration.Connected ? "true" : "false"));
            r.Add("collaboration.mode=" + TutorCollaboration.Mode);
            return r;
        }

        private static List<string> ProjectFacts()
        {
            var facts = new List<string>();
            var scene = SceneManager.GetActiveScene();
            var details = TutorEditorInspection.Capture();
            facts.Add("name=" + ProjectName());
            facts.Add("fingerprint=" + Fingerprint(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));
            facts.Add("scene.name=" + (scene.IsValid() ? scene.name : "none"));
            facts.Add("scene.path=" + SafeAssetPath(scene.IsValid() ? scene.path : ""));
            facts.Add("scene.dirty=" + (scene.IsValid() && scene.isDirty ? "true" : "false"));
            facts.Add("hierarchy.objects=" + details.hierarchyCount);
            facts.Add("hierarchy.bounded=" + (details.hierarchyTruncated ? "true" : "false"));
            facts.Add("assemblies=" + details.assemblyCount);
            facts.Add("missingScripts=" + details.missingScriptCount);
            facts.Add("brokenReferences=" + details.brokenReferenceCount);
            facts.Add("build.scenes=" + EditorBuildSettings.scenes.Length);
            try
            {
                var scripts = AssetDatabase.FindAssets("t:MonoScript", new[] {"Assets"});
                Array.Sort(scripts, StringComparer.Ordinal);
                var scriptPaths = scripts.Select(AssetDatabase.GUIDToAssetPath).Where(IsSafeAssetPath).Distinct().Take(8).ToArray();
                facts.Add("scripts.count=" + scripts.Length);
                facts.Add("scripts.sample=" + string.Join(",", scriptPaths));
                var scenes = AssetDatabase.FindAssets("t:Scene", new[] {"Assets"});
                Array.Sort(scenes, StringComparer.Ordinal);
                facts.Add("sceneAssets.count=" + scenes.Length);
                facts.Add("sceneAssets.sample=" + string.Join(",", scenes.Select(AssetDatabase.GUIDToAssetPath)
                    .Where(IsSafeAssetPath).Distinct().Take(4)));
                foreach(var path in scriptPaths.Take(4)) facts.Add("ref.script=" + path);
                foreach(var path in scenes.Select(AssetDatabase.GUIDToAssetPath).Where(IsSafeAssetPath).Distinct().Take(2))
                    facts.Add("ref.scene=" + path);
            }
            catch(Exception e)
            {
                facts.Add("assets.scan=unavailable:" + e.GetType().Name);
            }
            if(details.selection != null)
            {
                facts.Add("selection.active=" + (details.selection.activeName ?? "none"));
                facts.Add("selection.count=" + details.selection.count);
            }
            try
            {
                var env = TutorEnvironment.Capture();
                foreach(var dep in env.dependencies.Take(8))
                    facts.Add("dependency." + dep.name + "=" + dep.status + (string.IsNullOrEmpty(dep.version) ? "" : "@" + dep.version));
            }
            catch { }
            facts.Add("ref.docs=tutor://docs/context");
            facts.Add("ref.docs=tutor://docs/teaching");
            facts.Add("ref.docs=tutor://docs/inspection");
            return facts;
        }

        private static List<string> LessonFacts()
        {
            var facts = new List<string>();
            try
            {
                var catalog = Lessons.Catalog();
                facts.Add("catalog.count=" + catalog.Length);
                facts.Add("catalog.sample=" + string.Join(",", catalog.Take(MaxCatalogItems)));
                var current = Lessons.Current();
                string id = Item(current.items, "id=", "none");
                int index = ParseInt(Item(current.items, "index=", "0"));
                int total = ParseInt(Item(current.items, "total=", "0"));
                bool complete = Item(current.items, "complete=", "false") == "true";
                var pack = id == "none" ? null : Lessons.FindPack(id);
                facts.Add("current.id=" + id);
                facts.Add("current.title=" + (pack != null ? pack.title : "none"));
                facts.Add("current.index=" + index);
                facts.Add("current.total=" + total);
                facts.Add("current.complete=" + (complete ? "true" : "false"));
                facts.Add("current.step=" + Item(current.items, "step=", "none"));
                facts.Add("current.kind=" + Item(current.items, "kind=", "none"));
                facts.Add("current.target=" + Item(current.items, "target=", "none"));
                facts.Add("current.prerequisite=" + Item(current.items, "prerequisite=", "none"));
                facts.Add("current.hintAvailable=" + Item(current.items, "hintAvailable=", "false"));
                facts.Add("current.hintRevealed=" + Item(current.items, "hintRevealed=", "false"));
                facts.Add("hints.redacted=true");
                facts.Add("temporary.active=" + (Lessons.TemporaryActive ? "true" : "false"));
                if(pack != null && total > 0)
                {
                    var assess = TutorTeaching.Assess(id, Mathf.Clamp(index, 0, Math.Max(0, total - 1)));
                    facts.Add("assessment.status=" + assess.status);
                    facts.Add("assessment.implementation=" + assess.implementation);
                    facts.Add("assessment.knowledge=" + assess.knowledge);
                    facts.Add("assessment.checkPassed=" + (assess.checkPassed ? "true" : "false"));
                    facts.Add("assessment.partial=" + (assess.partial ? "true" : "false"));
                    facts.Add("assessment.blocked=" + (assess.blocked ? "true" : "false"));
                    facts.Add("assessment.detail=" + (assess.detail ?? ""));
                }
                facts.Add("resume.mode=" + (index > 0 || TutorTeaching.Issues().open > 0 ? "resume" : "start"));
            }
            catch(Exception e)
            {
                facts.Add("lesson.status=unavailable:" + e.GetType().Name);
                facts.Add("resume.mode=start");
            }
            try
            {
                var dev = TutorTeaching.Developer();
                facts.Add("developer.scope=" + Fingerprint(dev.developer ?? "default").Substring(0, 12));
                facts.Add("developer.isolated=true");
                facts.Add("progress.entries=" + dev.progressEntries);
            }
            catch { }
            return facts;
        }

        private static List<string> IssueFacts()
        {
            var facts = new List<string>();
            try
            {
                var report = TutorTeaching.Issues();
                facts.Add("count=" + report.total);
                facts.Add("open=" + report.open);
                facts.Add("resolved=" + report.resolved);
                foreach(var issue in report.items.Where(i => i.status == "deferred").Take(5))
                    facts.Add("openIssue=" + issue.id + ":" + issue.category + ":" + issue.lesson + "#" + issue.stepIndex);
                facts.Add("summariesExcluded=true");
            }
            catch(Exception e) { facts.Add("status=unavailable:" + e.GetType().Name); }
            return facts;
        }

        private static List<string> VerificationFacts()
        {
            var facts = new List<string>();
            try
            {
                var evidence = VirtualInput.Evidence ?? Array.Empty<RuntimeChecks.Check>();
                facts.Add("sequence.busy=" + (VirtualInput.Busy ? "true" : "false"));
                facts.Add("sequence.support=" + (VirtualInput.Available ? "available" : "unavailable"));
                facts.Add("sequence.lastChecks=" + evidence.Length);
                if(evidence.Length > 0)
                {
                    facts.Add("sequence.lastPassed=" + evidence.Count(c => c != null && c.passed));
                    facts.Add("sequence.lastFailed=" + evidence.Count(c => c == null || !c.passed));
                    var failed = evidence.FirstOrDefault(c => c != null && !c.passed);
                    if(failed != null) facts.Add("sequence.lastFailure=" + failed.label + ":" + failed.detail);
                }
                facts.Add("automation.active=" + (TutorAutomation.AutomationActive ? "true" : "false"));
                facts.Add("automation.action=" + TutorAutomation.ActiveAutomationAction);
                facts.Add("automation.ownedPlay=" + (TutorAutomation.OwnedPlay ? "true" : "false"));
                facts.Add("play.focused=" + (EditorApplication.isFocused ? "true" : "false"));
                facts.Add("play.owner=" + TutorCollaboration.PlayOwner);
                facts.Add("evidence.basis=observed-only; hypotheses must be explicit and re-tested");
            }
            catch(Exception e) { facts.Add("status=unavailable:" + e.GetType().Name); }
            return facts;
        }

        private static List<string> PreferenceFacts()
        {
            var facts = new List<string>();
            try
            {
                foreach(var line in TutorHub.SettingsSnapshot().Take(12))
                {
                    string safe = line ?? "";
                    if(safe.IndexOf("trust", StringComparison.OrdinalIgnoreCase) >= 0 && safe.Contains("=") &&
                       !safe.Contains("trustStorage") && !safe.Contains("trust=") && !safe.Contains("trustConfigured"))
                        continue;
                    facts.Add("setting." + safe);
                }
                facts.Add("references.max=" + MaxReferences);
                facts.Add("docs.progressive=true");
            }
            catch(Exception e) { facts.Add("status=unavailable:" + e.GetType().Name); }
            return facts;
        }

        private static string CombinedRevision(List<Section> sections)
        {
            string text = string.Join("|", sections.Select(s => s.name + ":" + s.revision));
            return Fingerprint(text).Substring(0, 24);
        }
        private static string SectionRevision(string name, List<string> facts) =>
            Fingerprint(name + "\n" + string.Join("\n", facts));
        private static string Fingerprint(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""))).Replace("-", "").ToLowerInvariant();
        }
        private static string ProjectName()
        {
            try { return new DirectoryInfo(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))).Name; }
            catch { return "unknown"; }
        }
        private static string SafeAssetPath(string path)
        {
            if(string.IsNullOrWhiteSpace(path)) return "";
            string normalized = path.Replace('\\', '/');
            if(!normalized.StartsWith("Assets/", StringComparison.Ordinal) || normalized.Contains("..")) return "";
            return normalized;
        }
        private static bool IsSafeAssetPath(string path) => !string.IsNullOrEmpty(SafeAssetPath(path)) || path == "";
        private static string Item(string[] items, string prefix, string fallback)
        {
            var found = (items ?? Array.Empty<string>()).FirstOrDefault(i => i != null && i.StartsWith(prefix, StringComparison.Ordinal));
            return found == null ? fallback : found.Substring(prefix.Length);
        }
        private static int ParseInt(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
    }
}
