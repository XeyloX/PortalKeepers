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
}