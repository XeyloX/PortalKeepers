using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Time-based, stale-safe progression for observable lesson checks.
    // Rendering only reports observations; durable progress is written once
    // by Lessons.TryAutoAdvance after a short DONE pulse.
    [InitializeOnLoad]
    public static class TutorLessonFlow
    {
        public const double DonePulseSeconds=0.9d;
        const double TickPendingSeconds=0.08d;
        const double TickIdleSeconds=0.25d;
        static double nextTickAt;
        // Explicit lifecycle, not paint cadence. The lesson view stays active
        // while it is open; repaint frequency cannot shorten or cancel a pulse.
        static bool viewActive;
        static bool simulatedClock;
        static bool tickRegistered;
        static string pendingKey="";
        static string observedKey="";
        static int observedIndex=-1;
        static double pendingSince;
        static AutoAdvanceTicket pendingTicket;
        static string pausedKey="";
        static bool pauseOnNext;
        static string state="inactive";
        static string message="";
        static string suppressKey="";
        static double suppressUntil;
        static int pendingIndex=-1;
        public sealed class Observation
        {
            public bool valid;
            public string developer="",storage="",packId="",packHash="",stepKind="",targetName="";
            public string scenePath="";
            public int index=-1;
            public long targetInstanceId,sceneHandle;
            public bool passed,busy,compiling,playMode,confirmationPending,closeConfirmationPending;
            public bool review,complete,prerequisiteBlocked;

            public string Key()
            {
                return developer+"|"+storage+"|"+packId+"|"+packHash+"|"+index+"|"+stepKind+"|"+targetName+"|"+targetInstanceId+"|"+sceneHandle+"|"+scenePath;
            }

            public bool EnvironmentReady()
            {
                return !busy && !compiling && !playMode && !confirmationPending && !closeConfirmationPending;
            }

            public string BlockedMessage()
            {
                if(playMode) return "Continuing pauses in Play Mode.";
                if(compiling) return "Continuing waits for Unity to finish updating.";
                if(busy) return "Continuing waits for the running check to finish.";
                if(confirmationPending||closeConfirmationPending) return "Resolve the open confirmation first.";
                return "Continuing waits for Unity to be ready.";
            }

            public AutoAdvanceTicket ToTicket()
            {
                return new AutoAdvanceTicket{
                    developer=developer,storage=storage,packId=packId,packHash=packHash,index=index,
                    stepKind=stepKind,targetName=targetName,targetInstanceId=targetInstanceId,
                    sceneHandle=sceneHandle,scenePath=scenePath
                };
            }
        }

        public sealed class AutoAdvanceTicket
        {
            public string developer="",storage="",packId="",packHash="",stepKind="",targetName="";
            public string scenePath="";
            public int index=-1;
            public long targetInstanceId,sceneHandle;
        }

        public sealed class Snapshot
        {
            public bool automaticEnabled;
            public string state="inactive";
            public string message="";
            public string key="";
            public int index=-1;
            public double remainingSeconds;
            public bool running;
        }

        static TutorLessonFlow()
        {
            EditorApplication.playModeStateChanged+=OnPlayModeChanged;
            EditorApplication.projectChanged+=OnContextChanged;
            EditorSceneManager.activeSceneChangedInEditMode+=OnSceneChanged;
            Undo.undoRedoPerformed+=OnUndo;
        }

        static void EnsureTick()
        {
            if(tickRegistered) return;
            EditorApplication.update+=Tick;
            tickRegistered=true;
        }

        static void StopTickIfIdle()
        {
            if(!tickRegistered) return;
            EditorApplication.update-=Tick;
            tickRegistered=false;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            CancelPendingOnly();
        }

        static void OnSceneChanged(Scene from,Scene to)
        {
            CancelPendingOnly();
        }

        static void OnUndo()
        {
            CancelPendingOnly();
        }

        static void OnContextChanged()
        {
            CancelPendingOnly();
        }

        static void CancelPendingOnly()
        {
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            if(state=="pending")
            {
                state="idle";
                message="";
            }
        }

        // Call when the lesson view opens (including after domain reload), and
        // false when it is left or closed. Lives outside OnGUI so progression
        // does not depend on repaint frequency or window focus.
        public static void SetViewActive(bool active)
        {
            if(!active)
            {
                NotifyUiInactive();
                return;
            }
            viewActive=true;
            nextTickAt=0d;
            EnsureTick();
        }

        public static bool ViewActive => viewActive;

        public static Snapshot Current()
        {
            var s=new Snapshot{
                automaticEnabled=TutorHub.AutoAdvance,state=state,message=message,key=observedKey,index=observedIndex
            };
            s.remainingSeconds=pendingKey.Length>0?Math.Max(0d,DonePulseSeconds-(EditorApplication.timeSinceStartup-pendingSince)):0d;
            s.running=pendingKey.Length>0;
            return s;
        }

        public static void ResetInactive()
        {
            viewActive=false;
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            pausedKey="";
            pauseOnNext=false;
            suppressKey="";
            suppressUntil=0;
            observedKey="";
            observedIndex=-1;
            state="inactive";
            message="";
            nextTickAt=0d;
            StopTickIfIdle();
        }

        public static void NotifyUiInactive()
        {
            viewActive=false;
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            nextTickAt=0d;
            if(state=="pending") { state="idle"; message=""; }
            StopTickIfIdle();
        }

        public static void NotifyContextChanged()
        {
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            pausedKey="";
            pauseOnNext=false;
            suppressKey="";
            suppressUntil=0;
            observedKey="";
            observedIndex=-1;
            state=viewActive?"idle":"inactive";
            message="";
            nextTickAt=0d;
            if(viewActive) EnsureTick(); else StopTickIfIdle();
        }

        public static void NotifyManualAdvance()
        {
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            pausedKey="";
            pauseOnNext=false;
            suppressKey="";
            suppressUntil=0;
            state="idle";
            message="";
            nextTickAt=0d;
            if(viewActive) EnsureTick();
        }

        public static void PauseAfterBack()
        {
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            pauseOnNext=true;
            state="paused";
            message="Automatic advance paused. Use Next to continue.";
            nextTickAt=0d;
            if(viewActive) EnsureTick();
        }

        static void Accept(Observation obs,double now,bool fromUi)
        {
            if(obs==null||!obs.valid||obs.complete)
            {
                if(obs!=null&&obs.valid&&obs.complete)
                {
                    CancelPendingOnly();
                    state="complete";
                    message="";
                }
                return;
            }
            string key=obs.Key();
            observedKey=key;
            observedIndex=obs.index;
            if(pauseOnNext)
            {
                pausedKey=key;
                pauseOnNext=false;
            }
            else if(pausedKey.Length>0&&!string.Equals(pausedKey,key,StringComparison.Ordinal))
            {
                pausedKey="";
            }
            if(!string.Equals(pendingKey,key,StringComparison.Ordinal)&&pendingKey.Length>0)
            {
                pendingKey="";
                pendingIndex=-1;
                pendingSince=0;
                pendingTicket=null;
            }
            if(!viewActive)
            {
                CancelPendingOnly();
                state="idle";
                message="";
                return;
            }
            if(!TutorHub.AutoAdvance)
            {
                CancelPendingOnly();
                pausedKey="";
                state="manual";
                message="Automatic advance is off in Settings.";
                return;
            }
            if(obs.review)
            {
                CancelPendingOnly();
                state="review";
                message="Review needs your explicit confirmation.";
                return;
            }
            if(obs.prerequisiteBlocked)
            {
                CancelPendingOnly();
                state="blocked";
                message="Complete the prerequisite lesson first.";
                return;
            }
            if(!obs.EnvironmentReady())
            {
                CancelPendingOnly();
                state="blocked";
                message=obs.BlockedMessage();
                return;
            }
            if(!obs.passed)
            {
                CancelPendingOnly();
                if(pausedKey.Length>0&&string.Equals(pausedKey,key,StringComparison.Ordinal)) pausedKey="";
                suppressKey="";
                suppressUntil=0;
                state="idle";
                message="";
                return;
            }
            if(pausedKey.Length>0&&string.Equals(pausedKey,key,StringComparison.Ordinal))
            {
                CancelPendingOnly();
                state="paused";
                message="Automatic advance paused. Use Next to continue.";
                return;
            }
            if(suppressKey.Length>0&&string.Equals(suppressKey,key,StringComparison.Ordinal)&&now<suppressUntil)
            {
                CancelPendingOnly();
                state="blocked";
                message="Automatic advance did not complete. Use Next to continue.";
                return;
            }
            if(pendingKey.Length==0||!string.Equals(pendingKey,key,StringComparison.Ordinal))
            {
                pendingKey=key;
                pendingIndex=obs.index;
                pendingSince=now;
                pendingTicket=obs.ToTicket();
            }
            state="pending";
            message="Continuing shortly.";
        }

        // Called from the lesson render path with the already evaluated state.
        public static void NoteUiFrame(LessonControlState controls,string stepKind,string targetName)
        {
            if(controls==null||!controls.Valid)
            {
                ResetInactive();
                return;
            }
            double now=EditorApplication.timeSinceStartup;
            viewActive=true;
            nextTickAt=0d;
            EnsureTick();
            var scene=SceneManager.GetActiveScene();
            var obs=new Observation{
                valid=true,
                developer=controls.Developer??"",
                storage=controls.Storage??"",
                packId=controls.PackId??"",
                packHash=controls.PackHash??"",
                index=controls.Index,
                stepKind=stepKind??controls.StepKind??"",
                targetName=targetName??"",
                targetInstanceId=controls.HighlightInstanceId,
                sceneHandle=TutorIdentity.SceneId(scene),
                scenePath=scene.IsValid()?(scene.path??""):"",
                passed=controls.Passed,
                busy=controls.Busy,
                compiling=controls.Compiling,
                playMode=controls.PlayMode,
                confirmationPending=controls.ConfirmationPending,
                closeConfirmationPending=controls.CloseConfirmationPending,
                review=controls.ReviewCheckpoint,
                complete=controls.Complete,
                prerequisiteBlocked=controls.PrerequisiteBlocked
            };
            Accept(obs,now,true);
        }

        static void Tick()
        {
            if(simulatedClock) return;
            TickAt(EditorApplication.timeSinceStartup);
        }

        static void TickAt(double now)
        {
            if(!tickRegistered||!viewActive) return;
            if(now<nextTickAt) return;
            nextTickAt=now+((pendingKey.Length>0||pausedKey.Length>0)?TickPendingSeconds:TickIdleSeconds);
            Observation obs=null;
            try
            {
                if(!Lessons.TryCaptureFlowObservation(out obs)) obs=null;
            }
            catch
            {
                obs=null;
            }
            if(obs==null||!obs.valid)
            {
                // A transient capture failure (for example during an asset
                // reload) must not deactivate the lesson view or stop pacing.
                // Keep the registered tick alive and retry on the next interval.
                CancelPendingOnly();
                nextTickAt=now+TickIdleSeconds;
                return;
            }
            Accept(obs,now,false);
            if(pendingKey.Length>0) CommitPending(now);
            nextTickAt=now+((pendingKey.Length>0||pausedKey.Length>0||state=="blocked")?TickPendingSeconds:TickIdleSeconds);
        }

        static bool CommitPending(double now)
        {
            if(pendingKey.Length==0||pendingTicket==null||pendingIndex<0) return false;
            if(!viewActive) return false;
            if(now-pendingSince<DonePulseSeconds) return false;
            var ticket=pendingTicket;
            string key=pendingKey;
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            Lessons.AutoAdvanceOutcome outcome=Lessons.AutoAdvanceOutcome.Stale;
            string detail="";
            try{outcome=Lessons.TryAutoAdvanceOutcome(ticket,out detail);}
            catch{outcome=Lessons.AutoAdvanceOutcome.SaveFailed;}
            switch(outcome)
            {
                case Lessons.AutoAdvanceOutcome.Advanced:
                    state="idle";
                    message="";
                    suppressKey="";
                    suppressUntil=0;
                    return true;
                case Lessons.AutoAdvanceOutcome.EnvironmentNotReady:
                    // Transient editor state is not a learner failure and is
                    // not suppressed. A fresh pulse starts when Unity is ready.
                    state="blocked";
                    message=string.IsNullOrEmpty(detail)?"Continuing waits for Unity to be ready.":detail;
                    suppressKey="";
                    suppressUntil=0;
                    return false;
                case Lessons.AutoAdvanceOutcome.SaveFailed:
                    state="blocked";
                    message="Could not save lesson progress. Use Next to try again.";
                    suppressKey=key;
                    suppressUntil=now+3.0d;
                    return false;
                case Lessons.AutoAdvanceOutcome.PrerequisiteRegressed:
                    state="blocked";
                    message=string.IsNullOrEmpty(detail)?"An earlier step changed. Use Back to review before continuing.":detail;
                    suppressKey="";
                    suppressUntil=0;
                    return false;
                default:
                    // Disabled/changed/regressed after the ticket was captured.
                    state="idle";
                    message="";
                    suppressKey="";
                    suppressUntil=0;
                    return false;
            }
        }

        internal static void TestReset()
        {
            ResetInactive();
            simulatedClock=false;
            nextTickAt=0d;
        }

        internal static void TestFrame(Observation obs,double now)
        {
            viewActive=true;
            simulatedClock=true;
            EnsureTick();
            Accept(obs,now,true);
            nextTickAt=now;
        }

        internal static bool TestCommitDue(double now)
        {
            return CommitPending(now);
        }

        internal static void TestTickAt(double now)
        {
            if(!viewActive) return;
            simulatedClock=true;
            nextTickAt=now;
            TickAt(now);
        }

        internal static void TestBack()
        {
            PauseAfterBack();
        }
    }
}
