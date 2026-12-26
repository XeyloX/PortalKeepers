using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    public sealed class LessonBuilder : EditorWindow
    {
        private static readonly string[] kinds={"exists","selected","active","position","component","enabled","trigger","saved","tag","layer","parent","scale","rotation","prefabInstance","script","mesh"};
        [SerializeField] private string lessonId="",titleText="",instruction="",hint="",requires="";
        [SerializeField] private int kind;
        [SerializeField] private List<Lessons.Step> steps=new List<Lessons.Step>();
        private Component component;
        private Vector2 scroll;
        private string message;

        [MenuItem("Tools/Unity Tutor/Advanced Tools/Lesson Builder")]
        private static void Open()=>GetWindow<LessonBuilder>("Lesson Builder");

        public static Lessons.Step Capture(GameObject target,Component field,string type,string text,string clue)
        {
            if(!kinds.Contains(type) || string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Choose a check and enter an instruction.");
            var s=new Lessons.Step{kind=type,text=text.Trim(),hint=clue,tolerance=.01f};
            if(type=="saved") return s;
            if(!target || target.scene!=SceneManager.GetActiveScene()) throw new ArgumentException("Select an object in the active scene.");
            s.target=AnimationUtility.CalculateTransformPath(target.transform,null);
            if(type=="position") s.position=target.transform.position;
            if(type=="scale") s.position=target.transform.localScale;
            if(type=="rotation") s.position=target.transform.localEulerAngles;
            if(type=="tag") s.value=target.tag;
            if(type=="layer") s.value=LayerMask.LayerToName(target.layer);
            if(type=="parent") s.value=target.transform.parent?AnimationUtility.CalculateTransformPath(target.transform.parent,null):"";
            if(type=="prefabInstance") s.value=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target);
            if(type=="mesh") s.value=target.GetComponent<MeshFilter>()?.sharedMesh?.name;
            if(type=="script"){
                if(!(field is MonoBehaviour behaviour) || field.gameObject!=target) throw new ArgumentException("Choose a script on the selected object.");
                s.component=field.GetType().FullName;
                s.value=AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(behaviour));
            }
            if(type=="active") s.expected=target.activeInHierarchy;
            if(type=="component" || type=="enabled" || type=="trigger"){
                if(!field || field.gameObject!=target) throw new ArgumentException("Choose a component on the selected object.");
                s.component=field.GetType().FullName;
                if(type=="trigger"){
                    if(!(field is Collider c) || !c.enabled) throw new ArgumentException("Choose an enabled 3D collider.");
                    s.expected=c.isTrigger;
                }
                if(type=="enabled") s.expected=field is Behaviour b?b.enabled:field is Renderer r?r.enabled:
                    field is Collider col?col.enabled:throw new ArgumentException("Choose a behaviour, renderer or collider.");
            }
            if(!Lessons.Evaluate(s).passed) throw new ArgumentException("Could not verify this check. Use unique hierarchy names.");
            return s;
        }

        public static string Serialize(Lessons.Pack pack,Lessons.Pack[] existing)
        {
            if(pack==null || !Regex.IsMatch(pack.id??"",@"\A[a-z][a-z0-9-]{0,47}\z"))
                throw new ArgumentException("Use a lowercase ID starting with a letter, up to 48 letters, digits or hyphens.");
            Lessons.Validate(existing.Concat(new[]{pack}).ToArray());
            return JsonUtility.ToJson(pack,true);
        }
        private void Save()
        {
            var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../TutorialPacks/Lessons"));
            var existing=Lessons.Starter().ToList();
            if(Directory.Exists(folder)) foreach(var file in Directory.GetFiles(folder,"*.json"))
                existing.Add(JsonUtility.FromJson<Lessons.Pack>(File.ReadAllText(file)));
            var pack=new Lessons.Pack{id=lessonId,title=titleText,requires=requires,steps=steps.ToArray()};
            var json=Serialize(pack,existing.ToArray());
            Directory.CreateDirectory(folder);
            var dest=Path.Combine(folder,"lesson-"+lessonId+".json");
            if(File.Exists(dest)) throw new IOException("That file exists. Choose a different ID.");
            var tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            try{File.WriteAllText(tmp,json);File.Move(tmp,dest);}
            finally{if(File.Exists(tmp)) File.Delete(tmp);}
            Lessons.Reload();
            message="Saved "+Path.GetFileName(dest)+". Open Guided Lessons to practice.";
        }
        private void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            try{
                lessonId=EditorGUILayout.TextField("Lesson ID",lessonId);
                titleText=EditorGUILayout.TextField("Title",titleText);
                requires=EditorGUILayout.TextField("Prerequisite ID",requires);
                GUILayout.Label("Set up the expected state in a practice scene, select the target and capture one check at a time.",EditorStyles.wordWrappedLabel);
                kind=EditorGUILayout.Popup("Check",kind,kinds);
                if(new[]{"component","enabled","trigger","script"}.Contains(kinds[kind])) component=(Component)EditorGUILayout.ObjectField("Component",component,typeof(Component),true);
                GUILayout.Label("Instruction");
                instruction=EditorGUILayout.TextArea(instruction,GUILayout.MinHeight(42));
                hint=EditorGUILayout.TextField("Optional hint",hint);
                using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode)){
                    if(GUILayout.Button("Capture expected state")){
                        steps.Add(Capture(Selection.activeGameObject,component,kinds[kind],instruction,hint));
                        instruction=hint="";message=null;
                    }
                    for(int i=0;i<steps.Count;i++){
                        var s=steps[i];
                        GUILayout.Label($"{i+1}. {s.text}  ({s.kind} {s.target})",EditorStyles.wordWrappedLabel);
                        using(new EditorGUILayout.HorizontalScope()){
                            if(i>0 && GUILayout.Button("Move up")){var prev=steps[i-1];steps[i-1]=s;steps[i]=prev;}
                            if(GUILayout.Button("Remove")){steps.RemoveAt(i);break;}
                        }
                    }
                    if(GUILayout.Button("Validate and save new lesson")) Save();
                }
            }catch(Exception e) when(e is IOException || e is ArgumentException || e is InvalidDataException || e is UnauthorizedAccessException){message=e.Message;}
            finally{EditorGUILayout.EndScrollView();}
            if(!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message,MessageType.Info);
        }
    }
}
