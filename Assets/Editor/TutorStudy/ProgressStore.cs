using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TutorStudy
{
    // A single previous generation is retained. Never replace the good backup
    // with a damaged primary when continuing after recovery.
    public static class ProgressStore
    {
        public static string Notice {get;private set;}
        private static T Read<T>(string path,Func<T,bool> valid) where T:class
        {
            if(!File.Exists(path)) return null;
            if(!TutorSecurityPrivacy.TryReadBoundedText(path,TutorSecurityPrivacy.MaxStoreBytes,out var json)) return null;
            try {
                if(!System.Text.RegularExpressions.Regex.IsMatch(json,@"""items""\s*:\s*\[")) return null;
                var state=JsonUtility.FromJson<T>(json);
                return state!=null && valid(state)?state:null;
            } catch(ArgumentException){return null;}
        }

        public static T Load<T>(string path,Func<T,bool> valid,bool notify=true) where T:class,new()
        {
            var primary=Read(path,valid);
            if(primary!=null) return primary;
            foreach(var suffix in new[]{".tmp",".previous"}){
                var copy=Read(path+suffix,valid);
                if(copy==null) continue;
                if(notify)
                    Notice="Recovered "+Path.GetFileName(path)+" from a local checkpoint.";
                return copy;
            }
            if(File.Exists(path) || File.Exists(path+".previous") || File.Exists(path+".tmp"))
                throw new InvalidDataException("Cannot validate saved progress. Original files retained.");
            return new T();
        }

        public static void Save<T>(string path,T value,Func<T,bool> valid) where T:class
        {
            if(!valid(value)) throw new InvalidDataException("Invalid checkpoint");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp=path+".tmp";
            var primary=Read(path,valid);
            if(primary==null && Read(tmp,valid)!=null)
                File.Copy(tmp,path+".previous",true);
            TutorSecurityPrivacy.WriteTextAtomic(path,JsonUtility.ToJson(value,true),primary==null?null:path+".previous",tmp);
        }
        public static bool ValidBook(Lessons.Book b)=>b.items!=null && b.items.All(x=>x!=null && !string.IsNullOrEmpty(x.id) &&
            !string.IsNullOrEmpty(x.version) && x.index>=0 && x.index<=100);
        public static bool ValidHistory(Review.History h)=>h.items!=null && h.items.All(x=>x!=null &&
            !string.IsNullOrEmpty(x.id) && !string.IsNullOrEmpty(x.version) && x.hints>=0 && x.hints<=2 && x.last>=-1 && x.last<6 &&
            x.due>=0 && x.due<=DateTime.MaxValue.Ticks && x.streak>=0 && x.attempts>=0 && x.reviews>=0);
    }
}