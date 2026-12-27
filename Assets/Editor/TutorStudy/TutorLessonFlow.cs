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
        const double UiFreshSeconds=0.75d;
        const double TickPendingSeconds=0.08d;
        const double TickIdleSeconds=0.25d;
        static double nextTickAt;
        static double lastUiSeen;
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
            public int index=-1,targetInstanceId,sceneHandle;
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
            public int index=-1,targetInstanceId,sceneHandle;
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
            StopTickIfIdle();
        }

        public static void NotifyUiInactive()
        {
            lastUiSeen=0;
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            if(state=="pending") { state="idle"; message=""; }
            StopTickIfIdle();
        }

        public static void NotifyContextChanged()
        {
            lastUiSeen=0;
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
            StopTickIfIdle();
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
        }

        static void MarkUiFrame(double now)
        {
            if(lastUiSeen>0&&now-lastUiSeen>UiFreshSeconds) CancelPendingOnly();
            lastUiSeen=now;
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
            bool uiFresh=fromUi||(lastUiSeen>0&&now-lastUiSeen<=UiFreshSeconds);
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
            if(!uiFresh)
            {
                CancelPendingOnly();
                state="idle";
                message="";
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
            double now=EditorApplication.timeSinceStartup;
            EnsureTick();
            MarkUiFrame(now);
            if(controls==null||!controls.Valid)
            {
                ResetInactive();
                return;
            }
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
                sceneHandle=scene.IsValid()?scene.handle:0,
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
            if(!tickRegistered) return;
            double now=EditorApplication.timeSinceStartup;
            if(now<nextTickAt) return;
            nextTickAt=now+((pendingKey.Length>0||pausedKey.Length>0)?TickPendingSeconds:TickIdleSeconds);
            Observation obs;
            try
            {
                if(!Lessons.TryCaptureFlowObservation(out obs)||obs==null||!obs.valid)
                {
                    ResetInactive();
                    return;
                }
            }
            catch
            {
                CancelPendingOnly();
                return;
            }
            Accept(obs,now,false);
            if(pendingKey.Length>0) CommitPending(now);
            nextTickAt=now+((pendingKey.Length>0||pausedKey.Length>0||state=="blocked")?TickPendingSeconds:TickIdleSeconds);
        }

        static bool CommitPending(double now)
        {
            if(pendingKey.Length==0||pendingTicket==null||pendingIndex<0) return false;
            bool freshUi=lastUiSeen>0&&now-lastUiSeen<=UiFreshSeconds;
            if(!freshUi||now-pendingSince<DonePulseSeconds) return false;
            var ticket=pendingTicket;
            string key=pendingKey;
            pendingKey="";
            pendingIndex=-1;
            pendingSince=0;
            pendingTicket=null;
            bool advanced=false;
            try{advanced=Lessons.TryAutoAdvance(ticket);}
            catch{advanced=false;}
            if(advanced)
            {
                state="idle";
                message="";
                suppressKey="";
                suppressUntil=0;
            }
            else
            {
                state="blocked";
                message="Automatic advance did not complete. Use Next to continue.";
                suppressKey=key;
                suppressUntil=now+3.0d;
            }
            return advanced;
        }

        internal static void TestReset()
        {
            ResetInactive();
            lastUiSeen=0;
            nextTickAt=0;
        }

        internal static void TestFrame(Observation obs,double now)
        {
            EnsureTick();
            MarkUiFrame(now);
            Accept(obs,now,true);
            nextTickAt=now;
        }

        internal static bool TestCommitDue(double now)
        {
            return CommitPending(now);
        }

        internal static void TestBack()
        {
            PauseAfterBack();
        }
    }
}
