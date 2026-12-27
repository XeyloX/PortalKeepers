using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    [InitializeOnLoad]
    public static class LocalBridge
    {
        public const string ProtocolVersion = "tutor-study-bridge-2";
        [Serializable] public class Request
        {
            public string id, action, lesson, target, clientId, trustKey, lessonJson, protocolVersion, summary, category, sinceRevision, mode, suite, pattern, baseline, adapter, detail, query, scope, displayName, role, objectiveTitle, sharedWith, participantId, objectiveId, operation, author, student, concept, kind, source, note, evidenceJson, component, property, value, planId, entryId, runtimePath, outcome, assistancePreference;
            public string expectedRevision, expectedLessonRevision, expectedProjectRevision, expectedAttemptRevision, observedUtc;
            public string visualLabel, visualSessionId, visualBeforeSessionId, visualAfterSessionId;
            public string packageJson, templateId, prerequisiteLessonId, expectedStateFingerprint;
            public int index, ttlSeconds, assistanceLevel, seed, retries, offset, limit, score, weight, maxAgeSeconds;
            public int visualFrameCount = 1, visualMaxDimension = 640, visualFrameIndex;
            public int visualBeforeFrameIndex, visualAfterFrameIndex, visualTolerance;
            public float visualIntervalSeconds = .25f;
            public float durationSeconds;
            public bool approved, force, exit, independent, expectedFailure, independentAi, consent, objectiveCompleted, merge, aiAssisted, replaceExisting;
            public string[] history;
            public string[] capabilities;
            public InputPhase[] phases;
            public RuntimeChecks.Step[] steps;
            public RuntimeMeasurements.Config[] measurements;
            public KeyRevision[] expectedAttributes;
        }
        [Serializable] public class Response
        {
            public string id, status, detail, unity, tutorVersion, projectPath, protocolVersion, requestHash, errorCode, state, lastContactUtc, trustedClientHash;
            public bool playing, dirty, busy, supported, readsEnabled, actionsEnabled, trusted, retryable;
            public long heartbeatUnix;
            public float lastResponseMs;
            public string[] items, capabilities, diagnostics, pendingRequests;
            public RuntimeChecks.Check[] checks;
            public CleanupReport cleanup;
            public RuntimeMeasurements.Result[] measurements;
            public TutorInspection.Report inspection;
            public TutorAutomation.ScopeView[] taskScopes;
            public TutorEvidence.Report evidence;
            public TutorEnvironment.Report environment;
            public TutorLearningPanel.View learning;
            public TutorContext.Report context;
            public TutorAdaptiveTeaching.Plan teaching;
            public TutorCodeAnalysis.Report code;
            [System.NonSerialized] public SourceIndexReport sourceIndex;
            [System.NonSerialized] public TutorProjectIntelligenceReport projectIntelligence;
            public TutorGameplayVerification.Catalog verificationCatalog;
            public TutorGameplayVerification.Plan verification;
            public TutorAdapterHub.Report adapters;
            public TutorVisualEvidence.View visual;
            public VisualCaptureReport visualCapture;
            public VisualCaptureReplay visualReplay;
            public VisualCaptureComparison visualCompare;
            public VisualCaptureFrameResult visualFrame;
            public VisualCaptureSessionSummary[] visualSessions;
            public TutorCollaborationLearning.Report collab;
            public TutorLessonSharing.Preview share;
            public TutorLessonPacks.Preview packagePreview;
            public TutorLessonPacks.ApplyResult packageApply;
            public TutorLessonDrafts.Draft packageDraft;
            public TutorLessonDrafts.TemplateInfo[] templates;
            public TutorMasteryAssessment.Report mastery;
            public string masteryExport;
            public TutorControlledEditing.Plan editPreview;
            public TutorControlledEditing.Result editResult;
            public TutorControlledEditing.HistoryReport editHistory;
            public TutorCompatibility.Report compatibility;
            public TutorSecurityPrivacy.Report security;
            public TutorDistribution.Report distribution;
            public TutorAcceptanceMatrix.Report acceptance;
            public TutorAttemptLedger.Report attempts;
            [System.NonSerialized] public PhysicalInputReport physical;
        }
        private const string Menu = "Tools/Unity Tutor/Advanced Tools/Local checks this session";
        private const string ActionMenu = "Tools/Unity Tutor/Advanced Tools/Local actions this session";
        private const string Key = "TutorStudy.LocalChecks.1";
        private const string ActionKey = "TutorStudy.LocalActions.1";
        public static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TutorStudy"));
        private static readonly HashSet<string> ReadOnlyActions = new HashSet<string>(StringComparer.Ordinal) {
            "status", "project", "selected", "timing", "frames", "catalog", "lesson.current",
            "lesson.issues", "lesson.developer", "lesson.assessment", "lesson.audit", "lesson.diagnostic", "window.state", "context.snapshot", "teaching.plan", "learning.view", "code.analyze", "code.index", "project.intelligence",
            "verification.catalog", "verification.plan", "adapters.query", "mastery.assessment", "mastery.export", "visual.evidence", "collab.learning", "lesson.share.preview", "lesson.package.templates", "lesson.package.preview", "lesson.package.draft", "edit.preview", "edit.history", "compatibility.report", "security.audit", "distribution.status", "acceptance.matrix", "attempt.list",
            "mastery.assessment", "mastery.export",
            "check", "navigation", "runtime.assert", "input.status", "bridge.diagnostics",
            "inspect.all", "inspect.capabilities", "inspect.input", "inspect.camera", "inspect.settings",
            "inspect.performance", "inspect.editor", "inspect.assets", "inspect.subsystems", "inspect.collaboration", "visual.evidence", "collab.learning", "lesson.share.preview",
            "visual.capture.status", "visual.capture.list", "visual.capture.replay", "visual.capture.frame", "visual.capture.compare",
            "environment.status", "attempt.list"
        };
        private static readonly HashSet<string> RoutineActions = new HashSet<string>(StringComparer.Ordinal) {
            "task.begin", "task.end", "window.open", "window.focus", "window.control", "attempt.record",
            "lesson.select", "lesson.reload", "lesson.temporary", "lesson.clearTemporary",
            "lesson.issue.add", "lesson.issue.resolve", "collab.participant", "collab.objective", "lesson.share.export",
            "mastery.evidence.add", "mastery.evidence.import"
        };
        private static readonly HashSet<string> GatedActions = new HashSet<string>(StringComparer.Ordinal) {
            "input.sequence", "input.start", "input.observe", "input.cancel", "play.enter", "play.exit", "verify.run", "edit.apply", "edit.rollback",
            "lesson.package.apply", "visual.capture.start", "visual.capture.cancel"
        };
        private static readonly HashSet<string> VisualCaptureActions = new HashSet<string>(StringComparer.Ordinal) {
            "visual.capture.start", "visual.capture.cancel"
        };
        private static readonly HashSet<string> InputActions = new HashSet<string>(StringComparer.Ordinal) {
            "input.sequence", "input.start", "input.observe", "input.cancel"
        };
        private static readonly HashSet<string> PlayActions = new HashSet<string>(StringComparer.Ordinal) {
            "play.enter", "play.exit", "verify.run"
        };
        private static double next;
        private static string activeInputId, activeInputAction;
        private static string activeVisualId, activeVisualAction, activeVisualClientId = "";
        private static string currentProcessingId;
        public static string CurrentProcessingId => currentProcessingId ?? "";
        private static string activeInputClientId = "";
        private static string activeInputTrustedClientId = "";
        private const string HashPrefix = "TutorStudy.RequestHash.";
        private const int VisualItemsCap = 64;
        public const int MaxResponseFileChars = 4000000;
        // Transport bound chosen so a worst-case escaped UTF-8 request stays below
        // the 131072-byte LocalBridge request-file cap. The editor UI/service can
        // still validate packages up to TutorLessonPacks.MaxPackageChars directly.
        public const int MaxPackageJsonChars = 24000;

        static LocalBridge()
        {
            VirtualInput.Finished += OnInputFinished;
            PhysicalInput.Finished += OnInputFinished;
            VisualCapture.Finished += OnVisualCaptureFinished;
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            SyncSubscription();
        }
        public static bool ReadsEnabled => SessionState.GetBool(Key, false);
        public static bool ActionsEnabled => SessionState.GetBool(ActionKey, false);
        public static string ActiveInputIdValue => activeInputId ?? "";
        public static string ActiveVisualIdValue => activeVisualId ?? "";
        public static string Version
        {
            get
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(LocalBridge).Assembly);
                if(info != null && info.name == "com.tutorstudy.editor" && !string.IsNullOrEmpty(info.version))
                    return info.version;
                return "source";
            }
        }
        public static string ProjectPath => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static bool IsReadOnly(string action) => !string.IsNullOrEmpty(action) && ReadOnlyActions.Contains(action);
        public static bool IsRoutine(string action) => !string.IsNullOrEmpty(action) && RoutineActions.Contains(action);
        public static bool IsGated(string action) => !string.IsNullOrEmpty(action) && GatedActions.Contains(action);
        public static bool IsMutating(string action) =>
            !string.IsNullOrEmpty(action) && (GatedActions.Contains(action) || RoutineActions.Contains(action));
        public static bool IsKnownAction(string action) =>
            IsReadOnly(action) || IsRoutine(action) || IsGated(action);
        public static string[] CapabilityList()
        {
            var capabilities = new List<string> {
                "lessons", "review", "lesson-builder", "script-connections", "runtime-lab",
                "runtime.assert", "catalog", "lesson.current", "bridge.reads", "bridge.actions",
                "bridge.diagnostics", "task.begin", "task.end", "window.open", "window.focus",
                "lesson.select", "lesson.reload", "lesson.temporary", "lesson.clearTemporary",
                "lesson.issues", "lesson.developer", "lesson.assessment", "lesson.audit", "lesson.diagnostic",
                "window.state", "window.control", "lesson.issue.add", "lesson.issue.resolve", "collab.participant", "collab.objective", "collab.learning", "lesson.share.preview", "lesson.share.export", "lesson.package.templates", "lesson.package.preview", "lesson.package.draft", "lesson.package.apply", "context.snapshot", "environment.status", "teaching.plan", "learning.view", "code.analyze", "code.index", "project.intelligence", "verification.catalog", "verification.plan", "adapters.query", "compatibility.report", "security.audit", "distribution.status", "acceptance.matrix", "attempt.list",
                "play.enter", "play.exit", "verify.run", "inspect.all", "inspect.capabilities",
                "inspect.input", "inspect.camera", "inspect.settings", "inspect.performance",
                "inspect.editor", "inspect.assets", "inspect.subsystems", "inspect.collaboration",
                "visual.capture.status", "visual.capture.start", "visual.capture.cancel", "visual.capture.list",
                "visual.capture.replay", "visual.capture.frame", "visual.capture.compare"
            };
            if(VirtualInput.Available)
            {
                capabilities.Add("input.sequence");
                capabilities.Add("input.status");
                capabilities.Add("input.cancel");
                if(VirtualInput.GamepadSupported) capabilities.Add("input.gamepad");
                if(VirtualInput.TouchSupported) capabilities.Add("input.touch");
            }
            else capabilities.Add("input.unsupported");
            if(PhysicalInput.Available) capabilities.Add("input.observe");
            foreach(string capability in TutorCollaboration.CapabilityNames)
                if(!capabilities.Contains(capability)) capabilities.Add(capability);
            return capabilities.ToArray();
        }

        private static void SyncSubscription()
        {
            if(ReadsEnabled || ActionsEnabled || TutorAutomation.TrustConfigured)
                Directory.CreateDirectory(Root);
        }
        [MenuItem(Menu)]
        public static void Toggle()
        {
            SessionState.SetBool(Key, !ReadsEnabled);
            SyncSubscription();
        }
        [MenuItem(Menu, true)]
        private static bool Show()
        {
            UnityEditor.Menu.SetChecked(Menu, ReadsEnabled);
            return true;
        }
        [MenuItem(ActionMenu)]
        public static void ToggleActions()
        {
            bool enable = !ActionsEnabled;
            SessionState.SetBool(ActionKey, enable);
            if(!enable)
            {
                if(VirtualInput.Busy || PhysicalInput.Busy)
                {
                    VirtualInput.Cancel();
                    PhysicalInput.Cancel();
                }
                if(VisualCapture.Busy) VisualCapture.Cancel();
            }
            SyncSubscription();
        }
        [MenuItem(ActionMenu, true)]
        private static bool ShowActions()
        {
            UnityEditor.Menu.SetChecked(ActionMenu, ActionsEnabled);
            return true;
        }

        // Lesson-package preview/draft/apply must not switch the active progress
        // profile or reload/select lesson runtime state as a side effect.
        private static bool UsesLessonDeveloper(string action)
        {
            return !string.IsNullOrEmpty(action) && action.StartsWith("lesson.", StringComparison.Ordinal) &&
                !action.StartsWith("lesson.package.", StringComparison.Ordinal);
        }
        private static string ValidatePackageJson(string packageJson)
        {
            if(string.IsNullOrWhiteSpace(packageJson) || packageJson.Length > MaxPackageJsonChars)
                throw new ArgumentException("packageJson must be 1-" + MaxPackageJsonChars + " characters.");
            return packageJson;
        }
        private static void ValidateExpectedStateFingerprint(string value)
        {
            if(string.IsNullOrEmpty(value) || value.Length != 64)
                throw new ArgumentException("expectedStateFingerprint must be the 64-character lowercase hex stateFingerprint from an approved preview.");
            for(int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    throw new ArgumentException("expectedStateFingerprint must be the 64-character lowercase hex stateFingerprint from an approved preview.");
            }
        }
        private static void ValidatePackageDraftRequest(Request q)
        {
            if(string.IsNullOrWhiteSpace(q.templateId) || q.templateId.Length > TutorLessonPacks.MaxId)
                throw new ArgumentException("templateId must be 1-" + TutorLessonPacks.MaxId + " characters.");
            if(!string.IsNullOrEmpty(q.lesson) && q.lesson.Length > TutorLessonPacks.MaxId)
                throw new ArgumentException("lesson id must be at most " + TutorLessonPacks.MaxId + " characters.");
            if(!string.IsNullOrEmpty(q.author) && q.author.Length > TutorLessonPacks.MaxAuthor)
                throw new ArgumentException("author must be at most " + TutorLessonPacks.MaxAuthor + " characters.");
            if(!string.IsNullOrEmpty(q.prerequisiteLessonId) && q.prerequisiteLessonId.Length > TutorLessonPacks.MaxId)
                throw new ArgumentException("prerequisiteLessonId must be at most " + TutorLessonPacks.MaxId + " characters.");
        }
        private static Lessons.Pack ParsePack(string json)
        {
            if(string.IsNullOrWhiteSpace(json)) throw new ArgumentException("lessonJson is required.");
            if(json.Length > 65536) throw new ArgumentException("Lesson JSON is too large.");
            try { return JsonUtility.FromJson<Lessons.Pack>(json); }
            catch(Exception e) { throw new ArgumentException("Invalid lesson JSON: " + e.Message); }
        }
        // Developer progress profiles are selected only from locally authenticated trust identity.
        // Untrusted/anonymous callers cannot spoof another profile by supplying clientId.
        public static string AuthenticatedProfile(Request q)
        {
            if(q == null) return "default";
            string clientId = TutorAutomation.AuthenticatedClientId(q);
            return !string.IsNullOrWhiteSpace(clientId) ? clientId : "default";
        }
        // Attempt and mastery selectors must match the caller's authenticated profile.
        // Untrusted callers can only address the local "default" profile.
        public static string AuthenticatedLearner(Request q, string requestedStudent)
        {
            string profile = AuthenticatedProfile(q);
            string requested = (requestedStudent ?? "").Trim();
            if(requested.Length > 0 && !string.Equals(requested, profile, StringComparison.Ordinal))
                throw new UnauthorizedAccessException("Requested learner/profile is not authorized for the authenticated caller.");
            return profile;
        }
        private static ContextExpectation ContextExpectation(Request q)
        {
            if(q == null) return null;
            var sections = new List<KeyRevision>();
            if(!string.IsNullOrWhiteSpace(q.expectedLessonRevision)) sections.Add(new KeyRevision {key = "lesson", revision = q.expectedLessonRevision.Trim()});
            if(!string.IsNullOrWhiteSpace(q.expectedProjectRevision)) sections.Add(new KeyRevision {key = "project", revision = q.expectedProjectRevision.Trim()});
            var attributes = new List<KeyRevision>();
            foreach(var attribute in q.expectedAttributes ?? Array.Empty<KeyRevision>())
            {
                if(attributes.Count >= 32) break;
                if(attribute == null || string.IsNullOrWhiteSpace(attribute.key) || string.IsNullOrWhiteSpace(attribute.revision)) continue;
                string key = attribute.key.Trim(), revision = attribute.revision.Trim();
                if(key.Length > 160 || revision.Length > 64) continue;
                attributes.Add(new KeyRevision {key = key, revision = revision});
            }
            bool hasExpectation = !string.IsNullOrWhiteSpace(q.expectedRevision) || sections.Count > 0 ||
                !string.IsNullOrWhiteSpace(q.expectedAttemptRevision) || attributes.Count > 0 ||
                !string.IsNullOrWhiteSpace(q.observedUtc) || q.maxAgeSeconds > 0;
            if(!hasExpectation) return null;
            return new ContextExpectation {
                revision = string.IsNullOrWhiteSpace(q.expectedRevision) ? null : q.expectedRevision.Trim(),
                generatedUtc = string.IsNullOrWhiteSpace(q.observedUtc) ? null : q.observedUtc.Trim(),
                attemptRevision = string.IsNullOrWhiteSpace(q.expectedAttemptRevision) ? null : q.expectedAttemptRevision.Trim(),
                maxAgeSeconds = q.maxAgeSeconds > 0 ? Math.Min(q.maxAgeSeconds, 86400) : 0,
                sections = sections.ToArray(),
                attributes = attributes.ToArray()
            };
        }
        public static Response Inspect(Request q)
        {
            var scene = SceneManager.GetActiveScene();
            if(!string.IsNullOrEmpty(q.action) && (UsesLessonDeveloper(q.action) || q.action.StartsWith("window.", StringComparison.Ordinal) || q.action == "context.snapshot" || q.action == "teaching.plan" || q.action == "learning.view"))
                Lessons.UseDeveloper(AuthenticatedProfile(q));
            var r = State(q, "OK", scene.isLoaded ? "Scene loaded" : "Waiting for scene");
            switch(q.action)
            {
                case "status":
                    r.items = new[] {"physics", "review", "lessons", "watch", "project", "selected", "frames", "timing", "runtime", "input", "bridge"};
                    r.capabilities = CapabilityList();
                    r.detail = "Scene loaded; Tutor Study " + Version +
                        (VirtualInput.Available ? "; Input System support available" : "; Input System support unavailable");
                    break;
                case "project": r.items = Discovery.Report(); break;
                case "selected": r.items = Discovery.Selected(); break;
                case "timing": r.items = TraceInsights.Report(); break;
                case "frames": r.items = FrameTrace.Recent(); break;
                case "catalog": r.items = Lessons.Catalog(); break;
                case "lesson.current":
                    var current = Lessons.Current();
                    r.items = current.items;
                    r.detail = current.detail;
                    break;
                case "check":
                    var result = Lessons.Inspect(q.lesson, q.index);
                    r.status = result.passed ? "OK" : "PENDING";
                    r.detail = result.detail;
                    break;
                case "lesson.issues":
                    var issues = TutorTeaching.Issues();
                    r.items = issues.items.Select(i => "issue=" + i.id + ";category=" + i.category + ";status=" + i.status +
                        ";summary=" + i.summary + (string.IsNullOrEmpty(i.resolution) ? "" : ";resolution=" + i.resolution)).ToArray();
                    if(r.items.Length == 0) r.items = new[]{"issues=none"};
                    r.detail = "Deferred issues: " + issues.open + " open, " + issues.resolved + " resolved";
                    break;
                case "lesson.developer":
                    var dev = TutorTeaching.Developer();
                    r.items = dev.items;
                    r.detail = "Active progress developer scope: " + dev.developer;
                    break;
                case "lesson.assessment":
                    var assessment = TutorTeaching.Assess(q.lesson, q.index);
                    r.items = assessment.items;
                    r.detail = assessment.lesson + " step " + assessment.index + ": " + assessment.status;
                    break;
                case "lesson.audit":
                    var auditPack = string.IsNullOrWhiteSpace(q.lessonJson) ? Lessons.FindPack(q.lesson) : ParsePack(q.lessonJson);
                    var audit = TutorTeaching.Audit(auditPack);
                    r.items = audit.items;
                    r.detail = "Portable audit: " + audit.lesson + " (" + audit.issues.Length + " issues)";
                    break;
                case "lesson.diagnostic":
                    var diagPack = string.IsNullOrWhiteSpace(q.lessonJson) ? Lessons.FindPack(q.lesson) : ParsePack(q.lessonJson);
                    var diag = TutorTeaching.Diagnose(diagPack);
                    r.items = diag.items;
                    r.detail = "Diagnostic only: " + diag.passedCount + "/" + diag.stepCount + " passed; progress unchanged";
                    break;
                case "context.snapshot":
                    r.context = TutorContext.Capture(q.sinceRevision, ContextExpectation(q));
                    r.items = r.context.items;
                    r.detail = "Tutor context " + r.context.schema + " revision " + r.context.revision +
                        (r.context.unchanged ? " unchanged" : " fresh") +
                        (r.context.stale ? " stale conflicts=" + r.context.conflicts.Length : "");
                    break;
                case "teaching.plan":
                    r.teaching = TutorAdaptiveTeaching.Create(q.lesson, q.index, q.mode, q.assistanceLevel < 0 ? 2 : q.assistanceLevel, q.independent, q.history, null, q.assistancePreference);
                    r.items = r.teaching.items;
                    r.detail = "Teaching plan " + r.teaching.schema + " mode=" + r.teaching.mode + " level=" + r.teaching.assistanceLevel + "/5 classification=" + r.teaching.classification;
                    break;
                case "window.state":
                    r.items = StudyWindow.StateItems();
                    r.detail = "Tutor Study window state";
                    break;
                case "verification.catalog":
                    r.verificationCatalog = TutorGameplayVerification.GetCatalog();
                    r.items = r.verificationCatalog.items;
                    r.detail = "Verification catalog " + r.verificationCatalog.schema + ": " + r.verificationCatalog.patterns.Length + " patterns; read-only";
                    break;
                case "verification.plan":
                    r.verification = TutorGameplayVerification.CreatePlan(q.suite, q.pattern, q.target, q.seed, q.retries, q.expectedFailure, string.IsNullOrWhiteSpace(q.baseline) ? "none" : q.baseline);
                    r.items = r.verification.items;
                    r.detail = "Verification plan " + r.verification.schema + ": suite=" + r.verification.suite + "; cases=" + r.verification.cases.Length + "; seed=" + r.verification.seed + "; read-only";
                    break;
                case "code.index":
                    r.sourceIndex = TutorCodeAnalysis.CaptureSourceIndex(q.target);
                    r.items = r.sourceIndex.items;
                    r.detail = "Bounded source index; revision=" + r.sourceIndex.revision + "; files=" + r.sourceIndex.filesIndexed;
                    break;
                case "project.intelligence":
                    r.projectIntelligence = TutorProjectIntelligence.Capture(q.query, q.scope, q.sinceRevision);
                    r.items = r.projectIntelligence.items;
                    r.detail = "Bounded project intelligence " + r.projectIntelligence.schema + "; query=" + (string.IsNullOrEmpty(r.projectIntelligence.query) ? "*" : r.projectIntelligence.query) +
                        "; scope=" + r.projectIntelligence.scope + "; sourceRevision=" + r.projectIntelligence.sourceRevision +
                        "; observed=" + r.projectIntelligence.evidenceObserved + "; inferred=" + r.projectIntelligence.evidenceInferred +
                        "; affected=" + r.projectIntelligence.affected.Length + "; truncated=" + (r.projectIntelligence.truncated ? "true" : "false");
                    break;
                case "code.analyze":
                    r.code = TutorCodeAnalysis.Capture(q.target);
                    r.items = r.code.items;
                    r.detail = "Tutor code analysis " + r.code.schema + ": " + r.code.filesScanned + " files; " + r.code.findingCount + " findings (" + r.code.warningCount + " warnings, " + r.code.riskCount + " risks, " + r.code.unusedScriptCount + " unused candidates)";
                    break;
                case "learning.view":
                    r.learning = TutorLearningPanel.Capture();
                    r.items = r.learning.items;
                    r.detail = "Tutor learning view " + r.learning.schema + ": status=" + r.learning.status + "; implementation=" + r.learning.implementation + "; knowledge=" + r.learning.knowledge;
                    break;
                case "lesson.share.preview":
                    r.share = TutorLessonSharing.InspectPreview(q.lessonJson);
                    r.items = r.share.items;
                    r.detail = "Shared lesson preview " + r.share.schema + ": " + r.share.lessonId + " " + r.share.status +
                        " (" + r.share.stepCount + " steps; " + r.share.issues.Length + " issues; hints redacted)";
                    break;
                case "lesson.package.templates":
                    r.templates = TutorLessonDrafts.Templates();
                    r.items = r.templates.Select(t => "template=" + t.id + ";title=" + t.title + ";mode=" + t.mode +
                        ";projectAware=" + (t.projectAware ? "true" : "false") + ";readOnly=true;generatesOnly=true").ToArray();
                    r.detail = "Lesson templates available: " + r.templates.Length + "; read-only metadata; drafts are generated in memory only";
                    break;
                case "lesson.package.preview":
                {
                    string packageJson = ValidatePackageJson(q.packageJson);
                    var packagePreview = TutorLessonPacks.Inspect(packageJson, null, q.replaceExisting);
                    r.packagePreview = packagePreview;
                    r.items = packagePreview.items;
                    r.detail = "Lesson package preview " + packagePreview.schema + ": " + packagePreview.packageId + " " +
                        packagePreview.status + " (lessons=" + packagePreview.lessonCount + "; steps=" + packagePreview.stepCount +
                        "; issues=" + packagePreview.issues.Length + "; conflicts=" + packagePreview.conflicts.Length +
                        "; readOnly=true; progressMutation=false; hintsRedacted=true)";
                    break;
                }
                case "lesson.package.draft":
                {
                    ValidatePackageDraftRequest(q);
                    string draftLessonId = string.IsNullOrWhiteSpace(q.lesson) ? null : q.lesson.Trim();
                    string draftPrerequisite = string.IsNullOrWhiteSpace(q.prerequisiteLessonId) ? null : q.prerequisiteLessonId.Trim();
                    var draft = TutorLessonDrafts.CreateDraft(q.templateId, draftLessonId, q.author, null, draftPrerequisite);
                    r.packageDraft = draft;
                    r.items = draft.items;
                    r.detail = "Lesson draft " + draft.schema + ": " + draft.template + " preview=" + draft.preview.status +
                        " (written=false; autoImported=false; progressMutation=false; explicitApprovalRequired=true)";
                    break;
                }
                case "collab.learning":
                    r.collab = TutorCollaborationLearning.Capture(string.IsNullOrWhiteSpace(q.participantId) ? q.clientId : q.participantId);
                    r.items = r.collab.items;
                    r.detail = "Collaborative learning " + r.collab.schema + ": " + r.collab.participantCount + " participants; " +
                        r.collab.objectiveCount + " objectives; " + r.collab.conflictCount + " conflicts";
                    break;
                case "visual.evidence":
                    r.visual = TutorVisualEvidence.Capture(q.target);
                    r.items = r.visual.items;
                    r.detail = "Visual evidence " + r.visual.schema + ": " + r.visual.sampleCount + "/" + r.visual.totalFrames + " samples; verdict=" + r.visual.verdict;
                    break;
                case "visual.capture.status":
                    r.visualCapture = VisualCapture.CurrentReport;
                    r.items = r.visualCapture != null && r.visualCapture.items != null ? r.visualCapture.items : Array.Empty<string>();
                    r.detail = VisualCapture.Status;
                    break;
                case "visual.capture.list":
                    r.visualSessions = VisualCapture.ListSessions();
                    var visualListItems = new List<string>();
                    foreach(var s in r.visualSessions)
                        if(s != null) visualListItems.Add("visual.session=" + s.sessionId + ";label=" + s.label + ";frames=" + s.frameCount + ";width=" + s.width + ";height=" + s.height + ";bytes=" + s.totalBytes);
                    r.items = visualListItems.Take(VisualItemsCap).ToArray();
                    r.detail = "Visual capture sessions: " + r.visualSessions.Length;
                    break;
                case "visual.capture.replay":
                    r.visualReplay = VisualCapture.Replay(q.visualSessionId);
                    r.items = r.visualReplay != null && r.visualReplay.items != null ? r.visualReplay.items : Array.Empty<string>();
                    r.detail = "Visual capture replay " + (r.visualReplay != null ? r.visualReplay.status + ": " + r.visualReplay.sessionId + "; frames=" + r.visualReplay.frameCount : "unavailable");
                    break;
                case "visual.capture.frame":
                    r.visualFrame = VisualCapture.GetFrame(q.visualSessionId, q.visualFrameIndex);
                    r.items = r.visualFrame != null && r.visualFrame.items != null ? r.visualFrame.items : Array.Empty<string>();
                    r.detail = "Visual capture frame " + (r.visualFrame != null ? r.visualFrame.sessionId + "#" + r.visualFrame.frameIndex + "; bytes=" + r.visualFrame.bytes : "unavailable");
                    break;
                case "visual.capture.compare":
                    r.visualCompare = VisualCapture.Compare(q.visualBeforeSessionId, q.visualBeforeFrameIndex, q.visualAfterSessionId, q.visualAfterFrameIndex, q.visualTolerance);
                    r.items = r.visualCompare != null && r.visualCompare.items != null ? r.visualCompare.items : Array.Empty<string>();
                    r.detail = "Visual capture compare " + (r.visualCompare != null ? r.visualCompare.classification + "; before=" + r.visualCompare.beforeSessionId + "; after=" + r.visualCompare.afterSessionId : "unavailable");
                    break;
                case "adapters.query":
                    r.adapters = TutorAdapterHub.Query(q.adapter, q.category, q.offset, q.limit, string.IsNullOrWhiteSpace(q.detail) ? "summary" : q.detail);
                    r.items = r.adapters.items;
                    r.detail = "Tutor adapters " + r.adapters.schema + ": " + r.adapters.returnedAdapters + "/" + r.adapters.totalAdapters + " adapters; " + r.adapters.totalObjects + " objects; detail=" + r.adapters.detail + "; offset=" + r.adapters.offset + "; hasMore=" + (r.adapters.hasMore ? "true" : "false");
                    break;
                case "edit.preview":
                    r.editPreview = TutorControlledEditing.Preview(q.operation, q.target, q.component, q.property, q.value);
                    r.items = r.editPreview.items;
                    r.detail = "Controlled edit preview " + r.editPreview.planId + ": allowed=" + r.editPreview.allowed + "; dryRun=true; readOnly=true";
                    break;
                case "edit.history":
                    r.editHistory = TutorControlledEditing.GetHistory();
                    r.items = r.editHistory.items;
                    r.detail = "Controlled edit history: " + r.editHistory.total + " entries; rolledBack=" + r.editHistory.rolledBack;
                    break;
                case "attempt.list":
                    r.attempts = TutorAttemptLedger.Capture(AuthenticatedLearner(q, q.student));
                    r.items = r.attempts.items;
                    r.detail = "Attempt history " + r.attempts.schema + ": learner=" + r.attempts.learner + "; total=" + r.attempts.total + "; failed=" + r.attempts.failed + "; readOnly=true";
                    break;
                case "security.audit":
                    r.security = TutorSecurityPrivacy.Capture();
                    r.items = r.security.items;
                    r.detail = "Security/privacy " + r.security.schema + ": " + r.security.overall + "; pending=" + r.security.pendingRequestCount + "; recoveryActions=" + r.security.recoveryActionCount + "; no telemetry";
                    break;
                case "compatibility.report":
                    r.compatibility = TutorCompatibility.Capture(q.runtimePath);
                    r.items = r.compatibility.items;
                    r.detail = "Compatibility " + r.compatibility.schema + ": " + r.compatibility.overall +
                        "; unity=" + r.compatibility.unityCompatibility + "; platform=" + r.compatibility.platformCompatibility +
                        "; optionalIsolation=true; degradationSafe=true";
                    break;
                case "mastery.assessment":
                    r.mastery = TutorMasteryAssessment.Capture(AuthenticatedLearner(q, q.student));
                    r.items = r.mastery.items;
                    r.detail = "Mastery assessment " + r.mastery.schema + ": student=" + r.mastery.student + "; concepts=" + r.mastery.conceptCount + "; mastered=" + r.mastery.masteredCount + "; due=" + r.mastery.dueCount;
                    break;
                case "mastery.export":
                    var masteryLearner = AuthenticatedLearner(q, q.student);
                    r.masteryExport = TutorMasteryAssessment.ExportJson(masteryLearner);
                    var exportedMastery = TutorMasteryAssessment.Export(masteryLearner);
                    r.items = new[] {"mastery.export.schema=" + exportedMastery.schema, "mastery.export.student=" + exportedMastery.student, "mastery.export.evidence=" + exportedMastery.evidence.Length, "mastery.export.readOnly=true"};
                    r.detail = "Mastery bundle " + exportedMastery.schema + " for " + exportedMastery.student + " (" + exportedMastery.evidence.Length + " evidence entries)";
                    break;
                case "acceptance.matrix":
                    r.acceptance = TutorAcceptanceMatrix.Capture();
                    r.items = r.acceptance.items;
                    r.detail = "Acceptance " + r.acceptance.schema + ": " + r.acceptance.overall + "; original=" + r.acceptance.originalRequirementCount + "; verified=" + r.acceptance.verifiedCompleteCount + "; awaiting=" + r.acceptance.awaitingAcceptanceCount + "; publicReady=false";
                    break;
                case "distribution.status":
                    r.distribution = TutorDistribution.Capture();
                    r.items = r.distribution.items;
                    r.detail = "Distribution " + r.distribution.schema + ": " + r.distribution.overall + "; package=" + r.distribution.packageName + "@" + r.distribution.packageVersion + "; checks=" + r.distribution.passedCheckCount + "/" + r.distribution.checkCount + "; private-only=true";
                    break;
                case "environment.status":
                    r.environment = TutorEnvironment.Capture();
                    r.items = r.environment.items;
                    r.detail = "Tutor environment " + r.environment.schema + ": " + r.environment.checks.Count(c => c.ok) + "/" + r.environment.checks.Length + " checks OK";
                    break;
                case "navigation":
                    var agent = Selection.activeGameObject ?
                        Selection.activeGameObject.GetComponent<NavMeshAgent>() : null;
                    r.detail = Navigation(agent);
                    break;
                case "runtime.assert":
                    if(!EditorApplication.isPlaying)
                        throw new InvalidOperationException("Play mode required");
                    r.checks = RuntimeChecks.Evaluate(q.steps);
                    r.detail = r.checks.Count(c => c.passed) + "/" + r.checks.Length + " runtime checks passed";
                    r.status = r.checks.Any(c => !c.passed) ? "FAIL" : "OK";
                    TutorLessonEvidence.RecordRuntimeForActiveLesson(q.action, r.status, r.checks, q.lesson);
                    break;
                case "input.status":
                    r.supported = VirtualInput.Available;
                    r.busy = VirtualInput.Busy || PhysicalInput.Busy;
                    r.checks = VirtualInput.Evidence;
                    if(!VirtualInput.Available)
                    {
                        r.status = "UNSUPPORTED";
                        r.detail = "Unsupported: optional Input System support is unavailable.";
                    }
                    else if(PhysicalInput.Busy)
                    {
                        r.status = "RUNNING";
                        r.detail = PhysicalInput.Status;
                    }
                    else
                    {
                        r.status = VirtualInput.Busy ? "RUNNING" : "OK";
                        r.detail = VirtualInput.Status;
                    }
                    break;
                case "bridge.diagnostics":
                    r.items = TutorAutomation.Diagnostics();
                    r.detail = "Bridge diagnostics available; state=" + TutorAutomation.EditorState();
                    break;
                default:
                    if(TutorInspection.IsInspectionAction(q.action))
                    {
                        r.inspection = TutorInspection.Run(q.action, q.target);
                        r.items = r.inspection.items;
                        r.detail = r.inspection.schema + " " + r.inspection.items.Length + " items; " + r.inspection.evidence.Length + " evidence; " + r.inspection.limitations.Length + " limitations";
                        r.status = r.inspection.limitations.Any(l => l != null && l.StartsWith("ERROR", StringComparison.Ordinal)) ? "FAIL" : "OK";
                        break;
                    }
                    throw new ArgumentException("Unsupported read-only action");
            }
            r.evidence = TutorEvidence.Build(q?.action, r);
            return r;
        }
        private static Response State(Request q, string status, string detail)
        {
            var r = new Response {
                id = q?.id, status = status, detail = detail, unity = Application.unityVersion,
                tutorVersion = Version, projectPath = ProjectPath,
                state = TutorAutomation.EditorState(),
                lastContactUtc = TutorAutomation.LastContactUtc,
                heartbeatUnix = TutorAutomation.HeartbeatUnix,
                lastResponseMs = TutorAutomation.LastResponseMs,
                protocolVersion = ProtocolVersion,
                requestHash = q?.id != null ? RememberedHash(q.id) : "",
                playing = EditorApplication.isPlaying, dirty = TutorAutomation.AnySceneDirty(),
                busy = VirtualInput.Busy || PhysicalInput.Busy || VisualCapture.Busy, supported = VirtualInput.Available,
                readsEnabled = ReadsEnabled, actionsEnabled = ActionsEnabled,
                trusted = TutorAutomation.IsTrustedRequest(q),
                trustedClientHash = TrustedClientHash(q),
                diagnostics = TutorAutomation.Diagnostics(),
                pendingRequests = TutorAutomation.PendingRequests().Where(x => q == null || x != q.id && x != "read-" + q.id).ToArray(),
                taskScopes = TutorAutomation.ScopeViews(),
                capabilities = CapabilityList(),
                cleanup = VirtualInput.Cleanup,
                measurements = VirtualInput.Measurements
            };
            r.evidence = TutorEvidence.Build(q?.action, r);
            return r;
        }
        private static Response Error(Request q, Exception e, string errorCode = null, bool retryable = false)
        {
            var r = State(q, "ERROR", e.Message);
            r.errorCode = errorCode;
            r.retryable = retryable;
            return r;
        }
        public static string Navigation(NavMeshAgent a)
        {
            if(!a) return "Select an object with a NavMeshAgent.";
            if(!EditorApplication.isPlaying) return "Enter Play mode to inspect navigation.";
            if(!a.isActiveAndEnabled) return "Agent disabled. Check control ownership.";
            if(!a.isOnNavMesh) return "Agent is off the NavMesh. Check agent type, bake and spawn position.";
            if(a.pathPending) return "Path calculation pending.";
            if(a.isStopped) return "Agent stopped. Check waiting state.";
            if(!a.hasPath) return "No active path. Check destination assignment or arrival.";
            if(a.pathStatus == NavMeshPathStatus.PathPartial)
                return "Partial path. Check disconnected areas, links and area mask.";
            if(a.pathStatus == NavMeshPathStatus.PathInvalid)
                return "Invalid path. Check the destination and bake.";
            return $"Complete path. Remaining distance {a.remainingDistance:F2} m";
        }

        private static string TrustedClientHash(Request q)
        {
            string clientId = q != null ? TutorAutomation.AuthenticatedClientId(q) : null;
            return string.IsNullOrEmpty(clientId) ? "" : Sha256(clientId);
        }
        private static string Sha256(string text)
        {
            using(var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text ?? ""));
                var sb = new System.Text.StringBuilder(hash.Length * 2);
                foreach(byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
        public static string RequestHash(Request request)
        {
            if(request == null) return "";
            var clone = JsonUtility.FromJson<Request>(JsonUtility.ToJson(request));
            if(clone != null) clone.trustKey = null;
            return Sha256(JsonUtility.ToJson(clone));
        }
        private static void RememberHash(string id, string hash)
        {
            if(!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(hash)) SessionState.SetString(HashPrefix + id, hash);
        }
        private static string RememberedHash(string id) => string.IsNullOrEmpty(id) ? "" : SessionState.GetString(HashPrefix + id, "");
        public static bool CanResume(string name, DateTime written, DateTime now)
        {
            return name.Length == 41 &&
                name.StartsWith("read-", StringComparison.Ordinal) &&
                name.EndsWith(".tmp", StringComparison.Ordinal) &&
                Guid.TryParseExact(name.Substring(5, 32), "N", out _) &&
                written <= now && now - written <= TimeSpan.FromMinutes(10);
        }
        public static void Maintenance()
        {
            if(!Directory.Exists(Root)) return;
            CleanupAbandoned();
            CleanupStaleTemps();
        }
        private static void CleanupAbandoned()
        {
            if(!Directory.Exists(Root)) return;
            DateTime staleCutoff = DateTime.UtcNow.AddMinutes(-10);
            foreach(var pattern in new[] {"claim-*.tmp", "act-*.tmp", "read-*.tmp"})
            foreach(var path in Directory.EnumerateFiles(Root, pattern))
            {
                string name = Path.GetFileName(path);
                bool readClaim = name.StartsWith("read-", StringComparison.Ordinal);
                if(readClaim)
                {
                    // Fresh read claims remain resumable for Poll; only expired
                    // ones become durable interruption evidence here.
                    DateTime written;
                    try { written = File.GetLastWriteTimeUtc(path); }
                    catch { continue; }
                    if(written >= staleCutoff) continue;
                }
                try
                {
                    if(!TryReadBoundedText(path, 131072, out string text)) continue;
                    Request request = null;
                    try { request = JsonUtility.FromJson<Request>(text); } catch { }
                    if(request != null && !string.IsNullOrEmpty(request.id) &&
                       Guid.TryParseExact(request.id, "N", out _) &&
                       (!readClaim || string.Equals(name, "read-" + request.id + ".tmp", StringComparison.Ordinal)))
                    {
                        string output = Path.Combine(Root, request.id + ".json");
                        if(!File.Exists(output))
                        {
                            RememberHash(request.id, RequestHash(request));
                            bool uncertainMutation = name.StartsWith("act-", StringComparison.Ordinal);
                            string errorCode = uncertainMutation ? "INTERRUPTED_OUTCOME_UNCERTAIN" : "INTERRUPTED_NOT_REPLAYED";
                            string detail = uncertainMutation ?
                                "Interrupted after mutating execution may have started; outcome is uncertain and was not retried automatically. Inspect scene/config/evidence before submitting a new request with fresh explicit approval." :
                                readClaim ?
                                    "Interrupted read claim expired before completion and was not replayed. Submit a new request with a fresh id." :
                                    "Interrupted claim was abandoned before execution and was not replayed. Submit a new request with a fresh id and explicit approval.";
                            var response = State(request, "ERROR", detail);
                            response.errorCode = errorCode;
                            response.retryable = false;
                            WriteResponseFile(output, response);
                        }
                    }
                }
                catch { }
                finally { try { File.Delete(path); } catch { } }
            }
        }
        private static void CleanupStaleTemps()
        {
            DateTime cutoff = DateTime.UtcNow.AddMinutes(-10);
            foreach(var pattern in new[] {"*.reply", "*.request.tmp"})
            foreach(var path in Directory.EnumerateFiles(Root, pattern))
            {
                try { if(File.GetLastWriteTimeUtc(path) < cutoff) File.Delete(path); } catch { }
            }
        }
        private static bool TryReadBoundedText(string path, int maxChars, out string text)
        {
            text = null;
            try
            {
                var info = new FileInfo(path);
                if(!info.Exists || info.Length > maxChars) return false;
                string value = File.ReadAllText(path);
                if(value.Length > maxChars) return false;
                text = value;
                return true;
            }
            catch { return false; }
        }
        private static void StopDependentOnAuthFailure(string authenticatedClientId)
        {
            // Only a caller that actually authenticated as this client may cancel
            // its own dependent operations. Untrusted request.clientId claims are
            // never matched against active owner IDs.
            if(string.IsNullOrEmpty(authenticatedClientId)) return;
            bool matchesInput = activeInputClientId.Length > 0 && string.Equals(activeInputClientId, authenticatedClientId, StringComparison.Ordinal);
            bool matchesAutomation = TutorAutomation.ActiveAutomationClientId.Length > 0 && string.Equals(TutorAutomation.ActiveAutomationClientId, authenticatedClientId, StringComparison.Ordinal);
            bool matchesVisual = activeVisualClientId.Length > 0 && string.Equals(activeVisualClientId, authenticatedClientId, StringComparison.Ordinal);
            if(!matchesInput && !matchesAutomation && !matchesVisual) return;
            if(matchesInput && VirtualInput.Busy) VirtualInput.Cancel();
            if(matchesInput && PhysicalInput.Busy) PhysicalInput.Cancel();
            if(matchesVisual && VisualCapture.Busy) VisualCapture.Cancel();
            if(matchesAutomation) TutorAutomation.CancelActive("Authorization failed for this client; dependent operation cancelled.", authenticatedClientId);
        }
        private static void WriteDenied(Request request, string message, string errorCode)
        {
            var denied = Error(request, new UnauthorizedAccessException(message), errorCode, false);
            string output = Path.Combine(Root, request.id + ".json");
            if(File.Exists(output))
            {
                // Never return an existing (possibly trusted) cached reply to a caller
                // whose request failed authorization. Record a conflict instead.
                denied.requestHash = RequestHash(request);
                WriteResponseFile(Path.Combine(Root, request.id + ".conflict.json"), denied);
                return;
            }
            WriteResponse(request.id, denied, false);
        }
        public static void StopDependentOperations(string detail, string clientId = null)
        {
            bool all = string.IsNullOrEmpty(clientId);
            bool cancelInput = all || (activeInputClientId.Length > 0 && string.Equals(activeInputClientId, clientId, StringComparison.Ordinal));
            if(cancelInput)
            {
                if(VirtualInput.Busy) VirtualInput.Cancel();
                if(PhysicalInput.Busy) PhysicalInput.Cancel();
            }
            bool cancelVisual = all || (activeVisualClientId.Length > 0 && string.Equals(activeVisualClientId, clientId, StringComparison.Ordinal));
            if(cancelVisual && VisualCapture.Busy) VisualCapture.Cancel();
            if(TutorAutomation.AutomationActive && (all || string.Equals(TutorAutomation.ActiveAutomationClientId, clientId, StringComparison.Ordinal)))
                TutorAutomation.CancelActive(detail, clientId);
        }
        private static void Poll()
        {
            if(EditorApplication.timeSinceStartup < next || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            next = EditorApplication.timeSinceStartup + .4;
            if(!ReadsEnabled && !ActionsEnabled && !TutorAutomation.TrustConfigured) return;
            if(VisualCapture.Busy && activeVisualClientId.Length > 0 && TutorCollaboration.Connected) VisualCapture.Cancel();
            string processing = null;
            DateTime started = DateTime.UtcNow;
            bool handled = false;
            try
            {
                Maintenance();
                var input = Path.Combine(Root, "request.json");
                if(File.Exists(input))
                {
                    Directory.CreateDirectory(Root);
                    var claim = Path.Combine(Root, "claim-" + Guid.NewGuid().ToString("N") + ".tmp");
                    File.Move(input, claim);
                    processing = claim;
                }
                else
                {
                    if((!ReadsEnabled && !TutorAutomation.TrustConfigured) || !Directory.Exists(Root)) return;
                    processing = Directory.EnumerateFiles(Root, "read-*.tmp")
                        .FirstOrDefault(p => CanResume(Path.GetFileName(p), File.GetLastWriteTimeUtc(p), DateTime.UtcNow));
                    if(processing == null) return;
                }
                var info = new FileInfo(processing);
                if(info.Length > 131072 || (info.Attributes & FileAttributes.ReparsePoint) != 0) return;
                var request = JsonUtility.FromJson<Request>(File.ReadAllText(processing));
                if(request == null || string.IsNullOrEmpty(request.id) ||
                   !Guid.TryParseExact(request.id, "N", out _)) return;
                handled = true;
                TutorAutomation.TouchContact();
                currentProcessingId = request.id;
                if(!string.IsNullOrEmpty(request.protocolVersion) && request.protocolVersion != ProtocolVersion)
                {
                    WriteResponse(request.id, Error(request, new InvalidOperationException("Incompatible bridge protocol: " + request.protocolVersion), "PROTOCOL_INCOMPATIBLE", false), false);
                    return;
                }
                string requestHash = RequestHash(request);
                RememberHash(request.id, requestHash);
                bool read = IsReadOnly(request.action);
                bool routine = IsRoutine(request.action);
                bool gated = IsGated(request.action);
                if(!read && !routine && !gated)
                {
                    WriteResponse(request.id, Error(request,
                        new ArgumentException("Unsupported action: " + request.action)), false);
                    return;
                }
                bool resumed = Path.GetFileName(processing).StartsWith("read-", StringComparison.Ordinal);
                if(resumed && !read)
                {
                    WriteResponse(request.id, Error(request,
                        new InvalidOperationException("A read claim cannot run a mutating action.")), false);
                    return;
                }
                string authenticatedClientId = TutorAutomation.AuthenticatedClientId(request);
                bool trusted = authenticatedClientId != null;
                bool credentialAttempt = !trusted && (!string.IsNullOrWhiteSpace(request.clientId) || !string.IsNullOrWhiteSpace(request.trustKey));
                if(credentialAttempt)
                {
                    // Supplying credentials is an explicit authentication attempt; a
                    // wrong or stale credential must fail closed instead of falling
                    // back to local read/actions session allowances.
                    WriteDenied(request, "Authorization failed: supplied local trust credentials are invalid or not authorized.", "AUTH_FAILED");
                    return;
                }
                if(read)
                {
                    if(!trusted)
                    {
                        bool inputStatus = request.action == "input.status";
                        bool visualStatus = request.action == "visual.capture.status";
                        bool allowed = (inputStatus || visualStatus) ? (ReadsEnabled || ActionsEnabled) : ReadsEnabled;
                        if(!allowed)
                        {
                            WriteDenied(request, "Local checks this session is disabled.", "UNAUTHORIZED");
                            return;
                        }
                    }
                }
                else if(trusted)
                {
                    if(routine && !request.approved)
                    {
                        StopDependentOnAuthFailure(authenticatedClientId);
                        WriteDenied(request, "Explicit approval is required for this action.", "APPROVAL_REQUIRED");
                        return;
                    }
                    if(request.action == "visual.capture.start" && !request.approved)
                    {
                        StopDependentOnAuthFailure(authenticatedClientId);
                        WriteDenied(request, "Explicit approval required for Game view capture.", "APPROVAL_REQUIRED");
                        return;
                    }
                    if(request.action == "lesson.package.apply" && !request.approved)
                    {
                        StopDependentOnAuthFailure(authenticatedClientId);
                        WriteDenied(request, "Explicit approval is required to apply a lesson package.", "APPROVAL_REQUIRED");
                        return;
                    }
                    if(gated)
                    {
                        string capability = VisualCaptureActions.Contains(request.action) ? "visual" :
                            request.action == "edit.apply" || request.action == "edit.rollback" ? "edit" :
                            request.action == "lesson.package.apply" ? "lessons" :
                            InputActions.Contains(request.action) ? "input" : "playmode";
                        if(!TutorAutomation.HasScope(authenticatedClientId, capability))
                        {
                            StopDependentOnAuthFailure(authenticatedClientId);
                            WriteDenied(request, "Task scope " + capability + " is not authorized. Send task.begin first.", "SCOPE_REQUIRED");
                            return;
                        }
                    }
                }
                else
                {
                    if(!ActionsEnabled)
                    {
                        WriteDenied(request, "Local actions this session is disabled.", "UNAUTHORIZED");
                        return;
                    }
                    bool needsApproval = routine || request.action == "input.sequence" || request.action == "input.start" ||
                        request.action == "input.observe" || request.action == "visual.capture.start" ||
                        request.action == "lesson.package.apply" || PlayActions.Contains(request.action);
                    if(needsApproval && !request.approved)
                    {
                        string message = request.action == "visual.capture.start" ? "Explicit approval required for Game view capture." :
                            request.action == "lesson.package.apply" ? "Explicit approval is required to apply a lesson package." :
                            InputActions.Contains(request.action) ?
                            "Explicit approval required for virtual input." : "Explicit approval is required for this action.";
                        StopDependentOnAuthFailure(authenticatedClientId);
                        WriteDenied(request, message, "APPROVAL_REQUIRED");
                        return;
                    }
                }
                if(Path.GetFileName(processing).StartsWith("claim-", StringComparison.Ordinal))
                {
                    var classified = Path.Combine(Root, (read ? "read-" : "act-") + request.id + ".tmp");
                    File.Move(processing, classified);
                    processing = classified;
                }
                string outputPath = Path.Combine(Root, request.id + ".json");
                if(File.Exists(outputPath))
                {
                    Response existing = null;
                    if(TryReadBoundedText(outputPath, MaxResponseFileChars, out string existingText))
                        try { existing = JsonUtility.FromJson<Response>(existingText); } catch { }
                    if(existing == null || (!string.IsNullOrEmpty(existing.requestHash) && existing.requestHash != requestHash))
                    {
                        var conflict = Error(request, new InvalidOperationException("Request id was already used with different content. Use a fresh id."), "ID_CONFLICT", false);
                        conflict.requestHash = requestHash;
                        WriteResponseFile(Path.Combine(Root, request.id + ".conflict.json"), conflict);
                    }
                    return;
                }
                if(read)
                {
                    Response response;
                    try {response = Inspect(request);}
                    catch(Exception e) {response = Error(request, e);}
                    WriteResponse(request.id, response, false);
                }
                else ExecuteAction(request);
            }
            catch(Exception e) {UnityEngine.Debug.LogWarning("Tutor local request failed: " + e.GetType().Name);}
            finally
            {
                currentProcessingId = null;
                if(handled) TutorAutomation.RecordResponse((float)(DateTime.UtcNow - started).TotalMilliseconds);
                try
                {
                    if(processing != null && File.Exists(processing)) File.Delete(processing);
                }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
        }
        private static void ExecuteAction(Request q)
        {
            try
            {
                if(!string.IsNullOrEmpty(q.action) && (UsesLessonDeveloper(q.action) || q.action.StartsWith("window.", StringComparison.Ordinal) || q.action=="catalog" || q.action=="check" || q.action == "context.snapshot"))
                    Lessons.UseDeveloper(AuthenticatedProfile(q));
                TutorCollaboration.Guard(q.action);
                switch(q.action)
                {
                    case "edit.apply":
                    {
                        if(!TutorAutomation.IsTrustedWithCapability(q, TutorControlledEditing.Capability) || !q.approved)
                            throw new InvalidOperationException("Trusted task capability 'edit' and explicit approved=true are required for controlled editing.");
                        var plan = TutorControlledEditing.Preview(q.operation, q.target, q.component, q.property, q.value);
                        if(!string.IsNullOrWhiteSpace(q.planId)) plan.planId = q.planId;
                        var applied = TutorControlledEditing.Apply(plan, true, true);
                        var editResponse = State(q, applied.applied ? "OK" : (applied.conflict ? "CONFLICT" : "ERROR"), "Controlled edit " + (applied.applied ? "applied" : "not applied"));
                        editResponse.editResult = applied;
                        editResponse.items = applied.items;
                        WriteResponse(q.id, editResponse, false);
                        break;
                    }
                    case "edit.rollback":
                    {
                        if(!TutorAutomation.IsTrustedWithCapability(q, TutorControlledEditing.Capability) || !q.approved)
                            throw new InvalidOperationException("Trusted task capability 'edit' and explicit approved=true are required for controlled rollback.");
                        var rolled = TutorControlledEditing.Rollback(q.entryId, true, true);
                        var rollbackResponse = State(q, rolled.rolledBack ? "OK" : "ERROR", "Controlled edit " + (rolled.rolledBack ? "rolled back" : "not rolled back"));
                        rollbackResponse.editResult = rolled;
                        rollbackResponse.items = rolled.items;
                        WriteResponse(q.id, rollbackResponse, false);
                        break;
                    }
                    case "attempt.record":
                        var attemptLearner = AuthenticatedLearner(q, q.student);
                        var record = TutorAttemptLedger.Record(attemptLearner, q.lesson, q.index, q.kind, q.outcome, q.note, q.independent);
                        var attemptResponse = State(q, "OK", "Attempt recorded");
                        attemptResponse.attempts = TutorAttemptLedger.Capture(attemptLearner);
                        attemptResponse.items = new[] {"attempt.id=" + record.id, "attempt.learner=" + record.learner, "attempt.lesson=" + record.lesson, "attempt.step=" + record.stepIndex, "attempt.kind=" + record.kind, "attempt.outcome=" + record.outcome, "attempt.progressMutation=false"};
                        WriteResponse(q.id, attemptResponse, false);
                        break;
                    case "mastery.evidence.add":
                        var masteryAddLearner = AuthenticatedLearner(q, q.student);
                        var addedMastery = TutorMasteryAssessment.RecordEvidence(masteryAddLearner, q.concept, q.kind, q.lesson, q.source, q.note, q.independent, q.aiAssisted, q.score, q.weight);
                        var masteryAddResponse = State(q, "OK", "Mastery evidence recorded");
                        masteryAddResponse.mastery = TutorMasteryAssessment.Capture(masteryAddLearner);
                        masteryAddResponse.items = new[] {"mastery.evidence=" + addedMastery.id, "student=" + addedMastery.student, "concept=" + addedMastery.concept, "kind=" + addedMastery.kind, "independent=" + addedMastery.independent.ToString().ToLowerInvariant(), "aiAssisted=" + addedMastery.aiAssisted.ToString().ToLowerInvariant(), "score=" + addedMastery.score, "progressMutation=false"};
                        WriteResponse(q.id, masteryAddResponse, false);
                        break;
                    case "mastery.evidence.import":
                    {
                        var masteryImportLearner = AuthenticatedLearner(q, q.student);
                        string bundleJson = q.evidenceJson ?? "";
                        if(string.IsNullOrWhiteSpace(bundleJson) || bundleJson.Length > 524288)
                            throw new ArgumentException("Mastery bundle JSON must be 1-524288 characters.");
                        TutorMasteryAssessment.Bundle importBundle;
                        try { importBundle = JsonUtility.FromJson<TutorMasteryAssessment.Bundle>(bundleJson); }
                        catch(Exception e) { throw new ArgumentException("Invalid mastery bundle: " + e.Message); }
                        if(importBundle == null || string.IsNullOrWhiteSpace(importBundle.student) ||
                           !string.Equals(importBundle.student, masteryImportLearner, StringComparison.Ordinal))
                            throw new UnauthorizedAccessException("Mastery bundle student is not authorized for the authenticated caller.");
                        var importedMastery = TutorMasteryAssessment.ImportJson(bundleJson, q.merge);
                        var masteryImportResponse = State(q, "OK", "Mastery evidence bundle imported");
                        masteryImportResponse.mastery = importedMastery;
                        masteryImportResponse.items = importedMastery.items;
                        WriteResponse(q.id, masteryImportResponse, false);
                        break;
                    }
                    case "lesson.share.export":
                        TutorLessonSharing.Preview sharePreview;
                        TutorLessonSharing.ExportToShared(q.lesson, q.author, out sharePreview);
                        var shareResponse = State(q, "OK", "Shared lesson bundle written locally");
                        shareResponse.share = sharePreview;
                        shareResponse.items = sharePreview.items;
                        WriteResponse(q.id, shareResponse, false);
                        break;
                    case "collab.participant":
                        var participant = TutorCollaborationLearning.RegisterParticipant(q.target, q.displayName, q.role, q.independentAi, q.consent);
                        var participantResponse = State(q, "OK", "Collaborative participant registered");
                        participantResponse.items = new[] {"participant=" + participant.id, "role=" + participant.role,
                            "independentAi=" + participant.independentAi.ToString().ToLowerInvariant(),
                            "consent=" + participant.consentToShare.ToString().ToLowerInvariant(), "progressMutation=false"};
                        WriteResponse(q.id, participantResponse, false);
                        break;
                    case "collab.objective":
                        if(string.Equals(q.operation, "publish", StringComparison.OrdinalIgnoreCase))
                        {
                            var peerList = string.IsNullOrWhiteSpace(q.sharedWith) ? Array.Empty<string>() : q.sharedWith.Split(new[]{','}, StringSplitOptions.RemoveEmptyEntries);
                            var published = TutorCollaborationLearning.PublishObjective(q.target, q.objectiveTitle, q.participantId, peerList, q.objectiveCompleted);
                            var publishResponse = State(q, "OK", "Shared collaborative objective published");
                            publishResponse.items = new[] {"objective=" + published.id, "owner=" + published.owner, "status=" + published.status, "progressMutation=false"};
                            WriteResponse(q.id, publishResponse, false);
                        }
                        else if(string.Equals(q.operation, "complete", StringComparison.OrdinalIgnoreCase))
                        {
                            var completed = TutorCollaborationLearning.CompleteObjective(q.target, q.participantId);
                            var completeResponse = State(q, "OK", "Collaborative objective completed by owner");
                            completeResponse.items = new[] {"objective=" + completed.id, "status=" + completed.status, "progressMutation=false"};
                            WriteResponse(q.id, completeResponse, false);
                        }
                        else throw new ArgumentException("operation must be publish or complete");
                        break;
                    case "input.sequence":
                    case "input.start":
                        if(!VirtualInput.Available)
                            throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
                        if(!TutorAutomation.IsTrustedWithCapability(q, "input") && !q.approved)
                            throw new InvalidOperationException("Explicit approval required for virtual input.");
                        if(VirtualInput.Busy || PhysicalInput.Busy)
                            throw new InvalidOperationException("Input sequence busy");
                        VirtualInput.Validate(q.phases, q.measurements);
                        var target = RuntimeChecks.Resolve(string.IsNullOrWhiteSpace(q.target) ? "Player" : q.target);
                        VirtualInput.Start(target, q.phases, true, q.measurements);
                        activeInputId = q.id;
                        activeInputAction = q.action ?? "input";
                        string inputClient = TutorAutomation.AuthenticatedClientId(q) ?? "";
                        activeInputClientId = inputClient;
                        activeInputTrustedClientId = inputClient;
                        WriteResponse(q.id, State(q, "RUNNING", VirtualInput.Status), false);
                        break;
                    case "input.observe":
                        if(!PhysicalInput.Available)
                            throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
                        if(!q.approved)
                            throw new InvalidOperationException("Explicit approval required for physical input observation.");
                        if(VirtualInput.Busy || PhysicalInput.Busy)
                            throw new InvalidOperationException("Input operation busy");
                        PhysicalInput.Validate(q.durationSeconds);
                        PhysicalInput.Start(null, q.durationSeconds, true);
                        activeInputId = q.id;
                        activeInputAction = q.action;
                        string observeClient = TutorAutomation.AuthenticatedClientId(q) ?? "";
                        activeInputClientId = observeClient;
                        activeInputTrustedClientId = observeClient;
                        WriteResponse(q.id, State(q, "RUNNING", PhysicalInput.Status), false);
                        break;
                    case "input.cancel":
                        if(!VirtualInput.Available)
                            throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
                        bool wasBusy = VirtualInput.Busy || PhysicalInput.Busy;
                        VirtualInput.Cancel();
                        PhysicalInput.Cancel();
                        if(wasBusy && (VirtualInput.Busy || PhysicalInput.Busy))
                            throw new InvalidOperationException("Input operation is busy and is not a cancellable sequence.");
                        WriteResponse(q.id, State(q, "OK", wasBusy ? "Cancelled" : "Idle"), false);
                        break;
                    case "visual.capture.start":
                        if(!q.approved)
                            throw new InvalidOperationException("Explicit approval required for Game view capture.");
                        if(VirtualInput.Busy || PhysicalInput.Busy || VisualCapture.Busy)
                            throw new InvalidOperationException("Visual capture session busy");
                        var visualRequest = VisualCapture.Validate(new VisualCaptureRequest {
                            label = q.visualLabel,
                            frameCount = q.visualFrameCount,
                            intervalSeconds = q.visualIntervalSeconds,
                            maxDimension = q.visualMaxDimension
                        });
                        VisualCapture.Start(visualRequest, true);
                        activeVisualId = q.id;
                        activeVisualAction = q.action;
                        activeVisualClientId = TutorAutomation.AuthenticatedClientId(q) ?? "";
                        var visualStartResponse = State(q, "RUNNING", VisualCapture.Status);
                        visualStartResponse.visualCapture = VisualCapture.CurrentReport;
                        visualStartResponse.cleanup = VisualCapture.Cleanup;
                        WriteResponse(q.id, visualStartResponse, false);
                        break;
                    case "visual.capture.cancel":
                        bool visualWasBusy = VisualCapture.Busy;
                        VisualCapture.Cancel();
                        if(visualWasBusy && VisualCapture.Busy)
                            throw new InvalidOperationException("Visual capture session is busy and could not be cancelled.");
                        var visualCancelResponse = State(q, "OK", visualWasBusy ? "Cancelled" : "Idle");
                        visualCancelResponse.cleanup = VisualCapture.Cleanup;
                        WriteResponse(q.id, visualCancelResponse, false);
                        break;
                    case "task.begin":
                        if(!TutorAutomation.IsTrustedRequest(q))
                            throw new InvalidOperationException("Trusted local assistant credentials are required for task.begin.");
                        var scopes = TutorAutomation.AddScopes(q.clientId, q.capabilities, q.ttlSeconds, q.id);
                        var beginResponse = State(q, "OK", "Task scopes updated");
                        beginResponse.taskScopes = scopes;
                        WriteResponse(q.id, beginResponse, false);
                        break;
                    case "task.end":
                        if(!TutorAutomation.IsTrustedRequest(q))
                            throw new InvalidOperationException("Trusted local assistant credentials are required for task.end.");
                        TutorAutomation.ClearClientScopes(q.clientId);
                        WriteResponse(q.id, State(q, "OK", "Task scopes cleared"), false);
                        break;
                    case "window.open":
                        string view = string.IsNullOrWhiteSpace(q.target) ? "lessons" : q.target.Trim().ToLowerInvariant();
                        if(view != "lessons" && view != "review" && view != "settings")
                            throw new ArgumentException("target must be lessons, review or settings");
                        if(view == "settings") StudyWindow.ShowSettings();
                        else StudyWindow.ShowView(view == "lessons");
                        var openResponse = State(q, "OK", "Opened Tutor Study window (" + view + ")");
                        openResponse.items = new[] {"window=Tutor Study", "view=" + view};
                        WriteResponse(q.id, openResponse, false);
                        break;
                    case "window.focus":
                        StudyWindow.FocusWindow();
                        var focusResponse = State(q, "OK", "Focused Tutor Study window");
                        focusResponse.items = new[] {"window=Tutor Study"};
                        WriteResponse(q.id, focusResponse, false);
                        break;
                    case "window.control":
                        var controlled = StudyWindow.RemoteControl(q.target);
                        var controlResponse = State(q, "OK", "Applied Tutor Study window control");
                        controlResponse.items = controlled;
                        WriteResponse(q.id, controlResponse, false);
                        break;
                    case "lesson.issue.add":
                        var addedIssue = TutorTeaching.AddDeferredIssue(q.category, q.summary, q.lesson, q.index);
                        var issueResponse = State(q, "OK", "Deferred " + addedIssue.category + " issue recorded");
                        issueResponse.items = new[] {"issue=" + addedIssue.id, "category=" + addedIssue.category, "status=" + addedIssue.status, "progressMutation=false"};
                        WriteResponse(q.id, issueResponse, false);
                        break;
                    case "lesson.issue.resolve":
                        var resolvedIssue = TutorTeaching.ResolveDeferredIssue(q.target, q.summary);
                        var resolveResponse = State(q, "OK", "Deferred issue resolved");
                        resolveResponse.items = new[] {"issue=" + resolvedIssue.id, "status=" + resolvedIssue.status, "progressMutation=false"};
                        WriteResponse(q.id, resolveResponse, false);
                        break;
                    case "lesson.select":
                        if(string.IsNullOrWhiteSpace(q.lesson)) throw new ArgumentException("lesson is required");
                        string selectedId = Lessons.Select(q.lesson);
                        var selectResponse = State(q, "OK", "Selected lesson " + selectedId);
                        selectResponse.items = new[] {"lesson=" + selectedId};
                        WriteResponse(q.id, selectResponse, false);
                        break;
                    case "lesson.reload":
                        Lessons.Reload();
                        var catalog = Lessons.Catalog();
                        var reloadResponse = State(q, "OK", "Reloaded " + catalog.Length + " lessons");
                        reloadResponse.items = catalog;
                        WriteResponse(q.id, reloadResponse, false);
                        break;
                    case "lesson.package.apply":
                    {
                        if(!q.approved)
                            throw new InvalidOperationException("Explicit approval is required to apply a lesson package.");
                        if(TutorAutomation.IsTrustedRequest(q) && !TutorAutomation.IsTrustedWithCapability(q, "lessons"))
                            throw new UnauthorizedAccessException("Trusted task capability 'lessons' is required to apply a lesson package.");
                        string packageJson = ValidatePackageJson(q.packageJson);
                        ValidateExpectedStateFingerprint(q.expectedStateFingerprint);
                        var appliedPackage = TutorLessonPacks.Apply(packageJson, true, q.replaceExisting, null, q.expectedStateFingerprint);
                        var packageResponse = State(q, "OK", appliedPackage.upToDate
                            ? "Lesson package " + appliedPackage.packageId + " version " + appliedPackage.packVersion + " is already up to date; no files written."
                            : "Applied lesson package " + appliedPackage.packageId + " version " + appliedPackage.packVersion +
                              "; call Lessons.Reload explicitly before selecting or displaying imported lessons.");
                        packageResponse.packageApply = appliedPackage;
                        var applyItems = new List<string>(appliedPackage.items ?? Array.Empty<string>());
                        applyItems.Add("reloadRequired=" + (appliedPackage.reloadRequired ? "true" : "false"));
                        applyItems.Add("progressMutation=false");
                        packageResponse.items = applyItems.Take(8).ToArray();
                        packageResponse.evidence = TutorEvidence.Build(q.action, packageResponse);
                        WriteResponse(q.id, packageResponse, false);
                        break;
                    }
                    case "lesson.temporary":
                        if(string.IsNullOrWhiteSpace(q.lessonJson)) throw new ArgumentException("lessonJson is required");
                        if(q.lessonJson.Length > 65536) throw new ArgumentException("Temporary lesson JSON is too large.");
                        Lessons.Pack pack;
                        try { pack = JsonUtility.FromJson<Lessons.Pack>(q.lessonJson); }
                        catch(Exception e) { throw new ArgumentException("Invalid temporary lesson JSON: " + e.Message); }
                        string tempId = Lessons.SetTemporary(pack);
                        var tempResponse = State(q, "OK", "Temporary lesson active: " + tempId);
                        tempResponse.items = new[] {"temporary=" + tempId, "steps=" + pack.steps.Length};
                        WriteResponse(q.id, tempResponse, false);
                        break;
                    case "lesson.clearTemporary":
                        Lessons.ClearTemporary();
                        WriteResponse(q.id, State(q, "OK", "Temporary lesson cleared"), false);
                        break;
                    case "play.enter":
                    case "play.exit":
                    case "verify.run":
                        if(TutorAutomation.AutomationActive)
                            throw new InvalidOperationException("Automation busy with request " + TutorAutomation.ActiveAutomationId + ".");
                        if(q.action == "verify.run") RuntimeChecks.Validate(q.steps);
                        TutorAutomation.BeginAutomation(q, q.action);
                        WriteResponse(q.id, State(q, "RUNNING", "Automation queued: " + q.action), false);
                        break;
                    default: throw new ArgumentException("Unsupported action: " + q.action);
                }
            }
            catch(TutorCollaboration.BlockedException e)
            {
                WriteResponse(q.id, Error(q, e, TutorCollaboration.BlockedCode, false), false);
            }
            catch(Exception e) {WriteResponse(q.id, Error(q, e), false);}
        }
        private static void OnInputFinished(string result, string detail, RuntimeChecks.Check[] checks)
        {
            if(string.IsNullOrEmpty(activeInputId)) return;
            var id = activeInputId;
            activeInputId = null;
            string finishedAction = string.IsNullOrWhiteSpace(activeInputAction) ? "input" : activeInputAction;
            activeInputAction = null;
            string trustedInputClient = activeInputTrustedClientId ?? "";
            activeInputClientId = "";
            activeInputTrustedClientId = "";
            try
            {
                var r = State(new Request {id = id}, result, detail);
                r.trusted = !string.IsNullOrEmpty(trustedInputClient);
                r.trustedClientHash = string.IsNullOrEmpty(trustedInputClient) ? "" : Sha256(trustedInputClient);
                r.checks = checks ?? Array.Empty<RuntimeChecks.Check>();
                if(finishedAction == "input.observe")
                {
                    r.physical = PhysicalInput.LastReport;
                    r.cleanup = PhysicalInput.Cleanup;
                    if(r.physical != null) r.items = r.physical.items ?? Array.Empty<string>();
                }
                r.evidence = TutorEvidence.Build(finishedAction, r);
                WriteResponse(id, r, true);
            }
            catch(Exception e) {Debug.LogWarning("Tutor local input result failed: " + e.GetType().Name);}
        }
        private static void OnVisualCaptureFinished(string status, string detail, VisualCaptureReport report)
        {
            if(string.IsNullOrEmpty(activeVisualId)) return;
            var id = activeVisualId;
            activeVisualId = null;
            string finishedAction = string.IsNullOrWhiteSpace(activeVisualAction) ? "visual.capture.start" : activeVisualAction;
            activeVisualAction = null;
            string trustedVisualClient = activeVisualClientId ?? "";
            activeVisualClientId = "";
            try
            {
                var r = State(new Request {id = id}, status, detail);
                r.trusted = !string.IsNullOrEmpty(trustedVisualClient);
                r.trustedClientHash = string.IsNullOrEmpty(trustedVisualClient) ? "" : Sha256(trustedVisualClient);
                r.visualCapture = report ?? VisualCapture.LastReport;
                r.cleanup = VisualCapture.Cleanup;
                r.items = r.visualCapture != null && r.visualCapture.items != null ? r.visualCapture.items : Array.Empty<string>();
                r.evidence = TutorEvidence.Build(finishedAction, r);
                WriteResponse(id, r, true);
            }
            catch(Exception e) {Debug.LogWarning("Tutor local visual capture result failed: " + e.GetType().Name);}
        }
        public static void CompleteAutomation(string id, string status, string detail, RuntimeChecks.Check[] checks = null, bool trusted = false, string trustedClientId = null, string action = null)
        {
            var started = DateTime.UtcNow;
            try
            {
                var r = State(new Request {id = id}, status, detail);
                r.trusted = trusted;
                r.trustedClientHash = trusted && !string.IsNullOrEmpty(trustedClientId) ? Sha256(trustedClientId) : "";
                if(checks != null) r.checks = checks;
                if(!string.IsNullOrEmpty(action) && (action == "verify.run" || action == "runtime.assert") && checks != null)
                    TutorLessonEvidence.RecordRuntimeForActiveLesson(action, status, checks, null);
                r.lastResponseMs = (float)(DateTime.UtcNow - started).TotalMilliseconds;
                r.evidence = TutorEvidence.Build("automation", r);
                WriteResponse(id, r, true);
                TutorAutomation.RecordResponse(r.lastResponseMs);
            }
            catch(Exception e) {Debug.LogWarning("Tutor local automation result failed: " + e.GetType().Name);}
        }
        private static void WriteResponse(string id, Response response, bool overwrite)
        {
            Directory.CreateDirectory(Root);
            string output = Path.Combine(Root, id + ".json");
            if(File.Exists(output) && !overwrite) return;
            WriteResponseFile(output, response);
        }
        [Serializable]
        private class BoundedErrorResponse
        {
            public string id,status,detail,errorCode,unity,tutorVersion,projectPath,protocolVersion,requestHash;
            public bool retryable,readsEnabled,actionsEnabled;
        }
        private static void WriteResponseFile(string output, Response response)
        {
            Directory.CreateDirectory(Root);
            string json = JsonUtility.ToJson(response);
                if(response.sourceIndex != null && json.EndsWith("}"))
                    json = json.Substring(0, json.Length - 1) + ",\"sourceIndex\":" + JsonUtility.ToJson(response.sourceIndex) + "}";
                if(response.projectIntelligence != null && json.EndsWith("}"))
                    json = json.Substring(0, json.Length - 1) + ",\"projectIntelligence\":" + JsonUtility.ToJson(response.projectIntelligence) + "}";
                if(response.physical != null && json.EndsWith("}"))
                    json = json.Substring(0, json.Length - 1) + ",\"physical\":" + JsonUtility.ToJson(response.physical) + "}";
                if(json.Length > MaxResponseFileChars)
                {
                    var bounded = new BoundedErrorResponse {
                        id = response.id,
                        status = "ERROR",
                        detail = "Response exceeded the bounded local response-file size. Request a narrower scope.",
                        errorCode = "RESPONSE_TOO_LARGE",
                        unity = response.unity,
                        tutorVersion = response.tutorVersion,
                        projectPath = response.projectPath,
                        protocolVersion = response.protocolVersion,
                        requestHash = response.requestHash,
                        retryable = false,
                        readsEnabled = response.readsEnabled,
                        actionsEnabled = response.actionsEnabled
                    };
                    json = JsonUtility.ToJson(bounded);
                }
                TutorSecurityPrivacy.WriteTextAtomic(output, json);
        }
    }
}
