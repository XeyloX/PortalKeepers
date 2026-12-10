using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Cinemachine;

public class TutorChecklistRegression
{
    const BindingFlags F=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type TypeOf(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name)).First(t=>t!=null);
    static Type Queue=>TypeOf("UnityTutorQueue");
    static Type Highlights=>TypeOf("UnityTutorHighlights");
    static Type Step=>TypeOf("UnityTutorTools+Step");
    static object Call(Type t,string name,params object[] args)=>t.GetMethod(name,F).Invoke(null,args);
    static void Set(object x,string field,object value)=>x.GetType().GetField(field,F).SetValue(x,value);
    static T Get<T>(object x,string field)=>(T)x.GetType().GetField(field,F).GetValue(x);
    static object Check(string kind,string target,string property=null,string expected=null,string component=null,Vector3 vector=default)
    {
        var c=Activator.CreateInstance(Step,true);
        Set(c,"kind",kind);Set(c,"target",target);Set(c,"property",property);
        Set(c,"expected",expected);Set(c,"component",component);Set(c,"vector",vector);
        return c;
    }
    static object Group(params object[] checks)
    {
        var s=Activator.CreateInstance(TypeOf("UnityTutorQueue+QueueStep"),true);
        var a=Array.CreateInstance(Step,checks.Length);
        for(int i=0;i<checks.Length;i++)a.SetValue(checks[i],i);
        Set(s,"advance","validate");Set(s,"checks",a);return s;
    }
    static object[] Rows(object group)=>((Array)Call(Queue,"BuildChecklist",group)).Cast<object>().ToArray();
    static int Pending(object group)=>((Array)Call(Queue,"PendingInspectorPings",group)).Length;
    [Test] public void LabelsAndTransformRevalidation()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        var obj=new GameObject("Tutor regression transform");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,scene);
        try{
            var g=Group(Check("position",obj.name,vector:new Vector3(2,0,0)),Check("rotation",obj.name,vector:new Vector3(0,45,0)),Check("scale",obj.name,vector:Vector3.one*2));
            Assert.That(Rows(g).Select(x=>Get<string>(x,"label")),Is.EqualTo(new[]{"Position","Rotation","Scale"}));
            Assert.That(Pending(g),Is.EqualTo(3));
            obj.transform.localScale=Vector3.one*2;
            Assert.That(Pending(g),Is.EqualTo(2));
            Assert.That(Get<bool>(Rows(g)[2],"passed"),Is.True);
            obj.transform.localScale=Vector3.one;
            Assert.That(Pending(g),Is.EqualTo(3));
            obj.transform.position=new Vector3(2,0,0);obj.transform.rotation=Quaternion.Euler(0,45,0);obj.transform.localScale=Vector3.one*2;
            Assert.That(Pending(g),Is.Zero);
        }finally{EditorSceneManager.ClosePreviewScene(scene);}
    }
    [Test] public void NestedPropertyChecklistAndMissingField()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        var obj=new GameObject("Tutor regression camera");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,scene);
        try{
            obj.AddComponent<CinemachineCamera>();
            var orbital=obj.AddComponent<CinemachineOrbitalFollow>();
            orbital.Radius=4;
            var controller=obj.AddComponent<CinemachineInputAxisController>();controller.SynchronizeControllers();
            const string path="m_ControllerManager.Controllers.Array.data[0].Input.Gain";
            var so=new SerializedObject(controller);so.FindProperty(path).floatValue=1;so.ApplyModifiedPropertiesWithoutUndo();
            var g=Group(Check("property",obj.name,"Radius","8","CinemachineOrbitalFollow"),Check("property",obj.name,path,"0.2","CinemachineInputAxisController"));
            Assert.That(Pending(g),Is.EqualTo(2));
            Assert.That(Get<string>(Rows(g)[0],"current"),Is.EqualTo("4"));
            so.Update();so.FindProperty(path).floatValue=.2f;so.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(Pending(g),Is.EqualTo(1));
            orbital.Radius=8;Assert.That(Pending(g),Is.Zero);
            orbital.Radius=4;Assert.That(Pending(g),Is.EqualTo(1));
            var missing=Group(Check("property",obj.name,"MissingProperty","true","CinemachineOrbitalFollow"));
            Assert.That(Get<bool>(Rows(missing)[0],"passed"),Is.False);
            Assert.That(Get<string>(Rows(missing)[0],"current"),Is.EqualTo("Missing"));
        }finally{EditorSceneManager.ClosePreviewScene(scene);}
    }
    [Test] public void OwnedOutlineNonPickingAndCleanup()
    {
        var parent=new VisualElement();var unrelated=new VisualElement();parent.Add(unrelated);
        var keep=new HashSet<VisualElement>();
        try{
            Call(Highlights,"Outline",parent,keep);Call(Highlights,"Outline",parent,keep);
            Assert.That(parent.Children().Count(),Is.EqualTo(2));
            Assert.That(parent.Children().Last().pickingMode,Is.EqualTo(PickingMode.Ignore));
            Call(Highlights,"Clear");
            Assert.That(parent.Children().Single(),Is.SameAs(unrelated));
        }finally{Call(Highlights,"Clear");}
    }
    [Test] public void ImguiOutlinesPersistAcrossRefreshAndPruneIndividually()
    {
        var root=new VisualElement();
        var first=new Rect(0,0,100,20);var second=new Rect(0,20,100,20);
        var keep=new HashSet<(VisualElement root,Rect rect)>();
        try
        {
            Call(Highlights,"OutlineRect",root,first,keep);
            Call(Highlights,"OutlineRect",root,second,keep);
            var initial=root.Children().ToArray();
            Assert.That(initial.Length,Is.EqualTo(2));
            keep.Clear();
            Call(Highlights,"OutlineRect",root,first,keep);
            Call(Highlights,"OutlineRect",root,second,keep);
            Call(Highlights,"PruneRects",keep);
            Assert.That(root.Children().ToArray(),Is.EqualTo(initial));
            keep.Clear();
            Call(Highlights,"OutlineRect",root,second,keep);
            Call(Highlights,"PruneRects",keep);
            Assert.That(root.Children().Single(),Is.SameAs(initial[1]));
            Assert.That(initial[1].pickingMode,Is.EqualTo(PickingMode.Ignore));
            Call(Highlights,"Clear");
            Assert.That(root.Children(),Is.Empty);
        }
        finally{Call(Highlights,"Clear");}
    }
    [Test] public void BindingPathsAreExactAndVirtualizedChildrenTraversed()
    {
        var root=new ListView();var e=new FloatField{bindingPath="HorizontalAxis.Range.x"};root.hierarchy.Add(e);
        Assert.That(Call(Highlights,"Matches",e,"HorizontalAxis.Range.x"),Is.True);
        Assert.That(Call(Highlights,"Matches",e,"HorizontalAxis.Range"),Is.False);
        Assert.That(((IEnumerable<VisualElement>)Call(Highlights,"Walk",root)).Contains(e),Is.True);
    }
    [Test] public void CommonObjectStateRecognition()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        var obj=new GameObject("Tutor regression object");
        var parent=new GameObject("Tutor regression parent");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,scene);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(parent,scene);
        try
        {
            var collider=obj.AddComponent<BoxCollider>();
            var group=Group(Check("tag",obj.name,expected:"Player"),
                Check("layer",obj.name,expected:"Ignore Raycast"),
                Check("active",obj.name,expected:"false"),
                Check("parent",obj.name,expected:parent.name),
                Check("componentEnabled",obj.name,expected:"false",component:"BoxCollider"));
            Assert.That(Rows(group).All(x=>!Get<bool>(x,"passed")),Is.True);
            obj.tag="Player"; obj.layer=2; obj.transform.SetParent(parent.transform);
            collider.enabled=false; obj.SetActive(false);
            Assert.That(Rows(group).All(x=>Get<bool>(x,"passed")),Is.True);
            obj.tag="Untagged";
            Assert.That(Get<bool>(Rows(group)[0],"passed"),Is.False);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
    [Test] public void ScriptCreationAndAttachmentRecognition()
    {
        const string path="Assets/Scripts/Player/PlayerMovement.cs";
        var script=AssetDatabase.LoadAssetAtPath<MonoScript>(path);
        Assert.That(script,Is.Not.Null);
        var scene=EditorSceneManager.NewPreviewScene();
        var obj=new GameObject("Tutor regression script target");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,scene);
        try
        {
            var group=Group(Check("scriptAsset",path,expected:"PlayerMovement"),
                Check("script",obj.name,expected:path,component:"PlayerMovement"));
            Assert.That(Get<bool>(Rows(group)[0],"passed"),Is.True);
            Assert.That(Get<bool>(Rows(group)[1],"passed"),Is.False);
            var behaviour=(Behaviour)obj.AddComponent(script.GetClass());
            Assert.That(Get<bool>(Rows(group)[1],"passed"),Is.True);
            behaviour.enabled=false;
            Assert.That(Get<bool>(Rows(group)[1],"passed"),Is.False);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
    [Test] public void AutomaticQueueAdvancesOnTagAndScriptAndRejectsStaleButton()
    {
        var activeField=Queue.GetField("active",F);
        if(activeField.GetValue(null)!=null) Assert.Ignore("Preserve the active learner queue.");
        var scene=EditorSceneManager.NewPreviewScene();
        var obj=new GameObject("Tutor regression queue target");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,scene);
        const string path="Assets/Scripts/Player/PlayerMovement.cs";
        var script=AssetDatabase.LoadAssetAtPath<MonoScript>(path);
        const string id="regression-auto-queue";
        var stepType=TypeOf("UnityTutorQueue+QueueStep");
        var steps=Array.CreateInstance(stepType,3);
        object CreateStep(string text,object check)
        {
            var step=Activator.CreateInstance(stepType,true);
            Set(step,"text",text);Set(step,"mode","message");
            if(check!=null) Set(step,"check",check);
            return step;
        }
        int Index()=>Get<int>(activeField.GetValue(null),"index");
        void Tick()
        {
            Queue.GetField("nextTick",F).SetValue(null,0d);
            Call(Queue,"Tick");
        }
        try
        {
            Assert.That(script,Is.Not.Null);
            steps.SetValue(CreateStep("Set tag",Check("tag",obj.name,expected:"Player")),0);
            steps.SetValue(CreateStep("Attach script",Check("script",obj.name,expected:path,component:"PlayerMovement")),1);
            steps.SetValue(CreateStep("Confirm",null),2);
            Call(Queue,"Start",id,steps,false,null);
            Assert.That(Index(),Is.Zero);
            Assert.That(Get<string>(steps.GetValue(0),"advance"),Is.EqualTo("validate"));
            Call(Queue,"Move",1);
            Assert.That(Index(),Is.Zero);
            obj.tag="Player"; Tick();
            Assert.That(Index(),Is.EqualTo(1));
            obj.AddComponent(script.GetClass()); Tick();
            Assert.That(Index(),Is.EqualTo(2));
            var state=Queue.GetField("state",F).GetValue(null);
            Assert.That(Get<string>(state,"continueLabel"),Is.EqualTo("Finish"));
            Assert.That(Get<bool>(state,"canContinue"),Is.True);
            Call(Queue,"ContinueIfCurrent",id,1);
            Assert.That(Index(),Is.EqualTo(2));
            Call(Queue,"ContinueIfCurrent",id,2);
            Assert.That(activeField.GetValue(null),Is.Null);
            Assert.That(Get<string>(Queue.GetField("state",F).GetValue(null),"status"),Is.EqualTo("DONE"));
        }
        finally
        {
            Call(Queue,"Cancel");
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
    [Test] public void ContinuationLabelsAndValidationGuard()
    {
        Assert.That(Call(Queue,"ContinueLabel",0,2),Is.EqualTo("Next"));
        Assert.That(Call(Queue,"ContinueLabel",1,2),Is.EqualTo("Finish"));
        Assert.That(Call(Queue,"CanContinue","manual",false),Is.True);
        Assert.That(Call(Queue,"CanContinue","click",false),Is.True);
        Assert.That(Call(Queue,"CanContinue","validate",false),Is.False);
        Assert.That(Call(Queue,"CanContinue","newObject",false),Is.False);
        Assert.That(Call(Queue,"CanContinue","validate",true),Is.True);
        Assert.That(Call(Queue,"CanContinue","review",true),Is.False);
    }
    [Test] public void OldPackSchemasRemainLoadable()
    {
        foreach(var id in new[]{"movement-setup","keyboard-movement-setup","character-controller-setup","cinemachine-camera-setup","cinemachine-orbit-setup"})
        {
            var pack=Call(TypeOf("UnityTutorPack"),"Load",id);
            var steps=Get<Array>(pack,"steps");
            Assert.That(steps.Length,Is.GreaterThan(1));
            Assert.That(Get<string>(steps.GetValue(steps.Length-1),"advance"),Is.EqualTo("review"));
        }
    }
}
