using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.Json;

var test=args.Contains("--test");
var sources=test
    ? new Dictionary<string,string>{
        ["Sample.cs"]="class Sample { void Update(){ var x=GetComponent<Other>(); GameObject.Find(\"a\"); } void OnEnable(){ bus.Open += Act; } }",
        ["Other.cs"]="class Other { void Awake(){ GetComponent<Sample>(); } void OnEnable(){ bus.Open += Act; } void OnDisable(){ bus.Open -= Act; } }"}
    : Directory.GetFiles("Assets/Scripts","*.cs",SearchOption.AllDirectories)
        .Order().ToDictionary(x=>x.Replace('\\','/'),File.ReadAllText);
var roots=sources.ToDictionary(p=>p.Key,p=>CSharpSyntaxTree.ParseText(p.Value,path:p.Key).GetRoot());
var names=roots.SelectMany(pair=>pair.Value.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
    .Select(t=>(name:t.Identifier.Text,file:pair.Key))).ToLookup(p=>p.name,p=>p.file);
var notes=new List<object>();
var links=new SortedDictionary<string,string[]>();
foreach(var (file,root) in roots){
    void Note(SyntaxNode n,string question,string hint) =>
        notes.Add(new {file,line=n.GetLocation().GetLineSpan().StartLinePosition.Line+1,question,hint});
    links[file]=root.DescendantNodes().OfType<SimpleNameSyntax>()
        .SelectMany(id=>names[id.Identifier.Text]).Where(path=>path!=file).Distinct().Order().ToArray();
    foreach(var type in root.DescendantNodes().OfType<ClassDeclarationSyntax>()){
        var methods=type.Members.OfType<MethodDeclarationSyntax>().ToList();
        var removals=methods.Where(m=>m.Identifier.Text is "OnDisable" or "OnDestroy")
            .SelectMany(m=>m.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            .Where(a=>a.IsKind(SyntaxKind.SubtractAssignmentExpression)).ToList();
        foreach(var m in methods){
            string method=m.Identifier.Text;
            if(method=="OnEnable"){
                foreach(var a in m.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .Where(a=>a.IsKind(SyntaxKind.AddAssignmentExpression) && a.Right is IdentifierNameSyntax or MemberAccessExpressionSyntax)){
                    if(!removals.Any(b=>b.Left.IsEquivalentTo(a.Left) && b.Right.IsEquivalentTo(a.Right)))
                        Note(a,"Could enabling this component twice register the same handler twice?",
                            "If this is an event, check for a matching unsubscribe in OnDisable.");
                }
            }
            if(method is not ("Update" or "FixedUpdate" or "LateUpdate")) continue;
            foreach(var call in m.DescendantNodes().OfType<InvocationExpressionSyntax>()){
                if(call.Ancestors().Any(n=>n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)) continue;
                string? name=(call.Expression as SimpleNameSyntax ?? (call.Expression as MemberAccessExpressionSyntax)?.Name)?.Identifier.Text;
                if(name is "FindFirstObjectByType" or "FindObjectsByType" or "FindAnyObjectByType" || call.Expression.ToString()=="GameObject.Find")
                    Note(call,"How often does this scene lookup run?","Consider a serialized reference or an initialization lookup if the target is stable.");
                if(name=="GetComponent" && !call.Ancestors().Any(n=>n is IfStatementSyntax or SwitchStatementSyntax or ConditionalExpressionSyntax))
                    Note(call,"Does this component change between frames?","If it stays the same, consider caching the reference in Awake.");
                if(method=="FixedUpdate" && name is ("WasPressedThisFrame" or "GetKeyDown" or "GetButtonDown"))
                    Note(call,"Does the input update occur on this physics tick?","Check the input update mode and consider buffering requests.");
            }
        }
    }
}
if(test){
    if(notes.Count!=3 || !links["Sample.cs"].SequenceEqual(new[]{"Other.cs"}) || links["Other.cs"].Length!=1)
        throw new Exception("Review regression");
    Console.WriteLine("Review fixtures passed");
    return;
}
var errors=roots.Values.SelectMany(r=>r.GetDiagnostics()).Where(d=>d.Severity==DiagnosticSeverity.Error).Select(d=>d.ToString()).ToArray();
Console.WriteLine(JsonSerializer.Serialize(new{scripts=roots.Count,errors,notes,links}));
if(errors.Length>0) Environment.ExitCode=1;