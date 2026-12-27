using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Review Inspector wiring and simple component lookups. A dependency is
    // a question to investigate, not proof an optional field is required.
    public static class Wiring
    {
        public class Finding
        {
            public MonoBehaviour owner;
            public MonoScript script;
            public int line;
            public string detail,exercise;
            public bool Concern=>!string.IsNullOrEmpty(exercise);
        }
        public static IEnumerable<(int line,string field,string type)> Lookups(string source)
        {
            var rows=ScriptCoach.Code(source).Split('\n');
            for(int i=0;i<rows.Length;i++)
                foreach(Match m in Regex.Matches(rows[i],@"(?<![\w.])(?:(\w+)\s*\.\s*)?GetComponent\s*<\s*([\w.]+)\s*>\s*\(\s*\)"))
                    yield return (i+1,m.Groups[1].Value,m.Groups[2].Value);
        }
        public static bool Matches(Type type,string expected)
        {
            if(type==null) return false;
            if(type.GetInterfaces().Any(t=>t.Name==expected || t.FullName==expected)) return true;
            for(var current=type;current!=null;current=current.BaseType)
                if(current.Name==expected || current.FullName==expected) return true;
            return false;
        }
        public static Finding[] Inspect(GameObject selected=null)
        {
            var scene=SceneManager.GetActiveScene();
            if(!selected && (!scene.IsValid() || !scene.isLoaded)) return Array.Empty<Finding>();
            var roots=selected?new[]{selected}:scene.GetRootGameObjects();
            var notes=new List<Finding>();
            var cache=new Dictionary<MonoScript,string>();
            int scripts=0;
            foreach(var root in roots)
            foreach(var owner in root.GetComponentsInChildren<MonoBehaviour>(true)){
                if(!owner) continue;
                var script=MonoScript.FromMonoBehaviour(owner);
                if(!script || !AssetDatabase.GetAssetPath(script).StartsWith("Assets/",StringComparison.Ordinal)) continue;
                string prefix=AnimationUtility.CalculateTransformPath(owner.transform,null)+" · "+owner.GetType().Name+" · ";
                void Add(string detail,string task=null,int line=0)=>notes.Add(new Finding{owner=owner,script=script,line=line,detail=prefix+detail,exercise=task});
                if(++scripts>150 || notes.Count>=350){Add("Scan limit reached. Select a smaller branch.");return notes.ToArray();}
                if(!cache.TryGetValue(script,out string src)) cache[script]=src=script.text;
                var links=new Dictionary<string,GameObject>();
                using(var data=new SerializedObject(owner)){
                    var prop=data.GetIterator();
                    int budget=512;
                    while(budget-->0 && prop.NextVisible(true)){
                        if(prop.propertyType!=SerializedPropertyType.ObjectReference || prop.propertyPath=="m_Script") continue;
                        var obj=prop.objectReferenceValue;
                        if(!obj){
                            bool broken=TutorIdentity.IsMissingObjectReference(prop);
                            Add(prop.propertyPath+(broken?" has a missing reference":" is unassigned"),
                                "Find where this field is first read. Is it optional, assigned at runtime, or expected from the Inspector?");
                            continue;
                        }
                        var go=obj as GameObject;
                        if(obj is Component comp) go=comp.gameObject;
                        if(!go) continue;
                        if(prop.depth==0) links[prop.name]=go;
                        Add(prop.propertyPath+" → "+go.name+" ("+obj.GetType().Name+")");
                        if(owner.isActiveAndEnabled && obj is Behaviour b && !b.isActiveAndEnabled)
                            Add(prop.propertyPath+" points to an inactive behaviour",
                                "Check which object enables the dependency and when its first Update should run.");
                    }
                    if(budget<0) Add("Large serialized object. Only the first 512 properties were inspected.");
                }
                if(src.Length>262144){Add("Source too large for lookup checks.");continue;}
                foreach(var call in Lookups(src)){
                    GameObject target=owner.gameObject;
                    if(call.field!="" && call.field!="this" && call.field!="gameObject" && call.field!="transform" &&
                        !links.TryGetValue(call.field,out target)) continue;
                    bool found=target.GetComponents<Component>().Any(c=>c && Matches(c.GetType(),call.type));
                    if(!found) Add($"line {call.line} looks for {call.type} on {target.name}",
                        "Check the target, a null guard and components added at runtime before changing anything.",call.line);
                }
            }
            return notes.OrderByDescending(x=>x.Concern).Take(350).ToArray();
        }
    }

    public sealed class WiringWindow : EditorWindow
    {
        private Wiring.Finding[] notes;
        private Vector2 scroll;
        private bool concerns;
        private readonly HashSet<int> revealed=new HashSet<int>();
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Script Connections")]
        private static void Open()=>GetWindow<WiringWindow>("Script Connections");
        private void Scan(GameObject root){notes=Wiring.Inspect(root);revealed.Clear();scroll=Vector2.zero;}
        private void OnGUI()
        {
            GUILayout.Label("Review scene references and simple GetComponent calls. Optional fields, local aliases and runtime setup need human review.",EditorStyles.wordWrappedLabel);
            using(new EditorGUI.DisabledScope(!Selection.activeGameObject || !Selection.activeGameObject.scene.isLoaded))
                if(GUILayout.Button("Inspect selection and children")) Scan(Selection.activeGameObject);
            if(GUILayout.Button("Inspect active scene")) Scan(null);
            if(notes==null) return;
            concerns=GUILayout.Toggle(concerns,"Only show review questions");
            GUILayout.Label($"{notes.Length} observations · {notes.Count(n=>n.Concern)} questions");
            scroll=EditorGUILayout.BeginScrollView(scroll);
            try{
                for(int i=0;i<notes.Length;i++){
                    var n=notes[i];
                    if(concerns && !n.Concern) continue;
                    GUILayout.Space(6);
                    GUILayout.Label(n.detail,EditorStyles.wordWrappedLabel);
                    using(new EditorGUILayout.HorizontalScope()){
                        if(n.owner && GUILayout.Button("Locate")) EditorGUIUtility.PingObject(n.owner.gameObject);
                        if(n.script && GUILayout.Button("Source")) AssetDatabase.OpenAsset(n.script,Math.Max(1,n.line));
                        if(n.Concern && GUILayout.Button("Exercise")) revealed.Add(i);
                    }
                    if(revealed.Contains(i)) EditorGUILayout.HelpBox(n.exercise,MessageType.Info);
                }
            }finally{EditorGUILayout.EndScrollView();}
        }
    }
}