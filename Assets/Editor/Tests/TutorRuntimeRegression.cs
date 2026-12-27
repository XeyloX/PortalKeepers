using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;

public sealed class TutorRuntimeRegression
{
    private string folder,path;
    [SetUp] public void Begin(){
        folder=Path.Combine(Path.GetTempPath(),"tutor-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        path=Path.Combine(folder,"state.json");
    }
    [TearDown] public void End(){if(Directory.Exists(folder)) Directory.Delete(folder,true);}
    private Lessons.Book Load()=>ProgressStore.Load<Lessons.Book>(path,ProgressStore.ValidBook,false);
    private void Save(int index){
        var book=new Lessons.Book();
        book.For(Lessons.Starter()[0]).index=index;
        ProgressStore.Save(path,book,ProgressStore.ValidBook);
    }
    [Test] public void InterruptedSaveCanRecoverAndContinue(){
        Save(1); Save(2);
        File.WriteAllText(path,"{\"items\":[");
        Assert.AreEqual(1,Load().items.Single().index);
        Save(3);
        Assert.AreEqual(3,Load().items.Single().index);
        File.Delete(path);
        Assert.AreEqual(1,Load().items.Single().index);
    }
    [Test] public void StagedFirstSaveSurvivesRestart(){
        Save(1); File.Move(path,path+".tmp");
        Assert.AreEqual(1,Load().items.Single().index);
        Save(2);
        Assert.AreEqual(2,Load().items.Single().index);
        File.Delete(path);
        Assert.AreEqual(1,Load().items.Single().index);
    }
    [Test] public void ValidPrimaryWinsOverUncommittedSave(){
        Save(1);Save(2);File.Move(path+".previous",path+".tmp");
        Assert.AreEqual(2,Load().items.Single().index);
    }
    [TestCase("{}")]
    [TestCase("{\"items\":null}")]
    [TestCase("{\"items\":[{\"index\":-1}]}")]
    public void RefuseToResetUnusableFiles(string source){
        File.WriteAllText(path,source);
        Assert.Throws<InvalidDataException>(()=>Load());
        Assert.AreEqual(source,File.ReadAllText(path));
    }
    [Test] public void ReviewFallbackRetainsAnswer(){
        var h=new Review.History();
        var c=StudyWindow.Starter()[0];
        Review.Answer(c,h.For(c),c.answer,DateTime.UtcNow);
        ProgressStore.Save(path,h,ProgressStore.ValidHistory);
        h.For(c).hints=1;
        ProgressStore.Save(path,h,ProgressStore.ValidHistory);
        File.WriteAllText(path,"{}");
        var r=ProgressStore.Load<Review.History>(path,ProgressStore.ValidHistory,false).For(c);
        Assert.IsTrue(r.solved);
        Assert.AreEqual(0,r.hints);
        Assert.AreEqual(c.answer,r.last);
    }
    [TestCase(0,1)]
    [TestCase(1,2)]
    [TestCase(2,2)]
    public void ExerciseHasOneWorkingStrategy(int task,int answer){
        for(int n=0;n<3;n++)
            Assert.AreEqual(n==answer,Experiments.Run(task,n).All(r=>r.pass));
    }
    [Test] public void ScriptReviewPreservesLineNumbers(){
        var items=ScriptCoach.Inspect("// if(x=true)\nvoid Update(){\n/* if(b=false) */\ntransform.position += speed;\n}");
        Assert.AreEqual(4,items.Single().line);
    }
    [Test] public void ScriptReviewIgnoresQuotedCodeAndScaledMotion(){
        Assert.IsEmpty(ScriptCoach.Inspect("void Update(){ Debug.Log(\"if(active=true)\"); transform.position += velocity * Time.deltaTime; }"));
    }
    [Test] public void ScriptReviewDistinguishesPhysicsEdges(){
        Assert.AreEqual(1,ScriptCoach.Inspect("void FixedUpdate(){ if(Input.GetKeyDown(KeyCode.A)) Jump(); }").Length);
        Assert.IsEmpty(ScriptCoach.Inspect("void Update(){ if(Input.GetKeyDown(KeyCode.A)) Jump(); }"));
    }
    [TestCase("if(active=false) Stop();")]
    [TestCase("if (grounded);")]
    [TestCase("void OnTriggerStay(Collider c){ coins++; }")]
    [TestCase("speed * Time.deltaTime * Time.deltaTime")]
    public void ScriptReviewIncludesTestableHint(string text){
        var item=ScriptCoach.Inspect(text).Single();
        Assert.IsNotEmpty(item.reason);
        Assert.IsNotEmpty(item.experiment);
    }
    [Test] public void ResumeRequiresRecentTutorClaim(){
        var now=DateTime.UtcNow;
        var file="read-"+Guid.NewGuid().ToString("N")+".tmp";
        Assert.IsTrue(LocalBridge.CanResume(file,now.AddSeconds(-1),now));
        Assert.IsFalse(LocalBridge.CanResume(file,now.AddMinutes(-11),now));
        Assert.IsFalse(LocalBridge.CanResume(file,now.AddSeconds(1),now));
        Assert.IsFalse(LocalBridge.CanResume("read-unrelated.tmp",now,now));
    }
    [Test] public void LocalReadsCannotStartPlayOrInject(){
        foreach(var action in new[]{"play","take.probe","capture.hud","trace.start"})
            Assert.Throws<ArgumentException>(()=>LocalBridge.Inspect(new LocalBridge.Request{action=action}));
    }
    [Test] public void DiscoveryReturnsProjectFacts(){
        var rows=LocalBridge.Inspect(new LocalBridge.Request{action="project"}).items;
        CollectionAssert.Contains(rows,"Unity "+Application.unityVersion);
        Assert.IsTrue(rows.Any(s=>s.EndsWith("project scenes")));
    }
    [Test] public void RuntimeAssertionBoundsAndUnsupportedKindsAreTruthful(){
        Assert.Throws<ArgumentException>(()=>RuntimeChecks.Validate(null));
        Assert.Throws<ArgumentException>(()=>RuntimeChecks.Validate(Array.Empty<RuntimeChecks.Step>()));
        Assert.Throws<ArgumentException>(()=>RuntimeChecks.Validate(new[]{new RuntimeChecks.Step{kind="grounded",manual=true}}));
        Assert.Throws<ArgumentException>(()=>RuntimeChecks.Validate(Enumerable.Range(0,101)
            .Select(_=>new RuntimeChecks.Step{kind="grounded",expected="true"}).ToArray()));
        Assert.Throws<ArgumentException>(()=>RuntimeChecks.Validate(new[]{new RuntimeChecks.Step{kind="grounded",tolerance=float.NaN}}));
        var unknown=RuntimeChecks.Evaluate(new RuntimeChecks.Step{label="unknown",kind="teleport",target="Player"});
        Assert.IsFalse(unknown.passed);
        StringAssert.Contains("Unsupported runtime assertion kind",unknown.detail);
    }
    [Test] public void PortableMovementRequiresBaselineAndMoves(){
        var go=new GameObject(Guid.NewGuid().ToString("N"));
        try{
            var start=new Vector3(3,0,2);
            go.transform.position=start;
            var step=new RuntimeChecks.Step{kind="movement",target=go.name,distance=.5f};
            Assert.IsFalse(RuntimeChecks.Evaluate(step).passed);
            Assert.IsFalse(RuntimeChecks.Evaluate(step,_=>start).passed);
            go.transform.position=start+new Vector3(.8f,0,0);
            Assert.IsTrue(RuntimeChecks.Evaluate(step,_=>start).passed);
            var explicitStart=new RuntimeChecks.Step{kind="movement",target=go.name,vector=start,distance=.5f};
            Assert.IsTrue(RuntimeChecks.Evaluate(explicitStart).passed);
            explicitStart.distance=1.5f;
            Assert.IsFalse(RuntimeChecks.Evaluate(explicitStart).passed);
        }finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    [Test] public void PortableGroundedAndNavigationChecksReportMissingParts(){
        var go=new GameObject(Guid.NewGuid().ToString("N"));
        try{
            var grounded=RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="grounded",target=go.name,expected="false"});
            Assert.IsFalse(grounded.passed);
            StringAssert.Contains("Missing CharacterController",grounded.detail);
            var cc=go.AddComponent<CharacterController>();
            var expected=cc.isGrounded?"true":"false";
            Assert.IsTrue(RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="grounded",target=go.name,expected=expected}).passed);
            cc.enabled=false;
            Assert.IsFalse(RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="grounded",target=go.name,expected=expected}).passed);
            var navigation=RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="navigation",target=go.name,expected="onNavMesh"});
            Assert.IsFalse(navigation.passed);
            StringAssert.Contains("Missing NavMeshAgent",navigation.detail);
            var agent=go.AddComponent<UnityEngine.AI.NavMeshAgent>();
            bool usable=agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.pathPending &&
                (!agent.hasPath || agent.pathStatus==UnityEngine.AI.NavMeshPathStatus.PathComplete);
            Assert.AreEqual(usable,RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="navigation",target=go.name,expected="true"}).passed);
            Assert.AreEqual(!usable,RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="navigation",target=go.name,expected="false"}).passed);
            Assert.AreEqual(usable,RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="navigation",target=go.name,expected="onNavMesh"}).passed);
            var waiting=RuntimeChecks.Evaluate(new RuntimeChecks.Step{kind="waiting",target=go.name,expected="true"});
            Assert.IsFalse(waiting.passed);
        }finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    [Test] public void LocalBridgeSeparatesReadAndMutatingActions(){
        foreach(var action in new[]{"status","runtime.assert","input.status"})
            Assert.IsTrue(LocalBridge.IsReadOnly(action),action);
        foreach(var action in new[]{"input.sequence","input.start","input.cancel"}){
            Assert.IsTrue(LocalBridge.IsMutating(action),action);
            Assert.IsFalse(LocalBridge.IsReadOnly(action),action);
            Assert.Throws<ArgumentException>(()=>LocalBridge.Inspect(new LocalBridge.Request{action=action}));
        }
        Assert.IsFalse(LocalBridge.IsReadOnly("play"));
        Assert.IsFalse(LocalBridge.IsMutating("play"));
        var runtime=new LocalBridge.Request{action="runtime.assert",steps=new[]{new RuntimeChecks.Step{kind="grounded",target="Player",expected="true"}}};
        Assert.Throws<InvalidOperationException>(()=>LocalBridge.Inspect(runtime));
        var status=LocalBridge.Inspect(new LocalBridge.Request{action="input.status"});
        Assert.AreEqual(VirtualInput.Available,status.supported);
        Assert.AreEqual(VirtualInput.Available?"OK":"UNSUPPORTED",status.status);
    }
    [Test] public void ResumeNeverAcceptsMutatingClaims(){
        var now=DateTime.UtcNow;
        Assert.IsFalse(LocalBridge.CanResume("act-"+Guid.NewGuid().ToString("N")+".tmp",now.AddSeconds(-1),now));
        Assert.IsFalse(LocalBridge.CanResume("claim-"+Guid.NewGuid().ToString("N")+".tmp",now.AddSeconds(-1),now));
    }
    [Test] public void BridgeStatusAndCurrentLessonExposeDiscoveryData(){
        var status=LocalBridge.Inspect(new LocalBridge.Request{action="status"});
        Assert.AreEqual("OK",status.status);
        Assert.AreEqual(LocalBridge.Version,status.tutorVersion);
        Assert.IsFalse(string.IsNullOrWhiteSpace(status.tutorVersion));
        StringAssert.Contains("Tutor Study "+LocalBridge.Version,status.detail);
        Assert.AreEqual(Path.GetFullPath(Path.Combine(Application.dataPath,"..")),status.projectPath);
        Assert.IsNotNull(status.capabilities);
        CollectionAssert.Contains(status.capabilities,"runtime.assert");
        CollectionAssert.Contains(status.capabilities,"bridge.reads");
        CollectionAssert.Contains(status.capabilities,"bridge.actions");
        CollectionAssert.Contains(status.capabilities,"lesson.current");
        CollectionAssert.Contains(status.capabilities,VirtualInput.Available?"input.sequence":"input.unsupported");
        var current=LocalBridge.Inspect(new LocalBridge.Request{action="lesson.current"});
        Assert.AreEqual("OK",current.status);
        Assert.IsNotNull(current.items);
        Assert.IsTrue(current.items.Any(x=>x.StartsWith("id=")));
        Assert.IsTrue(current.items.Any(x=>x.StartsWith("index=")));
        Assert.IsTrue(current.items.Any(x=>x.StartsWith("total=")));
        StringAssert.StartsWith("Lesson ",current.detail);
        Assert.IsTrue(LocalBridge.IsReadOnly("lesson.current"));
        Assert.IsFalse(LocalBridge.IsMutating("lesson.current"));
    }
    [Test] public void LocalBridgeOptInsAreSeparate(){
        bool reads=LocalBridge.ReadsEnabled,actions=LocalBridge.ActionsEnabled;
        try{
            if(reads) LocalBridge.Toggle();
            if(actions) LocalBridge.ToggleActions();
            Assert.IsFalse(LocalBridge.ReadsEnabled);
            Assert.IsFalse(LocalBridge.ActionsEnabled);
            LocalBridge.Toggle();
            Assert.IsTrue(LocalBridge.ReadsEnabled);
            Assert.IsFalse(LocalBridge.ActionsEnabled);
            LocalBridge.ToggleActions();
            Assert.IsTrue(LocalBridge.ReadsEnabled);
            Assert.IsTrue(LocalBridge.ActionsEnabled);
            LocalBridge.Toggle();
            Assert.IsFalse(LocalBridge.ReadsEnabled);
            Assert.IsTrue(LocalBridge.ActionsEnabled);
            LocalBridge.ToggleActions();
            Assert.IsFalse(LocalBridge.ActionsEnabled);
        }finally{
            if(LocalBridge.ReadsEnabled!=reads) LocalBridge.Toggle();
            if(LocalBridge.ActionsEnabled!=actions) LocalBridge.ToggleActions();
        }
    }
    [Test] public void VirtualInputValidationIsBounded(){
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(null));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(Array.Empty<InputPhase>()));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(new[]{new InputPhase{duration=.01f}}));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(new[]{new InputPhase{duration=5.1f}}));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(new[]{new InputPhase{duration=1f,keys=new[]{" "}}}));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(new[]{new InputPhase{duration=1f,dx=float.NaN}}));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(Enumerable.Range(0,65)
            .Select(_=>new InputPhase{duration=.05f}).ToArray()));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(Enumerable.Range(0,6)
            .Select(_=>new InputPhase{duration=5f}).ToArray()));
        Assert.Throws<ArgumentException>(()=>VirtualInput.Validate(new[]{new InputPhase{duration=1f,
            assertions=new[]{new RuntimeChecks.Step{kind="grounded",manual=true}}}}));
        var valid=new[]{new InputPhase{keys=new[]{"W"},duration=.05f,assertions=Array.Empty<RuntimeChecks.Step>(),
            until=Array.Empty<RuntimeChecks.Step>()}};
        VirtualInput.Validate(valid);
        if(VirtualInput.Available){
            var approval=Assert.Throws<InvalidOperationException>(()=>VirtualInput.Start(null,valid,false));
            StringAssert.Contains("approval",approval.Message);
        }
    }
    [Test] public void FrameBoundsAndEditModeGuards(){
        Assert.Throws<ArgumentOutOfRangeException>(()=>FrameTrace.Get(FrameTrace.Count));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FrameTrace.Get(-1));
        Assert.Throws<InvalidOperationException>(()=>FrameTrace.Start(null));
        Assert.Throws<InvalidOperationException>(()=>GameCapture.Start());
    }

    private static RuntimeChecks.Check RuntimeCheck(string kind, string target, string expected = null,
        string component = null, string property = null, Vector3? vector = null, float tolerance = .01f,
        string[] alternatives = null) =>
        RuntimeChecks.Evaluate(new RuntimeChecks.Step {
            label = kind + " " + target,
            kind = kind,
            target = target,
            expected = expected,
            component = component,
            property = property,
            vector = vector ?? Vector3.zero,
            tolerance = tolerance,
            alternatives = alternatives
        });

    [Test] public void PortableGenericAssertionsCoverPositiveAndNegativeBehavior(){
        var previousSelection = Selection.activeGameObject;
        string token = Guid.NewGuid().ToString("N");
        var parent = new GameObject("TutorParent-" + token);
        var go = new GameObject("TutorTarget-" + token);
        GameObject duplicate = null;
        try{
            Assert.IsTrue(RuntimeCheck("parent", go.name, expected: "").passed);
            go.transform.SetParent(parent.transform, false);
            go.transform.position = new Vector3(1, 2, 3);
            var collider = go.AddComponent<BoxCollider>();
            Assert.IsTrue(RuntimeCheck("exists", go.name).passed);
            Assert.IsTrue(RuntimeCheck("object", go.name).passed);
            Assert.IsTrue(RuntimeCheck("active", go.name, "true").passed);
            Assert.IsFalse(RuntimeCheck("active", go.name, "false").passed);
            Assert.IsFalse(RuntimeCheck("active", go.name, "not-a-bool").passed);
            go.SetActive(false);
            Assert.IsTrue(RuntimeCheck("active", go.name, "false").passed);
            Assert.IsFalse(RuntimeCheck("active", go.name, "true").passed);
            go.SetActive(true);

            Assert.IsTrue(RuntimeCheck("component", go.name, component: "BoxCollider").passed);
            Assert.IsFalse(RuntimeCheck("component", go.name, component: "SphereCollider").passed);
            Assert.IsTrue(RuntimeCheck("component", go.name, component: "BoxCollider",
                alternatives: new[]{"SphereCollider"}).passed);
            var absent = RuntimeCheck("componentAbsent", go.name, component: "SphereCollider");
            Assert.IsTrue(absent.passed, absent.label + " :: " + absent.detail);
            Assert.IsFalse(RuntimeCheck("componentAbsent", go.name, component: "BoxCollider").passed);
            Assert.IsTrue(RuntimeCheck("componentEnabled", go.name, "true", "BoxCollider").passed);
            collider.enabled = false;
            Assert.IsTrue(RuntimeCheck("componentEnabled", go.name, "false", "BoxCollider").passed);
            Assert.IsTrue(RuntimeCheck("enabled", go.name, "false", "BoxCollider").passed);
            Assert.IsFalse(RuntimeCheck("componentEnabled", go.name, "true", "BoxCollider").passed);
            collider.enabled = true;
            Assert.IsTrue(RuntimeCheck("trigger", go.name, "false", "BoxCollider").passed);
            collider.isTrigger = true;
            Assert.IsTrue(RuntimeCheck("trigger", go.name, "true", "BoxCollider").passed);
            Assert.IsFalse(RuntimeCheck("trigger", go.name, "false", "BoxCollider").passed);
            Assert.IsFalse(RuntimeCheck("componentEnabled", go.name, "true").passed);

            Assert.IsTrue(RuntimeCheck("position", go.name, vector: new Vector3(1, 2, 3)).passed);
            Assert.IsFalse(RuntimeCheck("position", go.name, vector: new Vector3(2, 2, 3)).passed);
            go.transform.localScale = new Vector3(2, 2, 2);
            Assert.IsTrue(RuntimeCheck("scale", go.name, vector: new Vector3(2, 2, 2)).passed);
            Assert.IsFalse(RuntimeCheck("scale", go.name, vector: new Vector3(1, 2, 2)).passed);
            go.transform.localRotation = Quaternion.Euler(0, 90, 0);
            Assert.IsTrue(RuntimeCheck("rotation", go.name, vector: new Vector3(0, 90, 0)).passed);
            Assert.IsFalse(RuntimeCheck("rotation", go.name, vector: Vector3.zero, tolerance: .1f).passed);

            Assert.IsTrue(RuntimeCheck("tag", go.name, expected: go.tag).passed);
            Assert.IsFalse(RuntimeCheck("tag", go.name, expected: "TutorMissingTag").passed);
            string layer = LayerMask.LayerToName(go.layer);
            Assert.IsTrue(RuntimeCheck("layer", go.name, expected: layer).passed);
            Assert.IsFalse(RuntimeCheck("layer", go.name, expected: "TutorMissingLayer").passed);
            Assert.IsTrue(RuntimeCheck("parent", go.name, expected: parent.name).passed);
            Assert.IsFalse(RuntimeCheck("parent", go.name, expected: "").passed);

            Selection.activeGameObject = go;
            Assert.IsTrue(RuntimeCheck("selected", go.name).passed);
            Selection.activeGameObject = parent;
            Assert.IsFalse(RuntimeCheck("selected", go.name).passed);

            Assert.IsTrue(RuntimeCheck("property", go.name, "true", "BoxCollider", "m_IsTrigger").passed);
            Assert.IsFalse(RuntimeCheck("property", go.name, "false", "BoxCollider", "m_IsTrigger").passed);
            Assert.IsFalse(RuntimeCheck("property", go.name, "true", "BoxCollider").passed);
            Assert.IsFalse(RuntimeCheck("property", go.name, "true", "BoxCollider", "m_NoSuchProperty").passed);

            Assert.IsTrue(RuntimeCheck("asset", "Assets/Editor/TutorStudy/RuntimeChecks.cs").passed, "asset");
            Assert.IsFalse(RuntimeCheck("asset", "Assets/Editor/TutorStudy/NoSuchAsset.cs").passed, "missing asset");
            Assert.IsTrue(RuntimeCheck("folder", "Assets/Editor/TutorStudy").passed, "folder");
            Assert.IsFalse(RuntimeCheck("folder", "Assets/NoSuchTutorFolder").passed, "missing folder");
            var scriptAsset = RuntimeCheck("scriptAsset", "Assets/Editor/TutorStudy/RuntimeChecks.cs", "RuntimeChecks");
            Assert.IsTrue(scriptAsset.passed, "scriptAsset: " + scriptAsset.detail);
            Assert.IsFalse(RuntimeCheck("scriptAsset", "Assets/Editor/TutorStudy/RuntimeChecks.cs", "WrongType").passed, "wrong script");
            var package = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                .FirstOrDefault(p => p.name == "com.unity.test-framework");
            if(package != null)
                Assert.IsTrue(RuntimeCheck("package", package.name, package.version).passed, "package");

            duplicate = new GameObject(go.name);
            Assert.Throws<InvalidOperationException>(() => RuntimeChecks.Resolve(go.name));
            Assert.IsTrue(RuntimeCheck("exists", parent.name + "/" + go.name).passed);
            Assert.Throws<ArgumentException>(() => RuntimeChecks.Resolve(""));
        }finally{
            Selection.activeGameObject = previousSelection;
            if(duplicate) UnityEngine.Object.DestroyImmediate(duplicate);
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(parent);
        }
    }

    [Test] public void PortableMovementChecksNegativeAndMaximumBounds(){
        var go = new GameObject("TutorMove-" + Guid.NewGuid().ToString("N"));
        try{
            var start = new Vector3(1, 0, 1);
            go.transform.position = start;
            var stayed = new RuntimeChecks.Step{kind = "movement", target = go.name, expected = "false"};
            Assert.IsFalse(RuntimeChecks.Evaluate(stayed).passed);
            Assert.IsTrue(RuntimeChecks.Evaluate(stayed, _ => start).passed);
            go.transform.position = start + new Vector3(.2f, 0, 0);
            Assert.IsFalse(RuntimeChecks.Evaluate(stayed, _ => start).passed);
            stayed.tolerance = .25f;
            Assert.IsTrue(RuntimeChecks.Evaluate(stayed, _ => start).passed);
            stayed.distance = .1f;
            Assert.IsFalse(RuntimeChecks.Evaluate(stayed, _ => start).passed);

            var moved = new RuntimeChecks.Step{kind = "movement", target = go.name, distance = .1f,
                maxDistance = .5f, tolerance = .01f};
            Assert.IsTrue(RuntimeChecks.Evaluate(moved, _ => start).passed);
            go.transform.position = start + new Vector3(.8f, 0, 0);
            Assert.IsFalse(RuntimeChecks.Evaluate(moved, _ => start).passed);
            moved.maxDistance = .05f;
            go.transform.position = start + new Vector3(.2f, 0, 0);
            Assert.IsFalse(RuntimeChecks.Evaluate(moved, _ => start).passed);
            moved.maxDistance = .5f;
            moved.vector = start;
            Assert.IsTrue(RuntimeChecks.Evaluate(moved).passed);
        }finally{UnityEngine.Object.DestroyImmediate(go);}
    }

    [Test] public void MotionRunAddsPositiveNegativeAndMaximumAssertions(){
        var run = new MotionRun();
        run.Add(0, Vector3.zero);
        run.Add(.1f, new Vector3(.2f, 0, 0));
        run.Add(.2f, new Vector3(.4f, 0, 0));
        Assert.AreEqual(.4f, run.Peak, .0001f);
        Assert.AreEqual(.4f, run.Displacement.magnitude, .0001f);
        Assert.IsTrue(run.CheckMoved("moved", .3f, .01f, .5f).passed);
        Assert.IsFalse(run.CheckMoved("short", .45f, .01f, .5f).passed);
        Assert.IsFalse(run.CheckMoved("too far", .3f, .01f, .38f).passed);
        Assert.IsFalse(run.CheckMoved("invalid", 0f).passed);
        Assert.IsFalse(run.CheckStayed("did not stay", .1f).passed);
        Assert.IsTrue(run.CheckStayed("within tolerance", .4f).passed);
        var idle = new MotionRun();
        idle.Add(0, Vector3.zero);
        idle.Add(.1f, new Vector3(.005f, 0, 0));
        Assert.IsTrue(idle.CheckStayed("idle", .01f).passed);
        Assert.IsFalse(idle.CheckMoved("idle moved", .1f).passed);
        Assert.IsFalse(new MotionRun().CheckStayed("empty", .01f).passed);
        var copy = new MotionRun();
        copy.Add(0, Vector3.zero);
        copy.Add(.1f, new Vector3(.2f, 0, 0));
        copy.Add(.2f, new Vector3(.4f, 0, 0));
        StringAssert.StartsWith("PASS", run.Check(copy, .05f, true)[0]);
        StringAssert.StartsWith("PASS", run.Check(copy, .05f, false)[0]);
    }

    [Test] public void VirtualInputCancellationAndKeyValidation(){
        Assert.IsFalse(VirtualInput.Busy);
        Assert.IsFalse(InputSequence.Busy);
        Assert.DoesNotThrow(() => VirtualInput.Cancel());
        Assert.DoesNotThrow(() => InputSequence.Cancel());
        Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[]{
            new InputPhase{duration = .1f, keys = Enumerable.Repeat("W", 65).ToArray()}
        }));
        VirtualInput.Validate(new[]{new InputPhase{duration = .1f, keys = null}, new InputPhase{duration = .1f}});
        if(VirtualInput.Available){
            var unknown = Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[]{
                new InputPhase{duration = .1f, keys = new[]{"NotARealKey"}}
            }));
            StringAssert.Contains("Unknown input key", unknown.Message);
            VirtualInput.Validate(new[]{new InputPhase{duration = .1f, keys = new[]{" W "}}});
        }
        Assert.Throws<ArgumentException>(() => RuntimeChecks.Validate(new[]{
            new RuntimeChecks.Step{kind = "component", component = "BoxCollider",
                alternatives = Enumerable.Range(0, 33).Select(_ => "X").ToArray()}
        }));
    }

    private static string BridgeRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TutorStudy"));
    private static void SetBridge(bool reads, bool actions){
        if(LocalBridge.ReadsEnabled != reads) LocalBridge.Toggle();
        if(LocalBridge.ActionsEnabled != actions) LocalBridge.ToggleActions();
    }
    private static void RunBridgePoll(){
        var type = typeof(LocalBridge);
        type.GetField("next", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0d);
        type.GetMethod("Poll", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
    }
    private static LocalBridge.Response ReadBridgeResponse(string root, string id){
        string output = Path.Combine(root, id + ".json");
        return File.Exists(output) ? JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output)) : null;
    }
    private static LocalBridge.Response QueueBridgeRequest(string root, LocalBridge.Request request){
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "request.json"), JsonUtility.ToJson(request));
        RunBridgePoll();
        return ReadBridgeResponse(root, request.id);
    }

    [Test] public void LocalBridgePollRequiresSessionAuthorizationAndExplicitApproval(){
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        string root = BridgeRoot;
        Directory.CreateDirectory(root);
        string requestFile = Path.Combine(root, "request.json");
        string backup = File.Exists(requestFile) ? File.ReadAllText(requestFile) : null;
        var ids = new List<string>();
        string NewId(){var id = Guid.NewGuid().ToString("N"); ids.Add(id); return id;}
        try{
            if(File.Exists(requestFile)) File.Delete(requestFile);
            SetBridge(false, false);
            string disabledId = NewId();
            File.WriteAllText(requestFile, JsonUtility.ToJson(new LocalBridge.Request{id = disabledId, action = "status"}));
            RunBridgePoll();
            Assert.IsTrue(File.Exists(requestFile), "Disabled bridge must not process queued reads.");
            Assert.IsNull(ReadBridgeResponse(root, disabledId));
            File.Delete(requestFile);

            SetBridge(false, true);
            string unapprovedId = NewId();
            var unapproved = QueueBridgeRequest(root, new LocalBridge.Request{id = unapprovedId,
                action = "input.sequence", approved = false,
                phases = new[]{new InputPhase{keys = new[]{"W"}, duration = .1f}}});
            Assert.IsNotNull(unapproved, "Authorization response missing.");
            Assert.AreEqual("ERROR", unapproved.status);
            StringAssert.Contains("Explicit approval", unapproved.detail);
            Assert.IsFalse(VirtualInput.Busy);

            string invalidId = NewId();
            var invalid = QueueBridgeRequest(root, new LocalBridge.Request{id = invalidId,
                action = "input.start", approved = true,
                phases = new[]{new InputPhase{keys = new[]{"W"}, duration = .01f}}});
            Assert.IsNotNull(invalid);
            Assert.AreEqual("ERROR", invalid.status);
            StringAssert.Contains("duration", invalid.detail);
            Assert.IsFalse(VirtualInput.Busy);

            string unsupportedId = NewId();
            var unsupported = QueueBridgeRequest(root, new LocalBridge.Request{id = unsupportedId, action = "play"});
            Assert.IsNotNull(unsupported);
            Assert.AreEqual("ERROR", unsupported.status);
            StringAssert.Contains("Unsupported action", unsupported.detail);

            string inputStatusId = NewId();
            var inputStatus = QueueBridgeRequest(root, new LocalBridge.Request{id = inputStatusId, action = "input.status"});
            Assert.IsNotNull(inputStatus);
            Assert.AreEqual(VirtualInput.Available ? "OK" : "UNSUPPORTED", inputStatus.status);
            Assert.AreEqual(VirtualInput.Available, inputStatus.supported);

            string cancelId = NewId();
            var cancel = QueueBridgeRequest(root, new LocalBridge.Request{id = cancelId, action = "input.cancel"});
            Assert.IsNotNull(cancel);
            Assert.AreEqual(VirtualInput.Available ? "OK" : "ERROR", cancel.status);
            if(VirtualInput.Available) Assert.AreEqual("Idle", cancel.detail);

            SetBridge(true, false);
            string readsOnlyId = NewId();
            var readsOnly = QueueBridgeRequest(root, new LocalBridge.Request{id = readsOnlyId, action = "input.sequence",
                approved = true, phases = new[]{new InputPhase{keys = new[]{"W"}, duration = .1f}}});
            Assert.IsNotNull(readsOnly);
            Assert.AreEqual("ERROR", readsOnly.status);
            StringAssert.Contains("Local actions this session is disabled", readsOnly.detail);

            string assertionId = NewId();
            var assertion = QueueBridgeRequest(root, new LocalBridge.Request{id = assertionId, action = "runtime.assert",
                steps = new[]{new RuntimeChecks.Step{kind = "grounded", target = "Player", expected = "true"}}});
            Assert.IsNotNull(assertion);
            Assert.AreEqual("ERROR", assertion.status);
            StringAssert.Contains("Play mode required", assertion.detail);
        }finally{
            SetBridge(reads, actions);
            foreach(var id in ids){
                string output = Path.Combine(root, id + ".json");
                if(File.Exists(output)) File.Delete(output);
            }
            if(File.Exists(requestFile)) File.Delete(requestFile);
            if(backup != null) File.WriteAllText(requestFile, backup);
        }
    }

    [Test] public void InterruptedInputClaimsAreDeletedAndNeverReplayed(){
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        string root = BridgeRoot;
        Directory.CreateDirectory(root);
        string requestFile = Path.Combine(root, "request.json");
        string backupRequest = File.Exists(requestFile) ? File.ReadAllText(requestFile) : null;
        string actId = Guid.NewGuid().ToString("N");
        string claimId = Guid.NewGuid().ToString("N");
        string readId = Guid.NewGuid().ToString("N");
        string actPath = Path.Combine(root, "act-" + actId + ".tmp");
        string claimPath = Path.Combine(root, "claim-" + claimId + ".tmp");
        string readPath = Path.Combine(root, "read-" + readId + ".tmp");
        var phases = new[]{new InputPhase{keys = new[]{"W"}, duration = .1f}};
        try{
            if(File.Exists(requestFile)) File.Delete(requestFile);
            SetBridge(true, true);
            File.WriteAllText(actPath, JsonUtility.ToJson(new LocalBridge.Request{id = actId,
                action = "input.sequence", approved = true, phases = phases}));
            File.WriteAllText(claimPath, JsonUtility.ToJson(new LocalBridge.Request{id = claimId,
                action = "input.sequence", approved = true, phases = phases}));
            File.WriteAllText(readPath, JsonUtility.ToJson(new LocalBridge.Request{id = readId,
                action = "input.sequence", approved = true, phases = phases}));
            File.SetLastWriteTimeUtc(readPath, DateTime.UtcNow);
            RunBridgePoll();
            Assert.IsFalse(File.Exists(actPath), "Abandoned mutating act claim was not deleted.");
            Assert.IsFalse(File.Exists(claimPath), "Abandoned claim was not deleted.");
            Assert.IsFalse(File.Exists(readPath), "Resumed read claim was not consumed.");
            var actResponse = ReadBridgeResponse(root, actId);
            Assert.IsNotNull(actResponse);
            Assert.AreEqual("ERROR", actResponse.status);
            Assert.AreEqual("INTERRUPTED_OUTCOME_UNCERTAIN", actResponse.errorCode);
            Assert.IsFalse(actResponse.retryable, "Uncertain mutating interruption must never be automatically retryable.");
            StringAssert.Contains("uncertain", actResponse.detail);
            var claimResponse = ReadBridgeResponse(root, claimId);
            Assert.IsNotNull(claimResponse);
            Assert.AreEqual("ERROR", claimResponse.status);
            Assert.AreEqual("INTERRUPTED_NOT_REPLAYED", claimResponse.errorCode);
            Assert.IsFalse(claimResponse.retryable);
            var response = ReadBridgeResponse(root, readId);
            Assert.IsNotNull(response);
            Assert.AreEqual("ERROR", response.status);
            StringAssert.Contains("read claim cannot run a mutating action", response.detail);
            Assert.IsFalse(VirtualInput.Busy);
        }finally{
            SetBridge(reads, actions);
            foreach(var file in new[]{actPath, claimPath, readPath,
                Path.Combine(root, actId + ".json"), Path.Combine(root, claimId + ".json"), Path.Combine(root, readId + ".json")})
                if(File.Exists(file)) File.Delete(file);
            if(File.Exists(requestFile)) File.Delete(requestFile);
            if(backupRequest != null) File.WriteAllText(requestFile, backupRequest);
        }
    }

    [Test] public void ExpiredReadClaimsBecomeInterruptionEvidenceWhileFreshReadsResume(){
        bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
        string root = BridgeRoot;
        Directory.CreateDirectory(root);
        string requestFile = Path.Combine(root, "request.json");
        string backupRequest = File.Exists(requestFile) ? File.ReadAllText(requestFile) : null;
        string expiredId = Guid.NewGuid().ToString("N");
        string freshId = Guid.NewGuid().ToString("N");
        string expiredPath = Path.Combine(root, "read-" + expiredId + ".tmp");
        string freshPath = Path.Combine(root, "read-" + freshId + ".tmp");
        string mismatchedPath = Path.Combine(root, "read-" + Guid.NewGuid().ToString("N") + ".tmp");
        try{
            if(File.Exists(requestFile)) File.Delete(requestFile);
            SetBridge(true, false);
            File.WriteAllText(expiredPath, JsonUtility.ToJson(new LocalBridge.Request{id = expiredId, action = "status"}));
            File.SetLastWriteTimeUtc(expiredPath, DateTime.UtcNow.AddMinutes(-11));
            File.WriteAllText(freshPath, JsonUtility.ToJson(new LocalBridge.Request{id = freshId, action = "status"}));
            File.SetLastWriteTimeUtc(freshPath, DateTime.UtcNow);
            File.WriteAllText(mismatchedPath, JsonUtility.ToJson(new LocalBridge.Request{id = freshId, action = "status"}));
            File.SetLastWriteTimeUtc(mismatchedPath, DateTime.UtcNow.AddMinutes(-11));
            RunBridgePoll();
            Assert.IsFalse(File.Exists(expiredPath), "Expired read claim should be removed after producing terminal evidence.");
            var expired = ReadBridgeResponse(root, expiredId);
            Assert.IsNotNull(expired, "Expired read claim must produce durable terminal evidence.");
            Assert.AreEqual("ERROR", expired.status);
            Assert.AreEqual("INTERRUPTED_NOT_REPLAYED", expired.errorCode);
            Assert.IsFalse(expired.retryable);
            StringAssert.Contains("expired before completion", expired.detail);
            Assert.IsFalse(File.Exists(mismatchedPath), "Mismatched expired read claim should be removed.");
            var fresh = ReadBridgeResponse(root, freshId);
            Assert.IsNotNull(fresh);
            Assert.AreEqual("OK", fresh.status, fresh.detail);
            Assert.IsFalse(File.Exists(freshPath), "Fresh read claim should be consumed.");
        }finally{
            SetBridge(reads, actions);
            foreach(var file in new[]{expiredPath, freshPath, mismatchedPath,
                Path.Combine(root, expiredId + ".json"), Path.Combine(root, freshId + ".json")})
                if(File.Exists(file)) File.Delete(file);
            if(File.Exists(requestFile)) File.Delete(requestFile);
            if(backupRequest != null) File.WriteAllText(requestFile, backupRequest);
        }
    }
}