using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using static TutorStudy.Review;

public class TutorReviewRegression
{
    private static readonly DateTime Now=new DateTime(2026,12,16,12,0,0,DateTimeKind.Utc);
    private static Card[] Decks()=>Parse(Directory.GetFiles("TutorialPacks/Practice","*.json").Select(File.ReadAllText).ToArray());

    [Test] public void DecksAreValidAndIdsAreUnique()
    {
        var cards=Decks();
        Assert.That(cards.Length,Is.GreaterThanOrEqualTo(6));
        string duplicate=JsonUtility.ToJson(new Deck{cards=new[]{cards[0],cards[0]}});
        Assert.Throws<InvalidDataException>(()=>Parse(new[]{duplicate}));
    }
    [Test] public void WrongAnswersCannotAdvance()
    {
        var c=Decks()[0];var h=new History{selected=c.id};var r=h.For(c);
        Answer(c,r,(c.answer+1)%c.options.Length,Now);Advance(h,r);
        Assert.AreEqual(c.id,h.selected);Assert.IsFalse(r.solved);
        Answer(c,r,c.answer,Now);Answer(c,r,c.answer,Now);
        Assert.AreEqual(1,r.reviews); Assert.AreEqual(Now.AddMinutes(10).Ticks,r.due);
    }
    [Test] public void IndependentRecallIncreasesSpacing()
    {
        var c=Decks()[0];var h=new History();var r=h.For(c);
        Answer(c,r,c.answer,Now);Advance(h,r);
        Assert.IsNull(Select(new[]{c},h,Now.AddHours(23)));
        Assert.AreSame(c,Select(new[]{c},h,Now.AddDays(1)));
        Answer(c,r,c.answer,Now.AddDays(1));
        Assert.AreEqual(Now.AddDays(4).Ticks,r.due);
    }
    [Test] public void HintSchedulesEarlierReview()
    {
        var c=Decks()[0];var h=new History();var r=h.For(c);r.hints=1;
        Answer(c,r,c.answer,Now);Advance(h,r);
        Assert.AreEqual(0,r.streak);
        Assert.AreNotEqual(c.id,Select(Decks(),h,Now.AddMinutes(9)).id);
        Assert.AreEqual(c.id,Select(Decks(),h,Now.AddMinutes(10)).id);
    }
    [Test] public void SavedAnswerSurvivesSerialization()
    {
        var c=Decks()[1];var h=new History{selected=c.id};
        Answer(c,h.For(c),c.answer,Now);
        var copy=JsonUtility.FromJson<History>(JsonUtility.ToJson(h));
        Assert.IsTrue(copy.For(c).solved);
        Assert.AreEqual(c.id,Select(Decks(),copy,Now).id);
    }
    [Test] public void RevisedCardKeepsOldHistoryButStartsFresh()
    {
        var c=Decks()[0];var h=new History();Answer(c,h.For(c),c.answer,Now);
        c.prompt+=" revised";
        Assert.AreEqual(0,h.For(c).reviews);Assert.AreEqual(2,h.items.Count);
    }
}