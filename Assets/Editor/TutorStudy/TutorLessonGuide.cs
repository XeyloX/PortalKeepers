using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    public sealed class LessonStepGuide
    {
        public string objectiveId="";
        public string title="";
        public string[] howTo=Array.Empty<string>();
        public string why="";
        public string validationIntent="scene-structure";
    }

    // Backward-compatible guidance derived from existing lesson fields. A step's
    // visible text may be multi-line: the first line is the concise task title,
    // later lines are visible how-to steps, and a line starting "Why:" is the
    // short explanation. Hidden hints are never read into visible guidance.
    public static class TutorLessonGuide
    {
        public static LessonStepGuide For(Lessons.Pack pack, int index, Lessons.Step step)
        {
            var guide=new LessonStepGuide();
            if(pack==null||step==null) return guide;
            guide.objectiveId=(string.IsNullOrEmpty(pack.id)?"lesson":pack.id)+":"+(index+1);
            guide.validationIntent=IntentFor(step.kind);
            string title,why;
            string[] explicitLines=ParseText(step.text,out title,out why);
            guide.title=title;
            guide.why=why;
            guide.howTo=explicitLines.Length>0?explicitLines:DerivedHowTo(step);
            if(string.IsNullOrEmpty(guide.why)) guide.why=DerivedWhy(step);
            if(guide.howTo.Length>8) guide.howTo=guide.howTo.Take(8).ToArray();
            return guide;
        }

        static string IntentFor(string kind)
        {
            switch(kind)
            {
                case "reviewCheckpoint": return "learner-review";
                case "asset":
                case "folder":
                case "scriptAsset": return "project-asset";
                case "package":
                case "inputSystem":
                case "sceneOpen":
                case "inputAction":
                case "inputBinding":
                case "inputComposite": return "project-configuration";
                case "saved": return "scene-save";
                default: return "scene-structure";
            }
        }

        static string[] ParseText(string text,out string title,out string why)
        {
            title=""; why="";
            if(string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
            string[] raw=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            var how=new List<string>();
            bool hasTitle=false;
            for(int i=0;i<raw.Length;i++)
            {
                string line=(raw[i]??"").Trim().TrimStart('-','*','•').Trim();
                if(line.Length==0) continue;
                if(!hasTitle)
                {
                    title=line;
                    hasTitle=true;
                    continue;
                }
                if(line.StartsWith("Why:",StringComparison.OrdinalIgnoreCase))
                {
                    string value=line.Substring(4).Trim();
                    if(value.Length>0&&why.Length==0) why=value;
                    continue;
                }
                how.Add(line);
            }
            if(!hasTitle) title=string.IsNullOrWhiteSpace(text)?"":text.Trim();
            return how.ToArray();
        }

        static string TrimValue(string value,int max=96)
        {
            if(string.IsNullOrEmpty(value)) return "";
            value=value.Trim();
            return value.Length<=max?value:value.Substring(0,max-1)+"…";
        }

        static string DisplayType(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw)) return "";
            string value=raw.Trim();
            int dot=value.LastIndexOf('.');
            if(dot>=0&&dot<value.Length-1) value=value.Substring(dot+1);
            int plus=value.LastIndexOf('+');
            if(plus>=0&&plus<value.Length-1) value=value.Substring(plus+1);
            try{ return ObjectNames.NicifyVariableName(value); }catch{ return value; }
        }

        static string Choices(Lessons.Step step,string fallback)
        {
            var names=new List<string>();
            string first=string.IsNullOrWhiteSpace(step.component)?fallback:step.component;
            if(!string.IsNullOrWhiteSpace(first)) names.Add(DisplayType(first));
            if(step.alternatives!=null)
                foreach(string alt in step.alternatives)
                    if(!string.IsNullOrWhiteSpace(alt))
                    {
                        string name=DisplayType(alt);
                        if(!names.Contains(name)) names.Add(name);
                    }
            if(names.Count==0) return "";
            return string.Join(" or ",names.ToArray());
        }

        static string PropertyName(string property)
        {
            if(string.IsNullOrWhiteSpace(property)) return "";
            return DisplayType(property);
        }

        static string Vec(Vector3 value)
        {
            return "("+value.x.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+", "+
                value.y.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+", "+
                value.z.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+")";
        }

        static string TargetName(Lessons.Step step)
        {
            string target=step.target??"";
            if(target.StartsWith("Assets/",StringComparison.Ordinal)||target.StartsWith("Packages/",StringComparison.Ordinal))
                return "'"+TrimValue(target,80)+"'";
            return "'"+target+"'";
        }

        static string PrimitiveFor(Lessons.Step step)
        {
            string text=(step.text??"").ToLowerInvariant();
            if(text.Contains("plane")||text.Contains("ground")) return "Plane";
            if(text.Contains("capsule")) return "Capsule";
            if(text.Contains("sphere")) return "Sphere";
            if(text.Contains("cylinder")) return "Cylinder";
            if(text.Contains("quad")) return "Quad";
            if(text.Contains("cube")||text.Contains("box")) return "Cube";
            return "";
        }

        static string[] DerivedHowTo(Lessons.Step step)
        {
            string kind=step.kind??"";
            string target=step.target??"";
            string quoted="'"+target+"'";
            var list=new List<string>();
            switch(kind)
            {
                case "exists":
                    string primitive=PrimitiveFor(step);
                    list.Add(primitive.Length>0?"GameObject > 3D Object > "+primitive:"Create "+quoted+" in the scene.");
                    list.Add("In the Hierarchy, name it '"+target+"'.");
                    break;
                case "selected":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    break;
                case "component":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("Inspector > Add Component > "+Choices(step,"Component"));
                    break;
                case "componentAbsent":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, open the component menu on "+Choices(step,"Component")+" and choose Remove Component.");
                    break;
                case "trigger":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, expand "+Choices(step,"Collider")+".");
                    list.Add((step.expected?"Turn on":"Turn off")+" Is Trigger.");
                    break;
                case "enabled":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, find "+Choices(step,"the component")+" on "+quoted+".");
                    list.Add((step.expected?"Enable":"Disable")+" its component checkbox.");
                    break;
                case "position":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, find Transform > Position.");
                    list.Add("Set Position to "+Vec(step.position)+".");
                    break;
                case "rotation":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, find Transform > Rotation.");
                    list.Add("Set Rotation to "+Vec(step.position)+" degrees.");
                    break;
                case "scale":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, find Transform > Scale.");
                    list.Add("Set Scale to "+Vec(step.position)+".");
                    break;
                case "property":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, find "+Choices(step,"the component")+" > "+PropertyName(step.property)+".");
                    list.Add("Set "+PropertyName(step.property)+" to "+TrimValue(step.value,64)+".");
                    break;
                case "tag":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, open the Tag dropdown near the top.");
                    list.Add("Choose "+TrimValue(step.value,48)+".");
                    break;
                case "layer":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, open the Layer dropdown near the top.");
                    list.Add("Choose "+TrimValue(step.value,48)+".");
                    break;
                case "active":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, use the checkbox beside the object name to "+(step.expected?"turn it on":"turn it off")+".");
                    break;
                case "parent":
                    if(string.IsNullOrWhiteSpace(step.value)) list.Add("In the Hierarchy, drag "+quoted+" onto empty space to clear its parent.");
                    else list.Add("In the Hierarchy, drag "+quoted+" onto '"+TrimValue(step.value,64)+"'.");
                    break;
                case "prefabInstance":
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, check the prefab source: "+TrimValue(step.value,80)+".");
                    break;
                case "script":
                    string scriptName=!string.IsNullOrWhiteSpace(step.value)
                        ?System.IO.Path.GetFileNameWithoutExtension(step.value)
                        :(!string.IsNullOrWhiteSpace(step.component)?DisplayType(step.component):"the script");
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, click Add Component and search for \""+scriptName+"\".");
                    break;
                case "mesh":
                    var shapeHowTo = TutorPrimitiveIdentity.CanonicalShape(step.value);
                    list.Add("Select "+quoted+" in the Hierarchy.");
                    list.Add("In the Inspector, find Mesh Filter.");
                    if(shapeHowTo.Length > 0 && step.alternatives != null && step.alternatives.Length > 0)
                        list.Add("Verify the Mesh geometry is "+shapeHowTo+" or a compatible allowed shape ("+string.Join(", ", step.alternatives)+") and that collider/controller dimensions match.");
                    else
                        list.Add("Verify the Mesh geometry is "+TrimValue(step.value,64)+" (shape and dimensions, not only the object name).");
                    break;
                case "asset":
                    list.Add("In the Project window, locate "+quoted+".");
                    break;
                case "folder":
                    list.Add("In the Project window, create the folder "+quoted+".");
                    break;
                case "scriptAsset":
                    list.Add("In the Project window, create "+quoted+".");
                    list.Add("In your code editor, declare a public class named "+TrimValue(step.value,64)+" that inherits from MonoBehaviour.");
                    list.Add("Implement the behavior inside the class, for example in Update or a helper method; empty lifecycle methods compile but do nothing.");
                    list.Add("Read the relevant input or serialized reference in your code, then call the Unity API that produces the observable behavior. Your tutor can explain or inspect each intermediate step.");
                    break;
                case "inputAction":
                    list.Add("Open "+quoted+" in the Input Actions editor.");
                    list.Add("Find the '"+TrimValue(step.property,48)+"' action.");
                    list.Add("Set its Expected Control Type to "+TrimValue(step.value,48)+".");
                    break;
                case "inputBinding":
                    list.Add("Open "+quoted+" in the Input Actions editor.");
                    list.Add("Find the '"+TrimValue(step.property,48)+"' action.");
                    list.Add("Add or keep a binding for "+TrimValue(step.value,64)+".");
                    break;
                case "inputComposite":
                    list.Add("Open "+quoted+" in the Input Actions editor.");
                    list.Add("Add a "+TrimValue(step.value,48)+" composite binding to '"+TrimValue(step.property,48)+"'.");
                    if(step.alternatives!=null&&step.alternatives.Length>0)
                        list.Add("Keep the binding parts: "+TrimValue(string.Join(", ",step.alternatives.Take(4).ToArray()),120)+".");
                    break;
                case "package":
                    list.Add("Open Window > Package Manager.");
                    list.Add("Find "+quoted+(string.IsNullOrWhiteSpace(step.value)?"":" version "+TrimValue(step.value,32))+" and install it.");
                    break;
                case "inputSystem":
                    list.Add("Open Edit > Project Settings > Player.");
                    list.Add("Find Active Input Handling.");
                    list.Add("Choose an option that includes the new Input System, then restart Unity if prompted.");
                    break;
                case "sceneOpen":
                    list.Add("In the Project window, open "+quoted+".");
                    break;
                case "saved":
                    list.Add("Choose File > Save (Ctrl+S; Cmd+S on macOS).");
                    break;
            }
            return list.ToArray();
        }

        static string DerivedWhy(Lessons.Step step)
        {
            switch(step.kind)
            {
                case "component": return "The component adds the behavior and settings checked in this step.";
                case "trigger": return "A trigger detects overlaps without blocking movement.";
                case "enabled": return "A disabled component stays on the object but stops running.";
                case "position":
                case "rotation":
                case "scale": return "Transform values place the object in the scene.";
                case "property": return "Serialized properties are the values saved with the component.";
                case "script": return "An attached MonoBehaviour script adds your own behavior to the object.";
                case "scriptAsset": return "Unity can only attach a compiled MonoBehaviour class; a compiled class is not proof that the movement behavior is implemented or works at runtime.";
                case "inputAction": return "Input Actions map device controls to named gameplay actions.";
                case "inputBinding": return "Bindings connect a physical control to an action.";
                case "parent": return "Parenting keeps a child's movement relative to its parent.";
                case "inputSystem": return "Gameplay input APIs depend on the active input handling setting.";
                default: return "";
            }
        }

        // Representative data-driven movement lesson for a fresh 3D project.
        // It never writes gameplay code; the learner creates the script, and
        // runtime behavior remains a separate tutor/runtime verification.
        public static Lessons.Pack PlayerMovement(
            string id="player-movement-foundations",
            string title="Build controllable player movement",
            string ground="Ground",
            string player="Player",
            string scriptPath="Assets/PlayerMovement.cs",
            string scriptClass="PlayerMovement",
            string inputActions="Assets/InputSystem_Actions.inputactions",
            bool includeJump=false)
        {
            id=string.IsNullOrWhiteSpace(id)?"player-movement-foundations":id.Trim();
            ground=string.IsNullOrWhiteSpace(ground)?"Ground":ground.Trim();
            player=string.IsNullOrWhiteSpace(player)?"Player":player.Trim();
            scriptPath=string.IsNullOrWhiteSpace(scriptPath)?"Assets/PlayerMovement.cs":scriptPath.Trim();
            scriptClass=string.IsNullOrWhiteSpace(scriptClass)?"PlayerMovement":scriptClass.Trim();
            inputActions=string.IsNullOrWhiteSpace(inputActions)?"Assets/InputSystem_Actions.inputactions":inputActions.Trim();
            string g="'"+ground+"'";
            string p="'"+player+"'";
            var steps=new List<Lessons.Step>{
                new Lessons.Step{
                    text="Create the ground plane.\nGameObject > 3D Object > Plane\nIn the Hierarchy, rename it '"+ground+"'.\nWhy: A ground collider gives the player a stable surface to stand on.",
                    kind="exists",target=ground,
                    hint="Use GameObject > 3D Object > Plane, then rename the new object in the Hierarchy."
                },
                new Lessons.Step{
                    text="Place the ground at the origin.\nSelect "+g+" in the Hierarchy.\nIn the Inspector, set Transform > Position to (0, 0, 0).\nWhy: Centering the ground keeps the player's starting coordinates simple.",
                    kind="position",target=ground,position=Vector3.zero,tolerance=.02f,
                    hint="Transform > Position is in metres. Enter X 0, Y 0, Z 0 in the Inspector."
                },
                new Lessons.Step{
                    text="Create the player capsule.\nGameObject > 3D Object > Capsule\nIn the Hierarchy, rename it '"+player+"'.\nWhy: A capsule is a simple body for a player controller.",
                    kind="exists",target=player,
                    hint="Use GameObject > 3D Object > Capsule, then rename the new object in the Hierarchy."
                },
                new Lessons.Step{
                    text="Raise the player above the ground.\nSelect "+p+" in the Hierarchy.\nIn the Inspector, set Transform > Position to (0, 1, 0).\nWhy: A capsule is two units tall, so its centre starts one unit above the ground.",
                    kind="position",target=player,position=Vector3.up,tolerance=.02f,
                    hint="Set Player's Transform > Position to X 0, Y 1, Z 0. If it still overlaps, check the ground height and Player scale."
                },
                new Lessons.Step{
                    text="Add a Character Controller to the player.\nSelect "+p+" in the Hierarchy.\nInspector > Add Component > Character Controller\nWhy: Character Controller handles grounded movement and collisions without a Rigidbody.",
                    kind="component",target=player,component="CharacterController",
                    hint="With Player selected, click Add Component at the bottom of the Inspector and search for Character Controller."
                },
                new Lessons.Step{
                    text="Implement your movement script.\nIn the Project window, create "+scriptPath+".\nIn your code editor, declare a public class named "+scriptClass+" that inherits from MonoBehaviour.\nImplement the behavior inside the class: in Update, read the Move input as a Vector2, build a horizontal direction, apply gravity, and call CharacterController.Move once per frame.\nRemember that empty lifecycle methods compile but do nothing.\nWhy: Unity can attach the component once the script compiles, but empty Start or Update methods compile without moving the player; implement the intermediate behavior before runtime verification.",
                    kind="scriptAsset",target=scriptPath,value=scriptClass,
                    hint="Create a C# script named "+scriptClass+" in Assets, save it, and let Unity finish compiling before attaching it. Then implement Update: read Move as a Vector2, calculate a direction, apply gravity, and call CharacterController.Move. Empty Start/Update methods are only a stub."
                },
                new Lessons.Step{
                    text="Attach "+scriptClass+" to the player.\nSelect "+p+" in the Hierarchy.\nIn the Inspector, click Add Component and search for \""+scriptClass+"\".\nWhy: The attached component runs your movement code each frame.",
                    kind="script",target=player,component=scriptClass,value=scriptPath,
                    hint="Wait for compilation, then use Add Component on Player and choose "+scriptClass+"."
                },
                new Lessons.Step{
                    text="Check the Move input action.\nOpen '"+inputActions+"' in the Input Actions editor.\nFind the 'Move' action and keep its Expected Control Type set to Vector2.\nWhy: Movement reads a two-axis Vector2 from a keyboard or gamepad.",
                    kind="inputAction",target=inputActions,property="Move",value="Vector2",
                    hint="Open InputSystem_Actions in the Project window, select the Move action, and set Action Type to Value and Control Type to Vector2."
                },
                new Lessons.Step{
                    text="Keep a keyboard binding for Move.\nIn the Input Actions editor, open Move > Keyboard and Mouse.\nKeep W bound to the Move action.\nWhy: WASD movement depends on a keyboard control reaching Move.",
                    kind="inputBinding",target=inputActions,property="Move",value="<Keyboard>/w",
                    hint="Under Move > Keyboard and Mouse, add a binding with path <Keyboard>/w."
                }
            };
            if(includeJump)
            {
                steps.Add(new Lessons.Step{
                    text="Check the Jump input action.\nIn the Input Actions editor, find the 'Jump' action.\nKeep its Expected Control Type set to Button.\nWhy: A jump press is a single button event rather than a two-axis value.",
                    kind="inputAction",target=inputActions,property="Jump",value="Button",
                    hint="Select Jump in InputSystem_Actions and keep its Expected Control Type as Button."
                });
                steps.Add(new Lessons.Step{
                    text="Keep a keyboard binding for Jump.\nIn the Input Actions editor, open Jump > Keyboard and Mouse.\nKeep Space bound to Jump.\nWhy: The jump control should be easy to reach while moving.",
                    kind="inputBinding",target=inputActions,property="Jump",value="<Keyboard>/space",
                    hint="Under Jump > Keyboard and Mouse, add a binding with path <Keyboard>/space."
                });
            }
            steps.Add(new Lessons.Step{
                text="Review your player movement setup.\nAsk your AI tutor to inspect "+scriptPath+", the Character Controller settings and the Move input binding, and explain the movement implementation in your own words.\nIn Play Mode, test that WASD moves the player and that the player stays on the ground; ask your tutor to run a runtime movement check if available.\nWhy: Runtime behavior and a clear explanation show the setup works beyond component presence. Confirming this review is a learner attestation, not gameplay proof, and does not replace the Play Mode runtime check.",
                kind="reviewCheckpoint",target=player,
                hint="A simple movement draft reads Move as a Vector2, builds a horizontal direction, applies gravity, and calls CharacterController.Move once per frame. Keep input reading in Update and movement in Update or a fixed-step helper."
            });
            var pack=new Lessons.Pack{id=id,title=string.IsNullOrWhiteSpace(title)?"Build controllable player movement":title,steps=steps.ToArray()};
            Lessons.Validate(new[]{pack});
            return pack;
        }
    }
}
