using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

internal static partial class UnityTutorTools
{
    [Serializable] internal class Phase
    {
        public string[] keys;
        public float duration, dx, dy;
        public Step[] assertions, until;
    }

    // The tutor must compile before the learner adds a waiting-state property.
    private static bool Waiting(GameObject target)
    {
        var agent=target.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if(!agent) throw new ArgumentException("Missing NavMeshAgent on "+target.name);
        return agent.isActiveAndEnabled && agent.isOnNavMesh && agent.isStopped;
    }

    private static void Inspect(Command c)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var r = State(c, "OK");
        switch (c.action)
        {
            case "snapshot.multi":
                if (c.targets == null || c.targets.Length < 1 || c.targets.Length > 16)
                    throw new ArgumentException("Supply 1-16 targets");
                r.samples = c.targets.Select(t => {
                    var s = Snapshot(new Command { target=t, component=c.component });
                    var o = Resolve(t);
                    var fields = s.values.ToList();
                    var follow = o.GetComponent<CompanionFollow>();
                    if (follow && r.playing) fields.Add("NavMeshAgent.waiting=" + Waiting(o));
                    foreach (var b in o.GetComponents<Behaviour>().Where(x=>x))
                        fields.Add(b.GetType().Name + ".enabled=" + b.enabled);
                    s.values = fields.ToArray();
                    return s;
                }).ToArray();
                break;
            case "runtime.assert":
                if (!r.playing) throw new InvalidOperationException("Play mode required");
                r.checks = Assertions(c.steps);
                if (r.checks.Any(x=>!x.passed)) r.status="FAIL";
                break;
            case "audit.scene":
                var findings = new List<string>();
                int count=0;
                for (int i=0;i<SceneManager.sceneCount;i++)
                foreach (var root in SceneManager.GetSceneAt(i).GetRootGameObjects())
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                {
                    count++;
                    foreach (var comp in tr.GetComponents<Component>())
                    {
                        if (!comp) { findings.Add(HierarchyPath(tr.gameObject)+" missing script"); continue; }
                        if (!(comp is MonoBehaviour)) continue;
                        using var so = new SerializedObject(comp);
                        var it=so.GetIterator();
                        while (it.NextVisible(true))
                            if (it.propertyType==SerializedPropertyType.ObjectReference &&
                                !it.objectReferenceValue && it.objectReferenceInstanceIDValue!=0)
                                findings.Add(HierarchyPath(tr.gameObject)+" "+comp.GetType().Name+"."+it.propertyPath);
                    }
                }
                r.detail=count+" objects, "+findings.Count+" missing scripts or broken visible references";
                r.findings=findings.Take(100).ToArray();
                if (findings.Count>0) r.status="FAIL";
                break;
            case "api.inspect":
                if (string.IsNullOrWhiteSpace(c.component)) throw new ArgumentException("Specify component type");
                r.findings=TypeCache.GetTypesDerivedFrom<Component>()
                    .Where(t=>t.Name==c.component || t.FullName==c.component)
                    .Select(t=>t.FullName+" "+t.Assembly.GetName().Name+
                        (string.IsNullOrEmpty(c.property)?"":" public member matches="+t.GetMember(c.property).Length)).Take(20).ToArray();
                if (r.findings.Length==0) r.status="NOT_FOUND";
                break;
            case "capture.background":
                var cam=c.kind=="scene"?SceneView.lastActiveSceneView?.camera:
                    c.kind=="game"?Camera.main:null;
                if (!cam) throw new InvalidOperationException("Expected scene or game camera");
                var old=cam.targetTexture;
                var active=RenderTexture.active;
                int height=Mathf.Clamp(Mathf.RoundToInt(960/Mathf.Max(.5f,cam.aspect)),128,960);
                var rt=RenderTexture.GetTemporary(960,height,24);
                Texture2D texture=null;
                try {
                    cam.targetTexture=rt;
                    cam.Render();
                    RenderTexture.active=rt;
                    texture=new Texture2D(960,height,TextureFormat.RGB24,false);
                    texture.ReadPixels(new Rect(0,0,960,height),0,0);
                    texture.Apply();
                    r.file=Path.Combine(Root,c.id+".png");
                    using var stream=new FileStream(r.file,FileMode.CreateNew);
                    var bytes=texture.EncodeToPNG();
                    stream.Write(bytes,0,bytes.Length);
                } finally {
                    cam.targetTexture=old;
                    RenderTexture.active=active;
                    RenderTexture.ReleaseTemporary(rt);
                    if(texture) UnityEngine.Object.DestroyImmediate(texture);
                }
                break;
            case "diagnostics":
                r.detail=Application.unityVersion+" frame="+Time.frameCount+" phase="+(job==null?"idle":job.id);
                break;
        }
        r.elapsedMs=(float)watch.Elapsed.TotalMilliseconds;
        Reply(c,r);
    }

    private static Check[] Assertions(Step[] steps)
    {
        if(steps==null || steps.Length<1 || steps.Length>100 || steps.Any(s=>s==null || s.kind=="manual"))
            throw new ArgumentException("Expected 1-100 non-manual checks");
        return steps.Select(s=>{
            if(s.kind=="billboard" || s.kind=="doorOpen" || s.kind=="orbit")
            {
                var target=Resolve(s.target);
                if(s.kind=="billboard"){
                    var label=target.GetComponent<TMPro.TMP_Text>();
                    float angle=Quaternion.Angle(label.transform.rotation,Camera.main.transform.rotation);
                    return new Check{label=s.label,passed=label.isActiveAndEnabled && angle<=s.tolerance,detail="visible="+label.isActiveAndEnabled+" angle="+angle};
                }
                if(s.kind=="orbit"){
                    float angle=Quaternion.Angle(startView,target.transform.rotation);
                    return new Check{label=s.label,passed=job!=null && target.GetComponent<Camera>()==Camera.main && angle>s.tolerance,detail="angle="+angle};
                }
                bool closed=!bool.Parse(s.expected);
                return new Check{label=s.label,passed=target.GetComponent<Collider>().enabled==closed &&
                    target.GetComponent<Renderer>().enabled==closed && target.GetComponent<UnityEngine.AI.NavMeshObstacle>().enabled==closed,
                    detail="collider enabled="+target.GetComponent<Collider>().enabled};
            }
            if(s.kind!="waiting" && s.kind!="grounded") return Evaluate(new[]{s})[0];
            var o=Resolve(s.target);
            bool value=s.kind=="waiting"?Waiting(o):o.GetComponent<CharacterController>().isGrounded;
            return new Check{label=s.label,passed=value==bool.Parse(s.expected),detail=s.target+" "+s.kind+"="+value};
        }).ToArray();
    }

    private static Quaternion startView;
    private static double nextCheck;
    private static Command job;
    private static Keyboard keyboard;
    private static Mouse mouse;
    private static PlayerInput owner;
    private static InputDevice[] original;
    private static string scheme;
    private static double deadline, nextPhase;
    private static int phaseIndex, frame;
    private static bool background;
    private static List<Check> evidence;

    private static void StartSequence(Command c)
    {
        if(job!=null || UnityTutorInputProbe.Busy || UnityTutorProgressionProbe.Busy ||
            !c.approved || !EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Requires approved idle disposable Play session");
        if(c.phases==null || c.phases.Length<1 || c.phases.Length>64 ||
            c.phases.Any(p=>p==null || !(p.duration>=.05f && p.duration<=5)) ||
            c.phases.Sum(p=>p.duration)>25) throw new ArgumentException("Invalid sequence duration");
        foreach(var p in c.phases) KeysFor(p);
        owner=Resolve(c.target).GetComponent<PlayerInput>();
        if(!owner || !owner.isActiveAndEnabled || owner.devices.Count==0 || string.IsNullOrEmpty(owner.currentControlScheme))
            throw new InvalidOperationException("Expected paired PlayerInput");
        original=owner.devices.ToArray();
        scheme=owner.currentControlScheme;
        background=Application.runInBackground;
        startView=Camera.main?Camera.main.transform.rotation:Quaternion.identity;
        job=c;
        phaseIndex=0;
        evidence=new List<Check>();
        deadline=EditorApplication.timeSinceStartup+32;
        try {
            Reply(c,"RUNNING");
            Application.runInBackground=true;
            keyboard=InputSystem.AddDevice<Keyboard>();
            mouse=InputSystem.AddDevice<Mouse>();
            owner.SwitchCurrentControlScheme("Keyboard&Mouse",keyboard,mouse);
            EditorApplication.update+=SequenceTick;
            AssemblyReloadEvents.beforeAssemblyReload+=Interrupt;
            EditorApplication.playModeStateChanged+=OnTransition;
            ApplyPhase();
        } catch(Exception e) { EndSequence("ERROR",e.Message); }
    }

    private static Key[] KeysFor(Phase p) => (p.keys??Array.Empty<string>()).Select(k=>{
        if(!Enum.TryParse<Key>(k,true,out var key) || !Enum.IsDefined(typeof(Key),key) || key==Key.None)
            throw new ArgumentException("Unknown key "+k);
        return key;
    }).ToArray();

    private static void ApplyPhase()
    {
        var p=job.phases[phaseIndex];
        frame=Time.frameCount;
        nextCheck=0;
        nextPhase=EditorApplication.timeSinceStartup+p.duration;
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(KeysFor(p)));
        InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(p.dx,p.dy));
    }

    private static void SequenceTick()
    {
        try {
            var now=EditorApplication.timeSinceStartup;
            if(now>deadline || EditorApplication.isPaused || !EditorApplication.isPlaying || !owner)
            { Interrupt(); return; }
            if(Time.frameCount<=frame+1) return;
            var p=job.phases[phaseIndex];
            if(p.until?.Length>0){
                if(now<nextCheck) return;
                nextCheck=now+.08;
                var result=Assertions(p.until);
                bool ready=result.All(x=>x.passed);
                if(!ready && now<nextPhase) return;
                evidence.AddRange(result);
                if(!ready){ EndSequence("FAIL","Condition timed out"); return; }
            } else if(now<nextPhase) return;
            if(p.assertions?.Length>0) evidence.AddRange(Assertions(p.assertions));
            if(++phaseIndex==job.phases.Length)
                EndSequence(evidence.All(x=>x.passed)?"OK":"FAIL","Sequence complete");
            else ApplyPhase();
        } catch(Exception e) { EndSequence("ERROR",e.Message); }
    }

    private static void OnTransition(PlayModeStateChange s) { if(s==PlayModeStateChange.ExitingPlayMode) Interrupt(); }
    private static void Interrupt() => EndSequence("CANCELLED","Interrupted or timed out");

    private static void EndSequence(string status,string detail)
    {
        if(job==null) return;
        EditorApplication.update-=SequenceTick;
        AssemblyReloadEvents.beforeAssemblyReload-=Interrupt;
        EditorApplication.playModeStateChanged-=OnTransition;
        var c=job;
        job=null;
        void Cleanup(Action action) {
            try { action(); } catch(Exception e) { status="ERROR"; detail+=" cleanup: "+e.Message; }
        }
        Cleanup(()=>{ if(owner && owner.isActiveAndEnabled) owner.SwitchCurrentControlScheme(scheme,original); });
        Cleanup(()=>{ if(keyboard!=null && keyboard.added) InputSystem.RemoveDevice(keyboard); });
        Cleanup(()=>{ if(mouse!=null && mouse.added) InputSystem.RemoveDevice(mouse); });
        keyboard=null; mouse=null; owner=null; original=null;
        Application.runInBackground=background;
        var r=State(c,status,detail);
        r.checks=evidence.ToArray();
        Reply(c,r);
    }
}