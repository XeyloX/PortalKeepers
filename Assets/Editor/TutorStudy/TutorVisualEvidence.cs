using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace TutorStudy
{
    // Bounded, read-only visual debugging evidence: time-series graphs, SVG
    // markup, console/state correlation, bounded comparison history. No image
    // files, screenshots, scene writes, input, or progress mutation.
    public static class TutorVisualEvidence
    {
        public const string Schema = "tutor-visual-evidence-1";
        public const int MaxSamples = 64, MaxItems = 160, MaxHistory = 8, MaxSignalRows = 16, MaxSvgChars = 16384;

        [Serializable] public class Sample
        {
            public int index, frame;
            public float time, timeMs, speed, yaw;
            public Vector3 position, velocity;
            public bool active, grounded, hasPeer;
            public string change, contact, peer;
            public long allocated;
        }
        [Serializable] public class Graph
        {
            public string id, title, unit;
            public float minimum, maximum, average;
            public string svg;
        }
        [Serializable] public class Delta
        {
            public string metric;
            public float baseline, current, delta;
            public string direction;
        }
        [Serializable] public class View
        {
            public string schema = Schema, version, generatedUtc, label, verdict;
            public bool readOnly = true, bounded = true, empty, progressMutation;
            public int totalFrames, sampleCount, groundedTransitions, contactEvents, slowFrames, historyCount;
            public float duration, pathLength, displacement, maxSpeed, averageSpeed, minHeight, maxHeight;
            public float p95FrameMs, maxFrameMs, averageFrameMs, maxAllocationBytes, yawSpan;
            public string[] items, limitations, signalRows;
            public Graph[] graphs;
            public Sample[] samples;
            public float sourceEventRate;
        }
        [Serializable] public class Comparison
        {
            public string schema = Schema, baselineLabel, currentLabel, summary, classification;
            public bool readOnly = true, bounded = true;
            public int count;
            public Delta[] deltas;
        }

        private static readonly List<View> History = new List<View>();

        public static void ResetHistory()
        {
            History.Clear();
        }
        public static int HistoryCount => History.Count;
        public static View[] Recent()
        {
            return History.ToArray();
        }

        public static View Capture(string label = "")
        {
            var frames = new List<FrameTrace.Frame>();
            for(int i = 0; i < FrameTrace.Count; i++) frames.Add(FrameTrace.Get(i));
            var signals = new List<string>();
            try
            {
                var editor = TutorEditorInspection.Capture();
                signals.Add("editor.console.warnings=" + editor.totalWarnings + ";errors=" + editor.totalErrors +
                    ";exceptions=" + editor.totalExceptions + ";hooks=" + editor.console.Length);
                signals.Add("editor.missingScripts=" + editor.missingScriptCount + ";brokenReferences=" + editor.brokenReferenceCount +
                    ";dirty=" + (editor.undo != null && editor.undo.sceneDirty));
                foreach(var entry in (editor.console ?? Array.Empty<TutorEditorInspection.ConsoleEntry>())
                    .Skip(Math.Max(0, editor.console.Length - 8)))
                    signals.Add("console[" + entry.level + "]=" + entry.message);
            }
            catch(Exception e)
            {
                signals.Add("stateCorrelation=unavailable:" + e.GetType().Name);
            }
            return Build(frames.ToArray(), label, signals.ToArray());
        }

        public static View Build(FrameTrace.Frame[] frames, string label = "", string[] signals = null)
        {
            var sourceFrames = frames ?? Array.Empty<FrameTrace.Frame>();
            var all = SampleFrames(sourceFrames, MaxSamples);
            var report = new View {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                label = string.IsNullOrWhiteSpace(label) ? "visual-evidence" : label.Trim(),
                totalFrames = frames == null ? 0 : frames.Length,
                sampleCount = all.Length,
                empty = all.Length == 0,
                progressMutation = false
            };
            var limits = new List<string>();
            if(sourceFrames.Length > MaxSamples)
                limits.Add("Frames sampled uniformly to " + MaxSamples + " of " + sourceFrames.Length +
                    " source frames including first and last; graphs, path, speed, height, frame-time and sample payload use the sampled subset, while contactEvents, groundedTransitions and slowFrames count every source frame.");
            else if(sourceFrames.Length > 0)
                limits.Add("All " + sourceFrames.Length + " source frames are included; no sampling was applied.");
            if(signals != null)
                foreach(var signal in signals.Where(s => !string.IsNullOrEmpty(s)).Take(MaxSignalRows))
                    if(!string.IsNullOrEmpty(signal)) limits.Add("");
            report.signalRows = (signals ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Take(MaxSignalRows).ToArray();
            limits.RemoveAll(string.IsNullOrEmpty);
            report.limitations = limits.ToArray();
            if(all.Length == 0)
            {
                limits.Add("No FrameTrace samples are available. Start a trace only in explicitly authorized Play Mode, or use authorized verification fixtures.");
                report.limitations = limits.ToArray();
                report.graphs = new[] {
                    EmptyGraph("path", "Top-down path", "x/z"),
                    EmptyGraph("speed-time", "Speed and frame time", "m/s; ms")
                };
                report.verdict = "no-samples";
                report.items = Summarize(report);
                return report;
            }
            int sourceContacts = 0, sourceGroundedTransitions = 0, sourceSlowFrames = 0;
            for(int i = 0; i < sourceFrames.Length; i++)
            {
                var f = sourceFrames[i];
                if(!string.IsNullOrEmpty(f.contact)) sourceContacts++;
                if(f.ms > 1000f / 60f) sourceSlowFrames++;
                if(i > 0 && sourceFrames[i - 1].grounded != f.grounded) sourceGroundedTransitions++;
            }
            var samples = new List<Sample>();
            float path = 0f, maxSpeed = 0f, sumSpeed = 0f, minHeight = float.MaxValue, maxHeight = float.MinValue;
            float maxMs = 0f, sumMs = 0f, maxAlloc = -1f, minYaw = float.MaxValue, maxYaw = float.MinValue;
            for(int i = 0; i < all.Length; i++)
            {
                var f = all[i];
                float speed = f.velocity.magnitude;
                maxSpeed = Mathf.Max(maxSpeed, speed); sumSpeed += speed;
                minHeight = Mathf.Min(minHeight, f.position.y); maxHeight = Mathf.Max(maxHeight, f.position.y);
                maxMs = Mathf.Max(maxMs, f.ms); sumMs += f.ms;
                maxAlloc = Mathf.Max(maxAlloc, f.allocated);
                minYaw = Mathf.Min(minYaw, f.yaw); maxYaw = Mathf.Max(maxYaw, f.yaw);
                if(i > 0)
                {
                    var prev = all[i - 1];
                    path += Vector3.Distance(prev.position, f.position);
                }
                samples.Add(new Sample {
                    index = i, frame = f.number, time = f.time, timeMs = f.ms, speed = speed, yaw = f.yaw,
                    position = f.position, velocity = f.velocity, active = f.active, grounded = f.grounded,
                    hasPeer = f.hasPeer, change = f.change ?? "", contact = f.contact ?? "",
                    peer = f.hasPeer ? f.peer.x.ToString("F2", CultureInfo.InvariantCulture) + "," +
                        f.peer.y.ToString("F2", CultureInfo.InvariantCulture) + "," +
                        f.peer.z.ToString("F2", CultureInfo.InvariantCulture) : "",
                    allocated = f.allocated
                });
            }
            var sortedMs = all.Select(f => f.ms).OrderBy(x => x).ToArray();
            report.samples = samples.ToArray();
            report.duration = all.Length > 1 ? Mathf.Max(0f, all[all.Length - 1].time - all[0].time) : 0f;
            report.pathLength = path;
            report.displacement = all.Length > 1 ? Vector3.Distance(all[0].position, all[all.Length - 1].position) : 0f;
            report.maxSpeed = maxSpeed;
            report.averageSpeed = sumSpeed / all.Length;
            report.minHeight = minHeight;
            report.maxHeight = maxHeight;
            report.maxFrameMs = maxMs;
            report.averageFrameMs = sumMs / all.Length;
            report.p95FrameMs = sortedMs[Mathf.Clamp(Mathf.CeilToInt(.95f * sortedMs.Length) - 1, 0, sortedMs.Length - 1)];
            report.maxAllocationBytes = maxAlloc;
            report.yawSpan = all.Length > 1 ? Mathf.Abs(Mathf.DeltaAngle(minYaw, maxYaw)) : 0f;
            report.groundedTransitions = sourceGroundedTransitions;
            report.contactEvents = sourceContacts;
            report.slowFrames = sourceSlowFrames;
            report.graphs = new[] {
                BuildPathGraph(samples),
                BuildTimeGraph(samples)
            };
            report.limitations = limits.ToArray();
            report.verdict = sourceSlowFrames > 0 ? "slow-frames-observed" : sourceContacts > 0 ? "contacts-observed" : "bounded-trace";
            report.items = Summarize(report);
            return report;
        }

        private static FrameTrace.Frame[] SampleFrames(FrameTrace.Frame[] source, int max)
        {
            if(source == null || source.Length == 0 || max <= 0) return Array.Empty<FrameTrace.Frame>();
            if(source.Length <= max) return source.ToArray();
            if(max == 1) return new[] {source[0]};
            var result = new FrameTrace.Frame[max];
            int previous = -1;
            for(int i = 0; i < max; i++)
            {
                int index = (int)Math.Round((double)i * (source.Length - 1) / (max - 1));
                index = Math.Max(index, previous + 1);
                if(index > source.Length - 1) index = source.Length - 1;
                result[i] = source[index];
                previous = index;
            }
            return result;
        }
        private static Graph EmptyGraph(string id, string title, string unit) =>
            new Graph {id = id, title = title, unit = unit, svg = "<svg width=\"320\" height=\"180\"><text x=\"8\" y=\"20\">No samples</text></svg>"};

        private static Graph BuildPathGraph(List<Sample> samples)
        {
            float minX = samples.Min(s => s.position.x), maxX = samples.Max(s => s.position.x);
            float minZ = samples.Min(s => s.position.z), maxZ = samples.Max(s => s.position.z);
            float spanX = Mathf.Max(.001f, maxX - minX), spanZ = Mathf.Max(.001f, maxZ - minZ);
            var sb = new StringBuilder("<svg width=\"320\" height=\"180\"><rect width=\"320\" height=\"180\" fill=\"#101820\"/><polyline fill=\"none\" stroke=\"#33e0ff\" stroke-width=\"2\" points=\"");
            foreach(var s in samples)
            {
                float x = 10f + (s.position.x - minX) / spanX * 300f;
                float y = 10f + (s.position.z - minZ) / spanZ * 160f;
                sb.Append(x.ToString("F1", CultureInfo.InvariantCulture)).Append(',').Append(y.ToString("F1", CultureInfo.InvariantCulture)).Append(' ');
            }
            sb.Append("\"/></svg>");
            return new Graph {id = "path", title = "Top-down path (x east, z north)", unit = "x/z", svg = Clip(sb.ToString()), minimum = minX, maximum = maxX, average = (minX + maxX) / 2f};
        }

        private static Graph BuildTimeGraph(List<Sample> samples)
        {
            float maxMs = Mathf.Max(.01f, samples.Max(s => s.timeMs));
            float maxSpeed = Mathf.Max(.01f, samples.Max(s => s.speed));
            var sb = new StringBuilder("<svg width=\"320\" height=\"180\"><rect width=\"320\" height=\"180\" fill=\"#101820\"/><polyline fill=\"none\" stroke=\"#ffb347\" stroke-width=\"2\" points=\"");
            for(int i = 0; i < samples.Count; i++)
            {
                float x = 10f + (samples.Count == 1 ? 0f : (float)i / (samples.Count - 1) * 300f);
                float y = 170f - samples[i].timeMs / maxMs * 160f;
                sb.Append(x.ToString("F1", CultureInfo.InvariantCulture)).Append(',').Append(y.ToString("F1", CultureInfo.InvariantCulture)).Append(' ');
            }
            sb.Append("\"/><polyline fill=\"none\" stroke=\"#8cff66\" stroke-width=\"2\" points=\"");
            for(int i = 0; i < samples.Count; i++)
            {
                float x = 10f + (samples.Count == 1 ? 0f : (float)i / (samples.Count - 1) * 300f);
                float y = 170f - samples[i].speed / maxSpeed * 160f;
                sb.Append(x.ToString("F1", CultureInfo.InvariantCulture)).Append(',').Append(y.ToString("F1", CultureInfo.InvariantCulture)).Append(' ');
            }
            sb.Append("\"/></svg>");
            return new Graph {id = "speed-time", title = "Frame time (orange) and speed (green)", unit = "ms; m/s", svg = Clip(sb.ToString()), minimum = 0f, maximum = maxMs, average = samples.Average(s => s.timeMs)};
        }

        private static string Clip(string svg) => svg.Length <= MaxSvgChars ? svg : svg.Substring(0, MaxSvgChars - 1) + ">";

        private static string[] Summarize(View r)
        {
            var items = new List<string> {
                "visual.schema=" + Schema, "visual.label=" + r.label, "visual.samples=" + r.sampleCount + "/" + r.totalFrames,
                "visual.empty=" + r.empty.ToString().ToLowerInvariant(), "visual.verdict=" + r.verdict,
                "visual.readOnly=true;bounded=true;progressMutation=false;maxSamples=" + MaxSamples,
                "visual.duration=" + Fmt(r.duration) + ";pathLength=" + Fmt(r.pathLength) + ";displacement=" + Fmt(r.displacement),
                "visual.speed.max=" + Fmt(r.maxSpeed) + ";average=" + Fmt(r.averageSpeed),
                "visual.height.min=" + Fmt(r.minHeight) + ";max=" + Fmt(r.maxHeight),
                "visual.frameMs.avg=" + Fmt(r.averageFrameMs) + ";p95=" + Fmt(r.p95FrameMs) + ";max=" + Fmt(r.maxFrameMs) + ";slow=" + r.slowFrames,
                "visual.groundedTransitions=" + r.groundedTransitions + ";contacts=" + r.contactEvents + ";yawSpan=" + Fmt(r.yawSpan),
                "visual.allocation.max=" + Fmt(r.maxAllocationBytes)
            };
            foreach(var graph in r.graphs ?? Array.Empty<Graph>())
                items.Add("visual.graph[" + graph.id + "]=title=" + graph.title + ";unit=" + graph.unit + ";min=" + Fmt(graph.minimum) +
                    ";max=" + Fmt(graph.maximum) + ";avg=" + Fmt(graph.average) + ";svgChars=" + (graph.svg == null ? 0 : graph.svg.Length));
            for(int i = 0; i < r.signalRows.Length; i++) items.Add("visual.signal[" + i + "]=" + r.signalRows[i]);
            foreach(var lim in r.limitations) if(!string.IsNullOrEmpty(lim)) items.Add("visual.limitation=" + lim);
            return items.Take(MaxItems).ToArray();
        }

        public static View Record(View view)
        {
            if(view == null) throw new ArgumentNullException(nameof(view));
            if(History.Count >= MaxHistory) History.RemoveAt(0);
            History.Add(view);
            view.historyCount = History.Count;
            return view;
        }

        public static Comparison Compare(View baseline, View current)
        {
            if(baseline == null) throw new ArgumentNullException(nameof(baseline));
            if(current == null) throw new ArgumentNullException(nameof(current));
            var deltas = new List<Delta> {
                D("pathLength", baseline.pathLength, current.pathLength, true),
                D("displacement", baseline.displacement, current.displacement, true),
                D("maxSpeed", baseline.maxSpeed, current.maxSpeed, false),
                D("p95FrameMs", baseline.p95FrameMs, current.p95FrameMs, false),
                D("maxFrameMs", baseline.maxFrameMs, current.maxFrameMs, false),
                D("slowFrames", baseline.slowFrames, current.slowFrames, false),
                D("groundedTransitions", baseline.groundedTransitions, current.groundedTransitions, false),
                D("contacts", baseline.contactEvents, current.contactEvents, false),
                D("yawSpan", baseline.yawSpan, current.yawSpan, false)
            };
            int worse = deltas.Count(d => d.direction == "regressed");
            int better = deltas.Count(d => d.direction == "improved");
            string classification = worse > better ? "regressed" : better > worse ? "improved" : "similar";
            return new Comparison {
                baselineLabel = baseline.label, currentLabel = current.label, count = deltas.Count, deltas = deltas.ToArray(),
                classification = classification,
                summary = classification + ": " + better + " improved, " + worse + " regressed, " +
                    (deltas.Count - better - worse) + " unchanged/categorical; frame p95 " + Fmt(baseline.p95FrameMs) + " -> " +
                    Fmt(current.p95FrameMs) + " ms; path " + Fmt(baseline.pathLength) + " -> " + Fmt(current.pathLength)
            };
        }

        private static Delta D(string metric, float baseline, float current, bool largerIsBetter)
        {
            float delta = current - baseline;
            string direction = Mathf.Abs(delta) < .0001f ? "same" : (delta > 0f) == largerIsBetter ? "improved" : "regressed";
            return new Delta {metric = metric, baseline = baseline, current = current, delta = delta, direction = direction};
        }

        public static string Bundle(View view)
        {
            if(view == null) throw new ArgumentNullException(nameof(view));
            return JsonUtility.ToJson(view);
        }

        private static string Fmt(float value) => value.ToString("F3", CultureInfo.InvariantCulture);
    }
}
