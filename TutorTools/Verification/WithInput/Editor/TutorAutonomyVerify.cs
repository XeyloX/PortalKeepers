using System;
using System.IO;
using System.Linq;
using TutorStudy;
using UnityEditor;
using UnityEngine;

public static class TutorAutonomyVerify
{
    private const string Key = "TutorAutonomyVerify.State";
    private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../Library"));
    private static string BridgeRoot => Path.Combine(Root, "TutorStudy");
    private static string ResultPath => Path.Combine(Root, "TutorAutonomy.txt");
    private static double deadline;
    private static string verifyId;

    [Serializable] private class State
    {
        public string phase, verifyId;
        public double deadline;
    }

    [InitializeOnLoadMethod]
    private static void Boot()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    public static void Begin()
    {
        if(EditorApplication.isPlaying)
        {
            WriteResult("FAIL editor was already playing");
            EditorApplication.Exit(1);
            return;
        }
        try
        {
            Directory.CreateDirectory(BridgeRoot);
            var trust = TutorAutomation.LoadTrust() ?? TutorAutomation.EnableTrust();
            if(GameObject.Find("TutorAutoMarker") == null) new GameObject("TutorAutoMarker");
            string id = Guid.NewGuid().ToString("N");
            Send("task.begin", id, trust.clientId, trust.trustKey,
                ",\"approved\":true,\"capabilities\":[\"playmode\"],\"ttlSeconds\":120");
            Save(new State {phase = "waitTask", verifyId = id, deadline = Now() + 45d});
        }
        catch(Exception e) { Fail("Begin failed: " + e); }
    }

    private static double Now() => EditorApplication.timeSinceStartup;

    private static void Save(State state) => SessionState.SetString(Key, JsonUtility.ToJson(state));
    private static State Load()
    {
        string json = SessionState.GetString(Key, "");
        if(string.IsNullOrEmpty(json)) return null;
        try { return JsonUtility.FromJson<State>(json); } catch { return null; }
    }
    private static void Clear() => SessionState.SetString(Key, "");

    private static void Send(string action, string id, string clientId, string key, string extra = "")
    {
        string json = "{\"id\":\"" + id + "\",\"action\":\"" + action + "\",\"clientId\":\"" + clientId +
            "\",\"trustKey\":\"" + key + "\"" + extra + "}";
        string temp = Path.Combine(BridgeRoot, id + ".sending");
        File.WriteAllText(temp, json);
        string target = Path.Combine(BridgeRoot, "request.json");
        if(File.Exists(target)) File.Delete(target);
        File.Move(temp, target);
    }

    private static LocalBridge.Response Read(string id)
    {
        string path = Path.Combine(BridgeRoot, id + ".json");
        if(!File.Exists(path)) return null;
        try { return JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(path)); }
        catch(IOException) { return null; }
        catch(Exception) { return null; }
    }

    private static void Tick()
    {
        var state = Load();
        if(state == null) return;
        try
        {
            if(Now() > state.deadline) { Fail("Timed out in phase " + state.phase); return; }
            if(state.phase == "waitTask")
            {
                var r = Read(state.verifyId);
                if(r == null) return;
                if(r.status != "OK") { Fail("task.begin failed: " + r.status + " " + r.detail); return; }
                if(r.taskScopes == null || !r.taskScopes.Any(s => s.capability == "playmode"))
                { Fail("task.begin response missing playmode scope"); return; }
                var trust = TutorAutomation.LoadTrust();
                if(trust == null) { Fail("trust config missing"); return; }
                string id = Guid.NewGuid().ToString("N");
                verifyId = id;
                Send("verify.run", id, trust.clientId, trust.trustKey,
                    ",\"steps\":[{\"label\":\"Marker exists\",\"kind\":\"exists\",\"target\":\"TutorAutoMarker\"}]");
                state.phase = "waitVerify";
                state.verifyId = id;
                state.deadline = Now() + 45d;
                Save(state);
                return;
            }
            if(state.phase == "waitVerify")
            {
                var r = Read(state.verifyId);
                if(r == null || r.status == "RUNNING") return;
                if(r.status != "OK" || r.checks == null || r.checks.Length != 1 || !r.checks[0].passed)
                { Fail("verify.run result unexpected: " + (r == null ? "null" : r.status + " " + r.detail)); return; }
                if(EditorApplication.isPlaying || TutorAutomation.OwnedPlay || TutorAutomation.AutomationActive)
                { Fail("verify.run left Play mode or automation active: playing=" + EditorApplication.isPlaying +
                    " owned=" + TutorAutomation.OwnedPlay + " active=" + TutorAutomation.AutomationActive); return; }
                var trust = TutorAutomation.LoadTrust();
                if(trust != null) TutorAutomation.ClearClientScopes(trust.clientId);
                var marker = GameObject.Find("TutorAutoMarker");
                if(marker != null) UnityEngine.Object.DestroyImmediate(marker);
                TutorAutomation.RevokeTrust();
                string manifest = Path.Combine(BridgeRoot, "bridge.json");
                if(!File.Exists(manifest) || File.ReadAllText(manifest).Contains(trust?.trustKey ?? "!missing!"))
                { Fail("discovery manifest missing or leaked trust key"); return; }
                Clear();
                WriteResult("OK verify.run entered Play mode, passed 1/1 checks, exited owned Play mode, left no active automation, and discovery manifest contains no trust key");
                EditorApplication.Exit(0);
            }
        }
        catch(Exception e) { Fail("Exception in " + state.phase + ": " + e); }
    }

    private static void Fail(string message)
    {
        Clear();
        WriteResult("FAIL " + message);
        EditorApplication.Exit(1);
    }

    private static void WriteResult(string text)
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(ResultPath, text);
        }
        catch { }
    }
}
