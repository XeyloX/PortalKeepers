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

        [Serializable] public class Attribute
        {
            public string key, revision;
            public bool changed, included;
        }
        [Serializable] public class Section
        {
            public string name, revision;
            public bool changed, included;
            public string[] facts;
            public Attribute[] attributes;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, revision, sinceRevision;
            public int ttlSeconds = TtlSeconds;
            public bool fresh = true, readOnly = true, bounded = true, unchanged, cacheMiss;
            public bool stale, requiresFreshVerification;
            public string resumeMode, resumeInstruction;
            public string[] changedSections, changedAttributes, staleReasons, notObserved, limitations, items;
            public RevisionConflict[] conflicts;
            public TutorAttemptLedger.LessonContinuity attemptContinuity;
            public Section[] sections;
        }
        private static readonly object BaselineSync = new object();
        private static readonly Dictionary<string, ContextBaseline> Baselines =
            new Dictionary<string, ContextBaseline>(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<string> BaselineOrder = new LinkedList<string>();
        private const int MaxCachedBaselines = 32;

        public static Report Capture(string sinceRevision = null, ContextExpectation expectation = null, string learner = null)
        {
            var generated = DateTime.UtcNow;
            string learnerScope = string.IsNullOrWhiteSpace(learner) ? Lessons.ActiveDeveloper : learner.Trim();
            var sections = new List<Section>();
            Add(sections, "environment", EnvironmentFacts());
            Add(sections, "project", ProjectFacts());
            Add(sections, "lesson", LessonFacts(learnerScope, out var continuity));
            Add(sections, "issues", IssueFacts());
            Add(sections, "verification", VerificationFacts());
            Add(sections, "preferences", PreferenceFacts());
            var states = sections.Select(ToRevisions).ToArray();
            string combined = TutorContextRevision.CombineRevision(states);
            string requested = (sinceRevision ?? "").Trim();
            bool unchanged = false, applied = false;
            string[] changedSections = Array.Empty<string>(), changedAttributes = Array.Empty<string>();
            if(!string.IsNullOrEmpty(requested))
            {
                if(TutorContextRevision.MatchesRevision(combined, requested))
                {
                    unchanged = true;
                    applied = true;
                    foreach(var section in sections)
                    {
                        section.changed = false;
                        section.included = false;
                        foreach(var attribute in section.attributes)
                        {
                            attribute.changed = false;
                            attribute.included = false;
                        }
                    }
                }
                else
                {
                    var prior = GetBaseline(requested);
                    if(prior != null)
                    {
                        var diff = TutorContextRevision.Diff(prior, states);
                        applied = true;
                        changedSections = diff.changedSections;
                        changedAttributes = diff.changedAttributes;
                        var changedSectionSet = new HashSet<string>(changedSections, StringComparer.Ordinal);
                        var changedAttributeSet = new HashSet<string>(changedAttributes, StringComparer.Ordinal);
                        foreach(var section in sections)
                        {
                            section.changed = changedSectionSet.Contains(section.name);
                            section.included = section.changed;
                            foreach(var attribute in section.attributes)
                            {
                                attribute.changed = changedAttributeSet.Contains(attribute.key);
                                attribute.included = attribute.changed;
                            }
                        }
                    }
                }
            }
            if(!applied)
            {
                changedSections = sections.Select(s => s.name).ToArray();
                changedAttributes = sections.SelectMany(s => s.attributes).Select(a => a.key).ToArray();
                foreach(var section in sections)
                {
                    section.changed = true;
                    section.included = true;
                    foreach(var attribute in section.attributes)
                    {
                        attribute.changed = true;
                        attribute.included = true;
                    }
                }
            }
            var freshness = TutorContextRevision.Evaluate(states, combined, expectation, generated, continuity?.revision);
            bool hasExpectation = expectation != null;
            string generatedUtc = generated.ToString("O", CultureInfo.InvariantCulture);
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = generatedUtc,
                revision = combined,
                sinceRevision = sinceRevision ?? "",
                unchanged = unchanged,
                cacheMiss = !applied && !string.IsNullOrEmpty(requested),
                changedSections = changedSections,
                changedAttributes = changedAttributes,
                stale = hasExpectation && freshness.stale,
                requiresFreshVerification = hasExpectation && freshness.requiresFreshVerification,
                resumeMode = hasExpectation ? freshness.resumeMode : "safe-resume",
                resumeInstruction = hasExpectation ? freshness.resumeInstruction :
                    "Treat facts as observed at generatedUtc; re-check before any state-changing action and resume from current lesson and attempt continuity.",
                staleReasons = hasExpectation ? freshness.staleReasons : Array.Empty<string>(),
                conflicts = hasExpectation ? freshness.conflicts : Array.Empty<RevisionConflict>(),
                attemptContinuity = continuity,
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
                    "Durable attempts are read-only candidate evidence summarized from the bounded local ledger; they are not saved in this snapshot and never imply mastery.",
                    "Source facts observe saved working-tree files under Assets only; unsaved Editor buffers and Unity's compiled state are not implied.",
                    "Stale detection is point-in-time; caller-supplied revision, section, attribute, attempt or TTL expectations produce conflicts and require fresh verification before replaying actions."
                }
            };
            var items = new List<string> {
                "context.schema=" + Schema,
                "context.revision=" + report.revision,
                "context.unchanged=" + (report.unchanged ? "true" : "false"),
                "context.stale=" + (report.stale ? "true" : "false"),
                "context.requiresFreshVerification=" + (report.requiresFreshVerification ? "true" : "false"),
                "context.resume.mode=" + report.resumeMode,
                "context.ttlSeconds=" + TtlSeconds
            };
            foreach(var s in report.sections)
            {
                int changedAttributeCount = s.attributes.Count(a => a.changed);
                items.Add("context.section." + s.name + "=revision:" + s.revision + ";included=" + (s.included ? "true" : "false") +
                    ";changed=" + (s.changed ? "true" : "false") + ";attributes=" + s.attributes.Length + ";changedAttributes=" + changedAttributeCount);
                if(s.included)
                    foreach(var fact in s.facts) items.Add(s.name + "." + fact);
            }
            foreach(var key in report.changedAttributes.Take(32)) items.Add("context.changedAttribute=" + key);
            report.items = items.Take(TutorInspection.MaxItems).ToArray();
            StoreBaseline(combined, generatedUtc, states);
            return report;
        }

        public static ContextExpectation ExpectationFrom(Report report, int maxAgeSeconds = TtlSeconds)
        {
            if(report == null) throw new ArgumentNullException(nameof(report));
            return new ContextExpectation {
                revision = report.revision, generatedUtc = report.generatedUtc, maxAgeSeconds = maxAgeSeconds,
                attemptRevision = report.attemptContinuity?.revision ?? "",
                sections = (report.sections ?? Array.Empty<Section>()).Select(s => new KeyRevision {key = s.name, revision = s.revision}).ToArray(),
                attributes = (report.sections ?? Array.Empty<Section>()).SelectMany(s => s.attributes ?? Array.Empty<Attribute>())
                    .Select(a => new KeyRevision {key = a.key, revision = a.revision}).ToArray()
            };
        }

        private static SectionRevisions ToRevisions(Section section)
        {
            return new SectionRevisions {
                name = section.name, revision = section.revision,
                attributes = (section.attributes ?? Array.Empty<Attribute>())
                    .Select(a => new AttributeRevision {key = a.key, revision = a.revision}).ToArray()
            };
        }
        private static ContextBaseline GetBaseline(string revision)
        {
            lock(BaselineSync)
            {
                if(!Baselines.TryGetValue(revision, out var baseline)) return null;
                var node = BaselineOrder.Find(revision);
                if(node != null)
                {
                    BaselineOrder.Remove(node);
                    BaselineOrder.AddLast(node);
                }
                return baseline;
            }
        }
        private static void StoreBaseline(string revision, string generatedUtc, SectionRevisions[] states)
        {
            lock(BaselineSync)
            {
                if(Baselines.ContainsKey(revision))
                {
                    var existing = BaselineOrder.Find(revision);
                    if(existing != null)
                    {
                        BaselineOrder.Remove(existing);
                        BaselineOrder.AddLast(existing);
                    }
                    return;
                }
                Baselines[revision] = TutorContextRevision.CreateBaseline(revision, generatedUtc, states);
                BaselineOrder.AddLast(revision);
                while(Baselines.Count > MaxCachedBaselines && BaselineOrder.First != null)
                {
                    string oldest = BaselineOrder.First.Value;
                    BaselineOrder.RemoveFirst();
                    Baselines.Remove(oldest);
                }
            }
        }

        private static void Add(List<Section> sections, string name, List<string> facts)
        {
            var bounded = facts.Where(f => !string.IsNullOrEmpty(f)).Take(MaxFactsPerSection).ToList();
            var state = TutorContextRevision.BuildSection(name, bounded);
            sections.Add(new Section {
                name = name, revision = state.revision,
                changed = false, included = true, facts = bounded.ToArray(),
                attributes = state.attributes.Select(a => new Attribute {key = a.key, revision = a.revision, changed = false, included = true}).ToArray()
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
            AddSourceFacts(facts);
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
                var scriptPaths = scripts.Select(AssetDatabase.GUIDToAssetPath).Where(IsSafeAssetPath).Distinct().ToArray();
                var scenes = AssetDatabase.FindAssets("t:Scene", new[] {"Assets"});
                Array.Sort(scenes, StringComparer.Ordinal);
                var scenePaths = scenes.Select(AssetDatabase.GUIDToAssetPath).Where(IsSafeAssetPath).Distinct().ToArray();
                facts.Add("scripts.count=" + scripts.Length);
                facts.Add("scripts.sample=" + string.Join(",", scriptPaths.Take(5)));
                facts.Add("sceneAssets.count=" + scenes.Length);
                foreach(var path in scriptPaths.Take(2)) facts.Add("ref.script=" + path);
                foreach(var path in scenePaths.Take(1)) facts.Add("ref.scene=" + path);
            }
            catch(Exception e)
            {
                facts.Add("assets.scan=unavailable:" + e.GetType().Name);
            }
            if(details.selection != null)
                facts.Add("selection.active=" + (details.selection.activeName ?? "none"));
            facts.Add("ref.docs=tutor://docs/context");
            facts.Add("ref.docs=tutor://docs/teaching");
            try
            {
                var env = TutorEnvironment.Capture();
                foreach(var dep in env.dependencies.Take(2))
                    facts.Add("dependency." + dep.name + "=" + dep.status + (string.IsNullOrEmpty(dep.version) ? "" : "@" + dep.version));
            }
            catch { }
            return facts;
        }

        private static void AddSourceFacts(List<string> facts)
        {
            try
            {
                var batch = TutorCodeAnalysis.RefreshSourceIndex();
                facts.Add("source.revision=" + batch.revision);
                facts.Add("source.files=" + batch.trackedFiles + ";truncated=" + (batch.truncated ? "true" : "false") +
                    ";readErrors=" + (batch.readErrors ? "true" : "false") + ";changed=" + (batch.changed ? "true" : "false") +
                    ";changes=" + batch.changeCount);
            }
            catch(Exception e)
            {
                facts.Add("source.revision=unavailable");
                facts.Add("source.status=unavailable:" + e.GetType().Name);
            }
        }

        private static List<string> LessonFacts(string learner, out TutorAttemptLedger.LessonContinuity continuity)
        {
            continuity = null;
            var facts = new List<string>();
            string currentId = "none";
            try
            {
                var catalog = Lessons.Catalog();
                facts.Add("catalog.count=" + catalog.Length);
                var current = Lessons.Current();
                currentId = Item(current.items, "id=", "none");
                int index = ParseInt(Item(current.items, "index=", "0"));
                int total = ParseInt(Item(current.items, "total=", "0"));
                bool complete = Item(current.items, "complete=", "false") == "true";
                var pack = currentId == "none" ? null : Lessons.FindPack(currentId);
                facts.Add("current.id=" + currentId);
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
                if(pack != null && total > 0)
                {
                    var assess = TutorTeaching.Assess(currentId, Mathf.Clamp(index, 0, Math.Max(0, total - 1)));
                    facts.Add("assessment.status=" + assess.status);
                    facts.Add("assessment.implementation=" + assess.implementation);
                    facts.Add("assessment.knowledge=" + assess.knowledge);
                    facts.Add("assessment.checkPassed=" + (assess.checkPassed ? "true" : "false"));
                    facts.Add("assessment.partial=" + (assess.partial ? "true" : "false"));
                    facts.Add("assessment.blocked=" + (assess.blocked ? "true" : "false"));
                }
                if(currentId == "none" || pack == null)
                {
                    facts.Add("lesson.status=no-lesson");
                    facts.Add("resume.mode=no-lesson");
                }
                else facts.Add("resume.mode=" + (index > 0 || TutorTeaching.Issues().open > 0 ? "resume" : "start"));
            }
            catch(Exception e)
            {
                facts.Add("lesson.status=unavailable:" + e.GetType().Name);
                facts.Add("resume.mode=start");
            }
            try
            {
                var dev = TutorTeaching.Developer();
                facts.Add("developer.scope=" + Fingerprint(dev.developer ?? "default").Substring(0, 12) + ";isolated=true");
            }
            catch { }
            try
            {
                if(currentId == "none") throw new InvalidOperationException("No current lesson.");
                continuity = TutorAttemptLedger.GetLessonContinuity(learner, currentId);
                facts.Add("attempt.revision=" + continuity.revision.Substring(0, 16));
                facts.Add("attempt.summary=total:" + continuity.total + ";passed:" + continuity.passed + ";failed:" + continuity.failed +
                    ";blocked:" + continuity.blocked + ";cancelled:" + continuity.cancelled + ";last:" +
                    (continuity.hasHistory ? continuity.lastOutcome + ":" + continuity.lastKind + "@" + continuity.lastStepIndex : "none") +
                    ";mistakes:" + continuity.totalMistakeCount);
                facts.Add("attempt.resume=" + continuity.resumeMode + ";hasHistory=" + (continuity.hasHistory ? "true" : "false") +
                    ";lastIndependent=" + (continuity.lastIndependent ? "true" : "false"));
            }
            catch
            {
                facts.Add("attempt.revision=unavailable");
                facts.Add("attempt.summary=unavailable");
                facts.Add("attempt.resume=unavailable");
            }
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
