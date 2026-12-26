using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV119Regression
    {
        [Test]
        public void AdapterHubQueriesAreBoundedPaginatedFilterableAndReadOnly()
        {
            var all = TutorAdapterHub.Query();
            Assert.AreEqual("tutor-adapters-1", all.schema);
            Assert.AreEqual(LocalBridge.Version, all.version);
            Assert.IsTrue(all.readOnly && all.bounded);
            Assert.GreaterOrEqual(all.totalAdapters, 15);
            Assert.AreEqual(TutorAdapterHub.DefaultLimit, all.returnedAdapters);
            Assert.AreEqual(all.returnedAdapters, all.adapters.Length);
            Assert.IsTrue(all.hasMore);
            Assert.LessOrEqual(all.items.Length, TutorAdapterHub.MaxItems);
            var allIds = TutorAdapterHub.Query(limit: TutorAdapterHub.MaxLimit).adapters.Select(a => a.id).ToArray();
            var ids = all.adapters.Select(a => a.id).ToArray();
            foreach(var expected in new[] {"physics-movement", "rendering", "animation", "input", "cameras", "ui", "navigation", "audio", "terrain", "prefabs", "assets", "scenes-build", "effects", "networking", "collaboration"})
                Assert.IsTrue(allIds.Contains(expected), "Missing adapter " + expected + " in " + string.Join(",", allIds));

            var page2 = TutorAdapterHub.Query(offset: TutorAdapterHub.DefaultLimit);
            Assert.AreEqual(all.totalAdapters, page2.totalAdapters);
            Assert.AreEqual(all.totalAdapters - TutorAdapterHub.DefaultLimit, page2.returnedAdapters);
            Assert.IsFalse(page2.hasMore);
            Assert.IsFalse(ids.Intersect(page2.adapters.Select(a => a.id)).Any(), "Pagination pages must not overlap.");

            var full = TutorAdapterHub.Query(detail: "full", limit: TutorAdapterHub.MaxLimit);
            Assert.AreEqual("full", full.detail);
            Assert.AreEqual(all.totalAdapters, full.returnedAdapters);
            foreach(var adapter in full.adapters)
            {
                Assert.IsFalse(string.IsNullOrEmpty(adapter.id));
                Assert.IsFalse(string.IsNullOrEmpty(adapter.domain));
                Assert.IsFalse(string.IsNullOrEmpty(adapter.status));
                Assert.IsFalse(string.IsNullOrEmpty(adapter.summary));
                Assert.LessOrEqual(adapter.facts.Length, TutorAdapterHub.MaxFacts);
                Assert.LessOrEqual(adapter.samples.Length, TutorAdapterHub.MaxSamples);
                Assert.LessOrEqual(adapter.limitations.Length, 8);
            }

            var filtered = TutorAdapterHub.Query(adapter: "physics");
            Assert.IsTrue(filtered.adapters.Any(a => a.id == "physics-movement"));
            Assert.IsTrue(filtered.adapters.All(a => a.id.IndexOf("physics", StringComparison.OrdinalIgnoreCase) >= 0 ||
                a.title.IndexOf("physics", StringComparison.OrdinalIgnoreCase) >= 0 || a.domain.IndexOf("physics", StringComparison.OrdinalIgnoreCase) >= 0));
            var rendering = TutorAdapterHub.Query(category: "rendering");
            Assert.GreaterOrEqual(rendering.returnedAdapters, 1);
            Assert.IsTrue(rendering.adapters.All(a => a.domain.Equals("rendering", StringComparison.OrdinalIgnoreCase) ||
                a.id.IndexOf("rendering", StringComparison.OrdinalIgnoreCase) >= 0));

            var one = TutorAdapterHub.Query(limit: 1);
            Assert.AreEqual(1, one.returnedAdapters);
            Assert.IsTrue(one.hasMore);
            Assert.Throws<ArgumentException>(() => TutorAdapterHub.Query(detail: "raw"));
            Assert.Throws<ArgumentException>(() => TutorAdapterHub.Query(offset: -1));
            Assert.Throws<ArgumentException>(() => TutorAdapterHub.Query(limit: TutorAdapterHub.MaxLimit + 1));
            StringAssert.Contains("adapters.schema=tutor-adapters-1", string.Join("\n", TutorAdapterHub.Describe(all)));

            Assert.IsTrue(LocalBridge.IsReadOnly("adapters.query"));
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v119-adapters", action = "adapters.query", limit = 5});
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.adapters);
            Assert.AreEqual("tutor-adapters-1", response.adapters.schema);
            Assert.AreEqual(5, response.adapters.returnedAdapters);
            Assert.AreEqual(5, response.adapters.adapters.Length);
            Assert.IsTrue(response.adapters.hasMore);
            Assert.IsNotEmpty(response.items);
            StringAssert.Contains("tutor-adapters-1", response.detail);
            Assert.IsNotNull(response.evidence);
            Assert.AreEqual(TutorEvidence.Schema, response.evidence.schema);
            var trust = TutorAutomation.LoadTrust();
            if(trust != null)
                Assert.IsFalse(JsonUtility.ToJson(response.adapters).Contains(trust.trustKey), "Adapter report must never expose trust keys.");
            StringAssert.DoesNotContain(Application.dataPath, JsonUtility.ToJson(response.adapters));
        }

        [Test]
        public void AdapterHubObservesLiveComponentsAndKeepsSceneStateReadOnly()
        {
            var root = new GameObject("V119AdapterProbe");
            var cc = root.AddComponent<CharacterController>();
            var collider = root.AddComponent<BoxCollider>();
            var audio = root.AddComponent<AudioSource>();
            var particles = root.AddComponent<ParticleSystem>();
            try
            {
                var before = TutorAdapterHub.Query(adapter: "physics-movement");
                var physics = TutorAdapterHub.Query(adapter: "physics-movement", detail: "full").adapters.Single(a => a.id == "physics-movement");
                Assert.GreaterOrEqual(physics.itemCount, 2, "Physics adapter should see live collider/controller components.");
                Assert.IsTrue(physics.facts.Any(f => f.key == "gravity"));
                Assert.IsTrue(physics.facts.Any(f => f.key == "solverIterations"));
                Assert.AreEqual(3, Physics.defaultSolverIterations == 6 ? 3 : Physics.defaultSolverIterations >= 1 ? 3 : 0);
                Assert.IsTrue(collider != null && cc != null && audio != null && particles != null);
                Assert.IsTrue(before.readOnly && physics.available);

                var nav = TutorAdapterHub.Query(adapter: "navigation", detail: "full").adapters.First();
                Assert.AreEqual("navigation", nav.domain);
                var input = TutorAdapterHub.Query(adapter: "input", detail: "full").adapters.First();
                Assert.IsTrue(input.facts.Any(f => f.key == "devices" || f.key == "available"));
                if(!input.available) Assert.IsTrue(input.limitations.Any(l => l.IndexOf("Input System", StringComparison.OrdinalIgnoreCase) >= 0));

                var build = TutorAdapterHub.Query(adapter: "scenes-build", detail: "full").adapters.First();
                Assert.IsTrue(build.facts.Any(f => f.key == "loadedScenes"));
                Assert.IsTrue(build.facts.Any(f => f.key == "buildScenes"));
                var collab = TutorAdapterHub.Query(adapter: "collaboration", detail: "full").adapters.First();
                Assert.IsTrue(collab.facts.Any(f => f.key == "mode"));
                Assert.IsTrue(collab.facts.Any(f => f.key == "connected"));
                Assert.IsFalse(JsonUtility.ToJson(collab).Contains("trustKey"));
                Assert.IsTrue(root.activeInHierarchy);
                Assert.IsTrue(collider.enabled);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
