using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // One point per input update, measured relative to this run's start.
    public sealed class MotionRun
    {
        private readonly List<Vector3> offsets=new List<Vector3>();
        private readonly List<float> times=new List<float>();
        public int Count=>times.Count;
        public float Duration=>Count==0?0:times[Count-1];
        public float Peak {get;private set;}
        public Vector3 Displacement=>Count==0?Vector3.zero:offsets[Count-1];
        public RuntimeChecks.Check CheckMoved(string label,float minimum,float tolerance=.01f,float maximum=0)
        {
            string name=string.IsNullOrWhiteSpace(label)?"movement":label;
            if(!(minimum>0 && minimum<=10000) || float.IsNaN(tolerance) || tolerance<0 || tolerance>10000 ||
               !(maximum==0 || (maximum>=minimum && maximum<=10000)))
                return new RuntimeChecks.Check{label=name,detail="Expected positive movement bounds."};
            if(Count==0) return new RuntimeChecks.Check{label=name,detail="No motion samples."};
            float moved=Displacement.magnitude;
            float slack=Mathf.Clamp(tolerance,0,minimum);
            bool ok=moved>.0001f && moved+slack>=minimum && (maximum==0 || moved<=maximum+slack);
            string detail=$"{name} moved {moved:F3} m, expected at least {minimum:F3} m" +
                (maximum>0?$" and at most {maximum:F3} m":"");
            return new RuntimeChecks.Check{label=name,passed=ok,detail=ok?"Verified - "+detail:detail};
        }
        public RuntimeChecks.Check CheckStayed(string label,float tolerance=.01f)
        {
            string name=string.IsNullOrWhiteSpace(label)?"movement":label;
            if(float.IsNaN(tolerance) || tolerance<0 || tolerance>10000)
                return new RuntimeChecks.Check{label=name,detail="Expected a non-negative stillness tolerance."};
            if(Count==0) return new RuntimeChecks.Check{label=name,detail="No motion samples."};
            bool ok=Peak<=tolerance;
            string detail=$"{name} peak movement {Peak:F3} m, expected at most {tolerance:F3} m";
            return new RuntimeChecks.Check{label=name,passed=ok,detail=ok?"Verified - "+detail:detail};
        }
        public void Add(float time,Vector3 offset)
        {
            if(!(time>=Duration && time<=30 && offset.sqrMagnitude<float.PositiveInfinity))
                throw new ArgumentException("Invalid motion sample");
            if(Count>=4096) return;
            times.Add(time); offsets.Add(offset);
            Peak=Mathf.Max(Peak,offset.magnitude);
        }
        public Vector3 At(float time)
        {
            if(Count==0) throw new InvalidOperationException("No samples");
            int i=times.BinarySearch(time);
            if(i>=0) return offsets[i];
            i=~i;
            if(i==0 || i==Count) return offsets[Math.Max(0,i-1)];
            return Vector3.Lerp(offsets[i-1],offsets[i],Mathf.InverseLerp(times[i-1],times[i],time));
        }
        public string[] Check(MotionRun actual,float tolerance,bool requireMovement)
        {
            if(!(tolerance>0 && tolerance<=100)) throw new ArgumentOutOfRangeException(nameof(tolerance));
            var rows=new List<string>();
            if(Count<2 || actual==null || actual.Count<2 || Duration<.05f || actual.Duration<.05f)
                return new[]{"INCOMPLETE · capture a longer run before comparing."};
            bool ok=true;
            void Row(bool pass,string text){ok&=pass;rows.Add((pass?"Pass   ":"Fail   ")+text);}
            if(requireMovement) Row(actual.Peak>=.05f,"Movement expected ≥ 0.05 m, observed "+actual.Peak.ToString("F3")+" m");
            Row(Mathf.Abs(Duration-actual.Duration)<=.12f,$"Duration expected {Duration:F2} s, observed {actual.Duration:F2} s");
            Row(Mathf.Abs(Peak-actual.Peak)<=tolerance,$"Peak expected {Peak:F3} m, observed {actual.Peak:F3} m");
            float worst=0,when=0,first=-1;
            foreach(float t in times.Concat(actual.times).OrderBy(t=>t)){
                if(t>Math.Min(Duration,actual.Duration)) break;
                float delta=Vector3.Distance(At(t),actual.At(t));
                if(delta>tolerance && first<0) first=t;
                if(delta>worst){worst=delta;when=t;}
            }
            Row(worst<=tolerance,$"Largest path difference {worst:F3} m at {when:F3} s, limit {tolerance:F3} m");
            if(first>=0) rows.Add($"First divergence at {first:F3} s. Expected offset {At(first):F2}, observed {actual.At(first):F2}.");
            if(!ok) rows.Add(actual.Peak<.05f?
                "Exercise · Check active input and the motor. Predict which should change first when W is pressed, then trace both.":
                first>=0?"Exercise · Repeat from the same spawn and facing. Compare camera direction and contacts near the first divergence.":
                "Exercise · Compare two runs at different frame rates. Which time source controls the input and the motor?");
            rows.Insert(0,ok?"PASS · relative movement reproduced":"FAIL · movement differs from expectation");
            return rows.ToArray();
        }
    }

    public static class TraceInsights
    {
        public static string[] Summary(IEnumerable<FrameTrace.Frame> source,float budget)
        {
            var frames=source.ToArray();
            if(frames.Length==0) return new[]{"No frame samples."};
            var sorted=frames.OrderBy(f=>f.ms).ToArray();
            var worst=sorted[sorted.Length-1];
            var alloc=frames.OrderByDescending(f=>f.allocated).First();
            int slow=frames.Count(f=>f.ms>budget);
            var rows=new List<string>{
                $"{slow}/{frames.Length} frames over {budget:F2} ms · p95 {sorted[Mathf.CeilToInt(.95f*frames.Length)-1].ms:F2} ms",
                $"Slowest #{worst.number} · {worst.ms:F2} ms",
                alloc.allocated<0?"GC allocation samples unavailable":$"Largest GC sample observed at #{alloc.number} · {alloc.allocated/1024f:F1} KiB"};
            if(slow>0) rows.Add($"Exercise · Inspect frame #{worst.number} in the Profiler. Compare the same action with the trace switched off.");
            if(alloc.allocated>=65536) rows.Add("Exercise · Check GC.Alloc in the CPU timeline for repeated allocations. Include editor overhead in your comparison.");
            return rows.ToArray();
        }
        public static string[] Report()
        {
            return Summary(Enumerable.Range(0,FrameTrace.Count).Select(FrameTrace.Get),1000f/60);
        }
        public static void DrawPath(int index)
        {
            if(Event.current.type!=EventType.Repaint || index<1) return;
            using(new Handles.DrawingScope(Color.cyan)){
                for(int i=1;i<=index;i++){
                    var a=FrameTrace.Get(i-1);var b=FrameTrace.Get(i);
                    Handles.color=b.grounded?Color.cyan:new Color(1,.7f,.2f);
                    Handles.DrawLine(a.position,b.position,2);
                    if(a.hasPeer && b.hasPeer){Handles.color=Color.magenta;Handles.DrawLine(a.peer,b.peer,2);}
                    if(!string.IsNullOrEmpty(b.contact)){
                        Handles.color=Color.yellow;
                        Handles.SphereHandleCap(0,b.position,Quaternion.identity,.09f,EventType.Repaint);
                    }
                }
                var head=FrameTrace.Get(index);
                Handles.color=Color.white;
                Handles.SphereHandleCap(0,head.position,Quaternion.identity,.13f,EventType.Repaint);
            }
        }
    }
}