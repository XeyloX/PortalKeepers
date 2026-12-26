using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TutorStudy
{
    internal sealed class SourceTypeRef
    {
        public string Name = "", Raw = "", Suffix = "";
        public int Arity, Line;
        public readonly List<SourceTypeRef> GenericArgs = new List<SourceTypeRef>();
        public string SimpleName
        {
            get
            {
                int dot = Name.LastIndexOf('.');
                return dot >= 0 ? Name.Substring(dot + 1) : Name;
            }
        }
    }

    internal sealed class SourceTypeRefUse
    {
        public SourceTypeRef Type;
        public string Kind = "";
        public int Line;
    }

    internal sealed class SourceParameter
    {
        public string Name = "", Modifier = "";
        public SourceTypeRef Type;
        public bool HasDefault;
        public int Line;
    }

    internal sealed class SourceCandidateUse
    {
        public string[] Parts = Array.Empty<string>();
        public int Line, Arity;
        public bool Call;
    }

    internal sealed class SourceMemberDecl
    {
        public string Kind = "field", Name = "", ReturnTypeRaw = "", Signature = "";
        public int Line, EndLine, GenericArity;
        public readonly List<string> Modifiers = new List<string>();
        public readonly List<string> Attributes = new List<string>();
        public readonly List<string> TypeParameters = new List<string>();
        public readonly List<SourceParameter> Parameters = new List<SourceParameter>();
        public readonly List<SourceTypeRefUse> TypeRefs = new List<SourceTypeRefUse>();
        public readonly List<SourceCandidateUse> Candidates = new List<SourceCandidateUse>();
        public readonly Dictionary<string, SourceTypeRef> Locals = new Dictionary<string, SourceTypeRef>(StringComparer.Ordinal);
        public bool HasInitializer, IsStatic, IsConst, IsReadonly, IsAsync, IsVirtual, IsOverride, IsAbstract, IsExtern, IsPartial, IsUnsafe, IsNew, IsSealed, IsPublic, IsPrivate, IsProtected, IsInternal;
        public SourceTypeRef ReturnType;
    }

    internal sealed class SourceTypeDecl
    {
        public string Name = "", Kind = "class", Namespace = "", DeclaringTypeFullName = "", FullName = "", Key = "";
        public int Arity, Line, EndLine;
        public readonly List<string> Modifiers = new List<string>();
        public readonly List<string> Attributes = new List<string>();
        public readonly List<string> TypeParameters = new List<string>();
        public readonly List<SourceTypeRef> Bases = new List<SourceTypeRef>();
        public readonly List<SourceTypeRefUse> TypeRefs = new List<SourceTypeRefUse>();
        public readonly List<SourceMemberDecl> Members = new List<SourceMemberDecl>();
        public bool IsPartial, IsStatic, IsAbstract, IsSealed, IsPublic, IsPrivate, IsProtected, IsInternal, IsReadonly, IsNew, IsFile, IsRecordStruct;
    }

    internal sealed class SourceUsingDirective
    {
        public string Kind = "namespace", Namespace = "", Alias = "";
        public SourceTypeRef Type;
        public int Line;
    }

    internal sealed class SourceFileParse
    {
        public string Path = "", Sha256 = "";
        public int Bytes, Lines, TokenCount;
        public bool SyntaxBalanced, Unterminated, LexTruncated, ParseTruncated;
        public readonly List<SourceTypeDecl> Types = new List<SourceTypeDecl>();
        public readonly List<SourceUsingDirective> Usings = new List<SourceUsingDirective>();
        public readonly List<string> Diagnostics = new List<string>();
    }

    internal static class TutorSourceSyntax
    {
        public const int MaxTypesPerFile = 192, MaxMembersPerType = 512, MaxTypeRefsPerMember = 256, MaxCandidatesPerMember = 384;

        private static readonly HashSet<string> ModifierWords = new HashSet<string>(StringComparer.Ordinal) {
            "public", "private", "protected", "internal", "static", "abstract", "sealed", "partial", "readonly",
            "const", "virtual", "override", "async", "extern", "unsafe", "new", "volatile", "file", "required",
            "implicit", "explicit", "ref"
        };

        private static readonly HashSet<string> TypeKeywords = new HashSet<string>(StringComparer.Ordinal) {
            "class", "struct", "interface", "enum", "record"
        };

        private static readonly HashSet<string> CandidateSkipWords = new HashSet<string>(StringComparer.Ordinal) {
            "var", "await", "yield", "async", "get", "set", "init", "add", "remove", "value", "nameof", "when",
            "where", "select", "from", "group", "join", "let", "orderby", "ascending", "descending", "partial",
            "record", "required", "file", "scoped", "with", "managed", "unmanaged", "not", "and", "or", "global",
            "alias", "assembly", "module", "field", "property", "method", "param", "dynamic"
        };

        private static readonly HashSet<string> BuiltinTypeWords = new HashSet<string>(StringComparer.Ordinal) {
            "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "decimal",
            "char", "string", "object", "void", "dynamic", "nint", "nuint", "var"
        };

        private static readonly HashSet<string> ReservedKeywords = new HashSet<string>(StringComparer.Ordinal) {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
            "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
            "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
            "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
            "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
            "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while"
        };

        private static readonly HashSet<string> ContextualSkipped = new HashSet<string>(StringComparer.Ordinal) {
            "var", "await", "yield", "async", "get", "set", "init", "add", "remove", "value", "nameof", "when",
            "where", "select", "from", "on", "equals", "by", "into", "orderby", "group", "join", "let", "ascending",
            "descending", "partial", "record", "init", "required", "file", "scoped", "with", "managed", "unmanaged",
            "not", "and", "or", "global", "alias", "assembly", "module", "field", "property", "method", "param"
        };

        public static SourceFileParse Parse(string relativePath, string source)
        {
            string text = source ?? "";
            var file = new SourceFileParse {
                Path = (relativePath ?? "").Replace('\\', '/'),
                Bytes = Encoding.UTF8.GetByteCount(text),
                Lines = string.IsNullOrEmpty(text) ? 0 : text.Count(c => c == '\n') + 1
            };
            using(var sha = SHA256.Create())
                file.Sha256 = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
            var lex = TutorSourceLexer.Lex(text);
            file.Unterminated = lex.Unterminated;
            file.LexTruncated = lex.Truncated;
            file.TokenCount = lex.Tokens.Count;
            file.SyntaxBalanced = !lex.Unterminated && !lex.Truncated &&
                lex.OpenBraces == lex.CloseBraces && lex.OpenParens == lex.CloseParens && lex.OpenBrackets == lex.CloseBrackets;
            var parser = new Parser(lex.Tokens, file);
            parser.ParseCompilationUnit();
            return file;
        }

        private sealed class Parser
        {
            private readonly List<SourceToken> _tokens;
            private readonly SourceFileParse _file;
            private int _pos;
            private readonly Dictionary<string, SourceTypeRef> _aliases = new Dictionary<string, SourceTypeRef>(StringComparer.Ordinal);

            public Parser(List<SourceToken> tokens, SourceFileParse file)
            {
                _tokens = tokens;
                _file = file;
            }

            private SourceToken Tok(int index) => index >= 0 && index < _tokens.Count
                ? _tokens[index]
                : new SourceToken { Kind = SourceTokenKind.Punctuation, Text = "", Line = _tokens.Count > 0 ? _tokens[_tokens.Count - 1].Line : 1, Column = 1, Offset = 0 };

            private bool At(string text) => _pos < _tokens.Count && _tokens[_pos].Text == text;
            private bool At(int index, string text) => index >= 0 && index < _tokens.Count && _tokens[index].Text == text;
            private bool IsIdentifier(int index) => index >= 0 && index < _tokens.Count && _tokens[index].Kind == SourceTokenKind.Identifier;
            private bool IsIdentifierName(int index) => IsIdentifier(index) && !ReservedKeywords.Contains(_tokens[index].Text);

            private int FindMatching(int openIndex, string open, string close, int limit)
            {
                int depth = 0;
                int end = Math.Min(limit, _tokens.Count);
                for(int i = openIndex; i < end; i++)
                {
                    if(_tokens[i].Text == open) depth++;
                    else if(_tokens[i].Text == close)
                    {
                        depth--;
                        if(depth == 0) return i;
                    }
                }
                return -1;
            }

            private void Diagnostic(string message)
            {
                if(_file.Diagnostics.Count < 24 && !_file.Diagnostics.Contains(message)) _file.Diagnostics.Add(message);
            }

            public void ParseCompilationUnit()
            {
                ParseNamespaceBody(_tokens.Count, "", "");
            }

            private void ParseNamespaceBody(int end, string ns, string enclosingTypeFullName)
            {
                _pos = Math.Min(_pos, end);
                while(_pos < end && _pos < _tokens.Count)
                {
                    int loopStart = _pos;
                    if(At(";")) { _pos++; continue; }
                    var attrs = new List<string>();
                    var attrUses = new List<SourceTypeRefUse>();
                    ParseAttributes(attrs, attrUses);
                    var modifiers = new List<string>();
                    ParseModifiers(modifiers);
                    if(_pos >= end || _pos >= _tokens.Count) break;
                    if(At("using"))
                    {
                        ParseUsingDirective();
                        continue;
                    }
                    if(At("delegate"))
                    {
                        ParseDelegateDeclaration(attrs, attrUses, modifiers, null, ns, end);
                        continue;
                    }
                    if(At("extern") && At(_pos + 1, "alias")) { SkipToSemicolon(end); continue; }
                    if(At("namespace") && string.IsNullOrEmpty(enclosingTypeFullName))
                    {
                        int line = Tok(_pos).Line;
                        _pos++;
                        string name = ParseDottedName();
                        if(string.IsNullOrEmpty(name)) { Diagnostic("namespace name missing near line " + line); RecoverStatement(end); continue; }
                        if(At(";"))
                        {
                            _pos++;
                            ns = name;
                            continue;
                        }
                        if(At("{"))
                        {
                            int open = _pos;
                            int close = FindMatching(open, "{", "}", end);
                            if(close < 0)
                            {
                                Diagnostic("Unterminated namespace body near line " + line);
                                fileTruncated();
                                _pos = open + 1;
                                ParseNamespaceBody(end, name, "");
                                _pos = end;
                                break;
                            }
                            _pos = open + 1;
                            int savedEnd = end;
                            ParseNamespaceBody(close, name, "");
                            _pos = close + 1;
                            continue;
                        }
                        RecoverStatement(end);
                        continue;
                    }
                    if(AtTypeKeyword())
                    {
                        ParseTypeDeclaration(attrs, attrUses, modifiers, ns, enclosingTypeFullName, end);
                        continue;
                    }
                    if(At("global") && At(_pos + 1, "using")) { _pos++; ParseUsingDirective(); continue; }
                    // Unknown top-level token: bounded recovery.
                    if(_pos == loopStart)
                    {
                        if(At("{")) { int close = FindMatching(_pos, "{", "}", end); _pos = close >= 0 ? close + 1 : end; }
                        else _pos++;
                    }
                }
            }

            private void fileTruncated() { _file.ParseTruncated = true; }

            private bool AtTypeKeyword()
            {
                if(_pos >= _tokens.Count) return false;
                return TypeKeywords.Contains(_tokens[_pos].Text);
            }

            private void ParseModifiers(List<string> modifiers)
            {
                while(_pos < _tokens.Count && _tokens[_pos].Kind == SourceTokenKind.Identifier && ModifierWords.Contains(_tokens[_pos].Text))
                {
                    // Do not consume a modifier word that begins a declaration name without context.
                    modifiers.Add(_tokens[_pos].Text);
                    _pos++;
                }
            }

            private void ParseUsingDirective()
            {
                int line = Tok(_pos).Line;
                _pos++;
                if(At("static"))
                {
                    _pos++;
                    if(TryParseTypeSyntaxAt(_pos, _tokens.Count, out var type, out int next))
                    {
                        _pos = next;
                        _file.Usings.Add(new SourceUsingDirective { Kind = "static", Type = type, Line = line });
                    }
                    SkipToSemicolon(_tokens.Count);
                    return;
                }
                if(IsIdentifierName(_pos) && At(_pos + 1, "="))
                {
                    string alias = _tokens[_pos].Text;
                    _pos += 2;
                    if(TryParseTypeSyntaxAt(_pos, _tokens.Count, out var type, out int next))
                    {
                        _pos = next;
                        _file.Usings.Add(new SourceUsingDirective { Kind = "alias", Alias = alias, Type = type, Line = line });
                        _aliases[alias] = type;
                    }
                    SkipToSemicolon(_tokens.Count);
                    return;
                }
                if(At("global") && At(_pos + 1, "::")) _pos += 2;
                string ns = ParseDottedName();
                if(ns.Length > 0)
                    _file.Usings.Add(new SourceUsingDirective { Kind = "namespace", Namespace = ns, Line = line });
                SkipToSemicolon(_tokens.Count);
            }

            private string ParseDottedName()
            {
                var parts = new List<string>();
                while(_pos < _tokens.Count && IsIdentifier(_pos))
                {
                    parts.Add(_tokens[_pos].Text);
                    _pos++;
                    if(At(".")) { _pos++; continue; }
                    break;
                }
                return string.Join(".", parts);
            }

            private void SkipToSemicolon(int end)
            {
                while(_pos < end && _pos < _tokens.Count)
                {
                    if(At(";")) { _pos++; return; }
                    if(At("{")) { int close = FindMatching(_pos, "{", "}", end); _pos = close >= 0 ? close + 1 : end; return; }
                    _pos++;
                }
            }

            private void RecoverStatement(int end)
            {
                int start = _pos;
                while(_pos < end && _pos < _tokens.Count)
                {
                    if(At(";")) { _pos++; return; }
                    if(At("{"))
                    {
                        int close = FindMatching(_pos, "{", "}", end);
                        _pos = close >= 0 ? close + 1 : end;
                        return;
                    }
                    _pos++;
                }
                if(_pos == start && _pos < _tokens.Count) _pos++;
            }

            private void ParseAttributes(List<string> names, List<SourceTypeRefUse> uses)
            {
                while(At("["))
                {
                    int open = _pos;
                    int close = FindMatching(open, "[", "]", _tokens.Count);
                    if(close < 0)
                    {
                        Diagnostic("Unterminated attribute near line " + Tok(open).Line);
                        _pos++;
                        return;
                    }
                    int depth = 0, segStart = open + 1;
                    for(int k = open + 1; k <= close; k++)
                    {
                        bool boundary = k == close;
                        if(!boundary && depth == 0 && At(k, ",")) boundary = true;
                        else if(k < close)
                        {
                            if(At(k, "(") || At(k, "[") || At(k, "{")) depth++;
                            else if((At(k, ")") || At(k, "]") || At(k, "}")) && depth > 0) depth--;
                        }
                        if(boundary)
                        {
                            ParseAttributeSegment(segStart, k, names, uses);
                            segStart = k + 1;
                        }
                    }
                    _pos = close + 1;
                }
            }

            private void ParseAttributeSegment(int start, int end, List<string> names, List<SourceTypeRefUse> uses)
            {
                // Skip optional attribute target (`assembly:`, `field:`...).
                if(start + 1 < end && IsIdentifier(start) && At(start + 1, ":")) start += 2;
                var parts = new List<string>();
                int i = start;
                while(i < end)
                {
                    if(IsIdentifier(i)) { parts.Add(_tokens[i].Text); i++; if(At(i, ".")) { i++; continue; } }
                    break;
                }
                if(parts.Count > 0)
                {
                    string simple = parts[parts.Count - 1];
                    if(simple != "typeof" && names.Count < 16 && !names.Contains(simple)) names.Add(simple);
                }
                for(int k = start; k < end; k++)
                {
                    if(At(k, "typeof") && k + 1 < end && At(k + 1, "(") &&
                       TryParseTypeSyntaxAt(k + 2, end, out var type, out int next))
                    {
                        AddTypeRefList(uses, type, "attribute-type", type.Line);
                        k = Math.Max(k, next - 1);
                    }
                }
            }

            private static void AddTypeRefList(List<SourceTypeRefUse> target, SourceTypeRef type, string kind, int line, int depth = 0)
            {
                if(type == null || target == null || depth > 12 || target.Count >= 4096) return;
                target.Add(new SourceTypeRefUse { Type = type, Kind = kind, Line = line > 0 ? line : type.Line });
                foreach(var arg in type.GenericArgs) AddTypeRefList(target, arg, kind, line, depth + 1);
            }

            private bool TryParseTypeSyntaxAt(int index, int end, out SourceTypeRef type, out int next)
            {
                return TryParseTypeSyntaxAt(index, end, out type, out next, 0);
            }

            private bool TryParseTypeSyntaxAt(int index, int end, out SourceTypeRef type, out int next, int depth)
            {
                type = null;
                next = index;
                if(depth > 16 || index >= end || index >= _tokens.Count) return false;
                int i = index;
                while(i < end && (At(i, "ref") || At(i, "readonly") || At(i, "scoped"))) i++;
                if(i >= end) return false;
                int line = Tok(i).Line;
                if(At(i, "("))
                {
                    int close = FindMatching(i, "(", ")", end);
                    if(close < 0) return false;
                    var args = new List<SourceTypeRef>();
                    int k = i + 1;
                    while(k < close)
                    {
                        if(At(k, ",")) { k++; continue; }
                        if(k > i + 1 && At(k, ")") == false && args.Count > 0 && IsIdentifier(k) && !At(k, ",")) { k++; continue; }
                        if(!TryParseTypeSyntaxAt(k, close, out var arg, out int after, depth + 1)) { k++; continue; }
                        args.Add(arg);
                        k = after;
                        if(k < close && IsIdentifierName(k) && !At(k, ",")) k++;
                        if(k < close && At(k, ",")) k++;
                    }
                    string raw = "(" + string.Join(", ", args.Select(a => a.Raw)) + ")";
                    type = new SourceTypeRef { Name = "System.ValueTuple", Raw = raw, Arity = args.Count, Line = line };
                    type.GenericArgs.AddRange(args);
                    i = close + 1;
                    ConsumeTypeSuffix(ref i, end, type);
                    next = i;
                    return true;
                }
                if(!IsIdentifier(i)) return false;
                string first = _tokens[i].Text;
                if(!BuiltinTypeWords.Contains(first) && ReservedKeywords.Contains(first)) return false;
                var parts = new List<string>();
                var genericArgs = new List<SourceTypeRef>();
                int arity = 0;
                while(i < end && IsIdentifier(i))
                {
                    string piece = _tokens[i].Text;
                    if(piece == "global" && At(i + 1, "::")) { i += 2; continue; }
                    if(!BuiltinTypeWords.Contains(piece) && ReservedKeywords.Contains(piece)) break;
                    parts.Add(piece);
                    i++;
                    if(i < end && At(i, "<"))
                    {
                        if(TryParseGenericArguments(i, end, out var args, out int afterGt, depth + 1))
                        {
                            genericArgs.AddRange(args);
                            arity = args.Count;
                            i = afterGt;
                        }
                    }
                    if(i < end && At(i, "::"))
                    {
                        i++;
                        if(i < end && IsIdentifier(i)) continue;
                        break;
                    }
                    if(i < end && At(i, ".") && i + 1 < end && IsIdentifier(i + 1)) { i++; continue; }
                    break;
                }
                if(parts.Count == 0) return false;
                string name = string.Join(".", parts);
                var result = new SourceTypeRef { Name = name, Arity = arity, Line = line };
                result.GenericArgs.AddRange(genericArgs);
                ConsumeTypeSuffix(ref i, end, result);
                result.Raw = name + (genericArgs.Count > 0 ? "<" + string.Join(", ", genericArgs.Select(a => a.Raw)) + ">" : "") + result.Suffix;
                type = result;
                next = i;
                return true;
            }

            private void ConsumeTypeSuffix(ref int i, int end, SourceTypeRef type)
            {
                var suffix = new StringBuilder();
                while(i < end)
                {
                    if(At(i, "?")) { suffix.Append('?'); i++; continue; }
                    if(At(i, "*")) { suffix.Append('*'); i++; continue; }
                    if(At(i, "["))
                    {
                        int k = i + 1;
                        int commas = 0;
                        bool valid = true;
                        while(k < end && !At(k, "]"))
                        {
                            if(At(k, ",")) commas++;
                            else { valid = false; break; }
                            k++;
                        }
                        if(!valid || k >= end) break;
                        suffix.Append('[').Append(new string(',', commas)).Append(']');
                        i = k + 1;
                        continue;
                    }
                    break;
                }
                type.Suffix = suffix.ToString();
            }

            private bool TryParseGenericArguments(int start, int end, out List<SourceTypeRef> args, out int next, int depth)
            {
                args = new List<SourceTypeRef>();
                next = start;
                if(!At(start, "<")) return false;
                int i = start + 1;
                if(i < end && At(i, ">")) { next = i + 1; return true; }
                while(i < end && args.Count < 16)
                {
                    if(!TryParseTypeSyntaxAt(i, end, out var arg, out int after, depth + 1)) return false;
                    args.Add(arg);
                    i = after;
                    if(i < end && At(i, ",")) { i++; continue; }
                    if(i < end && At(i, ">")) { next = i + 1; return true; }
                    return false;
                }
                return false;
            }

            private void ParseTypeParameterList(SourceTypeDecl decl, int end)
            {
                if(!At("<")) return;
                int close = FindMatching(_pos, "<", ">", end);
                if(close < 0) { Diagnostic("Unterminated type parameter list near line " + Tok(_pos).Line); _pos++; return; }
                int i = _pos + 1;
                while(i < close)
                {
                    if(At(i, "[")) { int ac = FindMatching(i, "[", "]", close); i = ac >= 0 ? ac + 1 : close; continue; }
                    if(IsIdentifier(i) && _tokens[i].Text != "in" && _tokens[i].Text != "out")
                    {
                        if(decl.TypeParameters.Count < 16 && !decl.TypeParameters.Contains(_tokens[i].Text)) decl.TypeParameters.Add(_tokens[i].Text);
                    }
                    i++;
                }
                decl.Arity = decl.TypeParameters.Count;
                decl.Key = decl.FullName + "`" + decl.Arity;
                _pos = close + 1;
            }

            private void ParseConstraints(SourceTypeDecl decl, int end)
            {
                while(At("where"))
                {
                    _pos++;
                    if(IsIdentifier(_pos)) _pos++;
                    if(At(":")) _pos++;
                    while(_pos < end && !At("{") && !At(";") && !At("where"))
                    {
                        if(At(_pos, ",")) { _pos++; continue; }
                        if(At(_pos, "(") || At(_pos, ")") || At(_pos, ">")) { _pos++; continue; }
                        if(TryParseTypeSyntaxAt(_pos, end, out var t, out int next))
                        {
                            AddTypeRefList(decl.TypeRefs, t, "constraint", t.Line);
                            _pos = next;
                            continue;
                        }
                        _pos++;
                    }
                }
            }

            private void ParseTypeDeclaration(List<string> attrs, List<SourceTypeRefUse> attrUses, List<string> modifiers,
                string ns, string enclosingTypeFullName, int end)
            {
                int line = Tok(_pos).Line;
                var decl = new SourceTypeDecl { Namespace = ns, DeclaringTypeFullName = enclosingTypeFullName, Line = line };
                decl.Kind = _tokens[_pos].Text;
                if(decl.Kind == "record")
                {
                    _pos++;
                    if(At("class")) _pos++;
                    else if(At("struct")) { decl.IsRecordStruct = true; _pos++; }
                }
                else _pos++;
                if(!IsIdentifierName(_pos))
                {
                    Diagnostic("Type name missing near line " + line);
                    _pos = _pos > 0 ? _pos : 1;
                    RecoverStatement(end);
                    return;
                }
                decl.Name = _tokens[_pos].Text;
                _pos++;
                decl.FullName = !string.IsNullOrEmpty(enclosingTypeFullName) ? enclosingTypeFullName + "." + decl.Name
                    : (!string.IsNullOrEmpty(ns) ? ns + "." + decl.Name : decl.Name);
                decl.Arity = 0;
                decl.Key = decl.FullName + "`0";
                foreach(var m in modifiers) decl.Modifiers.Add(m);
                ArcFlags(modifiers, decl);
                decl.Attributes.AddRange(attrs);
                decl.TypeRefs.AddRange(attrUses);
                ParseTypeParameterList(decl, end);
                if(_file.Types.Count >= MaxTypesPerFile)
                {
                    Diagnostic("Per-file type limit reached near line " + line);
                    _file.ParseTruncated = true;
                }
                else _file.Types.Add(decl);
                if(decl.Kind == "record" && At("("))
                {
                    var parameters = ParseParameterList(end, null, out int afterParams);
                    _pos = afterParams;
                    if(parameters.Count > 0)
                    {
                        var ctor = NewMember(decl, "constructor", decl.Name, line, attrs, modifiers);
                        ctor.ReturnTypeRaw = "";
                        ctor.Parameters.AddRange(parameters);
                        if(decl.Members.Count < MaxMembersPerType) decl.Members.Add(ctor);
                        if(decl.Kind == "record")
                        {
                            foreach(var p in parameters)
                            {
                                if(string.IsNullOrEmpty(p.Name) || decl.Members.Count >= MaxMembersPerType) continue;
                                var prop = NewMember(decl, "property", p.Name, p.Line, attrs, new List<string> {"public"});
                                prop.ReturnType = p.Type;
                                prop.ReturnTypeRaw = p.Type != null ? p.Type.Raw : "";
                                prop.Signature = prop.ReturnTypeRaw + " " + p.Name + " { get; init; }";
                                decl.Members.Add(prop);
                            }
                        }
                    }
                }
                if(At(":"))
                {
                    _pos++;
                    while(_pos < end && !At("{") && !At(";") && !At("where"))
                    {
                        if(At(",")) { _pos++; continue; }
                        if(TryParseTypeSyntaxAt(_pos, end, out var b, out int next))
                        {
                            decl.Bases.Add(b);
                            AddTypeRefList(decl.TypeRefs, b, "base", b.Line);
                            _pos = next;
                            continue;
                        }
                        _pos++;
                    }
                }
                ParseConstraints(decl, end);
                if(At(";"))
                {
                    decl.EndLine = Tok(_pos).Line;
                    _pos++;
                    return;
                }
                if(decl.Kind == "delegate")
                {
                    SkipToSemicolon(end);
                    decl.EndLine = _tokens.Count > 0 ? _tokens[Math.Min(_pos, _tokens.Count) - 1].Line : line;
                    return;
                }
                if(!At("{"))
                {
                    Diagnostic("Expected type body near line " + Tok(Math.Min(_pos, _tokens.Count - 1)).Line);
                    RecoverStatement(end);
                    decl.EndLine = _tokens.Count > 0 ? _tokens[Math.Min(_pos, _tokens.Count) - 1].Line : line;
                    return;
                }
                int open = _pos;
                int close = FindMatching(open, "{", "}", end);
                if(close < 0)
                {
                    Diagnostic("Unterminated type body near line " + line);
                    _file.ParseTruncated = true;
                    decl.EndLine = _tokens.Count > 0 ? _tokens[_tokens.Count - 1].Line : line;
                    if(decl.Kind == "enum") ParseEnumMembers(decl, open + 1, end);
                    else
                    {
                        _pos = open + 1;
                        ParseTypeBody(decl, end);
                    }
                    _pos = end;
                    return;
                }
                decl.EndLine = Tok(close).Line;
                if(decl.Kind == "enum") ParseEnumMembers(decl, open + 1, close);
                else
                {
                    _pos = open + 1;
                    ParseTypeBody(decl, close);
                }
                _pos = close + 1;
            }

            private static void ArcFlags(List<string> modifiers, SourceTypeDecl decl)
            {
                foreach(var m in modifiers)
                {
                    if(m == "partial") decl.IsPartial = true;
                    else if(m == "static") decl.IsStatic = true;
                    else if(m == "abstract") decl.IsAbstract = true;
                    else if(m == "sealed") decl.IsSealed = true;
                    else if(m == "public") decl.IsPublic = true;
                    else if(m == "private") decl.IsPrivate = true;
                    else if(m == "protected") decl.IsProtected = true;
                    else if(m == "internal") decl.IsInternal = true;
                    else if(m == "readonly") decl.IsReadonly = true;
                    else if(m == "new") decl.IsNew = true;
                    else if(m == "file") decl.IsFile = true;
                }
            }

            private void ParseEnumMembers(SourceTypeDecl decl, int start, int end)
            {
                int i = start;
                while(i < end && decl.Members.Count < MaxMembersPerType)
                {
                    if(At(i, ",")) { i++; continue; }
                    if(At(i, "[")) { int close = FindMatching(i, "[", "]", end); i = close >= 0 ? close + 1 : end; continue; }
                    if(!IsIdentifierName(i)) { i++; continue; }
                    int line = Tok(i).Line;
                    string name = _tokens[i].Text;
                    i++;
                    bool hasValue = i < end && At(i, "=");
                    if(hasValue)
                    {
                        var member = NewMember(decl, "enum-member", name, line, new List<string>(), new List<string>());
                        member.ReturnTypeRaw = decl.Name;
                        member.HasInitializer = true;
                        member.Signature = name;
                        decl.Members.Add(member);
                        int depth = 0;
                        while(i < end)
                        {
                            if(At(i, "(") || At(i, "[") || At(i, "{")) depth++;
                            else if(At(i, ")") || At(i, "]") || At(i, "}")) { if(depth > 0) depth--; }
                            else if(depth == 0 && At(i, ",")) break;
                            i++;
                        }
                    }
                    else
                    {
                        var member = NewMember(decl, "enum-member", name, line, new List<string>(), new List<string>());
                        member.ReturnTypeRaw = decl.Name;
                        member.Signature = name;
                        decl.Members.Add(member);
                    }
                }
            }

            private SourceMemberDecl NewMember(SourceTypeDecl decl, string kind, string name, int line,
                List<string> attrs, List<string> modifiers)
            {
                var m = new SourceMemberDecl { Kind = kind, Name = name, Line = line, EndLine = line };
                if(attrs != null) foreach(var a in attrs) if(m.Attributes.Count < 16 && !m.Attributes.Contains(a)) m.Attributes.Add(a);
                if(modifiers != null)
                {
                    foreach(var mod in modifiers)
                    {
                        if(m.Modifiers.Count < 12 && !m.Modifiers.Contains(mod)) m.Modifiers.Add(mod);
                        if(mod == "static") m.IsStatic = true;
                        else if(mod == "const") m.IsConst = true;
                        else if(mod == "readonly") m.IsReadonly = true;
                        else if(mod == "async") m.IsAsync = true;
                        else if(mod == "virtual") m.IsVirtual = true;
                        else if(mod == "override") m.IsOverride = true;
                        else if(mod == "abstract") m.IsAbstract = true;
                        else if(mod == "extern") m.IsExtern = true;
                        else if(mod == "partial") m.IsPartial = true;
                        else if(mod == "unsafe") m.IsUnsafe = true;
                        else if(mod == "new") m.IsNew = true;
                        else if(mod == "sealed") m.IsSealed = true;
                        else if(mod == "public") m.IsPublic = true;
                        else if(mod == "private") m.IsPrivate = true;
                        else if(mod == "protected") m.IsProtected = true;
                        else if(mod == "internal") m.IsInternal = true;
                    }
                }
                return m;
            }

            private void AddMember(SourceTypeDecl decl, SourceMemberDecl member)
            {
                if(decl.Members.Count >= MaxMembersPerType)
                {
                    Diagnostic("Per-type member limit reached near line " + member.Line);
                    _file.ParseTruncated = true;
                    return;
                }
                decl.Members.Add(member);
            }

            private readonly struct BodySegment
            {
                public readonly int Start, End;
                public BodySegment(int start, int end) { Start = start; End = end; }
            }

            private void ParseTypeBody(SourceTypeDecl decl, int bodyEnd)
            {
                while(_pos < bodyEnd && _pos < _tokens.Count)
                {
                    int start = _pos;
                    if(At(";")) { _pos++; continue; }
                    var attrs = new List<string>();
                    var attrUses = new List<SourceTypeRefUse>();
                    ParseAttributes(attrs, attrUses);
                    var modifiers = new List<string>();
                    ParseModifiers(modifiers);
                    if(_pos >= bodyEnd) break;
                    if(AtTypeKeyword())
                    {
                        ParseTypeDeclaration(attrs, attrUses, modifiers, decl.Namespace, decl.FullName, bodyEnd);
                        continue;
                    }
                    if(At("delegate"))
                    {
                        ParseDelegateDeclaration(attrs, attrUses, modifiers, decl, decl.Namespace, bodyEnd);
                        continue;
                    }
                    if(At("event"))
                    {
                        ParseEventMembers(decl, attrs, attrUses, modifiers, bodyEnd);
                        continue;
                    }
                    if(At("~"))
                    {
                        _pos++;
                        if(_pos < bodyEnd && IsIdentifier(_pos)) _pos++;
                        if(At("(")) { int close = FindMatching(_pos, "(", ")", bodyEnd); _pos = close >= 0 ? close + 1 : bodyEnd; }
                        SkipBodyOrSemicolon(bodyEnd);
                        continue;
                    }
                    ParseMember(decl, attrs, attrUses, modifiers, bodyEnd);
                    if(_pos <= start) _pos = start + 1;
                }
            }

            private void SkipBodyOrSemicolon(int end)
            {
                while(_pos < end && _pos < _tokens.Count)
                {
                    if(At(";")) { _pos++; return; }
                    if(At("{"))
                    {
                        int close = FindMatching(_pos, "{", "}", end);
                        _pos = close >= 0 ? close + 1 : end;
                        return;
                    }
                    _pos++;
                }
            }

            private void SkipBodyAndTrailingSemicolon(int end)
            {
                if(At("{"))
                {
                    int close = FindMatching(_pos, "{", "}", end);
                    _pos = close >= 0 ? close + 1 : end;
                    return;
                }
                if(At("=>"))
                {
                    _pos++;
                    int semi = FindExpressionEnd(_pos, end, false);
                    _pos = semi < end ? semi + 1 : end;
                    return;
                }
                if(At(";")) { _pos++; return; }
            }

            private void ParseEventMembers(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end)
            {
                int line = Tok(_pos).Line;
                _pos++;
                if(!TryParseTypeSyntaxAt(_pos, end, out var type, out int afterType))
                {
                    Diagnostic("Event type missing near line " + line);
                    RecoverStatement(end);
                    return;
                }
                _pos = afterType;
                int emitted = 0;
                while(_pos < end && emitted < 8)
                {
                    if(!IsIdentifierName(_pos)) break;
                    string name = _tokens[_pos].Text;
                    int nameLine = Tok(_pos).Line;
                    _pos++;
                    var m = NewMember(decl, "event", name, nameLine, attrs, modifiers);
                    m.ReturnType = type;
                    m.ReturnTypeRaw = type.Raw;
                    AddTypeRefList(m.TypeRefs, type, "event-type", type.Line);
                    m.TypeRefs.AddRange(attrUses);
                    var segments = new List<BodySegment>();
                    if(At("{"))
                    {
                        int close = FindMatching(_pos, "{", "}", end);
                        if(close < 0) { Diagnostic("Unterminated event accessors near line " + nameLine); _pos = end; }
                        else { segments.Add(new BodySegment(_pos + 1, close)); m.EndLine = Tok(close).Line; _pos = close + 1; }
                    }
                    else if(At("="))
                    {
                        m.HasInitializer = true;
                        int segStart = _pos + 1;
                        int stop = FindExpressionEnd(segStart, end, true);
                        segments.Add(new BodySegment(segStart, stop));
                        m.EndLine = Tok(stop).Line;
                        _pos = stop;
                    }
                    else m.EndLine = nameLine;
                    ScanSegments(m, segments, decl);
                    m.Signature = "event " + type.Raw + " " + name;
                    AddMember(decl, m);
                    emitted++;
                    if(At(",")) { _pos++; continue; }
                    break;
                }
                if(At(";")) _pos++;
                else if(At("{")) SkipBodyAndTrailingSemicolon(end); // safety after malformed declaration
                else if(_pos < end && !At("}") && emitted == 0) RecoverStatement(end);
            }

            private void ParseMember(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end)
            {
                int startPos = _pos;
                int line = Tok(_pos).Line;
                bool conversion = modifiers.Contains("implicit") || modifiers.Contains("explicit");
                if(At("operator") || conversion)
                {
                    ParseOperatorMember(decl, attrs, attrUses, modifiers, end, line, null);
                    return;
                }
                if(IsIdentifier(_pos) && _tokens[_pos].Text == decl.Name && At(_pos + 1, "("))
                {
                    ParseConstructor(decl, attrs, attrUses, modifiers, end, line);
                    return;
                }
                if(!TryParseTypeSyntaxAt(_pos, end, out var returnType, out int afterType))
                {
                    _pos = Math.Max(_pos, startPos + 1);
                    return;
                }
                _pos = afterType;
                if(At("this") && At(_pos + 1, "["))
                {
                    ParseIndexer(decl, attrs, attrUses, modifiers, end, line, returnType);
                    return;
                }
                if(At("operator"))
                {
                    ParseOperatorMember(decl, attrs, attrUses, modifiers, end, line, returnType);
                    return;
                }
                if(!IsIdentifierName(_pos))
                {
                    _pos = Math.Max(_pos, startPos + 1);
                    return;
                }
                string name = _tokens[_pos].Text;
                int nameLine = Tok(_pos).Line;
                _pos++;
                var methodTypeParams = new List<string>();
                bool hadGenerics = false;
                if(At("<"))
                {
                    int close = FindMatching(_pos, "<", ">", end);
                    if(close > _pos)
                    {
                        hadGenerics = true;
                        int k = _pos + 1;
                        while(k < close)
                        {
                            if(At(k, "[")) { int ac = FindMatching(k, "[", "]", close); k = ac >= 0 ? ac + 1 : close; continue; }
                            if(IsIdentifier(k) && _tokens[k].Text != "in" && _tokens[k].Text != "out" &&
                               methodTypeParams.Count < 12 && !methodTypeParams.Contains(_tokens[k].Text)) methodTypeParams.Add(_tokens[k].Text);
                            k++;
                        }
                        _pos = close + 1;
                    }
                }
                if(At("("))
                {
                    ParseMethod(decl, attrs, attrUses, modifiers, end, line, nameLine, name, returnType, methodTypeParams);
                    return;
                }
                if(hadGenerics)
                {
                    // Generic syntax without a method parameter list is not a valid field/property.
                    RecoverStatement(end);
                    return;
                }
                if(At("{"))
                {
                    ParseProperty(decl, attrs, attrUses, modifiers, end, line, nameLine, name, returnType, false);
                    return;
                }
                if(At("=>"))
                {
                    ParseProperty(decl, attrs, attrUses, modifiers, end, line, nameLine, name, returnType, true);
                    return;
                }
                if(At("=") || At(";") || At(","))
                {
                    ParseFields(decl, attrs, attrUses, modifiers, end, name, nameLine, returnType);
                    return;
                }
                _pos = Math.Max(_pos, startPos + 1);
            }

            private void ParseConstructor(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end, int line)
            {
                string name = _tokens[_pos].Text;
                _pos++;
                var refs = new List<SourceTypeRefUse>();
                var parameters = ParseParameterList(end, refs, out int after);
                _pos = after;
                var m = NewMember(decl, "constructor", name, line, attrs, modifiers);
                m.ReturnTypeRaw = "";
                m.TypeRefs.AddRange(attrUses);
                m.TypeRefs.AddRange(refs);
                m.Parameters.AddRange(parameters);
                var segments = new List<BodySegment>();
                if(At(":"))
                {
                    int initStart = _pos + 1;
                    int j = initStart, depth = 0;
                    while(j < end)
                    {
                        if(depth == 0 && (At(j, "{") || At(j, "=>") || At(j, ";"))) break;
                        if(At(j, "(") || At(j, "[") || At(j, "{")) depth++;
                        else if(At(j, ")") || At(j, "]") || At(j, "}"))
                        {
                            if(depth > 0) depth--;
                            else break;
                        }
                        j++;
                    }
                    segments.Add(new BodySegment(initStart, j));
                    _pos = j;
                }
                ParseBodyInto(m, segments, end);
                ScanSegments(m, segments, decl);
                m.Signature = "constructor " + name + "(" + string.Join(", ", m.Parameters.Select(FormatParameter)) + ")";
                AddMember(decl, m);
            }

            private void ParseMethod(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end, int line, int nameLine, string name, SourceTypeRef returnType,
                List<string> methodTypeParams)
            {
                var refs = new List<SourceTypeRefUse>();
                var parameters = ParseParameterList(end, refs, out int after);
                _pos = after;
                var m = NewMember(decl, "method", name, nameLine, attrs, modifiers);
                m.ReturnType = returnType;
                m.ReturnTypeRaw = returnType != null ? returnType.Raw : "";
                m.GenericArity = methodTypeParams.Count;
                m.TypeParameters.AddRange(methodTypeParams);
                m.TypeRefs.AddRange(attrUses);
                if(returnType != null) AddTypeRefList(m.TypeRefs, returnType, "return-type", returnType.Line);
                m.TypeRefs.AddRange(refs);
                m.Parameters.AddRange(parameters);
                while(At("where"))
                {
                    _pos++;
                    if(_pos < end && IsIdentifier(_pos)) _pos++;
                    if(At(":")) _pos++;
                    while(_pos < end && !At("{") && !At("=>") && !At(";") && !At("where"))
                    {
                        if(At(",") || At("(") || At(")") || At(">")) { _pos++; continue; }
                        if(TryParseTypeSyntaxAt(_pos, end, out var constraint, out int next))
                        {
                            AddTypeRefList(m.TypeRefs, constraint, "constraint", constraint.Line);
                            _pos = next;
                            continue;
                        }
                        _pos++;
                    }
                }
                var segments = new List<BodySegment>();
                ParseBodyInto(m, segments, end);
                ScanSegments(m, segments, decl);
                m.Signature = BuildMethodSignature(returnType != null ? returnType.Raw : "void", name, methodTypeParams, parameters, modifiers);
                AddMember(decl, m);
            }

            private void ParseProperty(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end, int line, int nameLine, string name, SourceTypeRef returnType, bool expressionBodied)
            {
                var m = NewMember(decl, "property", name, nameLine, attrs, modifiers);
                m.ReturnType = returnType;
                m.ReturnTypeRaw = returnType.Raw;
                m.TypeRefs.AddRange(attrUses);
                AddTypeRefList(m.TypeRefs, returnType, "property-type", returnType.Line);
                var segments = new List<BodySegment>();
                if(expressionBodied)
                {
                    int segStart = _pos + 2;
                    int semi = FindExpressionEnd(segStart, end, false);
                    segments.Add(new BodySegment(segStart, semi));
                    m.EndLine = Tok(semi).Line;
                    _pos = semi < end ? semi + 1 : end;
                }
                else
                {
                    int open = _pos;
                    int close = FindMatching(open, "{", "}", end);
                    if(close < 0)
                    {
                        Diagnostic("Unterminated property body near line " + nameLine);
                        _file.ParseTruncated = true;
                        _pos = end;
                        m.EndLine = line;
                    }
                    else
                    {
                        segments.Add(new BodySegment(open + 1, close));
                        m.EndLine = Tok(close).Line;
                        _pos = close + 1;
                        if(At("="))
                        {
                            int segStart = _pos + 1;
                            int semi = FindExpressionEnd(segStart, end, false);
                            segments.Add(new BodySegment(segStart, semi));
                            m.HasInitializer = true;
                            m.EndLine = Tok(semi).Line;
                            _pos = semi < end ? semi + 1 : end;
                        }
                        else if(At(";")) _pos++;
                    }
                }
                ScanSegments(m, segments, decl);
                m.Signature = modifiersText(modifiers) + m.ReturnTypeRaw + " " + name + " { " + AccessorSummary(segments) + " }";
                AddMember(decl, m);
            }

            private void ParseFields(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end, string firstName, int firstLine, SourceTypeRef returnType)
            {
                string name = firstName;
                int nameLine = firstLine;
                while(_pos < end)
                {
                    var m = NewMember(decl, "field", name, nameLine, attrs, modifiers);
                    m.ReturnType = returnType;
                    m.ReturnTypeRaw = returnType.Raw;
                    m.TypeRefs.AddRange(attrUses);
                    AddTypeRefList(m.TypeRefs, returnType, "field-type", returnType.Line);
                    var segments = new List<BodySegment>();
                    if(At("="))
                    {
                        m.HasInitializer = true;
                        int segStart = _pos + 1;
                        int stop = FindExpressionEnd(segStart, end, true);
                        segments.Add(new BodySegment(segStart, stop));
                        m.EndLine = Tok(stop).Line;
                        _pos = stop;
                    }
                    else m.EndLine = nameLine;
                    ScanSegments(m, segments, decl);
                    m.Signature = modifiersText(modifiers) + returnType.Raw + " " + name;
                    AddMember(decl, m);
                    if(At(","))
                    {
                        _pos++;
                        if(!IsIdentifierName(_pos)) { Diagnostic("Field declarator missing near line " + nameLine); RecoverStatement(end); return; }
                        name = _tokens[_pos].Text;
                        nameLine = Tok(_pos).Line;
                        _pos++;
                        continue;
                    }
                    if(At(";")) { _pos++; return; }
                    if(_pos < end && !At("}")) RecoverStatement(end);
                    return;
                }
            }

            private void ParseIndexer(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end, int line, SourceTypeRef returnType)
            {
                _pos++; // this
                var refs = new List<SourceTypeRefUse>();
                var parameters = ParseParameterList(end, refs, out int after);
                _pos = after;
                var m = NewMember(decl, "indexer", "this[]", line, attrs, modifiers);
                m.ReturnType = returnType;
                m.ReturnTypeRaw = returnType.Raw;
                m.TypeRefs.AddRange(attrUses);
                AddTypeRefList(m.TypeRefs, returnType, "indexer-type", returnType.Line);
                m.TypeRefs.AddRange(refs);
                m.Parameters.AddRange(parameters);
                var segments = new List<BodySegment>();
                ParseBodyInto(m, segments, end);
                ScanSegments(m, segments, decl);
                m.Signature = m.ReturnTypeRaw + " this[" + string.Join(", ", m.Parameters.Select(FormatParameter)) + "]";
                AddMember(decl, m);
            }

            private void ParseOperatorMember(SourceTypeDecl decl, List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, int end, int line, SourceTypeRef returnType)
            {
                bool conversion = modifiers.Contains("implicit") || modifiers.Contains("explicit");
                if(At("operator"))
                {
                    _pos++;
                    if(conversion)
                    {
                        if(returnType == null && TryParseTypeSyntaxAt(_pos, end, out var convType, out int nextConv))
                        {
                            returnType = convType;
                            _pos = nextConv;
                        }
                    }
                    else
                    {
                        var symbol = new StringBuilder();
                        while(_pos < end && !At("(") && !At("{") && !At(";") && symbol.Length < 8)
                        {
                            symbol.Append(_tokens[_pos].Text);
                            _pos++;
                        }
                        if(!At("(")) { SkipBodyOrSemicolon(end); return; }
                        var refs0 = new List<SourceTypeRefUse>();
                        var parameters0 = ParseParameterList(end, refs0, out int after0);
                        _pos = after0;
                        var m0 = NewMember(decl, "operator", "operator" + symbol, line, attrs, modifiers);
                        m0.ReturnType = returnType;
                        m0.ReturnTypeRaw = returnType != null ? returnType.Raw : "";
                        m0.TypeRefs.AddRange(attrUses);
                        if(returnType != null) AddTypeRefList(m0.TypeRefs, returnType, "return-type", returnType.Line);
                        m0.TypeRefs.AddRange(refs0);
                        m0.Parameters.AddRange(parameters0);
                        var segs0 = new List<BodySegment>();
                        ParseBodyInto(m0, segs0, end);
                        ScanSegments(m0, segs0, decl);
                        m0.Signature = m0.ReturnTypeRaw + " operator" + symbol + "(" + string.Join(", ", m0.Parameters.Select(FormatParameter)) + ")";
                        AddMember(decl, m0);
                        return;
                    }
                }
                if(!At("(")) { SkipBodyOrSemicolon(end); return; }
                var refs = new List<SourceTypeRefUse>();
                var parameters = ParseParameterList(end, refs, out int after);
                _pos = after;
                var m = NewMember(decl, "operator", conversion ? "operator" + (returnType != null ? returnType.Name : "conversion") : "operator", line, attrs, modifiers);
                m.ReturnType = returnType;
                m.ReturnTypeRaw = returnType != null ? returnType.Raw : "";
                m.TypeRefs.AddRange(attrUses);
                if(returnType != null) AddTypeRefList(m.TypeRefs, returnType, "return-type", returnType.Line);
                m.TypeRefs.AddRange(refs);
                m.Parameters.AddRange(parameters);
                var segments = new List<BodySegment>();
                ParseBodyInto(m, segments, end);
                ScanSegments(m, segments, decl);
                m.Signature = (conversion ? "implicit/explicit " : "") + m.ReturnTypeRaw + " " + m.Name + "(" + string.Join(", ", m.Parameters.Select(FormatParameter)) + ")";
                AddMember(decl, m);
            }

            private void ParseBodyInto(SourceMemberDecl member, List<BodySegment> segments, int end)
            {
                if(At("{"))
                {
                    int open = _pos;
                    int close = FindMatching(open, "{", "}", end);
                    if(close < 0)
                    {
                        Diagnostic("Unterminated body near line " + member.Line);
                        _file.ParseTruncated = true;
                        member.EndLine = Tok(open).Line;
                        _pos = end;
                        return;
                    }
                    segments.Add(new BodySegment(open + 1, close));
                    member.EndLine = Tok(close).Line;
                    _pos = close + 1;
                    return;
                }
                if(At("=>"))
                {
                    int segStart = _pos + 2;
                    int semi = FindExpressionEnd(segStart, end, false);
                    segments.Add(new BodySegment(segStart, semi));
                    member.EndLine = Tok(semi).Line;
                    _pos = semi < end ? semi + 1 : end;
                    return;
                }
                if(At(";"))
                {
                    member.EndLine = Tok(_pos).Line;
                    _pos++;
                    return;
                }
                member.EndLine = Tok(Math.Max(0, Math.Min(_pos, _tokens.Count - 1))).Line;
                if(At(":")) { /* malformed constructor initializer */ SkipBodyOrSemicolon(end); }
            }

            private List<SourceParameter> ParseParameterList(int end, List<SourceTypeRefUse> refs, out int next)
            {
                var list = new List<SourceParameter>();
                next = _pos;
                if(_pos >= end) return list;
                string open = At("[") ? "[" : "(";
                string closeTok = open == "[" ? "]" : ")";
                if(!At(open)) return list;
                int openIndex = _pos;
                int close = FindMatching(openIndex, open, closeTok, end);
                if(close < 0)
                {
                    Diagnostic("Unterminated parameter list near line " + Tok(openIndex).Line);
                    _file.ParseTruncated = true;
                    next = Math.Min(end, openIndex + 1);
                    _pos = next;
                    return list;
                }
                int i = openIndex + 1;
                while(i < close && list.Count < 32)
                {
                    while(i < close && At(i, "["))
                    {
                        int ac = FindMatching(i, "[", "]", close);
                        i = ac >= 0 ? ac + 1 : close;
                    }
                    var modifier = new StringBuilder();
                    while(i < close && (At(i, "ref") || At(i, "out") || At(i, "in") || At(i, "params") ||
                        At(i, "this") || At(i, "scoped") || At(i, "readonly")))
                    {
                        if(modifier.Length > 0) modifier.Append(' ');
                        modifier.Append(_tokens[i].Text);
                        i++;
                    }
                    if(i >= close) break;
                    if(!TryParseTypeSyntaxAt(i, close, out var type, out int afterType))
                    {
                        while(i < close && !At(i, ",")) i++;
                        if(i < close && At(i, ",")) i++;
                        continue;
                    }
                    i = afterType;
                    string paramName = "";
                    if(i < close && IsIdentifierName(i)) { paramName = _tokens[i].Text; i++; }
                    bool hasDefault = false;
                    if(i < close && At(i, "="))
                    {
                        hasDefault = true;
                        i++;
                        int depth = 0;
                        while(i < close)
                        {
                            if(At(i, "(") || At(i, "[") || At(i, "{")) depth++;
                            else if(At(i, ")") || At(i, "]") || At(i, "}")) { if(depth > 0) depth--; }
                            else if(depth == 0 && At(i, ",")) break;
                            i++;
                        }
                    }
                    list.Add(new SourceParameter { Name = paramName, Modifier = modifier.ToString(), Type = type, HasDefault = hasDefault, Line = type.Line });
                    if(refs != null) AddTypeRefList(refs, type, "parameter", type.Line);
                    if(i < close)
                    {
                        if(At(i, ",")) i++;
                        else
                        {
                            int depth = 0;
                            while(i < close)
                            {
                                if(At(i, "(") || At(i, "[") || At(i, "{")) depth++;
                                else if(At(i, ")") || At(i, "]") || At(i, "}")) { if(depth > 0) depth--; }
                                else if(depth == 0 && At(i, ",")) break;
                                i++;
                            }
                            if(i < close && At(i, ",")) i++;
                        }
                    }
                }
                _pos = close + 1;
                next = _pos;
                return list;
            }

            private string FormatParameter(SourceParameter p)
            {
                return (p.Modifier.Length > 0 ? p.Modifier + " " : "") + (p.Type != null ? p.Type.Raw : "") +
                    (p.Name.Length > 0 ? " " + p.Name : "") + (p.HasDefault ? " = default" : "");
            }

            private static string modifiersText(List<string> modifiers)
            {
                return modifiers == null || modifiers.Count == 0 ? "" : string.Join(" ", modifiers) + " ";
            }

            private string AccessorSummary(List<BodySegment> segments)
            {
                var names = new List<string>();
                foreach(var seg in segments)
                    for(int i = seg.Start; i < seg.End && i < _tokens.Count; i++)
                    {
                        if(_tokens[i].Kind != SourceTokenKind.Identifier) continue;
                        string t = _tokens[i].Text;
                        if((t == "get" || t == "set" || t == "init") && !names.Contains(t)) names.Add(t);
                    }
                return names.Count == 0 ? "get; set;" : string.Join("; ", names) + ";";
            }

            private void ParseDelegateDeclaration(List<string> attrs, List<SourceTypeRefUse> attrUses,
                List<string> modifiers, SourceTypeDecl owner, string ns, int end)
            {
                int line = Tok(_pos).Line;
                _pos++; // delegate
                SourceTypeRef returnType = null;
                if(!At("(") && !AtTypeKeyword() && TryParseTypeSyntaxAt(_pos, end, out var rt, out int afterRt))
                {
                    returnType = rt;
                    _pos = afterRt;
                }
                if(!IsIdentifierName(_pos))
                {
                    Diagnostic("Delegate name missing near line " + line);
                    RecoverStatement(end);
                    return;
                }
                string name = _tokens[_pos].Text;
                int nameLine = Tok(_pos).Line;
                _pos++;
                var typeParams = new List<string>();
                ReadTypeParameterNames(typeParams, end);
                var refs = new List<SourceTypeRefUse>();
                var parameters = new List<SourceParameter>();
                if(At("("))
                {
                    parameters = ParseParameterList(end, refs, out int afterParams);
                    _pos = afterParams;
                }
                while(At("where"))
                {
                    _pos++;
                    while(_pos < end && !At(":") && !At("where") && !At(";")) _pos++;
                    if(At(":"))
                    {
                        _pos++;
                        while(_pos < end && !At("where") && !At(";"))
                        {
                            if(TryParseTypeSyntaxAt(_pos, end, out var constraint, out int next))
                            {
                                AddTypeRefList(refs, constraint, "constraint", constraint.Line);
                                _pos = next;
                                continue;
                            }
                            _pos++;
                        }
                    }
                }
                int endLine = _tokens.Count > 0 ? Tok(Math.Min(_pos, _tokens.Count - 1)).Line : nameLine;
                if(At(";")) { endLine = Tok(_pos).Line; _pos++; }
                else EndLineAndSkipSemicolon(end, out endLine);

                if(owner != null)
                {
                    var m = NewMember(owner, "delegate", name, nameLine, attrs, modifiers);
                    m.ReturnType = returnType;
                    m.ReturnTypeRaw = returnType != null ? returnType.Raw : "void";
                    m.GenericArity = typeParams.Count;
                    m.TypeParameters.AddRange(typeParams);
                    m.TypeRefs.AddRange(attrUses);
                    m.TypeRefs.AddRange(refs);
                    if(returnType != null) AddTypeRefList(m.TypeRefs, returnType, "return-type", returnType.Line);
                    m.Parameters.AddRange(parameters);
                    m.EndLine = endLine;
                    string generic = typeParams.Count > 0 ? "<" + string.Join(", ", typeParams) + ">" : "";
                    m.Signature = modifiersText(modifiers) + "delegate " + m.ReturnTypeRaw + " " + name + generic +
                        "(" + string.Join(", ", parameters.Select(FormatParameter)) + ")";
                    AddMember(owner, m);
                    return;
                }

                var decl = new SourceTypeDecl {
                    Kind = "delegate", Name = name, Namespace = ns, Line = line, EndLine = endLine,
                    Arity = typeParams.Count
                };
                decl.FullName = (!string.IsNullOrEmpty(ns) ? ns + "." : "") + name;
                decl.Key = decl.FullName + "`" + decl.Arity;
                foreach(var mod in modifiers) if(decl.Modifiers.Count < 12) decl.Modifiers.Add(mod);
                ArcFlags(modifiers, decl);
                decl.Attributes.AddRange(attrs);
                decl.TypeRefs.AddRange(attrUses);
                decl.TypeRefs.AddRange(refs);
                decl.TypeParameters.AddRange(typeParams);
                if(returnType != null) AddTypeRefList(decl.TypeRefs, returnType, "return-type", returnType.Line);
                var invoke = new SourceMemberDecl {
                    Kind = "method", Name = "Invoke", Line = nameLine, EndLine = endLine,
                    ReturnType = returnType, ReturnTypeRaw = returnType != null ? returnType.Raw : "void"
                };
                invoke.TypeRefs.AddRange(refs);
                if(returnType != null) AddTypeRefList(invoke.TypeRefs, returnType, "return-type", returnType.Line);
                invoke.Parameters.AddRange(parameters);
                invoke.Signature = invoke.ReturnTypeRaw + " Invoke(" + string.Join(", ", parameters.Select(FormatParameter)) + ")";
                decl.Members.Add(invoke);
                if(_file.Types.Count >= MaxTypesPerFile)
                {
                    Diagnostic("Per-file type limit reached near line " + line);
                    _file.ParseTruncated = true;
                }
                else _file.Types.Add(decl);
            }

            private void EndLineAndSkipSemicolon(int end, out int endLine)
            {
                endLine = _tokens.Count > 0 ? Tok(Math.Min(_pos, _tokens.Count - 1)).Line : 1;
                if(At("{"))
                {
                    int close = FindMatching(_pos, "{", "}", end);
                    endLine = close >= 0 ? Tok(close).Line : endLine;
                    _pos = close >= 0 ? close + 1 : end;
                    if(At(";")) _pos++;
                    return;
                }
                SkipToSemicolon(end);
            }

            private void ReadTypeParameterNames(List<string> target, int end)
            {
                if(!At("<")) return;
                int close = FindMatching(_pos, "<", ">", end);
                if(close < 0) { Diagnostic("Unterminated type parameter list near line " + Tok(_pos).Line); _pos++; return; }
                int i = _pos + 1;
                while(i < close)
                {
                    if(At(i, "["))
                    {
                        int ac = FindMatching(i, "[", "]", close);
                        i = ac >= 0 ? ac + 1 : close;
                        continue;
                    }
                    if(IsIdentifier(i) && _tokens[i].Text != "in" && _tokens[i].Text != "out" &&
                       target.Count < 16 && !target.Contains(_tokens[i].Text)) target.Add(_tokens[i].Text);
                    i++;
                }
                _pos = close + 1;
            }

            private int FindExpressionEnd(int start, int end, bool stopAtComma)
            {
                int i = Math.Max(0, start);
                int limit = Math.Min(end, _tokens.Count);
                int parens = 0, brackets = 0, braces = 0, angles = 0;
                while(i < limit)
                {
                    if(At(i, "(")) parens++;
                    else if(At(i, ")")) { if(parens > 0) parens--; }
                    else if(At(i, "[")) brackets++;
                    else if(At(i, "]")) { if(brackets > 0) brackets--; }
                    else if(At(i, "{")) braces++;
                    else if(At(i, "}"))
                    {
                        if(braces > 0) braces--;
                        else if(parens == 0 && brackets == 0 && angles == 0) return i;
                    }
                    else if(At(i, "<") && i > start &&
                        (_tokens[i - 1].Kind == SourceTokenKind.Identifier || At(i - 1, ">") || At(i - 1, "]"))) angles++;
                    else if(At(i, ">") && angles > 0) angles--;
                    if(parens == 0 && brackets == 0 && braces == 0 && angles == 0)
                    {
                        if(At(i, ";")) return i;
                        if(stopAtComma && At(i, ",")) return i;
                    }
                    i++;
                }
                return limit;
            }

            private string BuildMethodSignature(string returnType, string name, List<string> typeParams,
                List<SourceParameter> parameters, List<string> modifiers)
            {
                string generic = typeParams != null && typeParams.Count > 0 ? "<" + string.Join(", ", typeParams) + ">" : "";
                string ps = parameters == null ? "" : string.Join(", ", parameters.Select(FormatParameter));
                return modifiersText(modifiers) + returnType + " " + name + generic + "(" + ps + ")";
            }

            private bool IsCandidateStart(int index)
            {
                if(index < 0 || index >= _tokens.Count) return false;
                var tok = _tokens[index];
                if(tok.Kind != SourceTokenKind.Identifier) return false;
                if(tok.Text == "this" || tok.Text == "base") return true;
                if(ReservedKeywords.Contains(tok.Text) || CandidateSkipWords.Contains(tok.Text)) return false;
                return IsIdentifierName(index);
            }

            private void AddGenericTypeCandidates(SourceMemberDecl member, int openAngle, int closeAngle)
            {
                int i = openAngle + 1;
                while(i < closeAngle && member.Candidates.Count < MaxCandidatesPerMember)
                {
                    if(!IsCandidateStart(i)) { i++; continue; }
                    int startLine = _tokens[i].Line;
                    var parts = new List<string> { _tokens[i].Text };
                    int j = i + 1;
                    while(j < closeAngle && (At(j, ".") || At(j, "::")))
                    {
                        j++;
                        if(j < closeAngle && IsIdentifierName(j)) { parts.Add(_tokens[j].Text); j++; }
                        else break;
                    }
                    member.Candidates.Add(new SourceCandidateUse { Parts = parts.ToArray(), Line = startLine });
                    i = j > i ? j : i + 1;
                }
            }

            private bool IsLocalDeclBoundary(int index, int segStart)
            {
                if(index <= segStart) return true;
                string prev = _tokens[index - 1].Text;
                return prev == "{" || prev == "}" || prev == ";" || prev == "(" || prev == "," ||
                    prev == "[" || prev == ":" || prev == "=>" || prev == "out" || prev == "ref" ||
                    prev == "in" || prev == "is" || prev == "case";
            }

            private void ScanSegments(SourceMemberDecl member, List<BodySegment> segments, SourceTypeDecl owner)
            {
                if(segments == null || segments.Count == 0) return;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach(var seg in segments)
                {
                    int i = Math.Max(0, seg.Start);
                    int limit = Math.Min(seg.End, _tokens.Count);
                    while(i < limit)
                    {
                        if(IsIdentifier(i) && member.Locals.Count < 64 && IsLocalDeclBoundary(i, seg.Start) &&
                           TryParseTypeSyntaxAt(i, limit, out var localType, out int afterType) &&
                           afterType < limit && IsIdentifierName(afterType) && afterType + 1 < limit &&
                           (At(afterType + 1, "=") || At(afterType + 1, ";") || At(afterType + 1, ",") ||
                            At(afterType + 1, "in") || At(afterType + 1, ")")))
                        {
                            string localName = _tokens[afterType].Text;
                            if(localType.Raw == "var" && afterType + 2 < limit && At(afterType + 1, "=") &&
                               At(afterType + 2, "new") &&
                               TryParseTypeSyntaxAt(afterType + 3, limit, out var inferredType, out int afterInferred) &&
                               inferredType != null && !string.IsNullOrEmpty(inferredType.Raw))
                            {
                                localType = inferredType;
                            }
                            if(!localType.Raw.Contains(localName) && !member.Locals.ContainsKey(localName) &&
                               !ReservedKeywords.Contains(localName))
                            {
                                member.Locals[localName] = localType;
                                if(localType.Raw != "var")
                                    AddTypeRefList(member.TypeRefs, localType, "local", localType.Line);
                            }
                        }
                        if(!IsCandidateStart(i)) { i++; continue; }
                        bool anchor = _tokens[i].Text == "this" || _tokens[i].Text == "base";
                        var parts = new List<string> { _tokens[i].Text };
                        int chainLine = _tokens[i].Line;
                        int j = i + 1;
                        bool hadMemberAccess = false;
                        while(j < limit)
                        {
                            if(At(j, ".")) j++;
                            else if(At(j, "?") && At(j + 1, ".")) j += 2;
                            else if(At(j, "::")) j++;
                            else break;
                            if(j < limit && IsIdentifierName(j))
                            {
                                parts.Add(_tokens[j].Text);
                                j++;
                                hadMemberAccess = true;
                            }
                            else break;
                        }
                        if(anchor && !hadMemberAccess) { i++; continue; }
                        int arity = 0;
                        int openAngle = -1, closeAngle = -1;
                        if(j < limit && At(j, "<"))
                        {
                            int depth = 0, k = j, commas = 0;
                            bool closed = false;
                            while(k < limit && k - j < 48)
                            {
                                if(At(k, "<")) depth++;
                                else if(At(k, ">"))
                                {
                                    depth--;
                                    if(depth == 0) { closed = true; k++; break; }
                                }
                                else if(At(k, ",") && depth == 1) commas++;
                                k++;
                            }
                            if(closed && k < limit && At(k, "("))
                            {
                                openAngle = j;
                                closeAngle = k - 1;
                                j = k;
                                arity = commas + 1;
                            }
                        }
                        bool call = j < limit && At(j, "(");
                        if(parts.Count > 0 && member.Candidates.Count < MaxCandidatesPerMember)
                        {
                            string key = string.Join(".", parts) + "|" + (call ? "1" : "0") + "|" + arity;
                            if(seen.Add(key))
                            {
                                member.Candidates.Add(new SourceCandidateUse {
                                    Parts = parts.ToArray(), Line = chainLine, Arity = arity, Call = call
                                });
                            }
                        }
                        if(openAngle >= 0 && closeAngle > openAngle)
                            AddGenericTypeCandidates(member, openAngle, closeAngle);
                        i = j > i ? j : i + 1;
                    }
                }
            }
        }
    }
}
