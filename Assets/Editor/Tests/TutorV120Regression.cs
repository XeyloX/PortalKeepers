using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV120Regression
    {
        [Test]
        public void VisualEvidenceBuildsBoundedGraphsSignalsComparisonAndReadOnlyBridge()
        {
            TutorVisualEvidence.ResetHistory();
            var frames = new FrameTrace.Frame[24];
            for(int i = 0; i < frames.Length; i++)
            {
                frames[i] = new FrameTrace.Frame {
                    number = 100 + i, time = i * .02f, ms = i == 7 ? 33f : 16f,
                    position = new Vector3(i * .5f, i < 12 ? 1f : 0f, i * .25f),
                    velocity = new Vector3(1f, i == 7 ? 4f : 0f, .5f), active = true,
                    grounded = i >= 12, yaw = 20f + i * 2f, allocated = i == 7 ? 65536 : -1,
                    contact = i == 5 ? "Overlapping target" : "", hasPeer = i > 10, peer = new Vector3(2, 1, 2),
                    change = i == 12 ? "Landed" : ""
                };
            }
            var view = TutorVisualEvidence.Build(frames, "jump-debug", new[] {"editor.console.errors=0", "editor.console.warnings=1"});
            Assert.AreEqual("tutor-visual-evidence-1", view.schema);
            Assert.AreEqual(LocalBridge.Version, view.version);
            Assert.IsTrue(view.readOnly && view.bounded && !view.empty && !view.progressMutation);
            Assert.AreEqual(24, view.sampleCount);
            Assert.Greater(view.pathLength, 5f);
            Assert.GreaterOrEqual(view.groundedTransitions, 1);
            Assert.AreEqual(1, view.contactEvents);
            Assert.AreEqual(1, view.slowFrames);
            Assert.Greater(view.p95FrameMs, 15f);
            Assert.Greater(view.maxSpeed, 1f);
            Assert.Greater(view.yawSpan, 20f);
            Assert.AreEqual(65536f, view.maxAllocationBytes);
            Assert.AreEqual(2, view.graphs.Length);
            Assert.IsTrue(view.graphs.All(g => g.svg.StartsWith("<svg") && g.svg.Contains("<polyline") && g.svg.Length <= TutorVisualEvidence.MaxSvgChars));
            Assert.IsTrue(view.items.Any(i => i.StartsWith("visual.schema=tutor-visual-evidence-1")));
            Assert.IsTrue(view.items.Any(i => i.StartsWith("visual.graph[path]=")));
            Assert.IsTrue(view.items.Any(i => i.StartsWith("visual.signal[0]=")));
            Assert.Greater(view.signalRows.Length, 0);

            var bundle = TutorVisualEvidence.Bundle(view);
            Assert.IsTrue(bundle.Contains("tutor-visual-evidence-1") && bundle.Length > 100);
            var improvedFrames = frames.Select(f => new FrameTrace.Frame {
                number = f.number, time = f.time, ms = 10f, position = f.position, velocity = f.velocity,
                active = f.active, grounded = f.grounded, yaw = f.yaw, allocated = -1, contact = ""
            }).ToArray();
            var improved = TutorVisualEvidence.Build(improvedFrames, "jump-fixed");
            var cmp = TutorVisualEvidence.Compare(view, improved);
            Assert.AreEqual("tutor-visual-evidence-1", cmp.schema);
            Assert.IsTrue(cmp.readOnly && cmp.bounded);
            Assert.AreEqual("improved", cmp.classification);
            Assert.IsTrue(cmp.deltas.Any(d => d.metric == "p95FrameMs" && d.direction == "improved"));
            Assert.IsTrue(cmp.deltas.Any(d => d.metric == "slowFrames" && d.direction == "improved"));
            Assert.IsNotNull(cmp.summary);

            for(int i = 0; i < 12; i++) TutorVisualEvidence.Record(view);
            Assert.AreEqual(TutorVisualEvidence.MaxHistory, TutorVisualEvidence.HistoryCount);
            Assert.AreEqual(TutorVisualEvidence.MaxHistory, TutorVisualEvidence.Recent().Length);

            var empty = TutorVisualEvidence.Build(Array.Empty<FrameTrace.Frame>(), "none");
            Assert.IsTrue(empty.empty);
            Assert.AreEqual("no-samples", empty.verdict);
            Assert.AreEqual(0, empty.sampleCount);
            Assert.IsTrue(empty.limitations.Any(l => l.Contains("No FrameTrace samples")));
            Assert.IsTrue(empty.graphs.All(g => g.svg.Contains("No samples")));

            Assert.Throws<ArgumentNullException>(() => TutorVisualEvidence.Record(null));
            Assert.Throws<ArgumentNullException>(() => TutorVisualEvidence.Compare(null, view));
            Assert.IsTrue(LocalBridge.IsReadOnly("visual.evidence"));
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v120-visual", action = "visual.evidence", target = "runtime-trace"});
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.visual);
            Assert.AreEqual("tutor-visual-evidence-1", response.visual.schema);
            Assert.IsTrue(response.visual.readOnly && response.visual.bounded && !response.visual.progressMutation);
            Assert.AreEqual("runtime-trace", response.visual.label);
            Assert.IsNotNull(response.items);
            Assert.IsTrue(response.items.Any(i => i.StartsWith("visual.schema=")));
            Assert.IsTrue(response.evidence.items.Any(i => i.StartsWith("visual.")));
            var trust = TutorAutomation.LoadTrust();
            if(trust != null)
            {
                var json = JsonUtility.ToJson(response);
                Assert.IsFalse(json.Contains(trust.trustKey));
            }
        }
    }
}
