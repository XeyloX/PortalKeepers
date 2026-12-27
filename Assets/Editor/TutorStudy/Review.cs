using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEditor;

namespace TutorStudy
{
    public static class Review
    {
        [Serializable] public class Deck { public Card[] cards; }
        [Serializable] public class Card
        {
            public string id, concept, prompt, explanation, exercise;
            public string[] options, hints, feedback;
            public int answer;
            public string Version() => Digest(JsonUtility.ToJson(this));
        }
        [Serializable] public class Record
        {
            public string id, version;
            public int streak, attempts, hints, reviews, last=-1, demonstrations, markedReview;
            public long due;
            public bool solved;
        }
        [Serializable] public class History
        {
            public string selected;
            public List<Record> items=new List<Record>();
            public Record For(Card card)
            {
                string version=card.Version();
                var r=items.Find(x=>x.id==card.id && x.version==version);
                if(r==null){r=new Record{id=card.id,version=version};items.Add(r);}
                return r;
            }
        }
        private static readonly int[] Days={1,3,7,14,30};
        private static readonly string Project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        private static readonly string PathName=Path.Combine(Project,"UserSettings","TutorReviews-v1.json");
        private static readonly string Folder=Path.Combine(Project,"TutorialPacks","Practice");
        private static History history;
        private static Card[] cards;
        private static Vector2 scroll;
        private static string error;
        private static string Digest(string input)
        {
            using var hash=SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(input)));
        }
        public static Card[] Parse(string[] json)
        {
            var ids=new HashSet<string>();
            var result=new List<Card>();
            foreach(var source in json){
                var deck=JsonUtility.FromJson<Deck>(source);
                if(deck?.cards==null) throw new InvalidDataException("Missing cards array");
                foreach(var c in deck.cards){
                    if(c==null || new[]{c.id,c.concept,c.prompt,c.explanation,c.exercise}.Any(string.IsNullOrWhiteSpace)
                        || !ids.Add(c.id) || c.options==null || c.options.Length<2 || c.options.Length>6 ||
                        c.answer<0 || c.answer>=c.options.Length || c.hints?.Length!=2 ||
                        c.feedback?.Length!=c.options.Length || c.options.Concat(c.hints).Concat(c.feedback).Any(string.IsNullOrWhiteSpace))
                        throw new InvalidDataException("Invalid or duplicate review card "+c?.id);
                    result.Add(c);
                }
            }
            return result.ToArray();
        }
        public static void Answer(Card card,Record r,int choice,DateTime utc)
        {
            if(r.solved || choice<0 || choice>=card.options.Length) return;
            r.last=choice; r.attempts++;
            if(choice!=card.answer) return;
            r.solved=true; r.reviews++;
            bool independent=r.attempts==1 && r.hints==0;
            r.streak=independent?r.streak+1:0;
            r.due=(independent?utc.AddDays(Days[Math.Min(r.streak-1,Days.Length-1)]):utc.AddMinutes(10)).Ticks;
        }
        public static void Advance(History h,Record r)
        {
            if(!r.solved) return;
            r.last=-1; r.hints=r.attempts=0; r.solved=false; h.selected=null;
        }
        public static Card Select(Card[] deck,History h,DateTime utc)
        {
            var current=deck.FirstOrDefault(c=>c.id==h.selected);
            if(current!=null) return current;
            return deck.Where(c=>h.For(c).due<=utc.Ticks)
                .OrderBy(c=>h.For(c).reviews==0?1:0).ThenBy(c=>h.For(c).due).FirstOrDefault();
        }
        private static void Save()
        {
            ProgressStore.Save(PathName,history,ProgressStore.ValidHistory);
        }
        private static void Reload()
        {
            try {
                cards=Parse(Directory.Exists(Folder)?Directory.GetFiles(Folder,"*.json").OrderBy(x=>x).Select(File.ReadAllText).ToArray():Array.Empty<string>());
                if(cards.Length==0) cards=StudyWindow.Starter();
                history=ProgressStore.Load<History>(PathName,ProgressStore.ValidHistory);
                if(history?.items==null) throw new InvalidDataException("Unreadable review history");
                error=null;
            } catch(Exception e){error=e.Message;}
        }
        public static string[] Summary()
        {
            if(cards==null && error==null) Reload();
            if(!string.IsNullOrEmpty(error) || cards==null) return new[] {"review.decks=0", "review.status=error"};
            var now=DateTime.UtcNow;
            Card selected=null;
            if(!string.IsNullOrEmpty(history.selected)) selected=cards.FirstOrDefault(c=>c.id==history.selected);
            if(selected==null)
                selected=cards.Where(c=>history.For(c).due<=now.Ticks)
                    .OrderBy(c=>history.For(c).reviews==0?1:0).ThenBy(c=>history.For(c).due).FirstOrDefault();
            int recalled=cards.Count(c=>history.For(c).streak>=2);
            int solved=cards.Count(c=>history.For(c).reviews>0);
            int demonstrations=cards.Sum(c=>history.For(c).demonstrations);
            int due=cards.Count(c=>history.For(c).due<=now.Ticks);
            long nextDue=cards.Min(c=>history.For(c).due);
            return new[] {
                "review.decks="+cards.Length,
                "review.concepts="+cards.Select(c=>c.concept).Distinct().Count(),
                "review.recalledTwice="+recalled,
                "review.solved="+solved,
                "review.dueNow="+due,
                "review.demonstrations="+demonstrations,
                "review.current="+(selected!=null?selected.concept:"none"),
                "review.currentPrompt="+(selected!=null?selected.prompt:"none"),
                "review.hintsRevealed="+(selected!=null?history.For(selected).hints:0),
                "review.nextDueUtc="+new DateTime(nextDue,DateTimeKind.Utc).ToString("O")
            };
        }
        public static void Draw()
        {
            var session=TutorAccessibilityUI.Active;
            if(session!=null) session.ConsumeCancel();
            if(!string.IsNullOrEmpty(ProgressStore.Notice))
                TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,ProgressStore.Notice));
            if(cards==null && error==null) Reload();
            if(TutorAccessibilityUI.Button(session,"review.reload","Reload review decks",toolbar:true)) Reload();
            if(error!=null){
                TutorAccessibilityUI.Banner(session,AccessibleStatus.Create(AccessibilityTone.Error,error));
                return;
            }
            if(cards.Length==0){
                TutorAccessibilityUI.Label(session,"Add JSON decks under TutorialPacks/Practice.");
                return;
            }
            var now=DateTime.UtcNow;
            var c=Select(cards,history,now);
            scroll=TutorAccessibilityUI.BeginScrollView(scroll);
            try {
                TutorAccessibilityUI.Label(session,"Concepts",bold:true);
                foreach(var group in cards.GroupBy(x=>x.concept)){
                    var records=group.Select(history.For).ToArray();
                    TutorAccessibilityUI.Label(session,$"{group.Key}   •   {records.Count(x=>x.streak>=2)}/{records.Length} recalled twice • {records.Sum(x=>x.demonstrations)} self-reported exercises",mini:true);
                }
                if(c==null){
                    long due=cards.Min(x=>history.For(x).due);
                    TutorAccessibilityUI.Label(session,"Next review "+new DateTime(due,DateTimeKind.Utc).ToLocalTime().ToString("g"));
                    return;
                }
                var r=history.For(c);
                GUILayout.Space(10);
                TutorAccessibilityUI.Label(session,c.concept,bold:true);
                TutorAccessibilityUI.Label(session,c.prompt);
                GUILayout.Space(8);
                if(!r.solved){
                    for(int i=0;i<c.options.Length;i++)
                        if(TutorAccessibilityUI.Button(session,"review.option."+i,c.options[i],fullWidth:true)){
                            history.selected=c.id; Answer(c,r,i,now); Save();
                        }
                    if(!r.solved && r.last>=0 && r.last<c.feedback.Length)
                        TutorAccessibilityUI.Status(session,AccessibleStatus.Create(r.last==c.answer?AccessibilityTone.Success:AccessibilityTone.Neutral,c.feedback[r.last]));
                    for(int i=0;i<r.hints;i++)
                        TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,"Hint: "+c.hints[i]));
                    if(!r.solved && r.hints<2 && TutorAccessibilityUI.Button(session,"review.reveal-hint","Reveal hint "+(r.hints+1))){
                        history.selected=c.id; r.hints++; Save();
                    }
                }else{
                    TutorAccessibilityUI.Status(session,AccessibleStatus.Create(AccessibilityTone.Info,c.explanation));
                    TutorAccessibilityUI.Label(session,"Try it",bold:true);
                    TutorAccessibilityUI.Label(session,c.exercise);
                    if(r.streak==0) TutorAccessibilityUI.Label(session,"Walk through one example with a hint, then repeat without it.",mini:true);
                    if(r.streak>=2) TutorAccessibilityUI.Label(session,"Challenge: change one assumption and predict the outcome before testing.",mini:true);
                    if(r.markedReview<r.reviews && TutorAccessibilityUI.Button(session,"review.tested","I tested this exercise")){
                        r.markedReview=r.reviews; r.demonstrations++;
                        Save();
                    }
                    if(TutorAccessibilityUI.Button(session,"review.continue","Continue")){
                        Advance(history,r);Save();scroll=Vector2.zero;
                    }
                }
            } finally { TutorAccessibilityUI.EndScrollView(); }
        }
    }
}