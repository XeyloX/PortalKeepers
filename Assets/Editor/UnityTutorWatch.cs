using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Only project scripts and simple field values. Never invoke gameplay getters.
internal sealed class UnityTutorWatch : EditorWindow
{
    private GameObject pinned;
    private Vector2 scroll;
    private bool draw;
    private double next;
    private GameObject Target => pinned ? pinned : Selection.activeGameObject;

    [MenuItem("Tools/Unity Tutor/Live Watch")]
    private static void Open() => GetWindow<UnityTutorWatch>("Live Watch");

    internal static string[] Read(GameObject target)
    {
        var lines = new List<string>();
        foreach (var script in target.GetComponents<MonoBehaviour>())
        {
            if (!script || script.GetType().Assembly.GetName().Name != "Assembly-CSharp") continue;
            var type = script.GetType();
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public |
                                                 BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var t = field.FieldType;
                if (!(t.IsEnum || t == typeof(float) || t == typeof(int) || t == typeof(bool) ||
                      t == typeof(Vector2) || t == typeof(Vector3) || typeof(UnityEngine.Object).IsAssignableFrom(t))) continue;
                var raw = field.GetValue(script);
                string value = raw is UnityEngine.Object obj ? (obj ? obj.name : "missing") :
                    raw is float n ? n.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) :
                    raw?.ToString() ?? "null";
                lines.Add(type.Name + "." + field.Name + "=" + value);
                if (lines.Count == 64) return lines.ToArray();
            }
        }
        return lines.ToArray();
    }

    private void OnEnable() => SceneView.duringSceneGui += DrawScene;
    private void OnDisable()
    {
        SceneView.duringSceneGui -= DrawScene;
        if (draw) SceneView.RepaintAll();
    }
    private void OnSelectionChange() => Repaint();
    private void OnInspectorUpdate()
    {
        if (EditorApplication.timeSinceStartup < next) return;
        next = EditorApplication.timeSinceStartup + .2;
        Repaint();
        if (draw && Target) SceneView.RepaintAll();
    }
    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (GUILayout.Button(pinned ? "Unpin" : "Pin selection", EditorStyles.toolbarButton))
                pinned = pinned ? null : Selection.activeGameObject;
            bool show = GUILayout.Toggle(draw,"Scene guides",EditorStyles.toolbarButton);
            if (show != draw) { draw = show; SceneView.RepaintAll(); }
        }
        var target = Target;
        if (!target || !target.scene.IsValid()) { EditorGUILayout.HelpBox("Select a scene object.", MessageType.Info); return; }
        EditorGUILayout.LabelField(target.name, EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        try
        {
            EditorGUILayout.LabelField("Position",target.transform.position.ToString("F2"));
            var motor = target.GetComponent<CharacterController>();
            if (motor && motor.enabled)
                EditorGUILayout.LabelField("Grounded / velocity", motor.isGrounded+" / "+motor.velocity.ToString("F2"));
            foreach (var line in Read(target))
            {
                int split = line.IndexOf('=');
                EditorGUILayout.LabelField(line.Substring(0,split),line.Substring(split+1));
            }
        }
        finally { EditorGUILayout.EndScrollView(); }
    }

    private void DrawScene(SceneView view)
    {
        var t = Target;
        if (!draw || !t || !t.scene.IsValid() || Event.current.type != EventType.Repaint) return;
        var p = t.transform.position;
        using (new Handles.DrawingScope(Color.cyan))
            Handles.DrawLine(p,p+t.transform.forward*2,3);
        var motor=t.GetComponent<CharacterController>();
        if (motor && motor.enabled)
            using (new Handles.DrawingScope(Color.green)) Handles.DrawLine(p,p+motor.velocity*.4f,3);
        var agent=t.GetComponent<NavMeshAgent>();
        if (agent && agent.isActiveAndEnabled && agent.isOnNavMesh && agent.hasPath)
            using (new Handles.DrawingScope(Color.yellow)) Handles.DrawAAPolyLine(3,agent.path.corners);
        using (new Handles.DrawingScope(Color.magenta))
            foreach (var c in t.GetComponents<Collider>())
                if (c.enabled && c.isTrigger) Handles.DrawWireCube(c.bounds.center,c.bounds.size);
    }
}