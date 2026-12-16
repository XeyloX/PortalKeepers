using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
internal static class PortalKeepersTutorAdapter
{
    static PortalKeepersTutorAdapter() => UnityTutorWatch.ProjectGuides += Draw;
    private static void Draw(GameObject t)
    {
        var p=t.transform.position;
        var motor=t.GetComponent<CharacterController>();
        var interaction=t.GetComponent<PlayerInteraction>();
        if(interaction){
            using var serialized=new SerializedObject(interaction);
            float range=serialized.FindProperty("interactionRange")?.floatValue??0;
            if(range>0){
                bool blocked=Physics.Raycast(p,t.transform.forward,out var hit,range);
                Vector3 end=blocked?hit.point:p+t.transform.forward*range;
                using (new Handles.DrawingScope(blocked?Color.yellow:Color.cyan)){
                    Handles.DrawDottedLine(p,end,4);
                    Handles.Label(end,blocked?hit.collider.name:"Range "+range.ToString("F1")+" m");
                }
            }
        }
        if(motor && motor.enabled){
            var floor=t.transform.TransformPoint(motor.center-Vector3.up*(motor.height*.5f));
            using(new Handles.DrawingScope(motor.isGrounded?Color.green:Color.red))
                Handles.DrawWireDisc(floor,Vector3.up,motor.radius*Mathf.Abs(t.transform.lossyScale.x));
            var movement=t.GetComponent<PlayerMovement>();
            if(movement){
                using var data=new SerializedObject(movement);
                float height=data.FindProperty("jumpHeight")?.floatValue??0;
                float speed=data.FindProperty("walkSpeed")?.floatValue??0;
                object raw=typeof(PlayerMovement).GetField("gravity",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(movement);
                if(raw is float gravity && gravity<0 && height>0){
                    float up=Mathf.Sqrt(-2*gravity*height);
                    var points=new Vector3[25];
                    for(int i=0;i<points.Length;i++){
                        float time=(-2*up/gravity)*i/(points.Length-1);
                        points[i]=p+t.transform.forward*(speed*time)+Vector3.up*(up*time+.5f*gravity*time*time);
                    }
                    using(new Handles.DrawingScope(new Color(1,.55f,.1f))){
                        Handles.DrawAAPolyLine(2,points);
                        Handles.Label(points[12],"Walk jump estimate");
                    }
                }
            }
        }
    }
}
