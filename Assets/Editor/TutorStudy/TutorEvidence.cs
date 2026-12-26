using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Structured diagnostic evidence for Stage B E01-E10. All collection is
    // bounded, read-only and local; reports never enable input or edit objects.
    public static class TutorEvidence
    {
        public const string Schema = "tutor-evidence-1";
        public const int MaxValues = 64, MaxObservations = 64, MaxMeasurements = 32;
        public const int MaxChecks = 64, MaxPhases = 64, MaxFollowUps = 8, MaxLogs = 24;
        public const int MaxPrerequisites = 12, MaxItems = 80;

        [Serializable] public class Prerequisite
        {
            public string name, label, detail;
            public bool required, satisfied;
        }
        [Serializable] public class BlockedDependent
        {
            public string label, prerequisite, reason;
        }
        [Serializable] public class FollowUp
        {
            public string label, kind, target, reason;
        }
        [Serializable] public class Observation
        {
            public string kind, target, component, property, actual, unit, source, explanationBasis, timestampUtc;
        }
        [Serializable] public class CheckEvidence
        {
            public string label, kind, category, target, component, property, expected, actual, unit, status;
            public string observation, measurement, explanation, explanationBasis, hypothesis;
            public bool passed;
        }
        [Serializable] public class PhaseEvidence
        {
            public int index, startedFrame, endedFrame;
            public string label, input;
            public bool closed;
            public float startedScaled, startedReal, endedScaled, endedReal;
            public string[] before, after;
        }
        [Serializable] public class TraceEntry
        {
            public string timestampUtc, source, level, message;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, action, status, detail, summary, cleanup;
            public bool bounded;
            public string[] bounds, categories, observations, measurements, explanations, hypotheses, items;
            public Observation[] values;
            public CheckEvidence[] checks;
            public PhaseEvidence[] phases;
            public Prerequisite[] prerequisites;
            public BlockedDependent[] blockedDependents;
            public FollowUp[] followUpChecks;
            public TraceEntry[] logs;
        }

        private static readonly List<PhaseEvidence> ActivePhases = new List<PhaseEvidence>();
        private static readonly List<GameObject[]> ActiveObjects = new List<GameObject[]>();
        private static PhaseEvidence[] lastPhases = Array.Empty<PhaseEvidence>();
        private static readonly List<TraceEntry> TraceRing = new List<TraceEntry>();
        private static readonly object TraceLock = new object();
        private static bool traceHooked;

        public static void ResetSequence(int phaseCount)
        {
            ActivePhases.Clear();
            ActiveObjects.Clear();
            lastPhases = Array.Empty<PhaseEvidence>();
            AddTrace("sequence", "info", "Reset sequence evidence for " + Mathf.Max(0, phaseCount) + " phases.");
        }

        public static void BeginPhase(int phaseNumber, string label, RuntimeMeasurements.Clock clock, GameObject[] objects) =>
            BeginPhase(phaseNumber, label, clock, objects, "");
        public static void BeginPhase(int phaseNumber, string label, RuntimeMeasurements.Clock clock, GameObject[] objects,
            string inputSummary)
        {
            if(ActivePhases.Count >= MaxPhases) return;
            string summary = inputSummary ?? "";
            if(summary.Length > 240) summary = summary.Substring(0, 240);
            var phase = new PhaseEvidence {
                index = phaseNumber, label = label ?? "", input = summary,
                startedScaled = clock.scaled, startedReal = clock.real, startedFrame = clock.frame,
                before = Snapshot(objects), closed = false
            };
            ActivePhases.Add(phase);
            ActiveObjects.Add(objects ?? Array.Empty<GameObject>());
            AddTrace("sequence", "info", "Begin phase " + phaseNumber + " " + phase.label + ".");
        }

        public static void EndPhase(int phaseNumber, RuntimeMeasurements.Clock clock)
        {
            for(int i = ActivePhases.Count - 1; i >= 0; i--)
            {
                var phase = ActivePhases[i];
                if(phase.index != phaseNumber || phase.closed) continue;
                phase.closed = true;
                phase.endedScaled = clock.scaled;
                phase.endedReal = clock.real;
                phase.endedFrame = clock.frame;
                phase.after = Snapshot(ActiveObjects[i]);
                AddTrace("sequence", "info", "End phase " + phaseNumber + ".");
                return;
            }
        }

        public static void CloseSequence()
        {
            float now = (float)EditorApplication.timeSinceStartup;
            for(int i = 0; i < ActivePhases.Count; i++)
            {
                var phase = ActivePhases[i];
                if(phase.closed) continue;
                phase.closed = true;
                phase.endedScaled = Time.time;
                phase.endedReal = now;
                phase.endedFrame = Time.frameCount;
                phase.after = Snapshot(ActiveObjects[i]);
            }
        }

        public static void CommitSequence()
        {
            lastPhases = ActivePhases.Take(MaxPhases).ToArray();
            ActivePhases.Clear();
            ActiveObjects.Clear();
        }

        public static Report Build(string action, LocalBridge.Response response)
        {
            EnsureTraceHook();
            var r = response ?? new LocalBridge.Response();
            string now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            AddTrace("evidence", r.status == "ERROR" ? "error" : "info", (action ?? "") + " -> " + (r.status ?? ""));
            var checks = (r.checks ?? Array.Empty<RuntimeChecks.Check>()).Take(MaxChecks).ToArray();
            var report = new Report {
                schema = Schema, version = LocalBridge.Version, generatedUtc = now,
                action = action ?? "", status = r.status ?? "", detail = r.detail ?? "",
                bounded = true,
                bounds = new[] {
                    "values<=" + MaxValues, "observations<=" + MaxObservations,
                    "measurements<=" + MaxMeasurements, "checks<=" + MaxChecks,
                    "phases<=" + MaxPhases, "followUpChecks<=" + MaxFollowUps,
                    "logs<=" + MaxLogs, "items<=" + MaxItems
                },
                cleanup = r.cleanup == null ? "" : r.cleanup.overall + " (" + (r.cleanup.items?.Length ?? 0) + " items)",
                items = (r.items ?? Array.Empty<string>()).Take(MaxItems).ToArray()
            };
            var values = new List<Observation>();
            var observations = new List<string>();
            var measurements = new List<string>();
            var explanations = new List<string>();
            var hypotheses = new List<string>();
            var checkEvidence = new List<CheckEvidence>();
            var followUps = new List<FollowUp>();

            foreach(var check in checks)
            {
                if(check == null) continue;
                string kind = check.kind ?? "";
                string category = Category(kind, check.target);
                string component = !string.IsNullOrWhiteSpace(check.component) ? check.component : InferComponent(kind);
                string property = !string.IsNullOrWhiteSpace(check.property) ? check.property :
                    (!string.IsNullOrWhiteSpace(kind) ? kind : check.label);
                bool inferred = check.explanationBasis == "inferred" || !string.IsNullOrWhiteSpace(check.likelyCause);
                string explanation = inferred ? "" : (check.explanation ?? "");
                string hypothesis = !string.IsNullOrWhiteSpace(check.likelyCause) ? check.likelyCause :
                    inferred ? (check.explanation ?? "") : "";
                string valueText = (check.actual ?? "") + (string.IsNullOrWhiteSpace(check.unit) ? "" : " " + check.unit);
                var ce = new CheckEvidence {
                    label = check.label ?? "", kind = kind, category = category, target = check.target ?? "",
                    component = component, property = property, expected = check.expected ?? "",
                    actual = check.actual ?? "", unit = check.unit ?? "",
                    status = check.passed ? "passed" : "failed", passed = check.passed,
                    observation = valueText, measurement = category == "measurement" ? valueText : "",
                    explanation = explanation, explanationBasis = string.IsNullOrWhiteSpace(check.explanationBasis) ? "measured" : check.explanationBasis,
                    hypothesis = hypothesis
                };
                checkEvidence.Add(ce);
                string obs = "kind=" + kind + ";target=" + ce.target + ";component=" + component + ";property=" + property +
                    ";actual=" + check.actual + ";expected=" + check.expected + ";unit=" + check.unit + ";status=" + ce.status;
                if(values.Count < MaxValues)
                    values.Add(new Observation {
                        kind = kind, target = ce.target, component = component, property = property,
                        actual = check.actual ?? "", unit = check.unit ?? "", source = "RuntimeChecks",
                        explanationBasis = ce.explanationBasis, timestampUtc = now
                    });
                if(observations.Count < MaxObservations) observations.Add(obs);
                if(!string.IsNullOrEmpty(explanation) && explanations.Count < MaxObservations)
                    explanations.Add(ce.label + ": " + explanation);
                if(!string.IsNullOrEmpty(hypothesis) && hypotheses.Count < MaxObservations)
                    hypotheses.Add(ce.label + ": " + hypothesis);
                if(!check.passed && followUps.Count < MaxFollowUps)
                    followUps.Add(new FollowUp {
                        label = "Follow up: " + ce.label,
                        kind = string.IsNullOrWhiteSpace(kind) ? "inspect" : kind,
                        target = ce.target,
                        reason = !string.IsNullOrEmpty(hypothesis) ? "Hypothesis: " + hypothesis : check.detail ?? ""
                    });
            }

            var inspectionEvidence = r.inspection?.evidence ?? Array.Empty<TutorInspection.EvidenceItem>();
            foreach(var item in inspectionEvidence.Take(MaxValues - values.Count))
            {
                if(item == null) continue;
                string observed = (item.observation ?? "") + "; actual=" + (item.actual ?? "") + "; status=" + (item.status ?? "");
                if(observations.Count < MaxObservations) observations.Add(observed);
                values.Add(new Observation {
                    kind = item.category ?? "", target = item.subject ?? "", component = item.category ?? "",
                    property = item.observation ?? "", actual = item.actual ?? "", unit = item.unit ?? "",
                    source = item.source ?? "inspection", explanationBasis = "observed",
                    timestampUtc = string.IsNullOrWhiteSpace(item.timestampUtc) ? now : item.timestampUtc
                });
            }

            foreach(var m in (r.measurements ?? Array.Empty<RuntimeMeasurements.Result>()).Take(MaxMeasurements))
            {
                if(m == null) continue;
                string line = "kind=" + m.kind + ";target=" + m.target + ";valid=" + m.valid + ";minimum=" + Fmt(m.minimum) +
                    ";maximum=" + Fmt(m.maximum) + ";average=" + Fmt(m.average) + ";first=" + Fmt(m.first) + ";last=" + Fmt(m.last) +
                    ";unit=" + m.unit + ";phase=" + m.phase + ";samples=" + m.sampleCount + ";frames=" + m.frameCount +
                    ";started=" + Fmt(m.firstTimestamp) + ";ended=" + Fmt(m.lastTimestamp) +
                    (string.IsNullOrEmpty(m.error) ? "" : ";error=" + m.error);
                measurements.Add(line);
                if(values.Count < MaxValues)
                    values.Add(new Observation {
                        kind = m.kind ?? "measurement", target = m.target ?? "", component = "RuntimeMeasurements",
                        property = "result", actual = !string.IsNullOrEmpty(m.error) ? m.error : line,
                        unit = m.unit ?? "", source = "RuntimeMeasurements", explanationBasis = "measured", timestampUtc = now
                    });
            }

            bool phaseAction = string.Equals(action, "input.sequence", StringComparison.OrdinalIgnoreCase) || string.Equals(action, "input.start", StringComparison.OrdinalIgnoreCase);
            var phases = phaseAction ? (ActivePhases.Count > 0 ? ActivePhases : lastPhases.ToList()).Take(MaxPhases).ToArray() : Array.Empty<PhaseEvidence>();
            var prerequisites = BuildPrerequisites(action, r);
            var blocked = BuildBlocked(action, r, prerequisites, checks.Length);
            foreach(var p in blocked)
                if(followUps.Count < MaxFollowUps)
                    followUps.Add(new FollowUp {
                        label = "Satisfy " + p.prerequisite, kind = "prerequisite", target = p.label,
                        reason = p.reason
                    });

            report.values = values.Take(MaxValues).ToArray();
            report.checks = checkEvidence.ToArray();
            report.observations = observations.Take(MaxObservations).ToArray();
            report.measurements = measurements.Take(MaxMeasurements).ToArray();
            report.explanations = explanations.Take(MaxObservations).ToArray();
            report.hypotheses = hypotheses.Take(MaxObservations).ToArray();
            report.phases = phases;
            report.categories = checkEvidence.Select(c => c.category)
                .Concat(values.Select(v => Category(v.kind, v.target)))
                .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToArray();
            report.prerequisites = prerequisites;
            report.blockedDependents = blocked;
            report.followUpChecks = followUps.Take(MaxFollowUps).ToArray();
            report.logs = SnapshotTrace();
            report.summary = report.schema + ": " + checkEvidence.Count + " checks (" +
                checkEvidence.Count(c => c.passed) + " passed), " + phases.Length + " phases, " +
                report.values.Length + " values, " + report.measurements.Length + " measurements, " +
                report.blockedDependents.Length + " blocked, " + report.followUpChecks.Length + " follow-ups, " +
                report.logs.Length + " log entries";
            return report;
        }

        public static string Category(string kind, string target)
        {
            string k = (kind ?? "").Trim().ToLowerInvariant();
            string t = (target ?? "").ToLowerInvariant();
            if(k == "measurement") return "measurement";
            if(k == "navigation" || k == "waiting") return "navigation";
            if(k == "grounded" || k == "trigger") return "physics";
            if(k == "movement" || k == "position" || k == "cameramovement" || k == "speed" || k == "jump") return "movement";
            if(k == "rotation" || k == "scale" || k == "facing") return "transform";
            if(k == "cursorlock" || k == "cursorvisible" || k == "applicationfocus" || k == "gameviewfocus") return "focus";
            if(k == "inputsystem" || k.StartsWith("input", StringComparison.Ordinal)) return "input";
            if(t.Contains("camera") || k.Contains("camera")) return "camera";
            if(k == "property" || k == "component" || k == "componentenabled" || k == "componentabsent" || k == "enabled" || k == "active") return "component-state";
            return string.IsNullOrEmpty(k) ? "general" : "runtime";
        }

        private static string InferComponent(string kind)
        {
            string k = (kind ?? "").Trim().ToLowerInvariant();
            if(k == "movement" || k == "position" || k == "rotation" || k == "scale" || k == "cameramovement" || k == "facing") return "Transform";
            if(k == "grounded" || k == "trigger") return "Collider";
            if(k == "navigation" || k == "waiting") return "NavMeshAgent";
            if(k == "cursorlock" || k == "cursorvisible" || k == "applicationfocus" || k == "gameviewfocus") return "InputSystem/Editor focus";
            if(k == "measurement" || k == "speed" || k == "jump") return "RuntimeMeasurements";
            if(k == "active" || k == "object" || k == "exists" || k == "selected" || k == "tag" || k == "layer" || k == "parent") return "GameObject";
            return "RuntimeChecks";
        }

        private static Prerequisite[] BuildPrerequisites(string action, LocalBridge.Response r)
        {
            string a = (action ?? "").ToLowerInvariant();
            bool runtime = a == "runtime.assert" || a == "verify.run" || a == "input.sequence" || a == "input.start" ||
                a == "input.observe" || a == "input.cancel" || a == "input.status" || a.StartsWith("play.", StringComparison.Ordinal);
            bool input = a.StartsWith("input.", StringComparison.Ordinal);
            bool gated = a == "input.sequence" || a == "input.start" || a == "input.observe" || a == "input.cancel" ||
                a == "play.enter" || a == "play.exit" || a == "verify.run";
            bool loaded = SceneManager.GetActiveScene().isLoaded;
            var list = new List<Prerequisite> {
                P("editor", "Unity Editor", true, true, "Evidence report is produced by the local Editor bridge."),
                P("scene", "Loaded scene", true, loaded, loaded ? "Active scene is loaded." : "No active scene is loaded.")
            };
            if(runtime)
                list.Add(P("playmode", "Play mode", true, EditorApplication.isPlaying,
                    EditorApplication.isPlaying ? "Play mode is active." : "Runtime checks and input sequences require Play mode."));
            if(input)
                list.Add(P("input-system", "Optional Input System", true, VirtualInput.Available,
                    VirtualInput.Available ? "Input System support is available." : "Optional Input System support is unavailable."));
            if(gated)
                list.Add(P("trusted-request", "Trusted or approved request", true, r.trusted || r.actionsEnabled,
                    r.trusted || r.actionsEnabled ? "Request is trusted or action approval is active." : "Explicit approval or trusted local credentials are required."));
            return list.Take(MaxPrerequisites).ToArray();
        }

        private static Prerequisite P(string name, string label, bool required, bool satisfied, string detail) =>
            new Prerequisite {name = name, label = label, required = required, satisfied = satisfied, detail = detail};

        private static BlockedDependent[] BuildBlocked(string action, LocalBridge.Response r, Prerequisite[] prerequisites, int checkCount)
        {
            var blocked = new List<BlockedDependent>();
            string a = (action ?? "").ToLowerInvariant();
            foreach(var p in prerequisites)
            {
                if(p.required && !p.satisfied && blocked.Count < MaxFollowUps)
                    blocked.Add(new BlockedDependent {
                        label = a == "runtime.assert" || a == "verify.run" ? "runtime assertions" :
                            a.StartsWith("input.", StringComparison.Ordinal) ? "input diagnostics or sequence" : "dependent checks",
                        prerequisite = p.name,
                        reason = p.detail
                    });
            }
            if(checkCount == 0 && (a == "runtime.assert" || a == "verify.run") && EditorApplication.isPlaying)
            {
                blocked.Add(new BlockedDependent {
                    label = "runtime assertions", prerequisite = "steps",
                    reason = r.detail ?? "No runtime checks were supplied or completed."
                });
            }
            return blocked.ToArray();
        }

        public static string[] Snapshot(GameObject[] objects)
        {
            if(objects == null || objects.Length == 0) return Array.Empty<string>();
            var lines = new List<string>();
            foreach(var go in objects)
            {
                if(lines.Count >= 12) break;
                if(go == null) continue;
                Vector3 p = go.transform.position;
                Vector3 e = go.transform.eulerAngles;
                lines.Add(go.name + ";position=(" + Fmt(p.x) + "," + Fmt(p.y) + "," + Fmt(p.z) + ");euler=(" +
                    Fmt(e.x) + "," + Fmt(e.y) + "," + Fmt(e.z) + ")");
            }
            return lines.ToArray();
        }

        private static string Fmt(float value) => value.ToString("F3", CultureInfo.InvariantCulture);

        private static void EnsureTraceHook()
        {
            if(traceHooked) return;
            traceHooked = true;
            Application.logMessageReceived += OnLog;
            AddTrace("evidence", "info", "Bounded diagnostic trace initialized.");
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            string level = type == LogType.Error || type == LogType.Exception || type == LogType.Assert ? "error" :
                type == LogType.Warning ? "warning" : "info";
            AddTrace("unity-log", level, condition ?? "");
        }

        private static void AddTrace(string source, string level, string message)
        {
            string safe = message ?? "";
            if(safe.Length > 240) safe = safe.Substring(0, 237) + "...";
            lock(TraceLock)
            {
                if(TraceRing.Count >= MaxLogs) TraceRing.RemoveAt(0);
                TraceRing.Add(new TraceEntry {
                    timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    source = source ?? "", level = level ?? "info", message = safe
                });
            }
        }

        private static TraceEntry[] SnapshotTrace()
        {
            lock(TraceLock) return TraceRing.Take(MaxLogs).ToArray();
        }
    }
}
