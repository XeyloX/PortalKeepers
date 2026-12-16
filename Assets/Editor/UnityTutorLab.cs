using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Unity.Profiling;

internal static partial class UnityTutorTools
{
    private static void AuditPrefabs(Command c)
    {
        var result=State(c,"OK");
        var lines=new List<string>();
        int roots=0, missing=0, overrides=0;
        for(int i=0;i<SceneManager.sceneCount;i++)
        foreach(var root in SceneManager.GetSceneAt(i).GetRootGameObjects())
        foreach(var tr in root.GetComponentsInChildren<Transform>(true))
        {
            var o=tr.gameObject;
            if(!PrefabUtility.IsAnyPrefabInstanceRoot(o)) continue;
            roots++;
            string path=HierarchyPath(o);
            if(PrefabUtility.GetPrefabInstanceStatus(o)==PrefabInstanceStatus.MissingAsset){
                missing++; lines.Add(path+" missing prefab"); continue;
            }
            string source=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(o);
            var changes=PrefabUtility.GetPropertyModifications(o)??Array.Empty<PropertyModification>();
            var fields=changes.Where(x=>x!=null && !PrefabUtility.IsDefaultOverride(x)).ToArray();
            var added=PrefabUtility.GetAddedComponents(o).Count;
            var removed=PrefabUtility.GetRemovedComponents(o).Count;
            var children=PrefabUtility.GetAddedGameObjects(o).Count;
            var deleted=PrefabUtility.GetRemovedGameObjects(o).Count;
            if(fields.Length+added+removed+children+deleted>0) overrides++;
            lines.Add($"{path} -> {source} | properties {fields.Length}, components +{added}/-{removed}, children +{children}/-{deleted}");
            foreach(var f in fields.Take(15)) lines.Add(path+" "+(f.target?f.target.name:"missing target")+"."+f.propertyPath);
        }
        result.findings=lines.Take(150).ToArray();
        result.detail=$"{roots} roots, {overrides} with overrides, {missing} missing prefabs";
        if(missing>0) result.status="FAIL";
        Reply(c,result);
    }

    [Serializable] private class Profile
    {
        public string id,scene,utc,unity,workload;
        public float seconds;
        public int frames,collections;
        public float medianMs,p95Ms,peakMs,heapMiB;
        public double meanMainThreadMs=-1,meanGcBytes=-1;
    }
    private static Command sampling;
    private static ProfilerRecorder mainThread,gc;
    private static readonly List<float> times=new List<float>(4096);
    private static double stopAt,mainSum,gcSum;
    private static int previousFrame,collections,mainCount,gcCount;
    private static void StartProfile(Command c)
    {
        if(sampling!=null || !EditorApplication.isPlaying || EditorApplication.isPaused || !(c.seconds>=1 && c.seconds<=8))
            throw new InvalidOperationException("Use 1-8 seconds in unpaused Play mode");
        sampling=c;
        try {
            mainThread=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
            gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
            times.Clear(); mainSum=gcSum=mainCount=gcCount=0;
            previousFrame=Time.frameCount; collections=GC.CollectionCount(0);
            stopAt=EditorApplication.timeSinceStartup+c.seconds;
            EditorApplication.update+=SamplePerformance;
            AssemblyReloadEvents.beforeAssemblyReload+=CancelProfile;
            EditorApplication.playModeStateChanged+=ProfileTransition;
            Reply(c,"RUNNING");
        } catch { CleanupProfile(); throw; }
    }
    private static void ProfileTransition(PlayModeStateChange s){if(s==PlayModeStateChange.ExitingPlayMode) CancelProfile();}
    private static void CancelProfile()
    {
        var c=sampling; CleanupProfile();
        if(c!=null) Reply(c,"CANCELLED","Play ended or scripts reloaded");
    }
    private static void CleanupProfile()
    {
        EditorApplication.update-=SamplePerformance;
        AssemblyReloadEvents.beforeAssemblyReload-=CancelProfile;
        EditorApplication.playModeStateChanged-=ProfileTransition;
        if(mainThread.Valid) mainThread.Dispose();
        if(gc.Valid) gc.Dispose();
        mainThread=gc=default; sampling=null;
    }
    private static void SamplePerformance()
    {
        var c=sampling;
        try {
            if(EditorApplication.isPaused || !EditorApplication.isPlaying){ CancelProfile(); return; }
            if(previousFrame!=Time.frameCount){
                previousFrame=Time.frameCount;
                times.Add(Time.unscaledDeltaTime*1000);
                if(mainThread.Valid && mainThread.Count>0){mainSum+=mainThread.LastValue;mainCount++;}
                if(gc.Valid && gc.Count>0){gcSum+=gc.LastValue;gcCount++;}
            }
            if(EditorApplication.timeSinceStartup<stopAt && times.Count<4096) return;
            if(times.Count<5) throw new Exception("Too few frames to sample");
            times.Sort();
            var p=new Profile{id=c.id,workload=c.label,seconds=c.seconds,scene=SceneManager.GetActiveScene().name,utc=DateTime.UtcNow.ToString("o"),
                unity=Application.unityVersion,frames=times.Count,collections=GC.CollectionCount(0)-collections,
                medianMs=times[(times.Count-1)/2],p95Ms=times[Mathf.CeilToInt(times.Count*.95f)-1],
                peakMs=times[times.Count-1],heapMiB=GC.GetTotalMemory(false)/1048576f};
            if(mainCount>0) p.meanMainThreadMs=mainSum/mainCount/1000000;
            if(gcCount>0) p.meanGcBytes=gcSum/gcCount;
            var r=State(c,"OK",JsonUtility.ToJson(p));
            r.file=Path.Combine(Root,"profiles.jsonl");
            File.AppendAllText(r.file,r.detail+Environment.NewLine);
            CleanupProfile(); Reply(c,r);
        } catch(Exception e){ CleanupProfile(); Reply(c,"ERROR",e.Message); }
    }

    // Store semantic actions only. Never subscribe to raw keyboard or text events.
    private static PlayerInput recording;
    private static readonly List<Phase> tape=new List<Phase>();
    private static double started,lastChange;
    private static int recordFrame;
    private static string recordId;
    [MenuItem("Tools/Unity Tutor/Record gameplay (12 seconds)")]
    private static void Arm()
    {
        if(!EditorApplication.isPlaying || EditorApplication.isPaused || recording || TutorStudy.GameplayTakes.Busy || job!=null || UnityTutorInputProbe.Busy || UnityTutorProgressionProbe.Busy)
            throw new InvalidOperationException("Requires an idle Play session");
        recording=Resolve("Player").GetComponent<PlayerInput>();
        if(!recording || !recording.isActiveAndEnabled) throw new InvalidOperationException("Missing active PlayerInput");
        recordId="take-"+Guid.NewGuid().ToString("N");
        tape.Clear(); started=0; lastChange=EditorApplication.timeSinceStartup; recordFrame=-1;
        EditorApplication.update+=RecordTick;
        AssemblyReloadEvents.beforeAssemblyReload+=StopRecording;
        EditorApplication.playModeStateChanged+=RecordTransition;
        Debug.Log("Unity Tutor armed. Focus Game within 10 seconds. Leaving Game stops capture.");
    }
    private static void RecordTransition(PlayModeStateChange s){ if(s==PlayModeStateChange.ExitingPlayMode) StopRecording(); }
    private static string[] Controls(PlayerInput player)
    {
        var a=player.actions;
        Vector2 v=a["Move"].ReadValue<Vector2>();
        var keys=new List<string>();
        if(v.x<-.3f) keys.Add("A"); else if(v.x>.3f) keys.Add("D");
        if(v.y<-.3f) keys.Add("S"); else if(v.y>.3f) keys.Add("W");
        if(a["Sprint"].IsPressed()) keys.Add("LeftShift");
        if(a["Jump"].IsPressed()) keys.Add("Space");
        if(a["Interact"].IsPressed()) keys.Add("E");
        if(a["ToggleFollow"].IsPressed()) keys.Add("F");
        if(a["Next"].IsPressed()) keys.Add("Digit2");
        return keys.ToArray();
    }
    private static void RecordTick()
    {
        double now=EditorApplication.timeSinceStartup;
        if(!recording || EditorApplication.isPaused || !EditorApplication.isPlaying || TutorStudy.GameplayTakes.Busy || job!=null ||
           UnityTutorInputProbe.Busy || UnityTutorProgressionProbe.Busy){StopRecording();return;}
        if(!UnityTutorInputProbe.GameFocused){
            if(started>0 || now-lastChange>10) StopRecording();
            return;
        }
        if(started==0) started=now;
        if(now-started>=12){StopRecording();return;}
        if(recordFrame==Time.frameCount) return;
        recordFrame=Time.frameCount;
        try {
            var look=recording.actions["Look"];
            var delta=look.activeControl?.device is Mouse ? look.ReadValue<Vector2>() : Vector2.zero;
            AddPhase(tape,Controls(recording),now,ref lastChange,delta);
        }
        catch { StopRecording(); throw; }
        if(tape.Count>=64) StopRecording();
    }
    private static void AddPhase(List<Phase> list,string[] keys,double now,ref double last,Vector2 delta=default)
    {
        if(list.Count>0){
            var previous=list[list.Count-1];
            bool rotating=delta!=Vector2.zero || previous.dx!=0 || previous.dy!=0;
            if(now-last<(rotating ? .20 : 4.8) && previous.keys.SequenceEqual(keys)){
                previous.dx+=delta.x; previous.dy+=delta.y;
                return;
            }
            previous.duration=Mathf.Clamp((float)(now-last),.05f,5);
        }
        list.Add(new Phase{keys=keys,duration=.05f,dx=delta.x,dy=delta.y}); last=now;
    }
    [MenuItem("Tools/Unity Tutor/Stop recording")]
    private static void StopRecording()
    {
        EditorApplication.update-=RecordTick;
        AssemblyReloadEvents.beforeAssemblyReload-=StopRecording;
        EditorApplication.playModeStateChanged-=RecordTransition;
        recording=null;
        if(tape.Count==0) return;
        tape[tape.Count-1].duration=Mathf.Clamp((float)(EditorApplication.timeSinceStartup-lastChange),.05f,5);
        var cmd=new Command{action="input.sequence",approved=true,target="Player",phases=tape.ToArray()};
        tape.Clear();
        Directory.CreateDirectory(Root);
        string path=Path.Combine(Root,recordId+".json");
        File.WriteAllText(path,JsonUtility.ToJson(cmd,true));
        Debug.Log("Unity Tutor saved "+path);
    }
    private static void LabCheck(Command c)
    {
        var list=new List<Phase>(); double last=0;
        AddPhase(list,new[]{"W"},1,ref last);
        AddPhase(list,new[]{"W"},1.1,ref last,new Vector2(12,-2));
        AddPhase(list,Array.Empty<string>(),1.5,ref last);
        if(list.Count!=2 || list[0].dx!=12 || list[0].dy!=-2 || list[0].duration!=.5f || KeysFor(list[0])[0]!=Key.W)
            throw new Exception("Recording conversion failed");
        string path=Path.Combine(Root,Guid.NewGuid().ToString("N")+".test");
        Reply(c,"OK",UnityTutorPractice.SelfTest(path)+"; action conversion passed");
    }
}