using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TutorStudy
{
    public sealed class FocusRequest
    {
        public string key="";
        public string targetName="";
        public string component="";
        public string[] alternatives=Array.Empty<string>();
        public string property="";
        public string label="";
        public string guidance="";
        public UnityEngine.Object target;
        public bool objectLevel;
    }

    public sealed class FocusResult
    {
        public string key="";
        public string target="";
        public string component="";
        public string property="";
        public string label="";
        public string status="unavailable";
        public string provider="none";
        public string action="none";
        public string message="";
        public bool shown;
        public Rect rect;
        public Rect[] rectangles=Array.Empty<Rect>();
    }

    // Editor-only, read-only visual guidance for the active learner objective.
    // It prefers actually rendered Inspector geometry when the Editor exposes it safely,
    // and otherwise reports an honest component/object/action fallback.
    [InitializeOnLoad]
    public static class TutorVisualGuidance
    {
        public const string StatusExact="exact";
        public const string StatusParent="parent";
        public const string StatusObject="object";
        public const string StatusUnavailable="unavailable";
        const string ContextOwner="TutorStudy.StudyWindow";
        const BindingFlags InstanceFlags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags StaticFlags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Color OutlineColor=new Color(1f,.72f,.22f,.95f);
        static readonly Color OutlineFill=new Color(1f,.72f,.22f,.055f);

        static bool hooked;
        static bool debugResolved;
        static bool debugAvailable;
        static Type debugHelperType;
        static MethodInfo debugWindowMethod;
        static MethodInfo stopDebuggingMethod;
        static MethodInfo getDrawMethod;
        static MethodInfo getPropertyMethod;
        static Type drawInstructionType;
        static Type propertyInstructionType;
        static FieldInfo drawRectField;
        static FieldInfo drawLabelField;
        static FieldInfo drawContentField;
        static FieldInfo propertyTypeField;
        static FieldInfo propertyPathField;
        static FieldInfo propertyRectField;
        static readonly Dictionary<Type,MemberInfo> InspectorTargetMembers=new Dictionary<Type,MemberInfo>();
        static readonly Dictionary<Type,FieldInfo> GUIContentTextField=new Dictionary<Type,FieldInfo>();
        static readonly Dictionary<string,Type> ResolvedComponentTypes=new Dictionary<string,Type>();
        static readonly Dictionary<string,bool> KnownSerializedProperties=new Dictionary<string,bool>();

        static readonly List<FocusRequest> requests=new List<FocusRequest>();
        static FocusResult[] results=Array.Empty<FocusResult>();
        static string lessonKey="";
        static string contextSignature="";
        static bool contextActive;
        static bool dirty=true;
        static bool tickRegistered;
        static double nextRefreshAt;
        const double RefreshInterval=0.22d;

        static EditorWindow debugWindow;
        static VisualElement overlayRoot;
        static VisualElement overlayParent;
        static readonly List<VisualElement> borders=new List<VisualElement>();
        static bool debugRepaintRequested;

        sealed class InspectorRef
        {
            public VisualElement element;
            public UnityEngine.Object target;
            public bool sole=true;
            public Rect body;
            public Rect wrapper;
        }

        sealed class WindowScan
        {
            public EditorWindow window;
            public VisualElement root;
            public Rect rootBound;
            public Rect viewport;
            public readonly List<InspectorRef> refs=new List<InspectorRef>();
        }

        struct DrawInstr
        {
            public Rect rect;
            public string label;
            public string content;
        }

        struct PropInstr
        {
            public string targetType;
            public string path;
            public Rect rect;
        }

        struct HeaderEntry
        {
            public string title;
            public Rect header;
            public Rect text;
        }

        static TutorVisualGuidance()
        {
            Hook();
        }

        static void Hook()
        {
            if(hooked) return;
            hooked=true;
            Selection.selectionChanged+=OnEnvironmentChanged;
            EditorApplication.projectChanged+=OnProjectChanged;
            EditorApplication.hierarchyChanged+=OnEnvironmentChanged;
            EditorApplication.playModeStateChanged+=OnPlayModeStateChanged;
            Undo.undoRedoPerformed+=OnEnvironmentChanged;
            AssemblyReloadEvents.beforeAssemblyReload+=OnBeforeAssemblyReload;
        }

        static void OnEnvironmentChanged()
        {
            dirty=true;
        }

        static void OnProjectChanged()
        {
            KnownSerializedProperties.Clear();
            ResolvedComponentTypes.Clear();
            dirty=true;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if(change==PlayModeStateChange.ExitingEditMode||change==PlayModeStateChange.EnteredPlayMode||change==PlayModeStateChange.ExitingPlayMode||change==PlayModeStateChange.EnteredEditMode)
            {
                dirty=true;
                if(change!=PlayModeStateChange.EnteredEditMode) ClearVisualsOnly();
            }
        }

        static void OnBeforeAssemblyReload()
        {
            ShutdownVisuals();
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
            if(contextActive) return;
            EditorApplication.update-=Tick;
            tickRegistered=false;
        }

        public static FocusResult[] LastResults
        {
            get
            {
                var copy=new FocusResult[results.Length];
                for(int i=0;i<results.Length;i++) copy[i]=CloneResult(results[i]);
                return copy;
            }
        }

        public static FocusResult ResultFor(string key)
        {
            for(int i=0;i<results.Length;i++) if(string.Equals(results[i].key,key,StringComparison.Ordinal)) return CloneResult(results[i]);
            return null;
        }

        public static FocusResult LastLessonResult()
        {
            return results.Length>0?CloneResult(results[0]):null;
        }

        public static bool ResultIsCurrent(Lessons.Pack pack,int index,Lessons.Step step)
        {
            if(!contextActive||results.Length==0||pack==null||step==null) return false;
            UnityEngine.Object target=Lessons.HighlightTargetFor(step);
            int targetId=target!=null?target.GetInstanceID():0;
            string key=Lessons.ActiveDeveloper+"|"+pack.id+"|"+index+"|"+step.kind+"|"+step.target+"|"+step.component+"|"+step.property+"|"+targetId;
            return string.Equals(lessonKey,key,StringComparison.Ordinal);
        }

        static FocusResult CloneResult(FocusResult r)
        {
            var c=new FocusResult();
            if(r==null) return c;
            c.key=r.key; c.target=r.target; c.component=r.component; c.property=r.property; c.label=r.label;
            c.status=r.status; c.provider=r.provider; c.action=r.action; c.message=r.message;
            c.shown=r.shown; c.rect=r.rect;
            c.rectangles=r.rectangles??Array.Empty<Rect>();
            if(c.rectangles.Length>0) c.rectangles=(Rect[])c.rectangles.Clone();
            return c;
        }

        // Generic entry point for other editor features and tests.
        public static void SetContext(string owner,IEnumerable<FocusRequest> list)
        {
            EnsureHook();
            string nextOwner=owner??ContextOwner;
            var incoming=new List<FocusRequest>();
            var sig=new System.Text.StringBuilder();
            sig.Append(nextOwner).Append('\n');
            if(list!=null)
            {
                foreach(var req in list)
                {
                    if(req==null) continue;
                    var copy=CloneRequest(req);
                    incoming.Add(copy);
                    AppendRequestSignature(sig,copy);
                }
            }
            string nextSignature=sig.ToString();
            if(contextActive&&string.Equals(Owner(),nextOwner,StringComparison.Ordinal)&&string.Equals(contextSignature,nextSignature,StringComparison.Ordinal))
            {
                dirty=dirty||!EnvironmentReady();
                EnsureTick();
                return;
            }
            contextOwner=nextOwner;
            contextSignature=nextSignature;
            lessonKey="";
            ReplaceRequests(incoming);
            dirty=true;
            if(incoming.Count==0)
            {
                contextActive=false;
                results=Array.Empty<FocusResult>();
                ClearVisualsOnly();
                StopTickIfIdle();
                return;
            }
            contextActive=true;
            EnsureTick();
            nextRefreshAt=0;
            RefreshNow();
        }

        static string contextOwner=ContextOwner;
        static string Owner() { return contextOwner??ContextOwner; }

        public static void SetLessonContext(Lessons.Pack pack,int index,Lessons.Step step)
        {
            EnsureHook();
            if(pack==null||step==null)
            {
                ClearContext(ContextOwner);
                return;
            }
            UnityEngine.Object target=Lessons.HighlightTargetFor(step);
            int targetId=target!=null?target.GetInstanceID():0;
            string nextKey=Lessons.ActiveDeveloper+"|"+pack.id+"|"+index+"|"+step.kind+"|"+step.target+"|"+step.component+"|"+step.property+"|"+targetId;
            if(contextActive&&string.Equals(lessonKey,nextKey,StringComparison.Ordinal)&&string.Equals(Owner(),ContextOwner,StringComparison.Ordinal))
            {
                dirty=dirty||!EnvironmentReady();
                EnsureTick();
                return;
            }
            var built=RequestsForLesson(pack,step,target);
            contextOwner=ContextOwner;
            lessonKey=nextKey;
            if(built.Count==0)
            {
                contextActive=false;
                contextSignature="";
                requests.Clear();
                results=Array.Empty<FocusResult>();
                dirty=true;
                ClearVisualsOnly();
                StopTickIfIdle();
                return;
            }
            PrepareBuiltRequests(built);
            contextActive=true;
            dirty=true;
            EnsureTick();
            nextRefreshAt=0;
            RefreshNow();
        }

        static void EnsureHook()
        {
            if(!hooked) Hook();
        }

        static FocusRequest CloneRequest(FocusRequest req)
        {
            var c=new FocusRequest();
            c.key=req.key??""; c.targetName=req.targetName??""; c.component=req.component??"";
            c.alternatives=req.alternatives!=null?(string[])req.alternatives.Clone():Array.Empty<string>();
            c.property=req.property??""; c.label=req.label??""; c.guidance=req.guidance??"";
            c.target=req.target; c.objectLevel=req.objectLevel;
            return c;
        }

        static void AppendRequestSignature(System.Text.StringBuilder sig,FocusRequest r)
        {
            sig.Append(r.key).Append('|').Append(r.targetName).Append('|').Append(r.component).Append('|')
               .Append(r.property).Append('|').Append(r.label).Append('|').Append(r.objectLevel?'1':'0').Append('|')
               .Append(r.target!=null?r.target.GetInstanceID():0);
            if(r.alternatives!=null) for(int i=0;i<r.alternatives.Length;i++) sig.Append(',').Append(r.alternatives[i]);
            sig.Append('\n');
        }

        static void PrepareBuiltRequests(List<FocusRequest> list)
        {
            var sig=new System.Text.StringBuilder();
            sig.Append(ContextOwner).Append('\n');
            if(list!=null) foreach(var r in list) AppendRequestSignature(sig,r);
            contextSignature=sig.ToString();
            ReplaceRequests(list);
        }

        static void ReplaceRequests(List<FocusRequest> list)
        {
            requests.Clear();
            if(list!=null) foreach(var r in list) if(r!=null) requests.Add(r);
        }

        internal static List<FocusRequest> RequestsForLessonForTest(Lessons.Step step,UnityEngine.Object target)
        {
            return RequestsForLesson(null,step,target);
        }

        static List<FocusRequest> RequestsForLesson(Lessons.Pack pack,Lessons.Step step,UnityEngine.Object target)
        {
            var list=new List<FocusRequest>();
            if(step==null) return list;
            string kind=step.kind??"";
            if(string.Equals(kind,"saved",StringComparison.Ordinal)||
               string.Equals(kind,"package",StringComparison.Ordinal)||
               string.Equals(kind,"inputSystem",StringComparison.Ordinal)||
               string.Equals(kind,"sceneOpen",StringComparison.Ordinal)||
               string.Equals(kind,"reviewCheckpoint",StringComparison.Ordinal))
                return list;
            bool assetKind=IsAssetKind(kind);
            if(assetKind)
            {
                string label=AssetLabel(step,target);
                list.Add(new FocusRequest{
                    key="asset:"+kind+":"+step.target,
                    targetName=string.IsNullOrEmpty(label)?step.target:label,
                    target=target,
                    objectLevel=true,
                    label=label,
                    guidance="Locate "+label+" in the Project window."
                });
                return list;
            }
            if(target==null) return list;
            string targetName=string.IsNullOrEmpty(step.target)?"target":step.target;
            if(string.Equals(kind,"exists",StringComparison.Ordinal)||
               string.Equals(kind,"selected",StringComparison.Ordinal)||
               string.Equals(kind,"prefabInstance",StringComparison.Ordinal))
            {
                list.Add(new FocusRequest{
                    key="object:"+kind+":"+targetName,
                    targetName=targetName, target=target, objectLevel=true,
                    label=targetName,
                    guidance=string.Equals(kind,"selected",StringComparison.Ordinal)
                        ?"Select "+targetName+" in the Hierarchy."
                        :"Select "+targetName+" in the Hierarchy to inspect it."
                });
                return list;
            }
            if(string.Equals(kind,"position",StringComparison.Ordinal))
                return One(list,targetName,target,"Transform",null,"m_LocalPosition","Position","");
            if(string.Equals(kind,"rotation",StringComparison.Ordinal))
                return One(list,targetName,target,"Transform",null,"m_LocalRotation","Rotation","");
            if(string.Equals(kind,"scale",StringComparison.Ordinal))
                return One(list,targetName,target,"Transform",null,"m_LocalScale","Scale","");
            if(string.Equals(kind,"trigger",StringComparison.Ordinal))
                return One(list,targetName,target,DefaultComponent(step.component,"Collider"),step.alternatives,"m_IsTrigger","Is Trigger","");
            if(string.Equals(kind,"enabled",StringComparison.Ordinal))
                return One(list,targetName,target,DefaultComponent(step.component,"Behaviour"),step.alternatives,"m_Enabled","Enabled","");
            if(string.Equals(kind,"property",StringComparison.Ordinal))
                return One(list,targetName,target,DefaultComponent(step.component,"Component"),step.alternatives,step.property??"",PropertyLabel(step.property),"");
            if(string.Equals(kind,"component",StringComparison.Ordinal))
                return One(list,targetName,target,step.component??"",step.alternatives,"",ComponentLabel(step.component,step.alternatives),"Choose "+ComponentChoice(step.component,step.alternatives)+" in the Inspector.");
            if(string.Equals(kind,"componentAbsent",StringComparison.Ordinal))
                return One(list,targetName,target,step.component??"",step.alternatives,"",ComponentLabel(step.component,step.alternatives),"Remove "+ComponentChoice(step.component,step.alternatives)+" from "+targetName+" in the Inspector.");
            if(string.Equals(kind,"script",StringComparison.Ordinal))
                return One(list,targetName,target,step.component??"",step.alternatives,"",ComponentLabel(step.component,step.alternatives),"Attach "+ComponentChoice(step.component,step.alternatives)+" to "+targetName+" in the Inspector.");
            if(string.Equals(kind,"mesh",StringComparison.Ordinal))
                return One(list,targetName,target,DefaultComponent(step.component,"MeshFilter"),step.alternatives,"m_Mesh","Mesh","");
            if(string.Equals(kind,"tag",StringComparison.Ordinal))
                return One(list,targetName,target,"UnityEngine.GameObject",null,"m_TagString","Tag","");
            if(string.Equals(kind,"layer",StringComparison.Ordinal))
                return One(list,targetName,target,"UnityEngine.GameObject",null,"m_Layer","Layer","");
            if(string.Equals(kind,"active",StringComparison.Ordinal))
                return One(list,targetName,target,"UnityEngine.GameObject",null,"m_IsActive","Active","");
            if(string.Equals(kind,"parent",StringComparison.Ordinal))
            {
                var req=new FocusRequest{
                    key="component:parent:"+targetName,
                    targetName=targetName, target=target, component="Transform", objectLevel=false,
                    label="Transform",
                    guidance="In the Hierarchy, drag "+targetName+" onto its new parent (or set Parent in Transform)."
                };
                list.Add(req);
                return list;
            }
            return list;
        }

        static List<FocusRequest> One(List<FocusRequest> list,string targetName,UnityEngine.Object target,string component,string[] alternatives,string property,string label,string guidance)
        {
            string accepted=ComponentChoice(component,alternatives);
            string key="component:"+targetName+":"+accepted+":"+(property??"");
            list.Add(new FocusRequest{
                key=key,
                targetName=targetName,
                target=target,
                component=component??"",
                alternatives=alternatives??Array.Empty<string>(),
                property=property??"",
                label=label??"",
                guidance=guidance??""
            });
            return list;
        }

        static bool IsAssetKind(string kind)
        {
            return string.Equals(kind,"asset",StringComparison.Ordinal)||
                   string.Equals(kind,"folder",StringComparison.Ordinal)||
                   string.Equals(kind,"scriptAsset",StringComparison.Ordinal)||
                   string.Equals(kind,"inputAction",StringComparison.Ordinal)||
                   string.Equals(kind,"inputBinding",StringComparison.Ordinal)||
                   string.Equals(kind,"inputComposite",StringComparison.Ordinal);
        }

        static string AssetLabel(Lessons.Step step,UnityEngine.Object target)
        {
            if(target!=null&&!string.IsNullOrEmpty(target.name)) return target.name;
            string raw=!string.IsNullOrEmpty(step.value)?step.value:(step.target??"");
            raw=raw.TrimEnd('/');
            int slash=raw.LastIndexOf('/');
            string label=slash>=0?raw.Substring(slash+1):raw;
            return string.IsNullOrEmpty(label)?"asset":label;
        }

        static string DefaultComponent(string component,string fallback)
        {
            return string.IsNullOrEmpty(component)?fallback:component;
        }

        static string ComponentChoice(string component,string[] alternatives)
        {
            var names=new List<string>();
            if(!string.IsNullOrEmpty(component)) names.Add(DisplayTypeName(component));
            if(alternatives!=null) foreach(var a in alternatives) if(!string.IsNullOrEmpty(a)&&!names.Contains(DisplayTypeName(a))) names.Add(DisplayTypeName(a));
            return names.Count==0?"Component":string.Join(" or ",names.ToArray());
        }

        static string ComponentLabel(string component,string[] alternatives)
        {
            return ComponentChoice(component,alternatives);
        }

        static string DisplayTypeName(string raw)
        {
            if(string.IsNullOrEmpty(raw)) return "";
            string value=raw.Trim();
            int dot=value.LastIndexOf('.');
            if(dot>=0&&dot<value.Length-1) value=value.Substring(dot+1);
            int plus=value.LastIndexOf('+');
            if(plus>=0&&plus<value.Length-1) value=value.Substring(plus+1);
            return value;
        }

        static string PropertyLabel(string property)
        {
            if(string.IsNullOrEmpty(property)) return "";
            string path=property;
            int dot=path.LastIndexOf('.');
            string tail=dot>=0?path.Substring(dot+1):path;
            switch(tail)
            {
                case "m_LocalPosition": return "Position";
                case "m_LocalRotation": return "Rotation";
                case "m_LocalScale": return "Scale";
                case "m_IsTrigger": return "Is Trigger";
                case "m_Enabled": return "Enabled";
                case "m_Mesh": return "Mesh";
                case "m_TagString": return "Tag";
                case "m_Layer": return "Layer";
                case "m_IsActive": return "Active";
                case "m_Mass": return "Mass";
                case "m_UseGravity": return "Use Gravity";
                case "m_IsKinematic": return "Is Kinematic";
                case "m_Constraints": return "Constraints";
                case "m_SharedMaterial": return "Material";
            }
            if(tail.StartsWith("m_",StringComparison.Ordinal)) tail=tail.Substring(2);
            if(string.IsNullOrEmpty(tail)) return property;
            var sb=new System.Text.StringBuilder();
            for(int i=0;i<tail.Length;i++)
            {
                char c=tail[i];
                if(c=='_') { sb.Append(' '); continue; }
                if(i>0&&char.IsUpper(c)&&!char.IsUpper(tail[i-1])&&sb.Length>0&&sb[sb.Length-1]!=' ') sb.Append(' ');
                sb.Append(i==0?char.ToUpperInvariant(c):c);
            }
            return sb.ToString();
        }

        public static void ClearContext(string owner=null)
        {
            if(!string.IsNullOrEmpty(owner)&&contextActive&&!string.Equals(Owner(),owner,StringComparison.Ordinal)) return;
            contextActive=false;
            lessonKey="";
            contextSignature="";
            requests.Clear();
            results=Array.Empty<FocusResult>();
            dirty=true;
            ClearVisualsOnly();
            StopTickIfIdle();
        }

        // Manual, explicit navigation. Call only from a user-requested Highlight action.
        public static bool Reveal(UnityEngine.Object target)
        {
            if(target==null) return false;
            GameObject go=target as GameObject;
            if(go==null)
            {
                Component component=target as Component;
                if(component!=null) go=component.gameObject;
            }
            if(go!=null&&go.scene.IsValid())
            {
                Selection.activeGameObject=go;
                EditorGUIUtility.PingObject(go);
            }
            else
            {
                EditorGUIUtility.PingObject(target);
            }
            dirty=true;
            if(contextActive) RefreshNow();
            return true;
        }

        public static void RefreshNow()
        {
            if(!contextActive){ ClearVisualsOnly(); return; }
            dirty=false;
            nextRefreshAt=EditorApplication.timeSinceStartup+RefreshInterval;
            string blocked=BlockedReason();
            if(blocked!=null)
            {
                ClearVisualsOnly();
                results=BuildBlockedResults(blocked);
                return;
            }
            var windows=FindVisibleInspectorWindows();
            if(windows.Count==0)
            {
                ClearVisualsOnly();
                results=BuildFallbackResults(null,"Open the Inspector to see your target.");
                return;
            }
            WindowScan chosen=null;
            for(int i=0;i<windows.Count;i++)
            {
                var scan=Scan(windows[i]);
                if(scan==null) continue;
                if(chosen==null) chosen=scan;
                bool showsAny=false;
                for(int r=0;r<requests.Count;r++)
                {
                    var requested=RequestTarget(requests[r]);
                    if(requested!=null&&WindowShows(scan,requested)) { showsAny=true; break; }
                }
                if(showsAny){ chosen=scan; break; }
            }
            if(chosen==null)
            {
                ClearVisualsOnly();
                results=BuildFallbackResults(null,"Open the Inspector to see your target.");
                return;
            }
            bool debugger=EnsureDebuggerAttached(chosen.window);
            List<DrawInstr> draws=new List<DrawInstr>();
            List<PropInstr> props=new List<PropInstr>();
            if(debugger) CollectDebugInstructions(out draws,out props);
            if(debugger&&draws.Count==0&&props.Count==0)
            {
                // The Inspector may not have painted since debugging attached; request one bounded repaint.
                if(!debugRepaintRequested)
                {
                    debugRepaintRequested=true;
                    try{ chosen.window.Repaint(); }catch{}
                }
            }
            else debugRepaintRequested=false;
            var newResults=ResolveAll(chosen,draws,props,debugger);
            results=newResults;
            UpdateOverlay(chosen,newResults);
        }

        static void Tick()
        {
            if(!contextActive){ ClearVisualsOnly(); StopTickIfIdle(); return; }
            double now=EditorApplication.timeSinceStartup;
            if(!dirty&&now<nextRefreshAt) return;
            RefreshNow();
        }

        static string BlockedReason()
        {
            if(!TutorHub.AutoHighlight) return "Auto-highlight is off in Settings.";
            if(!TutorHub.TrustedHighlightAllowed) return "Turn on trusted guidance and detailed evidence in Settings to show guides.";
            if(EditorApplication.isPlayingOrWillChangePlaymode) return "Guides pause outside Edit Mode.";
            if(EditorApplication.isCompiling||EditorApplication.isUpdating) return "Guides pause while Unity is compiling or updating.";
            if(TutorAutomation.AutomationActive||VirtualInput.Busy||PhysicalInput.Busy) return "Guides pause while automation is running.";
            return null;
        }

        static bool EnvironmentReady()
        {
            return BlockedReason()==null;
        }

        static FocusResult[] BuildBlockedResults(string message)
        {
            var list=new FocusResult[requests.Count];
            for(int i=0;i<requests.Count;i++)
            {
                var r=requests[i];
                var res=NewResult(r);
                res.status=StatusUnavailable; res.provider="none"; res.action="enable-or-wait";
                res.message=message; res.shown=false;
                list[i]=res;
            }
            return list;
        }

        static FocusResult[] BuildFallbackResults(WindowScan scan,string message)
        {
            var list=new FocusResult[requests.Count];
            for(int i=0;i<requests.Count;i++)
            {
                var r=requests[i];
                var res=NewResult(r);
                res.status=StatusUnavailable; res.provider="none"; res.action="open-inspector";
                res.message=string.IsNullOrEmpty(r.targetName)?message:"Open the Inspector for "+r.targetName+".";
                list[i]=res;
            }
            return list;
        }

        static FocusResult NewResult(FocusRequest r)
        {
            return new FocusResult{
                key=r.key??"", target=r.targetName??"", component=ComponentChoice(r.component,r.alternatives),
                property=r.property??"", label=r.label??""
            };
        }

        static UnityEngine.Object RequestTarget(FocusRequest r)
        {
            if(r==null) return null;
            UnityEngine.Object t=r.target;
            if(t==null) return null;
            GameObject go=t as GameObject;
            if(go!=null) return go;
            Component c=t as Component;
            if(c!=null) return c.gameObject;
            return t;
        }

        static List<EditorWindow> FindVisibleInspectorWindows()
        {
            var found=new List<EditorWindow>();
            EditorWindow[] all;
            try{ all=Resources.FindObjectsOfTypeAll<EditorWindow>(); }
            catch{ return found; }
            for(int i=0;i<all.Length;i++)
            {
                var w=all[i];
                if(w==null||!IsInspectorWindow(w)) continue;
                var root=w.rootVisualElement;
                if(root==null||root.panel==null) continue;
                Rect b=root.worldBound;
                if(b.width<60||b.height<60) continue;
                found.Add(w);
            }
            return found;
        }

        static bool IsInspectorWindow(EditorWindow w)
        {
            if(w==null) return false;
            Type t=w.GetType();
            while(t!=null)
            {
                if(string.Equals(t.FullName,"UnityEditor.InspectorWindow",StringComparison.Ordinal)) return true;
                t=t.BaseType;
            }
            return string.Equals(w.GetType().Name,"InspectorWindow",StringComparison.Ordinal);
        }

        static WindowScan Scan(EditorWindow window)
        {
            if(window==null) return null;
            var root=window.rootVisualElement;
            if(root==null||root.panel==null) return null;
            var scan=new WindowScan{window=window,root=root,rootBound=root.worldBound};
            if(scan.rootBound.width<40||scan.rootBound.height<40) return null;
            Rect viewport=scan.rootBound;
            bool foundViewport=false;
            float bestViewportArea=0f;
            var stack=new Stack<VisualElement>();
            stack.Push(root);
            while(stack.Count>0)
            {
                var current=stack.Pop();
                if(current==null) continue;
                string name=current.name??"";
                if(string.Equals(name,"unity-content-viewport",StringComparison.Ordinal))
                {
                    Rect vb=current.worldBound;
                    float area=vb.width*vb.height;
                    if(vb.width>20&&vb.height>20&&area>=bestViewportArea)
                    {
                        viewport=vb;
                        bestViewportArea=area;
                        foundViewport=true;
                    }
                }
                for(int i=0;i<current.hierarchy.childCount;i++) stack.Push(current.hierarchy[i]);
            }
            if(foundViewport)
            {
                float xMin=Mathf.Max(viewport.xMin,scan.rootBound.xMin);
                float yMin=Mathf.Max(viewport.yMin,scan.rootBound.yMin);
                float xMax=Mathf.Min(viewport.xMax,scan.rootBound.xMax);
                float yMax=Mathf.Min(viewport.yMax,scan.rootBound.yMax);
                if(xMax>xMin&&yMax>yMin) viewport=new Rect(xMin,yMin,xMax-xMin,yMax-yMin);
                else viewport=scan.rootBound;
            }
            scan.viewport=viewport;
            var walk=new Stack<VisualElement>();
            for(int i=root.hierarchy.childCount-1;i>=0;i--) walk.Push(root.hierarchy[i]);
            while(walk.Count>0)
            {
                var el=walk.Pop();
                if(el==null) continue;
                if(IsInspectorElement(el))
                {
                    var target=InspectorTarget(el,out bool sole);
                    Rect body=el.worldBound;
                    if(target!=null&&body.width>0&&body.height>0)
                    {
                        scan.refs.Add(new InspectorRef{
                            element=el,target=target,sole=sole,body=body,wrapper=WrapperBounds(el,body,scan)
                        });
                    }
                }
                for(int i=el.hierarchy.childCount-1;i>=0;i--) walk.Push(el.hierarchy[i]);
            }
            return scan;
        }

        static Rect WrapperBounds(VisualElement el,Rect body,WindowScan scan)
        {
            Rect best=body;
            VisualElement p=el.hierarchy.parent;
            for(int depth=0;depth<3&&p!=null&&p!=scan.root;depth++)
            {
                string tn=p.GetType().Name??"";
                if(string.Equals(tn,"EditorElement",StringComparison.Ordinal))
                {
                    Rect r=p.worldBound;
                    if(r.width+0.5f>=body.width&&r.height+0.5f>=body.height&&r.width<=scan.rootBound.width+2&&r.height<=scan.rootBound.height+2&&r.height>0)
                    {
                        if(r.height>best.height) best=r;
                    }
                    break;
                }
                p=p.hierarchy.parent;
            }
            return best;
        }

        static bool IsInspectorElement(VisualElement e)
        {
            if(e==null) return false;
            Type t=e.GetType();
            return string.Equals(t.Name,"InspectorElement",StringComparison.Ordinal)||
                   (t.FullName!=null&&t.FullName.EndsWith(".InspectorElement",StringComparison.Ordinal));
        }

        static UnityEngine.Object InspectorTarget(VisualElement element,out bool sole)
        {
            sole=true;
            try
            {
                Type t=element.GetType();
                if(!InspectorTargetMembers.TryGetValue(t,out MemberInfo member))
                {
                    member=t.GetProperty("editor",InstanceFlags);
                    if(member==null) member=t.GetField("m_Editor",InstanceFlags);
                    InspectorTargetMembers[t]=member;
                }
                object value=null;
                if(member is PropertyInfo prop)
                {
                    if(!prop.CanRead) return null;
                    value=prop.GetValue(element,null);
                }
                else if(member is FieldInfo field) value=field.GetValue(element);
                Editor editor=value as Editor;
                if(editor==null) return null;
                var targets=editor.targets;
                if(targets==null||targets.Length==0) return null;
                sole=targets.Length==1;
                return sole?editor.target:null;
            }
            catch{ return null; }
        }

        static bool WindowShows(WindowScan scan,UnityEngine.Object target)
        {
            if(scan==null||target==null) return false;
            for(int i=0;i<scan.refs.Count;i++)
            {
                var r=scan.refs[i];
                if(r.sole&&r.target==target&&IsVisibleRect(r.body,scan)) return true;
            }
            return false;
        }

        static bool IsVisibleRect(Rect r,WindowScan scan)
        {
            if(r.width<=1f||r.height<=1f) return false;
            return r.xMin>=scan.viewport.xMin-1f&&r.yMin>=scan.viewport.yMin-1f&&
                   r.xMax<=scan.viewport.xMax+1f&&r.yMax<=scan.viewport.yMax+1f&&
                   r.xMin>=scan.rootBound.xMin-1f&&r.yMin>=scan.rootBound.yMin-1f&&
                   r.xMax<=scan.rootBound.xMax+1f&&r.yMax<=scan.rootBound.yMax+1f;
        }

        static bool IsInside(Rect r,Rect outer)
        {
            return r.width>0&&r.height>0&&r.xMin>=outer.xMin-1f&&r.yMin>=outer.yMin-1f&&r.xMax<=outer.xMax+1f&&r.yMax<=outer.yMax+1f;
        }

        static FocusResult[] ResolveAll(WindowScan scan,List<DrawInstr> draws,List<PropInstr> props,bool debugger)
        {
            var headers=ParseHeaders(draws);
            var list=new FocusResult[requests.Count];
            for(int i=0;i<requests.Count;i++)
                list[i]=ResolveRequest(requests[i],scan,draws,props,headers,debugger);
            return list;
        }

        static FocusResult ResolveRequest(FocusRequest req,WindowScan scan,List<DrawInstr> draws,List<PropInstr> props,List<HeaderEntry> headers,bool debugger)
        {
            var res=NewResult(req);
            UnityEngine.Object target=RequestTarget(req);
            if(target==null)
            {
                res.status=StatusUnavailable; res.provider="none"; res.action="locate-target";
                res.message=req.objectLevel&&!string.IsNullOrEmpty(req.targetName)
                    ?"Locate or select "+req.targetName+" first, then highlight again."
                    :"The target is not available in the scene.";
                return res;
            }
            bool asset=!(target is GameObject)&&!(target is Component);
            bool shown=WindowShows(scan,target);
            if(asset)
            {
                ResolveAsset(req,res,scan,shown);
                return res;
            }
            GameObject go=target as GameObject;
            if(!shown)
            {
                res.status=StatusObject; res.provider="none"; res.action="select-object";
                res.message=string.IsNullOrEmpty(req.component)&&req.objectLevel
                    ?"Select "+req.targetName+" in the Hierarchy to show it in the Inspector."
                    :"Select "+req.targetName+" in the Hierarchy, then use the Inspector to "+ActionPurpose(req)+".";
                if(!string.IsNullOrEmpty(req.guidance)&&string.IsNullOrEmpty(req.component)) res.message=req.guidance;
                return res;
            }
            if(string.Equals(req.component,"UnityEngine.GameObject",StringComparison.Ordinal))
            {
                ResolveGameObjectProperty(req,res,go,scan,draws,props);
                return res;
            }
            if(req.objectLevel&&string.IsNullOrEmpty(req.component)&&string.IsNullOrEmpty(req.property))
            {
                ResolveObject(req,res,target,go,scan,draws);
                return res;
            }
            ResolveComponent(req,res,go,scan,draws,props,headers,debugger);
            return res;
        }

        static string ActionPurpose(FocusRequest req)
        {
            if(!string.IsNullOrEmpty(req.property)) return "see "+(!string.IsNullOrEmpty(req.label)?req.label:req.property);
            if(!string.IsNullOrEmpty(req.component)) return "locate "+ComponentChoice(req.component,req.alternatives);
            return "inspect it";
        }

        static bool ResolveAsset(FocusRequest req,FocusResult res,WindowScan scan,bool shown)
        {
            if(!shown)
            {
                res.status=StatusObject; res.provider="none"; res.action="reveal-asset";
                res.message="Locate "+req.targetName+" in the Project window, or click Highlight to reveal it.";
                return true;
            }
            if(FindAssetInspectorBounds(scan,req.target,out Rect rect))
            {
                res.status=StatusExact; res.provider="inspector-uielements"; res.action="shown";
                res.shown=true; res.rect=rect; res.rectangles=new[]{rect};
                res.message=req.targetName+" is shown in the Inspector.";
                return true;
            }
            res.status=StatusUnavailable; res.provider="none"; res.action="reveal-asset";
            res.message="The Inspector is showing "+req.targetName+" but its preview is not fully visible. Locate it in the Project window.";
            return true;
        }

        static bool FindAssetInspectorBounds(WindowScan scan,UnityEngine.Object target,out Rect rect)
        {
            rect=new Rect();
            for(int i=0;i<scan.refs.Count;i++)
            {
                var r=scan.refs[i];
                if(r.sole&&r.target==target&&IsVisibleRect(r.wrapper,scan)&&r.wrapper.height>=24)
                {
                    rect=r.wrapper;
                    return true;
                }
            }
            return false;
        }

        static void ResolveObject(FocusRequest req,FocusResult res,UnityEngine.Object target,GameObject go,WindowScan scan,List<DrawInstr> draws)
        {
            if(TryFindObjectHeader(draws,out Rect header))
            {
                res.status=StatusExact; res.provider="rendered-imgui"; res.action="shown";
                res.shown=true; res.rect=header; res.rectangles=new[]{header};
                res.message=req.targetName+" is shown in the Inspector.";
                if(!string.IsNullOrEmpty(req.guidance)) res.message=req.guidance;
                return;
            }
            for(int i=0;i<scan.refs.Count;i++)
            {
                var r=scan.refs[i];
                if(r.sole&&r.target==go&&IsVisibleRect(r.wrapper,scan)&&r.wrapper.height>=28)
                {
                    res.status=StatusExact; res.provider="inspector-uielements"; res.action="shown";
                    res.shown=true; res.rect=r.wrapper; res.rectangles=new[]{r.wrapper};
                    res.message=req.targetName+" is shown in the Inspector.";
                    if(!string.IsNullOrEmpty(req.guidance)) res.message=req.guidance;
                    return;
                }
            }
            res.status=StatusObject; res.provider="none"; res.action="select-object";
            res.message="Select "+req.targetName+" in the Hierarchy to inspect it.";
            if(!string.IsNullOrEmpty(req.guidance)) res.message=req.guidance;
        }

        static bool TryFindObjectHeader(List<DrawInstr> draws,out Rect header)
        {
            header=new Rect();
            for(int i=0;i<draws.Count;i++)
            {
                if(string.Equals(draws[i].label,"IN BigTitle",StringComparison.Ordinal)&&draws[i].rect.width>80&&draws[i].rect.height>=20)
                {
                    header=draws[i].rect;
                    return true;
                }
            }
            for(int i=0;i<draws.Count;i++)
            {
                if(string.Equals(draws[i].label,"BoldTextField",StringComparison.Ordinal)&&draws[i].rect.width>30&&draws[i].rect.height>=14)
                {
                    header=draws[i].rect;
                    return true;
                }
            }
            return false;
        }

        static void ResolveGameObjectProperty(FocusRequest req,FocusResult res,GameObject go,WindowScan scan,List<DrawInstr> draws,List<PropInstr> props)
        {
            Type goType=typeof(GameObject);
            string path=req.property;
            Rect exact;
            bool found=FindPropertyRect(props,goType,path,out exact);
            if(found&&IsVisibleRect(exact,scan))
            {
                res.status=StatusExact; res.provider="rendered-imgui"; res.action="shown";
                res.shown=true; res.rect=exact; res.rectangles=new[]{exact};
                res.message=(string.IsNullOrEmpty(req.label)?PropertyLabel(path):req.label)+" on "+req.targetName+" is shown in the Inspector.";
                return;
            }
            if(TryFindObjectHeader(draws,out Rect header)&&IsVisibleRect(header,scan))
            {
                res.status=StatusParent; res.provider="rendered-imgui"; res.action="scroll-inspector";
                res.shown=true; res.rect=header; res.rectangles=new[]{header};
                res.message="In the Inspector, locate "+(string.IsNullOrEmpty(req.label)?PropertyLabel(path):req.label)+" on "+req.targetName+".";
                return;
            }
            for(int i=0;i<scan.refs.Count;i++)
            {
                var r=scan.refs[i];
                if(r.sole&&r.target==go&&IsVisibleRect(r.wrapper,scan)&&r.wrapper.height>=24)
                {
                    res.status=StatusParent; res.provider="inspector-uielements"; res.action="scroll-inspector";
                    res.shown=true; res.rect=r.wrapper; res.rectangles=new[]{r.wrapper};
                    res.message="In the Inspector, locate "+(string.IsNullOrEmpty(req.label)?PropertyLabel(path):req.label)+" on "+req.targetName+".";
                    return;
                }
            }
            res.status=StatusObject; res.provider="none"; res.action="scroll-inspector";
            res.message="In the Inspector, locate "+(string.IsNullOrEmpty(req.label)?PropertyLabel(path):req.label)+" on "+req.targetName+".";
        }

        static void ResolveComponent(FocusRequest req,FocusResult res,GameObject go,WindowScan scan,List<DrawInstr> draws,List<PropInstr> props,List<HeaderEntry> headers,bool debugger)
        {
            var matching=MatchingComponents(go,req);
            if(matching.Count==0)
            {
                ResolveMissingComponent(req,res,draws,scan,debugger);
                return;
            }
            if(!string.IsNullOrEmpty(req.property))
            {
                ResolveProperty(req,res,matching,scan,draws,props,headers,debugger);
                return;
            }
            ResolveComponentPresent(req,res,matching,scan,draws,headers,debugger);
        }

        static void ResolveMissingComponent(FocusRequest req,FocusResult res,List<DrawInstr> draws,WindowScan scan,bool debugger)
        {
            string choice=ComponentChoice(req.component,req.alternatives);
            Rect addRect;
            if(debugger&&TryFindDrawButton(draws,"Add Component",out addRect)&&IsVisibleRect(addRect,scan))
            {
                res.status=StatusObject; res.provider="rendered-imgui"; res.action="add-component";
                res.shown=true; res.rect=addRect; res.rectangles=new[]{addRect};
                res.message="In the Inspector, click Add Component and choose "+choice+".";
                return;
            }
            res.status=StatusUnavailable; res.provider="none"; res.action="add-component";
            res.message="In the Inspector for "+req.targetName+", click Add Component and choose "+choice+".";
        }

        static bool TryFindDrawButton(List<DrawInstr> draws,string text,out Rect rect)
        {
            rect=new Rect();
            for(int i=0;i<draws.Count;i++)
            {
                if(draws[i].rect.width<20||draws[i].rect.height<14) continue;
                if(!string.Equals(draws[i].content,text,StringComparison.OrdinalIgnoreCase)&&
                   !string.Equals(draws[i].label,text,StringComparison.OrdinalIgnoreCase)) continue;
                rect=draws[i].rect;
                return true;
            }
            return false;
        }

        static void ResolveComponentPresent(FocusRequest req,FocusResult res,List<Component> matching,WindowScan scan,List<DrawInstr> draws,List<HeaderEntry> headers,bool debugger)
        {
            var rects=new List<Rect>();
            var providers=new List<string>();
            for(int i=0;i<matching.Count;i++)
            {
                var comp=matching[i];
                Rect rect;
                if(debugger&&TryFindComponentHeader(draws,headers,comp.GetType(),null,out rect)&&IsVisibleRect(rect,scan))
                {
                    rects.Add(rect); providers.Add("rendered-imgui");
                    continue;
                }
                if(TryFindComponentWrapper(scan,comp,out rect))
                {
                    rects.Add(rect); providers.Add("inspector-uielements");
                }
            }
            if(rects.Count==0)
            {
                res.status=StatusObject; res.provider="none"; res.action="scroll-inspector";
                res.message="Scroll the Inspector to "+(string.IsNullOrEmpty(req.label)?ComponentChoice(req.component,req.alternatives):req.label)+" on "+req.targetName+".";
                return;
            }
            res.status=StatusExact; res.provider=providers[0]; res.action="shown";
            res.shown=true; res.rect=rects[0]; res.rectangles=rects.ToArray();
            string title=string.IsNullOrEmpty(req.label)?DisplayTypeName(matching[0].GetType().Name):req.label;
            res.message=title+" is shown in the Inspector.";
            if(!string.IsNullOrEmpty(req.guidance)) res.message=req.guidance;
        }

        static void ResolveProperty(FocusRequest req,FocusResult res,List<Component> matching,WindowScan scan,List<DrawInstr> draws,List<PropInstr> props,List<HeaderEntry> headers,bool debugger)
        {
            string path=req.property;
            string label=string.IsNullOrEmpty(req.label)?PropertyLabel(path):req.label;
            var exactRects=new List<Rect>();
            var parentRects=new List<Rect>();
            var parentProviders=new List<string>();
            bool anyPropertyExists=false;
            bool anyOffscreen=false;
            string multipleNames="";
            for(int i=0;i<matching.Count;i++)
            {
                var comp=matching[i];
                bool exists=PropertyExists(comp,path);
                if(exists) anyPropertyExists=true;
                if(!exists) continue;
                if(i==0) multipleNames=DisplayTypeName(comp.GetType().Name);
                Rect exact;
                Rect union;
                if(debugger&&FindPropertyRect(props,comp.GetType(),path,out exact,out union))
                {
                    if(IsVisibleRect(exact,scan)) { exactRects.Add(exact); continue; }
                    if(IsVisibleRect(union,scan)) { exactRects.Add(union); continue; }
                    anyOffscreen=true;
                }
                Rect header;
                if(debugger&&TryFindComponentHeader(draws,headers,comp.GetType(),props,out header))
                {
                    if(IsVisibleRect(header,scan)) { parentRects.Add(header); parentProviders.Add("rendered-imgui"); continue; }
                    anyOffscreen=true;
                }
                Rect wrapper;
                if(TryFindComponentWrapper(scan,comp,out wrapper))
                {
                    if(IsVisibleRect(wrapper,scan)) { parentRects.Add(wrapper); parentProviders.Add("inspector-uielements"); }
                    else anyOffscreen=true;
                }
            }
            if(exactRects.Count>0)
            {
                res.status=StatusExact; res.provider="rendered-imgui"; res.action="shown";
                res.shown=true; res.rect=exactRects[0]; res.rectangles=exactRects.ToArray();
                res.message=label+" on "+req.targetName+" is shown in the Inspector.";
                return;
            }
            if(!anyPropertyExists)
            {
                res.status=StatusUnavailable; res.provider="none"; res.action="unavailable";
                res.message="The Inspector does not expose "+label+" on "+req.targetName+".";
                return;
            }
            if(parentRects.Count>0)
            {
                res.status=StatusParent; res.provider=parentProviders[0];
                res.action="expand-component";
                res.shown=true; res.rect=parentRects[0]; res.rectangles=parentRects.ToArray();
                res.message=anyOffscreen
                    ?"Scroll the Inspector to see "+label+" on "+req.targetName+"."
                    :"Expand "+(string.IsNullOrEmpty(multipleNames)?ComponentChoice(req.component,req.alternatives):multipleNames)+" or scroll the Inspector to see "+label+".";
                return;
            }
            res.status=StatusObject; res.provider="none";
            res.action=anyOffscreen?"scroll-inspector":"expand-component";
            res.message="Expand or scroll the Inspector to see "+label+" on "+req.targetName+".";
        }

        static bool PropertyExists(Component comp,string path)
        {
            if(comp==null||string.IsNullOrEmpty(path)) return false;
            Type t=comp.GetType();
            string key=(t.AssemblyQualifiedName??t.FullName??t.Name)+"|"+path;
            if(KnownSerializedProperties.TryGetValue(key,out bool known)) return known;
            bool exists=false;
            try
            {
                var so=new SerializedObject(comp);
                var prop=so.FindProperty(path);
                exists=prop!=null;
            }
            catch{ exists=false; }
            KnownSerializedProperties[key]=exists;
            return exists;
        }

        static bool FindPropertyRect(List<PropInstr> props,Type compType,string path,out Rect exact,out Rect union)
        {
            exact=new Rect();
            union=new Rect();
            bool foundExact=false;
            bool foundAny=false;
            for(int i=0;i<props.Count;i++)
            {
                var p=props[i];
                if(!TypeMatches(p.targetType,compType)) continue;
                if(string.IsNullOrEmpty(p.path)||p.rect.width<=0||p.rect.height<=0) continue;
                bool isExact=string.Equals(p.path,path,StringComparison.Ordinal);
                bool isChild=p.path.StartsWith(path+".",StringComparison.Ordinal);
                if(!isExact&&!isChild) continue;
                if(isExact&&!foundExact){ exact=p.rect; foundExact=true; }
                if(!foundAny){ union=p.rect; foundAny=true; }
                else union=UnionRect(union,p.rect);
            }
            if(foundExact) union=exact;
            return foundAny;
        }

        static bool FindPropertyRect(List<PropInstr> props,Type compType,string path,out Rect exact)
        {
            Rect union;
            return FindPropertyRect(props,compType,path,out exact,out union);
        }

        static Rect UnionRect(Rect a,Rect b)
        {
            float xMin=Mathf.Min(a.xMin,b.xMin);
            float yMin=Mathf.Min(a.yMin,b.yMin);
            float xMax=Mathf.Max(a.xMax,b.xMax);
            float yMax=Mathf.Max(a.yMax,b.yMax);
            return new Rect(xMin,yMin,xMax-xMin,yMax-yMin);
        }

        static bool TypeMatches(string targetTypeName,Type t)
        {
            if(string.IsNullOrEmpty(targetTypeName)||t==null) return false;
            string name=targetTypeName;
            int comma=name.IndexOf(',');
            if(comma>=0) name=name.Substring(0,comma).Trim();
            if(string.Equals(name,t.FullName,StringComparison.Ordinal)) return true;
            if(string.Equals(name,t.Name,StringComparison.Ordinal)) return true;
            string simple=DisplayTypeName(name);
            return string.Equals(simple,t.Name,StringComparison.Ordinal);
        }

        static List<Component> MatchingComponents(GameObject go,FocusRequest req)
        {
            var list=new List<Component>();
            var accepted=new List<string>();
            if(!string.IsNullOrEmpty(req.component)) accepted.Add(req.component);
            if(req.alternatives!=null) foreach(var a in req.alternatives) if(!string.IsNullOrEmpty(a)&&!accepted.Contains(a)) accepted.Add(a);
            if(accepted.Count==0||go==null) return list;
            Component[] comps;
            try{ comps=go.GetComponents<Component>(); }
            catch{ return list; }
            for(int i=0;i<comps.Length;i++)
            {
                var c=comps[i];
                if(c==null) continue;
                Type ct=c.GetType();
                bool matched=false;
                for(int a=0;a<accepted.Count;a++)
                {
                    Type required=ResolveComponentType(accepted[a]);
                    if(required!=null)
                    {
                        if(required.IsAssignableFrom(ct)) { matched=true; break; }
                    }
                    else if(string.Equals(accepted[a],ct.FullName,StringComparison.Ordinal)||string.Equals(accepted[a],ct.Name,StringComparison.Ordinal))
                    {
                        matched=true; break;
                    }
                }
                if(matched) list.Add(c);
            }
            return list;
        }

        static Type ResolveComponentType(string raw)
        {
            if(string.IsNullOrEmpty(raw)) return null;
            string key=raw.Trim();
            if(ResolvedComponentTypes.TryGetValue(key,out Type cached)) return cached;
            Type found=null;
            try
            {
                if(key.Contains("."))
                {
                    found=Type.GetType(key,false);
                    if(found==null)
                    {
                        var assemblies=AppDomain.CurrentDomain.GetAssemblies();
                        for(int i=0;i<assemblies.Length&&found==null;i++)
                        {
                            try{ found=assemblies[i].GetType(key,false); }catch{}
                        }
                    }
                }
                else
                {
                    found=typeof(GameObject).Assembly.GetType("UnityEngine."+key,false);
                    if(found==null) found=typeof(Collider).Assembly.GetType("UnityEngine."+key,false);
                    if(found==null)
                    {
                        var assemblies=AppDomain.CurrentDomain.GetAssemblies();
                        for(int i=0;i<assemblies.Length&&found==null;i++)
                        {
                            try
                            {
                                found=assemblies[i].GetType("UnityEngine."+key,false)??assemblies[i].GetType(key,false);
                            }
                            catch{}
                        }
                    }
                }
            }
            catch{ found=null; }
            ResolvedComponentTypes[key]=found;
            return found;
        }

        static List<HeaderEntry> ParseHeaders(List<DrawInstr> draws)
        {
            var list=new List<HeaderEntry>();
            Rect pending=new Rect();
            bool hasPending=false;
            for(int i=0;i<draws.Count;i++)
            {
                var d=draws[i];
                if(string.Equals(d.label,"IN Title",StringComparison.Ordinal)&&d.rect.width>40&&d.rect.height>=10)
                {
                    pending=d.rect; hasPending=true;
                }
                else if(string.Equals(d.label,"IN TitleText",StringComparison.Ordinal)&&!string.IsNullOrEmpty(d.content))
                {
                    list.Add(new HeaderEntry{title=d.content,header=hasPending?pending:d.rect,text=d.rect});
                    hasPending=false;
                }
            }
            return list;
        }

        static bool TryFindComponentHeader(List<DrawInstr> draws,List<HeaderEntry> headers,Type type,List<PropInstr> propsForType,out Rect rect)
        {
            rect=new Rect();
            if(type==null) return false;
            string nicified=ObjectNames.NicifyVariableName(type.Name);
            for(int i=0;i<headers.Count;i++)
            {
                string title=(headers[i].title??"").Trim();
                if(string.Equals(title,nicified,StringComparison.OrdinalIgnoreCase)||
                   string.Equals(title,type.Name,StringComparison.OrdinalIgnoreCase)||
                   string.Equals(title,type.FullName,StringComparison.OrdinalIgnoreCase))
                {
                    rect=headers[i].header.width>10?headers[i].header:headers[i].text;
                    return rect.width>10&&rect.height>4;
                }
            }
            if(propsForType!=null&&propsForType.Count>0)
            {
                float bestPropertyY=float.MaxValue;
                for(int i=0;i<propsForType.Count;i++)
                {
                    if(TypeMatches(propsForType[i].targetType,type)&&propsForType[i].rect.yMin<bestPropertyY) bestPropertyY=propsForType[i].rect.yMin;
                }
                if(bestPropertyY<float.MaxValue)
                {
                    bool found=false;
                    float bestBottom=float.MinValue;
                    for(int i=0;i<headers.Count;i++)
                    {
                        Rect h=headers[i].header;
                        if(h.yMax<=bestPropertyY+2f&&h.yMax>bestBottom&&bestPropertyY-h.yMax<420f)
                        {
                            bestBottom=h.yMax; rect=h; found=true;
                        }
                    }
                    if(found) return true;
                }
            }
            return false;
        }

        static bool TryFindComponentWrapper(WindowScan scan,Component comp,out Rect rect)
        {
            rect=new Rect();
            if(scan==null||comp==null) return false;
            for(int i=0;i<scan.refs.Count;i++)
            {
                var r=scan.refs[i];
                if(r.sole&&r.target==comp&&r.wrapper.width>20&&r.wrapper.height>8)
                {
                    rect=r.wrapper;
                    return true;
                }
            }
            return false;
        }

        static bool EnsureDebuggerAttached(EditorWindow window)
        {
            if(window==null) return false;
            if(debugWindow==window&&debugAvailable&&overlayParent!=null) return true;
            if(!ResolveDebugger()) return false;
            if(debugWindow!=window) ShutdownDebuggerOnly();
            try
            {
                object parentField=null;
                Type t=typeof(EditorWindow);
                while(t!=null&&parentField==null)
                {
                    var field=t.GetField("m_Parent",InstanceFlags|BindingFlags.DeclaredOnly);
                    if(field!=null) parentField=field.GetValue(window);
                    t=t.BaseType;
                }
                if(parentField==null) return false;
                debugWindow=window;
                debugWindowMethod.Invoke(null,new[]{parentField});
                debugRepaintRequested=false;
                try{ window.Repaint(); }catch{}
                return true;
            }
            catch
            {
                debugWindow=null;
                debugAvailable=false;
                return false;
            }
        }

        static bool ResolveDebugger()
        {
            if(debugResolved) return debugAvailable;
            debugResolved=true;
            debugAvailable=false;
            try
            {
                Assembly assembly=typeof(Editor).Assembly;
                debugHelperType=assembly.GetType("UnityEditor.GUIViewDebuggerHelper",false);
                drawInstructionType=assembly.GetType("UnityEditor.IMGUIDrawInstruction",false);
                propertyInstructionType=assembly.GetType("UnityEditor.IMGUIPropertyInstruction",false);
                if(debugHelperType==null||drawInstructionType==null||propertyInstructionType==null) return false;
                debugWindowMethod=FindMethod(debugHelperType,"DebugWindow",1);
                stopDebuggingMethod=FindMethod(debugHelperType,"StopDebugging",0);
                getDrawMethod=FindInstructionMethod(debugHelperType,"GetDrawInstructions",drawInstructionType);
                getPropertyMethod=FindInstructionMethod(debugHelperType,"GetPropertyInstructions",propertyInstructionType);
                if(debugWindowMethod==null||stopDebuggingMethod==null||getDrawMethod==null||getPropertyMethod==null) return false;
                drawRectField=drawInstructionType.GetField("rect",InstanceFlags);
                drawLabelField=drawInstructionType.GetField("label",InstanceFlags);
                drawContentField=drawInstructionType.GetField("usedGUIContent",InstanceFlags);
                propertyTypeField=propertyInstructionType.GetField("targetTypeName",InstanceFlags);
                propertyPathField=propertyInstructionType.GetField("path",InstanceFlags);
                propertyRectField=propertyInstructionType.GetField("rect",InstanceFlags);
                bool fieldsOk=drawRectField!=null&&drawLabelField!=null&&drawContentField!=null&&
                    propertyTypeField!=null&&propertyPathField!=null&&propertyRectField!=null;
                if(!fieldsOk) return false;
                debugAvailable=true;
                return true;
            }
            catch
            {
                debugAvailable=false;
                return false;
            }
        }

        static MethodInfo FindMethod(Type type,string name,int parameterCount)
        {
            var methods=type.GetMethods(StaticFlags);
            for(int i=0;i<methods.Length;i++)
            {
                if(!string.Equals(methods[i].Name,name,StringComparison.Ordinal)) continue;
                var p=methods[i].GetParameters();
                if(p.Length!=parameterCount) continue;
                if(parameterCount==1&&!string.Equals(p[0].ParameterType.Name,"GUIView",StringComparison.Ordinal)) continue;
                return methods[i];
            }
            return null;
        }

        static MethodInfo FindInstructionMethod(Type helper,string name,Type instructionType)
        {
            var methods=helper.GetMethods(StaticFlags);
            for(int i=0;i<methods.Length;i++)
            {
                if(!string.Equals(methods[i].Name,name,StringComparison.Ordinal)) continue;
                var p=methods[i].GetParameters();
                if(p.Length!=2) continue;
                if(!p[0].ParameterType.IsGenericType) continue;
                if(p[1].ParameterType!=typeof(bool)) continue;
                Type arg=p[0].ParameterType.GetGenericArguments()[0];
                if(arg==instructionType||arg.IsAssignableFrom(instructionType)||instructionType.IsAssignableFrom(arg)) return methods[i];
            }
            return null;
        }

        static void CollectDebugInstructions(out List<DrawInstr> draws,out List<PropInstr> props)
        {
            draws=new List<DrawInstr>();
            props=new List<PropInstr>();
            if(!debugAvailable) return;
            try
            {
                Type drawListType=typeof(List<>).MakeGenericType(drawInstructionType);
                Type propListType=typeof(List<>).MakeGenericType(propertyInstructionType);
                object drawList=Activator.CreateInstance(drawListType);
                object propList=Activator.CreateInstance(propListType);
                getDrawMethod.Invoke(null,new object[]{drawList,false});
                getPropertyMethod.Invoke(null,new object[]{propList,false});
                foreach(var item in (IEnumerable)drawList)
                {
                    if(item==null) continue;
                    Rect rect=(Rect)drawRectField.GetValue(item);
                    string label=drawLabelField.GetValue(item) as string;
                    object contentObj=drawContentField.GetValue(item);
                    string content=ExtractContent(contentObj);
                    if(string.IsNullOrEmpty(label)&&string.IsNullOrEmpty(content)) continue;
                    draws.Add(new DrawInstr{rect=rect,label=label??"",content=content??""});
                }
                foreach(var item in (IEnumerable)propList)
                {
                    if(item==null) continue;
                    string typeName=propertyTypeField.GetValue(item) as string;
                    string path=propertyPathField.GetValue(item) as string;
                    Rect rect=(Rect)propertyRectField.GetValue(item);
                    if(string.IsNullOrEmpty(typeName)||string.IsNullOrEmpty(path)) continue;
                    props.Add(new PropInstr{targetType=typeName,path=path,rect=rect});
                }
            }
            catch
            {
                debugAvailable=false;
                draws.Clear();
                props.Clear();
            }
        }

        static string ExtractContent(object content)
        {
            if(content==null) return "";
            if(content is string s) return s;
            var gui=content as GUIContent;
            if(gui!=null) return gui.text??"";
            Type t=content.GetType();
            if(!GUIContentTextField.TryGetValue(t,out FieldInfo field))
            {
                field=t.GetField("text",InstanceFlags);
                GUIContentTextField[t]=field;
            }
            if(field!=null)
            {
                try{ return field.GetValue(content) as string??""; }catch{}
            }
            return "";
        }

        static void UpdateOverlay(WindowScan scan,FocusResult[] resolved)
        {
            if(scan==null||scan.root==null||scan.root.panel==null) { ClearVisualsOnly(); return; }
            if(overlayParent!=scan.root||overlayRoot==null||overlayRoot.parent!=scan.root)
            {
                DetachOverlay();
                overlayParent=scan.root;
                overlayRoot=new VisualElement{name="TutorStudyVisualGuidance",pickingMode=PickingMode.Ignore};
                overlayRoot.style.position=Position.Absolute;
                overlayRoot.style.left=0; overlayRoot.style.top=0; overlayRoot.style.right=0; overlayRoot.style.bottom=0;
                overlayRoot.style.overflow=Overflow.Visible;
                overlayParent.Add(overlayRoot);
                overlayRoot.BringToFront();
            }
            var rects=new List<Rect>();
            for(int i=0;i<resolved.Length;i++)
            {
                var r=resolved[i];
                if(r==null||!r.shown||r.rectangles==null) continue;
                for(int j=0;j<r.rectangles.Length;j++)
                {
                    Rect local=ToLocal(r.rectangles[j],scan.rootBound);
                    if(local.width>1&&local.height>1) rects.Add(local);
                }
            }
            if(rects.Count==0)
            {
                for(int i=0;i<borders.Count;i++) borders[i].style.display=DisplayStyle.None;
                return;
            }
            while(borders.Count<rects.Count)
            {
                var border=new VisualElement{name="TutorStudyGuidanceOutline",pickingMode=PickingMode.Ignore};
                border.style.position=Position.Absolute;
                border.style.borderLeftWidth=2; border.style.borderRightWidth=2; border.style.borderTopWidth=2; border.style.borderBottomWidth=2;
                border.style.borderLeftColor=OutlineColor; border.style.borderRightColor=OutlineColor; border.style.borderTopColor=OutlineColor; border.style.borderBottomColor=OutlineColor;
                border.style.borderTopLeftRadius=3; border.style.borderTopRightRadius=3; border.style.borderBottomLeftRadius=3; border.style.borderBottomRightRadius=3;
                border.style.backgroundColor=OutlineFill;
                overlayRoot.Add(border);
                borders.Add(border);
            }
            for(int i=0;i<borders.Count;i++)
            {
                var b=borders[i];
                if(i>=rects.Count) { b.style.display=DisplayStyle.None; continue; }
                Rect r=rects[i];
                b.style.display=DisplayStyle.Flex;
                b.style.left=r.x; b.style.top=r.y; b.style.width=r.width; b.style.height=r.height;
            }
        }

        static Rect ToLocal(Rect panelRect,Rect rootBound)
        {
            return new Rect(panelRect.x-rootBound.xMin,panelRect.y-rootBound.yMin,panelRect.width,panelRect.height);
        }

        static void DetachOverlay()
        {
            try{ if(overlayRoot!=null) overlayRoot.RemoveFromHierarchy(); }catch{}
            overlayRoot=null;
            overlayParent=null;
            borders.Clear();
        }

        static void ShutdownDebuggerOnly()
        {
            try{ if(debugAvailable&&stopDebuggingMethod!=null) stopDebuggingMethod.Invoke(null,null); }catch{}
            debugWindow=null;
            debugRepaintRequested=false;
        }

        static void ClearVisualsOnly()
        {
            DetachOverlay();
            ShutdownDebuggerOnly();
        }

        static void ShutdownVisuals()
        {
            ClearVisualsOnly();
        }

        // Explicit cleanup hook for domain unload / window disable.
        public static void Shutdown()
        {
            ClearContext(null);
            ClearVisualsOnly();
            if(hooked)
            {
                Selection.selectionChanged-=OnEnvironmentChanged;
                EditorApplication.projectChanged-=OnProjectChanged;
                EditorApplication.hierarchyChanged-=OnEnvironmentChanged;
                EditorApplication.playModeStateChanged-=OnPlayModeStateChanged;
                Undo.undoRedoPerformed-=OnEnvironmentChanged;
                AssemblyReloadEvents.beforeAssemblyReload-=OnBeforeAssemblyReload;
                if(tickRegistered) EditorApplication.update-=Tick;
                tickRegistered=false;
                hooked=false;
            }
            InspectorTargetMembers.Clear();
            GUIContentTextField.Clear();
            ResolvedComponentTypes.Clear();
            KnownSerializedProperties.Clear();
            debugResolved=false;
            debugAvailable=false;
        }
    }
}
