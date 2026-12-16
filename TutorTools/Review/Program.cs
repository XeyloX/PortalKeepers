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
var rsp=!test && Directory.Exists("Library/Bee/artifacts")
    ? Directory.GetFiles("Library/Bee/artifacts","Assembly-CSharp.rsp",SearchOption.AllDirectories)
        .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
var flags=rsp==null?Array.Empty<string>():File.ReadAllLines(rsp);
var defines=flags.Where(x=>x.StartsWith("-define:")).Select(x=>x[8..]).Distinct();
var parse=new CSharpParseOptions(preprocessorSymbols:defines);
var roots=sources.ToDictionary(p=>p.Key,p=>CSharpSyntaxTree.ParseText(p.Value,parse,path:p.Key).GetRoot());
var references=flags.Where(x=>x.StartsWith("-r:")).Select(x=>x[3..].Trim('"')).Distinct().ToArray();
var missing=references.Where(x=>!File.Exists(x)).ToArray();
var semantic=references.Length>0 && missing.Length==0
    ? CSharpCompilation.Create("TutorReview",roots.Values.Select(r=>r.SyntaxTree),
        references.Select(x=>MetadataReference.CreateFromFile(x)),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,allowUnsafe:true)):null;
var names=roots.SelectMany(pair=>pair.Value.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
    .Select(t=>(name:t.Identifier.Text,file:pair.Key))).ToLookup(p=>p.name,p=>p.file);
var notes=new List<object>();
var links=new SortedDictionary<string,string[]>();
foreach(var (file,root) in roots){
    void Note(SyntaxNode n,string question,string hint) =>
        notes.Add(new {file,line=n.GetLocation().GetLineSpan().StartLinePosition.Line+1,question,hint});
    links[file]=root.DescendantNodes().OfType<SimpleNameSyntax>()
        .SelectMany(id=>names[id.Identifier.Text]).Where(path=>path!=file).Distinct().Order().ToArray();
    if(semantic!=null){
        var model=semantic.GetSemanticModel(root.SyntaxTree);
        links[file]=root.DescendantNodes().OfType<SimpleNameSyntax>()
            .SelectMany(id=>model.GetSymbolInfo(id).Symbol?.Locations??System.Collections.Immutable.ImmutableArray<Location>.Empty)
            .Where(l=>l.IsInSource && l.SourceTree!=null).Select(l=>l.SourceTree!.FilePath)
            .Where(p=>p!=file).Distinct().Order().ToArray();
        foreach(var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>()){
            if(model.GetSymbolInfo(call).Symbol is not IMethodSymbol method) continue;
            if(method.Name=="Move" && method.ContainingType.ToDisplayString()=="UnityEngine.CharacterController"
                && call.ArgumentList.Arguments.Count==1 &&
                model.GetSymbolInfo(call.ArgumentList.Arguments[0].Expression).Symbol is IPropertySymbol prop &&
                prop.Name=="velocity" && prop.ContainingType.ToDisplayString()=="UnityEngine.CharacterController")
                Note(call,"Is this value a velocity or a displacement?","Move expects distance for one frame. Check the time factor.");
        }
    }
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
var diagnostics=semantic==null?roots.Values.SelectMany(r=>r.GetDiagnostics()):semantic.GetDiagnostics().AsEnumerable();
var errors=diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error).Select(d=>d.ToString()).ToArray();
Console.WriteLine(JsonSerializer.Serialize(new{scripts=roots.Count,mode=semantic==null?"syntax":"semantic",references=references.Length,missing=missing.Length,errors,notes,links}));
if(errors.Length>0) Environment.ExitCode=1;