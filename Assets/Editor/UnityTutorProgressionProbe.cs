using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

internal static class UnityTutorProgressionProbe
{
    private static UnityTutorTools.Command command;
    private static IEnumerator<int> run;
    private static List<UnityTutorTools.Check> checks;
    private static CharacterController controller;
    private static PlayerMovement movement;
    private static bool oldMovement, oldBackground;
    private static Vector3 originalPosition;
    private static double deadline;
    private static int errors, inactiveWarnings;
    private static string errorDetail;
    internal static void Start(UnityTutorTools.Command c)
    {
        if (!c.approved || !EditorApplication.isPlaying || EditorApplication.isPaused || run != null)
            throw new InvalidOperationException("Approved disposable unpaused Play session required.");
        var player = GameObject.Find("Player");
        if (!player || !(controller = player.GetComponent<CharacterController>()) ||
            !(movement = player.GetComponent<PlayerMovement>()))
            throw new InvalidOperationException("Player fixtures missing.");
        command = c;
        checks = new List<UnityTutorTools.Check>();
        originalPosition = player.transform.position;
        oldMovement = movement.enabled;
        oldBackground = Application.runInBackground;
        errors = inactiveWarnings = 0;
        errorDetail = "";
        deadline = EditorApplication.timeSinceStartup + 35;
        movement.enabled = false;
        Application.runInBackground = true;
        Application.logMessageReceived += Log;
        run = Run().GetEnumerator();
        EditorApplication.update += Tick;
        UnityTutorTools.Reply(c, UnityTutorTools.State(c, "RUNNING", "Real CharacterController motion and physics callbacks"));
    }
    private static void Log(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        { errors++; errorDetail = message; }
        if (message == "Portal is inactive") inactiveWarnings++;
    }
    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused)
                throw new InvalidOperationException("Play session interrupted.");
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Progression probe timed out.");
            if (!run.MoveNext()) Finish(checks.All(x => x.passed) ? "PASS" : "FAIL", "Progression regression complete");
        }
        catch (Exception e) { Finish("ERROR", e.Message); }
    }
    private static void Finish(string status, string detail)
    {
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= Log;
        run?.Dispose(); run = null;
        if (EditorApplication.isPlaying && controller)
        {
            Pose(originalPosition);
            if (movement) movement.enabled = oldMovement;
        }
        Application.runInBackground = oldBackground;
        var result = UnityTutorTools.State(command, status, detail);
        result.checks = checks.ToArray();
        UnityTutorTools.Reply(command, result);
    }
    private static void Check(string label, bool passed, string detail = "")
        => checks.Add(new UnityTutorTools.Check { label = label, passed = passed, detail = detail });
    private static void Pose(Vector3 position)
    {
        controller.enabled = false;
        controller.transform.position = position;
        controller.enabled = true;
        Physics.SyncTransforms();
    }
    private static IEnumerable<int> Wait(float seconds)
    {
        double end = Time.timeAsDouble + seconds;
        while (Time.timeAsDouble < end) yield return 0;
    }
    private static float HorizontalDistance(Vector3 a, Vector3 b)
        => Vector2.Distance(new Vector2(a.x,a.z), new Vector2(b.x,b.z));
    private static IEnumerable<int> Approach(Vector3 center, Vector3 destination, bool travel)
    {
        Pose(new Vector3(center.x, originalPosition.y, center.z - 1.8f));
        foreach (var n in Wait(.25f)) yield return n;
        for (int i = 0; i < 16; i++)
        {
            if (travel && HorizontalDistance(controller.transform.position,destination) < .3f) break;
            controller.Move(Vector3.forward * .15f);
            foreach (var n in Wait(.06f)) yield return n;
        }
        foreach (var n in Wait(.25f)) yield return n;
    }
    private static IEnumerable<int> Run()
    {
        foreach (var n in Wait(.25f)) yield return n;
        var a = GameObject.Find("PortalA/TriggerZoneA");
        var b = GameObject.Find("PortalB/TriggerZoneB");
        var exitA = GameObject.Find("PortalA/ExitA");
        var exitB = GameObject.Find("PortalB/ExitB");
        var switchObject = GameObject.Find("InteractionTarget");
        var crystal = GameObject.Find("EnergyCrystal");
        var inventory = controller.GetComponent<PlayerInventory>();
        if (!a || !b || !exitA || !exitB || !switchObject || !crystal || !inventory)
            throw new InvalidOperationException("Expected progression fixtures missing.");
        var sw = switchObject.GetComponent<InteractionSwitch>();
        if (!sw) throw new InvalidOperationException("InteractionSwitch missing.");
        var posA = a.transform.position; var posB = b.transform.position;
        var destA = exitA.transform.position; var destB = exitB.transform.position;
        var crystalPos = crystal.transform.position;
        Check("Fresh crystal count is zero", inventory.GetCrystalCount() == 0);
        int warn = inactiveWarnings;
        foreach (var n in Approach(posA,destB,false)) yield return n;
        Check("Switch starts with PortalA locked", inactiveWarnings > warn && HorizontalDistance(controller.transform.position,posA)<1f, controller.transform.position.ToString("F3"));
        sw.Interact();
        foreach (var n in Approach(posA,destB,true)) yield return n;
        Check("Activated PortalA travels to ExitB", HorizontalDistance(controller.transform.position,destB)<.3f,controller.transform.position.ToString("F3"));
        foreach (var n in Wait(.3f)) yield return n;
        Check("Arrival at B stable and controller enabled", controller.enabled && HorizontalDistance(controller.transform.position,destB)<.3f);
        Vector3 before = controller.transform.position;
        controller.Move(Vector3.right*.25f);
        Check("Controller still moves after teleport", HorizontalDistance(before,controller.transform.position)>.15f);
        foreach (var n in Approach(posB,destA,true)) yield return n;
        Check("PortalB travels back to ExitA", HorizontalDistance(controller.transform.position,destA)<.3f,controller.transform.position.ToString("F3"));
        foreach (var n in Wait(.3f)) yield return n;
        Check("Arrival at A stable and controller enabled", controller.enabled && HorizontalDistance(controller.transform.position,destA)<.3f);
        sw.Interact();
        warn = inactiveWarnings;
        foreach (var n in Approach(posA,destB,false)) yield return n;
        Check("Switch locks PortalA again", inactiveWarnings>warn && HorizontalDistance(controller.transform.position,posA)<1f);
        Pose(new Vector3(crystalPos.x,originalPosition.y,crystalPos.z-1.8f));
        foreach (var n in Wait(.25f)) yield return n;
        var rotation = crystal.transform.rotation;
        foreach (var n in Wait(.25f)) yield return n;
        Check("Crystal rotates before collection", Quaternion.Angle(rotation,crystal.transform.rotation)>5f);
        for(int i=0;i<16 && crystal;i++)
        {
            controller.Move(Vector3.forward*.15f);
            foreach(var n in Wait(.06f)) yield return n;
        }
        foreach(var n in Wait(.25f)) yield return n;
        Check("Crystal destroyed by physical contact", !crystal);
        Check("Inventory increased exactly once", inventory.GetCrystalCount()==1,inventory.GetCrystalCount().ToString());
        Check("No runtime errors during probe", errors==0,errorDetail);
    }
}
