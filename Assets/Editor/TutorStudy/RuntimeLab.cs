using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    public static class Discovery
    {
        public static string[] Report()
        {
            var scene=SceneManager.GetActiveScene();
            var packages=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            var optional=new[]{"com.unity.inputsystem","com.unity.cinemachine","com.unity.ai.navigation",
                "com.unity.render-pipelines.universal","com.unity.render-pipelines.high-definition","com.unity.ugui"};
            var report=new List<string>{"Unity "+Application.unityVersion,
                SceneManager.sceneCount+" loaded scenes",AssetDatabase.FindAssets("t:Scene",new[]{"Assets"}).Length+" project scenes",
                AssetDatabase.FindAssets("t:MonoScript",new[]{"Assets"}).Length+" script assets"};
            foreach(var name in optional){
                var p=packages.FirstOrDefault(x=>x.name==name);
                if(p!=null) report.Add(name.Substring(10)+" "+p.version);
            }
            if(scene.IsValid() && scene.isLoaded){
                int objects=0, missing=0, players=0, cameras=0, colliders=0;
                foreach(var root in scene.GetRootGameObjects())
                foreach(var t in root.GetComponentsInChildren<Transform>(true)){
                    objects++;
                    foreach(var component in t.GetComponents<Component>()){
                        if(!component) missing++;
                        else if(component is Camera) cameras++;
                        else if(component is Collider) colliders++;
                        else if(component.GetType().FullName=="UnityEngine.InputSystem.PlayerInput") players++;
                    }
                }
                report.Add($"{objects} objects, {cameras} cameras, {colliders} 3D colliders");
                report.Add($"{players} PlayerInput components, {missing} missing scripts");
            }
            return report.ToArray();
        }

        public static string[] Selected()
        {
            var target=Selection.activeGameObject;
            if(!target || !target.scene.IsValid()) return new[]{"Select a scene object."};
            var t=target.transform;
            var rows=new List<string>{"Active: "+target.activeInHierarchy,"Position: "+t.position.ToString("F3"),
                "Rotation: "+t.eulerAngles.ToString("F2")};
            foreach(var component in target.GetComponents<Component>()){
                if(!component) rows.Add("Missing script");
                else if(component is CharacterController cc) rows.Add("CharacterController: grounded="+cc.isGrounded);
                else if(component is Collider c) rows.Add(c.GetType().Name+" enabled="+c.enabled+" trigger="+c.isTrigger);
                else if(component is Behaviour b) rows.Add(b.GetType().Name+" enabled="+b.enabled);
                else rows.Add(component.GetType().Name);
                if(rows.Count>=48) break;
            }
            return rows.ToArray();
        }
    }

    // A single removable callback inside the running player loop. Never replace
    // other packages' subsystems or restore an obsolete copy of the whole loop.
    [InitializeOnLoad]
    public static class FrameTrace
    {
        public struct Frame
        {
            public int number;
            public float time,ms;
            public Vector3 position,velocity;
            public bool active,grounded;
            public float yaw;
            public string change,contact;
            public long allocated;
            public Vector3 peer;
            public bool hasPeer;
        }
        private const int Capacity=600;
        private static readonly Frame[] buffer=new Frame[Capacity];
        private static int cursor;
        private static GameObject target,peer;
        private static readonly ContactHistory contacts=new ContactHistory();
        private static float nextContact;
        private static ProfilerRecorder gc;
        private static bool watchContacts;
        private static CharacterController motor;
        private static Rigidbody body;
        private static Camera camera;
        private sealed class Marker {}
        public static bool Running { get; private set; }
        public static int Count { get; private set; }
        public static string Label { get; private set; }
        static FrameTrace()
        {
            AssemblyReloadEvents.beforeAssemblyReload+=Stop;
            EditorApplication.playModeStateChanged+=s=>{if(s==PlayModeStateChange.ExitingPlayMode) Stop();};
        }
        public static Frame Get(int i)
        {
            if(i<0 || i>=Count) throw new ArgumentOutOfRangeException(nameof(i));
            return buffer[(cursor-Count+i+Capacity)%Capacity];
        }
        private static PlayerLoopSystem WithoutMarker(PlayerLoopSystem loop)
        {
            if(loop.subSystemList!=null)
                loop.subSystemList=loop.subSystemList.Where(s=>s.type!=typeof(Marker)).Select(WithoutMarker).ToArray();
            return loop;
        }
        public static void Start(GameObject selected,GameObject second=null,bool overlaps=false)
        {
            if(!EditorApplication.isPlaying || !selected || !selected.scene.IsValid()) throw new InvalidOperationException("Select a scene object in Play mode.");
            Stop();
            var loop=WithoutMarker(PlayerLoop.GetCurrentPlayerLoop());
            int i=Array.FindIndex(loop.subSystemList,s=>s.type==typeof(UnityEngine.PlayerLoop.PostLateUpdate));
            if(i<0) throw new InvalidOperationException("PostLateUpdate unavailable");
            var stage=loop.subSystemList[i];
            stage.subSystemList=stage.subSystemList.Concat(new[]{new PlayerLoopSystem{type=typeof(Marker),updateDelegate=Sample}}).ToArray();
            loop.subSystemList[i]=stage;
            peer=second; contacts.Reset(); nextContact=0; watchContacts=overlaps;
            target=selected; motor=target.GetComponent<CharacterController>(); body=target.GetComponent<Rigidbody>();
            camera=Camera.main; Label=target.name; Count=cursor=0;
            PlayerLoop.SetPlayerLoop(loop);
            Running=true;
            try{gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");}
            catch(InvalidOperationException){gc=default;}
        }
        private static void Sample()
        {
            if(!Running) return;
            if(!target){EditorApplication.delayCall+=Stop;return;}
            Frame last=Count>0?Get(Count-1):default;
            if(Count>0 && last.number==Time.frameCount) return;
            var frame=new Frame{number=Time.frameCount,time=Time.time,ms=Time.unscaledDeltaTime*1000,
                active=target.activeInHierarchy,position=target.transform.position,
                yaw=camera?camera.transform.eulerAngles.y:0,grounded=motor && motor.enabled && motor.isGrounded};
            frame.velocity=motor && motor.enabled?motor.velocity:body?body.linearVelocity:
                Count>0 && Time.deltaTime>0?(frame.position-last.position)/Time.deltaTime:Vector3.zero;
            frame.change=Count==0?"Start":last.active!=frame.active?(frame.active?"Enabled":"Disabled"):
                last.grounded!=frame.grounded?(frame.grounded?"Landed":"Left ground"):"";
            frame.allocated=gc.Valid && gc.Count>0?gc.LastValue:-1;
            frame.hasPeer=peer!=null;
            if(peer) frame.peer=peer.transform.position;
            if(watchContacts && Time.unscaledTime>=nextContact){
                nextContact=Time.unscaledTime+.1f;
                contacts.Poll(target);
                frame.contact=contacts.Changes;
            }

            buffer[cursor]=frame;
            cursor=(cursor+1)%Capacity;
            Count=Math.Min(Count+1,Capacity);
        }
        public static void Stop()
        {
            if(!Running) return;
            Running=false;
            if(gc.Valid) gc.Dispose(); gc=default;
            PlayerLoop.SetPlayerLoop(WithoutMarker(PlayerLoop.GetCurrentPlayerLoop()));
            target=null; peer=null; contacts.Reset(); motor=null; body=null; camera=null;
        }
        public static string[] Recent()
        {
            var rows=new List<string>();
            for(int i=Math.Max(0,Count-12);i<Count;i++){
                var f=Get(i);
                rows.Add($"#{f.number} {f.ms:F1} ms {f.position:F2} {f.change}");
            }
            return rows.ToArray();
        }
    }

    public sealed class RuntimeLab : EditorWindow
    {
        private Vector2 scroll;
        private string[] summary;
        private int index;
        private string status,inputMessage;
        private bool follow=true,overlaps,draw;
        private GameObject peer;
        private string[] report;
        private void ScenePath(SceneView view){if(draw && FrameTrace.Count>1) TraceInsights.DrawPath(follow?FrameTrace.Count-1:Mathf.Clamp(index,0,FrameTrace.Count-1));}
        private static string PathOf(Transform t)
        {
            string path=t.name;
            for(var p=t.parent;p!=null;p=p.parent) path=p.name+"/"+path;
            return path;
        }
        private void CheckSelected(bool active)
        {
            var target=Selection.activeGameObject;
            if(!target || !target.scene.IsValid()){inputMessage="Select a loaded scene object.";return;}
            var check=RuntimeChecks.Evaluate(new RuntimeChecks.Step{label="Selected active",
                kind="active",target=PathOf(target.transform),expected=active?"true":"false"});
            inputMessage=(check.passed?"PASS · ":"FAIL · ")+check.detail;
        }
        private void RunTap()
        {
            var target=Selection.activeGameObject;
            if(!target || !target.scene.IsValid()){inputMessage="Select the PlayerInput object in Play mode.";return;}
            try{
                VirtualInput.Start(target,new[]{new InputPhase{keys=new[]{"W"},duration=.25f}},true);
                inputMessage=null;
            }catch(Exception e){inputMessage=e.Message;}
        }
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Runtime Lab")]
        private static void Open()=>GetWindow<RuntimeLab>("Runtime Lab");
        private void OnEnable(){summary=Discovery.Report();SceneView.duringSceneGui+=ScenePath;}
        private void OnDisable(){SceneView.duringSceneGui-=ScenePath;FrameTrace.Stop();SceneView.RepaintAll();}
        private void OnInspectorUpdate(){Repaint();if(draw && FrameTrace.Running) SceneView.RepaintAll();}
        private void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            try {
                if(GUILayout.Button("Refresh project overview")) summary=Discovery.Report();
                foreach(var row in summary??Array.Empty<string>()) GUILayout.Label(row,EditorStyles.wordWrappedMiniLabel);
                GUILayout.Space(10);
                GUILayout.Label("Frame history",EditorStyles.boldLabel);
                using(new EditorGUI.DisabledScope(FrameTrace.Running)){
                    peer=(GameObject)EditorGUILayout.ObjectField("Compare object",peer,typeof(GameObject),true);
                    overlaps=GUILayout.Toggle(overlaps,"Sample 3D overlaps at 10 Hz");
                }
                EditorGUI.BeginChangeCheck();
                draw=GUILayout.Toggle(draw,"Draw paths in Scene view");
                if(EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
                if(draw) GUILayout.Label("Cyan grounded · amber other · magenta second object · yellow overlap change",EditorStyles.wordWrappedMiniLabel);
                using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying)){
                    using(new EditorGUILayout.HorizontalScope()){
                        if(GUILayout.Button(FrameTrace.Running?"Stop trace":"Trace selection")){
                            try {if(FrameTrace.Running) FrameTrace.Stop();else {FrameTrace.Start(Selection.activeGameObject,peer,overlaps);report=null; follow=true;status=null;}}
                            catch(Exception e){status=e.Message;}
                        }
                        if(GUILayout.Button(EditorApplication.isPaused?"Resume":"Pause")) EditorApplication.isPaused=!EditorApplication.isPaused;
                        using(new EditorGUI.DisabledScope(!EditorApplication.isPaused))
                            if(GUILayout.Button("Step")) EditorApplication.Step();
                    }
                    if(GUILayout.Button("Capture Game view with UI")){
                        try{GameCapture.Start();status=null;}catch(Exception e){status=e.Message;}
                    }
                }
                if(!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status,MessageType.Info);
                if(!string.IsNullOrEmpty(GameCapture.Message)) GUILayout.Label(GameCapture.Message,EditorStyles.wordWrappedMiniLabel);
                GUILayout.Space(10);
                GUILayout.Label("Portable runtime checks and virtual input",EditorStyles.boldLabel);
                GUILayout.Label("Assertions: movement, grounded, navigation, waiting and portable object/component checks."+
                    " Input System: "+(VirtualInput.Available?(VirtualInput.Busy?"busy":"available"):"unsupported (optional package)")+
                    " · "+VirtualInput.Status,EditorStyles.wordWrappedMiniLabel);
                using(new EditorGUILayout.HorizontalScope()){
                    if(GUILayout.Button("Verify selection active")) CheckSelected(true);
                    if(GUILayout.Button("Verify selection inactive")) CheckSelected(false);
                }
                using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying || EditorApplication.isPaused ||
                    !VirtualInput.Available || VirtualInput.Busy))
                    if(GUILayout.Button("Run W tap (0.25 s) on selection")) RunTap();
                if(VirtualInput.Busy && GUILayout.Button("Cancel virtual input")){
                    try{VirtualInput.Cancel();inputMessage="Cancellation requested.";}
                    catch(Exception e){inputMessage=e.Message;}
                }
                var evidence=VirtualInput.Evidence;
                if(evidence.Length>0){
                    GUILayout.Label($"Latest input evidence: {evidence.Count(c=>c.passed)}/{evidence.Length} checks passed",EditorStyles.wordWrappedMiniLabel);
                    foreach(var check in evidence.Where(c=>!c.passed).Take(4))
                        GUILayout.Label("FAIL · "+check.label+": "+check.detail,EditorStyles.wordWrappedMiniLabel);
                }
                if(!string.IsNullOrEmpty(inputMessage)) EditorGUILayout.HelpBox(inputMessage,MessageType.Info);
                if(FrameTrace.Count==0){
                    GUILayout.Label("In Play mode, select a scene object and start a trace.",EditorStyles.wordWrappedLabel);return;
                }
                follow=GUILayout.Toggle(follow,"Follow latest frame");
                int end=FrameTrace.Count-1;
                if(follow) index=end;
                using(new EditorGUI.DisabledScope(follow))
                    index=EditorGUILayout.IntSlider(Mathf.Clamp(index,0,end),0,end);
                if(draw && GUI.changed) SceneView.RepaintAll();
                var f=FrameTrace.Get(index);
                if(f.hasPeer) GUILayout.Label($"Separation  {Vector3.Distance(f.peer,f.position):F2} m");
                GUILayout.Label(f.allocated<0?"GC sample unavailable":$"Latest GC allocation  {f.allocated/1024f:F1} KiB");
                if(GUILayout.Button("Analyze current frames at 60 FPS")) report=TraceInsights.Report();
                if(report!=null){
                    foreach(var line in report) GUILayout.Label(line,EditorStyles.wordWrappedLabel);
                    GUILayout.Label("Snapshot includes editor work. Overlaps are samples, not callbacks.",EditorStyles.wordWrappedMiniLabel);
                }
                GUILayout.Label($"{FrameTrace.Label}   #{f.number}   {f.ms:F2} ms   {f.change}",EditorStyles.wordWrappedLabel);
                GUILayout.Label("Position  "+f.position.ToString("F3"));
                GUILayout.Label("Velocity  "+f.velocity.ToString("F3"));
                GUILayout.Label($"Grounded  {f.grounded}    Camera yaw  {f.yaw:F1}°");
                if(index>0) GUILayout.Label("Frame displacement  "+(f.position-FrameTrace.Get(index-1).position).magnitude.ToString("F4"));
                GUILayout.Label("Recent transitions",EditorStyles.boldLabel);
                for(int i=index,n=0;i>=0 && n<8;i--){
                    var item=FrameTrace.Get(i);
                    if(!string.IsNullOrEmpty(item.contact)){GUILayout.Label($"#{item.number}  {item.contact}",EditorStyles.wordWrappedLabel);n++;}
                    if(!string.IsNullOrEmpty(item.change)){GUILayout.Label($"#{item.number}  {item.change}");n++;}
                }
            }finally{EditorGUILayout.EndScrollView();}
        }
    }

    [InitializeOnLoad]
    public static class GameCapture
    {
        public static string Message {get;private set;}
        public static string LastPath {get;private set;}
        private static double until;
        private static long length;
        static GameCapture(){AssemblyReloadEvents.beforeAssemblyReload+=()=>EditorApplication.update-=Check;}
        public static void Start()
        {
            if(!EditorApplication.isPlaying || EditorApplication.isPaused || until!=0)
                throw new InvalidOperationException("Requires unpaused Play mode and no pending capture.");
            var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../Library/TutorStudy/Captures"));
            Directory.CreateDirectory(folder);
            LastPath=Path.Combine(folder,Guid.NewGuid().ToString("N")+".png");
            ScreenCapture.CaptureScreenshot(LastPath);
            Message="Waiting for a rendered game frame…";
            length=0; until=EditorApplication.timeSinceStartup+8;
            EditorApplication.update+=Check;
        }
        private static void Check()
        {
            if(EditorApplication.timeSinceStartup>=until){
                Finish("No image verified. Keep the Game tab visible and rendering.");return;
            }
            if(!File.Exists(LastPath)) return;
            try {
                long size=new FileInfo(LastPath).Length;
                if(size<32 || size!=length){length=size;return;}
                var tex=new Texture2D(2,2);
                try {
                    if(tex.LoadImage(File.ReadAllBytes(LastPath)))
                        Finish($"Saved {tex.width} × {tex.height} in Library/TutorStudy/Captures/"+Path.GetFileName(LastPath));
                }finally{UnityEngine.Object.DestroyImmediate(tex);}
            }catch(IOException){}
        }
        private static void Finish(string message){Message=message;until=0;EditorApplication.update-=Check;}
    }
}