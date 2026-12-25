using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public class TutorNoInputPlayTests
{
    private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TutorStudy"));
    private static void SetBridge(bool reads, bool actions)
    {
        if(LocalBridge.ReadsEnabled != reads) LocalBridge.Toggle();
        if(LocalBridge.ActionsEnabled != actions) LocalBridge.ToggleActions();
    }
    private static string NewId() => Guid.NewGuid().ToString("N");

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        if(VirtualInput.Busy) VirtualInput.Cancel();
        SetBridge(false, false);
        yield return null;
        if(Directory.Exists(Root)) Directory.Delete(Root, true);
        Directory.CreateDirectory(Root);
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if(VirtualInput.Busy) VirtualInput.Cancel();
        SetBridge(false, false);
        yield return null;
    }

    private static IEnumerator Send(LocalBridge.Request request,
        Func<LocalBridge.Response, bool> accept, Action<LocalBridge.Response> found, float timeout = 20)
    {
        Directory.CreateDirectory(Root);
        string input = Path.Combine(Root, "request.json");
        string staging = Path.Combine(Root, request.id + ".staging");
        File.WriteAllText(staging, JsonUtility.ToJson(request));
        if(File.Exists(input)) File.Delete(input);
        File.Move(staging, input);
        float end = Time.realtimeSinceStartup + timeout;
        string output = Path.Combine(Root, request.id + ".json");
        while(Time.realtimeSinceStartup < end)
        {
            if(File.Exists(output))
            {
                LocalBridge.Response response = null;
                try { response = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output)); }
                catch(IOException) { }
                if(response != null && response.id == request.id && accept(response))
                {
                    found(response);
                    yield break;
                }
            }
            yield return null;
        }
        Assert.Fail("Timed out waiting for response " + request.id + " action " + request.action);
    }

    private static readonly RuntimeChecks.Step[] PositiveSteps = Array.Empty<RuntimeChecks.Step>();

    [UnityTest]
    public IEnumerator PortableAssertionsAndBridgeAuthorizationWorkWithoutInputSystem()
    {
        Assert.IsFalse(VirtualInput.Available, "The no-Input-System project must not load optional support.");
        Assert.IsFalse(InputSequence.Supported);
        Assert.IsFalse(LocalBridge.ReadsEnabled);
        Assert.IsFalse(LocalBridge.ActionsEnabled);

        var player = new GameObject("TutorPlayer");
        var collider = player.AddComponent<BoxCollider>();
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "TutorFloor";
        floor.transform.position = new Vector3(0, -.5f, 0);
        floor.transform.localScale = new Vector3(20, 1, 20);
        var grounded = new GameObject("TutorGrounded");
        grounded.transform.position = new Vector3(0, 1.1f, 0);
        var cc = grounded.AddComponent<CharacterController>();
        cc.height = 2;
        cc.radius = .5f;
        for(int i = 0; i < 30; i++)
        {
            cc.Move(Vector3.down * .05f);
            yield return null;
        }
        Assert.IsTrue(cc.isGrounded, "CharacterController fixture must settle on the floor.");

        var moved = new GameObject("TutorMoved");
        Vector3 start = new Vector3(1, 0, 1);
        moved.transform.position = start + new Vector3(.3f, 0, 0);

        SetBridge(true, false);
        Assert.IsTrue(LocalBridge.ReadsEnabled);
        Assert.IsFalse(LocalBridge.ActionsEnabled);

        LocalBridge.Response response = null;
        yield return Send(new LocalBridge.Request {id = NewId(), action = "status"},
            r => true, r => response = r);
        Assert.AreEqual("OK", response.status, response.detail);
        Assert.AreEqual("1.5.1", response.tutorVersion, "Installed package must report its version.");
        Assert.AreEqual(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), response.projectPath);
        StringAssert.Contains("Tutor Study 1.5.1", response.detail);
        Assert.IsNotNull(response.capabilities);
        CollectionAssert.Contains(response.capabilities, "runtime.assert");
        CollectionAssert.Contains(response.capabilities, "lesson.current");
        CollectionAssert.Contains(response.capabilities, "input.unsupported");
        CollectionAssert.DoesNotContain(response.capabilities, "input.sequence");

        response = null;
        yield return Send(new LocalBridge.Request {id = NewId(), action = "lesson.current"},
            r => true, r => response = r);
        Assert.AreEqual("OK", response.status, response.detail);
        Assert.IsNotNull(response.items);
        Assert.IsNotEmpty(response.items);
        Assert.IsTrue(response.items.Any(x => x.StartsWith("id=")));
        StringAssert.StartsWith("Lesson ", response.detail);

        var positive = new LocalBridge.Request
        {
            id = NewId(), action = "runtime.assert",
            steps = new[]
            {
                new RuntimeChecks.Step {label = "object exists", kind = "exists", target = "TutorPlayer"},
                new RuntimeChecks.Step {label = "selected kind mapping", kind = "object", target = "TutorGrounded"},
                new RuntimeChecks.Step {label = "active", kind = "active", target = "TutorPlayer", expected = "true"},
                new RuntimeChecks.Step {label = "component", kind = "component", target = "TutorPlayer", component = "BoxCollider"},
                new RuntimeChecks.Step {label = "absent", kind = "componentAbsent", target = "TutorPlayer", component = "SphereCollider"},
                new RuntimeChecks.Step {label = "enabled", kind = "componentEnabled", target = "TutorPlayer", expected = "true", component = "BoxCollider"},
                new RuntimeChecks.Step {label = "trigger", kind = "trigger", target = "TutorPlayer", expected = "false", component = "BoxCollider"},
                new RuntimeChecks.Step {label = "property", kind = "property", target = "TutorPlayer", component = "BoxCollider", property = "m_IsTrigger", expected = "false"},
                new RuntimeChecks.Step {label = "position", kind = "position", target = "TutorMoved", vector = start + new Vector3(.3f, 0, 0), tolerance = .001f},
                new RuntimeChecks.Step {label = "grounded true", kind = "grounded", target = "TutorGrounded", expected = "true"},
                new RuntimeChecks.Step {label = "moved", kind = "movement", target = "TutorMoved", vector = start, distance = .2f, maxDistance = .4f, tolerance = .02f},
                new RuntimeChecks.Step {label = "MOVEMENT case", kind = "MOVEMENT", target = "TutorMoved", vector = start, distance = .2f, maxDistance = .4f}
            }
        };
        yield return Send(positive, r => true, r => response = r);
        Assert.AreEqual("OK", response.status, response.detail + " :: " +
            string.Join(" | ", (response.checks ?? Array.Empty<RuntimeChecks.Check>()).Where(c => !c.passed).Select(c => c.label + "=" + c.detail)));
        Assert.AreEqual(12, response.checks.Length);
        Assert.IsTrue(response.checks.All(c => c.passed));
        Assert.IsTrue(response.checks.All(c => c.detail.StartsWith("Verified - ", StringComparison.Ordinal)));
        Assert.IsTrue(response.checks.First(c => c.label == "moved").detail.Contains("at most"));

        var negative = new LocalBridge.Request
        {
            id = NewId(), action = "runtime.assert",
            steps = new[]
            {
                new RuntimeChecks.Step {label = "active fail", kind = "active", target = "TutorPlayer", expected = "false"},
                new RuntimeChecks.Step {label = "above max", kind = "movement", target = "TutorMoved", vector = start, distance = .2f, maxDistance = .25f},
                new RuntimeChecks.Step {label = "not stayed", kind = "movement", target = "TutorMoved", vector = start, expected = "still", tolerance = .1f},
                new RuntimeChecks.Step {label = "unknown", kind = "nonsense", target = "TutorPlayer"},
                new RuntimeChecks.Step {label = "missing component", kind = "component", target = "TutorPlayer"}
            }
        };
        response = null;
        yield return Send(negative, r => true, r => response = r);
        Assert.AreEqual("FAIL", response.status, response.detail);
        Assert.AreEqual(5, response.checks.Length);
        Assert.IsTrue(response.checks.All(c => !c.passed));
        StringAssert.Contains("Unsupported runtime assertion kind", response.checks[3].detail);
        Assert.IsTrue(response.checks[4].detail.Contains("Component is required"));

        var invalid = new LocalBridge.Request
        {
            id = NewId(), action = "runtime.assert",
            steps = new[] {new RuntimeChecks.Step {kind = "movement", target = "TutorMoved", maxDistance = 10001}}
        };
        response = null;
        yield return Send(invalid, r => true, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("maximum distance", response.detail);

        var inputStatus = new LocalBridge.Request {id = NewId(), action = "input.status"};
        response = null;
        yield return Send(inputStatus, r => true, r => response = r);
        Assert.AreEqual("UNSUPPORTED", response.status);
        Assert.IsFalse(response.supported);
        Assert.IsFalse(response.busy);
        Assert.IsFalse(response.actionsEnabled);
        Assert.IsTrue(response.readsEnabled);

        SetBridge(true, false);
        var unauthorized = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[] {new InputPhase {keys = new[] {"W"}, duration = .1f}}
        };
        response = null;
        yield return Send(unauthorized, r => true, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Local actions this session is disabled", response.detail);

        SetBridge(false, true);
        var statusViaActions = new LocalBridge.Request {id = NewId(), action = "input.status"};
        response = null;
        yield return Send(statusViaActions, r => true, r => response = r);
        Assert.AreEqual("UNSUPPORTED", response.status);
        Assert.IsFalse(response.supported);

        var unsupported = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[] {new InputPhase {keys = new[] {"W"}, duration = .1f}}
        };
        response = null;
        yield return Send(unsupported, r => true, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("optional Input System support is unavailable", response.detail);
        Assert.IsFalse(VirtualInput.Busy);

        var cancel = new LocalBridge.Request {id = NewId(), action = "input.cancel"};
        response = null;
        yield return Send(cancel, r => true, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("optional Input System support is unavailable", response.detail);
        Assert.IsFalse(VirtualInput.Busy);

        UnityEngine.Object.Destroy(player);
        UnityEngine.Object.Destroy(floor);
        UnityEngine.Object.Destroy(grounded);
        UnityEngine.Object.Destroy(moved);
        yield return null;
    }
}
