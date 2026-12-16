using System;
using System.IO;
using UnityEditor;
using UnityEngine;

internal static class UnityTutorPractice
{
    private sealed class Card
    {
        internal string prompt, first, second, explanation;
        internal int correct;
        internal string[] options;
        internal Card(string prompt, int correct, string first, string second, string explanation, params string[] options)
        {
            this.prompt=prompt; this.correct=correct; this.first=first; this.second=second;
            this.explanation=explanation; this.options=options;
        }
    }
    private static readonly Card[] Cards={
        new Card("You switch characters while the follower waits. When should you read its waiting state?",1,
            "Which character has an active navigation agent?", "Changing control disables the new human character's agent.",
            "Capture the old follower's state before changing either role. Apply it to the newly enabled follower.",
            "After changing both roles","Before changing either role","After disabling the follower's agent"),
        new Card("Two players stand on a plate. One walks off. What keeps the door open?",2,
            "Think about what OnTriggerExit tells you.", "Count the colliders still inside the trigger.",
            "A set tracks distinct occupants. Remove only the collider that left and close when no plate remains active.",
            "Close on every exit","Toggle on every exit","Track the remaining occupants"),
        new Card("The camera faces a switch but the character looks away. Which direction does the current interaction ray follow?",0,
            "Which object owns PlayerInteraction?", "Look for the transform used in Physics.Raycast.",
            "The ray follows the character's transform.forward. Orbiting the camera alone does not redirect it.",
            "The character's forward axis","The camera's forward axis","The direction of gravity"),
        new Card("CharacterController.Move receives a velocity of 3 metres per second. What distance should you pass at 60 frames per second?",1,
            "Move expects displacement.", "Multiply speed by the time spent in this frame.",
            "At a steady 60 frames per second, 3 times 1/60 is 0.05 metres per frame.",
            "3 metres","0.05 metres","180 metres"),
        new Card("A jump press arrives just before landing. Which technique lets the character jump on landing?",2,
            "Which event comes first, the input or the landing?", "Store the recent press until a jump becomes possible.",
            "Jump buffering remembers a recent press. Coyote time allows a jump shortly after leaving a ledge.",
            "Coyote time","Increasing gravity","Jump buffering")
    };
    [Serializable] private sealed class Progress
    {
        public int index, hints, attempts, last=-1, firstTry;
        public bool solved;
    }
    private static readonly string FileName=Path.GetFullPath(Path.Combine(Application.dataPath,"../UserSettings/TutorPractice-v1.json"));
    private static Progress state;
    private static Vector2 scroll;
    private static Progress Load(string path)
    {
        if (!File.Exists(path)) return new Progress();
        var p=JsonUtility.FromJson<Progress>(File.ReadAllText(path));
        if (p==null || p.index<0 || p.index>Cards.Length || p.hints<0 || p.hints>2)
            throw new InvalidDataException("Invalid practice checkpoint");
        return p;
    }
    private static void Save(Progress p,string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+".tmp";
        File.WriteAllText(tmp,JsonUtility.ToJson(p));
        if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
    }
    private static void Answer(Progress p,int choice)
    {
        if(p.solved || p.index>=Cards.Length) return;
        p.last=choice;
        p.solved=choice==Cards[p.index].correct;
        if(p.solved && p.attempts==0 && p.hints==0) p.firstTry++;
        p.attempts++;
    }
    private static void Next(Progress p)
    {
        if(!p.solved) return;
        p.index++; p.hints=p.attempts=0; p.last=-1; p.solved=false;
    }
    internal static string SelfTest(string path)
    {
        var p=new Progress();
        try {
            Next(p); Answer(p,0); p.hints=1; Save(p,path); p=Load(path);
            if(p.index!=0 || p.solved || p.hints!=1 || p.attempts!=1) throw new Exception("Incorrect answer checkpoint");
            foreach(var card in Cards){
                Answer(p,card.correct); Answer(p,card.correct); Next(p); Save(p,path); p=Load(path);
            }
            if(p.index!=Cards.Length || p.firstTry!=Cards.Length-1) throw new Exception("Incorrect score");
            return "Practice checkpoints, retries and scoring passed";
        } finally { if(File.Exists(path)) File.Delete(path); }
    }
    internal static void Draw()
    {
        state ??= Load(FileName);
        var p=state;
        scroll=EditorGUILayout.BeginScrollView(scroll);
        try {
            if(p.index==Cards.Length){
                GUILayout.Label($"Finished • {p.firstTry}/{Cards.Length} correct on the first try without hints");
                if(GUILayout.Button("Practice again")) { state=new Progress(); Save(state,FileName); }
                return;
            }
            var card=Cards[p.index];
            GUILayout.Label($"Question {p.index+1} of {Cards.Length}",EditorStyles.boldLabel);
            GUILayout.Label(card.prompt,EditorStyles.wordWrappedLabel);
            GUILayout.Space(8);
            var button=new GUIStyle(GUI.skin.button){wordWrap=true,alignment=TextAnchor.MiddleLeft};
            using(new EditorGUI.DisabledScope(p.solved))
                for(int i=0;i<card.options.Length;i++)
                    if(GUILayout.Button(card.options[i],button)) { Answer(p,i); Save(p,FileName); }
            GUILayout.Space(8);
            if(p.solved){
                EditorGUILayout.HelpBox(card.explanation,MessageType.Info);
                if(GUILayout.Button(p.index==Cards.Length-1?"Finish":"Next")){Next(p);Save(p,FileName);scroll=Vector2.zero;}
            } else {
                if(p.attempts>0) GUILayout.Label("Try again or reveal a hint.",EditorStyles.wordWrappedLabel);
                if(p.hints>0) EditorGUILayout.HelpBox(card.first,MessageType.None);
                if(p.hints>1) EditorGUILayout.HelpBox(card.second,MessageType.None);
                if(p.hints<2 && GUILayout.Button("Hint "+(p.hints+1))) { p.hints++; Save(p,FileName); }
            }
        } finally { EditorGUILayout.EndScrollView(); }
    }
}