using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;

public sealed class TutorV153Regression
{
    private static string Root => Path.Combine(Application.dataPath, "../Library/TutorStudy");
    private static string NewId() => Guid.NewGuid().ToString("N");
    private static readonly BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private static bool Reads
    {
        get => SessionState.GetBool("TutorStudy.LocalChecks.1", false);
        set => SessionState.SetBool("TutorStudy.LocalChecks.1", value);
    }
    private static bool Actions
    {
        get => SessionState.GetBool("TutorStudy.LocalActions.1", false);
        set => SessionState.SetBool("TutorStudy.LocalActions.1", value);
    }
    private static void RunPoll()
    {
        typeof(LocalBridge).GetField("next", PrivateStatic).SetValue(null, 0d);
        typeof(LocalBridge).GetMethod("Poll", PrivateStatic).Invoke(null, null);
    }
    private static LocalBridge.Response Read(string id)
    {
        string path = Path.Combine(Root, id + ".json");
        return File.Exists(path) ? JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(path)) : null;
    }
    private static LocalBridge.Response Send(LocalBridge.Request request, string rootOverride = null)
    {
        string root = rootOverride ?? Root;
        Directory.CreateDirectory(root);
        string staging = Path.Combine(root, request.id + ".staging");
        File.WriteAllText(staging, JsonUtility.ToJson(request));
        File.Move(staging, Path.Combine(root, "request.json"));
        RunPoll();
        string file = Path.Combine(root, request.id + ".json");
        return File.Exists(file) ? JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(file)) : null;
    }
    private static void DeletePaths(params string[] paths)
    {
        foreach(var path in paths) if(File.Exists(path)) File.Delete(path);
    }

    private sealed class ConstantAdapter : RuntimeMeasurements.IAdapter
    {
        private readonly RuntimeMeasurements.Config config;
        private RuntimeMeasurements.Result result;
        public ConstantAdapter(RuntimeMeasurements.Config config) { this.config = config; }
        public void Start(GameObject target, RuntimeMeasurements.Config config)
        {
            this.config.kind = config.kind;
            result = new RuntimeMeasurements.Result {kind = config.kind, target = target != null ? target.name : config.target, valid = true, unit = "units", minimum = 1, maximum = 2, average = 1.5f, first = 1, last = 2};
        }
        public void Sample(float time, float deltaTime) { }
        public void Finish() { }
        public RuntimeMeasurements.Result Result => result;
    }

    [Test]
    public void MeasurementsValidateBoundsAndCustomAdapters()
    {
        RuntimeMeasurements.Validate(null);
        RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "displacement", target = "Mover"}});
        Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new RuntimeMeasurements.Config[0]));
        Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(Enumerable.Repeat(new RuntimeMeasurements.Config {kind = "displacement", target = "Mover"}, 17).ToArray()));
        Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "not-a-kind", target = "Mover"}}));
        Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "displacement", target = "Mover", timeDomain = "bogus"}}));
        Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "displacement", target = "Mover", dimension = "bogus"}}));
        RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "displacement", target = "Mover", timeDomain = "unscaled", dimension = "horizontal", up = Vector3.up, phase = 2}});

        RuntimeMeasurements.RegisterAdapter("v153-constant", (target, config) => new ConstantAdapter(config));
        try
        {
            var config = new RuntimeMeasurements.Config {kind = "v153-constant", target = "ProbeTarget", adapter = "v153-constant"};
            RuntimeMeasurements.Validate(new[] {config});
            var target = new GameObject("ProbeTarget");
            try
            {
                var session = new RuntimeMeasurements.Session();
                session.Start(new[] {config}, target, new RuntimeMeasurements.Clock {scaled = 1f, unscaled = 1f, fixedTime = 0f, real = 1f, frame = 1});
                session.Sample(new RuntimeMeasurements.Clock {scaled = 2f, unscaled = 2f, fixedTime = 0f, real = 2f, frame = 2});
                session.Finish(new RuntimeMeasurements.Clock {scaled = 3f, unscaled = 3f, fixedTime = 0f, real = 3f, frame = 3});
                Assert.AreEqual(1, session.Results.Length);
                Assert.IsTrue(session.Results[0].valid, session.Results[0].error);
                Assert.AreEqual("ProbeTarget", session.Results[0].target);
                Assert.AreEqual(1f, session.Results[0].minimum);
                Assert.AreEqual(2f, session.Results[0].maximum);
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }
        finally { RuntimeMeasurements.UnregisterAdapter("v153-constant"); }
        Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "v153-constant", target = "ProbeTarget", adapter = "v153-constant"}}));
    }

    [Test]
    public void BuiltInMovementSpeedRotationAndPerPhaseMeasurementsAreBoundedAndAccurate()
    {
        var mover = new GameObject("V153Mover");
        try
        {
            var session = new RuntimeMeasurements.Session();
            var startClock = new RuntimeMeasurements.Clock {scaled = 0f, unscaled = 0f, fixedTime = 0f, real = 10f, frame = 0};
            session.Start(new[] {
                new RuntimeMeasurements.Config {kind = "displacement", target = "V153Mover"},
                new RuntimeMeasurements.Config {kind = "speed", target = "V153Mover", timeDomain = "scaled", dimension = "total"},
                new RuntimeMeasurements.Config {kind = "velocity", target = "V153Mover", timeDomain = "scaled"},
                new RuntimeMeasurements.Config {kind = "rotation", target = "V153Mover"}
            }, mover, startClock, 2f);

            mover.transform.position = new Vector3(.3f, 0, 0);
            mover.transform.rotation = Quaternion.Euler(0, 30, 0);
            session.Sample(new RuntimeMeasurements.Clock {scaled = .5f, unscaled = 1f, fixedTime = .5f, real = 10.5f, frame = 10});
            mover.transform.position = new Vector3(.6f, 0, 0);
            mover.transform.rotation = Quaternion.Euler(0, 60, 0);
            session.Sample(new RuntimeMeasurements.Clock {scaled = 1f, unscaled = 2f, fixedTime = 1f, real = 11f, frame = 20});
            // Duplicate timestamps must not inflate samples or speed.
            mover.transform.position = new Vector3(9f, 0, 0);
            session.Sample(new RuntimeMeasurements.Clock {scaled = 1f, unscaled = 2f, fixedTime = 1f, real = 11f, frame = 20});
            mover.transform.position = new Vector3(.6f, 0, 0);
            session.Finish(new RuntimeMeasurements.Clock {scaled = 1.5f, unscaled = 3f, fixedTime = 1.5f, real = 11.5f, frame = 30});

            Assert.AreEqual(4, session.Results.Length);
            foreach(var result in session.Results)
            {
                Assert.IsTrue(result.valid, result.kind + ": " + result.error);
                Assert.AreEqual("scaled", result.timeDomain);
                Assert.GreaterOrEqual(result.sampleCount, 2, result.kind);
                Assert.AreEqual(2f, result.requestedDuration, .001f, result.kind);
                Assert.AreEqual(1.5f, result.actualDuration, .001f, result.kind);
                Assert.AreEqual("V153Mover", result.target);
            }
            var displacement = session.Results.First(r => r.kind == "displacement");
            Assert.AreEqual(.6f, displacement.maximum, .01f);
            Assert.AreEqual(.6f, displacement.last, .01f);
            var speed = session.Results.First(r => r.kind == "speed");
            Assert.Greater(speed.maximum, 0f);
            Assert.LessOrEqual(speed.maximum, 1.3f, "Peak speed should reflect .3m per .5s, not the duplicate timestamp jump.");
            var rotation = session.Results.First(r => r.kind == "rotation");
            Assert.Greater(rotation.cumulativeRotation, 30f);
            Assert.AreEqual(60f, rotation.netRotation, .5f);
            Assert.AreEqual(60f, rotation.maximum, .5f);

            // Phase-scoped displacement starts from that phase's own baseline.
            var phaseSession = new RuntimeMeasurements.Session();
            var phaseConfig = new RuntimeMeasurements.Config {kind = "displacement", target = "V153Mover", phase = 2};
            phaseSession.Start(new[] {phaseConfig}, mover, startClock);
            mover.transform.position = new Vector3(5, 0, 0);
            phaseSession.BeginPhase(1, "move", new RuntimeMeasurements.Clock {scaled = 1, unscaled = 1, fixedTime = 1, real = 12, frame = 40});
            mover.transform.position = new Vector3(6, 0, 0);
            phaseSession.Sample(new RuntimeMeasurements.Clock {scaled = 1.5f, unscaled = 1.5f, fixedTime = 1.5f, real = 12.5f, frame = 45});
            phaseSession.EndPhase(1, new RuntimeMeasurements.Clock {scaled = 2, unscaled = 2, fixedTime = 2, real = 13, frame = 50});
            mover.transform.position = new Vector3(6, 0, 0);
            phaseSession.BeginPhase(2, "second", new RuntimeMeasurements.Clock {scaled = 2, unscaled = 2, fixedTime = 2, real = 13, frame = 50}, 1f);
            mover.transform.position = new Vector3(6.4f, 0, 0);
            phaseSession.Sample(new RuntimeMeasurements.Clock {scaled = 2.5f, unscaled = 2.5f, fixedTime = 2.5f, real = 13.5f, frame = 55});
            phaseSession.EndPhase(2, new RuntimeMeasurements.Clock {scaled = 3f, unscaled = 3f, fixedTime = 3f, real = 14, frame = 60});
            phaseSession.Finish(new RuntimeMeasurements.Clock {scaled = 3f, unscaled = 3f, fixedTime = 3f, real = 14, frame = 60});
            Assert.AreEqual(1, phaseSession.Results.Length);
            var phaseResult = phaseSession.Results[0];
            Assert.IsTrue(phaseResult.valid, phaseResult.error);
            Assert.AreEqual("second", phaseResult.phase);
            Assert.AreEqual(.4f, phaseResult.maximum, .01f);
            Assert.AreEqual(1f, phaseResult.requestedDuration, .001f);
        }
        finally { UnityEngine.Object.DestroyImmediate(mover); }
    }

    [Test]
    public void MeasurementAssertionsUseOperatorsUnitsAndRejectInvalidResults()
    {
        var context = new RuntimeChecks.Context {
            Measurements = new[] {
                new RuntimeMeasurements.Result {kind = "displacement", target = "Mover", valid = true, unit = "m", maximum = .5f, minimum = .2f, average = .35f, first = .2f, last = .5f},
                new RuntimeMeasurements.Result {kind = "landingTime", target = "Mover", valid = false, error = "Never airborne", detail = "No airborne transition"}
            }
        };
        var pass = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "displacement", metric = "maximum", comparison = "ge", expected = "0.45", tolerance = .02f, label = "moved"}, context);
        Assert.IsTrue(pass.passed, pass.detail);
        Assert.AreEqual("m", pass.unit);
        StringAssert.Contains("0.45", pass.expected);
        Assert.IsFalse(string.IsNullOrEmpty(pass.actual));
        Assert.AreEqual("measured", pass.explanationBasis);
        var between = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "displacement", metric = "last", comparison = "between", expected = "0.6", distance = .4f, tolerance = .02f}, context);
        Assert.IsTrue(between.passed, between.detail);
        var wrong = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "displacement", metric = "maximum", comparison = "lt", expected = "0.2"}, context);
        Assert.IsFalse(wrong.passed);
        Assert.AreEqual("measured", wrong.explanationBasis);
        Assert.IsFalse(string.IsNullOrEmpty(wrong.explanation));
        var invalid = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "landingTime", metric = "maximum", comparison = "ge", expected = "0"}, context);
        Assert.IsFalse(invalid.passed, "An invalid measurement must never pass a numeric assertion silently.");
        StringAssert.Contains("Never airborne", invalid.detail);
        var missing = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "measurement", target = "Missing", measurement = "speed", metric = "maximum", comparison = "ge", expected = "1"}, context);
        Assert.IsFalse(missing.passed);
        Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] {new RuntimeChecks.Step {kind = "measurement", target = "Mover", measurement = "speed", metric = "maximum", comparison = "bogus", expected = "1"}}));
        Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] {new RuntimeChecks.Step {kind = "measurement", target = "Mover", metric = "maximum", comparison = "ge", expected = "1"}}));
    }

    [Test]
    public void BridgeProtocolHashIdempotencyConflictAndDiagnosticsAreDeterministic()
    {
        bool reads = Reads, actions = Actions;
        string root = Root;
        string request = Path.Combine(root, "request.json");
        byte[] backup = File.Exists(request) ? File.ReadAllBytes(request) : null;
        string id = NewId();
        string conflict = Path.Combine(root, id + ".conflict.json");
        string response = Path.Combine(root, id + ".json");
        try
        {
            Directory.CreateDirectory(root);
            DeletePaths(response, conflict, request);
            Reads = true;
            Actions = false;
            var first = Send(new LocalBridge.Request {id = id, action = "status", protocolVersion = "tutor-study-bridge-2"});
            Assert.IsNotNull(first);
            Assert.AreEqual("OK", first.status, first.detail);
            Assert.AreEqual("tutor-study-bridge-2", first.protocolVersion);
            Assert.IsFalse(string.IsNullOrEmpty(first.requestHash));
            Assert.IsTrue(first.diagnostics != null && first.diagnostics.Length > 0);
            Assert.IsTrue(first.diagnostics.Any(line => line.StartsWith("protocol=", StringComparison.Ordinal)));
            Assert.IsFalse(JsonUtility.ToJson(first).Contains("trustKey"));

            // Same ID with a different payload must not overwrite the terminal response.
            string original = File.ReadAllText(response);
            var conflictResponse = Send(new LocalBridge.Request {id = id, action = "catalog", protocolVersion = "tutor-study-bridge-2"});
            Assert.IsNotNull(conflictResponse, "The existing terminal response stays readable.");
            Assert.AreEqual("OK", conflictResponse.status);
            Assert.IsTrue(File.Exists(conflict), "Expected a conflict sidecar response.");
            var parsedConflict = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(conflict));
            Assert.AreEqual("ERROR", parsedConflict.status);
            Assert.AreEqual("ID_CONFLICT", parsedConflict.errorCode);
            Assert.AreEqual(original, File.ReadAllText(response));

            // Idempotent replay with the same payload keeps the existing response.
            var replay = Send(new LocalBridge.Request {id = id, action = "status", protocolVersion = "tutor-study-bridge-2"});
            Assert.IsNotNull(replay);
            Assert.AreEqual("OK", replay.status);
            Assert.AreEqual(original, File.ReadAllText(response));

            string badId = NewId();
            var bad = Send(new LocalBridge.Request {id = badId, action = "status", protocolVersion = "unsupported-protocol"});
            Assert.IsNotNull(bad);
            Assert.AreEqual("ERROR", bad.status);
            Assert.AreEqual("PROTOCOL_INCOMPATIBLE", bad.errorCode);
        }
        finally
        {
            Reads = reads;
            Actions = actions;
            DeletePaths(response, conflict, request, Path.Combine(root, "claim-" + NewId() + ".tmp"));
            if(backup != null) File.WriteAllBytes(request, backup);
        }
    }
}
