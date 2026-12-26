using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;
using Unity.Profiling;

namespace TutorStudy
{
    // Read-only performance inspection and threshold evaluation (Stage B U11-U20).
    // Collection is bounded and point-in-time; it never changes player settings.
    public static class TutorPerformanceInspection
    {
        public const string Schema = "tutor-performance-1";
        public const int MaxSamples = 8, MaxItems = 80, MaxSceneCount = 4096;

        [Serializable] public class SamplePoint
        {
            public string timestampUtc, source;
            public int frame;
            public double fps, cpuMs, renderMs, gcAllocBytes, managedBytes;
        }
        [Serializable] public class Comparison
        {
            public bool hasBaseline;
            public string baselineUtc, currentUtc, summary;
            public int baselineFrame, currentFrame;
            public double fpsDelta, frameTimeMsDelta, managedBytesDelta, nativeBytesDelta;
            public double gcCollectionsDelta, cpuMsDelta, renderMsDelta, gcAllocBytesDelta;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, graphicsDevice;
            public bool readOnly = true, bounded = true;
            public int frame, targetFrameRate, captureFramerate;
            public double fps, frameTimeMs;
            public float scaledDeltaMs, unscaledDeltaMs, fixedDeltaMs, maximumDeltaMs, smoothDeltaMs;
            public float timeScale, time, unscaledTime, fixedTime, realtime;
            public bool cpuTimingAvailable, gpuTimingAvailable, gcAllocAvailable, renderStatsAvailable;
            public double cpuFrameMs, gpuFrameMs, gcAllocBytes;
            public long managedBytes, nativeBytes, allocatedBytes, reservedBytes, unusedBytes;
            public long monoUsedBytes, monoHeapBytes, workingSetBytes, graphicsBytes;
            public int gcGen0, gcGen1, gcGen2;
            public double drawCalls, triangles, vertices;
            public int sceneRigidbodies, sceneColliders, sceneRigidbodies2D, sceneColliders2D;
            public int sampleCount;
            public SamplePoint[] samples;
            public Comparison comparison;
            public string[] items, limitations;
        }

        private static readonly List<SamplePoint> SampleRing = new List<SamplePoint>();
        private static Report previous;
        private static Report latest;

        public static Report Latest => latest;

        public static void ResetHistory()
        {
            SampleRing.Clear();
            previous = null;
            latest = null;
        }

        public static Report Capture() => CaptureInternal(true);

        private static Report CaptureInternal(bool recordHistory)
        {
            var limits = new List<string>();
            var r = new Report {version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)};
            r.frame = Time.frameCount;
            r.captureFramerate = Time.captureFramerate;
            r.targetFrameRate = Application.targetFrameRate;
            r.scaledDeltaMs = Time.deltaTime * 1000f;
            r.unscaledDeltaMs = Time.unscaledDeltaTime * 1000f;
            r.fixedDeltaMs = Time.fixedDeltaTime * 1000f;
            r.maximumDeltaMs = Time.maximumDeltaTime * 1000f;
            r.smoothDeltaMs = Time.smoothDeltaTime * 1000f;
            r.timeScale = Time.timeScale;
            r.time = Time.time;
            r.unscaledTime = Time.unscaledTime;
            r.fixedTime = Time.fixedTime;
            r.realtime = Time.realtimeSinceStartup;
            r.frameTimeMs = r.smoothDeltaMs > 0 ? r.smoothDeltaMs : r.unscaledDeltaMs;
            r.fps = r.frameTimeMs > 0.0001 ? 1000.0 / r.frameTimeMs : 0;

            bool ok;
            r.cpuFrameMs = ReadMarker(ProfilerCategory.Internal, "Main Thread", out ok);
            r.cpuTimingAvailable = ok;
            r.gpuFrameMs = ReadMarker(ProfilerCategory.Internal, "Gfx.WaitForPresentOnGfxThread", out ok);
            r.gpuTimingAvailable = ok;
            r.gcAllocBytes = ReadMarker(ProfilerCategory.Memory, "GC Allocated In Frame", out ok);
            r.gcAllocAvailable = ok;
            double draws = ReadMarker(ProfilerCategory.Render, "Draw Calls Count", out ok);
            double tris = ReadMarker(ProfilerCategory.Render, "Triangles Count", out ok);
            double verts = ReadMarker(ProfilerCategory.Render, "Vertices Count", out ok);
            r.renderStatsAvailable = ok;
            r.drawCalls = draws;
            r.triangles = tris;
            r.vertices = verts;
            if(!r.cpuTimingAvailable) limits.Add("CPU frame timing marker unavailable on this platform; cpuFrameMs unavailable.");
            if(!r.gpuTimingAvailable) limits.Add("GPU timing marker unavailable on this platform; gpuFrameMs is a present-wait observation, not a GPU hardware timer.");
            if(!r.gcAllocAvailable) limits.Add("GC allocation marker unavailable; use GC collection counts and managed memory totals.");
            if(!r.renderStatsAvailable) limits.Add("Render statistics markers unavailable; render counts are not reported as active data.");

            r.managedBytes = GC.GetTotalMemory(false);
            r.monoUsedBytes = Profiler.GetMonoUsedSizeLong();
            r.monoHeapBytes = Profiler.GetMonoHeapSizeLong();
            r.allocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
            r.reservedBytes = Profiler.GetTotalReservedMemoryLong();
            r.unusedBytes = Profiler.GetTotalUnusedReservedMemoryLong();
            r.nativeBytes = Math.Max(0, r.allocatedBytes - r.monoHeapBytes);
            r.graphicsBytes = Profiler.GetAllocatedMemoryForGraphicsDriver();
            try { using(var p = System.Diagnostics.Process.GetCurrentProcess()) r.workingSetBytes = p.WorkingSet64; }
            catch { r.workingSetBytes = -1; }
            r.gcGen0 = GC.CollectionCount(0);
            r.gcGen1 = GC.CollectionCount(1);
            r.gcGen2 = GC.CollectionCount(2);
            r.graphicsDevice = SystemInfo.graphicsDeviceName + ";type=" + SystemInfo.graphicsDeviceType + ";version=" + SystemInfo.graphicsDeviceVersion;
            r.sceneRigidbodies = CountScene<Rigidbody>(limits, "Rigidbody");
            r.sceneColliders = CountScene<Collider>(limits, "Collider");
            r.sceneRigidbodies2D = CountScene<Rigidbody2D>(limits, "Rigidbody2D");
            r.sceneColliders2D = CountScene<Collider2D>(limits, "Collider2D");

            var sample = new SamplePoint {
                timestampUtc = r.generatedUtc, source = "inspect.performance", frame = r.frame,
                fps = r.fps, cpuMs = r.cpuTimingAvailable ? r.cpuFrameMs : -1,
                renderMs = r.gpuTimingAvailable ? r.gpuFrameMs : -1,
                gcAllocBytes = r.gcAllocAvailable ? r.gcAllocBytes : -1, managedBytes = r.managedBytes
            };
            if(recordHistory)
            {
                if(SampleRing.Count >= MaxSamples) SampleRing.RemoveAt(0);
                SampleRing.Add(sample);
                r.sampleCount = SampleRing.Count;
                r.samples = SampleRing.ToArray();
                r.comparison = previous == null ? new Comparison {hasBaseline = false, baselineFrame = 0, currentFrame = r.frame, currentUtc = r.generatedUtc,
                    summary = "No earlier performance snapshot in this Editor session."} : Compare(previous, r);
                previous = Clone(r);
                latest = r;
            }
            else
            {
                r.sampleCount = SampleRing.Count;
                r.samples = SampleRing.ToArray();
                r.comparison = previous == null ? new Comparison {hasBaseline = false, baselineFrame = 0, currentFrame = r.frame, currentUtc = r.generatedUtc,
                    summary = "Read-only metric probe; no new baseline recorded."} : Compare(previous, r);
            }
            r.limitations = limits.ToArray();
            r.items = BuildItems(r);
            return r;
        }

        private static Comparison Compare(Report a, Report b)
        {
            var c = new Comparison {
                hasBaseline = true, baselineUtc = a.generatedUtc, currentUtc = b.generatedUtc,
                baselineFrame = a.frame, currentFrame = b.frame,
                fpsDelta = b.fps - a.fps, frameTimeMsDelta = b.frameTimeMs - a.frameTimeMs,
                managedBytesDelta = b.managedBytes - a.managedBytes, nativeBytesDelta = b.nativeBytes - a.nativeBytes,
                gcCollectionsDelta = (b.gcGen0 - a.gcGen0) + (b.gcGen1 - a.gcGen1) + (b.gcGen2 - a.gcGen2),
                cpuMsDelta = b.cpuTimingAvailable && a.cpuTimingAvailable ? b.cpuFrameMs - a.cpuFrameMs : 0,
                renderMsDelta = b.gpuTimingAvailable && a.gpuTimingAvailable ? b.gpuFrameMs - a.gpuFrameMs : 0,
                gcAllocBytesDelta = b.gcAllocAvailable && a.gcAllocAvailable ? b.gcAllocBytes - a.gcAllocBytes : 0
            };
            c.summary = "frame " + a.frame + " -> " + b.frame + "; fps delta " + Fmt(c.fpsDelta, "F2") +
                "; frame time delta " + Fmt(c.frameTimeMsDelta, "F3") + " ms; managed delta " + c.managedBytesDelta +
                " bytes; GC collections delta " + Fmt(c.gcCollectionsDelta, "F0");
            return c;
        }

        private static Report Clone(Report s)
        {
            return new Report {
                generatedUtc = s.generatedUtc, frame = s.frame, fps = s.fps, frameTimeMs = s.frameTimeMs,
                managedBytes = s.managedBytes, nativeBytes = s.nativeBytes,
                cpuTimingAvailable = s.cpuTimingAvailable, cpuFrameMs = s.cpuFrameMs,
                gpuTimingAvailable = s.gpuTimingAvailable, gpuFrameMs = s.gpuFrameMs,
                gcAllocAvailable = s.gcAllocAvailable, gcAllocBytes = s.gcAllocBytes,
                gcGen0 = s.gcGen0, gcGen1 = s.gcGen1, gcGen2 = s.gcGen2
            };
        }

        private static string[] BuildItems(Report r)
        {
            var items = new List<string> {
                "performance.schema=" + Schema,
                "performance.readOnly=true;bounded=true",
                "performance.frame=" + r.frame,
                "performance.fps=" + Fmt(r.fps, "F2"),
                "performance.frameTimeMs=" + Fmt(r.frameTimeMs, "F4"),
                "performance.scaledDeltaMs=" + Fmt(r.scaledDeltaMs, "F4"),
                "performance.unscaledDeltaMs=" + Fmt(r.unscaledDeltaMs, "F4"),
                "performance.fixedDeltaMs=" + Fmt(r.fixedDeltaMs, "F4"),
                "performance.maximumDeltaMs=" + Fmt(r.maximumDeltaMs, "F4"),
                "performance.smoothDeltaMs=" + Fmt(r.smoothDeltaMs, "F4"),
                "performance.timeScale=" + Fmt(r.timeScale, "F3"),
                "performance.time=" + Fmt(r.time, "F3"),
                "performance.unscaledTime=" + Fmt(r.unscaledTime, "F3"),
                "performance.fixedTime=" + Fmt(r.fixedTime, "F3"),
                "performance.realtime=" + Fmt(r.realtime, "F3"),
                "performance.captureFramerate=" + r.captureFramerate,
                "performance.targetFrameRate=" + r.targetFrameRate,
                "performance.cpuTiming.available=" + r.cpuTimingAvailable.ToString().ToLowerInvariant(),
                "performance.cpuFrameMs=" + (r.cpuTimingAvailable ? Fmt(r.cpuFrameMs, "F4") : "unavailable"),
                "performance.gpuTiming.available=" + r.gpuTimingAvailable.ToString().ToLowerInvariant(),
                "performance.gpuFrameMs=" + (r.gpuTimingAvailable ? Fmt(r.gpuFrameMs, "F4") + ";note=present-wait observation,not hardware timer" : "unavailable"),
                "performance.memory.managedBytes=" + r.managedBytes,
                "performance.memory.monoUsedBytes=" + r.monoUsedBytes,
                "performance.memory.monoHeapBytes=" + r.monoHeapBytes,
                "performance.memory.nativeBytes=" + r.nativeBytes,
                "performance.memory.allocatedBytes=" + r.allocatedBytes,
                "performance.memory.reservedBytes=" + r.reservedBytes,
                "performance.memory.unusedBytes=" + r.unusedBytes,
                "performance.memory.workingSetBytes=" + r.workingSetBytes,
                "performance.memory.graphicsBytes=" + r.graphicsBytes,
                "performance.gc.gen0=" + r.gcGen0,
                "performance.gc.gen1=" + r.gcGen1,
                "performance.gc.gen2=" + r.gcGen2,
                "performance.gcAlloc.available=" + r.gcAllocAvailable.ToString().ToLowerInvariant(),
                "performance.gcAllocBytes=" + (r.gcAllocAvailable ? Fmt(r.gcAllocBytes, "F0") : "unavailable"),
                "performance.render.available=" + r.renderStatsAvailable.ToString().ToLowerInvariant(),
                "performance.render.drawCalls=" + (r.renderStatsAvailable ? Fmt(r.drawCalls, "F0") : "unavailable"),
                "performance.render.triangles=" + (r.renderStatsAvailable ? Fmt(r.triangles, "F0") : "unavailable"),
                "performance.render.vertices=" + (r.renderStatsAvailable ? Fmt(r.vertices, "F0") : "unavailable"),
                "performance.graphicsDevice=" + r.graphicsDevice,
                "performance.physics.rigidbodies=" + r.sceneRigidbodies,
                "performance.physics.colliders=" + r.sceneColliders,
                "performance.physics.rigidbodies2D=" + r.sceneRigidbodies2D,
                "performance.physics.colliders2D=" + r.sceneColliders2D,
                "performance.samples.count=" + r.sampleCount,
                "performance.samples.bound=" + MaxSamples,
                "performance.samples.note=bounded ring of recent inspect.performance observations; not continuous profiling"
            };
            for(int i = 0; i < r.samples.Length; i++)
            {
                var s = r.samples[i];
                items.Add("performance.samples[" + i + "]=frame=" + s.frame + ";fps=" + Fmt(s.fps, "F2") + ";cpuMs=" +
                    (s.cpuMs >= 0 ? Fmt(s.cpuMs, "F4") : "unavailable") + ";renderMs=" +
                    (s.renderMs >= 0 ? Fmt(s.renderMs, "F4") : "unavailable") + ";gcAllocBytes=" +
                    (s.gcAllocBytes >= 0 ? Fmt(s.gcAllocBytes, "F0") : "unavailable") + ";managedBytes=" + s.managedBytes);
            }
            items.Add("performance.comparison.hasBaseline=" + (r.comparison != null && r.comparison.hasBaseline).ToString().ToLowerInvariant());
            if(r.comparison != null)
            {
                items.Add("performance.comparison.summary=" + r.comparison.summary);
                if(r.comparison.hasBaseline)
                {
                    items.Add("performance.comparison.fpsDelta=" + Fmt(r.comparison.fpsDelta, "F3"));
                    items.Add("performance.comparison.frameTimeMsDelta=" + Fmt(r.comparison.frameTimeMsDelta, "F4"));
                    items.Add("performance.comparison.managedBytesDelta=" + Fmt(r.comparison.managedBytesDelta, "F0"));
                    items.Add("performance.comparison.nativeBytesDelta=" + Fmt(r.comparison.nativeBytesDelta, "F0"));
                    items.Add("performance.comparison.gcCollectionsDelta=" + Fmt(r.comparison.gcCollectionsDelta, "F0"));
                }
            }
            return items.Take(MaxItems).ToArray();
        }

        public static bool TryMetric(string metric, out double value, out string unit, out string detail)
        {
            string key = (metric ?? "").Trim();
            string k = key.ToLowerInvariant();
            var r = CaptureInternal(false);
            switch(k)
            {
                case "fps": value = r.fps; unit = "fps"; detail = "Frames per second from current frame time."; return true;
                case "frametimems": case "frametime": value = r.frameTimeMs; unit = "ms"; detail = "Current frame time in milliseconds."; return true;
                case "scaleddeltams": value = r.scaledDeltaMs; unit = "ms"; detail = "Scaled frame delta."; return true;
                case "unscaleddeltams": value = r.unscaledDeltaMs; unit = "ms"; detail = "Unscaled frame delta."; return true;
                case "fixeddeltams": value = r.fixedDeltaMs; unit = "ms"; detail = "Fixed physics timestep."; return true;
                case "maximumdeltams": value = r.maximumDeltaMs; unit = "ms"; detail = "Maximum allowed frame delta."; return true;
                case "timesscale": case "timescale": value = r.timeScale; unit = ""; detail = "Current Time.timeScale."; return true;
                case "time": value = r.time; unit = "s"; detail = "Scaled time."; return true;
                case "unscaledtime": value = r.unscaledTime; unit = "s"; detail = "Unscaled time."; return true;
                case "realtime": value = r.realtime; unit = "s"; detail = "Realtime since startup."; return true;
                case "targetframerate": value = r.targetFrameRate; unit = "fps"; detail = "Application.targetFrameRate."; return true;
                case "cpuframems": case "cpu": if(!r.cpuTimingAvailable) { value = 0; unit = ""; detail = "CPU frame timing marker unavailable on this platform."; return false; } value = r.cpuFrameMs; unit = "ms"; detail = "Main Thread profiler marker observation."; return true;
                case "gpuframems": case "gpu": if(!r.gpuTimingAvailable) { value = 0; unit = ""; detail = "GPU timing marker unavailable on this platform."; return false; } value = r.gpuFrameMs; unit = "ms"; detail = "Present-wait observation."; return true;
                case "managedbytes": case "managedmemory": value = r.managedBytes; unit = "bytes"; detail = "GC.GetTotalMemory(false)."; return true;
                case "monousedbytes": value = r.monoUsedBytes; unit = "bytes"; detail = "Profiler mono used memory."; return true;
                case "monoheapbytes": value = r.monoHeapBytes; unit = "bytes"; detail = "Profiler mono heap memory."; return true;
                case "nativebytes": value = r.nativeBytes; unit = "bytes"; detail = "Allocated memory minus mono heap."; return true;
                case "allocatedbytes": value = r.allocatedBytes; unit = "bytes"; detail = "Profiler total allocated memory."; return true;
                case "reservedbytes": value = r.reservedBytes; unit = "bytes"; detail = "Profiler total reserved memory."; return true;
                case "unusedbytes": value = r.unusedBytes; unit = "bytes"; detail = "Profiler unused reserved memory."; return true;
                case "workingsetbytes": value = r.workingSetBytes; unit = "bytes"; detail = "Process working set."; return true;
                case "graphicsbytes": value = r.graphicsBytes; unit = "bytes"; detail = "Graphics driver allocated memory."; return true;
                case "gcgen0": value = r.gcGen0; unit = "collections"; detail = "Gen0 collection count."; return true;
                case "gcgen1": value = r.gcGen1; unit = "collections"; detail = "Gen1 collection count."; return true;
                case "gcgen2": value = r.gcGen2; unit = "collections"; detail = "Gen2 collection count."; return true;
                case "gcallocbytes": if(!r.gcAllocAvailable) { value = 0; unit = ""; detail = "GC allocation marker unavailable on this platform."; return false; } value = r.gcAllocBytes; unit = "bytes"; detail = "GC allocated in frame marker."; return true;
                case "drawcalls": if(!r.renderStatsAvailable) { value = 0; unit = ""; detail = "Render statistics marker unavailable."; return false; } value = r.drawCalls; unit = "draw calls"; detail = "Render draw calls marker."; return true;
                case "triangles": if(!r.renderStatsAvailable) { value = 0; unit = ""; detail = "Render statistics marker unavailable."; return false; } value = r.triangles; unit = "triangles"; detail = "Rendered triangles marker."; return true;
                case "vertices": if(!r.renderStatsAvailable) { value = 0; unit = ""; detail = "Render statistics marker unavailable."; return false; } value = r.vertices; unit = "vertices"; detail = "Rendered vertices marker."; return true;
                case "scenerigidbodies": case "rigidbodies": value = r.sceneRigidbodies; unit = "components"; detail = "Loaded scene Rigidbody components."; return true;
                case "scenecolliders": case "colliders": value = r.sceneColliders; unit = "components"; detail = "Loaded scene Collider components."; return true;
                case "scenerigidbodies2d": case "rigidbodies2d": value = r.sceneRigidbodies2D; unit = "components"; detail = "Loaded scene Rigidbody2D components."; return true;
                case "scenecolliders2d": case "colliders2d": value = r.sceneColliders2D; unit = "components"; detail = "Loaded scene Collider2D components."; return true;
                default:
                    value = 0; unit = ""; detail = "Unknown performance metric '" + key + "'; use inspect.performance metric names.";
                    return false;
            }
        }

        private static double ReadMarker(ProfilerCategory category, string name, out bool available)
        {
            available = false;
            try
            {
                using(var recorder = ProfilerRecorder.StartNew(category, name, 1))
                {
                    if(!recorder.Valid) return 0;
                    available = true;
                    return recorder.LastValue;
                }
            }
            catch { return 0; }
        }

        private static int CountScene<T>(List<string> limits, string name) where T : Component
        {
            var found = Resources.FindObjectsOfTypeAll<T>();
            int count = 0;
            for(int i = 0; i < found.Length && count < MaxSceneCount; i++)
            {
                var item = found[i];
                if(item != null && item.gameObject != null && item.gameObject.scene.IsValid()) count++;
            }
            if(count >= MaxSceneCount) limits.Add(name + " scene count bounded to " + MaxSceneCount + ".");
            return count;
        }

        private static string Fmt(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
    }
}
