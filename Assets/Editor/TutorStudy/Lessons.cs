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
            public string value,property;
        }
        [Serializable] public class Check
        {
            public bool passed;
            public string detail;
        }
        [Serializable] private class LegacyStep
        {
            public string text,target,component,kind,hint;
            public string[] alternatives;
            public bool expected;
            public Vector3 position;
            public float tolerance;
        }
        [Serializable] private class LegacyPack
        {
            public string id,title,requires;
            public LegacyStep[] steps;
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
                if(entry==null && pack.steps.All(s=>LegacyKinds.Contains(s.kind) && string.IsNullOrEmpty(s.value) && string.IsNullOrEmpty(s.property))){
                    var old=new LegacyPack{id=pack.id,title=pack.title,requires=pack.requires,steps=pack.steps.Select(s=>new LegacyStep{
                        text=s.text,target=s.target,component=s.component,kind=s.kind,hint=s.hint,alternatives=s.alternatives,
                        expected=s.expected,position=s.position,tolerance=s.tolerance}).ToArray()};
                    string legacy=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(old))));
                    var previous=items.Find(x=>x.id==pack.id && x.version==legacy);
                    if(previous!=null){entry=new Progress{id=pack.id,version=key,index=previous.index,hint=previous.hint};items.Add(entry);}
                }
                if(entry==null){entry=new Progress{id=pack.id,version=key};items.Add(entry);}
                return entry;
            }
        }
        private static readonly string Root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        private static readonly string FileName=Path.Combine(Root,"UserSettings","TutorLessons-v1.json");
        private static readonly string[] LegacyKinds={"exists","selected","active","component","enabled","trigger","position","saved"};
        private static readonly string[] Kinds=LegacyKinds.Concat(new[]{"tag","layer","parent","componentAbsent","scale","rotation","prefabInstance","script","mesh","property","asset","folder","package","inputSystem","sceneOpen","scriptAsset","inputAction","inputBinding","inputComposite","reviewCheckpoint"}).ToArray();
        private static string activeFile=FileName;
        public static string ActiveDeveloper {get; private set;}="default";
        public static string ActiveDeveloperStorage => activeFile;
        private static Pack[] packs;
        private static Pack temporary;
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
                        (s.kind!="saved" && s.kind!="inputSystem" && s.kind!="reviewCheckpoint" && string.IsNullOrWhiteSpace(s.target)) ||
                        (new[]{"component","trigger","enabled","componentAbsent","script","property"}.Contains(s.kind) && string.IsNullOrWhiteSpace(s.component)) ||
                        (s.kind=="property" && string.IsNullOrWhiteSpace(s.property)) ||
                        (new[]{"tag","layer","prefabInstance","script","mesh"}.Contains(s.kind) && string.IsNullOrWhiteSpace(s.value)) ||
                        (s.kind=="property" && s.value==null) ||
                        (new[]{"inputAction","inputBinding","inputComposite"}.Contains(s.kind) && (string.IsNullOrWhiteSpace(s.property) || string.IsNullOrWhiteSpace(s.value))) ||
                        (s.kind=="inputComposite" && (s.alternatives==null || s.alternatives.Length==0 || s.alternatives.Any(x=>string.IsNullOrEmpty(x) || x.IndexOf('=')<=0))) ||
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
        private static string autoHighlightKey;
        public static void ResetAutoHighlight() { autoHighlightKey=null; }
        public static bool TryAutoHighlight(Pack pack, int index)
        {
            if(pack==null || index<0 || index>=pack.steps.Length) return false;
            if(EditorApplication.isPlayingOrWillChangePlaymode || !TutorHub.TrustedHighlightAllowed)
            {
                autoHighlightKey=null;
                return false;
            }
            var step=pack.steps[index];
            if(step==null) return false;
            UnityEngine.Object target=null;
            if(new[]{"asset","folder","scriptAsset","inputAction","inputBinding","inputComposite"}.Contains(step.kind))
                target=AssetDatabase.LoadMainAssetAtPath(step.target);
            else if(!new[]{"saved","package","inputSystem","sceneOpen","reviewCheckpoint"}.Contains(step.kind))
            {
                var objects=Matches(step.target);
                if(objects.Length==1) target=objects[0];
            }
            if(target==null) return false;
            string key=ActiveDeveloper+"|"+pack.id+"|"+index+"|"+step.kind+"|"+step.target+"|"+target.GetInstanceID();
            if(key==autoHighlightKey) return false;
            autoHighlightKey=key;
            EditorGUIUtility.PingObject(target);
            return true;
        }
        public static Func<Step,Check> OptionalInputCheck;
        public static Check Evaluate(Step s)
        {
            Check Result(bool ok,string text)=>new Check{passed=ok,detail=ok?"Verified":text};
            if(s.kind=="reviewCheckpoint") return Result(false,"External review required. Ask your tutor to inspect your work and explain your implementation before continuing.");
            if(s.kind=="inputAction" || s.kind=="inputBinding" || s.kind=="inputComposite"){
return OptionalInputCheck!=null?OptionalInputCheck(s):Result(false,"Install a supported Input System package.");
            }
            if(s.kind=="package"){
                var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name==s.target);
                return Result(package!=null && (string.IsNullOrEmpty(s.value) || package.version==s.value || package.version.StartsWith(s.value+".",StringComparison.Ordinal)),"Install the required package/version: "+s.target);
            }
            if(s.kind=="inputSystem"){
#if ENABLE_INPUT_SYSTEM
                return Result(true,"");
#else
                return Result(false,"Enable the new Input System in Player settings and restart Unity.");
#endif
            }
            if(s.kind=="sceneOpen"){
                var scene=SceneManager.GetActiveScene();
                return Result(scene.IsValid() && scene.isLoaded && scene.path==s.target && !EditorApplication.isPlayingOrWillChangePlaymode,"Open the expected scene in Edit mode.");
            }
            if(s.kind=="asset" || s.kind=="folder" || s.kind=="scriptAsset"){
                var path=s.target;
                if(string.IsNullOrEmpty(path) || !path.StartsWith("Assets/",StringComparison.Ordinal) || path.Split('/').Any(p=>p==".." || p=="."))
                    return Result(false,"Use a project-relative Assets/ path.");
                if(s.kind=="scriptAsset"){
                    var script=AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                    var type=script?script.GetClass():null;
                    return Result(type!=null && (string.IsNullOrEmpty(s.value) || type.Name==s.value || type.FullName==s.value),"Missing or uncompiled script.");
                }
                return Result(s.kind=="folder"?AssetDatabase.IsValidFolder(path):AssetDatabase.LoadMainAssetAtPath(path)!=null,"Missing asset or folder.");
            }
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
                case "scale": return Result(Vector3.Distance(s.position,go.transform.localScale)<=s.tolerance,"Check local scale.");
                case "rotation": return Result(Quaternion.Angle(Quaternion.Euler(s.position),go.transform.localRotation)<=s.tolerance,"Check local rotation.");
                case "tag": return Result(go.tag==s.value,"Check tag.");
                case "layer": return Result(LayerMask.LayerToName(go.layer)==s.value,"Check layer.");
                case "parent":
                    var parents=Matches(s.value);
                    return Result(string.IsNullOrEmpty(s.value)?go.transform.parent==null:parents.Length==1 && go.transform.parent==parents[0].transform,"Check parent.");
                case "prefabInstance": return Result(PrefabUtility.IsPartOfPrefabInstance(go) && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go)==s.value,"Check prefab source.");
                case "mesh":
                    var mesh=go.GetComponent<MeshFilter>()?.sharedMesh;
                    return Result(mesh!=null && mesh.name==s.value,"Check mesh.");
            }
            var accepted=new HashSet<string>(s.alternatives??Array.Empty<string>()){s.component};
            var found=go.GetComponents<Component>().Where(c=>c && (accepted.Contains(c.GetType().Name)||accepted.Contains(c.GetType().FullName))).ToArray();
            if(s.kind=="componentAbsent") return Result(found.Length==0,"Remove the specified component.");
            if(found.Length==0) return Result(false,"Missing "+string.Join(" or ",accepted));
            if(s.kind=="script") return Result(!string.IsNullOrWhiteSpace(s.value) && found.OfType<MonoBehaviour>().Any(b=>AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(b))==s.value),"Check attached script.");
            if(s.kind=="property"){
                if(found.Length!=1) return Result(false,"Select an unambiguous component type.");
                if(string.IsNullOrWhiteSpace(s.property)) return Result(false,"Specify a serialized property.");
                using var serialized=new SerializedObject(found[0]);
                var p=serialized.FindProperty(s.property);
                if(p==null) return Result(false,"Missing serialized property.");
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                bool ok=false;
                switch(p.propertyType){
                    case SerializedPropertyType.Boolean: ok=bool.TryParse(s.value,out var b) && p.boolValue==b; break;
                    case SerializedPropertyType.Integer: ok=long.TryParse(s.value,System.Globalization.NumberStyles.Integer,culture,out var n) && p.longValue==n; break;
                    case SerializedPropertyType.Float: ok=double.TryParse(s.value,System.Globalization.NumberStyles.Float,culture,out var f) && Math.Abs(p.doubleValue-f)<=s.tolerance; break;
                    case SerializedPropertyType.String: ok=p.stringValue==s.value; break;
                    case SerializedPropertyType.Vector3: ok=Vector3.Distance(p.vector3Value,s.position)<=s.tolerance; break;
                    case SerializedPropertyType.Vector2: ok=Vector2.Distance(p.vector2Value,new Vector2(s.position.x,s.position.y))<=s.tolerance; break;
                    case SerializedPropertyType.Enum: ok=p.enumValueIndex>=0 && p.enumValueIndex<p.enumNames.Length && p.enumNames[p.enumValueIndex]==s.value; break;
                    case SerializedPropertyType.ObjectReference:
                        var reference=p.objectReferenceValue;
                        var targets=Matches(s.value);
                        ok=s.value=="null"?reference==null && p.objectReferenceInstanceIDValue==0:
                            reference!=null && (s.value!=null && s.value.StartsWith("Assets/",StringComparison.Ordinal)?AssetDatabase.GetAssetPath(reference)==s.value:
                            targets.Length==1 && (reference==targets[0] || reference is Component c && c.gameObject==targets[0]));
                        break;
                }
                return Result(ok,"Check serialized property "+s.property+".");
            }
            if(s.kind=="trigger") return Result(found.OfType<Collider>().Any(c=>c.enabled && c.isTrigger==s.expected),"Check Enabled and Is Trigger.");
            if(s.kind=="enabled") return Result(found.Any(c=>c is Behaviour b?b.enabled==s.expected:c is Collider col?col.enabled==s.expected:c is Renderer r && r.enabled==s.expected),"Check the component's enabled state.");
            return Result(s.kind=="component","Unknown check");
        }
        public static void Reload()
        {
            temporary=null;
            try{
                var folder=Path.Combine(Root,"TutorialPacks","Lessons");
                var custom=Directory.Exists(folder)?Directory.GetFiles(folder,"*.json").OrderBy(x=>x).Select(f=>JsonUtility.FromJson<Pack>(File.ReadAllText(f))).ToArray():Array.Empty<Pack>();
                packs=Validate(Starter().Concat(custom).ToArray());
                book=ProgressStore.Load<Book>(activeFile,ProgressStore.ValidBook);
                if(book?.items==null || book.items.Any(x=>x==null)) throw new InvalidDataException("Unreadable lesson progress");
                problem=null;
            }catch(Exception e){problem=e.Message;}
        }
        private static void Save()
        {
            ProgressStore.Save(activeFile,book,ProgressStore.ValidBook);
        }
        public static string[] Catalog()
        {
            if(packs==null && problem==null) Reload();
            if(problem!=null) throw new InvalidDataException(problem);
            return packs.Select(p=>p.id+" "+book.For(p).index+"/"+p.steps.Length).ToArray();
        }
        public static void UseDeveloper(string developer)
        {
            string id=(developer??"").Trim();
            string target;
            if(id.Length==0){
                id="default"; target=FileName;
            }else{
                if(id.Length>64 || !id.All(c=>char.IsLetterOrDigit(c)||c=='.'||c=='_'||c=='-'||c=='@'))
                    throw new ArgumentException("Developer id must be 1-64 portable characters.");
                using var hash=SHA256.Create();
                string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes("tutor-developer:"+id))).Replace("-","").Substring(0,16).ToLowerInvariant();
                target=Path.Combine(Root,"UserSettings","TutorTeaching-Profiles","TutorLessons-"+key+".json");
            }
            if(ActiveDeveloper==id && activeFile==target) return;
            ActiveDeveloper=id; activeFile=target;
            temporary=null; packs=null; book=null; problem=null;
            autoHighlightKey=null;
            Reload();
        }
        public static Pack FindPack(string id)
        {
            Catalog();
            var pack=(temporary!=null && temporary.id==id?temporary:null) ?? packs.FirstOrDefault(p=>p.id==id);
            return pack ?? throw new ArgumentException("Unknown lesson");
        }
        public static Progress ProgressFor(Pack pack)=>book.For(pack);
        public static bool PrerequisitePending(Pack pack)
        {
            if(string.IsNullOrEmpty(pack.requires)) return false;
            var previous=packs.FirstOrDefault(p=>p.id==pack.requires);
            return previous!=null && book.For(previous).index<previous.steps.Length;
        }
        public static int ProgressEntryCount()=>book?.items?.Count??0;
        public static bool TemporaryActive => temporary!=null;
        public static string SetTemporary(Pack pack)
        {
            Catalog();
            if(pack==null || string.IsNullOrWhiteSpace(pack.id)) throw new ArgumentException("Temporary lesson is required.");
            Validate(packs.Concat(new[]{pack}).ToArray());
            temporary=pack;
            return pack.id;
        }
        public static void ClearTemporary(){temporary=null;}
        public static string Select(string id)
        {
            Catalog();
            var pack=packs.FirstOrDefault(p=>p.id==id) ?? throw new ArgumentException("Unknown lesson");
            book.selected=pack.id;
            Save();
            return pack.id;
        }
        public sealed class CurrentLesson
        {
            public string[] items;
            public string detail;
        }
        public static CurrentLesson Current()
        {
            Catalog();
            if(packs==null || packs.Length==0) throw new InvalidDataException("No lessons available");
            Pack pack=null;
            if(!string.IsNullOrEmpty(book.selected)) pack=packs.FirstOrDefault(p=>p.id==book.selected);
            if(pack==null) pack=packs.FirstOrDefault(p=>book.For(p).index<p.steps.Length)??packs[0];
            var progress=book.For(pack);
            int total=pack.steps.Length;
            int index=Mathf.Clamp(progress.index,0,total);
            bool complete=index>=total;
            var previous=packs.FirstOrDefault(p=>p.id==pack.requires);
            bool previousPending=previous!=null && book.For(previous).index<previous.steps.Length;
            var items=new List<string>{
                "id="+pack.id,
                "title="+pack.title,
                "selected="+(book.selected==pack.id?"true":"false"),
                "index="+index,
                "total="+total,
                "complete="+(complete?"true":"false"),
                "prerequisite="+(string.IsNullOrEmpty(pack.requires)?"none":pack.requires+(previousPending?" (incomplete)":" (complete)"))
            };
            if(!complete){
                var step=pack.steps[index];
                items.Add("step="+step.text);
                items.Add("kind="+step.kind);
                if(!string.IsNullOrWhiteSpace(step.target)) items.Add("target="+step.target);
                items.Add("verify=action check with lesson="+pack.id+" index="+index);
                items.Add("hintAvailable="+(!string.IsNullOrWhiteSpace(step.hint)?"true":"false"));
                items.Add("hintRevealed="+(progress.hint?"true":"false"));
                if(progress.hint && !string.IsNullOrWhiteSpace(step.hint)) items.Add("hint="+step.hint);
            }
            string detail="Lesson "+pack.id+" ("+pack.title+"): "+(complete?"complete":"step "+(index+1)+" of "+total);
            if(previousPending) detail+="; prerequisite "+previous.id+" is incomplete";
            return new CurrentLesson{items=items.ToArray(),detail=detail};
        }
        public static Check Inspect(string id,int index)
        {
            Catalog();
            var pack=(temporary!=null && temporary.id==id?temporary:null) ??
                packs.FirstOrDefault(x=>x.id==id) ?? throw new ArgumentException("Unknown lesson");
            if(index<0 || index>=pack.steps.Length) throw new ArgumentException("Invalid step");
            return Evaluate(pack.steps[index]);
        }
        public static void Draw()
        {
            if(!string.IsNullOrEmpty(ProgressStore.Notice)) EditorGUILayout.HelpBox(ProgressStore.Notice,MessageType.Info);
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
                    GUILayout.Label(pack.steps.Any(s=>s.kind=="reviewCheckpoint")?"All steps completed (includes learner-confirmed reviews)":"All steps verified",EditorStyles.boldLabel);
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
                var expectedActual=TutorLearningPanel.Describe(step,result);
                GUILayout.Label(expectedActual[0],EditorStyles.wordWrappedLabel);
                GUILayout.Label(expectedActual[1],EditorStyles.wordWrappedLabel);
                TryAutoHighlight(pack,progress.index);
                if(!string.IsNullOrEmpty(step.hint)){
                    if(progress.hint) GUILayout.Label(step.hint,EditorStyles.wordWrappedLabel);
                    else if(GUILayout.Button("Hint")){progress.hint=true;Save();}
                }
                if(new[]{"asset","folder","scriptAsset","inputAction","inputBinding","inputComposite"}.Contains(step.kind)){
                    if(GUILayout.Button("Highlight asset")){
                        var asset=AssetDatabase.LoadMainAssetAtPath(step.target);
                        if(asset) EditorGUIUtility.PingObject(asset);
                    }
                }
                else if(!new[]{"saved","package","inputSystem","sceneOpen","reviewCheckpoint"}.Contains(step.kind) && GUILayout.Button("Highlight object")){
                    var objects=Matches(step.target);
                    if(objects.Length==1) EditorGUIUtility.PingObject(objects[0]);
                }
                using(new EditorGUILayout.HorizontalScope()){
                    using(new EditorGUI.DisabledScope(progress.index==0))
                        if(GUILayout.Button("Back")){progress.index--;progress.hint=false;Save();}
                    using(new EditorGUI.DisabledScope(!result.passed || EditorApplication.isPlayingOrWillChangePlaymode))
                        if(GUILayout.Button(progress.index==pack.steps.Length-1?"Finish":"Next")){progress.index++;progress.hint=false;Save();}
                }
                if(step.kind=="reviewCheckpoint" && !EditorApplication.isPlayingOrWillChangePlaymode && GUILayout.Button("Confirm external review completed")){
                    if(EditorUtility.DisplayDialog("External review","Confirm that your tutor reviewed your work. This is a learner attestation, not automated verification.","Confirm","Cancel")){
                        progress.index++;progress.hint=false;Save();
                    }
                }
            }finally{EditorGUILayout.EndScrollView();}
        }
    }
}
