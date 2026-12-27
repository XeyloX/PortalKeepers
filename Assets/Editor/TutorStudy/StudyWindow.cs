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
        private Dictionary<long,string> previous=new Dictionary<long,string>();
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
            var current=new Dictionary<long,string>();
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
                    current[TutorIdentity.ObjectId(other)]=(other.isTrigger || self.isTrigger?"trigger ":"collider ")+other.name;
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
        [SerializeField] private StudyNavigationState navigation = new StudyNavigationState();
        [SerializeField] private TutorSettingsDrawerState settingsDrawer = new TutorSettingsDrawerState();
        [NonSerialized] private TutorAccessibilitySession accessibility;
        [NonSerialized] private bool windowEnabled;
        private TutorAccessibilitySession Accessibility => accessibility ??= new TutorAccessibilitySession();
        private StudyNavigationState Navigation => navigation ?? (navigation = new StudyNavigationState());
        private TutorSettingsDrawerState SettingsDrawer => settingsDrawer ?? (settingsDrawer = new TutorSettingsDrawerState());
        private void OnEnable()
        {
            windowEnabled=true;
            accessibility = new TutorAccessibilitySession();
            if(navigation == null) navigation = new StudyNavigationState();
            if(settingsDrawer == null) settingsDrawer = new TutorSettingsDrawerState();
            if(Navigation.View == StudyView.Lessons) TutorLessonFlow.SetViewActive(true);
        }
        private void OnDisable()
        {
            windowEnabled=false;
            TutorVisualGuidance.ClearContext("study");
            TutorLessonFlow.NotifyUiInactive();
        }
        private void OnFocus()
        {
            // Refocusing an open Lesson view re-arms the verified-step pacing
            // heartbeat after editor reloads or another window took focus.
            if(windowEnabled && Navigation.View == StudyView.Lessons && !TutorLessonFlow.ViewActive)
                TutorLessonFlow.SetViewActive(true);
        }
        [MenuItem(TutorHub.OpenMenu, false, -100)]
        private static void Guided() => ShowView(true);
        public static string[] StateItems()
        {
            bool open=HasOpenInstances<StudyWindow>();
            bool focused=false;
            string view="closed";
            string settingsReturn=null;
            if(open){
                var existing=Resources.FindObjectsOfTypeAll<StudyWindow>().FirstOrDefault();
                if(existing!=null){
                    focused=UnityEditor.EditorWindow.focusedWindow==existing;
                    view=existing.Navigation.ViewName;
                    if(existing.Navigation.View == StudyView.Settings)
                        settingsReturn = existing.Navigation.ReturnView == StudyView.Lessons ? "lessons" : "review";
                }
            }
            var items=new List<string>{"window=Tutor Study","open="+(open?"true":"false"),"view="+view,"focused="+(focused?"true":"false")};
            if(!string.IsNullOrEmpty(settingsReturn)) items.Add("returnView="+settingsReturn);
            var flow=TutorLessonFlow.Current();
            items.Add("progressMode="+(flow.automaticEnabled?"auto":"manual"));
            items.Add("progressState="+flow.state);
            items.Add("progressViewActive="+(TutorLessonFlow.ViewActive?"true":"false"));
            try{
                var current=Lessons.Current();
                foreach(var value in current.items)
                    if(value.StartsWith("id=",StringComparison.Ordinal)||value.StartsWith("title=",StringComparison.Ordinal)||
                       value.StartsWith("selected=",StringComparison.Ordinal)||value.StartsWith("temporary=",StringComparison.Ordinal)||
                       value.StartsWith("index=",StringComparison.Ordinal)||value.StartsWith("total=",StringComparison.Ordinal)||
                       value.StartsWith("complete=",StringComparison.Ordinal)||value.StartsWith("kind=",StringComparison.Ordinal)||
                       value.StartsWith("target=",StringComparison.Ordinal)||value.StartsWith("step=",StringComparison.Ordinal)||
                       value.StartsWith("hintAvailable=",StringComparison.Ordinal)||value.StartsWith("hintRevealed=",StringComparison.Ordinal)||
                       value=="temporary=true")
                        items.Add(value);
            }catch(Exception e){ items.Add("lessonStatus=error:"+e.Message); }
            return items.ToArray();
        }
        public static string[] RemoteControl(string command)
        {
            string action=(command??"").Trim().ToLowerInvariant();
            if(action=="lessons" || action=="review") ShowView(action=="lessons");
            else if(action=="settings") ShowSettings();
            else if(action=="focus") FocusWindow();
            else if(action=="refresh"){
                if(HasOpenInstances<StudyWindow>()){
                    var existing=Resources.FindObjectsOfTypeAll<StudyWindow>().FirstOrDefault();
                    if(existing!=null) existing.Repaint();
                }
            }else throw new ArgumentException("Window control must be lessons, review, settings, focus or refresh.");
            return StateItems();
        }
        public static StudyWindow ShowView(bool lessonsView)
        {
            var window=GetWindow<StudyWindow>("Tutor Study");
            window.NavigateTo(lessonsView ? StudyView.Lessons : StudyView.Review);
            window.Show();
            window.Focus();
            window.Repaint();
            return window;
        }
        public static StudyWindow ShowLessons() => ShowView(true);
        public static StudyWindow ShowSettings()
        {
            var window=GetWindow<StudyWindow>("Tutor Study");
            window.NavigateTo(StudyView.Settings);
            window.Show();
            window.Focus();
            window.Repaint();
            return window;
        }
        public static StudyWindow ShowPreviousView()
        {
            var window=GetWindow<StudyWindow>("Tutor Study");
            window.ReturnFromSettings();
            window.Show();
            window.Focus();
            window.Repaint();
            return window;
        }
        public static StudyWindow FocusWindow()
        {
            var window=GetWindow<StudyWindow>("Tutor Study");
            window.Show();
            window.Focus();
            window.Repaint();
            return window;
        }
        private void NavigateTo(StudyView view)
        {
            var state=Navigation;
            if(state.View == view)
            {
                if(view == StudyView.Lessons) TutorLessonFlow.SetViewActive(true);
                return;
            }
            Lessons.CancelPendingUi();
            TutorLessonFlow.NotifyUiInactive();
            TutorVisualGuidance.ClearContext("study");
            state.Select(view);
            if(view == StudyView.Lessons) TutorLessonFlow.SetViewActive(true);
            Repaint();
        }
        private void ReturnFromSettings()
        {
            var state=Navigation;
            if(state.View != StudyView.Settings) return;
            Lessons.CancelPendingUi();
            TutorLessonFlow.NotifyUiInactive();
            TutorVisualGuidance.ClearContext("study");
            state.ReturnToPrevious();
            if(state.View == StudyView.Lessons) TutorLessonFlow.SetViewActive(true);
            Repaint();
        }
        private void OnInspectorUpdate() { if(windowEnabled) Repaint(); }
        private void OnGUI()
        {
            // A docked native view can deliver queued OnGUI callbacks after the
            // managed window has been closed/disabled. Never let those stale
            // callbacks cancel the active lesson flow or draw another window.
            if(!windowEnabled) return;
            var session = Accessibility;
            TutorAccessibilityUI.Begin(session, position.width);
            try
            {
                if(session.ConsumeCancel())
                {
                    if(Navigation.View == StudyView.Settings) ReturnFromSettings();
                    else Lessons.CancelPendingUi();
                }
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                try
                {
                    GUILayout.Space(12f);
                    GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                    try
                    {
                        var nav = Navigation;
                        TutorAccessibilityUI.TabRow(session, new List<TutorAccessibilityButton>
                        {
                            new TutorAccessibilityButton
                            {
                                Id = "study.tab.lessons", Label = "Lesson", Selected = nav.IsSelected(StudyView.Lessons),
                                OnClick = () => NavigateTo(StudyView.Lessons)
                            },
                            new TutorAccessibilityButton
                            {
                                Id = "study.tab.review", Label = "Review", Selected = nav.IsSelected(StudyView.Review),
                                OnClick = () => NavigateTo(StudyView.Review)
                            },
                            new TutorAccessibilityButton
                            {
                                Id = "study.tab.settings", Label = "Settings", Selected = nav.IsSelected(StudyView.Settings),
                                OnClick = () => { TutorSettingsWindow.CloseLegacyInstances(); NavigateTo(StudyView.Settings); }
                            }
                        });
                        TutorAccessibilityUI.Divider(session);
                        if(nav.View == StudyView.Settings)
                            TutorSettingsDrawer.Draw(session, SettingsDrawer, nav.ReturnLabel, () => ReturnFromSettings(), () => Repaint());
                        else if(nav.View == StudyView.Lessons) Lessons.Draw();
                        else
                        {
                            TutorVisualGuidance.ClearContext("study");
                            TutorLessonFlow.NotifyUiInactive();
                            Review.Draw();
                        }
                    }
                    finally
                    {
                        GUILayout.EndVertical();
                    }
                    GUILayout.Space(12f);
                }
                finally
                {
                    GUILayout.EndHorizontal();
                }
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