using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV1371OvernightRegression
    {
        private static string Unique(string prefix) => prefix+"-" + Guid.NewGuid().ToString("N").Substring(0,8);
        private static GameObject Target(string name) => new GameObject(name);

        private static Lessons.Pack Pack(string id, params Lessons.Step[] steps) => new Lessons.Pack{id=id,title="Overnight flow",steps=steps};

        private sealed class Fixture : IDisposable
        {
            public string oldDeveloper;
            public bool oldAutoAdvance;
            public bool oldAutoHighlight;
            public string dev;
            public GameObject[] objects=Array.Empty<GameObject>();
            public Fixture(params string[] names)
            {
                oldDeveloper=Lessons.ActiveDeveloper;
                oldAutoAdvance=TutorHub.AutoAdvance;
                oldAutoHighlight=TutorHub.AutoHighlight;
                dev=Unique("overnight-flow");
                Lessons.UseDeveloper(dev);
                objects=names.Select(Target).ToArray();
                TutorHub.AutoAdvance=true;
                TutorLessonFlow.TestReset();
            }
            public void Dispose()
            {
                TutorLessonFlow.TestReset();
                try{Lessons.ClearTemporary();}catch{}
                foreach(var go in objects) if(go!=null) UnityEngine.Object.DestroyImmediate(go);
                Selection.activeObject=null;
                TutorHub.AutoAdvance=oldAutoAdvance;
                TutorHub.AutoHighlight=oldAutoHighlight;
                try{Lessons.UseDeveloper(oldDeveloper??"");}catch{}
            }
        }

        [Test]
        public void LessonGuidanceMappingCoversPropertiesComponentsObjectsAndAssets()
        {
            var target=Target(Unique("Guide"));
            try
            {
                var position=TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="position",target=target.name},target).Single();
                Assert.AreEqual("Transform",position.component);
                Assert.AreEqual("m_LocalPosition",position.property);
                Assert.AreEqual("Position",position.label);
                Assert.IsFalse(position.objectLevel);

                var trigger=TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="trigger",target=target.name,component="BoxCollider",alternatives=new[]{"SphereCollider"}},target).Single();
                Assert.AreEqual("BoxCollider",trigger.component);
                CollectionAssert.AreEquivalent(new[]{"SphereCollider"},trigger.alternatives);
                Assert.AreEqual("m_IsTrigger",trigger.property);

                var property=TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="property",target=target.name,component="CharacterController",property="m_UseGravity"},target).Single();
                Assert.AreEqual("CharacterController",property.component);
                Assert.AreEqual("m_UseGravity",property.property);
                Assert.AreEqual("Use Gravity",property.label);

                var tag=TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="tag",target=target.name,value="Player"},target).Single();
                Assert.AreEqual("UnityEngine.GameObject",tag.component);
                Assert.AreEqual("m_TagString",tag.property);
                Assert.AreEqual("Tag",tag.label);

                var asset=TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="scriptAsset",target="Assets/Scripts/PlayerMovement.cs"},null).Single();
                Assert.IsTrue(asset.objectLevel);
                Assert.AreEqual("PlayerMovement.cs",asset.targetName);
                Assert.That(asset.guidance,Does.Contain("Project"));

                Assert.IsEmpty(TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="reviewCheckpoint",target=target.name},target));
                Assert.IsEmpty(TutorVisualGuidance.RequestsForLessonForTest(new Lessons.Step{kind="saved"},target));
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }

        [Test]
        public void GuidanceFallbackIsHonestAndNeverChangesSelection()
        {
            var name=Unique("Fallback");
            var target=Target(name);
            var previous=Selection.objects;
            bool previousAuto=TutorHub.AutoHighlight;
            try
            {
                Selection.activeObject=null;
                TutorVisualGuidance.SetContext("overnight-test",new[]{new FocusRequest{key="object",targetName=name,target=target,objectLevel=true}});
                var result=TutorVisualGuidance.ResultFor("object");
                Assert.IsNotNull(result);
                Assert.AreNotEqual(TutorVisualGuidance.StatusExact,result.status);
                Assert.IsFalse(result.shown);
                Assert.AreEqual("none",result.provider);
                Assert.IsNull(Selection.activeObject);

                TutorHub.AutoHighlight=false;
                TutorVisualGuidance.SetContext("overnight-test",new[]{new FocusRequest{key="disabled",targetName=name,target=target,objectLevel=true}});
                var disabled=TutorVisualGuidance.ResultFor("disabled");
                Assert.IsNotNull(disabled);
                Assert.AreEqual(TutorVisualGuidance.StatusUnavailable,disabled.status);
                Assert.That(disabled.message,Does.Contain("Auto-highlight"));
                Assert.IsNull(Selection.activeObject);

                TutorHub.AutoHighlight=previousAuto;
                Assert.IsTrue(TutorVisualGuidance.Reveal(target));
                Assert.AreEqual(target,Selection.activeGameObject);
            }
            finally
            {
                TutorHub.AutoHighlight=previousAuto;
                TutorVisualGuidance.ClearContext("overnight-test");
                Selection.objects=previous;
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void GuideParsesVisibleLinesWithoutLeakingHiddenHint()
        {
            var step=new Lessons.Step{
                kind="component",target="Player",component="CharacterController",
                text="Add a Character Controller.\nSelect 'Player' in the Hierarchy.\nInspector > Add Component > Character Controller\nWhy: It handles collisions without a Rigidbody.",
                hint="SECRET hidden implementation hint."
            };
            var pack=new Lessons.Pack{id="guide-test",title="Guide",steps=new[]{step}};
            var guide=TutorLessonGuide.For(pack,0,step);
            Assert.AreEqual("Add a Character Controller.",guide.title);
            CollectionAssert.AreEqual(new[]{"Select 'Player' in the Hierarchy.","Inspector > Add Component > Character Controller"},guide.howTo);
            Assert.AreEqual("It handles collisions without a Rigidbody.",guide.why);
            Assert.AreEqual("guide-test:1",guide.objectiveId);
            Assert.AreEqual("scene-structure",guide.validationIntent);
            string all=string.Join(" ",guide.howTo);
            Assert.IsFalse(all.Contains("SECRET"));
            Assert.IsFalse(guide.why.Contains("SECRET"));

            var legacy=new Lessons.Step{kind="component",target="Player",component="CharacterController",text="Add a Character Controller."};
            var legacyGuide=TutorLessonGuide.For(pack,0,legacy);
            Assert.AreEqual("Add a Character Controller.",legacyGuide.title);
            Assert.That(string.Join(" ",legacyGuide.howTo),Does.Contain("Inspector > Add Component > Character Controller"));
        }

        [Test]
        public void RepresentativePlayerMovementLessonIsReusableValidatedAndNotCheckpointDemo()
        {
            var pack=TutorLessonGuide.PlayerMovement(
                id:"overnight-player-movement",title:"Build player movement",
                ground:"Floor",player:"Hero",scriptPath:"Assets/Scripts/HeroMotor.cs",scriptClass:"HeroMotor",
                inputActions:"Assets/InputSystem_Actions.inputactions",includeJump:true);
            Assert.DoesNotThrow(()=>Lessons.Validate(new[]{pack}));
            Assert.AreEqual("Floor",pack.steps.First(s=>s.kind=="exists").target);
            Assert.AreEqual("Hero",pack.steps.First(s=>s.kind=="component"&&s.component=="CharacterController").target);
            Assert.IsTrue(pack.steps.Any(s=>s.kind=="scriptAsset"&&s.target=="Assets/Scripts/HeroMotor.cs"&&s.value=="HeroMotor"));
            Assert.IsTrue(pack.steps.Any(s=>s.kind=="script"&&s.target=="Hero"&&s.value=="Assets/Scripts/HeroMotor.cs"));
            Assert.IsTrue(pack.steps.Any(s=>s.kind=="inputAction"&&s.property=="Move"&&s.value=="Vector2"));
            Assert.IsTrue(pack.steps.Any(s=>s.kind=="inputBinding"&&s.value=="<Keyboard>/w"));
            Assert.IsTrue(pack.steps.Any(s=>s.kind=="inputAction"&&s.property=="Jump"&&s.value=="Button"));
            Assert.IsTrue(pack.steps.Any(s=>s.kind=="inputBinding"&&s.value=="<Keyboard>/space"));
            var review=pack.steps.Last();
            Assert.AreEqual("reviewCheckpoint",review.kind);
            Assert.That(review.text,Does.Contain("Play Mode"));
            Assert.That(review.text,Does.Contain("runtime movement check"));
            foreach(var step in pack.steps)
            {
                var guide=TutorLessonGuide.For(pack,Array.IndexOf(pack.steps,step),step);
                Assert.IsFalse(string.IsNullOrEmpty(guide.title));
                Assert.IsFalse(string.IsNullOrEmpty(guide.objectiveId));
                if(step.kind!="reviewCheckpoint")
                {
                    Assert.GreaterOrEqual(guide.howTo.Length,1,"Every setup step has visible how-to guidance.");
                    Assert.IsFalse(guide.howTo.Any(l=>l.Contains("SECRET")));
                }
            }
            var componentGuide=TutorLessonGuide.For(pack,Array.IndexOf(pack.steps,pack.steps.First(s=>s.component=="CharacterController")),pack.steps.First(s=>s.component=="CharacterController"));
            Assert.That(string.Join(" ",componentGuide.howTo),Does.Contain("Add Component > Character Controller"));
            var reviewGuide=TutorLessonGuide.For(pack,pack.steps.Length-1,review);
            Assert.AreEqual("learner-review",reviewGuide.validationIntent);
            Assert.GreaterOrEqual(reviewGuide.howTo.Length,1);
        }

        [Test]
        public void LearningViewPublishesTaskGuideAndKeepsHintSecretsHidden()
        {
            var name=Unique("ViewTarget");
            using var fixture=new Fixture(name);
            var pack=Pack(Unique("overnight-view"),new Lessons.Step{
                kind="exists",target=name,
                text="Create the target.\nIn the Hierarchy, name it '"+name+"'.\nWhy: The lesson checks the object by name.",
                hint="SECRET hidden hint must stay hidden."
            });
            Lessons.SetTemporary(pack);
            var view=TutorLearningPanel.Capture();
            Assert.AreEqual("Create the target.",view.taskTitle);
            CollectionAssert.AreEqual(new[]{"In the Hierarchy, name it '"+name+"'."},view.taskHowTo);
            Assert.AreEqual("The lesson checks the object by name.",view.taskWhy);
            Assert.IsFalse(string.IsNullOrEmpty(view.objectiveId));
            Assert.AreEqual("scene-structure",view.validationIntent);
            Assert.AreEqual("auto",view.progressMode);
            Assert.IsTrue(view.progressAuto);
            Assert.IsFalse(view.progressMutation);
            Assert.AreEqual(0,Lessons.ProgressFor(Lessons.FindPack(pack.id)).index);
            Assert.IsFalse(JsonUtility.ToJson(view).Contains("SECRET"));
            Assert.IsFalse(view.rawHintDisclosed || view.hintTextIncluded);
            Assert.IsFalse(string.IsNullOrEmpty(view.highlightStatus));
            Assert.IsFalse(string.IsNullOrEmpty(view.highlightProvider));
        }

        [Test]
        public void VerifiedStepShowsPendingDoneThenAdvancesExactlyOnceAfterPulse()
        {
            var name=Unique("FlowTarget");
            using var fixture=new Fixture(name);
            var pack=Pack(Unique("overnight-flow"),new Lessons.Step{text="Create the target.",kind="exists",target=name});
            Lessons.SetTemporary(pack);
            var active=Lessons.FindPack(pack.id);
            Assert.AreEqual(0,Lessons.ProgressFor(active).index);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var obs));
            Assert.IsTrue(obs.passed);

            double t=100d;
            TutorLessonFlow.TestFrame(obs,t);
            var state=TutorLessonFlow.Current();
            Assert.AreEqual("pending",state.state);
            Assert.IsTrue(state.automaticEnabled);
            Assert.AreEqual(0,Lessons.ProgressFor(active).index,"Rendering must not write progress.");
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(t+TutorLessonFlow.DonePulseSeconds-0.05d));
            Assert.AreEqual(0,Lessons.ProgressFor(active).index);
            TutorLessonFlow.TestFrame(obs,t+0.45d);
            Assert.IsTrue(TutorLessonFlow.TestCommitDue(t+TutorLessonFlow.DonePulseSeconds));
            Assert.AreEqual(1,Lessons.ProgressFor(active).index);
            Assert.AreEqual(active.steps.Length,Lessons.ProgressFor(active).index);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(t+TutorLessonFlow.DonePulseSeconds+0.2d),"A repeated callback must not advance twice.");

            Lessons.Reload();
            Assert.AreEqual(1,Lessons.ProgressFor(Lessons.FindPack(pack.id)).index,"Durable progress must survive reload.");
        }

        [Test]
        public void AutomaticFlowAdvancesOneStepAtATimeAndNeverConfirmsReview()
        {
            var a=Unique("FlowA");
            var b=Unique("FlowB");
            using var fixture=new Fixture(a,b);
            Selection.activeGameObject=fixture.objects[0];
            var pack=Pack(Unique("overnight-flow"),new[]
            {
                new Lessons.Step{text="Create A.",kind="exists",target=a},
                new Lessons.Step{text="Create B.",kind="exists",target=b},
                new Lessons.Step{text="Explain your work.",kind="reviewCheckpoint",target=a}
            });
            Lessons.SetTemporary(pack);
            var active=Lessons.FindPack(pack.id);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var obs));
            double t=200d;
            TutorLessonFlow.TestFrame(obs,t);
            TutorLessonFlow.TestFrame(obs,t+0.5d);
            Assert.IsTrue(TutorLessonFlow.TestCommitDue(t+TutorLessonFlow.DonePulseSeconds));
            Assert.AreEqual(1,Lessons.ProgressFor(active).index,"Only one step advances per pulse.");
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var obs2));
            Assert.IsTrue(obs2.passed);
            TutorLessonFlow.TestFrame(obs2,t+1.0d);
            TutorLessonFlow.TestFrame(obs2,t+1.5d);
            Assert.IsTrue(TutorLessonFlow.TestCommitDue(t+1.0d+TutorLessonFlow.DonePulseSeconds));
            Assert.AreEqual(2,Lessons.ProgressFor(active).index,"Second verified step advances after its own pulse.");
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var reviewObs));
            Assert.IsTrue(reviewObs.review);
            TutorLessonFlow.TestFrame(reviewObs,t+2.0d);
            Assert.AreEqual("review",TutorLessonFlow.Current().state);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(t+20d));
            Assert.AreEqual(2,Lessons.ProgressFor(active).index,"Review must never be auto-confirmed.");
        }

        [Test]
        public void RegressionCancelsPendingAdvanceAndManualNextSkipsWait()
        {
            var a=Unique("FlowA");
            var b=Unique("FlowB");
            using var fixture=new Fixture(a,b);
            var pack=Pack(Unique("overnight-flow"),new[]
            {
                new Lessons.Step{text="Create A.",kind="exists",target=a},
                new Lessons.Step{text="Create B.",kind="exists",target=b}
            });
            Lessons.SetTemporary(pack);
            var active=Lessons.FindPack(pack.id);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var firstObs));
            TutorLessonFlow.TestFrame(firstObs,300d);
            Assert.AreEqual("pending",TutorLessonFlow.Current().state);
            UnityEngine.Object.DestroyImmediate(fixture.objects[0]);
            fixture.objects[0]=null;
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var regressed));
            Assert.IsFalse(regressed.passed);
            TutorLessonFlow.TestFrame(regressed,300.4d);
            Assert.AreEqual("idle",TutorLessonFlow.Current().state);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(300.9d));
            Assert.AreEqual(0,Lessons.ProgressFor(active).index);

            fixture.objects[0]=Target(a);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var restored));
            TutorLessonFlow.TestFrame(restored,301d);
            Assert.AreEqual("pending",TutorLessonFlow.Current().state);
            var oldTicket=restored.ToTicket();
            var controls=Lessons.CaptureLessonControls();
            Assert.IsTrue(controls.NextEnabled);
            Assert.IsTrue(Lessons.TryInvokeLessonControl(controls,"lessons.next"),"Manual Next skips the pending pulse.");
            Assert.AreEqual(1,Lessons.ProgressFor(active).index);
            Assert.IsFalse(Lessons.TryAutoAdvance(oldTicket),"A stale pending ticket must not advance again.");
            Assert.AreEqual(1,Lessons.ProgressFor(active).index);
        }

        [Test]
        public void BackPausesAutomaticProgressionUntilNextOrRegressionAndNewAction()
        {
            var a=Unique("FlowA");
            var b=Unique("FlowB");
            using var fixture=new Fixture(a,b);
            var pack=Pack(Unique("overnight-flow"),new[]
            {
                new Lessons.Step{text="Create A.",kind="exists",target=a},
                new Lessons.Step{text="Create B.",kind="exists",target=b}
            });
            Lessons.SetTemporary(pack);
            var active=Lessons.FindPack(pack.id);
            var controls=Lessons.CaptureLessonControls();
            Assert.IsTrue(Lessons.TryInvokeLessonControl(controls,"lessons.next"));
            Assert.AreEqual(1,Lessons.ProgressFor(active).index);
            controls=Lessons.CaptureLessonControls();
            Assert.IsTrue(controls.BackEnabled);
            Assert.IsTrue(Lessons.TryInvokeLessonControl(controls,"lessons.back"));
            Assert.AreEqual(0,Lessons.ProgressFor(active).index);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var passedBack));
            TutorLessonFlow.TestFrame(passedBack,400d);
            Assert.AreEqual("paused",TutorLessonFlow.Current().state);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(401d),"Back pauses automatic progression.");

            // A new valid action (here the condition regresses) clears the pause.
            UnityEngine.Object.DestroyImmediate(fixture.objects[0]);
            fixture.objects[0]=null;
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var regressed));
            TutorLessonFlow.TestFrame(regressed,402d);
            fixture.objects[0]=Target(a);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var restored));
            TutorLessonFlow.TestFrame(restored,403d);
            Assert.AreEqual("pending",TutorLessonFlow.Current().state);
            TutorLessonFlow.TestFrame(restored,403.5d);
            Assert.IsTrue(TutorLessonFlow.TestCommitDue(403d+TutorLessonFlow.DonePulseSeconds+0.02d));
            Assert.AreEqual(1,Lessons.ProgressFor(active).index);
        }

        [Test]
        public void ManualModeAndProfileIsolationPreventUnwantedAdvance()
        {
            using var fixture=new Fixture();
            var a=Unique("FlowA");
            fixture.objects=fixture.objects.Concat(new[]{Target(a)}).ToArray();
            var pack=Pack(Unique("overnight-flow"),new Lessons.Step{text="Create A.",kind="exists",target=a});
            Lessons.SetTemporary(pack);
            var active=Lessons.FindPack(pack.id);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var obs));
            TutorHub.AutoAdvance=false;
            TutorLessonFlow.TestFrame(obs,500d);
            Assert.AreEqual("manual",TutorLessonFlow.Current().state);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(502d));
            Assert.AreEqual(0,Lessons.ProgressFor(active).index);
            TutorHub.AutoAdvance=true;

            string ticketDeveloper=obs.developer;
            var ticket=obs.ToTicket();
            Lessons.ClearTemporary();
            string other=Unique("overnight-flow-other");
            Lessons.UseDeveloper(other);
            Lessons.SetTemporary(pack);
            Assert.AreEqual(0,Lessons.ProgressFor(Lessons.FindPack(pack.id)).index);
            Assert.IsFalse(Lessons.TryAutoAdvance(ticket),"A ticket from another learner profile is stale.");
            Assert.AreEqual(0,Lessons.ProgressFor(Lessons.FindPack(pack.id)).index);
            Assert.AreNotEqual(ticketDeveloper,Lessons.ActiveDeveloper);
            Lessons.ClearTemporary();
        }

        [Test]
        public void StaleUiHeartbeatCancelsPendingUntilFreshObservation()
        {
            var a=Unique("FlowA");
            using var fixture=new Fixture(a);
            var pack=Pack(Unique("overnight-flow"),new Lessons.Step{text="Create A.",kind="exists",target=a});
            Lessons.SetTemporary(pack);
            var active=Lessons.FindPack(pack.id);
            Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var obs));
            TutorLessonFlow.TestFrame(obs,600d);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(603d),"No commit when the lesson UI stopped painting.");
            Assert.AreEqual(0,Lessons.ProgressFor(active).index);
            // Returning UI starts a fresh pulse rather than committing immediately.
            TutorLessonFlow.TestFrame(obs,610d);
            Assert.IsFalse(TutorLessonFlow.TestCommitDue(610.2d));
            TutorLessonFlow.TestFrame(obs,610.6d);
            Assert.IsTrue(TutorLessonFlow.TestCommitDue(610d+TutorLessonFlow.DonePulseSeconds+0.02d));
            Assert.AreEqual(1,Lessons.ProgressFor(active).index);
        }
    }
}
