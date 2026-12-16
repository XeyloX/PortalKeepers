using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    public static class Lessons
    {
        [Serializable] public class Pack
        {
            public string id,title,requires;
            public Step[] steps;
        }
        [Serializable] public class Step
        {
            public string text,target,component,kind,hint;
            public string[] alternatives;
            public bool expected;
            public Vector3 position;
            public float tolerance;
        }
        [Serializable] public class Check
        {
            public bool passed;
            public string detail;
        }
        [Serializable] public class Progress
        {
            public string id,version;
            public int index;
            public bool hint;
        }
        [Serializable] public class Book
        {
            public string selected;
            public List<Progress> items=new List<Progress>();
            public Progress For(Pack pack)
            {
                using var hash=SHA256.Create();
                string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pack))));
                var entry=items.Find(x=>x.id==pack.id && x.version==key);
                if(entry==null){entry=new Progress{id=pack.id,version=key};items.Add(entry);}
                return entry;
            }
        }
        private static readonly string Root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        private static readonly string FileName=Path.Combine(Root,"UserSettings","TutorLessons-v1.json");
        private static readonly string[] Kinds={"exists","selected","active","component","enabled","trigger","position","saved"};
        private static Pack[] packs;
        private static Book book;
        private static string problem;
        private static Vector2 scroll;
        public static Pack[] Starter() => new[]{
            new Pack{id="first-object",title="Build a checkpoint",steps=new[]{
                new Step{text="In a practice scene, create a cube and name it Checkpoint.",kind="exists",target="Checkpoint",hint="Use GameObject > 3D Object > Cube and rename the object in the Hierarchy."},
                new Step{text="Select Checkpoint in the Hierarchy.",kind="selected",target="Checkpoint",hint="Select the scene object, not a prefab asset."},
                new Step{text="Set its world position to (0, 1, 0).",kind="position",target="Checkpoint",position=Vector3.up,tolerance=.01f,hint="The Inspector shows local coordinates. Check whether a parent changes the world position."}}},
            new Pack{id="trigger-zone",title="Detect an overlap",requires="first-object",steps=new[]{
                new Step{text="Give Checkpoint a box or sphere collider.",kind="component",target="Checkpoint",component="BoxCollider",alternatives=new[]{"SphereCollider"},hint="A new cube already has a Box Collider."},
                new Step{text="Enable Is Trigger on its collider.",kind="trigger",expected=true,target="Checkpoint",component="BoxCollider",alternatives=new[]{"SphereCollider"},hint="Find the checkbox on the Collider component. A trigger detects overlaps."}}}
        };
        public static Pack[] Validate(Pack[] input)
        {
            if(input==null || input.Length==0) throw new InvalidDataException("No lessons");
            var ids=new HashSet<string>();
            foreach(var p in input){
                if(p==null || string.IsNullOrWhiteSpace(p.id) || !ids.Add(p.id) || string.IsNullOrWhiteSpace(p.title) ||
                    p.steps==null || p.steps.Length<1 || p.steps.Length>100) throw new InvalidDataException("Invalid or duplicate lesson");
                foreach(var s in p.steps)
                    if(s==null || !Kinds.Contains(s.kind) || string.IsNullOrWhiteSpace(s.text) ||
                        (s.kind!="saved" && string.IsNullOrWhiteSpace(s.target)) ||
                        (new[]{"component","trigger","enabled"}.Contains(s.kind) && string.IsNullOrWhiteSpace(s.component)) ||
                        s.tolerance<0 || float.IsNaN(s.tolerance) || float.IsInfinity(s.tolerance))
                        throw new InvalidDataException("Invalid check in "+p.id);
            }
            foreach(var p in input){
                var seen=new HashSet<string>();
                var node=p;
                while(!string.IsNullOrEmpty(node.requires)){
                    if(!seen.Add(node.id)) throw new InvalidDataException("Circular prerequisite in "+p.id);
                    node=input.FirstOrDefault(x=>x.id==node.requires)??throw new InvalidDataException("Unknown prerequisite in "+p.id);
                }
            }
            return input;
        }
        private static GameObject[] Matches(string name)
        {
            var scene=SceneManager.GetActiveScene();
            if(!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(name)) return Array.Empty<GameObject>();
            return scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true))
                .Where(t=>name.Contains("/")?AnimationUtility.CalculateTransformPath(t,null)==name:t.name==name)
                .Select(t=>t.gameObject).ToArray();
        }
        public static Check Evaluate(Step s)
        {
            Check Result(bool ok,string text)=>new Check{passed=ok,detail=ok?"Verified":text};
            if(s.kind=="saved"){
                var scene=SceneManager.GetActiveScene();
                return Result(!scene.isDirty && !string.IsNullOrEmpty(scene.path),"Save the active scene.");
            }
            var matches=Matches(s.target);
            if(matches.Length!=1) return Result(false,matches.Length==0?"No matching scene object.":"More than one match. Use a full hierarchy path.");
            var go=matches[0];
            switch(s.kind){
                case "exists": return Result(true,"");
                case "selected": return Result(Selection.activeGameObject==go,"Select "+s.target);
                case "active": return Result(go.activeInHierarchy==s.expected,"Check the object and its parents.");
                case "position": return Result(Vector3.Distance(s.position,go.transform.position)<=s.tolerance,"Current world position "+go.transform.position.ToString("F2"));
            }
            var accepted=new HashSet<string>(s.alternatives??Array.Empty<string>()){s.component};
            var found=go.GetComponents<Component>().Where(c=>c && (accepted.Contains(c.GetType().Name)||accepted.Contains(c.GetType().FullName))).ToArray();
            if(found.Length==0) return Result(false,"Missing "+string.Join(" or ",accepted));
            if(s.kind=="trigger") return Result(found.OfType<Collider>().Any(c=>c.enabled && c.isTrigger==s.expected),"Check Enabled and Is Trigger.");
            if(s.kind=="enabled") return Result(found.Any(c=>c is Behaviour b?b.enabled==s.expected:c is Collider col?col.enabled==s.expected:c is Renderer r && r.enabled==s.expected),"Check the component's enabled state.");
            return Result(s.kind=="component","Unknown check");
        }
        public static void Reload()
        {
            try{
                var folder=Path.Combine(Root,"TutorialPacks","Lessons");
                var custom=Directory.Exists(folder)?Directory.GetFiles(folder,"*.json").OrderBy(x=>x).Select(f=>JsonUtility.FromJson<Pack>(File.ReadAllText(f))).ToArray():Array.Empty<Pack>();
                packs=Validate(Starter().Concat(custom).ToArray());
                book=File.Exists(FileName)?JsonUtility.FromJson<Book>(File.ReadAllText(FileName)):new Book();
                if(book?.items==null || book.items.Any(x=>x==null)) throw new InvalidDataException("Unreadable lesson progress");
                problem=null;
            }catch(Exception e){problem=e.Message;}
        }
        private static void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string tmp=FileName+".tmp";
            File.WriteAllText(tmp,JsonUtility.ToJson(book,true));
            if(File.Exists(FileName)) File.Replace(tmp,FileName,null); else File.Move(tmp,FileName);
        }
        public static string[] Catalog()
        {
            if(packs==null && problem==null) Reload();
            if(problem!=null) throw new InvalidDataException(problem);
            return packs.Select(p=>p.id+" "+book.For(p).index+"/"+p.steps.Length).ToArray();
        }
        public static Check Inspect(string id,int index)
        {
            Catalog();
            var pack=packs.FirstOrDefault(x=>x.id==id)??throw new ArgumentException("Unknown lesson");
            if(index<0 || index>=pack.steps.Length) throw new ArgumentException("Invalid step");
            return Evaluate(pack.steps[index]);
        }
        public static void Draw()
        {
            if(packs==null && problem==null) Reload();
            if(GUILayout.Button("Reload lessons")) Reload();
            if(problem!=null){EditorGUILayout.HelpBox(problem,MessageType.Warning);return;}
            scroll=EditorGUILayout.BeginScrollView(scroll);
            try{
                int current=Math.Max(0,Array.FindIndex(packs,p=>p.id==book.selected));
                int selected=EditorGUILayout.Popup(current,packs.Select(x=>x.title).ToArray());
                if(selected!=current){book.selected=packs[selected].id;Save();}
                var pack=packs[selected];
                var pre=packs.FirstOrDefault(p=>p.id==pack.requires);
                if(pre!=null && book.For(pre).index<pre.steps.Length){
                    EditorGUILayout.HelpBox("Complete "+pre.title+" first.",MessageType.Info);return;
                }
                var progress=book.For(pack);
                progress.index=Mathf.Clamp(progress.index,0,pack.steps.Length);
                if(progress.index==pack.steps.Length){
                    GUILayout.Label("All steps verified",EditorStyles.boldLabel);
                    if(GUILayout.Button("Practice again")){progress.index=0;progress.hint=false;Save();}
                    return;
                }
                var step=pack.steps[progress.index];
                GUILayout.Label($"Step {progress.index+1} of {pack.steps.Length}",EditorStyles.boldLabel);
                GUILayout.Space(8);
                GUILayout.Label(step.text,EditorStyles.wordWrappedLabel);
                GUILayout.Space(8);
                var result=Evaluate(step);
                EditorGUILayout.HelpBox(result.detail,result.passed?MessageType.Info:MessageType.None);
                if(!string.IsNullOrEmpty(step.hint)){
                    if(progress.hint) GUILayout.Label(step.hint,EditorStyles.wordWrappedLabel);
                    else if(GUILayout.Button("Hint")){progress.hint=true;Save();}
                }
                if(step.kind!="saved" && GUILayout.Button("Highlight object")){
                    var objects=Matches(step.target);
                    if(objects.Length==1) EditorGUIUtility.PingObject(objects[0]);
                }
                using(new EditorGUILayout.HorizontalScope()){
                    using(new EditorGUI.DisabledScope(progress.index==0))
                        if(GUILayout.Button("Back")){progress.index--;progress.hint=false;Save();}
                    using(new EditorGUI.DisabledScope(!result.passed || EditorApplication.isPlayingOrWillChangePlaymode))
                        if(GUILayout.Button(progress.index==pack.steps.Length-1?"Finish":"Next")){progress.index++;progress.hint=false;Save();}
                }
            }finally{EditorGUILayout.EndScrollView();}
        }
    }
}