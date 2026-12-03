using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

internal static class UnityTutorHighlights
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Type InspectorType = typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");
    static readonly Dictionary<VisualElement,VisualElement> Borders = new();
    static readonly Dictionary<(VisualElement root, Rect rect),VisualElement> RectBorders = new();
    static readonly Color Tint = new Color(1,.75f,.25f,.85f);
    internal static int Count => Borders.Count + RectBorders.Count;
    internal static IEnumerable<VisualElement> Walk(VisualElement root)
    {
        yield return root;
        for(int i=0;i<root.hierarchy.childCount;i++)
            foreach(var child in Walk(root.hierarchy[i])) yield return child;
    }
    internal static bool Matches(VisualElement e,string path) =>
        (e as IBindable)?.bindingPath==path || e.name=="PropertyField:"+path;
    internal static bool Visible(VisualElement e)
    {
        var rect=e.worldBound;
        if(e.panel==null || rect.width<1 || rect.height<1 || !e.visible) return false;
        for(var p=e;p!=null;p=p.parent)
        {
            if(p.resolvedStyle.display==DisplayStyle.None || p.resolvedStyle.visibility==Visibility.Hidden) return false;
            if((p.ClassListContains("unity-scroll-view__content-viewport") || p.parent==null)
                && !p.worldBound.Overlaps(rect)) return false;
        }
        return true;
    }
    static Editor TargetEditor(InspectorElement e) =>
        e.GetType().GetProperty("editor",Flags)?.GetValue(e) as Editor ??
        e.GetType().GetField("m_Editor",Flags)?.GetValue(e) as Editor;
    static IEnumerable<InspectorElement> Scopes(EditorWindow w,Component component) =>
        Walk(w.rootVisualElement).OfType<InspectorElement>().Where(e=>TargetEditor(e)?.target==component);
    internal static VisualElement NewBorder()
    {
        var e=new VisualElement {name="unity-tutor-owned-outline",pickingMode=PickingMode.Ignore};
        e.style.position=Position.Absolute;
        e.style.borderTopWidth=e.style.borderBottomWidth=e.style.borderLeftWidth=e.style.borderRightWidth=2;
        e.style.borderTopColor=e.style.borderBottomColor=e.style.borderLeftColor=e.style.borderRightColor=Tint;
        return e;
    }
    static void Outline(VisualElement field, HashSet<VisualElement> keep)
    {
        keep.Add(field);
        if(Borders.TryGetValue(field,out var current) && current.parent==field) return;
        var b=NewBorder();
        b.style.left=b.style.right=b.style.top=b.style.bottom=0;
        field.hierarchy.Add(b);
        Borders[field]=b;
    }
    internal static void Clear()
    {
        foreach(var b in Borders.Values) b.RemoveFromHierarchy();
        Borders.Clear();
        foreach(var b in RectBorders.Values) b.RemoveFromHierarchy();
        RectBorders.Clear();
    }
    // Reconcile persistent outlines after resolving every field. The IMGUI resolver
    // repaints synchronously, so removing outlines before resolution causes visible flashing.
    static void OutlineRect(VisualElement root, Rect rect, HashSet<(VisualElement root, Rect rect)> keep)
    {
        var key=(root,rect);
        keep.Add(key);
        if(RectBorders.TryGetValue(key,out var current) && current.parent==root) return;
        var b=NewBorder();
        b.style.left=rect.x;b.style.top=rect.y;b.style.width=rect.width;b.style.height=rect.height;
        root.hierarchy.Add(b);
        RectBorders[key]=b;
    }
    static void PruneRects(HashSet<(VisualElement root, Rect rect)> keep)
    {
        foreach(var key in RectBorders.Keys.Where(k=>!keep.Contains(k)).ToArray())
        { RectBorders[key].RemoveFromHierarchy(); RectBorders.Remove(key); }
    }
    // Tutorial Framework is a version-pinned IMGUI rectangle resolver only. Never call Mask().
    static Type PackageType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a=>a.GetType("Unity.Tutorials.Core.Editor."+name)).FirstOrDefault(t=>t!=null);
    static string Imgui(EditorWindow[] windows,Component c,string path,HashSet<(VisualElement root, Rect rect)> keep)
    {
        var selector=PackageType("GuiControlSelector");
        var view=PackageType("UnmaskedView");
        var helper=PackageType("UIElementsHelper");
        if(selector==null || view==null || helper==null) return "Not visible — open or expand the Inspector";
        var s=Activator.CreateInstance(selector);
        selector.GetProperty("SelectorMode").SetValue(s,Enum.Parse(selector.GetNestedType("Mode"),"Property"));
        selector.GetProperty("TargetType").SetValue(s,c.GetType());
        selector.GetProperty("PropertyPath").SetValue(s,path);
        var list=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(selector));
        list.Add(s);
        var v=view.GetMethod("CreateInstanceForEditorWindow",Flags).Invoke(null,new object[]{InspectorType,list});
        var arr=Array.CreateInstance(view,1);arr.SetValue(v,0);
        var method=view.GetMethods(Flags).Single(m=>m.Name=="GetViewsAndRects"&&m.GetParameters().Length==2);
        var args=new object[]{arr,false};
        var data=method.Invoke(null,args);
        var map=(IDictionary)data.GetType().GetField("m_MaskData",Flags).GetValue(data);
        int count=0;
        foreach(DictionaryEntry entry in map)
        {
            var actual=entry.Key.GetType().GetMethod("GetActualEditorWindow",Flags).Invoke(entry.Key,null) as EditorWindow;
            if(!windows.Contains(actual)) continue;
            var root=helper.GetMethods(Flags).FirstOrDefault(m=>m.Name=="GetVisualTree" && m.GetParameters().Length==1 && m.GetParameters()[0].ParameterType.IsInstanceOfType(entry.Key))?.Invoke(null,new[]{entry.Key}) as VisualElement;
            if(root==null)continue;
            var rects=entry.Value.GetType().GetField("rects",Flags).GetValue(entry.Value) as IEnumerable;
            if(rects==null)continue;
            foreach(Rect rect in rects)
            {
                if(rect.width<1 || rect.height<1 || !new Rect(0,0,root.layout.width,root.layout.height).Overlaps(rect))continue;
                OutlineRect(root,rect,keep);count++;
            }
        }
        return count==0 ? "Not visible — open or expand the Inspector" : (bool)args[1] ? "Parent highlight — expand the field" : "Exact";
    }
    internal static string[] Refresh(UnityTutorQueue.PingStep[] pings)
    {
        var keepRects=new HashSet<(VisualElement root, Rect rect)>();
        var keep=new HashSet<VisualElement>();
        var result=new string[pings.Length];
        try
        {
            for(int i=0;i<pings.Length;i++)
            {
                var ping=pings[i];
                result[i]="Select the target object";
                try
                {
                    var target=UnityTutorTools.Resolve(ping.target);
                    if(Selection.activeGameObject!=target || Selection.gameObjects.Length!=1) continue;
                    var component=UnityTutorTools.FindComponent(target,ping.component);
                    var windows=Resources.FindObjectsOfTypeAll<EditorWindow>().Where(w=>w.GetType()==InspectorType && Scopes(w,component).Any()).ToArray();
                    var nodes=windows.SelectMany(w=>Scopes(w,component)).SelectMany(Walk).ToArray();
                    var match=nodes.Where(e=>Matches(e,ping.property)&&Visible(e)).OrderBy(e=>e.worldBound.width*e.worldBound.height).FirstOrDefault();
                    if(match!=null){Outline(match,keep);result[i]="Exact";continue;}
                    // Do not use IMGUI fallback for an off-screen UI Toolkit property.
                    if(!nodes.Any(e=>Matches(e,ping.property)) && target.GetComponents(component.GetType()).Length==1)
                    {
                        result[i]=Imgui(windows,component,ping.property,keepRects);
                        if(result[i]=="Exact" || result[i].StartsWith("Parent highlight"))continue;
                    }
                    var parent=ping.property;
                    result[i]="Not visible — expand or scroll the Inspector";
                    while(parent.Contains("."))
                    {
                        parent=parent.Substring(0,parent.LastIndexOf('.'));
                        match=nodes.FirstOrDefault(e=>Matches(e,parent)&&Visible(e));
                        if(match!=null){Outline(match,keep);result[i]="Parent highlight — expand or scroll";break;}
                    }
                }
                catch(Exception){result[i]="Field unavailable — follow the checklist";}
            }
            foreach(var field in Borders.Keys.Where(e=>!keep.Contains(e)).ToArray())
            { Borders[field].RemoveFromHierarchy(); Borders.Remove(field); }
            PruneRects(keepRects);
            return result;
        }
        catch{Clear();throw;}
    }
}
