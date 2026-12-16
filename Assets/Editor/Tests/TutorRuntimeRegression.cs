using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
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
    [Test] public void FrameBoundsAndEditModeGuards(){
        Assert.Throws<ArgumentOutOfRangeException>(()=>FrameTrace.Get(FrameTrace.Count));
        Assert.Throws<ArgumentOutOfRangeException>(()=>FrameTrace.Get(-1));
        Assert.Throws<InvalidOperationException>(()=>FrameTrace.Start(null));
        Assert.Throws<InvalidOperationException>(()=>GameCapture.Start());
    }
}