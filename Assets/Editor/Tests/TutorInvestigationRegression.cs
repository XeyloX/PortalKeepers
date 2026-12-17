using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEngine;

public sealed class TutorInvestigationRegression
{
    private static MotionRun Line(int frames,float direction=1)
    {
        var result=new MotionRun();
        for(int i=0;i<=frames;i++) result.Add((float)i/frames,Vector3.right*(direction*i/frames));
        return result;
    }
    [Test] public void CompareUsingTimeInsteadOfFrameIndex(){
        Assert.IsTrue(Line(30).Check(Line(144),.001f,true)[0].StartsWith("PASS"));
    }
    [Test] public void OppositeMotionFailsWithMatchingPeak(){
        var report=Line(60).Check(Line(60,-1),.1f,true);
        Assert.IsTrue(report[0].StartsWith("FAIL"));
        Assert.IsTrue(report.Any(r=>r.Contains("First divergence")));
        Assert.IsTrue(report.Any(r=>r.Contains("Exercise")));
    }
    [Test] public void DetourWithMatchingEndpointStillFails(){
        var run=new MotionRun();
        run.Add(0,Vector3.zero);run.Add(.5f,Vector3.forward);run.Add(1,Vector3.right);
        Assert.IsTrue(Line(1).Check(run,.1f,false)[0].StartsWith("FAIL"));
    }
    [Test] public void StationaryAllowedForPersonalTakeOnly(){
        var run=Line(30,0);
        Assert.IsTrue(run.Check(run,.1f,false)[0].StartsWith("PASS"));
        Assert.IsTrue(run.Check(run,.1f,true)[0].StartsWith("FAIL"));
    }
    [Test] public void IncompleteTakeCannotPass(){
        Assert.IsTrue(Line(2).Check(new MotionRun(),.1f,true)[0].StartsWith("INCOMPLETE"));
    }
    [Test] public void CorruptSamplesRejected(){
        var run=Line(10);
        Assert.Throws<ArgumentException>(()=>run.Add(.3f,Vector3.zero));
        Assert.Throws<ArgumentException>(()=>run.Add(2,new Vector3(float.NaN,0,0)));
        Assert.Throws<ArgumentOutOfRangeException>(()=>run.Check(run,float.NaN,false));
    }
    [Test] public void DetectTruncatedRun(){
        var run=new MotionRun();run.Add(0,Vector3.zero);run.Add(.3f,Vector3.right);
        Assert.IsTrue(Line(10).Check(run,1f,false)[0].StartsWith("FAIL"));
    }
    [Test] public void FrameOutlierAndAllocationAreIndependent(){
        var rows=TraceInsights.Summary(new[]{new FrameTrace.Frame{number=2,ms=40},new FrameTrace.Frame{number=3,ms=8,allocated=70000}},16);
        Assert.IsTrue(rows[0].Contains("1/2"));
        Assert.IsTrue(rows[1].Contains("#2"));
        Assert.IsTrue(rows[2].Contains("#3"));
        Assert.AreEqual(2,rows.Count(r=>r.Contains("Exercise")));
    }
    [Test] public void MissingProfilerIsNotZero(){
        Assert.IsTrue(TraceInsights.Summary(new[]{new FrameTrace.Frame{allocated=-1}},16).Any(x=>x.Contains("unavailable")));
    }
    [TestCase(typeof(BoxCollider),"Collider",true)]
    [TestCase(typeof(MeshRenderer),"UnityEngine.Renderer",true)]
    [TestCase(typeof(BoxCollider),"Renderer",false)]
    [TestCase(typeof(Transform),"System.Collections.IEnumerable",true)]
    public void LookupRecognizesInheritance(Type type,string expected,bool valid){
        Assert.AreEqual(valid,Wiring.Matches(type,expected));
    }
    [Test] public void LookupIgnoresQuotedAndCommentedExamples(){
        var lookup=Wiring.Lookups("// GetComponent<A>()\nother.GetComponent<BoxCollider>();\nstring s=\"GetComponent<B>()\";").Single();
        Assert.AreEqual("other",lookup.field);
        Assert.AreEqual("BoxCollider",lookup.type);
        Assert.AreEqual(2,lookup.line);
    }
    private static Lessons.Pack Pack(string id)=>new Lessons.Pack{id=id,title="Practice",
        steps=new[]{LessonBuilder.Capture(null,null,"saved","Save the scene","")}};
    [Test] public void ValidPackCanBeLoaded(){
        string json=LessonBuilder.Serialize(Pack("practice-2"),Lessons.Starter());
        var pack=JsonUtility.FromJson<Lessons.Pack>(json);
        Assert.AreEqual("saved",pack.steps.Single().kind);
    }
    [TestCase("../escape")]
    [TestCase("x/y")]
    [TestCase("bad\n")]
    public void UnsafeLessonIdsRejected(string id){
        Assert.Throws<ArgumentException>(()=>LessonBuilder.Serialize(Pack(id),Lessons.Starter()));
    }
    [Test] public void RejectDuplicateAndUnresolvedPrerequisite(){
        Assert.Throws<InvalidDataException>(()=>LessonBuilder.Serialize(Pack("first-object"),Lessons.Starter()));
        var pack=Pack("example");pack.requires="not-found";
        Assert.Throws<InvalidDataException>(()=>LessonBuilder.Serialize(pack,Lessons.Starter()));
    }
}