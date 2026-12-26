using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using System.Linq;

namespace TutorStudy
{
    // Sampled geometry only. No components are added to game objects.
    public sealed class ContactHistory
    {
        private Dictionary<int,string> previous=new Dictionary<int,string>();
        private readonly Queue<string> messages=new Queue<string>();
        public IEnumerable<string> Messages => messages;
        public string Changes {get;private set;}
        public void Reset(){ previous.Clear(); messages.Clear(); Changes=null; }
        private void Log(string text)
        {
            Changes=string.IsNullOrEmpty(Changes)?text:Changes+", "+text;
            if(messages.Count>=6) messages.Dequeue();
            messages.Enqueue(Time.time.ToString("F1")+"s  "+text);
        }
        public void Poll(GameObject target)
        {
            Changes=null;
            var current=new Dictionary<int,string>();
            if(target && target.activeInHierarchy)
            foreach(var self in target.GetComponents<Collider>())
            {
                if(!self.enabled) continue;
                var b=self.bounds;
                foreach(var other in Physics.OverlapBox(b.center,b.extents,Quaternion.identity,~0,QueryTriggerInteraction.Collide))
                {
                    if(other.gameObject==target || other.transform.IsChildOf(target.transform)) continue;
                    if(Physics.GetIgnoreLayerCollision(target.layer,other.gameObject.layer) || Physics.GetIgnoreCollision(self,other)) continue;
                    if(!Physics.ComputePenetration(self,self.transform.position,self.transform.rotation,
                        other,other.transform.position,other.transform.rotation,out _,out _)) continue;
                    current[other.GetInstanceID()]=(other.isTrigger || self.isTrigger?"trigger ":"collider ")+other.name;
                }
            }
            foreach(var pair in previous) if(!current.ContainsKey(pair.Key)) Log("Left "+pair.Value);
            foreach(var pair in current) if(!previous.ContainsKey(pair.Key)) Log("Overlapping "+pair.Value);
            previous=current;
        }
    }

    public sealed class StudyWindow : EditorWindow
    {
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Spaced Review")]
        private static void Open() => ShowView(false);
        [SerializeField] private bool lessons;
        [NonSerialized] private TutorAccessibilitySession accessibility;
        private TutorAccessibilitySession Accessibility => accessibility ??= new TutorAccessibilitySession();
        private void OnEnable() { accessibility = new TutorAccessibilitySession(); }
        [MenuItem(TutorHub.OpenMenu, false, -100)]
        private static void Guided() => ShowView(true);
        public static string[] StateItems()
        {
            bool open=HasOpenInstances<StudyWindow>();
            bool focused=false;
            string view="closed";
            if(open){
                var existing=Resources.FindObjectsOfTypeAll<StudyWindow>().FirstOrDefault();
                if(existing!=null){
                    focused=UnityEditor.EditorWindow.focusedWindow==existing;
                    view=existing.lessons?"lessons":"review";
                }
            }
            var items=new List<string>{"window=Tutor Study","open="+(open?"true":"false"),"view="+view,"focused="+(focused?"true":"false")};
            try{
                var current=Lessons.Current();
                foreach(var value in current.items)
                    if(value.StartsWith("id=",StringComparison.Ordinal)||value.StartsWith("index=",StringComparison.Ordinal)||
                       value.StartsWith("total=",StringComparison.Ordinal)||value.StartsWith("complete=",StringComparison.Ordinal)||
                       value.StartsWith("hintAvailable=",StringComparison.Ordinal)||value.StartsWith("hintRevealed=",StringComparison.Ordinal))
                        items.Add(value);
            }catch(Exception e){ items.Add("lessonStatus=error:"+e.Message); }
            return items.ToArray();
        }
        public static string[] RemoteControl(string command)
        {
            string action=(command??"").Trim().ToLowerInvariant();
            if(action=="lessons" || action=="review") ShowView(action=="lessons");
            else if(action=="focus") FocusWindow();
            else if(action=="refresh"){
                if(HasOpenInstances<StudyWindow>()){
                    var existing=Resources.FindObjectsOfTypeAll<StudyWindow>().FirstOrDefault();
                    if(existing!=null) existing.Repaint();
                }
            }else throw new ArgumentException("Window control must be lessons, review, focus or refresh.");
            return StateItems();
        }
        public static StudyWindow ShowView(bool lessonsView)
        {
            var window=GetWindow<StudyWindow>("Tutor Study");
            window.lessons=lessonsView;
            window.Show();
            window.Focus();
            window.Repaint();
            return window;
        }
        public static StudyWindow ShowLessons() => ShowView(true);
        public static StudyWindow FocusWindow()
        {
            var window=GetWindow<StudyWindow>("Tutor Study");
            window.Show();
            window.Focus();
            window.Repaint();
            return window;
        }
        private void OnInspectorUpdate() => Repaint();
        private void OnGUI()
        {
            var session = Accessibility;
            TutorAccessibilityUI.Begin(session, position.width);
            try
            {
                if(session.ConsumeCancel() && Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation();
                TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton>
                {
                    new TutorAccessibilityButton {Id = "study.nav.connection", Label = "AI Connection", Toolbar = true, OnClick = () => TutorConnectionWindow.Open()},
                    new TutorAccessibilityButton {Id = "study.nav.setup", Label = "Guided Setup", Toolbar = true, OnClick = () => TutorOnboardingWindow.Open()},
                    new TutorAccessibilityButton {Id = "study.nav.settings", Label = "Settings", Toolbar = true, OnClick = () => TutorSettingsWindow.Open()},
                    new TutorAccessibilityButton {Id = "study.nav.packs", Label = "Lesson Packs", Toolbar = true, OnClick = () => TutorLessonPackWindow.Open()},
                    new TutorAccessibilityButton {Id = "study.nav.refresh", Label = "Refresh", Toolbar = true, OnClick = Repaint}
                });
                TutorLearningPanel.DrawPreferences();
                TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton>
                {
                    new TutorAccessibilityButton
                    {
                        Id = "study.tab.lessons", Label = "Guided Lessons" + (lessons ? " (selected)" : ""), Selected = lessons, Toolbar = true,
                        OnClick = () => { if(!lessons && Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation(); lessons = true; }
                    },
                    new TutorAccessibilityButton
                    {
                        Id = "study.tab.review", Label = "Spaced Review" + (!lessons ? " (selected)" : ""), Selected = !lessons, Toolbar = true,
                        OnClick = () => { if(lessons && Lessons.ConfirmationPending) Lessons.CancelPendingConfirmation(); lessons = false; }
                    }
                });
                var learningView=TutorLearningPanel.Capture();
                TutorLearningPanel.DrawSummary(learningView,lessons);
                if(TutorHub.ShowEvidenceSummary && !TutorLearningPanel.CompactMode)
                    TutorAccessibilityUI.Banner(session, AccessibleStatus.Create(AccessibilityTone.Info,
                        "Primary learning view: objectives, live expected/actual validation, progress, evidence boundaries and spaced review together. Hidden hints and trust secrets are never shown here."));
                if(lessons) Lessons.Draw(); else Review.Draw();
            }
            finally
            {
                TutorAccessibilityUI.End(session);
            }
        }

        public static Review.Card[] Starter() => new[]{
            new Review.Card{
                id="starter-motion",concept="Movement",prompt="At 60 frames per second, how far should a constant 6 m/s walk move in one frame?",
                options=new[]{"6 metres","0.1 metres","360 metres"},answer=1,
                hints=new[]{"Find the duration of one frame.","Multiply metres per second by seconds per frame."},
                feedback=new[]{"That is the distance over a whole second.","Correct.","That multiplies speed by frame rate."},
                explanation="Six metres divided by sixty frames gives 0.1 metres per frame.",
                exercise="Predict the distance per frame at 30 FPS and explain why speed stays constant."},
            new Review.Card{
                id="starter-trigger",concept="Physics",prompt="What happens when a collider is marked as a trigger?",
                options=new[]{"It reports overlaps without blocking movement.","It always prevents objects from passing."},answer=0,
                hints=new[]{"Think of a pickup zone.","Separate detection from solid collision."},
                feedback=new[]{"Correct.","A solid wall uses a non-trigger collider."},
                explanation="Trigger colliders detect compatible overlaps. Physics setup determines which events are delivered.",
                exercise="Compare a solid wall with an invisible checkpoint and choose each collider mode."}
        };
    }
}