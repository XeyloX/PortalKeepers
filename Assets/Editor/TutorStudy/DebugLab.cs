using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // The simulation owns all state. Running another experiment starts from scratch.
    public static class Experiments
    {
        public static readonly string[] Titles={"Frame-rate dependent motion","Pressure plate flicker","Jump before landing"};
        public static readonly string[] Goals={
            "A runner travels at 6 metres per second. Compare one second at three different frame rates.",
            "Two visitors enter a plate. Its door must stay open until both have left. Repeated messages can arrive.",
            "Accept a jump up to 100 ms before landing. Consume it once. Old requests must expire."};
        public static readonly string[][] Strategies={
            new[]{"Add speed every frame","Multiply speed by the frame duration","Use a fixed 1/60 second every frame"},
            new[]{"Open on enter, close on exit","Count enter and exit messages","Track the unique visitors still present"},
            new[]{"Check the key only on landing","Remember the press until the next landing","Check its age on landing, then clear it"}};
        public static readonly string[][] Tips={
            new[]{"Which unit describes the value added to position?","Multiply metres per second by seconds per frame."},
            new[]{"Look at the second exit from visitor A.","Membership handles a duplicate exit without removing visitor B."},
            new[]{"A press can occur between two physics steps.","Store the request time. Check the time elapsed and consume it after use."}};
        public struct Row {public string text;public bool pass;}
        public static Row[] Run(int task,int strategy)
        {
            if(task<0 || task>=Titles.Length || strategy<0 || strategy>=Strategies[task].Length)
                throw new ArgumentOutOfRangeException();
            var log=new List<Row>();
            if(task==0){
                foreach(int fps in new[]{30,60,144}){
                    float distance=0;
                    for(int frame=0;frame<fps;frame++) distance+=6f*(strategy==0?1f:strategy==1?1f/fps:1f/60);
                    log.Add(new Row{text=$"{fps} FPS    {distance:F2} m    expected 6 m",pass=Math.Abs(distance-6)<.001f});
                }
            }else if(task==1){
                var visitors=new HashSet<char>();
                int count=0;
                foreach(var e in new[]{("+A",true),("+B",true),("-A",true),("-A",true),("-B",false)}){
                    bool enter=e.Item1[0]=='+';
                    if(enter) visitors.Add(e.Item1[1]); else visitors.Remove(e.Item1[1]);
                    count+=enter?1:-1;
                    bool open=strategy==0?enter:strategy==1?count>0:visitors.Count>0;
                    log.Add(new Row{text=e.Item1+"    open "+open+"    expected "+e.Item2,pass=open==e.Item2});
                }
            }else{
                int? press=null;
                foreach(var e in new[]{(10,true,false),(90,false,true),(95,false,false),(200,true,false),
                    (310,false,false),(400,true,false),(500,false,true)}){
                    if(e.Item2) press=e.Item1;
                    bool jump=!e.Item2 && press.HasValue && (strategy==0?press.Value==e.Item1:strategy==1 || e.Item1-press.Value<=100);
                    if(jump) press=null;
                    log.Add(new Row{text=e.Item1+" ms    "+(e.Item2?"press":"grounded")+"    jump "+jump+"    expected "+e.Item3,pass=jump==e.Item3});
                }
            }
            return log.ToArray();
        }
    }

    public static class ScriptCoach
    {
        public sealed class Hint
        {
            public int line;
            public string question,reason,experiment;
        }

        // Heuristics, deliberately scoped to selected source. Ignore comments and
        // string/character literals so teaching examples don't trigger suggestions.
        internal static string Code(string src)
        {
            var chars=src.ToCharArray();
            int i=0;
            void Blank(){if(chars[i]!='\n') chars[i]=' ';i++;}
            while(i<src.Length){
                char ch=src[i], next=i+1<src.Length?src[i+1]:'\0';
                if(ch=='/' && next=='/'){while(i<src.Length && src[i]!='\n') Blank();}
                else if(ch=='/' && next=='*'){
                    Blank(); Blank();
                    while(i<src.Length){
                        if(src[i]=='*' && i+1<src.Length && src[i+1]=='/'){Blank();Blank();break;}
                        Blank();
                    }
                }else if(ch=='"' || ch=='\''){
                    bool verbatim=i>0 && src[i-1]=='@';
                    Blank();
                    while(i<src.Length){
                        char c=src[i]; Blank();
                        if(c=='\\' && !verbatim && i<src.Length){Blank();continue;}
                        if(c!=ch) continue;
                        if(verbatim && i<src.Length && src[i]==ch){Blank();continue;}
                        break;
                    }
                }else i++;
            }
            return new string(chars);
        }

        public static Hint[] Inspect(string src)
        {
            if(src==null || src.Length>262144) throw new ArgumentException("Select a script under 256K characters.");
            var rows=Code(src).Split('\n');
            var found=new List<Hint>();
            int depth=0, methodDepth=-1;
            string method="";
            for(int n=0;n<rows.Length && found.Count<30;n++){
                string row=rows[n];
                var entry=Regex.Match(row,@"\bvoid\s+(Update|LateUpdate|FixedUpdate|OnTriggerEnter|OnTriggerExit|OnTriggerStay|OnCollisionEnter)\s*\(");
                if(entry.Success){method=entry.Groups[1].Value;methodDepth=depth;}
                void Add(string q,string why,string check)=>found.Add(new Hint{line=n+1,question=q,reason=why,experiment=check});
                if(Regex.IsMatch(row,@"\bif\s*\(\s*[\w.]+\s*=(?!=)\s*(true|false)\s*\)"))
                    Add("Does this condition read or change state?","A single equals sign assigns the value.","Inspect the flag before and after evaluating the condition.");
                if(Regex.IsMatch(row,@"\bif\s*\((?:[^;{}()]|\([^;{}()]*\))*\)\s*;"))
                    Add("Which statement does this condition guard?","A trailing semicolon can form an empty body.","Check what runs when the condition is false.");
                if(Regex.IsMatch(row,@"\b(Time\.(?:deltaTime|fixedDeltaTime))\s*\*\s*\1\b"))
                    Add("How many time factors enter this expression?","Applying the frame duration twice can change travel speed.","Compare one second of motion at 30 and 60 FPS.");
                if(method=="FixedUpdate" && Regex.IsMatch(row,@"\b(GetKeyDown|GetButtonDown|wasPressedThisFrame|WasPressedThisFrame)\b"))
                    Add("Can the input edge occur between physics steps?","Input and simulation may run on different clocks.","Check input update mode and try buffering a single press.");
                if((method=="Update" || method=="LateUpdate") && Regex.IsMatch(row,@"\b(position|localPosition)\s*[+-]=") &&
                   !row.Contains("deltaTime") && row.Contains(";"))
                    Add("Is this a speed or an already scaled displacement?","Applying speed per rendered frame can make travel depend on FPS.","Trace the units back to the value's source before adding a time factor.");
                if(method=="OnTriggerStay" && Regex.IsMatch(row,@"\+\+|\+=|\bAdd\s*\("))
                    Add("Should staying inside trigger another reward?","Stay callbacks can repeat every physics step.","Stand still inside the zone and count state changes.");
                if((method=="Update" || method=="LateUpdate" || method=="FixedUpdate") &&
                   Regex.IsMatch(row,@"\b(FindFirstObjectByType|FindAnyObjectByType|FindObjectsByType|GameObject\.Find)\b"))
                    Add("Does the target change on every tick?","Repeated scene searches can add work to each frame.","Measure the cost and consider caching a stable reference.");
                depth+=row.Count(c=>c=='{')-row.Count(c=>c=='}');
                if(methodDepth>=0 && depth<=methodDepth && (row.Contains("}") || row.Contains("=>") || row.Contains(";"))){
                    method=""; methodDepth=-1;
                }
            }
            return found.Take(30).ToArray();
        }
    }

    public sealed class DebugLab : EditorWindow
    {
        private int page,task,choice,tips;
        private Experiments.Row[] results;
        private Vector2 scroll;
        private readonly List<(MonoScript file,ScriptCoach.Hint hint,int level)> notes=new List<(MonoScript,ScriptCoach.Hint,int)>();
        private string report;
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Debug Lab")]
        private static void Open()=>GetWindow<DebugLab>("Debug Lab");
        private void Scan()
        {
            notes.Clear();
            var scripts=Selection.objects.OfType<MonoScript>().Concat(Selection.gameObjects
                .SelectMany(g=>g.GetComponents<MonoBehaviour>()).Where(b=>b).Select(MonoScript.FromMonoBehaviour))
                .Where(s=>s && AssetDatabase.GetAssetPath(s).StartsWith("Assets/",StringComparison.Ordinal))
                .Distinct().Take(12).ToArray();
            int skipped=0;
            foreach(var s in scripts){
                if(s.text.Length>262144){skipped++;continue;}
                foreach(var hint in ScriptCoach.Inspect(s.text)) notes.Add((s,hint,0));
            }
            report=scripts.Length==0?"Select a project script or an object with scripts.":
                $"Checked {scripts.Length-skipped} scripts. {notes.Count} questions. Skipped {skipped} large files.";
        }
        private void OnGUI()
        {
            page=GUILayout.Toolbar(page,new[]{"Experiments","Script questions"});
            scroll=EditorGUILayout.BeginScrollView(scroll);
            try{
                if(page==1){
                    GUILayout.Label("Review up to 12 selected project scripts or attached behaviours. These pattern checks can miss issues and flag valid code.",EditorStyles.wordWrappedLabel);
                    if(GUILayout.Button("Read selected scripts")) Scan();
                    if(report!=null) GUILayout.Label(report,EditorStyles.wordWrappedLabel);
                    for(int i=0;i<notes.Count;i++){
                        var (file,h,level)=notes[i];
                        if(!file) continue;
                        GUILayout.Space(10);
                        if(GUILayout.Button(file.name+"   line "+h.line,EditorStyles.linkLabel)) AssetDatabase.OpenAsset(file,h.line);
                        GUILayout.Label(h.question,EditorStyles.wordWrappedLabel);
                        if(level>0) EditorGUILayout.HelpBox(h.reason,MessageType.Info);
                        if(level>1) EditorGUILayout.HelpBox(h.experiment,MessageType.None);
                        if(level<2 && GUILayout.Button(level==0?"Explain":"Suggest a test")) notes[i]=(file,h,level+1);
                    }
                    return;
                }
                int next=EditorGUILayout.Popup(task,Experiments.Titles);
                if(next!=task || GUILayout.Button("Reset experiment")){task=next;choice=tips=0;results=null;}
                GUILayout.Label(Experiments.Goals[task],EditorStyles.wordWrappedLabel);
                int selected=GUILayout.SelectionGrid(choice,Experiments.Strategies[task],1);
                if(selected!=choice){choice=selected;results=null;}
                if(GUILayout.Button("Run simulation")) results=Experiments.Run(task,choice);
                if(results!=null){
                    foreach(var row in results) GUILayout.Label((row.pass?"Pass   ":"Fail   ")+row.text,EditorStyles.wordWrappedLabel);
                    bool pass=results.All(r=>r.pass);
                    EditorGUILayout.HelpBox(pass?"All checks passed. Explain why this approach works.":"Find the first row where the outcome differs.",pass?MessageType.Info:MessageType.Warning);
                }
                for(int i=0;i<tips;i++) EditorGUILayout.HelpBox(Experiments.Tips[task][i],MessageType.None);
                if(tips<2 && GUILayout.Button("Reveal a hint")) tips++;
            }finally{EditorGUILayout.EndScrollView();}
        }
    }
}