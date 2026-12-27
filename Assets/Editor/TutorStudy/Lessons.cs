using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    public static class Lessons
    {
        [Serializable] public class Pack
        {
            public string id,title,requires;
            public Step[] steps;
        }
        [Serializable] public class Step
        {
            public string text,target,component,kind,hint;
            public string[] alternatives;
            public bool expected;
            public Vector3 position;
            public float tolerance;
            public string value,property;
        }
        [Serializable] public class Check
        {
            public bool passed;
            public string detail;
        }
        [Serializable] private class LegacyStep
        {
            public string text,target,component,kind,hint;
            public string[] alternatives;
            public bool expected;
            public Vector3 position;
            public float tolerance;
        }
        [Serializable] private class LegacyPack
        {
            public string id,title,requires;
            public LegacyStep[] steps;
        }
        [Serializable] public class Progress
        {
            public string id,version;
            public int index;
            public bool hint;
        }
        [Serializable] public class Book
        {
            public string selected;
            public List<Progress> items=new List<Progress>();
            public Progress For(Pack pack)
            {
                using var hash=SHA256.Create();
                string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pack))));
                var entry=items.Find(x=>x.id==pack.id && x.version==key);
                if(entry==null && pack.steps.All(s=>LegacyKinds.Contains(s.kind) && string.IsNullOrEmpty(s.value) && string.IsNullOrEmpty(s.property))){
                    var old=new LegacyPack{id=pack.id,title=pack.title,requires=pack.requires,steps=pack.steps.Select(s=>new LegacyStep{
                        text=s.text,target=s.target,component=s.component,kind=s.kind,hint=s.hint,alternatives=s.alternatives,
                        expected=s.expected,position=s.position,tolerance=s.tolerance}).ToArray()};
                    string legacy=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(old))));
                    var previous=items.Find(x=>x.id==pack.id && x.version==legacy);
                    if(previous!=null){entry=new Progress{id=pack.id,version=key,index=previous.index,hint=previous.hint};items.Add(entry);}
                }
                if(entry==null){entry=new Progress{id=pack.id,version=key};items.Add(entry);}
                return entry;
            }
        }
        [Serializable] private class TemporaryRecord
        {
            public int schema=1;
            public Pack[] items;
        }
        private static readonly string Root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        private static readonly string FileName=Path.Combine(Root,"UserSettings","TutorLessons-v1.json");
        private const int MaxTemporaryBytes=131072;
        private static readonly string[] LegacyKinds={"exists","selected","active","component","enabled","trigger","position","saved"};
        private static readonly string[] Kinds=LegacyKinds.Concat(new[]{"tag","layer","parent","componentAbsent","scale","rotation","prefabInstance","script","mesh","property","asset","folder","package","inputSystem","sceneOpen","scriptAsset","inputAction","inputBinding","inputComposite","reviewCheckpoint"}).ToArray();
        private static string activeFile=FileName;
        public static string ActiveDeveloper {get; private set;}="default";
        public static string ActiveDeveloperStorage => activeFile;
        public static string ActiveTemporaryStorage => TemporaryFile;
        private static string TemporaryFile => Path.Combine(Path.GetDirectoryName(activeFile) ?? Path.Combine(Root,"UserSettings"),
            Path.GetFileNameWithoutExtension(activeFile)+"-temporary.json");
        private static Pack[] packs;
        private static Pack temporary;
        private static Book book;
        private static string problem;
        private static Vector2 scroll;
        private static readonly ConfirmationModel confirmation = new ConfirmationModel();
        private static readonly ConfirmationModel closeConfirmation = new ConfirmationModel();
        private static readonly LessonDetailsState details = new LessonDetailsState();
        private static Pack pendingPack;
        private static int pendingIndex=-1;
        private static string confirmationNotice;
        private static Vector2 welcomeScroll;
        public static Pack[] Starter() => new[]{
            new Pack{id="first-object",title="Build a checkpoint",steps=new[]{
                new Step{text="In a practice scene, create a cube and name it Checkpoint.",kind="exists",target="Checkpoint",hint="Use GameObject > 3D Object > Cube and rename the object in the Hierarchy."},
                new Step{text="Select Checkpoint in the Hierarchy.",kind="selected",target="Checkpoint",hint="Select the scene object, not a prefab asset."},
                new Step{text="Set its world position to (0, 1, 0).",kind="position",target="Checkpoint",position=Vector3.up,tolerance=.01f,hint="The Inspector shows local coordinates. Check whether a parent changes the world position."}}},
            new Pack{id="trigger-zone",title="Detect an overlap",requires="first-object",steps=new[]{
                new Step{text="Give Checkpoint a box or sphere collider.",kind="component",target="Checkpoint",component="BoxCollider",alternatives=new[]{"SphereCollider"},hint="A new cube already has a Box Collider."},
                new Step{text="Enable Is Trigger on its collider.",kind="trigger",expected=true,target="Checkpoint",component="BoxCollider",alternatives=new[]{"SphereCollider"},hint="Find the checkbox on the Collider component. A trigger detects overlaps."}}}
        };
        private static bool ValidLessonId(string id)
        {
            if(string.IsNullOrWhiteSpace(id) || id.Length>64 || string.Equals(id,"none",StringComparison.OrdinalIgnoreCase)) return false;
            foreach(char c in id)
                if(!(char.IsLetterOrDigit(c) || c=='.' || c=='_' || c=='-')) return false;
            return true;
        }
        public static Pack[] Validate(Pack[] input)
        {
            if(input==null || input.Length==0) throw new InvalidDataException("No lessons");
            var ids=new HashSet<string>();
            foreach(var p in input){
                if(p==null || !ValidLessonId(p.id) || !ids.Add(p.id) || string.IsNullOrWhiteSpace(p.title) ||
                    p.steps==null || p.steps.Length<1 || p.steps.Length>100) throw new InvalidDataException("Invalid or duplicate lesson");
                foreach(var s in p.steps)
                    if(s==null || !Kinds.Contains(s.kind) || string.IsNullOrWhiteSpace(s.text) ||
                        (s.kind!="saved" && s.kind!="inputSystem" && s.kind!="reviewCheckpoint" && string.IsNullOrWhiteSpace(s.target)) ||
                        (new[]{"component","trigger","enabled","componentAbsent","script","property"}.Contains(s.kind) && string.IsNullOrWhiteSpace(s.component)) ||
                        (s.kind=="property" && string.IsNullOrWhiteSpace(s.property)) ||
                        (new[]{"tag","layer","prefabInstance","script","mesh"}.Contains(s.kind) && string.IsNullOrWhiteSpace(s.value)) ||
                        (s.kind=="property" && s.value==null) ||
                        (new[]{"inputAction","inputBinding","inputComposite"}.Contains(s.kind) && (string.IsNullOrWhiteSpace(s.property) || string.IsNullOrWhiteSpace(s.value))) ||
                        (s.kind=="inputComposite" && (s.alternatives==null || s.alternatives.Length==0 || s.alternatives.Any(x=>string.IsNullOrEmpty(x) || x.IndexOf('=')<=0))) ||
                        s.tolerance<0 || float.IsNaN(s.tolerance) || float.IsInfinity(s.tolerance))
                        throw new InvalidDataException("Invalid check in "+p.id);
            }
            foreach(var p in input){
                var seen=new HashSet<string>();
                var node=p;
                while(!string.IsNullOrEmpty(node.requires)){
                    if(!seen.Add(node.id)) throw new InvalidDataException("Circular prerequisite in "+p.id);
                    node=input.FirstOrDefault(x=>x.id==node.requires)??throw new InvalidDataException("Unknown prerequisite in "+p.id);
                }
            }
            return input;
        }
        private static GameObject[] Matches(string name)
        {
            var scene=SceneManager.GetActiveScene();
            if(!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(name)) return Array.Empty<GameObject>();
            return scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true))
                .Where(t=>name.Contains("/")?AnimationUtility.CalculateTransformPath(t,null)==name:t.name==name)
                .Select(t=>t.gameObject).ToArray();
        }
        private static string autoHighlightKey;
        public static void ResetAutoHighlight()
        {
            autoHighlightKey=null;
            TutorVisualGuidance.ClearContext("study");
        }
        internal static UnityEngine.Object HighlightTargetFor(Step step)
        {
            if(step==null) return null;
            if(new[]{"asset","folder","scriptAsset","inputAction","inputBinding","inputComposite"}.Contains(step.kind))
                return AssetDatabase.LoadMainAssetAtPath(step.target);
            if(new[]{"saved","package","inputSystem","sceneOpen","reviewCheckpoint"}.Contains(step.kind)) return null;
            var objects=Matches(step.target);
            return objects.Length==1?objects[0]:null;
        }
        public static bool TryAutoHighlight(Pack pack, int index)
        {
            if(pack==null || index<0 || index>=pack.steps.Length) return false;
            if(EditorApplication.isPlayingOrWillChangePlaymode || !TutorHub.TrustedHighlightAllowed)
            {
                autoHighlightKey=null;
                return false;
            }
            var step=pack.steps[index];
            if(step==null) return false;
            UnityEngine.Object target=HighlightTargetFor(step);
            if(target==null) return false;
            string key=ActiveDeveloper+"|"+pack.id+"|"+index+"|"+step.kind+"|"+step.target+"|"+TutorIdentity.ObjectId(target);
            if(key==autoHighlightKey) return false;
            autoHighlightKey=key;
            return true;
        }

        public enum AutoAdvanceOutcome { Advanced, EnvironmentNotReady, Stale, SaveFailed, PrerequisiteRegressed }

        private static string AutoAdvanceEnvironmentBlocker()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return "Continuing pauses in Play Mode.";
            if(EditorApplication.isCompiling || EditorApplication.isUpdating) return "Continuing waits for Unity to finish updating.";
            if(LessonControlsBusy()) return "Continuing waits for the running check to finish.";
            if(confirmation.Pending || closeConfirmation.Pending) return "Resolve the open confirmation first.";
            return null;
        }

        public static bool TryAutoAdvance(TutorLessonFlow.AutoAdvanceTicket ticket)
        {
            return TryAutoAdvanceOutcome(ticket,out _)==AutoAdvanceOutcome.Advanced;
        }

        // Revalidates every part of the pending ticket. Environment blockers are
        // distinguished from a stale/regressed ticket and from a durable save
        // failure so the flow never reports a transient Editor state as failure.
        public static AutoAdvanceOutcome TryAutoAdvanceOutcome(TutorLessonFlow.AutoAdvanceTicket ticket,out string detail)
        {
            detail="";
            if(ticket==null || !TutorHub.AutoAdvance) return AutoAdvanceOutcome.Stale;
            string environment=AutoAdvanceEnvironmentBlocker();
            if(!string.IsNullOrEmpty(environment)){detail=environment;return AutoAdvanceOutcome.EnvironmentNotReady;}
            Pack active=null;
            try{
                active=ResolveActivePack(out bool hasPack);
                if(!hasPack || active==null || book==null) return AutoAdvanceOutcome.Stale;
            }catch{return AutoAdvanceOutcome.Stale;}
            if(!string.Equals(ActiveDeveloper,ticket.developer ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            if(!string.Equals(ActiveDeveloperStorage,ticket.storage ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            if(!string.Equals(active.id,ticket.packId ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            if(!string.Equals(PackHash(active),ticket.packHash ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            var progress=book.For(active);
            if(progress==null || progress.index!=ticket.index || progress.index<0 || progress.index>=active.steps.Length) return AutoAdvanceOutcome.Stale;
            Step step=active.steps[progress.index];
            if(step==null || step.kind=="reviewCheckpoint") return AutoAdvanceOutcome.Stale;
            if(!string.Equals(step.kind ?? "",ticket.stepKind ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            if(!string.Equals(step.target ?? "",ticket.targetName ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            if(PrerequisitePending(active)) return AutoAdvanceOutcome.Stale;
            var scene=SceneManager.GetActiveScene();
            if(!scene.IsValid() || !scene.isLoaded) return AutoAdvanceOutcome.EnvironmentNotReady;
            if(TutorIdentity.SceneId(scene)!=ticket.sceneHandle) return AutoAdvanceOutcome.Stale;
            if(!string.Equals(scene.path ?? "",ticket.scenePath ?? "",StringComparison.Ordinal)) return AutoAdvanceOutcome.Stale;
            var target=HighlightTargetFor(step);
            long targetId=TutorIdentity.ObjectId(target);
            if(targetId!=ticket.targetInstanceId) return AutoAdvanceOutcome.Stale;
            var check=Evaluate(step);
            if(check==null || !check.passed) return AutoAdvanceOutcome.Stale;
            string earlierFailure=EarlierStepFailure(active,progress.index);
            if(!string.IsNullOrEmpty(earlierFailure)){detail=earlierFailure;return AutoAdvanceOutcome.PrerequisiteRegressed;}
            int previousIndex=progress.index;
            bool previousHint=progress.hint;
            progress.index++;
            progress.hint=false;
            try{
                Save();
            }catch(Exception){
                progress.index=previousIndex;
                progress.hint=previousHint;
                detail="Could not save lesson progress.";
                return AutoAdvanceOutcome.SaveFailed;
            }
            ClearPendingConfirmation();
            ClearCloseConfirmation();
            return AutoAdvanceOutcome.Advanced;
        }

        public static bool TryCaptureFlowObservation(out TutorLessonFlow.Observation obs)
        {
            obs=new TutorLessonFlow.Observation();
            try{
                var pack=ResolveActivePack(out bool hasPack);
                if(!hasPack || pack==null || book==null) return false;
                var progress=book.For(pack);
                if(progress==null) return false;
                progress.index=Mathf.Clamp(progress.index,0,pack.steps.Length);
                bool complete=progress.index>=pack.steps.Length;
                Step step=complete?null:pack.steps[progress.index];
                Check result=step!=null?EvaluateWithPrerequisites(pack,progress.index):null;
                var controls=BuildLessonControlState(pack,progress,step,result,LessonControlsBusy(),PrerequisitePending(pack),complete);
                var scene=SceneManager.GetActiveScene();
                obs.valid=true;
                obs.developer=controls.Developer??"";
                obs.storage=controls.Storage??"";
                obs.packId=controls.PackId??"";
                obs.packHash=controls.PackHash??"";
                obs.index=controls.Index;
                obs.stepKind=step!=null?(step.kind??""):"";
                obs.targetName=step!=null?(step.target??""):"";
                obs.targetInstanceId=controls.HighlightInstanceId;
                obs.sceneHandle=TutorIdentity.SceneId(scene);
                obs.scenePath=scene.IsValid()?(scene.path??""):"";
                obs.passed=controls.Passed;
                obs.busy=controls.Busy;
                obs.compiling=controls.Compiling;
                obs.playMode=controls.PlayMode;
                obs.confirmationPending=controls.ConfirmationPending;
                obs.closeConfirmationPending=controls.CloseConfirmationPending;
                obs.review=controls.ReviewCheckpoint;
                obs.complete=controls.Complete;
                obs.prerequisiteBlocked=controls.PrerequisiteBlocked;
                return true;
            }catch{
                obs=new TutorLessonFlow.Observation();
                return false;
            }
        }

        private static string PackHash(Pack pack)
        {
            using var hash=SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(pack))));
        }

        // Revalidate observable prerequisite facts before DONE/advance. UI-only
        // checks such as selection and learner-attested review checkpoints are
        // intentionally excluded; every other earlier check must still hold.
        private static string EarlierStepFailure(Pack pack,int beforeIndex)
        {
            if(pack==null || pack.steps==null) return null;
            int limit=Mathf.Clamp(beforeIndex,0,pack.steps.Length);
            for(int i=0;i<limit;i++)
            {
                var step=pack.steps[i];
                if(step==null || string.IsNullOrEmpty(step.kind) || step.kind=="selected" || step.kind=="reviewCheckpoint") continue;
                Check check;
                try{check=Evaluate(step);}
                catch(Exception e){check=new Check{passed=false,detail=e.Message};}
                if(check.passed) continue;
                string target=string.IsNullOrWhiteSpace(step.target)?step.kind:step.target;
                string detail=string.IsNullOrWhiteSpace(check.detail)?"The earlier condition is no longer met.":check.detail;
                return "Earlier step "+(i+1)+" ("+target+") is no longer valid: "+detail+" Fix that step with Back before continuing. Nothing was changed automatically.";
            }
            return null;
        }

        public static Check EvaluateWithPrerequisites(Pack pack,int index)
        {
            if(pack==null || pack.steps==null || index<0 || index>=pack.steps.Length)
                return new Check{passed=false,detail="Invalid lesson step."};
            Check current=Evaluate(pack.steps[index]);
            if(!current.passed) return current;
            string earlier=EarlierStepFailure(pack,index);
            return string.IsNullOrEmpty(earlier)?current:new Check{passed=false,detail=earlier};
        }

        internal static Func<bool> BusyOverrideForTest;
        private static bool LessonControlsBusy() => (BusyOverrideForTest!=null && BusyOverrideForTest()) || TutorAutomation.AutomationActive || VirtualInput.Busy || PhysicalInput.Busy;

        private static LessonControlState BuildLessonControlState(Pack pack, Progress progress, Step step, Check result, bool busy, bool prerequisiteBlocked, bool complete)
        {
            var state=new LessonControlState{
                Valid=pack!=null && progress!=null && pack.steps!=null,
                PackId=pack!=null?pack.id:"",
                PackHash=pack!=null?PackHash(pack):"",
                Developer=ActiveDeveloper??"",
                Storage=ActiveDeveloperStorage??"",
                Index=progress!=null?progress.index:-1,
                StepKind=step!=null?step.kind:"",
                Temporary=pack!=null && ReferenceEquals(pack,temporary),
                ReviewCheckpoint=step!=null && step.kind=="reviewCheckpoint",
                Passed=result!=null && result.passed,
                HintAvailable=step!=null && !string.IsNullOrWhiteSpace(step.hint),
                HintRevealed=progress!=null && progress.hint,
                BackAvailable=progress!=null && progress.index>0,
                NextAvailable=step!=null && step.kind!="reviewCheckpoint" && result!=null && result.passed,
                Busy=busy,
                Compiling=EditorApplication.isCompiling || EditorApplication.isUpdating,
                PlayMode=EditorApplication.isPlayingOrWillChangePlaymode,
                ConfirmationPending=confirmation.Pending,
                CloseConfirmationPending=closeConfirmation.Pending,
                Complete=complete,
                PrerequisiteBlocked=prerequisiteBlocked
            };
            var target=HighlightTargetFor(step);
            state.HighlightAvailable=target!=null;
            state.HighlightInstanceId=TutorIdentity.ObjectId(target);
            return state;
        }

        private static bool SameControlSnapshot(LessonControlState first, LessonControlState second)
        {
            if(first==null || second==null) return first==second;
            return first.Valid==second.Valid &&
                string.Equals(first.PackId,second.PackId,StringComparison.Ordinal) &&
                string.Equals(first.PackHash,second.PackHash,StringComparison.Ordinal) &&
                string.Equals(first.Developer,second.Developer,StringComparison.Ordinal) &&
                string.Equals(first.Storage,second.Storage,StringComparison.Ordinal) &&
                first.Temporary==second.Temporary &&
                first.Index==second.Index &&
                string.Equals(first.StepKind,second.StepKind,StringComparison.Ordinal) &&
                first.HighlightInstanceId==second.HighlightInstanceId &&
                first.ReviewCheckpoint==second.ReviewCheckpoint &&
                first.Passed==second.Passed &&
                first.HintAvailable==second.HintAvailable &&
                first.HintRevealed==second.HintRevealed &&
                first.HighlightAvailable==second.HighlightAvailable &&
                first.BackAvailable==second.BackAvailable &&
                first.NextAvailable==second.NextAvailable &&
                first.Busy==second.Busy &&
                first.Compiling==second.Compiling &&
                first.PlayMode==second.PlayMode &&
                first.ConfirmationPending==second.ConfirmationPending &&
                first.CloseConfirmationPending==second.CloseConfirmationPending &&
                first.Complete==second.Complete &&
                first.PrerequisiteBlocked==second.PrerequisiteBlocked;
        }

        public static LessonControlState CaptureLessonControls()
        {
            Pack pack=null;
            Progress progress=null;
            try{
                pack=ResolveActivePack(out bool hasPack);
                if(!hasPack || pack==null || book==null) return new LessonControlState();
                progress=book.For(pack);
                progress.index=Mathf.Clamp(progress.index,0,pack.steps.Length);
            }catch{return new LessonControlState();}
            bool complete=progress.index>=pack.steps.Length;
            Step step=complete?null:pack.steps[progress.index];
            Check result=step!=null?EvaluateWithPrerequisites(pack,progress.index):null;
            return BuildLessonControlState(pack,progress,step,result,LessonControlsBusy(),PrerequisitePending(pack),complete);
        }

        // Shared guarded action for all four stable lesson controls. A click
        // captured against an older lesson/hash/index/condition is ignored.
        public static bool TryInvokeLessonControl(LessonControlState snapshot, string controlId)
        {
            if(snapshot==null || !snapshot.Valid || string.IsNullOrEmpty(controlId)) return false;
            Pack active=null;
            try{
                active=ResolveActivePack(out bool hasPack);
                if(!hasPack || active==null || book==null) return false;
            }catch{return false;}
            if(!string.Equals(active.id,snapshot.PackId,StringComparison.Ordinal)) return false;
            if(!string.Equals(ActiveDeveloper,snapshot.Developer,StringComparison.Ordinal)) return false;
            if(!string.Equals(ActiveDeveloperStorage,snapshot.Storage,StringComparison.Ordinal)) return false;
            if(!string.Equals(PackHash(active),snapshot.PackHash,StringComparison.Ordinal)) return false;
            var progress=book.For(active);
            int total=active.steps.Length;
            if(progress.index!=snapshot.Index || progress.index<0 || progress.index>=total) return false;
            var step=active.steps[progress.index];
            if(step==null) return false;
            var current=BuildLessonControlState(active,progress,step,EvaluateWithPrerequisites(active,progress.index),LessonControlsBusy(),PrerequisitePending(active),false);
            if(current.Temporary!=snapshot.Temporary) return false;
            switch(controlId)
            {
                case "lessons.hint":
                    if(!snapshot.HintEnabled || !current.HintEnabled) return false;
                    progress.hint=true;
                    Save();
                    return true;
                case "lessons.highlight":
                    if(!snapshot.HighlightEnabled || !current.HighlightEnabled) return false;
                    var target=HighlightTargetFor(step);
                    long targetId=TutorIdentity.ObjectId(target);
                    if(target==null || targetId!=snapshot.HighlightInstanceId || targetId!=current.HighlightInstanceId) return false;
                    return TutorVisualGuidance.Reveal(target);
                case "lessons.back":
                    if(!snapshot.BackEnabled || !current.BackEnabled || current.Index<=0) return false;
                    progress.index--;
                    progress.hint=false;
                    Save();
                    ClearPendingConfirmation();
                    ClearCloseConfirmation();
                    TutorLessonFlow.PauseAfterBack();
                    return true;
                case "lessons.next":
                    if(!snapshot.NextEnabled || !current.NextEnabled) return false;
                    if(step.kind=="reviewCheckpoint")
                        return RequestReviewCheckpointConfirmation(active,progress.index);
                    if(!EvaluateWithPrerequisites(active,progress.index).passed) return false;
                    progress.index++;
                    progress.hint=false;
                    Save();
                    ClearPendingConfirmation();
                    ClearCloseConfirmation();
                    TutorLessonFlow.NotifyManualAdvance();
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryPracticeAgain(LessonControlState snapshot)
        {
            if(snapshot==null || !snapshot.Valid) return false;
            if(LessonControlsBusy() || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            Pack active=null;
            try{
                active=ResolveActivePack(out bool hasPack);
                if(!hasPack || active==null || book==null) return false;
            }catch{return false;}
            if(!string.Equals(active.id,snapshot.PackId,StringComparison.Ordinal)) return false;
            if(!string.Equals(PackHash(active),snapshot.PackHash,StringComparison.Ordinal)) return false;
            if(!string.Equals(ActiveDeveloper,snapshot.Developer,StringComparison.Ordinal)) return false;
            if(!string.Equals(ActiveDeveloperStorage,snapshot.Storage,StringComparison.Ordinal)) return false;
            var progress=book.For(active);
            if(progress.index<active.steps.Length) return false;
            progress.index=0;
            progress.hint=false;
            Save();
            ClearPendingConfirmation();
            ClearCloseConfirmation();
            TutorLessonFlow.NotifyManualAdvance();
            return true;
        }
        public static Func<Step,Check> OptionalInputCheck;
        public static Check Evaluate(Step s)
        {
            Check Result(bool ok,string text)=>new Check{passed=ok,detail=ok?"Verified":text};
            if(s.kind=="reviewCheckpoint") return Result(false,"External review required. Ask your tutor to inspect your work and explain your implementation before continuing.");
            if(s.kind=="inputAction" || s.kind=="inputBinding" || s.kind=="inputComposite"){
return OptionalInputCheck!=null?OptionalInputCheck(s):Result(false,"Install a supported Input System package.");
            }
            if(s.kind=="package"){
                var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name==s.target);
                return Result(package!=null && (string.IsNullOrEmpty(s.value) || package.version==s.value || package.version.StartsWith(s.value+".",StringComparison.Ordinal)),"Install the required package/version: "+s.target);
            }
            if(s.kind=="inputSystem"){
#if ENABLE_INPUT_SYSTEM
                return Result(true,"");
#else
                return Result(false,"Enable the new Input System in Player settings and restart Unity.");
#endif
            }
            if(s.kind=="sceneOpen"){
                var scene=SceneManager.GetActiveScene();
                return Result(scene.IsValid() && scene.isLoaded && scene.path==s.target && !EditorApplication.isPlayingOrWillChangePlaymode,"Open the expected scene in Edit mode.");
            }
            if(s.kind=="asset" || s.kind=="folder" || s.kind=="scriptAsset"){
                var path=s.target;
                if(string.IsNullOrEmpty(path) || !path.StartsWith("Assets/",StringComparison.Ordinal) || path.Split('/').Any(p=>p==".." || p=="."))
                    return Result(false,"Use a project-relative Assets/ path.");
                if(s.kind=="scriptAsset"){
                    var script=AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                    var type=script?script.GetClass():null;
                    return Result(type!=null && (string.IsNullOrEmpty(s.value) || type.Name==s.value || type.FullName==s.value),"Missing or uncompiled script.");
                }
                return Result(s.kind=="folder"?AssetDatabase.IsValidFolder(path):AssetDatabase.LoadMainAssetAtPath(path)!=null,"Missing asset or folder.");
            }
            if(s.kind=="saved"){
                var scene=SceneManager.GetActiveScene();
                return Result(!scene.isDirty && !string.IsNullOrEmpty(scene.path),"Save the active scene.");
            }
            var matches=Matches(s.target);
            if(matches.Length!=1) return Result(false,matches.Length==0?"No matching scene object.":"More than one match. Use a full hierarchy path.");
            var go=matches[0];
            switch(s.kind){
                case "exists": return Result(true,"");
                case "selected": return Result(Selection.activeGameObject==go,"Select "+s.target);
                case "active": return Result(go.activeInHierarchy==s.expected,"Check the object and its parents.");
                case "position": return Result(Vector3.Distance(s.position,go.transform.position)<=s.tolerance,"Current world position "+go.transform.position.ToString("F2"));
                case "scale": return Result(Vector3.Distance(s.position,go.transform.localScale)<=s.tolerance,"Check local scale.");
                case "rotation": return Result(Quaternion.Angle(Quaternion.Euler(s.position),go.transform.localRotation)<=s.tolerance,"Check local rotation.");
                case "tag": return Result(go.tag==s.value,"Check tag.");
                case "layer": return Result(LayerMask.LayerToName(go.layer)==s.value,"Check layer.");
                case "parent":
                    var parents=Matches(s.value);
                    return Result(string.IsNullOrEmpty(s.value)?go.transform.parent==null:parents.Length==1 && go.transform.parent==parents[0].transform,"Check parent.");
                case "prefabInstance": return Result(PrefabUtility.IsPartOfPrefabInstance(go) && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go)==s.value,"Check prefab source.");
                case "mesh":
                    var meshShape = TutorPrimitiveIdentity.Assess(go, s.value, s.alternatives, false);
                    return new Check {
                        passed = meshShape.passed,
                        detail = meshShape.passed ? (meshShape.alternative || meshShape.fallback ? meshShape.detail : "Verified") : meshShape.detail
                    };
            }
            var accepted=new HashSet<string>(s.alternatives??Array.Empty<string>()){s.component};
            var found=go.GetComponents<Component>().Where(c=>c && (accepted.Contains(c.GetType().Name)||accepted.Contains(c.GetType().FullName))).ToArray();
            if(s.kind=="componentAbsent") return Result(found.Length==0,"Remove the specified component.");
            if(found.Length==0) return Result(false,"Missing "+string.Join(" or ",accepted));
            if(s.kind=="script") return Result(!string.IsNullOrWhiteSpace(s.value) && found.OfType<MonoBehaviour>().Any(b=>AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(b))==s.value),"Check attached script.");
            if(s.kind=="property"){
                if(found.Length!=1) return Result(false,"Select an unambiguous component type.");
                if(string.IsNullOrWhiteSpace(s.property)) return Result(false,"Specify a serialized property.");
                using var serialized=new SerializedObject(found[0]);
                var p=serialized.FindProperty(s.property);
                if(p==null) return Result(false,"Missing serialized property.");
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                bool ok=false;
                switch(p.propertyType){
                    case SerializedPropertyType.Boolean: ok=bool.TryParse(s.value,out var b) && p.boolValue==b; break;
                    case SerializedPropertyType.Integer: ok=long.TryParse(s.value,System.Globalization.NumberStyles.Integer,culture,out var n) && p.longValue==n; break;
                    case SerializedPropertyType.Float: ok=double.TryParse(s.value,System.Globalization.NumberStyles.Float,culture,out var f) && Math.Abs(p.doubleValue-f)<=s.tolerance; break;
                    case SerializedPropertyType.String: ok=p.stringValue==s.value; break;
                    case SerializedPropertyType.Vector3: ok=Vector3.Distance(p.vector3Value,s.position)<=s.tolerance; break;
                    case SerializedPropertyType.Vector2: ok=Vector2.Distance(p.vector2Value,new Vector2(s.position.x,s.position.y))<=s.tolerance; break;
                    case SerializedPropertyType.Enum: ok=p.enumValueIndex>=0 && p.enumValueIndex<p.enumNames.Length && p.enumNames[p.enumValueIndex]==s.value; break;
                    case SerializedPropertyType.ObjectReference:
                        var reference=p.objectReferenceValue;
                        var targets=Matches(s.value);
                        ok=s.value=="null"?reference==null && !TutorIdentity.HasSerializedReferenceId(p):
                            reference!=null && (s.value!=null && s.value.StartsWith("Assets/",StringComparison.Ordinal)?AssetDatabase.GetAssetPath(reference)==s.value:
                            targets.Length==1 && (reference==targets[0] || reference is Component c && c.gameObject==targets[0]));
                        break;
                }
                return Result(ok,"Check serialized property "+s.property+".");
            }
            if(s.kind=="trigger") return Result(found.OfType<Collider>().Any(c=>c.enabled && c.isTrigger==s.expected),"Check Enabled and Is Trigger.");
            if(s.kind=="enabled") return Result(found.Any(c=>c is Behaviour b?b.enabled==s.expected:c is Collider col?col.enabled==s.expected:c is Renderer r && r.enabled==s.expected),"Check the component's enabled state.");
            return Result(s.kind=="component","Unknown check");
        }
        public static void Reload()
        {
            ClearPendingConfirmation();
            ClearCloseConfirmation();
            details.Reset();
            temporary=null;
            autoHighlightKey=null;
            TutorLessonFlow.NotifyContextChanged();
            try{
                var folder=Path.Combine(Root,"TutorialPacks","Lessons");
                var custom=Directory.Exists(folder)?Directory.GetFiles(folder,"*.json").OrderBy(x=>x).Select(f=>JsonUtility.FromJson<Pack>(File.ReadAllText(f))).ToArray():Array.Empty<Pack>();
                packs=Validate(Starter().Concat(custom).ToArray());
                book=ProgressStore.Load<Book>(activeFile,ProgressStore.ValidBook);
                if(book?.items==null || book.items.Any(x=>x==null)) throw new InvalidDataException("Unreadable lesson progress");
                problem=null;
                LoadTemporary();
            }catch(Exception e){temporary=null;problem=e.Message;}
        }
        private static void Save()
        {
            ProgressStore.Save(activeFile,book,ProgressStore.ValidBook);
        }
        public static string[] Catalog()
        {
            if(packs==null && problem==null) Reload();
            if(problem!=null) throw new InvalidDataException(problem);
            return packs.Select(p=>p.id+" "+book.For(p).index+"/"+p.steps.Length).ToArray();
        }
        public static void UseDeveloper(string developer)
        {
            string id=(developer??"").Trim();
            string target;
            if(id.Length==0){
                id="default"; target=FileName;
            }else{
                if(id.Length>64 || !id.All(c=>char.IsLetterOrDigit(c)||c=='.'||c=='_'||c=='-'||c=='@'))
                    throw new ArgumentException("Developer id must be 1-64 portable characters.");
                using var hash=SHA256.Create();
                string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes("tutor-developer:"+id))).Replace("-","").Substring(0,16).ToLowerInvariant();
                target=Path.Combine(Root,"UserSettings","TutorTeaching-Profiles","TutorLessons-"+key+".json");
            }
            if(ActiveDeveloper==id && activeFile==target) return;
            ClearPendingConfirmation();
            ClearCloseConfirmation();
            details.Reset();
            ActiveDeveloper=id; activeFile=target;
            temporary=null; packs=null; book=null; problem=null;
            autoHighlightKey=null;
            Reload();
        }
        public static Pack FindPack(string id)
        {
            Catalog();
            var pack=(temporary!=null && temporary.id==id?temporary:null) ?? packs.FirstOrDefault(p=>p.id==id);
            return pack ?? throw new ArgumentException("Unknown lesson");
        }
        public static Progress ProgressFor(Pack pack)=>book.For(pack);
        public static bool PrerequisitePending(Pack pack)
        {
            if(string.IsNullOrEmpty(pack.requires)) return false;
            var previous=packs.FirstOrDefault(p=>p.id==pack.requires);
            return previous!=null && book.For(previous).index<previous.steps.Length;
        }
        public static int ProgressEntryCount()=>book?.items?.Count??0;
        public static bool TemporaryActive => temporary!=null;
        private static Pack ClonePack(Pack pack) => string.IsNullOrEmpty(JsonUtility.ToJson(pack)) ? null : JsonUtility.FromJson<Pack>(JsonUtility.ToJson(pack));
        private static bool SamePack(Pack first,Pack second)
        {
            if(first==null || second==null) return false;
            return string.Equals(JsonUtility.ToJson(first),JsonUtility.ToJson(second),StringComparison.Ordinal);
        }
        private static bool ValidTemporaryRecord(TemporaryRecord record)=>
            record!=null && record.schema==1 && record.items!=null && record.items.Length==1 && record.items[0]!=null;
        private static bool SafeTemporaryPack(Pack pack)
        {
            if(pack==null) return false;
            try{
                Validate(packs.Concat(new[]{pack}).ToArray());
                if(packs.Any(p=>string.Equals(p.requires,pack.id,StringComparison.Ordinal))) return false;
                return Encoding.UTF8.GetByteCount(JsonUtility.ToJson(pack))<=MaxTemporaryBytes;
            }catch{return false;}
        }
        private static void LoadTemporary()
        {
            temporary=null;
            string path=TemporaryFile;
            try{
                if(!File.Exists(path)) return;
                foreach(string candidate in new[]{path,path+".tmp",path+".previous"}){
                    if(!File.Exists(candidate)) continue;
                    var info=new FileInfo(candidate);
                    if(info.Length>MaxTemporaryBytes*2+4096) return;
                }
                var record=ProgressStore.Load<TemporaryRecord>(path,ValidTemporaryRecord,false);
                if(!ValidTemporaryRecord(record) || !SafeTemporaryPack(record.items[0])) return;
                temporary=ClonePack(record.items[0]);
            }catch{temporary=null;}
        }
        private static void DeleteTemporaryFiles()
        {
            string path=TemporaryFile;
            Exception first=null;
            foreach(string candidate in new[]{path,path+".tmp",path+".previous"}){
                try{if(File.Exists(candidate)) File.Delete(candidate);}
                catch(Exception e){first??=e;}
            }
            if(first!=null) throw new IOException("Could not remove the saved temporary lesson.",first);
        }
        public static string SetTemporary(Pack pack)
        {
            Catalog();
            if(pack==null || string.IsNullOrWhiteSpace(pack.id)) throw new ArgumentException("Temporary lesson is required.");
            string raw=JsonUtility.ToJson(pack);
            if(Encoding.UTF8.GetByteCount(raw)>MaxTemporaryBytes) throw new ArgumentException("Temporary lesson is too large to save safely.");
            Pack copy=ClonePack(pack);
            Validate(packs.Concat(new[]{copy}).ToArray());
            if(packs.Any(p=>string.Equals(p.requires,copy.id,StringComparison.Ordinal)))
                throw new InvalidDataException("A saved lesson depends on this temporary lesson id.");
            var record=new TemporaryRecord{schema=1,items=new[]{copy}};
            ProgressStore.Save(TemporaryFile,record,ValidTemporaryRecord);
            temporary=copy;
            ClearPendingConfirmation();
            ClearCloseConfirmation();
            details.Reset();
            ResetAutoHighlight();
            TutorLessonFlow.NotifyContextChanged();
            return copy.id;
        }
        public static void ClearTemporary()
        {
            ClearPendingConfirmation();
            ClearCloseConfirmation();
            details.Reset();
            temporary=null;
            ResetAutoHighlight();
            DeleteTemporaryFiles();
            TutorLessonFlow.NotifyContextChanged();
        }
        public static string Select(string id)
        {
            Catalog();
            var pack=packs.FirstOrDefault(p=>p.id==id) ?? throw new ArgumentException("Unknown lesson");
            ClearCloseConfirmation();
            details.Reset();
            if(temporary!=null){
                ClearPendingConfirmation();
                temporary=null;
                ResetAutoHighlight();
                DeleteTemporaryFiles();
            }
            if(book.selected!=pack.id) ClearPendingConfirmation();
            book.selected=pack.id;
            Save();
            ResetAutoHighlight();
            TutorLessonFlow.NotifyContextChanged();
            return pack.id;
        }
        public sealed class LibraryLesson
        {
            public string id,title,progress,prerequisite;
            public int index,total;
            public bool selected,complete,available;
        }
        public static LibraryLesson[] Library()
        {
            Catalog();
            var list=new List<LibraryLesson>();
            foreach(var pack in packs){
                var progress=book.For(pack);
                int index=Mathf.Clamp(progress.index,0,pack.steps.Length);
                bool complete=index>=pack.steps.Length;
                var previous=packs.FirstOrDefault(p=>p.id==pack.requires);
                bool pending=previous!=null && book.For(previous).index<previous.steps.Length;
                list.Add(new LibraryLesson{
                    id=pack.id,title=pack.title,index=index,total=pack.steps.Length,complete=complete,
                    selected=string.Equals(book.selected,pack.id,StringComparison.Ordinal),
                    prerequisite=string.IsNullOrEmpty(pack.requires)?"none":pack.requires+(pending?" (incomplete)":" (complete)"),
                    available=!pending,
                    progress=complete?"Complete":index==0?"Not started":"In progress - step "+(index+1)+" of "+pack.steps.Length
                });
            }
            return list.ToArray();
        }
        public static void SaveProgress()=>Save();
        private static Pack ResolveActivePack(out bool hasPack)
        {
            Catalog();
            hasPack=false;
            if(temporary!=null){hasPack=true;return temporary;}
            if(book==null || string.IsNullOrWhiteSpace(book.selected)) return null;
            var pack=packs.FirstOrDefault(p=>p.id==book.selected);
            hasPack=pack!=null;
            return pack;
        }
        public sealed class CurrentLesson
        {
            public string[] items;
            public string detail;
        }
        public static CurrentLesson Current()
        {
            var pack=ResolveActivePack(out bool hasPack);
            if(!hasPack || pack==null){
                return new CurrentLesson{
                    items=new[]{
                        "id=none","title=No lesson selected","selected=false","index=0","total=0","complete=false",
                        "prerequisite=none","temporary=false","kind=","step=","hintAvailable=false","hintRevealed=false"
                    },
                    detail="Lesson none: no lesson selected. Ask your AI tutor to start or resume a lesson, or open the optional lesson library."
                };
            }
            bool isTemporary=ReferenceEquals(pack,temporary);
            var progress=book.For(pack);
            int total=pack.steps.Length;
            int index=Mathf.Clamp(progress.index,0,total);
            bool complete=index>=total;
            var previous=packs.FirstOrDefault(p=>p.id==pack.requires);
            bool previousPending=previous!=null && book.For(previous).index<previous.steps.Length;
            var items=new List<string>{
                "id="+pack.id,
                "title="+pack.title,
                "selected="+((isTemporary || book.selected==pack.id)?"true":"false"),
                "index="+index,
                "total="+total,
                "complete="+(complete?"true":"false"),
                "prerequisite="+(string.IsNullOrEmpty(pack.requires)?"none":pack.requires+(previousPending?" (incomplete)":" (complete)")),
                "temporary="+(isTemporary?"true":"false")
            };
            if(!complete){
                var step=pack.steps[index];
                items.Add("step="+step.text);
                items.Add("kind="+step.kind);
                if(!string.IsNullOrWhiteSpace(step.target)) items.Add("target="+step.target);
                items.Add("verify=action check with lesson="+pack.id+" index="+index);
                items.Add("hintAvailable="+(!string.IsNullOrWhiteSpace(step.hint)?"true":"false"));
                items.Add("hintRevealed="+(progress.hint?"true":"false"));
                if(progress.hint && !string.IsNullOrWhiteSpace(step.hint)) items.Add("hint="+step.hint);
            }
            string detail="Lesson "+pack.id+" ("+pack.title+"): "+(complete?"complete":"step "+(index+1)+" of "+total)+(isTemporary?" [temporary]":"");
            if(previousPending) detail+="; prerequisite "+previous.id+" is incomplete";
            return new CurrentLesson{items=items.ToArray(),detail=detail};
        }
        public static Check Inspect(string id,int index)
        {
            Catalog();
            var pack=(temporary!=null && temporary.id==id?temporary:null) ??
                packs.FirstOrDefault(x=>x.id==id) ?? throw new ArgumentException("Unknown lesson");
            if(index<0 || index>=pack.steps.Length) throw new ArgumentException("Invalid step");
            return Evaluate(pack.steps[index]);
        }
        public static bool ConfirmationPending => confirmation.Pending;
        public static bool CloseConfirmationPending => closeConfirmation.Pending;
        public static bool DetailsExpanded => details.Expanded;
        public static string ConfirmationNotice => confirmationNotice ?? "";
        public static bool RequestCloseTemporary()
        {
            if(temporary==null || string.IsNullOrWhiteSpace(temporary.id)) return false;
            if(LessonControlsBusy() || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            if(confirmation.Pending) ClearPendingConfirmation();
            string key="close|"+temporary.id;
            return closeConfirmation.Request(key,"Close this temporary lesson? Your previous lesson stays selected.");
        }
        public static bool CancelCloseTemporary()
        {
            return closeConfirmation.Cancel();
        }
        public static bool ConfirmCloseTemporary()
        {
            if(temporary==null || !closeConfirmation.Pending) return false;
            if(LessonControlsBusy() || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            string key="close|"+temporary.id;
            if(!string.Equals(closeConfirmation.Key,key,StringComparison.Ordinal))
            {
                closeConfirmation.Invalidate();
                return false;
            }
            if(!closeConfirmation.Confirm(key)) return false;
            ClearTemporary();
            return true;
        }
        public static bool CancelPendingUi()
        {
            if(closeConfirmation.Pending) return CancelCloseTemporary();
            if(confirmation.Pending) return CancelPendingConfirmation();
            return false;
        }
        public static bool RequestReviewCheckpointConfirmation()
        {
            if(!TryCurrentStep(out var pack,out var progress)) return false;
            return RequestReviewCheckpointConfirmation(pack,progress.index);
        }
        public static bool RequestReviewCheckpointConfirmation(Pack pack,int index)
        {
            if(pack==null || pack.steps==null || index<0 || index>=pack.steps.Length) return false;
            var step=pack.steps[index];
            if(step==null || step.kind!="reviewCheckpoint" || LessonControlsBusy() || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            Pack active=null;
            try{active=ResolveActivePack(out bool hasPack); if(!hasPack) active=null;}catch{return false;}
            if(active==null || !SamePack(active,pack)) return false;
            ClearCloseConfirmation();
            string key=pack.id+"|"+index;
            if(!confirmation.Request(key,"Confirm that your tutor reviewed your work. This is a learner attestation, not automated verification.")) return false;
            pendingPack=pack;
            pendingIndex=index;
            confirmationNotice=null;
            return true;
        }
        public static bool CancelPendingConfirmation()
        {
            bool cancelled=confirmation.Cancel();
            pendingPack=null;
            pendingIndex=-1;
            if(cancelled) confirmationNotice=confirmation.LastNotice;
            return cancelled;
        }
        public static bool ConfirmPendingReview()
        {
            if(!confirmation.Pending || pendingPack==null || pendingIndex<0 || pendingIndex>=pendingPack.steps.Length) return false;
            var step=pendingPack.steps[pendingIndex];
            if(step==null || step.kind!="reviewCheckpoint" || LessonControlsBusy() || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            Pack active=null;
            try{active=ResolveActivePack(out bool hasPack); if(!hasPack) active=null;}catch{active=null;}
            var progress=active!=null && SamePack(active,pendingPack) ? book.For(active) : null;
            if(progress==null || progress.index!=pendingIndex)
            {
                ClearPendingConfirmation();
                return false;
            }
            string key=pendingPack.id+"|"+pendingIndex;
            if(!confirmation.Confirm(key)) return false;
            progress.index++;
            progress.hint=false;
            Save();
            pendingPack=null;
            pendingIndex=-1;
            confirmationNotice=confirmation.LastNotice;
            TutorLessonFlow.NotifyManualAdvance();
            return true;
        }
        private static bool TryCurrentStep(out Pack pack,out Progress progress)
        {
            pack=null; progress=null;
            try {
                pack=ResolveActivePack(out bool hasPack);
                if(!hasPack || pack==null || book==null) {pack=null;return false;}
            } catch { pack=null; return false; }
            progress=book.For(pack);
            return progress.index>=0 && progress.index<pack.steps.Length && pack.steps[progress.index]!=null;
        }
        private static void ClearPendingConfirmation()
        {
            if(confirmation.Pending) confirmation.Invalidate();
            pendingPack=null;
            pendingIndex=-1;
            confirmationNotice=null;
        }
        private static void ClearCloseConfirmation()
        {
            if(closeConfirmation.Pending) closeConfirmation.Invalidate();
        }
        private const string StarterPrompt="Help me learn in this Unity project with Tutor Study. Read my current lesson and progress first. If no lesson is active, ask what I want to learn and create one short, hands-on lesson for this project. Give me one step at a time, wait for my attempt, and explain any failed check in plain language. Ask for my approval before changing anything in Unity.";
        private static void DrawCloseConfirmation(TutorAccessibilitySession session, bool environmentReady)
        {
            if(!(TemporaryActive && closeConfirmation.Pending)) return;
            GUILayout.Space(8);
            TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Warning,"Close this temporary lesson? Your previous lesson stays selected."));
            TutorAccessibilityUI.ButtonRow(session,new List<TutorAccessibilityButton>{
                new TutorAccessibilityButton{Id="lessons.confirm-close",Label="Close lesson",Enabled=environmentReady,OnClick=()=>{ConfirmCloseTemporary();}},
                new TutorAccessibilityButton{Id="lessons.cancel-close",Label="Keep lesson",Enabled=environmentReady,Toolbar=true,OnClick=()=>{CancelCloseTemporary();}}
            });
        }
        private static void DrawWelcome(TutorAccessibilitySession session)
        {
            welcomeScroll=TutorAccessibilityUI.BeginScrollView(welcomeScroll);
            try{
                TutorAccessibilityUI.Label(session,"Learn with your AI tutor",bold:true);
                TutorAccessibilityUI.Label(session,"No lesson is active yet. Your AI tutor can create a short, hands-on lesson for this project. Tutor Study works with the AI client you already use; it does not chat by itself and never changes your project without your approval.");
                GUILayout.Space(6);
                TutorAccessibilityUI.Label(session,"Optional starter prompt (select and copy into your AI assistant):",muted:true);
                TutorAccessibilityUI.SelectableText(session,StarterPrompt,72f);
                TutorAccessibilityUI.Label(session,"If you already have a lesson, ask your tutor to resume it. Built-in demos are in the optional lesson library, and your saved progress is kept.",muted:true);
                GUILayout.Space(6);
                TutorAccessibilityUI.ButtonRow(session,new List<TutorAccessibilityButton>{
                    new TutorAccessibilityButton{Id="lessons.empty.connection",Label="AI Connection",OnClick=()=>TutorConnectionWindow.Open()},
                    new TutorAccessibilityButton{Id="lessons.empty.setup",Label="Guided Setup",OnClick=()=>TutorOnboardingWindow.Open()},
                    new TutorAccessibilityButton{Id="lessons.empty.library",Label="Lesson library",OnClick=()=>TutorLessonLibraryWindow.Open()}
                });
            }finally{TutorAccessibilityUI.EndScrollView();}
        }
        public static void Draw()
        {
            var session=TutorAccessibilityUI.Active;
            if(session!=null && session.ConsumeCancel()) CancelPendingUi();
            string progressNotice=ProgressStore.Notice;
            string confirmNotice=confirmationNotice;
            if(packs==null && problem==null) Reload();
            if(problem!=null){
                TutorVisualGuidance.ClearContext("study");
                TutorLessonFlow.ResetInactive();
                if(!string.IsNullOrEmpty(progressNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,progressNotice));
                if(!string.IsNullOrEmpty(confirmNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,confirmNotice));
                TutorAccessibilityUI.Banner(session,AccessibleStatus.Create(AccessibilityTone.Error,"Lessons could not be loaded. Ask your AI tutor to check the lesson files."));
                if(TutorAccessibilityUI.Button(session,"lessons.reload","Try again")) Reload();
                return;
            }
            Pack pack=null;
            try { pack=ResolveActivePack(out bool hasPack); if(!hasPack) pack=null; }
            catch(Exception){
                TutorVisualGuidance.ClearContext("study");
                TutorLessonFlow.ResetInactive();
                if(!string.IsNullOrEmpty(progressNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,progressNotice));
                if(!string.IsNullOrEmpty(confirmNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,confirmNotice));
                TutorAccessibilityUI.Banner(session,AccessibleStatus.Create(AccessibilityTone.Error,"Lessons could not be loaded. Ask your AI tutor to check the lesson files."));
                if(TutorAccessibilityUI.Button(session,"lessons.reload","Try again")) Reload();
                return;
            }
            if(pack==null){
                TutorVisualGuidance.ClearContext("study");
                TutorLessonFlow.ResetInactive();
                if(!string.IsNullOrEmpty(progressNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,progressNotice));
                if(!string.IsNullOrEmpty(confirmNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,confirmNotice));
                DrawWelcome(session);
                return;
            }
            var progress=book.For(pack);
            progress.index=Mathf.Clamp(progress.index,0,pack.steps.Length);
            bool busy=LessonControlsBusy();
            bool prerequisiteBlocked=PrerequisitePending(pack);
            bool complete=progress.index>=pack.steps.Length;
            Step step=complete?null:pack.steps[progress.index];
            Check result=step!=null?EvaluateWithPrerequisites(pack,progress.index):null;
            if(!complete && !prerequisiteBlocked) details.Sync(pack.id,progress.index);
            var controls=BuildLessonControlState(pack,progress,step,result,busy,prerequisiteBlocked,complete);
            bool environmentReady=!busy && !EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorApplication.isPlayingOrWillChangePlaymode;
            if(!complete && !prerequisiteBlocked && step!=null)
                TutorVisualGuidance.SetLessonContext(pack,progress.index,step);
            else
                TutorVisualGuidance.ClearContext("study");
            TutorLessonFlow.NoteUiFrame(controls,step!=null?step.kind:"",step!=null?step.target:"");

            // Fixed header outside the scrolling step body. The four toolbar
            // slots are always emitted for an active lesson and only Enabled
            // changes with lesson state.
            TutorAccessibilityUI.Label(session,pack.title,bold:true);
            GUILayout.Space(4);
            TutorAccessibilityUI.Progress(session,complete?pack.steps.Length-1:progress.index,pack.steps.Length);
            GUILayout.Space(6);
            TutorAccessibilityUI.LessonToolbar(session,new List<TutorAccessibilityButton>{
                new TutorAccessibilityButton{Id="lessons.hint",Label="Hint",Toolbar=true,Enabled=controls.HintEnabled,OnClick=()=>TryInvokeLessonControl(controls,"lessons.hint")},
                new TutorAccessibilityButton{Id="lessons.highlight",Label="Highlight",Toolbar=true,Enabled=controls.HighlightEnabled,OnClick=()=>TryInvokeLessonControl(controls,"lessons.highlight")},
                new TutorAccessibilityButton{Id="lessons.back",Label="Back",Toolbar=true,Enabled=controls.BackEnabled,OnClick=()=>TryInvokeLessonControl(controls,"lessons.back")},
                new TutorAccessibilityButton{Id="lessons.next",Label="Next",Enabled=controls.NextEnabled,OnClick=()=>TryInvokeLessonControl(controls,"lessons.next")}
            });
            GUILayout.Space(6);
            var afterToolbarState=CaptureLessonControls();
            if(!SameControlSnapshot(controls,afterToolbarState))
            {
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                return;
            }

            scroll=TutorAccessibilityUI.BeginScrollView(scroll);
            try{
                if(!string.IsNullOrEmpty(progressNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,progressNotice));
                if(!string.IsNullOrEmpty(confirmNotice))
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,confirmNotice));
                if(EditorApplication.isCompiling || EditorApplication.isUpdating)
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,"Unity is updating scripts. Lesson actions return when compilation finishes."));
                else if(EditorApplication.isPlayingOrWillChangePlaymode)
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,"Exit Play Mode when you are ready to continue."));
                if(busy){
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,"An automated check is running. You can cancel it safely."));
                    if(TutorAccessibilityUI.Button(session,"lessons.cancel-busy","Cancel running check",toolbar:true)){
                        try { LocalBridge.StopDependentOperations("Cancelled by learner."); }
                        catch(Exception) { }
                    }
                    GUILayout.Space(4);
                }
                if(prerequisiteBlocked){
                    var pre=packs.FirstOrDefault(p=>p.id==pack.requires);
                    string prerequisiteTitle=pre!=null?pre.title:pack.requires;
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,"Complete \"" + prerequisiteTitle + "\" first. You can open it from the lesson library or ask your tutor to resume it."));
                    if(TemporaryActive){
                        GUILayout.Space(6);
                        TutorAccessibilityUI.ButtonRow(session,new List<TutorAccessibilityButton>{
                            new TutorAccessibilityButton{Id="lessons.close-menu",Label="Close lesson…",Toolbar=true,Enabled=environmentReady && !confirmation.Pending && !closeConfirmation.Pending,OnClick=()=>{RequestCloseTemporary();}}
                        });
                    }
                    DrawCloseConfirmation(session,environmentReady);
                    return;
                }
                if(complete){
                    TutorTeaching.Assessment doneAssess=null;
                    try{doneAssess=TutorTeaching.Assess(pack.id,pack.steps.Length-1);}catch(Exception){}
                    bool evidencePending=doneAssess!=null && doneAssess.evidencePending;
                    TutorAccessibilityUI.Label(session,evidencePending?"Steps finished - evidence pending":"Lesson complete",bold:true);
                    if(evidencePending){
                        TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Warning,
                            "The setup steps are finished, but required evidence is still missing: "+string.Join(", ",doneAssess.missingEvidence??new string[0])+". Review confirmation is not gameplay proof; ask your tutor to guide the missing implementation or Play Mode runtime check."));
                        TutorAccessibilityUI.Label(session,TutorLearningPanel.EvidenceLabel(doneAssess.implementationEvidence)+" implementation; "+
                            TutorLearningPanel.EvidenceLabel(doneAssess.runtimeEvidence)+" runtime; "+TutorLearningPanel.EvidenceLabel("review-confirmed")+".",mini:true,muted:true);
                    }else{
                        TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Success,pack.steps.Any(s=>s.kind=="reviewCheckpoint")
                            ?"You finished all steps. Review confirmations are saved as your own learner attestations, not gameplay or mastery proof."
                            :"You finished all steps."));
                    }
                    GUILayout.Space(6);
                    var done=new List<TutorAccessibilityButton>{
                        new TutorAccessibilityButton{Id="lessons.practice-again",Label="Practice again",Toolbar=true,Enabled=environmentReady && !closeConfirmation.Pending,OnClick=()=>{TryPracticeAgain(controls);}}
                    };
                    if(TemporaryActive)
                        done.Add(new TutorAccessibilityButton{Id="lessons.close-menu",Label="Close lesson…",Toolbar=true,Enabled=environmentReady && !closeConfirmation.Pending,OnClick=()=>{RequestCloseTemporary();}});
                    TutorAccessibilityUI.ButtonRow(session,done);
                    DrawCloseConfirmation(session,environmentReady);
                    return;
                }

                TryAutoHighlight(pack,progress.index);
                try{
                    TutorAccessibilityUI.TaskPanelBegin(session);
                    if(step.kind=="reviewCheckpoint"){
                        TutorAccessibilityUI.TaskHeading(session,TutorLearningPanel.ReviewInstruction(pack,step));
                        TutorAccessibilityUI.Status(session,AccessibleStatus.Create(result.passed?AccessibilityTone.Success:AccessibilityTone.Neutral,TutorLearningPanel.Feedback(step,result)));
                        var reviewGuide=TutorLessonGuide.For(pack,progress.index,step);
                        if(reviewGuide.howTo.Length>0)
                        {
                            GUILayout.Space(3);
                            foreach(var line in reviewGuide.howTo) TutorAccessibilityUI.Label(session,line);
                        }
                        if(!string.IsNullOrEmpty(reviewGuide.why)) TutorAccessibilityUI.Label(session,reviewGuide.why,mini:true,muted:true);
                    }
                    else{
                        var guide=TutorLessonGuide.For(pack,progress.index,step);
                        TutorAccessibilityUI.TaskHeading(session,guide.title);
                        if(guide.howTo.Length>0)
                        {
                            GUILayout.Space(2);
                            foreach(var line in guide.howTo) TutorAccessibilityUI.Label(session,line);
                        }
                        if(!string.IsNullOrEmpty(guide.why)) TutorAccessibilityUI.Label(session,guide.why,mini:true,muted:true);
                        GUILayout.Space(2);
                        var flow=TutorLessonFlow.Current();
                        TutorAccessibilityUI.Status(session,AccessibleStatus.Create(result.passed?AccessibilityTone.Success:AccessibilityTone.Warning,result.passed?"DONE":TutorLearningPanel.Feedback(step,result)));
                        if(result.passed && (flow.state=="paused" || flow.state=="blocked") && !string.IsNullOrEmpty(flow.message))
                            TutorAccessibilityUI.Label(session,flow.message,mini:true,muted:true);
                    }
                    if(progress.index==pack.steps.Length-1){
                        TutorAccessibilityUI.Label(session,step.kind=="reviewCheckpoint"
                            ?"Final step. Confirming Next finishes the lesson."
                            :"Final step. Next finishes the lesson.",mini:true,muted:true);
                    }
                    if(!string.IsNullOrEmpty(step.hint) && progress.hint)
                        TutorAccessibilityUI.Label(session,"Hint: "+step.hint,muted:true);
                    if(step.kind=="reviewCheckpoint"){
                        string key=pack.id+"|"+progress.index;
                        if(confirmation.Pending && pendingPack!=null && SamePack(pendingPack,pack) && pendingIndex==progress.index && confirmation.Key==key){
                            GUILayout.Space(4);
                            TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Warning,
                                "Confirm you reviewed this work with your tutor. This is your own confirmation, not automated verification. Escape cancels."));
                            TutorAccessibilityUI.ButtonRow(session,new List<TutorAccessibilityButton>{
                                new TutorAccessibilityButton{Id="lessons.confirm-review",Label="Confirm review complete",Enabled=environmentReady,OnClick=()=>ConfirmPendingReview()},
                                new TutorAccessibilityButton{Id="lessons.cancel-review",Label="Cancel",Enabled=environmentReady,Toolbar=true,OnClick=()=>CancelPendingConfirmation()}
                            });
                        }
                        else{
                            TutorAccessibilityUI.Label(session,"After your tutor reviews your work, use Next to open the confirmation.",mini:true,muted:true);
                        }
                    }
                }finally{TutorAccessibilityUI.TaskPanelEnd(session);}
                GUILayout.Space(10);
                TutorAccessibilityUI.Divider(session);
                var secondary=new List<TutorAccessibilityButton>{
                    new TutorAccessibilityButton{Id="lessons.details-toggle",Label=details.Expanded?"Hide lesson details":"Lesson details",Toolbar=true,Enabled=environmentReady,OnClick=()=>{details.Toggle();}}
                };
                if(TemporaryActive)
                    secondary.Add(new TutorAccessibilityButton{Id="lessons.close-menu",Label="Close lesson…",Toolbar=true,Enabled=environmentReady && !confirmation.Pending && !closeConfirmation.Pending,OnClick=()=>{RequestCloseTemporary();}});
                TutorAccessibilityUI.ButtonRow(session,secondary);
                if(details.Expanded){
                    GUILayout.Space(4);
                    var check=EvaluateWithPrerequisites(pack,progress.index);
                    TutorAccessibilityUI.Label(session,"Expected: "+TutorLearningPanel.ExpectedText(step),muted:true);
                    TutorAccessibilityUI.Label(session,"Actual: "+TutorLearningPanel.ActualText(step,check),muted:true);
                    try{
                        var assess=TutorTeaching.Assess(pack.id,progress.index);
                        TutorAccessibilityUI.Label(session,"Setup evidence: "+TutorLearningPanel.EvidenceLabel(assess.setupEvidence),muted:true);
                        TutorAccessibilityUI.Label(session,"Implementation evidence: "+TutorLearningPanel.EvidenceLabel(assess.implementationEvidence),muted:true);
                        TutorAccessibilityUI.Label(session,"Runtime evidence: "+TutorLearningPanel.EvidenceLabel(assess.runtimeEvidence),muted:true);
                        TutorAccessibilityUI.Label(session,"Understanding evidence: "+TutorLearningPanel.EvidenceLabel(assess.knowledge),muted:true);
                    }catch(Exception){ }
                }
                DrawCloseConfirmation(session,environmentReady);
            }finally{TutorAccessibilityUI.EndScrollView();}
        }
    }

    public sealed class TutorLessonLibraryWindow : EditorWindow
    {
        private Vector2 scroll;
        [NonSerialized] private TutorAccessibilitySession accessibility;
        private TutorAccessibilitySession Accessibility => accessibility ??= new TutorAccessibilitySession();
        private void OnEnable() { accessibility=new TutorAccessibilitySession(); }
        [MenuItem("Tools/Unity Tutor/Advanced Tools/Lesson Library")]
        public static void Open()
        {
            var window=GetWindow<TutorLessonLibraryWindow>("Lesson Library");
            window.Show();
            window.Focus();
            window.Repaint();
        }
        public static string[] StateItems()
        {
            bool open=HasOpenInstances<TutorLessonLibraryWindow>();
            var lines=new List<string>{"window=Tutor Lesson Library","open="+(open?"true":"false")};
            try { lines.Add("library.count="+Lessons.Library().Length); }
            catch(Exception e){ lines.Add("library.error="+e.GetType().Name); }
            return lines.ToArray();
        }
        private void OnInspectorUpdate() => Repaint();
        private void OnGUI()
        {
            var session=Accessibility;
            TutorAccessibilityUI.Begin(session,position.width);
            try{
                scroll=TutorAccessibilityUI.BeginScrollView(scroll);
                TutorAccessibilityUI.Label(session,"Lesson library",bold:true);
                TutorAccessibilityUI.Label(session,"Optional practice lessons and saved project lessons. Choose one to start or resume; your saved progress is kept.",muted:true);
                Lessons.LibraryLesson[] items=Array.Empty<Lessons.LibraryLesson>();
                try { items=Lessons.Library(); }
                catch(Exception){
                    TutorAccessibilityUI.Banner(session,AccessibleStatus.Create(AccessibilityTone.Error,"Lessons could not be loaded. Reload or ask your AI tutor to check the lesson files."));
                    if(TutorAccessibilityUI.Button(session,"library.reload","Reload")) { Lessons.Reload(); Repaint(); }
                }
                foreach(var item in items){
                    using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)){
                        TutorAccessibilityUI.Label(session,item.title,bold:true);
                        TutorAccessibilityUI.Label(session,item.progress,muted:true);
                        bool canOpen=item.available;
                        if(!item.available) TutorAccessibilityUI.Label(session,"Complete the prerequisite lesson first.",muted:true);
                        if(TutorAccessibilityUI.Button(session,"library.open."+item.id,item.selected?"Open current lesson":(item.complete?"Review lesson":item.index==0?"Start lesson":"Resume lesson"),enabled:canOpen,fullWidth:true)){
                            Lessons.Select(item.id);
                            StudyWindow.ShowLessons();
                            Close();
                        }
                    }
                }
                GUILayout.Space(6);
                TutorAccessibilityUI.ButtonRow(session,new List<TutorAccessibilityButton>{
                    new TutorAccessibilityButton{Id="library.import",Label="Import lesson pack",OnClick=()=>TutorLessonPackWindow.Open()},
                    new TutorAccessibilityButton{Id="library.reload",Label="Reload lessons",OnClick=()=>{Lessons.Reload();Repaint();}},
                    new TutorAccessibilityButton{Id="library.close",Label="Close",OnClick=Close}
                });
            }finally{TutorAccessibilityUI.EndScrollView();TutorAccessibilityUI.End(session);}
        }
    }
}
