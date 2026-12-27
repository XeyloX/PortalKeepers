using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
internal static class UnityTutorQueue
{
    [Serializable] internal class QueueStep
    {
        public string text, mode, target, component, property, anchor, advance;
        public UnityTutorTools.Step check;
        public UnityTutorTools.Step[] checks;
        public string hint;
        public bool autoSkip;
        public PingStep[] pings;
    }
    [Serializable] internal class PingStep
    {
        public string target, component, property, label;
        public UnityTutorTools.Step check;
    }
    [Serializable] internal class QueueState
    {
        public string id, status, text, mode, detail;
        public int index, total;
        public bool focused, floating, exactHighlight, conditionMet;
        public string pack, reviewId;
        public UnityTutorTools.Check[] checks;
        public string pingTarget, pingProperty, pingLabel, continueLabel;
        public bool canContinue;
        public ChecklistItem[] checklist;
        public PingStep[] pendingHighlights;
        public string[] highlightStatuses;
    }
    [Serializable] internal class ChecklistItem
    {
        public string label, current, expected, detail, target, component, property;
        public bool passed;
    }
    [Serializable] private class Saved
    {
        public string id;
        public QueueStep[] steps;
        public int index;
        public bool flash;
        public bool conditionInitiallyMet;
        public bool sawFalse;
        public int[] baseline;
        public string pack, reviewId;
        public bool awaitingReview;
    }

    private const string Key = "UnityTutor.queue.v1";
    private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/UnityTutor"));
    private static readonly string PackStatePath = Path.Combine(Root, "active-pack.json");
    private static Saved active, restored;
    private static QueueState state = new QueueState { status = "IDLE" };
    private static GameObject objectTarget;
    private static Object assetTarget;
    private static string assetGuid;
    private static bool entered, focused, exact, clickPending;
    private static double nextTick, nextPing;
    private static string pingTarget, pingProperty, pingLabel, lastPingKey;
    private static string lastState;
    private static PingStep[] pendingHighlights = Array.Empty<PingStep>();
    private static string[] highlightStatuses = Array.Empty<string>();
    private static QueueStep Current => active != null && active.index >= 0 && active.index < active.steps.Length
        ? active.steps[active.index] : null;

    static UnityTutorQueue()
    {
        try
        {
            var saved = SessionState.GetString(Key, "");
            bool cold=string.IsNullOrEmpty(saved) && File.Exists(PackStatePath); if(cold) saved=File.ReadAllText(PackStatePath);
            if (!string.IsNullOrEmpty(saved)) active = JsonUtility.FromJson<Saved>(saved);
            if(cold) restored=active;
            if (Current == null)
            {
                active = null;
                var path = Path.Combine(Root, "queue.json");
                if (File.Exists(path))
                {
                    var previous = JsonUtility.FromJson<QueueState>(File.ReadAllText(path));
                    if (previous != null && new[] {"DONE","CANCELLED","ERROR"}.Contains(previous.status))
                    {
                        previous.floating = false;
                        state = previous;
                    }
                }
            }
        }
        catch { active = null; }
        EditorApplication.delayCall += MigrateLegacyWindows;
        EditorApplication.update += Tick;
        EditorApplication.hierarchyWindowItemOnGUI += HierarchyGUI;
        EditorApplication.projectWindowItemOnGUI += ProjectGUI;
        SceneView.duringSceneGui += SceneGUI;
        AssemblyReloadEvents.beforeAssemblyReload += CleanupVisuals;
        EditorApplication.quitting += CleanupVisuals;
        EditorApplication.playModeStateChanged += _ => { UnityTutorHighlights.Clear(); if(active!=null) Highlighter.Stop(); entered = false; };
        Selection.selectionChanged += () => { UnityTutorHighlights.Clear(); if(active != null) { Highlighter.Stop(); nextPing = 0; } };
    }

    internal static QueueState Execute(UnityTutorTools.Command c)
    {
        switch (c.action)
        {
            case "queue.start": Start(c.id, c.queue, c.flash); break;
            case "queue.next": Move(1); break;
            case "queue.back": Move(-1); break;
            case "queue.repeat": Repeat(); break;
            case "queue.cancel": Cancel(); break;
            case "queue.selftest": return SelfTest();
            case "pack.start":
                var pack = UnityTutorPack.Load(c.pack);
                Start(c.id, pack.steps, c.flash, pack.id);
                break;
            case "pack.status": break;
            case "pack.reviewed":
                if (active == null || !active.awaitingReview || c.target != active.reviewId)
                    throw new InvalidOperationException("No matching pending review");
                if (active.steps.Where(s => s.advance == "validate").SelectMany(EvaluateStep).Any(x => !x.passed))
                    throw new InvalidOperationException("Setup changed since review request; recheck the current scene");
                UnityTutorPack.MarkReviewed(active.reviewId, c.text);
                Finish("DONE", "AI review acknowledged");
                break;
            case "pack.selftest": return UnityTutorPack.SelfTest();
        }
        return state;
    }

    private static void Start(string id, QueueStep[] steps, bool flash, string pack = null)
    {
        if (steps == null || steps.Length == 0 || steps.Length > 100) throw new ArgumentException("Queue needs 1-100 steps");
        foreach (var s in steps)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.text) || s.text.Length > 500)
                throw new ArgumentException("Every step needs instruction text (1-500 characters)");
            if (!new[] {"message","asset","hierarchy","inspector","marker"}.Contains(s.mode))
                throw new ArgumentException("Unknown guidance mode");
            if (string.IsNullOrEmpty(s.advance))
            {
                s.advance = s.check != null || (s.checks?.Length ?? 0) > 0 ? "validate" : "manual";
                s.autoSkip = s.advance == "validate";
            }
            if (!new[] {"manual","click","validate","newObject","review"}.Contains(s.advance))
                throw new ArgumentException("Unknown advancement mode");
            if (s.advance == "click" && s.mode != "hierarchy" && s.mode != "asset")
                throw new ArgumentException("Click advancement is supported for assets and hierarchy items");
            if (s.advance == "validate" && s.check == null && (s.checks == null || s.checks.Length == 0))
                throw new ArgumentException("Validation step requires a check");
            if (s.advance == "review" && (string.IsNullOrEmpty(pack) || s != steps[steps.Length-1]))
                throw new ArgumentException("AI review must be the final step of a pack");
            if (s.advance == "newObject" && (s.check == null || string.IsNullOrEmpty(s.check.target)))
                throw new ArgumentException("New object step needs check.target");
            if (s.mode == "asset" && (string.IsNullOrEmpty(s.target) ||
                (s.target != "Assets" && !s.target.StartsWith("Assets/", StringComparison.Ordinal)) ||
                s.target.Contains("..") || s.target.Contains("\\") || s.target.Contains(":")))
                throw new ArgumentException("Expected an Assets-relative target");
        }
        Cancel();
        UnityTutorPing.CancelAssetPing();
        UnityTutorTools.ClearGuide();
        active = new Saved { id = id, steps = steps, index = 0, flash = flash, pack = pack };
        PrepareStep();
    }

    private static void PrepareStep()
    {
        CleanupVisuals();
        entered = false; focused = false; exact = false; clickPending = false;
        objectTarget = null; assetTarget = null; assetGuid = null;
        nextPing = 0;
        lastPingKey = null;
        pingTarget = pingProperty = pingLabel = null;
        if (Current.advance == "review")
        {
            int failed = Array.FindIndex(active.steps, s => s.advance == "validate" && !EvaluateStep(s).All(x => x.passed));
            if (failed >= 0)
            {
                active.index = failed;
                PrepareStep();
                return;
            }
            active.awaitingReview = true;
            active.reviewId = active.id;
            Save();
            UnityTutorPack.CreateReview(active.reviewId, active.pack, Current.text,
                active.steps.Where(s => s.advance == "validate").SelectMany(EvaluateStep).ToArray());
            Publish("REVIEW_REQUIRED", "Return to ChatGPT for the next session");
            return;
        }
        active.baseline = Current.advance == "newObject" ? ObjectIds(Current.check) : Array.Empty<int>();
        active.conditionInitiallyMet = Current.advance == "validate" && CheckCondition();
        active.sawFalse = !active.conditionInitiallyMet;
        Save();
        Publish("WAITING", "Ready for Unity focus");
    }

    private static void Save()
    {
        if (active == null) SessionState.EraseString(Key);
        else SessionState.SetString(Key, JsonUtility.ToJson(active));
        if (active != null)
        {
            Directory.CreateDirectory(Root);
            string temp = PackStatePath + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(active, true));
            if (File.Exists(PackStatePath)) File.Replace(temp, PackStatePath, null);
            else File.Move(temp, PackStatePath);
        }
        else if (File.Exists(PackStatePath)) File.Delete(PackStatePath);
    }

    internal static string ContinueLabel(int index, int total) => index + 1 == total ? "Finish" : "Next";
    internal static bool CanContinue(string advance, bool valid) =>
        advance != "review" && ((advance != "validate" && advance != "newObject") || valid);
    private static void ContinueIfCurrent(string id, int index)
    {
        if (active != null && active.id == id && active.index == index) Move(1);
    }

    private static void Move(int delta)
    {
        if (active == null) return;
        if (active.awaitingReview) return;
        if (delta < 0 && active.index == 0) return;
            if (delta > 0 && (Current.advance == "validate" || Current.advance == "newObject") && !CheckCondition())
            {
                string prior = Current.advance == "validate" && EvaluateStep(Current).All(x => x.passed) ? PreviousValidationFailure(active.index) : "";
                Publish("ACTIVE", prior.Length > 0 ? prior : "Complete the validation condition before continuing");
                return;
            }
        active.index += delta;
        if (active.index == active.steps.Length)
        {
            int failedIndex = FirstValidationFailureIndex();
            if (failedIndex >= 0)
            {
                string prior = PreviousValidationFailure(active.steps.Length);
                active.index = failedIndex;
                PrepareStep();
                Publish("ACTIVE", prior.Length > 0 ? prior : "Earlier validation changed; review it before finishing.");
                return;
            }
            Finish("DONE", "Walkthrough completed");
            return;
        }
        PrepareStep();
    }

    private static void Repeat()
    {
        if (active == null) return;
        if (active.awaitingReview) { OpenPanel(); return; }
        CleanupVisuals();
        entered = false; focused = false; exact = false; nextPing = 0;
        Publish("WAITING", "Repeat current step");
    }

    internal static void Cancel()
    {
        if (active != null)
        {
            if (active.awaitingReview) UnityTutorPack.CancelReview(active.reviewId);
            Finish("CANCELLED", "Walkthrough cancelled");
        }
    }

    private static void Finish(string status, string detail)
    {
        CleanupVisuals();
        Publish(status, detail);
        active = null;
        Save();
    }

    private static void CleanupVisuals()
    {
        UnityTutorHighlights.Clear();
        pendingHighlights = Array.Empty<PingStep>();
        highlightStatuses = Array.Empty<string>();
        if (active != null) Highlighter.Stop();
        if (active != null) UnityTutorPing.StopFlashing();
        exact = false; focused = false;
        EditorApplication.RepaintHierarchyWindow();
        EditorApplication.RepaintProjectWindow();
        SceneView.RepaintAll();
    }

    private static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (active == null || now < nextTick || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        nextTick = now + .2;
        if (EditorApplication.isPlayingOrWillChangePlaymode) { if(focused || entered) CleanupVisuals(); entered = false; return; }
        try
        {
            if(restored!=null){
                if(active==restored && Current.advance=="newObject"){
                    active.baseline=ObjectIds(Current.check);
                    Save();
                }
                restored=null;
            }
            if (active.awaitingReview)
            {
                var failed = active.steps.Where(s => s.advance == "validate").SelectMany(EvaluateStep)
                    .Where(x => !x.passed).ToArray();
                bool foreground = UnityTutorPing.IsUnityForeground();
                if (!foreground) { focused = false; return; }
                if (!focused)
                {
                    UnityTutorPing.StopFlashing();
                    focused = true;
                    EnsurePanel();
                }
                Publish("REVIEW_REQUIRED", failed.Length == 0 ?
                    "Return to ChatGPT; use Request review in Tutor Queue" :
                    "Setup changed since checkpoint. Correct the failed conditions before requesting review.");
                return;
            }
            // Validation can finish even if the learner returns to the IDE or browser.
            if ((Current.advance == "validate" && (Current.autoSkip || active.sawFalse) || Current.advance == "newObject") && CheckCondition())
            { Move(1); return; }
            // Earlier-step regressions are reported while the current step
            // still passes, even when Unity is in the background.
            if (Current.advance == "validate" && EvaluateStep(Current).All(x => x.passed))
            {
                string prior = PreviousValidationFailure(active.index);
                if (prior.Length > 0) { Publish("ACTIVE", prior); return; }
            }
            if (!UnityTutorPing.IsUnityForeground())
            {
                if (focused) { CleanupVisuals(); entered = false; }
                if (active.flash) UnityTutorPing.FlashTaskbar();
                Publish("WAITING", "Focus Unity to continue");
                return;
            }
            if (!focused)
            {
                UnityTutorPing.StopFlashing();
                focused = true; entered = false; nextPing = 0;
            }
            var step = Current;
            if (!entered)
            {
                Enter(step);
                entered = true;
                EnsurePanel();
            }
            if (clickPending)
            {
                clickPending = false; Move(1); return;
            }
            bool valid = CheckCondition();
            if (step.advance == "validate" && !valid && !active.sawFalse)
            { active.sawFalse = true; Save(); }
            if ((step.advance == "validate" && active.sawFalse && valid) ||
                (step.advance == "newObject" && valid))
            { Move(1); return; }
            var pings = PendingInspectorPings(step);
            var ping = pings.FirstOrDefault();
            pendingHighlights = pings;
            string pingKey = string.Join("|", pings.Select(p => p.target + "/" + p.component + "/" + p.property));
            if (pingKey != lastPingKey)
            {
                Highlighter.Stop(); exact = false; nextPing = 0;
                lastPingKey = pingKey;
            }
            pingTarget = ping?.target; pingProperty = ping?.property; pingLabel = ping?.label;
            if (pings.Length > 0)
            {
                highlightStatuses = UnityTutorHighlights.Refresh(pings);
                exact = highlightStatuses.All(x => x == "Exact");
            }
            else
            {
                UnityTutorHighlights.Clear();
                highlightStatuses = Array.Empty<string>();
                if (now >= nextPing)
                {
                    nextPing = now + 2.5;
                    if (step.mode == "asset" && assetTarget != null) { EditorGUIUtility.PingObject(assetTarget); exact = true; }
                    else if (step.mode == "hierarchy" && objectTarget != null) { exact = true; }
                    else if (step.mode == "inspector" && objectTarget != null && Selection.activeGameObject == objectTarget && step.advance != "validate")
                        exact = Highlighter.Highlight("Inspector", step.property, HighlightSearchMode.Identifier);
                    EditorApplication.RepaintHierarchyWindow();
                    EditorApplication.RepaintProjectWindow();
                    SceneView.RepaintAll();
                }
            }
            Publish("ACTIVE", pings.Length > 0 ? $"{highlightStatuses.Count(x => x == "Exact")}/{pings.Length} exact field highlights" : exact ? "Exact target highlight" : "Follow the instruction");
        }
        catch (Exception e)
        {
            Finish("ERROR", e.Message);
            Debug.LogWarning("[Unity Tutor Queue] " + e.Message);
        }
    }

    private static void Enter(QueueStep s)
    {
        objectTarget = null; assetTarget = null; assetGuid = null; exact = false;
        // Missing or inaccessible UI targets fall back to text, never execute menu actions.
        if (s.mode == "asset")
        {
            assetTarget = AssetDatabase.LoadMainAssetAtPath(s.target);
            assetGuid = AssetDatabase.AssetPathToGUID(s.target);
            if (assetTarget != null) EditorUtility.FocusProjectWindow();
        }
        else if (s.mode != "message")
        {
            try { objectTarget = UnityTutorTools.Resolve(s.target); }
            catch (ArgumentException) { return; }
            if (s.mode == "inspector")
            {
                try
                {
                    if (new SerializedObject(UnityTutorTools.FindComponent(objectTarget, s.component))
                        .FindProperty(s.property) == null) { objectTarget = null; return; }
                    Selection.activeGameObject = objectTarget;
                    EditorApplication.ExecuteMenuItem("Window/General/Inspector");
                }
                catch (ArgumentException) { objectTarget = null; }
            }
            else if (s.mode == "hierarchy") EditorApplication.ExecuteMenuItem("Window/General/Hierarchy");
            else if (s.mode == "marker") SceneView.lastActiveSceneView?.Focus();
        }
    }

    internal static PingStep PingFor(UnityTutorTools.Step condition)
    {
        if (condition == null) return null;
        string property = condition.kind == "position" ? "m_LocalPosition" :
            condition.kind == "scale" ? "m_LocalScale" :
            condition.kind == "rotation" ? "m_LocalRotation" : null;
        if(property != null)
            return new PingStep { target=condition.target, component="Transform", property=property,
                label=ObjectNames.NicifyVariableName(condition.kind), check=condition };
        if(condition.kind == "property")
            return new PingStep { target=condition.target, component=condition.component, property=condition.property,
                label=ReadableLabel(condition), check=condition };
        return null;
    }
    internal static string ReadableLabel(UnityTutorTools.Step c)
    {
        if(c==null)return "Invalid check";
        if(c.kind=="position" || c.kind=="rotation" || c.kind=="scale")return ObjectNames.NicifyVariableName(c.kind);
        if(!string.IsNullOrWhiteSpace(c.label) && c.label!=c.property && !c.label.StartsWith("m_"))return c.label;
        if(c.kind=="property" && !string.IsNullOrEmpty(c.property))
        {
            try
            {
                var obj=UnityTutorTools.Resolve(c.target);
                var p=new SerializedObject(UnityTutorTools.FindComponent(obj,c.component)).FindProperty(c.property);
                if(p!=null)return p.displayName;
            }
            catch(ArgumentException){}
            return ObjectNames.NicifyVariableName(c.property.Split('.').Last());
        }
        return ObjectNames.NicifyVariableName(c.kind ?? "Check");
    }
    static UnityTutorTools.Step[] Conditions(QueueStep step) =>
        step.checks != null && step.checks.Length > 0 ? step.checks : new[]{step.check};
    internal static PingStep[] PendingInspectorPings(QueueStep step)
    {
        if(step.advance!="validate")return Array.Empty<PingStep>();
        var pings=(step.pings ?? Array.Empty<PingStep>()).Where(p=>p?.check!=null && !UnityTutorTools.Evaluate(new[]{p.check})[0].passed)
            .Concat(Conditions(step).Where(c=>c!=null && !UnityTutorTools.Evaluate(new[]{c})[0].passed).Select(PingFor).Where(p=>p!=null));
        return pings.Where(p=>!string.IsNullOrEmpty(p.property)).GroupBy(p=> (p.target,p.component,p.property)).Select(g=>g.First()).ToArray();
    }
    internal static ChecklistItem[] BuildChecklist(QueueStep step)
    {
        if(step==null || step.advance!="validate")return Array.Empty<ChecklistItem>();
        return Conditions(step).Where(c=>c!=null).Select(c=>{
            var check=UnityTutorTools.Evaluate(new[]{c})[0];
            var ping=PingFor(c);
            var item=new ChecklistItem{label=ReadableLabel(c),passed=check.passed,detail=check.detail,
                target=ping?.target,component=ping?.component,property=ping?.property,expected=c.expected};
            try
            {
                if(c.kind=="position" || c.kind=="rotation" || c.kind=="scale")
                {
                    var t=UnityTutorTools.Resolve(c.target).transform;
                    item.expected=c.vector.ToString("F2");
                    item.current=(c.kind=="position"?t.position:c.kind=="rotation"?t.localEulerAngles:t.localScale).ToString("F2");
                }
                else if(c.kind=="tag" || c.kind=="layer" || c.kind=="active" || c.kind=="parent")
                {
                    var obj=UnityTutorTools.Resolve(c.target);
                    item.current=c.kind=="tag"?obj.tag:c.kind=="layer"?LayerMask.LayerToName(obj.layer):
                        c.kind=="active"?(obj.activeSelf?"true":"false"):
                        (obj.transform.parent!=null?obj.transform.parent.name:"(root)");
                }
                else if(c.kind=="mesh")
                {
                    var identity=TutorStudy.TutorPrimitiveIdentity.Assess(UnityTutorTools.Resolve(c.target),c.expected,c.alternatives,
                        string.Equals(c.intent,"functional",StringComparison.OrdinalIgnoreCase));
                    item.current=identity.current;
                    item.expected=identity.expected;
                    if(!identity.passed) item.detail=identity.detail;
                }
                else if(ping!=null)
                {
                    var prop=new SerializedObject(UnityTutorTools.FindComponent(UnityTutorTools.Resolve(ping.target),ping.component)).FindProperty(ping.property);
                    item.current=prop==null?"Missing":UnityTutorTools.PropertyValue(prop);
                }
            }
            catch(ArgumentException){item.current="Missing";}
            return item;
        }).ToArray();
    }

    private static string PreviousValidationFailure(int beforeIndex)
    {
        if (active == null || active.steps == null) return "";
        int limit = Mathf.Clamp(beforeIndex, 0, active.steps.Length);
        for (int i = 0; i < limit; i++)
        {
            var step = active.steps[i];
            if (step == null || step.advance != "validate") continue;
            var failed = EvaluateStep(step).FirstOrDefault(x => !x.passed);
            if (failed != null)
                return "Earlier step " + (i + 1) + " is no longer valid: " + failed.detail +
                    " Use Back to review before continuing. Nothing was changed automatically.";
        }
        return "";
    }

    private static int FirstValidationFailureIndex()
    {
        if (active == null || active.steps == null) return -1;
        for (int i = 0; i < active.steps.Length; i++)
        {
            var step = active.steps[i];
            if (step == null || step.advance != "validate") continue;
            if (EvaluateStep(step).Any(x => !x.passed)) return i;
        }
        return -1;
    }

    private static bool CheckCondition()
    {
        if (Current == null) return false;
        if (Current.advance == "validate")
            return EvaluateStep(Current).All(x => x.passed) && PreviousValidationFailure(active.index).Length == 0;
        if (Current.advance == "newObject")
            return ObjectIds(Current.check).Any(id => !(active.baseline ?? Array.Empty<int>()).Contains(id));
        return false;
    }

    private static UnityTutorTools.Check[] EvaluateStep(QueueStep step)
    {
        var conditions = step.checks != null && step.checks.Length > 0 ? step.checks : new[] { step.check };
        return UnityTutorTools.Evaluate(conditions);
    }

    private static int[] ObjectIds(UnityTutorTools.Step check)
    {
        return Resources.FindObjectsOfTypeAll<GameObject>().Where(o =>
            o.scene.IsValid() && o.scene.isLoaded && !EditorUtility.IsPersistent(o) &&
            o.name == check.target &&
            (string.IsNullOrEmpty(check.component) || o.GetComponents<Component>().Any(c =>
                c != null && c.GetType().Name == check.component)) &&
            (string.IsNullOrEmpty(check.expected) ||
                (o.GetComponent<MeshFilter>()?.sharedMesh?.name == check.expected)))
            .Select(o => o.GetInstanceID()).ToArray();
    }

    private static void HierarchyGUI(int id, Rect rect)
    {
        if (!focused || Current?.mode != "hierarchy" || objectTarget == null ||
            id != objectTarget.GetInstanceID()) return;
        ItemGUI(rect);
    }

    private static void ProjectGUI(string guid, Rect rect)
    {
        if (!focused || Current?.mode != "asset" || assetTarget == null || guid != assetGuid) return;
        ItemGUI(rect);
    }

    private static void ItemGUI(Rect rect)
    {
        var e = Event.current;
        if (e.rawType == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition) &&
            Current.advance == "click") clickPending = true;
        if (e.type != EventType.Repaint) return;
        var tint = new Color(1f,.83f,.25f,.75f);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1), tint);
        EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1, rect.width, 1), tint);
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1, rect.height), tint);
        EditorGUI.DrawRect(new Rect(rect.xMax - 1, rect.y, 1, rect.height), tint);
    }

    private static void SceneGUI(SceneView view)
    {
        if (!focused || Current == null) return;
        if (Current.mode == "marker" && objectTarget != null && Event.current.type == EventType.Repaint)
        {
            Vector3 p = objectTarget.transform.position;
            float size = HandleUtility.GetHandleSize(p);
            var old = Handles.color;
            Handles.color = Color.yellow; Handles.DrawWireDisc(p, Vector3.up, size * .7f);
            Handles.color = Color.red;
            Vector3 tip = p + Vector3.up * size * .3f;
            Handles.DrawAAPolyLine(5, tip + Vector3.up * size * 1.5f, tip);
            Handles.ConeHandleCap(0, tip, Quaternion.LookRotation(Vector3.down), size * .3f, EventType.Repaint);
            Handles.color = old;
            exact = true;
        }
    }

    private static void Publish(string status, string detail)
    {
        if (active == null) return;
        state = new QueueState { id = active.id, status = status, text = Current?.text,
            mode = Current?.mode, detail = detail, index = Math.Min(active.index + 1, active.steps.Length),
            total = active.steps.Length, focused = focused, floating = false,
            exactHighlight = exact, conditionMet = Current != null && CheckCondition(),
            pack = active.pack, reviewId = active.reviewId,
            continueLabel = Current == null || active.awaitingReview ? null : ContinueLabel(active.index, active.steps.Length),
            canContinue = Current != null && !active.awaitingReview && CanContinue(Current.advance, CheckCondition()),
            pingTarget = pingTarget, pingProperty = pingProperty, pingLabel = pingLabel,
            checklist = BuildChecklist(Current), pendingHighlights = pendingHighlights, highlightStatuses = highlightStatuses,
            checks = active.awaitingReview ? active.steps.Where(s => s.advance == "validate").SelectMany(EvaluateStep).ToArray() :
                Current?.advance == "validate" ? EvaluateStep(Current) : Array.Empty<UnityTutorTools.Check>() };
        string json = JsonUtility.ToJson(state, true);
        if (lastState == json) return;
        try
        {
            Directory.CreateDirectory(Root);
            string dest = Path.Combine(Root, "queue.json"), tmp = dest + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(dest)) File.Replace(tmp, dest, null); else File.Move(tmp, dest);
            lastState = json;
        }
        catch (IOException e) { Debug.LogWarning("[Unity Tutor Queue] " + e.Message); }
    }

    private static QueueState SelfTest()
    {
        var step = new QueueStep { text = "Test", mode = "message", advance = "validate",
            check = new UnityTutorTools.Step { kind = "object", target = "Player" } };
        var saved = new Saved { id = "test", steps = new[] { step }, index = 0, baseline = new[] { 123 }, sawFalse = true };
        var copy = JsonUtility.FromJson<Saved>(JsonUtility.ToJson(saved));
        bool ok = copy.steps.Length == 1 && copy.steps[0].text == "Test" && copy.baseline[0] == 123 &&
            copy.sawFalse && UnityTutorTools.Evaluate(new[] { step.check })[0].passed;
        return new QueueState { status = ok ? "OK" : "FAIL", detail = "Queue serialization and live validation; visual behavior requires separate verification." };
    }

    [MenuItem("Tools/Unity Tutor/Queue/Open panel")]
    private static void OpenPanel() => UnityTutorTools.TutorLessonWindow.Open();
    private static void EnsurePanel() => UnityTutorTools.TutorLessonWindow.Open(false);
    internal static bool HasActiveQueue => active != null;
    internal static QueueState PresentationState => state;

    // Preserve the serialized legacy type for migration of existing editor layouts.
    private static void MigrateLegacyWindows()
    {
        var legacy = Resources.FindObjectsOfTypeAll<QueuePanel>();
        if (legacy.Length == 0) return;
        EnsurePanel();
        foreach (var window in legacy) if (window != null) window.Close();
    }
    [MenuItem("Tools/Unity Tutor/Queue/Next")]
    private static void NextMenu() => Move(1);
    [MenuItem("Tools/Unity Tutor/Queue/Back")]
    private static void BackMenu() => Move(-1);
    [MenuItem("Tools/Unity Tutor/Queue/Repeat")]
    private static void RepeatMenu() => Repeat();
    [MenuItem("Tools/Unity Tutor/Queue/Cancel")]
    private static void CancelMenu() => Cancel();

    internal class QueuePanel : EditorWindow
    {
        private void OnEnable() => EditorApplication.delayCall += MigrateLegacyWindows;
    }

    // Both lesson types share the existing native, dockable Unity Tutor window.
    internal static void DrawPanel(ref Vector2 scroll)
    {
        var current = Current;
        if (active == null || current == null)
        {
            EditorGUILayout.LabelField(state.status == "DONE" ? "Walkthrough complete" : "Unity Tutor", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(state.status == "DONE" ? $"{state.total}/{state.total} steps complete" :
                state.status == "IDLE" ? "No active walkthrough." : state.detail ?? state.status,
                EditorStyles.wordWrappedLabel);
            return;
        }
        string id = active.id;
        int stepIndex = active.index;
        bool review = active.awaitingReview;
        EditorGUILayout.LabelField($"Step {stepIndex + 1} of {active.steps.Length}", EditorStyles.boldLabel);
        var instruction = new GUIStyle(EditorStyles.wordWrappedLabel) { fontSize = 14 };
        var heading = new GUIStyle(EditorStyles.wordWrappedLabel) { fontStyle = FontStyle.Bold };
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField(current.text, instruction);
        if (!string.IsNullOrEmpty(current.hint))
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(current.hint, EditorStyles.wordWrappedLabel);
        }
        EditorGUILayout.Space(8);
        if (review)
        {
            foreach (var check in state.checks ?? Array.Empty<UnityTutorTools.Check>())
                if (!check.passed) EditorGUILayout.HelpBox(check.detail, MessageType.Warning);
            EditorGUILayout.EndScrollView();
            using (new EditorGUI.DisabledScope((state.checks ?? Array.Empty<UnityTutorTools.Check>()).Any(x => !x.passed)))
                if (GUILayout.Button("Request ChatGPT review")) UnityTutorPack.CopyReview(active.reviewId);
            if (GUILayout.Button("Cancel walkthrough")) EditorApplication.delayCall += () => { if (active?.id == id) Cancel(); };
            return;
        }
        var items = state.checklist ?? Array.Empty<ChecklistItem>();
        if (items.Length > 0)
            EditorGUILayout.LabelField($"{items.Count(x => x.passed)} / {items.Length} checks complete", EditorStyles.boldLabel);
        else if (current.advance == "manual" || current.advance == "click")
            EditorGUILayout.LabelField(current.advance == "click" ? "Click the highlighted target or continue below." :
                "Complete the instruction, then continue below.", EditorStyles.wordWrappedMiniLabel);
        foreach (var item in items)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField((item.passed ? "DONE | " : "TODO | ") + item.label, heading);
            if (!string.IsNullOrEmpty(item.current) || !string.IsNullOrEmpty(item.expected))
                EditorGUILayout.LabelField($"Current: {item.current ?? "—"}\nExpected: {item.expected ?? "—"}", EditorStyles.wordWrappedLabel);
            if (!item.passed)
            {
                if (string.IsNullOrEmpty(item.property)) EditorGUILayout.LabelField(item.detail, EditorStyles.wordWrappedMiniLabel);
                var index = Array.FindIndex(state.pendingHighlights ?? Array.Empty<PingStep>(),
                    p => p.target == item.target && p.component == item.component && p.property == item.property);
                if (index >= 0 && index < (state.highlightStatuses?.Length ?? 0) && state.highlightStatuses[index] != "Exact")
                    EditorGUILayout.LabelField(state.highlightStatuses[index], EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(4);
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.LabelField(state.detail ?? "", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(stepIndex == 0))
            if (GUILayout.Button("Back")) EditorApplication.delayCall += () => { if (active?.id == id && active.index == stepIndex) Move(-1); };
        if (GUILayout.Button("Repeat")) EditorApplication.delayCall += () => { if (active?.id == id && active.index == stepIndex) Repeat(); };
        using (new EditorGUI.DisabledScope(!CanContinue(current.advance, CheckCondition())))
            if (GUILayout.Button(ContinueLabel(stepIndex, active.steps.Length))) EditorApplication.delayCall += () => ContinueIfCurrent(id, stepIndex);
        EditorGUILayout.EndHorizontal();
        if (GUILayout.Button("Cancel")) EditorApplication.delayCall += () => { if (active?.id == id) Cancel(); };
    }
}
