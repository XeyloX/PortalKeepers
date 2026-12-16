using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    [InitializeOnLoad]
    public static class LocalBridge
    {
        [Serializable] public class Request { public string id,action,lesson; public int index; }
        [Serializable] public class Response {
            public string id,status,detail,unity;
            public bool playing,dirty;
            public string[] items;
        }
        private const string Menu="Tools/Unity Tutor/Local checks this session";
        private const string Key="TutorStudy.LocalChecks.1";
        private static readonly string Root=Path.GetFullPath(Path.Combine(Application.dataPath,"../Library/TutorStudy"));
        private static double next;
        static LocalBridge(){if(SessionState.GetBool(Key,false)) EditorApplication.update+=Poll;}
        [MenuItem(Menu)]
        public static void Toggle()
        {
            bool enable=!SessionState.GetBool(Key,false);
            SessionState.SetBool(Key,enable);
            EditorApplication.update-=Poll;
            if(enable){Directory.CreateDirectory(Root);EditorApplication.update+=Poll;}
            UnityEditor.Menu.SetChecked(Menu,enable);
        }
        [MenuItem(Menu,true)]
        private static bool Show(){UnityEditor.Menu.SetChecked(Menu,SessionState.GetBool(Key,false));return true;}
        public static Response Inspect(Request q)
        {
            var scene=SceneManager.GetActiveScene();
            var r=new Response{id=q.id,status="OK",unity=Application.unityVersion,playing=EditorApplication.isPlaying,dirty=scene.isDirty};
            switch(q.action){
                case "status":
                    r.items=new[]{"physics","review","lessons","watch"};
                    r.detail=scene.isLoaded?"Scene loaded":"Waiting for scene";
                    break;
                case "catalog":r.items=Lessons.Catalog();break;
                case "check":
                    var result=Lessons.Inspect(q.lesson,q.index);
                    r.status=result.passed?"OK":"PENDING";r.detail=result.detail;break;
                case "navigation":
                    var a=Selection.activeGameObject?Selection.activeGameObject.GetComponent<NavMeshAgent>():null;
                    r.detail=Navigation(a); break;
                default: throw new ArgumentException("Unsupported read-only action");
            }
            return r;
        }
        public static string Navigation(NavMeshAgent a)
        {
            if(!a) return "Select an object with a NavMeshAgent.";
            if(!EditorApplication.isPlaying) return "Enter Play mode to inspect navigation.";
            if(!a.isActiveAndEnabled) return "Agent disabled. Check control ownership.";
            if(!a.isOnNavMesh) return "Agent is off the NavMesh. Check agent type, bake and spawn position.";
            if(a.pathPending) return "Path calculation pending.";
            if(a.isStopped) return "Agent stopped. Check waiting state.";
            if(!a.hasPath) return "No active path. Check destination assignment or arrival.";
            if(a.pathStatus==NavMeshPathStatus.PathPartial) return "Partial path. Check disconnected areas, links and area mask.";
            if(a.pathStatus==NavMeshPathStatus.PathInvalid) return "Invalid path. Check the destination and bake.";
            return $"Complete path. Remaining distance {a.remainingDistance:F2} m";
        }
        private static void Poll()
        {
            if(EditorApplication.timeSinceStartup<next || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            next=EditorApplication.timeSinceStartup+.4;
            var input=Path.Combine(Root,"request.json");
            if(!File.Exists(input)) return;
            string processing=Path.Combine(Root,"read-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.Move(input,processing);
                var file=new FileInfo(processing);
                if(file.Length>8192 || (file.Attributes & FileAttributes.ReparsePoint)!=0) return;
                var request=JsonUtility.FromJson<Request>(File.ReadAllText(processing));
                if(request==null || !Guid.TryParseExact(request.id,"N",out _)) return;
                var output=Path.Combine(Root,request.id+".json");
                if(File.Exists(output)) return;
                Response r;
                try{r=Inspect(request);}
                catch(Exception e){r=new Response{id=request.id,status="ERROR",detail=e.GetType().Name};}
                File.WriteAllText(processing,JsonUtility.ToJson(r));
                File.Move(processing,output);
            }catch(Exception e){Debug.LogWarning("Tutor local check failed: "+e.GetType().Name);}
            finally{if(File.Exists(processing)) File.Delete(processing);}
        }
    }
}