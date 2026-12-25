using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using TutorStudy;

public class TutorLessonRegression
{
    [Test] public void StarterLessonsHaveDependency()
    {
        var lessons=Lessons.Validate(Lessons.Starter());
        Assert.AreEqual(lessons[0].id,lessons[1].requires);
    }

    [Test] public void RejectCycles()
    {
        var lessons=Lessons.Starter();
        lessons[0].requires=lessons[1].id;
        Assert.Throws<InvalidDataException>(()=>Lessons.Validate(lessons));
    }

    [Test] public void RejectUnknownPrerequisites()
    {
        var lessons=Lessons.Starter();
        lessons[0].requires="missing";
        Assert.Throws<InvalidDataException>(()=>Lessons.Validate(lessons));
    }

    [Test] public void CheckpointSurvivesSerializationAndKeepsPreviousVersion()
    {
        var lesson=Lessons.Starter()[0];
        var book=new Lessons.Book();
        book.For(lesson).index=2;
        book.For(lesson).hint=true;
        var copy=JsonUtility.FromJson<Lessons.Book>(JsonUtility.ToJson(book));
        Assert.IsTrue(copy.For(lesson).hint);
        Assert.AreEqual(2,copy.For(lesson).index);
        lesson.steps[0].text+=" updated";
        Assert.AreEqual(0,copy.For(lesson).index);
        Assert.AreEqual(2,copy.items.Count);
    }

    [Test] public void RejectWriteCommands()
    {
        Assert.Throws<ArgumentException>(()=>LocalBridge.Inspect(new LocalBridge.Request{action="play"}));
        Assert.Throws<ArgumentException>(()=>LocalBridge.Inspect(new LocalBridge.Request{action="save"}));
    }
    [Test] public void MigratesLegacyProgressWithoutResetting()
    {
        var lesson=Lessons.Starter()[0];
        var legacyJson=JsonUtility.ToJson(lesson).Replace(",\"value\":\"\",\"property\":\"\"","");
        Assert.AreNotEqual(JsonUtility.ToJson(lesson),legacyJson);
        using var hash=System.Security.Cryptography.SHA256.Create();
        var version=BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(legacyJson)));
        var book=new Lessons.Book();
        book.items.Add(new Lessons.Progress{id=lesson.id,version=version,index=2,hint=true});
        Assert.AreEqual(2,book.For(lesson).index);
        Assert.IsTrue(book.For(lesson).hint);
        Assert.AreEqual(2,book.items.Count);
        lesson.steps[0].text+=" changed";
        Assert.AreEqual(0,book.For(lesson).index);
    }

    [Test] public void MissingObjectCannotPass()
    {
        var step=Lessons.Starter()[0].steps[0];
        step.target=Guid.NewGuid().ToString("N");
        Assert.IsFalse(Lessons.Evaluate(step).passed);
    }

    [Test] public void MissingAgentHasActionableHint()
    {
        StringAssert.Contains("Select",LocalBridge.Navigation(null));
    }
    [Test] public void PortableObjectChecks()
    {
        var root=new GameObject(Guid.NewGuid().ToString("N"));
        var child=new GameObject("Child");
        try{
            child.transform.SetParent(root.transform);
            var target=root.name+"/Child";
            var step=new Lessons.Step{target=target,kind="parent",value=root.name};
            Assert.IsTrue(Lessons.Evaluate(step).passed);
            step.kind="tag";step.value="Untagged";
            Assert.IsTrue(Lessons.Evaluate(step).passed);
            step.kind="componentAbsent";step.component="BoxCollider";
            Assert.IsTrue(Lessons.Evaluate(step).passed);
            child.AddComponent<BoxCollider>();
            Assert.IsFalse(Lessons.Evaluate(step).passed);
            step.kind="property";step.property="m_IsTrigger";step.value="false";
            Assert.IsTrue(Lessons.Evaluate(step).passed);
            step.value="true";
            Assert.IsFalse(Lessons.Evaluate(step).passed);
            step.kind="scale";step.position=Vector3.one;step.tolerance=.001f;
            Assert.IsTrue(Lessons.Evaluate(step).passed);
            step.kind="rotation";step.position=new Vector3(0,360,0);
            Assert.IsTrue(Lessons.Evaluate(step).passed);
        }finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    [Test] public void RejectUnsupportedPropertyAndMissingTarget()
    {
        var go=new GameObject(Guid.NewGuid().ToString("N"));
        try{
            var step=new Lessons.Step{target=go.name,kind="property",component="Transform",property="not_a_property",value="true"};
            Assert.IsFalse(Lessons.Evaluate(step).passed);
            step.kind="componentAbsent";step.target="missing-"+go.name;
            Assert.IsFalse(Lessons.Evaluate(step).passed);
        }finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    [Test] public void ExistingInputAssetPassesPortableChecks()
    {
        Assert.IsNotNull(Lessons.OptionalInputCheck);
        var s=new Lessons.Step{kind="inputAction",target="Assets/InputSystem_Actions.inputactions",property="Player/Move",value="Vector2",component="Value"};
        Assert.IsTrue(Lessons.Evaluate(s).passed);
        s.kind="inputBinding";s.value="<Gamepad>/leftStick";s.component="";
        Assert.IsTrue(Lessons.Evaluate(s).passed);
        s.kind="inputComposite";s.value="Dpad";s.component="Keyboard&Mouse";
        s.alternatives=new[]{"up=<Keyboard>/w","down=<Keyboard>/s","left=<Keyboard>/a","right=<Keyboard>/d"};
        Assert.IsTrue(Lessons.Evaluate(s).passed);
        s.alternatives[0]="up=<Keyboard>/q";
        Assert.IsFalse(Lessons.Evaluate(s).passed);
    }
    [Test] public void ExternalReviewNeverAutomaticallyPasses()
    {
        var step=new Lessons.Step{kind="reviewCheckpoint",text="Explain your implementation."};
        Lessons.Validate(new[]{new Lessons.Pack{id="review",title="Review",steps=new[]{step}}});
        Assert.IsFalse(Lessons.Evaluate(step).passed);
    }
    [TestCase("package")]
    [TestCase("sceneOpen")]
    [TestCase("scriptAsset")]
    [TestCase("inputAction")]
    [TestCase("inputBinding")]
    [TestCase("inputComposite")]
    public void MissingPortableResourceCannotPass(string kind)
    {
        var step=new Lessons.Step{kind=kind,target="Assets/Missing-"+Guid.NewGuid().ToString("N"),property="Gameplay/Move",value="Vector2",alternatives=new[]{"up=<Keyboard>/w"}};
        Assert.IsFalse(Lessons.Evaluate(step).passed);
    }
}
