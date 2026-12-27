using System;
using System.Collections.Generic;
using System.Linq;

namespace TutorStudy
{
    internal sealed class SourceTrackedEntry
    {
        public string Path = "", FullPath = "", Sha256 = "";
        public int Bytes, Lines;
        public long FileLength;
        public DateTime LastWriteUtc;
        public SourceFileParse Parse;
        public string Source = "";
    }

    // Portable semantic index builder. Part 1 aggregates declarations and
    // resolves type names; part 2 resolves member uses and projects the report.
    internal static partial class TutorSourceIndexBuilder
    {
        internal static readonly HashSet<string> BuiltinTypes = new HashSet<string>(StringComparer.Ordinal) {
            "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double",
            "decimal", "char", "string", "object", "void", "dynamic", "nint", "nuint"
        };

        private static readonly HashSet<string> UnityBehaviourBaseNames = new HashSet<string>(StringComparer.Ordinal) {
            "MonoBehaviour", "StateMachineBehaviour", "NetworkBehaviour"
        };

        private static readonly Dictionary<string, int> LifecycleOrder = BuildLifecycleOrder();

        private static Dictionary<string, int> BuildLifecycleOrder()
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            for(int i = 0; i < TutorSourceIndex.LifecycleNames.Length; i++)
                map[TutorSourceIndex.LifecycleNames[i]] = i;
            return map;
        }

        public static SourceIndexReport Build(IList<SourceTrackedEntry> entries, int revision,
            IList<SourceIndexChange> changeLog, int totalChanges, IList<string> extraLimitations)
        {
            var builder = new Builder(entries, revision, changeLog, totalChanges, extraLimitations);
            return builder.Run();
        }

        private struct TypeResolution
        {
            public string Key, Confidence;
            public bool Builtin;
            public bool Resolved { get { return !string.IsNullOrEmpty(Key); } }

            public TypeResolution(string key, string confidence, bool builtin)
            {
                Key = key ?? "";
                Confidence = confidence ?? "";
                Builtin = builtin;
            }
        }

        internal sealed partial class Builder
        {
            private readonly IList<SourceTrackedEntry> _entries;
            private readonly int _revision;
            private readonly IList<SourceIndexChange> _changeLog;
            private readonly int _totalChanges;
            private readonly IList<string> _extraLimitations;

            private readonly List<AggType> _aggs = new List<AggType>();
            private readonly Dictionary<string, AggType> _typesByKey = new Dictionary<string, AggType>(StringComparer.Ordinal);
            private readonly Dictionary<string, List<AggType>> _bySimpleName = new Dictionary<string, List<AggType>>(StringComparer.Ordinal);
            private readonly List<SourceIndexReference> _references = new List<SourceIndexReference>();
            private readonly HashSet<string> _seenReferenceKeys = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<MemberOrigin, string> _memberResolvedReturn = new Dictionary<MemberOrigin, string>();
            private readonly Dictionary<MemberOrigin, HashSet<string>> _memberSymbolRefs = new Dictionary<MemberOrigin, HashSet<string>>();
            private readonly Dictionary<string, List<string>> _fileTypeKeys = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            private readonly Dictionary<string, int> _fileMemberCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            private long _resolvedRefs, _unresolvedRefs, _crossFileRefs;
            private int _diagnosticCount;
            private long _totalBytes;
            private bool _truncated;

            public Builder(IList<SourceTrackedEntry> entries, int revision, IList<SourceIndexChange> changeLog,
                int totalChanges, IList<string> extraLimitations)
            {
                _entries = entries ?? new List<SourceTrackedEntry>();
                _revision = revision;
                _changeLog = changeLog ?? new List<SourceIndexChange>();
                _totalChanges = totalChanges;
                _extraLimitations = extraLimitations ?? new List<string>();
            }

            private sealed class TypePart
            {
                public SourceTrackedEntry File;
                public SourceTypeDecl Decl;
            }

            private sealed class MemberOrigin
            {
                public AggType Owner;
                public SourceTrackedEntry File;
                public SourceTypeDecl Decl;
                public SourceMemberDecl Member;
            }

            private sealed class AggType
            {
                public string Key = "", FullName = "", Name = "", Namespace = "", Kind = "class", DeclaringType = "";
                public string BaseList = "", BaseClassKey = "";
                public int Arity, Line = int.MaxValue, EndLine;
                public bool Partial, IsStatic, IsAbstract, IsSealed, IsPublic, IsPrivate, IsProtected, IsInternal;
                public bool IsReadonly, IsNew, DirectUnityBehaviour, IsUnityBehaviour;
                public readonly List<TypePart> Parts = new List<TypePart>();
                public readonly List<MemberOrigin> Members = new List<MemberOrigin>();
                public readonly HashSet<string> Attributes = new HashSet<string>(StringComparer.Ordinal);
                public readonly List<string> RawBaseOrder = new List<string>();
                public readonly List<string> InterfaceKeys = new List<string>();
                public readonly HashSet<string> ResolvedBases = new HashSet<string>(StringComparer.Ordinal);
                public readonly List<string> Lifecycle = new List<string>();
                public readonly HashSet<string> DependsOn = new HashSet<string>(StringComparer.Ordinal);
                public readonly HashSet<string> ReferencedBy = new HashSet<string>(StringComparer.Ordinal);
                public readonly HashSet<string> Files = new HashSet<string>(StringComparer.Ordinal);
            }

            public SourceIndexReport Run()
            {
                AggregateTypes();
                ResolveBases();
                PropagateUnityBehaviours();
                ResolveMemberReturnTypes();
                ResolveAllMemberReferences();
                return BuildReport();
            }

            private static string NormalizeKind(SourceTypeDecl decl)
            {
                if(decl.Kind == "record" && decl.IsRecordStruct) return "record-struct";
                return decl.Kind;
            }

            private void AggregateTypes()
            {
                foreach(var entry in _entries.OrderBy(e => e.Path, StringComparer.Ordinal))
                {
                    if(entry == null || entry.Parse == null) continue;
                    _totalBytes += entry.Bytes;
                    _diagnosticCount += entry.Parse.Diagnostics != null ? entry.Parse.Diagnostics.Count : 0;
                    if(entry.Parse.ParseTruncated) _truncated = true;
                    _fileTypeKeys[entry.Path] = new List<string>();
                    _fileMemberCounts[entry.Path] = 0;
                    foreach(var decl in entry.Parse.Types)
                    {
                        if(_aggs.Count >= TutorSourceIndex.MaxTypes && !_typesByKey.ContainsKey(decl.Key))
                        {
                            _truncated = true;
                            continue;
                        }
                        string key = string.IsNullOrEmpty(decl.Key) ? decl.FullName + "`" + decl.Arity : decl.Key;
                        AggType agg;
                        if(!_typesByKey.TryGetValue(key, out agg))
                        {
                            agg = new AggType {
                                Key = key, FullName = decl.FullName, Name = decl.Name, Namespace = decl.Namespace ?? "",
                                Kind = NormalizeKind(decl), DeclaringType = decl.DeclaringTypeFullName ?? "",
                                Arity = decl.Arity
                            };
                            _aggs.Add(agg);
                            _typesByKey[key] = agg;
                            List<AggType> simpleList;
                            if(!_bySimpleName.TryGetValue(decl.Name, out simpleList))
                            {
                                simpleList = new List<AggType>();
                                _bySimpleName[decl.Name] = simpleList;
                            }
                            simpleList.Add(agg);
                        }
                        agg.Partial |= decl.IsPartial;
                        agg.IsStatic |= decl.IsStatic;
                        agg.IsAbstract |= decl.IsAbstract;
                        agg.IsSealed |= decl.IsSealed;
                        agg.IsPublic |= decl.IsPublic;
                        agg.IsPrivate |= decl.IsPrivate;
                        agg.IsProtected |= decl.IsProtected;
                        agg.IsInternal |= decl.IsInternal;
                        agg.IsReadonly |= decl.IsReadonly;
                        agg.IsNew |= decl.IsNew;
                        agg.Line = Math.Min(agg.Line, decl.Line);
                        agg.EndLine = Math.Max(agg.EndLine, decl.EndLine);
                        agg.Files.Add(entry.Path);
                        foreach(var a in decl.Attributes) agg.Attributes.Add(a);
                        agg.Parts.Add(new TypePart { File = entry, Decl = decl });

                        List<string> keys;
                        if(!_fileTypeKeys.TryGetValue(entry.Path, out keys))
                        {
                            keys = new List<string>();
                            _fileTypeKeys[entry.Path] = keys;
                        }
                        if(!keys.Contains(key)) keys.Add(key);

                        foreach(var member in decl.Members)
                        {
                            if(agg.Members.Count >= TutorSourceIndex.MaxMembersPerType)
                            {
                                _truncated = true;
                                continue;
                            }
                            agg.Members.Add(new MemberOrigin { Owner = agg, File = entry, Decl = decl, Member = member });
                            _fileMemberCounts[entry.Path] = _fileMemberCounts[entry.Path] + 1;
                        }
                    }
                }
            }

            private static bool LooksLikeInterfaceName(string name)
            {
                return !string.IsNullOrEmpty(name) && name.Length >= 2 && name[0] == 'I' && char.IsUpper(name[1]);
            }

            private void ResolveBases()
            {
                foreach(var agg in _aggs)
                {
                    bool classBaseChosen = agg.Kind == "interface" || agg.Kind == "struct" ||
                        agg.Kind == "record-struct" || agg.Kind == "enum" || agg.Kind == "delegate";
                    foreach(var part in agg.Parts)
                    {
                        foreach(var baseRef in part.Decl.Bases)
                        {
                            if(baseRef == null) continue;
                            string raw = string.IsNullOrEmpty(baseRef.Raw) ? baseRef.Name : baseRef.Raw;
                            if(!string.IsNullOrEmpty(raw) && !agg.RawBaseOrder.Contains(raw))
                                agg.RawBaseOrder.Add(raw);
                            var res = ResolveType(baseRef, part.File, agg.Namespace, agg.FullName, 0);
                            bool isInterface = agg.Kind == "interface" || agg.Kind == "struct" ||
                                agg.Kind == "record-struct" || classBaseChosen;
                            if(!isInterface)
                            {
                                bool resolvedInterface = res.Resolved && !res.Builtin &&
                                    _typesByKey.TryGetValue(res.Key, out var target) && target.Kind == "interface";
                                if(resolvedInterface || (!res.Resolved && LooksLikeInterfaceName(baseRef.SimpleName)))
                                    isInterface = true;
                                else
                                {
                                    classBaseChosen = true;
                                    if(res.Resolved && !res.Builtin)
                                    {
                                        agg.BaseClassKey = res.Key;
                                        agg.ResolvedBases.Add(res.Key);
                                    }
                                    if(UnityBehaviourBaseNames.Contains(baseRef.SimpleName))
                                        agg.DirectUnityBehaviour = true;
                                }
                            }
                            if(isInterface && res.Resolved && !res.Builtin)
                            {
                                if(!agg.InterfaceKeys.Contains(res.Key)) agg.InterfaceKeys.Add(res.Key);
                                agg.ResolvedBases.Add(res.Key);
                            }
                        }
                    }
                    agg.BaseList = string.Join(", ", agg.RawBaseOrder);
                }
            }

            private AggType BaseClassOf(AggType agg)
            {
                if(agg == null || string.IsNullOrEmpty(agg.BaseClassKey)) return null;
                AggType parent;
                return _typesByKey.TryGetValue(agg.BaseClassKey, out parent) ? parent : null;
            }

            private void PropagateUnityBehaviours()
            {
                foreach(var agg in _aggs) agg.IsUnityBehaviour = agg.DirectUnityBehaviour;
                bool changed = true;
                int guard = 0;
                while(changed && guard++ <= _aggs.Count)
                {
                    changed = false;
                    foreach(var agg in _aggs)
                    {
                        if(agg.IsUnityBehaviour) continue;
                        var parent = BaseClassOf(agg);
                        if(parent != null && parent.IsUnityBehaviour)
                        {
                            agg.IsUnityBehaviour = true;
                            changed = true;
                        }
                    }
                }
            }

            private void ResolveMemberReturnTypes()
            {
                foreach(var agg in _aggs)
                {
                    foreach(var origin in agg.Members)
                    {
                        string key = "";
                        if(origin.Member.Kind == "enum-member") key = agg.Key;
                        else if(origin.Member.ReturnType != null)
                        {
                            var res = ResolveType(origin.Member.ReturnType, origin.File, agg.Namespace, agg.FullName, 0);
                            key = res.Resolved ? res.Key : "";
                        }
                        _memberResolvedReturn[origin] = key;
                    }
                }
            }

            private TypeResolution ResolveType(SourceTypeRef typeRef, SourceTrackedEntry entry, string ns,
                string ownerFullName, int depth)
            {
                if(typeRef == null || depth > 8) return new TypeResolution("", "", false);
                string name = typeRef.Name ?? "";
                if(name.Length == 0) return new TypeResolution("", "", false);
                if(!name.Contains(".") && BuiltinTypes.Contains(name))
                    return new TypeResolution("builtin:" + name, "builtin", true);

                int dot = name.IndexOf('.');
                string first = dot >= 0 ? name.Substring(0, dot) : name;
                foreach(var u in entry.Parse.Usings)
                {
                    if(u.Kind != "alias" || u.Alias != first || u.Type == null) continue;
                    string full = u.Type.Name;
                    int arity = u.Type.Arity;
                    if(dot >= 0)
                    {
                        full += name.Substring(dot);
                        arity = typeRef.Arity;
                    }
                    if(!string.IsNullOrEmpty(full) && full != name)
                    {
                        var aliasRes = ResolveTypeByName(full, arity, entry, ns, ownerFullName, depth + 1);
                        if(aliasRes.Resolved) return aliasRes;
                    }
                }
                return ResolveTypeByName(name, typeRef.Arity, entry, ns, ownerFullName, depth);
            }

            private TypeResolution ResolveTypeByName(string name, int arity, SourceTrackedEntry entry, string ns,
                string ownerFullName, int depth)
            {
                if(depth > 8 || string.IsNullOrEmpty(name)) return new TypeResolution("", "", false);
                if(!name.Contains(".") && BuiltinTypes.Contains(name))
                    return new TypeResolution("builtin:" + name, "builtin", true);

                foreach(var prefix in ScopePrefixes(ns, ownerFullName))
                {
                    AggType hit;
                    if(TryKey(prefix + "." + name, arity, out hit))
                        return new TypeResolution(hit.Key, "resolved", false);
                }
                {
                    AggType hit;
                    if(TryKey(name, arity, out hit))
                        return new TypeResolution(hit.Key, "resolved", false);
                }
                if(entry != null && entry.Parse != null)
                {
                    foreach(var u in entry.Parse.Usings)
                    {
                        if(u.Kind != "namespace" || string.IsNullOrEmpty(u.Namespace)) continue;
                        AggType hit;
                        if(TryKey(u.Namespace + "." + name, arity, out hit))
                            return new TypeResolution(hit.Key, "resolved", false);
                    }
                }
                if(!name.Contains("."))
                {
                    List<AggType> candidates;
                    if(_bySimpleName.TryGetValue(name, out candidates))
                    {
                        AggType only = null;
                        int matches = 0;
                        foreach(var candidate in candidates)
                        {
                            if(candidate.Arity != arity) continue;
                            only = candidate;
                            matches++;
                        }
                        if(matches == 1) return new TypeResolution(only.Key, "inferred", false);
                    }
                }
                return new TypeResolution("", "", false);
            }

            private static IEnumerable<string> ScopePrefixes(string ns, string ownerFullName)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if(!string.IsNullOrEmpty(ownerFullName))
                {
                    string current = ownerFullName;
                    while(!string.IsNullOrEmpty(current))
                    {
                        if(seen.Add(current)) yield return current;
                        int dot = current.LastIndexOf('.');
                        if(dot <= 0) break;
                        current = current.Substring(0, dot);
                    }
                }
                if(!string.IsNullOrEmpty(ns))
                {
                    string current = ns;
                    while(!string.IsNullOrEmpty(current))
                    {
                        if(seen.Add(current)) yield return current;
                        int dot = current.LastIndexOf('.');
                        if(dot <= 0) break;
                        current = current.Substring(0, dot);
                    }
                }
            }

            private bool TryKey(string fullName, int arity, out AggType agg)
            {
                if(string.IsNullOrEmpty(fullName)) { agg = null; return false; }
                return _typesByKey.TryGetValue(fullName + "`" + arity, out agg);
            }

            private List<AggType> LookupChain(AggType start)
            {
                var chain = new List<AggType>();
                var visited = new HashSet<string>(StringComparer.Ordinal);
                AggType current = start;
                while(current != null && visited.Add(current.Key))
                {
                    chain.Add(current);
                    current = BaseClassOf(current);
                }
                var queue = new Queue<AggType>();
                for(int i = 0; i < chain.Count; i++)
                {
                    foreach(var ik in chain[i].InterfaceKeys)
                    {
                        AggType it;
                        if(_typesByKey.TryGetValue(ik, out it) && visited.Add(it.Key)) queue.Enqueue(it);
                    }
                }
                while(queue.Count > 0)
                {
                    var it = queue.Dequeue();
                    chain.Add(it);
                    foreach(var ik in it.InterfaceKeys)
                    {
                        AggType parent;
                        if(_typesByKey.TryGetValue(ik, out parent) && visited.Add(parent.Key)) queue.Enqueue(parent);
                    }
                }
                return chain;
            }

            private static bool ParameterCountMatches(SourceMemberDecl member, int arity)
            {
                if(member.Parameters.Count == 0) return arity == 0;
                int max = 0, min = 0;
                bool hasParams = false;
                foreach(var p in member.Parameters)
                {
                    max++;
                    if(p.HasDefault) continue;
                    if(!string.IsNullOrEmpty(p.Modifier) && p.Modifier.IndexOf("params", StringComparison.Ordinal) >= 0)
                    {
                        hasParams = true;
                        continue;
                    }
                    min++;
                }
                if(arity < min) return false;
                return hasParams || arity <= max;
            }

            private MemberOrigin FindMember(AggType start, string name, bool call, int arity)
            {
                if(start == null || string.IsNullOrEmpty(name)) return null;
                foreach(var type in LookupChain(start))
                {
                    MemberOrigin fallback = null;
                    foreach(var origin in type.Members)
                    {
                        var m = origin.Member;
                        if(m.Name != name) continue;
                        if(fallback == null) fallback = origin;
                        if(call)
                        {
                            bool callable = m.Kind == "method" || m.Kind == "delegate" || m.Kind == "operator" ||
                                m.Kind == "constructor";
                            if(callable && ParameterCountMatches(m, arity)) return origin;
                        }
                        else
                        {
                            bool data = m.Kind != "method" && m.Kind != "constructor" && m.Kind != "operator" &&
                                m.Kind != "indexer" && m.Kind != "delegate";
                            if(data) return origin;
                        }
                    }
                    if(fallback != null) return fallback;
                }
                return null;
            }

            private AggType MemberReturnAgg(MemberOrigin member)
            {
                if(member == null) return null;
                string key;
                if(!_memberResolvedReturn.TryGetValue(member, out key) || string.IsNullOrEmpty(key)) return null;
                AggType agg;
                return _typesByKey.TryGetValue(key, out agg) ? agg : null;
            }
        }
    }
}
