using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV132RuntimeAuditRegression
    {
        private static RuntimeChecks.Check Measurement(RuntimeChecks.Context context, string kind, string metric, string expected = "-1")
        {
            return RuntimeChecks.Evaluate(new RuntimeChecks.Step {
                label = kind + "." + metric, kind = "measurement", target = "Mover",
                measurement = kind, metric = metric, comparison = "ge", expected = expected
            }, context);
        }

        private static void AssertRejected(RuntimeChecks.Context context, string kind, string metric)
        {
            var check = Measurement(context, kind, metric);
            Assert.IsFalse(check.passed, kind + "." + metric + " must not read an unsupported/default field.");
            StringAssert.Contains("Unsupported measurement metric", check.detail, kind + "." + metric);
        }

        private static void AssertAccepted(RuntimeChecks.Context context, string kind, string metric, string expected)
        {
            var check = Measurement(context, kind, metric, expected);
            Assert.IsTrue(check.passed, kind + "." + metric + ": " + check.detail);
        }

        [Test]
        public void F13_generic_metric_aliases_require_adapter_support_for_the_selected_kind()
        {
            var context = new RuntimeChecks.Context {
                Measurements = new[] {
                    new RuntimeMeasurements.Result {
                        kind = "speed", target = "Mover", valid = true, unit = "m/s",
                        minimum = .5f, maximum = 2f, average = 1.2f, first = .4f, last = 1.8f,
                        speedHorizontalMaximum = 1f, speedVerticalMaximum = .5f, speedTotalMaximum = 2f,
                        landingTime = 0f, netRotation = 0f, transitions = 0, frameCount = 7, sampleCount = 7
                    },
                    new RuntimeMeasurements.Result {
                        kind = "displacement", target = "Mover", valid = true, unit = "m",
                        minimum = .1f, maximum = 1f, average = .55f, first = .1f, last = 1f,
                        netRotation = 0f, speedTotalMaximum = 0f
                    },
                    new RuntimeMeasurements.Result {
                        kind = "landingTime", target = "Mover", valid = true, unit = "s",
                        landingTime = .8f, airTime = .8f, takeoffTime = .1f,
                        maximum = .8f, last = .8f, minimum = 0f, average = 0f, first = 0f, transitions = 0
                    },
                    new RuntimeMeasurements.Result {
                        kind = "grounding", target = "Mover", valid = true, unit = "transitions",
                        transitions = 2, maximum = 2, minimum = 0f, average = 0f, first = 1f, last = 1f
                    },
                    new RuntimeMeasurements.Result {
                        kind = "rotation", target = "Mover", valid = true, unit = "degrees",
                        cumulativeRotation = 120f, netRotation = 60f,
                        minimum = 10f, maximum = 120f, average = 30f, first = 0f, last = 60f
                    },
                    new RuntimeMeasurements.Result {
                        kind = "custom-kind", target = "Mover", valid = true, unit = "units",
                        minimum = 1f, maximum = 2f, average = 1.5f, first = 1f, last = 2f
                    }
                }
            };

            // Generic aliases remain valid only where the selected adapter populates them.
            AssertAccepted(context, "speed", "maximum", "1.9");
            AssertAccepted(context, "speed", "average", "1.1");
            AssertAccepted(context, "speed", "horizontal", ".9");
            AssertAccepted(context, "speed", "total", "1.9");
            AssertAccepted(context, "displacement", "maximum", ".9");
            AssertAccepted(context, "displacement", "last", ".9");
            AssertAccepted(context, "landingTime", "landingTime", ".7");
            AssertAccepted(context, "landingTime", "maximum", ".7");
            AssertAccepted(context, "grounding", "transitions", "1");
            AssertAccepted(context, "grounding", "maximum", "1");
            AssertAccepted(context, "rotation", "netRotation", "59");
            AssertAccepted(context, "rotation", "average", "29");

            // landingTime has no minimum/average/first/last sample statistics.
            foreach(var metric in new[] {"minimum", "average", "avg", "first", "last", "final"})
                AssertRejected(context, "landingTime", metric);

            // Grounding results expose transition counts, not generic sample statistics or state aliases.
            foreach(var metric in new[] {"minimum", "average", "avg", "first", "last", "final"})
                AssertRejected(context, "grounding", metric);

            // Semantic and cross-kind measurement fields stay rejected.
            foreach(var (kind, metric) in new[] {
                ("speed", "landingTime"), ("speed", "netRotation"), ("speed", "transitions"),
                ("speed", "cumulativeRotation"),
                ("displacement", "landingTime"), ("displacement", "horizontal"), ("displacement", "speedTotalMaximum"),
                ("displacement", "transitions"), ("displacement", "takeoffTime"),
                ("landingTime", "transitions"), ("landingTime", "horizontal"),
                ("grounding", "horizontal"), ("custom-kind", "average")
            })
                AssertRejected(context, kind, metric);

            // Session-decorated fields are populated for every measurement kind.
            AssertAccepted(context, "speed", "sampleCount", "6");
            var speedInterval = RuntimeChecks.Evaluate(new RuntimeChecks.Step {
                kind = "measurement", target = "Mover", measurement = "speed", metric = "averageInterval",
                comparison = "ge", expected = "0"
            }, context);
            Assert.IsTrue(speedInterval.passed, speedInterval.detail);
        }

        [Test]
        public void F05_interior_contact_and_grounding_events_between_samples_are_counted_from_source_frames()
        {
            var frames = new FrameTrace.Frame[130];
            for(int i = 0; i < frames.Length; i++)
            {
                frames[i] = new FrameTrace.Frame {
                    number = i + 1, time = i * .02f, ms = 16f, position = new Vector3(0f, 0f, i * .1f),
                    velocity = new Vector3(0f, 0f, 1f), active = true, grounded = true, allocated = -1L
                };
            }
            // Index 1 is skipped by uniform 64-of-130 sampling (sample frames are 1, 3, ...).
            frames[1].contact = "interior-contact";
            frames[1].grounded = false;

            var view = TutorVisualEvidence.Build(frames, "interior-events");
            Assert.LessOrEqual(view.sampleCount, TutorVisualEvidence.MaxSamples);
            Assert.IsFalse(view.samples.Any(s => s.frame == 2), "Fixture precondition: the interior event frame is outside the sampled subset.");
            Assert.AreEqual(1, view.contactEvents, "Interior contact must be counted even when its frame is not sampled.");
            Assert.AreEqual(2, view.groundedTransitions, "Interior grounded/airborne excursion must contribute both transitions.");
            Assert.AreEqual("contacts-observed", view.verdict);
            Assert.IsTrue(view.limitations.Any(l => l.Contains("count every source frame")), string.Join(" | ", view.limitations));
            Assert.IsTrue(view.items.Any(i => i.Contains("groundedTransitions=2") && i.Contains("contacts=1")), string.Join(" | ", view.items));
        }

        [Test]
        public void F05_interior_slow_frame_is_counted_and_sampled_metrics_limitation_is_explicit()
        {
            var frames = new FrameTrace.Frame[130];
            for(int i = 0; i < frames.Length; i++)
            {
                frames[i] = new FrameTrace.Frame {
                    number = i + 1, time = i * .02f, ms = 16f, position = new Vector3(0f, 0f, i * .1f),
                    velocity = new Vector3(0f, 0f, 1f), active = true, grounded = true, allocated = -1L
                };
            }
            frames[1].ms = 42f;

            var view = TutorVisualEvidence.Build(frames, "interior-slow-frame");
            Assert.IsFalse(view.samples.Any(s => s.frame == 2));
            Assert.AreEqual(1, view.slowFrames, "Interior slow frame must not be lost to sample thinning.");
            Assert.AreEqual("slow-frames-observed", view.verdict);
            Assert.IsTrue(view.limitations.Any(l => l.Contains("graphs, path, speed, height, frame-time and sample payload use the sampled subset")),
                string.Join(" | ", view.limitations));
        }

        [Test]
        public void F21_coyote_buffer_grounded_and_airborne_assertions_evaluate_against_simulated_observations()
        {
            var target = new GameObject("V132CoyoteBufferTarget");
            try
            {
                var planCase = TutorGameplayVerification.CreatePlan("jump", "coyote-buffer", target.name).cases[0];
                Assert.AreEqual(4, planCase.phases.Length);
                Assert.IsTrue(planCase.phases[0].assertions.Any(a => a.kind == "grounded" && a.expected == "true"));
                Assert.IsTrue(planCase.phases[1].assertions.Any(a => a.kind == "grounded" && a.expected == "false"));
                Assert.IsTrue(planCase.phases[2].assertions.Any(a => a.kind == "measurement" && a.measurement == "grounding"));

                bool grounded = true;
                var grounding = new RuntimeMeasurements.Result {
                    kind = "grounding", target = target.name, valid = true, unit = "transitions",
                    transitions = 1, maximum = 1
                };
                var context = new RuntimeChecks.Context {
                    Position = _ => Vector3.zero,
                    SequencePosition = _ => Vector3.zero,
                    Grounded = _ => grounded,
                    Measurements = new[] {
                        new RuntimeMeasurements.Result {kind = "peakHeight", target = target.name, valid = true, unit = "m", maximum = .5f},
                        new RuntimeMeasurements.Result {kind = "landingTime", target = target.name, valid = true, unit = "s", landingTime = .6f, maximum = .6f},
                        grounding,
                        new RuntimeMeasurements.Result {kind = "groundedTransitions", target = target.name, valid = true, unit = "transitions", transitions = 1, maximum = 1}
                    }
                };

                // Phase 0: target moved forward and remains grounded.
                grounded = true;
                target.transform.position = new Vector3(0f, 0f, .2f);
                var evaluatedLabels = new List<string>();
                var checks = new List<RuntimeChecks.Check>();
                foreach(var step in planCase.phases[0].assertions)
                {
                    var check = RuntimeChecks.Evaluate(step, context);
                    Assert.IsTrue(check.passed, step.label + ": " + check.detail);
                    evaluatedLabels.Add(step.label);
                    checks.Add(check);
                }
                Assert.IsTrue(evaluatedLabels.Contains("Approach moved forward"));
                Assert.IsTrue(evaluatedLabels.Contains("Approach remains grounded"));

                // Phase 1: buffered jump leaves the ground.
                grounded = false;
                foreach(var step in planCase.phases[1].assertions)
                {
                    var check = RuntimeChecks.Evaluate(step, context);
                    Assert.IsTrue(check.passed, step.label + ": " + check.detail);
                    evaluatedLabels.Add(step.label);
                    checks.Add(check);
                }

                // Phase 2: grounding transition is observed after landing.
                grounded = true;
                foreach(var step in planCase.phases[2].assertions)
                {
                    var check = RuntimeChecks.Evaluate(step, context);
                    Assert.IsTrue(check.passed, step.label + ": " + check.detail);
                    evaluatedLabels.Add(step.label);
                    checks.Add(check);
                }
                CollectionAssert.AreEquivalent(planCase.assertions.Select(a => a.label).ToArray(), evaluatedLabels,
                    "Every declared coyote-buffer assertion must be evaluated, not only inspected structurally.");

                // Negative observations prove the grounded/airborne and transition assertions can fail.
                grounded = false;
                var wrongApproach = planCase.phases[0].assertions.First(a => a.label == "Approach remains grounded");
                var approachFailure = RuntimeChecks.Evaluate(wrongApproach, context);
                Assert.IsFalse(approachFailure.passed, "Airborne approach must fail the grounded approach assertion.");
                StringAssert.Contains("observed grounded=False", approachFailure.detail);

                grounded = true;
                var wrongJump = planCase.phases[1].assertions.First(a => a.label == "Buffered jump leaves ground");
                var jumpFailure = RuntimeChecks.Evaluate(wrongJump, context);
                Assert.IsFalse(jumpFailure.passed, "Jump that remains grounded must fail the airborne assertion.");
                StringAssert.Contains("observed grounded=True", jumpFailure.detail);

                grounding.transitions = 0;
                grounding.maximum = 0;
                var transitionFailure = RuntimeChecks.Evaluate(planCase.phases[2].assertions.First(a => a.measurement == "grounding"), context);
                Assert.IsFalse(transitionFailure.passed, "Missing grounding transition must fail the transition measurement assertion.");
                StringAssert.Contains("grounding.transitions", transitionFailure.detail);

                // The simulated passing run satisfies the plan classification evidence requirements.
                grounding.transitions = 1;
                grounding.maximum = 1;
                var outcome = TutorGameplayVerification.Classify(planCase, new LocalBridge.Response {
                    status = "OK", checks = checks.ToArray(), measurements = context.Measurements,
                    cleanup = new CleanupReport {overall = "full"}
                });
                Assert.AreEqual("passed", outcome.status, outcome.summary);
                Assert.IsTrue(outcome.passed);

                // Without an observation override and without a CharacterController, the live check still fails explicitly.
                var live = RuntimeChecks.Evaluate(planCase.phases[1].assertions.First(a => a.kind == "grounded"), new RuntimeChecks.Context());
                Assert.IsFalse(live.passed);
                StringAssert.Contains("Missing CharacterController", live.detail);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
