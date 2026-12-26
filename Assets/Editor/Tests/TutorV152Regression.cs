using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;

public sealed class TutorV152Regression
{
    private static readonly BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TutorStudy"));
    private static string NewId() => Guid.NewGuid().ToString("N");
    private static string TempTrust() => Path.Combine(Path.GetTempPath(), "tutor152-trust-" + Guid.NewGuid().ToString("N") + ".json");
    private static void SetBridge(bool reads, bool actions)
    {
        if(LocalBridge.ReadsEnabled != reads) LocalBridge.Toggle();
        if(LocalBridge.ActionsEnabled != actions) LocalBridge.ToggleActions();
    }
    private static void RunPoll()
    {
        var field = typeof(LocalBridge).GetField("next", Static);
        Assert.IsNotNull(field, "LocalBridge.next should exist");
        field.SetValue(null, 0d);
        typeof(LocalBridge).GetMethod("Poll", Static).Invoke(null, null);
    }
    private static void AutomationTick()
    {
        var method = typeof(TutorAutomation).GetMethod("Tick", Static);
        Assert.IsNotNull(method, "TutorAutomation.Tick should exist");
        method.Invoke(null, null);
    }
    private static LocalBridge.Response ReadResponse(string id)
    {
        string path = Path.Combine(Root, id + ".json");
        Assert.IsTrue(File.Exists(path), "Expected response " + path);
        return JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(path));
    }
    private static LocalBridge.Response Send(LocalBridge.Request request)
    {
        Directory.CreateDirectory(Root);
        string path = Path.Combine(Root, "request.json");
        string staging = Path.Combine(Root, request.id + ".staging");
        File.WriteAllText(staging, JsonUtility.ToJson(request));
        if(File.Exists(path)) File.Delete(path);
        File.Move(staging, path);
        RunPoll();
        return ReadResponse(request.id);
    }
    private static string BackupRequest()
    {
        string path = Path.Combine(Root, "request.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
    private static void RestoreRequest(string requestPath, string backup)
    {
        if(File.Exists(requestPath)) File.Delete(requestPath);
        if(backup != null) File.WriteAllText(requestPath, backup);
    }

    [Test]
    public void TrustPersistsRevokesAndNeverLeaksKey()
    {
        string oldPath = TutorAutomation.TrustPathOverride;
        string file = TempTrust();
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        try
        {
            TutorAutomation.TrustPathOverride = file;
            TutorAutomation.ClearAllScopes();
            Assert.IsFalse(TutorAutomation.TrustConfigured);
            var config = TutorAutomation.EnableTrust();
            Assert.IsTrue(File.Exists(file));
            Assert.IsTrue(TutorAutomation.TrustConfigured);
            Assert.IsTrue(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = config.clientId, trustKey = config.trustKey}));
            Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = config.clientId, trustKey = "bad"}));
            Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = "unknown", trustKey = config.trustKey}));
            Assert.IsFalse(TutorAutomation.HasScope(config.clientId, "playmode"));
            var scopes = TutorAutomation.AddScopes(config.clientId, new[] {"playmode", "input"}, 60, NewId());
            Assert.AreEqual(2, scopes.Length);
            Assert.IsTrue(TutorAutomation.HasScope(config.clientId, "playmode"));
            Assert.IsTrue(TutorAutomation.HasScope(config.clientId, "input"));
            Assert.Throws<ArgumentException>(() => TutorAutomation.AddScopes(config.clientId, new[] {"admin"}, 60, NewId()));
            Assert.Throws<ArgumentException>(() => TutorAutomation.AddScopes(config.clientId, new[] {"input"}, 9999, NewId()));
            TutorAutomation.PublishDiscovery();
            string manifest = File.ReadAllText(Path.Combine(LocalBridge.ProjectPath, "Library", "TutorStudy", "bridge.json"));
            StringAssert.DoesNotContain(config.trustKey, manifest);
            var parsed = JsonUtility.FromJson<TutorAutomation.BridgeManifest>(manifest);
            Assert.AreEqual(LocalBridge.ProjectPath, parsed.projectPath);
            Assert.AreEqual(LocalBridge.Version, parsed.version);
            Assert.AreEqual("true", parsed.trustConfigured);
            Assert.IsTrue(File.Exists(TutorAutomation.RegistryFile));
            StringAssert.DoesNotContain(config.trustKey, File.ReadAllText(TutorAutomation.RegistryFile));
            TutorAutomation.RevokeTrust();
            Assert.IsFalse(File.Exists(file));
            Assert.IsFalse(TutorAutomation.TrustConfigured);
            Assert.AreEqual(0, TutorAutomation.ScopeViews().Length);
            Assert.IsFalse(TutorAutomation.HasScope(config.clientId, "playmode"));
            Assert.IsTrue(File.Exists(Path.Combine(LocalBridge.ProjectPath, "Library", "TutorStudy", "bridge.json")));
        }
        finally
        {
            SetBridge(reads, actions);
            TutorAutomation.ClearAllScopes();
            TutorAutomation.TrustPathOverride = oldPath;
            if(File.Exists(file)) File.Delete(file);
            TutorAutomation.PublishDiscovery();
        }
    }

    [Test]
    public void DiscoveryAndDiagnosticsExposeRequiredFieldsWithoutSecret()
    {
        string oldPath = TutorAutomation.TrustPathOverride;
        string file = TempTrust();
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        try
        {
            TutorAutomation.TrustPathOverride = file;
            var config = TutorAutomation.EnableTrust();
            TutorAutomation.PublishDiscovery();
            string manifestPath = Path.Combine(LocalBridge.ProjectPath, "Library", "TutorStudy", "bridge.json");
            var manifest = JsonUtility.FromJson<TutorAutomation.BridgeManifest>(File.ReadAllText(manifestPath));
            Assert.AreEqual("tutor-study-bridge-1", manifest.schema);
            Assert.AreEqual(LocalBridge.Root, manifest.requestDirectory);
            Assert.AreEqual("request.json", manifest.requestFile);
            CollectionAssert.Contains(manifest.capabilities, "play.enter");
            CollectionAssert.Contains(manifest.capabilities, "verify.run");
            CollectionAssert.Contains(manifest.capabilities, "bridge.diagnostics");
            Assert.IsFalse(manifest.editorPid == "0");
            Assert.Greater(manifest.heartbeatUnix, 0);
            var status = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "status", clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("OK", status.status);
            Assert.IsTrue(status.trusted);
            Assert.IsNotNull(status.diagnostics);
            Assert.IsTrue(status.diagnostics.Any(x => x.StartsWith("trustConfigured=true")));
            Assert.IsTrue(status.diagnostics.Any(x => x.StartsWith("sceneFusion=")));
            Assert.IsTrue(status.diagnostics.Any(x => x.StartsWith("heartbeatUnix=")));
            Assert.IsNotNull(status.pendingRequests);
            Assert.IsNotNull(status.taskScopes);
            StringAssert.DoesNotContain(config.trustKey, JsonUtility.ToJson(status));
            var diag = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "bridge.diagnostics", clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("OK", diag.status);
            Assert.IsTrue(LocalBridge.IsReadOnly("bridge.diagnostics"));
            Assert.IsNotNull(diag.items);
            Assert.IsTrue(diag.items.Any(x => x.Contains("state=")));
            Assert.IsTrue(diag.items.Any(x => x.Contains("recovery=")));
        }
        finally
        {
            SetBridge(reads, actions);
            TutorAutomation.ClearAllScopes();
            TutorAutomation.TrustPathOverride = oldPath;
            if(File.Exists(file)) File.Delete(file);
            TutorAutomation.PublishDiscovery();
        }
    }

    [Test]
    public void TrustedRoutineAndGatedAuthorizationRespectsTaskScopesAndLegacyFallback()
    {
        string oldPath = TutorAutomation.TrustPathOverride;
        string file = TempTrust();
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        Directory.CreateDirectory(Root);
        string backup = BackupRequest();
        var ids = new List<string>();
        try
        {
            SetBridge(false, false);
            TutorAutomation.TrustPathOverride = file;
            var config = TutorAutomation.EnableTrust();
            string deniedId = NewId(); ids.Add(deniedId);
            var denied = Send(new LocalBridge.Request {id = deniedId, action = "lesson.reload", clientId = "unknown", trustKey = "wrong"});
            Assert.AreEqual("ERROR", denied.status);
            Assert.AreEqual("AUTH_FAILED", denied.errorCode);
            StringAssert.Contains("invalid or not authorized", denied.detail);

            string reloadId = NewId(); ids.Add(reloadId);
            var reloaded = Send(new LocalBridge.Request {id = reloadId, action = "lesson.reload", approved = true, clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("OK", reloaded.status, reloaded.detail);
            Assert.IsTrue(reloaded.trusted);
            Assert.IsNotNull(reloaded.items);

            string gatedId = NewId(); ids.Add(gatedId);
            var gated = Send(new LocalBridge.Request {id = gatedId, action = "play.exit", clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("ERROR", gated.status);
            StringAssert.Contains("Task scope playmode", gated.detail);

            string beginId = NewId(); ids.Add(beginId);
            var begin = Send(new LocalBridge.Request {id = beginId, action = "task.begin", approved = true, clientId = config.clientId,
                trustKey = config.trustKey, capabilities = new[] {"playmode"}, ttlSeconds = 30});
            Assert.AreEqual("OK", begin.status, begin.detail);
            Assert.AreEqual(1, begin.taskScopes.Length);
            Assert.AreEqual("playmode", begin.taskScopes[0].capability);

            string exitId = NewId(); ids.Add(exitId);
            var running = Send(new LocalBridge.Request {id = exitId, action = "play.exit", clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("RUNNING", running.status, running.detail);
            AutomationTick();
            var finished = ReadResponse(exitId);
            Assert.AreEqual("OK", finished.status, finished.detail);
            StringAssert.Contains("Edit mode", finished.detail);

            string endId = NewId(); ids.Add(endId);
            var ended = Send(new LocalBridge.Request {id = endId, action = "task.end", approved = true, clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("OK", ended.status, ended.detail);
            Assert.AreEqual(0, TutorAutomation.ScopeViews().Length);

            SetBridge(false, true);
            string legacyId = NewId(); ids.Add(legacyId);
            var legacy = Send(new LocalBridge.Request {id = legacyId, action = "input.cancel", approved = false});
            Assert.AreEqual("OK", legacy.status, legacy.detail);
            Assert.AreEqual("Idle", legacy.detail);
        }
        finally
        {
            SetBridge(reads, actions);
            TutorAutomation.ClearAllScopes();
            TutorAutomation.TrustPathOverride = oldPath;
            if(File.Exists(file)) File.Delete(file);
            foreach(var id in ids)
            {
                string response = Path.Combine(Root, id + ".json");
                if(File.Exists(response)) File.Delete(response);
            }
            RestoreRequest(Path.Combine(Root, "request.json"), backup);
            TutorAutomation.PublishDiscovery();
        }
    }

    [Test]
    public void TemporaryLessonsValidateIsolateAndDoNotTouchProgress()
    {
        string progress = Path.Combine(LocalBridge.ProjectPath, "UserSettings", "TutorLessons-v1.json");
        byte[] before = File.Exists(progress) ? File.ReadAllBytes(progress) : null;
        try
        {
            Lessons.Reload();
            Lessons.ClearTemporary();
            var catalogBefore = Lessons.Catalog();
            var pack = new Lessons.Pack {id = "temp-v152", title = "Temporary", steps = new[] {
                new Lessons.Step {text = "Create TempTarget", kind = "exists", target = "TempTarget"}}};
            Assert.AreEqual("temp-v152", Lessons.SetTemporary(pack));
            Assert.IsTrue(Lessons.TemporaryActive);
            CollectionAssert.DoesNotContain(Lessons.Catalog(), "temp-v152 0/1");
            Assert.IsTrue(Lessons.Inspect("temp-v152", 0).detail.Length > 0);
            byte[] afterSet = File.Exists(progress) ? File.ReadAllBytes(progress) : null;
            Assert.IsTrue(before == null ? afterSet == null : before.SequenceEqual(afterSet), "Temporary lesson must not write progress.");
            Assert.Throws<InvalidDataException>(() => Lessons.SetTemporary(new Lessons.Pack {id = "first-object", title = "Duplicate",
                steps = new[] {new Lessons.Step {text = "x", kind = "exists", target = "X"}}}));
            Assert.Throws<InvalidDataException>(() => Lessons.SetTemporary(new Lessons.Pack {id = "bad-v152", title = "Bad",
                steps = new[] {new Lessons.Step {text = "x", kind = "notARealKind", target = "X"}}}));
            Lessons.ClearTemporary();
            Assert.IsFalse(Lessons.TemporaryActive);
            Assert.Throws<ArgumentException>(() => Lessons.Inspect("temp-v152", 0));
            CollectionAssert.AreEqual(catalogBefore, Lessons.Catalog());
            byte[] afterClear = File.Exists(progress) ? File.ReadAllBytes(progress) : null;
            Assert.IsTrue(before == null ? afterClear == null : before.SequenceEqual(afterClear));
        }
        finally
        {
            Lessons.ClearTemporary();
            Lessons.Reload();
        }
    }

    [Test]
    public void VirtualInputValidatesMouseButtonsScrollAndCleanupSchema()
    {
        VirtualInput.Validate(new[] {new InputPhase {keys = new[] {"W"}, duration = .2f, dx = 2, dy = -1,
            scroll = 1.5f, buttons = new[] {"left", "right", "middle"}}});
        VirtualInput.Validate(new[] {new InputPhase {duration = .1f, buttons = Array.Empty<string>(), scroll = 0}});
        Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {new InputPhase {duration = .1f, buttons = new[] {"back"}}}));
        Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {new InputPhase {duration = .1f, buttons = new[] {"left", "LEFT"}}}));
        Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {new InputPhase {duration = .1f, buttons = new[] {"left", "right", "middle", "left"}}}));
        Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {new InputPhase {duration = .1f, scroll = 10001f}}));
        Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {new InputPhase {duration = .1f, scroll = float.NaN}}));
        var report = new CleanupReport();
        Assert.AreEqual("unknown", report.overall);
        Assert.AreEqual(0, report.items.Length);
        var item = new CleanupItem {name = "devices", restored = true, status = "restored", detail = "ok"};
        Assert.AreEqual("devices", item.name);
    }

    [Test]
    public void RotationDirectionAndStructuredExplanationsWork()
    {
        var go = new GameObject("TutorRotationV152");
        var target = new GameObject("TutorFacingTargetV152");
        var parent = new GameObject("TutorRotationParentV152");
        var child = new GameObject("TutorRotationChildV152");
        try
        {
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0, 90, 0);
            target.transform.position = Vector3.right * 3f;
            parent.transform.rotation = Quaternion.Euler(0, 90, 0);
            child.transform.SetParent(parent.transform, false);
            child.transform.localRotation = Quaternion.identity;

            var local = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = go.name,
                mode = "local", vector = new Vector3(0, 90, 0), tolerance = 1f});
            Assert.IsTrue(local.passed, local.detail);
            Assert.AreEqual("degrees", local.unit);
            var world = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = child.name,
                mode = "world", vector = new Vector3(0, 90, 0), tolerance = 1f});
            Assert.IsTrue(world.passed, world.detail);
            var facing = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = go.name,
                mode = "facing", relativeTo = target.name, tolerance = 2f});
            Assert.IsTrue(facing.passed, facing.detail);
            var context = new RuntimeChecks.Context {Rotation = _ => Quaternion.identity, SequenceRotation = _ => Quaternion.identity,
                Position = _ => Vector3.zero, SequencePosition = _ => Vector3.zero};
            var delta = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = go.name,
                mode = "delta", expected = "changed", tolerance = 1f}, context);
            Assert.IsTrue(delta.passed, delta.detail);
            var relative = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = go.name,
                mode = "relative", relativeTo = child.name, vector = new Vector3(0, 45, 0), tolerance = 1f}, context);
            Assert.IsFalse(relative.passed);
            var fail = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "rotation", target = go.name,
                mode = "local", vector = Vector3.zero, tolerance = 1f});
            Assert.IsFalse(fail.passed);
            Assert.IsFalse(string.IsNullOrEmpty(fail.explanation));
            Assert.IsTrue(fail.explanationBasis == "measured" || fail.explanationBasis == "inferred");
            Assert.IsFalse(string.IsNullOrEmpty(fail.expected));
            Assert.IsFalse(string.IsNullOrEmpty(fail.actual));
            Assert.AreEqual("degrees", fail.unit);
            Assert.AreEqual(go.name, fail.target);

            var start = new Vector3(10,0,0);
            go.transform.position = start + Vector3.right * .3f;
            var directed = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "movement", target = go.name,
                vector = start, distance = .2f, tolerance = .02f, direction = Vector3.right, directionTolerance = 5f});
            Assert.IsTrue(directed.passed, directed.detail);
            var wrongDirection = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "movement", target = go.name,
                vector = start, distance = .2f, tolerance = .02f, direction = Vector3.forward, directionTolerance = 5f});
            Assert.IsFalse(wrongDirection.passed);
            Assert.AreEqual("m", wrongDirection.unit);
            var inferred = RuntimeChecks.Evaluate(new RuntimeChecks.Step {kind = "movement", target = go.name,
                vector = start, distance = .9f, tolerance = .02f});
            Assert.IsFalse(inferred.passed);
            Assert.AreEqual("inferred", inferred.explanationBasis);
            Assert.IsFalse(string.IsNullOrEmpty(inferred.likelyCause));
            Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] {
                new RuntimeChecks.Step {kind = "rotation", target = go.name, mode = "bad"}}));
            Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[] {
                new RuntimeChecks.Step {kind = "rotation", target = go.name, directionTolerance = 181f}}));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(parent);
            UnityEngine.Object.DestroyImmediate(child);
        }
    }

    private sealed class CounterAdapter : RuntimeMeasurements.IAdapter
    {
        public int Samples;
        public RuntimeMeasurements.Result Result {get; private set;}
        public void Start(GameObject target, RuntimeMeasurements.Config config) =>
            Result = new RuntimeMeasurements.Result {kind = config.kind, target = target != null ? target.name : "", unit = "count", valid = true};
        public void Sample(float time, float deltaTime) => Samples++;
        public void Finish() {if(Result != null) Result.detail = "samples=" + Samples;}
    }

    [Test]
    public void RuntimeMeasurementsValidateBoundsAndAdapters()
    {
        var go = new GameObject("TutorMeasureV152");
        try
        {
            RuntimeMeasurements.Validate(new[] {
                new RuntimeMeasurements.Config {kind = "displacement", target = go.name},
                new RuntimeMeasurements.Config {kind = "jumpHeight", target = go.name},
                new RuntimeMeasurements.Config {kind = "grounding"},
                new RuntimeMeasurements.Config {kind = "rotation"}
            });
            Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new RuntimeMeasurements.Config[0]));
            Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(Enumerable.Range(0, 17)
                .Select(_ => new RuntimeMeasurements.Config {kind = "speed", target = go.name}).ToArray()));
            Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new[] {
                new RuntimeMeasurements.Config {kind = "not-built-in", target = go.name}}));
            RuntimeMeasurements.RegisterAdapter("counter-v152", (target, config) => new CounterAdapter());
            try
            {
                RuntimeMeasurements.Validate(new[] {new RuntimeMeasurements.Config {kind = "counter", target = go.name, adapter = "counter-v152"}});
                var session = new RuntimeMeasurements.Session();
                session.Start(new[] {
                    new RuntimeMeasurements.Config {kind = "displacement", target = go.name},
                    new RuntimeMeasurements.Config {kind = "counter", target = go.name, adapter = "counter-v152"}
                }, go, 1f);
                Assert.IsTrue(session.Active);
                go.transform.position = new Vector3(0, 0, .5f);
                session.Sample(1.5f);
                session.Sample(2f);
                session.Finish();
                Assert.AreEqual(2, session.Results.Length);
                Assert.IsTrue(session.Results.All(x => x.valid && string.IsNullOrEmpty(x.error)));
                Assert.IsTrue(session.Results.Any(x => x.kind == "displacement" && Mathf.Abs(x.maximum - .5f) < .02f));
                Assert.IsTrue(session.Results.Any(x => x.kind == "counter" && x.detail.Contains("samples=")));
            }
            finally {RuntimeMeasurements.UnregisterAdapter("counter-v152");}
            Assert.Throws<ArgumentException>(() => RuntimeMeasurements.Validate(new[] {
                new RuntimeMeasurements.Config {kind = "counter", target = go.name, adapter = "counter-v152"}}));
        }
        finally {UnityEngine.Object.DestroyImmediate(go);}
    }

    [Test]
    public void AutonomousPlayEntryHonorsSceneFusionBlockAndCompletesError()
    {
        string oldPath = TutorAutomation.TrustPathOverride;
        string file = TempTrust();
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        Directory.CreateDirectory(Root);
        string backup = BackupRequest();
        string id = NewId();
        try
        {
            SetBridge(false, false);
            TutorAutomation.RegisterSceneFusionProbe(() => "connected");
            TutorAutomation.TrustPathOverride = file;
            var config = TutorAutomation.EnableTrust();
            TutorAutomation.AddScopes(config.clientId, new[] {"playmode"}, 60, NewId());
            Assert.IsTrue(LocalBridge.IsGated("play.enter"));
            Assert.IsTrue(LocalBridge.IsMutating("play.enter"));
            var final = Send(new LocalBridge.Request {id = id, action = "play.enter", clientId = config.clientId, trustKey = config.trustKey});
            Assert.AreEqual("ERROR", final.status, final.detail);
            Assert.AreEqual(TutorCollaboration.BlockedCode, final.errorCode);
            StringAssert.Contains("Scene Fusion collaboration is connected", final.detail);
            StringAssert.Contains("blocked", final.detail);
            Assert.IsFalse(TutorAutomation.AutomationActive);
            Assert.IsFalse(TutorAutomation.OwnedPlay);
        }
        finally
        {
            TutorAutomation.RegisterSceneFusionProbe(null);
            SetBridge(reads, actions);
            TutorAutomation.ClearAllScopes();
            TutorAutomation.TrustPathOverride = oldPath;
            if(File.Exists(file)) File.Delete(file);
            string response = Path.Combine(Root, id + ".json");
            if(File.Exists(response)) File.Delete(response);
            RestoreRequest(Path.Combine(Root, "request.json"), backup);
            TutorAutomation.PublishDiscovery();
        }
    }
    [Test]
    public void CollaborationPolicyBlocksOnlyUnsafeActionsAndReportsCapabilities()
    {
        try
        {
            TutorAutomation.RegisterSceneFusionProbe(() => "not-installed");
            Assert.IsFalse(TutorCollaboration.Connected);
            Assert.IsNull(TutorCollaboration.Rejection("play.enter"));
            TutorAutomation.RegisterSceneFusionProbe(() => "connected");
            Assert.IsTrue(TutorCollaboration.Connected);
            Assert.AreEqual("collaboration-safety", TutorCollaboration.Mode);
            foreach(string action in TutorCollaboration.BlockedActions)
            {
                Assert.IsTrue(TutorCollaboration.IsUnsafeAction(action), action);
                StringAssert.Contains("COLLABORATION_BLOCKED", TutorCollaboration.BlockedCode);
                StringAssert.Contains("Scene Fusion collaboration is connected", TutorCollaboration.Rejection(action));
            }
            foreach(string action in new[] {"inspect.input", "inspect.camera", "inspect.collaboration", "input.status", "runtime.assert", "input.cancel", "task.begin", "lesson.select"})
            {
                Assert.IsFalse(TutorCollaboration.IsUnsafeAction(action), action);
                Assert.IsNull(TutorCollaboration.Rejection(action), action);
            }
            CollectionAssert.Contains(TutorCollaboration.SafeOperations, "runtime.assert");
            CollectionAssert.Contains(TutorCollaboration.SafeOperations, "input.status");
            CollectionAssert.Contains(TutorCollaboration.CapabilityNames, "collaboration-safe-operations");
            CollectionAssert.Contains(TutorCollaboration.CapabilityNames, "input-restoration-independent");
            Assert.Throws<TutorCollaboration.BlockedException>(() => TutorCollaboration.Guard("verify.run"));
            var inspect = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.collaboration"});
            Assert.AreEqual("OK", inspect.status, inspect.detail);
            string text = string.Join("\n", inspect.items);
            StringAssert.Contains("collaboration.sceneFusion=connected", text);
            StringAssert.Contains("collaboration.mode=collaboration-safety", text);
            StringAssert.Contains("collaboration.blockedActions=play.enter,play.exit,verify.run,input.sequence,input.start", text);
            StringAssert.Contains("collaboration.safeOperations=status,", text);
            Assert.IsNotNull(inspect.evidence);
            Assert.IsTrue(inspect.evidence.values.Any(v => v.target == "SafeOperationPolicy"));
        }
        finally { TutorAutomation.RegisterSceneFusionProbe(null); }
    }

    [Test]
    public void IndependentSecondDeveloperCredentialsAndScopesAreIsolated()
    {
        string oldPath = TutorAutomation.TrustPathOverride;
        string fileA = TempTrust(), fileB = TempTrust();
        try
        {
            TutorAutomation.ClearAllScopes();
            TutorAutomation.TrustPathOverride = fileA;
            var envA = TutorAutomation.EnableTrust();
            TutorAutomation.AddScopes(envA.clientId, new[] {"playmode"}, 60, NewId());
            Assert.IsTrue(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = envA.clientId, trustKey = envA.trustKey}));
            Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = "second-assistant", trustKey = envA.trustKey}));
            Assert.IsFalse(TutorAutomation.HasScope("second-assistant", "playmode"));
            Assert.IsTrue(TutorAutomation.HasScope(envA.clientId, "playmode"));
            TutorAutomation.TrustPathOverride = fileB;
            TutorAutomation.ClearAllScopes();
            var envB = TutorAutomation.EnableTrust();
            Assert.AreNotEqual(envA.trustKey, envB.trustKey);
            Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = envB.clientId, trustKey = envA.trustKey}));
            Assert.IsTrue(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = envB.clientId, trustKey = envB.trustKey}));
            Assert.IsFalse(TutorAutomation.HasScope(envB.clientId, "playmode"), "Scopes from environment A must not authorize environment B.");
        }
        finally
        {
            TutorAutomation.ClearAllScopes();
            TutorAutomation.TrustPathOverride = oldPath;
            if(File.Exists(fileA)) File.Delete(fileA);
            if(File.Exists(fileB)) File.Delete(fileB);
            TutorAutomation.PublishDiscovery();
        }
    }

}
