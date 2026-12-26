using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TutorStudy
{
    internal static partial class TutorSourceIndexBuilder
    {
        internal sealed partial class Builder
        {
            private const int MaxSymbolReferences = 64;
            private const int MaxParameterTypes = 32;

            private static int Clamp(long value)
            {
                return value > int.MaxValue ? int.MaxValue : (int)Math.Max(0, value);
            }

            private void ResolveAllMemberReferences()
            {
                ResolveBaseReferences();
                foreach(var agg in _aggs)
                    foreach(var origin in agg.Members)
                        ResolveDeclarationReferences(agg, origin);
                foreach(var agg in _aggs)
                    foreach(var origin in agg.Members)
                        foreach(var candidate in origin.Member.Candidates)
                            ResolveCandidate(agg, origin, candidate);
            }

            private void ResolveBaseReferences()
            {
                foreach(var agg in _aggs)
                {
                    foreach(var part in agg.Parts)
                    {
                        foreach(var baseRef in part.Decl.Bases)
                        {
                            if(baseRef == null) continue;
                            var res = ResolveType(baseRef, part.File, agg.Namespace, agg.FullName, 0);
                            if(res.Builtin) continue;
                            string raw = string.IsNullOrEmpty(baseRef.Raw) ? baseRef.Name : baseRef.Raw;
                            AggType target;
                            if(res.Resolved && _typesByKey.TryGetValue(res.Key, out target))
                            {
                                string kind = target.Key == agg.BaseClassKey ? "base" : "interface";
                                AddResolvedTypeReference(agg, null, part.File.Path, target, kind, baseRef.Line, res.Confidence, raw, false);
                            }
                            else
                            {
                                AddUnresolvedReference(agg, null, part.File.Path, raw, "base", baseRef.Line);
                            }
                        }
                    }
                }
            }

            private void ResolveDeclarationReferences(AggType owner, MemberOrigin origin)
            {
                foreach(var use in origin.Member.TypeRefs)
                {
                    if(use == null || use.Type == null) continue;
                    string raw = string.IsNullOrEmpty(use.Type.Raw) ? use.Type.Name : use.Type.Raw;
                    var res = ResolveType(use.Type, origin.File, owner.Namespace, owner.FullName, 0);
                    if(res.Builtin) continue;
                    AggType target;
                    if(res.Resolved && _typesByKey.TryGetValue(res.Key, out target))
                        AddResolvedTypeReference(owner, origin, null, target, use.Kind, use.Line, res.Confidence, raw, true);
                    else
                        AddUnresolvedReference(owner, origin, null, raw, use.Kind, use.Line);
                }
            }

            private void ResolveCandidate(AggType owner, MemberOrigin origin, SourceCandidateUse candidate)
            {
                if(candidate == null || candidate.Parts == null || candidate.Parts.Length == 0) return;
                string[] parts = candidate.Parts;
                if(parts.Length >= 2 && (parts[0] == "this" || parts[0] == "base"))
                {
                    if(parts[0] == "this")
                    {
                        ResolveDottedChain(owner, origin, owner, parts, 1, candidate.Call, candidate.Arity, candidate.Line, "resolved");
                    }
                    else
                    {
                        var baseType = BaseClassOf(owner);
                        if(baseType == null) AddUnresolvedChain(owner, origin, parts, 0, candidate.Line);
                        else ResolveDottedChain(owner, origin, baseType, parts, 1, candidate.Call, candidate.Arity, candidate.Line, "resolved");
                    }
                    return;
                }
                string first = parts[0];
                SourceTypeRef localType;
                if(origin.Member.Locals.TryGetValue(first, out localType))
                {
                    if(parts.Length == 1) return;
                    var localRes = ResolveType(localType, origin.File, owner.Namespace, owner.FullName, 0);
                    AggType localAgg = null;
                    if(localRes.Resolved && !localRes.Builtin) _typesByKey.TryGetValue(localRes.Key, out localAgg);
                    if(localAgg == null)
                    {
                        AddUnresolvedChain(owner, origin, parts, 0, candidate.Line);
                        return;
                    }
                    ResolveDottedChain(owner, origin, localAgg, parts, 1, candidate.Call, candidate.Arity, candidate.Line, localRes.Confidence);
                    return;
                }
                SourceTypeRef paramType = FindParameterType(origin.Member, first);
                if(paramType != null)
                {
                    if(parts.Length == 1) return;
                    var paramRes = ResolveType(paramType, origin.File, owner.Namespace, owner.FullName, 0);
                    AggType paramAgg = null;
                    if(paramRes.Resolved && !paramRes.Builtin) _typesByKey.TryGetValue(paramRes.Key, out paramAgg);
                    if(paramAgg == null)
                    {
                        AddUnresolvedChain(owner, origin, parts, 0, candidate.Line);
                        return;
                    }
                    ResolveDottedChain(owner, origin, paramAgg, parts, 1, candidate.Call, candidate.Arity, candidate.Line, paramRes.Confidence);
                    return;
                }
                if(parts.Length == 1 && IsParameterName(origin.Member, first)) return;

                var ownMember = FindMember(owner, first, candidate.Call, candidate.Arity);
                if(ownMember != null)
                {
                    string kind = ownMember.Member.Kind == "event" ? "event" : (candidate.Call ? "call" : "member");
                    AddMemberReference(owner, origin, ownMember, kind, candidate.Line, "resolved");
                    if(parts.Length == 1) return;
                    if(ownMember.Member.Kind == "event" && parts.Length == 2 && parts[1] == "Invoke") return;
                    var next = MemberReturnAgg(ownMember);
                    if(next == null)
                    {
                        AddUnresolvedChain(owner, origin, parts, 1, candidate.Line);
                        return;
                    }
                    ResolveDottedChain(owner, origin, next, parts, 1, candidate.Call, candidate.Arity, candidate.Line, "resolved");
                    return;
                }

                int maxPrefix = Math.Min(parts.Length, 4);
                for(int k = maxPrefix; k >= 1; k--)
                {
                    string typeName = string.Join(".", parts, 0, k);
                    int arity = k == 1 ? candidate.Arity : 0;
                    var resolved = ResolveTypeByName(typeName, arity, origin.File, owner.Namespace, owner.FullName, 0);
                    AggType targetType;
                    if(resolved.Resolved && !resolved.Builtin && _typesByKey.TryGetValue(resolved.Key, out targetType))
                    {
                        AddResolvedTypeReference(owner, origin, null, targetType, "type", candidate.Line, resolved.Confidence, typeName, true);
                        if(k == parts.Length) return;
                        ResolveDottedChain(owner, origin, targetType, parts, k, candidate.Call, candidate.Arity, candidate.Line, resolved.Confidence);
                        return;
                    }
                }
                AddUnresolvedChain(owner, origin, parts, 0, candidate.Line);
            }

            private void ResolveDottedChain(AggType owner, MemberOrigin origin, AggType startType, string[] parts,
                int startIndex, bool call, int arity, int line, string confidence)
            {
                AggType current = startType;
                string chainConfidence = confidence == "inferred" ? "inferred" : "resolved";
                for(int idx = startIndex; idx < parts.Length; idx++)
                {
                    string name = parts[idx];
                    bool last = idx == parts.Length - 1;
                    bool isCall = last && call;
                    int argCount = last ? arity : 0;
                    var member = FindMember(current, name, isCall, argCount);
                    if(member != null)
                    {
                        string kind = member.Member.Kind == "event" ? "event" : (isCall ? "call" : "member");
                        AddMemberReference(owner, origin, member, kind, line, chainConfidence);
                        if(member.Member.Kind == "event" && idx + 1 < parts.Length && parts[idx + 1] == "Invoke") return;
                        if(last) return;
                        var next = MemberReturnAgg(member);
                        if(next == null)
                        {
                            AddUnresolvedChain(owner, origin, parts, idx + 1, line);
                            return;
                        }
                        current = next;
                        chainConfidence = "resolved";
                        continue;
                    }
                    string nestedName = current.FullName + "." + name;
                    var nestedRes = ResolveTypeByName(nestedName, argCount, origin.File, owner.Namespace, owner.FullName, 0);
                    AggType nested;
                    if(nestedRes.Resolved && !nestedRes.Builtin && _typesByKey.TryGetValue(nestedRes.Key, out nested))
                    {
                        AddResolvedTypeReference(owner, origin, null, nested, "type", line, nestedRes.Confidence, nestedName, true);
                        current = nested;
                        chainConfidence = nestedRes.Confidence;
                        if(last) return;
                        continue;
                    }
                    AddUnresolvedChain(owner, origin, parts, idx, line);
                    return;
                }
            }

            private static SourceTypeRef FindParameterType(SourceMemberDecl member, string name)
            {
                foreach(var p in member.Parameters)
                    if(p.Name == name) return p.Type;
                return null;
            }

            private static bool IsParameterName(SourceMemberDecl member, string name)
            {
                foreach(var p in member.Parameters) if(p.Name == name) return true;
                return false;
            }

            private static string FileOf(MemberOrigin origin, string explicitFile)
            {
                if(!string.IsNullOrEmpty(explicitFile)) return explicitFile;
                return origin != null && origin.File != null ? origin.File.Path : "";
            }

            private void AddResolvedTypeReference(AggType fromAgg, MemberOrigin origin, string explicitFile, AggType target,
                string kind, int line, string confidence, string targetRaw, bool recordSymbol)
            {
                if(fromAgg == null || target == null) return;
                string file = FileOf(origin, explicitFile);
                bool crossFile = !string.IsNullOrEmpty(file) && !target.Files.Contains(file);
                AddReference(fromAgg, origin, file, target, null, target.FullName, kind, line,
                    string.IsNullOrEmpty(confidence) ? "resolved" : confidence, true, crossFile);
                if(recordSymbol) AddMemberSymbolReference(origin, target.FullName);
            }

            private void AddMemberReference(AggType fromAgg, MemberOrigin origin, MemberOrigin targetMember,
                string kind, int line, string confidence)
            {
                if(fromAgg == null || targetMember == null || targetMember.Owner == null) return;
                string target = targetMember.Owner.FullName + "." + targetMember.Member.Name;
                bool crossFile = origin != null && targetMember.File != null && origin.File != null &&
                    origin.File.Path != targetMember.File.Path;
                AddReference(fromAgg, origin, FileOf(origin, null), targetMember.Owner, targetMember, target, kind,
                    line, string.IsNullOrEmpty(confidence) ? "resolved" : confidence, true, crossFile);
                AddMemberSymbolReference(origin, target);
            }

            private void AddUnresolvedReference(AggType fromAgg, MemberOrigin origin, string explicitFile, string target,
                string kind, int line)
            {
                if(fromAgg == null) return;
                AddReference(fromAgg, origin, FileOf(origin, explicitFile), null, null, target ?? "", kind, line,
                    "unresolved", false, false);
            }

            private void AddUnresolvedChain(AggType fromAgg, MemberOrigin origin, string[] parts, int startIndex, int line)
            {
                if(parts == null || startIndex < 0 || startIndex >= parts.Length) return;
                string target = string.Join(".", parts, startIndex, parts.Length - startIndex);
                AddUnresolvedReference(fromAgg, origin, null, target, "unresolved", line);
            }

            private void AddMemberSymbolReference(MemberOrigin origin, string target)
            {
                if(origin == null || string.IsNullOrEmpty(target)) return;
                HashSet<string> set;
                if(!_memberSymbolRefs.TryGetValue(origin, out set))
                {
                    set = new HashSet<string>(StringComparer.Ordinal);
                    _memberSymbolRefs[origin] = set;
                }
                if(set.Count < MaxSymbolReferences) set.Add(target);
            }

            private void AddReference(AggType fromAgg, MemberOrigin origin, string file, AggType toAgg,
                MemberOrigin toMemberOrigin, string target, string kind, int line, string confidence,
                bool resolved, bool crossFile)
            {
                if(fromAgg == null) return;
                string fromType = fromAgg.FullName;
                string fromMember = origin != null ? origin.Member.Name : "";
                string toType = toAgg != null ? toAgg.FullName : "";
                string toMember = toMemberOrigin != null ? toMemberOrigin.Member.Name : "";
                string key = fromType + "|" + fromMember + "|" + file + "|" + line + "|" + kind + "|" + toType + "|" +
                    toMember + "|" + (target ?? "") + "|" + (resolved ? "1" : "0");
                if(!_seenReferenceKeys.Add(key)) return;
                if(resolved) _resolvedRefs++;
                else _unresolvedRefs++;
                if(resolved && crossFile) _crossFileRefs++;
                if(resolved && toAgg != null && toAgg.Key != fromAgg.Key)
                {
                    fromAgg.DependsOn.Add(toAgg.Key);
                    toAgg.ReferencedBy.Add(fromAgg.Key);
                }
                if(_references.Count >= TutorSourceIndex.MaxReferences * 8)
                {
                    _truncated = true;
                    return;
                }
                _references.Add(new SourceIndexReference {
                    fromType = fromType, fromMember = fromMember, file = file ?? "",
                    toType = toType, toMember = toMember, target = target ?? "", kind = kind ?? "",
                    confidence = confidence ?? "", line = line, resolved = resolved, crossFile = crossFile
                });
            }

            private void ComputeLifecycle()
            {
                foreach(var agg in _aggs)
                {
                    agg.Lifecycle.Clear();
                    foreach(var origin in agg.Members)
                    {
                        if(!IsLifecycleHook(origin)) continue;
                        string name = origin.Member.Name;
                        if(!agg.Lifecycle.Contains(name)) agg.Lifecycle.Add(name);
                    }
                    agg.Lifecycle.Sort((a, b) => {
                        int ai, bi;
                        if(!LifecycleOrder.TryGetValue(a, out ai)) ai = int.MaxValue;
                        if(!LifecycleOrder.TryGetValue(b, out bi)) bi = int.MaxValue;
                        int cmp = ai.CompareTo(bi);
                        return cmp != 0 ? cmp : string.CompareOrdinal(a, b);
                    });
                }
            }

            private static bool IsLifecycleHook(MemberOrigin origin)
            {
                var m = origin.Member;
                if(m.Kind != "method" || m.IsStatic) return false;
                if(m.Parameters.Count > 1) return false;
                return LifecycleOrder.ContainsKey(m.Name);
            }

            private static bool IsSerializedField(MemberOrigin origin)
            {
                var m = origin.Member;
                if(m.Kind != "field") return false;
                if(m.IsStatic || m.IsConst || m.IsReadonly) return false;
                if(m.Attributes.Contains("NonSerialized")) return false;
                if(m.Attributes.Contains("SerializeField") || m.Attributes.Contains("SerializeReference")) return true;
                return m.IsPublic;
            }

            private string DisplayResolvedType(string key)
            {
                if(string.IsNullOrEmpty(key)) return "";
                if(key.StartsWith("builtin:", StringComparison.Ordinal)) return key.Substring(8);
                AggType agg;
                return _typesByKey.TryGetValue(key, out agg) ? agg.FullName : key;
            }

            private SourceIndexSymbol BuildSymbol(AggType agg, MemberOrigin origin)
            {
                var m = origin.Member;
                string resolvedReturn = "";
                string returnKey;
                if(_memberResolvedReturn.TryGetValue(origin, out returnKey)) resolvedReturn = DisplayResolvedType(returnKey);
                var parameterTypes = new List<string>();
                var resolvedParameters = new List<string>();
                foreach(var p in m.Parameters)
                {
                    if(parameterTypes.Count >= MaxParameterTypes) break;
                    parameterTypes.Add(p.Type != null ? p.Type.Raw : "");
                    if(p.Type == null) { resolvedParameters.Add(""); continue; }
                    var res = ResolveType(p.Type, origin.File, agg.Namespace, agg.FullName, 0);
                    resolvedParameters.Add(res.Resolved ? DisplayResolvedType(res.Key) : "");
                }
                var refs = new List<string>();
                HashSet<string> refSet;
                if(_memberSymbolRefs.TryGetValue(origin, out refSet))
                {
                    refs.AddRange(refSet);
                    refs.Sort(StringComparer.Ordinal);
                    if(refs.Count > MaxSymbolReferences) refs.RemoveRange(MaxSymbolReferences, refs.Count - MaxSymbolReferences);
                }
                bool serialized = IsSerializedField(origin);
                bool lifecycle = IsLifecycleHook(origin);
                return new SourceIndexSymbol {
                    owner = agg.FullName, ownerKind = agg.Kind, name = m.Name, kind = m.Kind, signature = m.Signature ?? "",
                    returnType = m.ReturnTypeRaw ?? "", resolvedReturnType = resolvedReturn,
                    modifiers = m.Modifiers.ToArray(), attributes = m.Attributes.ToArray(),
                    typeParameters = m.TypeParameters.ToArray(), parameterTypes = parameterTypes.ToArray(),
                    resolvedParameterTypes = resolvedParameters.ToArray(), references = refs.ToArray(),
                    line = m.Line, endLine = m.EndLine, genericArity = m.GenericArity, parameterCount = m.Parameters.Count,
                    isStatic = m.IsStatic, isPublic = m.IsPublic, isPrivate = m.IsPrivate, isProtected = m.IsProtected,
                    isInternal = m.IsInternal, isReadonly = m.IsReadonly, isConst = m.IsConst, isAsync = m.IsAsync,
                    isVirtual = m.IsVirtual, isOverride = m.IsOverride, isAbstract = m.IsAbstract, isPartial = m.IsPartial,
                    isNew = m.IsNew, isSealed = m.IsSealed, isUnsafe = m.IsUnsafe, isExtern = m.IsExtern,
                    hasInitializer = m.HasInitializer, isSerializedField = serialized, isEvent = m.Kind == "event",
                    isLifecycleHook = lifecycle
                };
            }

            private SourceIndexType BuildType(AggType agg, out int methodCount, out int fieldCount, out int propertyCount,
                out int eventCount, out int serializedCount)
            {
                methodCount = fieldCount = propertyCount = eventCount = serializedCount = 0;
                foreach(var origin in agg.Members)
                {
                    string kind = origin.Member.Kind;
                    if(kind == "method" || kind == "constructor" || kind == "operator" || kind == "indexer" || kind == "delegate")
                        methodCount++;
                    if(kind == "field") fieldCount++;
                    if(kind == "property" || kind == "indexer") propertyCount++;
                    if(kind == "event") eventCount++;
                    if(IsSerializedField(origin)) serializedCount++;
                }
                var chainNames = new List<string>();
                foreach(var type in LookupChain(agg))
                    if(type.Key != agg.Key) chainNames.Add(type.FullName);
                var interfaces = new List<string>();
                foreach(var key in agg.InterfaceKeys)
                {
                    AggType it;
                    if(_typesByKey.TryGetValue(key, out it)) interfaces.Add(it.FullName);
                }
                var depends = new List<string>();
                foreach(var key in agg.DependsOn)
                {
                    AggType dt;
                    if(_typesByKey.TryGetValue(key, out dt)) depends.Add(dt.FullName);
                }
                depends.Sort(StringComparer.Ordinal);
                var referencedBy = new List<string>();
                foreach(var key in agg.ReferencedBy)
                {
                    AggType st;
                    if(_typesByKey.TryGetValue(key, out st)) referencedBy.Add(st.FullName);
                }
                referencedBy.Sort(StringComparer.Ordinal);
                string baseClass = "";
                var baseAgg = BaseClassOf(agg);
                if(baseAgg != null) baseClass = baseAgg.FullName;
                var resolvedBases = new List<string>();
                foreach(var key in agg.ResolvedBases)
                {
                    AggType bt;
                    if(_typesByKey.TryGetValue(key, out bt)) resolvedBases.Add(bt.FullName);
                }
                resolvedBases.Sort(StringComparer.Ordinal);
                var attrs = new List<string>(agg.Attributes);
                attrs.Sort(StringComparer.Ordinal);
                var files = new List<string>(agg.Files);
                files.Sort(StringComparer.Ordinal);
                var members = new List<SourceIndexSymbol>();
                foreach(var origin in agg.Members) members.Add(BuildSymbol(agg, origin));
                members.Sort((a, b) => {
                    int c = a.line.CompareTo(b.line);
                    if(c != 0) return c;
                    c = string.CompareOrdinal(a.name, b.name);
                    return c != 0 ? c : string.CompareOrdinal(a.kind, b.kind);
                });
                return new SourceIndexType {
                    key = agg.Key, fullName = agg.FullName, name = agg.Name, ns = agg.Namespace, kind = agg.Kind,
                    declaringType = agg.DeclaringType, baseList = agg.BaseList, baseClass = baseClass,
                    baseTypes = agg.RawBaseOrder.ToArray(), resolvedBases = resolvedBases.ToArray(),
                    interfaces = interfaces.ToArray(), baseChain = chainNames.ToArray(), attributes = attrs.ToArray(),
                    lifecycleHooks = agg.Lifecycle.ToArray(), dependsOn = depends.ToArray(), referencedBy = referencedBy.ToArray(),
                    arity = agg.Arity, line = agg.Line == int.MaxValue ? 0 : agg.Line, endLine = agg.EndLine,
                    declarationCount = agg.Parts.Count, memberCount = agg.Members.Count, partial = agg.Partial,
                    isStatic = agg.IsStatic, isAbstract = agg.IsAbstract, isSealed = agg.IsSealed, isPublic = agg.IsPublic,
                    isPrivate = agg.IsPrivate, isProtected = agg.IsProtected, isInternal = agg.IsInternal,
                    isReadonly = agg.IsReadonly, isNew = agg.IsNew, isUnityBehaviour = agg.IsUnityBehaviour,
                    sourceFiles = files.ToArray(), members = members.ToArray()
                };
            }

            private static string[] FormatUsings(List<SourceUsingDirective> usings)
            {
                var list = new List<string>();
                foreach(var u in usings)
                {
                    string text = u.Kind == "alias" ? "alias " + u.Alias + " = " + (u.Type != null ? u.Type.Raw : "")
                        : u.Kind == "static" ? "static " + (u.Type != null ? u.Type.Raw : "") : u.Namespace;
                    if(!string.IsNullOrEmpty(text) && !list.Contains(text) && list.Count < 64) list.Add(text);
                }
                return list.ToArray();
            }

            private SourceIndexReport BuildReport()
            {
                ComputeLifecycle();
                var report = new SourceIndexReport {
                    generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    revision = _revision, totalBytes = Clamp(_totalBytes), diagnosticCount = _diagnosticCount,
                    filesIndexed = _entries.Count, changeCount = _totalChanges, typeCount = _aggs.Count
                };
                var limits = new List<string>(TutorSourceIndex.Limitations);
                foreach(var extra in _extraLimitations)
                    if(!string.IsNullOrEmpty(extra) && !limits.Contains(extra)) limits.Add(extra);

                var files = new List<SourceIndexFile>();
                foreach(var entry in _entries.OrderBy(e => e.Path, StringComparer.Ordinal))
                {
                    if(files.Count >= TutorSourceIndex.MaxReportFiles) { _truncated = true; break; }
                    List<string> keys;
                    if(!_fileTypeKeys.TryGetValue(entry.Path, out keys)) keys = new List<string>();
                    int memberCount;
                    _fileMemberCounts.TryGetValue(entry.Path, out memberCount);
                    files.Add(new SourceIndexFile {
                        path = entry.Path, sha256 = entry.Sha256, bytes = entry.Bytes,
                        lines = entry.Parse != null ? entry.Parse.Lines : entry.Lines,
                        typeCount = keys.Count, memberCount = memberCount,
                        syntaxBalanced = entry.Parse != null && entry.Parse.SyntaxBalanced,
                        unterminated = entry.Parse != null && entry.Parse.Unterminated,
                        lexTruncated = entry.Parse != null && entry.Parse.LexTruncated,
                        parseTruncated = entry.Parse != null && entry.Parse.ParseTruncated,
                        usings = entry.Parse != null ? FormatUsings(entry.Parse.Usings) : new string[0],
                        typeKeys = keys.ToArray(),
                        diagnostics = entry.Parse != null ? entry.Parse.Diagnostics.ToArray() : new string[0]
                    });
                }
                report.files = files.ToArray();

                var ordered = _aggs.OrderBy(a => a.FullName, StringComparer.Ordinal).ThenBy(a => a.Arity)
                    .ThenBy(a => a.Key, StringComparer.Ordinal).ToList();
                var types = new List<SourceIndexType>();
                int totalMembers = 0, methods = 0, fields = 0, properties = 0, events = 0, serialized = 0, lifecycle = 0;
                int emittedMembers = 0;
                foreach(var agg in ordered)
                {
                    int mc, fc, pc, ec, sc;
                    var type = BuildType(agg, out mc, out fc, out pc, out ec, out sc);
                    totalMembers += type.memberCount;
                    methods += mc; fields += fc; properties += pc; events += ec; serialized += sc;
                    lifecycle += type.lifecycleHooks.Length;
                    if(types.Count < TutorSourceIndex.MaxReportTypes)
                    {
                        if(emittedMembers + type.members.Length > TutorSourceIndex.MaxReportMembers)
                        {
                            _truncated = true;
                            int remaining = Math.Max(0, TutorSourceIndex.MaxReportMembers - emittedMembers);
                            if(remaining > 0)
                            {
                                var trimmed = new SourceIndexSymbol[remaining];
                                Array.Copy(type.members, trimmed, remaining);
                                type.members = trimmed;
                                emittedMembers += remaining;
                            }
                            else type.members = new SourceIndexSymbol[0];
                        }
                        else emittedMembers += type.members.Length;
                        types.Add(type);
                    }
                    else _truncated = true;
                }
                report.types = types.ToArray();
                report.memberCount = totalMembers;
                report.symbolCount = report.typeCount + totalMembers;
                report.methodCount = methods;
                report.fieldCount = fields;
                report.propertyCount = properties;
                report.eventCount = events;
                report.serializedFieldCount = serialized;
                report.lifecycleHookCount = lifecycle;

                report.resolvedReferenceCount = Clamp(_resolvedRefs);
                report.unresolvedReferenceCount = Clamp(_unresolvedRefs);
                report.referenceCount = Clamp(_resolvedRefs + _unresolvedRefs);
                report.crossFileReferenceCount = Clamp(_crossFileRefs);

                var sortedRefs = _references
                    .OrderBy(r => r.fromType, StringComparer.Ordinal)
                    .ThenBy(r => r.fromMember, StringComparer.Ordinal)
                    .ThenBy(r => r.file, StringComparer.Ordinal)
                    .ThenBy(r => r.line)
                    .ThenBy(r => r.kind, StringComparer.Ordinal)
                    .ThenBy(r => r.toType, StringComparer.Ordinal)
                    .ThenBy(r => r.toMember, StringComparer.Ordinal)
                    .ThenBy(r => r.target, StringComparer.Ordinal)
                    .ToList();
                if(sortedRefs.Count > TutorSourceIndex.MaxReferences) _truncated = true;
                report.references = sortedRefs.Take(TutorSourceIndex.MaxReferences).ToArray();

                var changes = new List<SourceIndexChange>();
                int start = Math.Max(0, _changeLog.Count - TutorSourceIndex.MaxChangeLog);
                for(int i = start; i < _changeLog.Count; i++) changes.Add(_changeLog[i]);
                report.changes = changes.ToArray();

                if(_truncated)
                {
                    bool hasTrunc = false;
                    foreach(var l in limits) if(l.IndexOf("truncated", StringComparison.OrdinalIgnoreCase) >= 0) hasTrunc = true;
                    if(!hasTrunc) limits.Add("One or more index/report arrays reached their configured bound; counts cover the bounded index, returned arrays may be truncated.");
                }
                report.truncated = _truncated;
                report.limitations = limits.ToArray();
                report.items = BuildItems(report);
                return report;
            }

            internal static string[] BuildItems(SourceIndexReport report)
            {
                var items = new List<string>();
                items.Add("source.schema=" + report.schema + ";mode=" + report.mode + ";revision=" + report.revision +
                    ";files=" + report.filesIndexed + ";types=" + report.typeCount + ";symbols=" + report.symbolCount);
                items.Add("source.backend=" + report.semanticBackend + ";status=" + report.semanticStatus +
                    ";fallback=" + (report.fallback ? "true" : "false") +
                    ";compiler=" + (report.compilerAvailable ? report.compilerVersion : "unavailable") +
                    ";units=" + report.compilerUnitsCompiled + "/" + report.compilerUnitsReused + "/" + report.compilerUnitsFailed +
                    ";filesCovered=" + report.compilerFilesCovered + "/" + report.compilerFilesTotal +
                    ";validated=" + report.compilerValidatedReferenceCount + ";upgraded=" + report.compilerUpgradedReferenceCount +
                    ";external=" + report.compilerExternalReferenceCount + ";conflicts=" + report.compilerConflictCount +
                    ";ambiguous=" + report.compilerAmbiguousReferenceCount + ";unresolved=" + report.compilerUnresolvedReferenceCount);
                items.Add("source.counts=members:" + report.memberCount + ";methods:" + report.methodCount + ";fields:" +
                    report.fieldCount + ";properties:" + report.propertyCount + ";events:" + report.eventCount +
                    ";lifecycle:" + report.lifecycleHookCount + ";serialized:" + report.serializedFieldCount +
                    ";references:" + report.resolvedReferenceCount + ";unresolved:" + report.unresolvedReferenceCount +
                    ";crossFile:" + report.crossFileReferenceCount);
                int typeLimit = Math.Min(report.types.Length, 50);
                for(int i = 0; i < typeLimit && items.Count < TutorSourceIndex.MaxItems - 30; i++)
                {
                    var t = report.types[i];
                    items.Add("source.type[" + i + "]=" + t.kind + " " + t.fullName + ";members=" + t.memberCount +
                        ";bases=" + string.Join(",", t.baseTypes) + ";lifecycle=" + string.Join(",", t.lifecycleHooks) +
                        ";dependsOn=" + string.Join(",", t.dependsOn));
                }
                for(int i = 0; i < report.references.Length && i < 30 && items.Count < TutorSourceIndex.MaxItems - 16; i++)
                {
                    var r = report.references[i];
                    if(!r.resolved) continue;
                    items.Add("source.reference[" + i + "]=" + r.fromType + "." + r.fromMember + "->" + r.toType +
                        (r.toMember.Length > 0 ? "." + r.toMember : "") + " kind=" + r.kind + ";line=" + r.line +
                        ";confidence=" + r.confidence + ";crossFile=" + r.crossFile.ToString().ToLowerInvariant() +
                        ";provenance=" + r.provenance + ";compiler=" + r.compilerStatus);
                }
                for(int i = report.changes.Length - 1; i >= 0 && i >= report.changes.Length - 12 && items.Count < TutorSourceIndex.MaxItems - 4; i--)
                {
                    var c = report.changes[i];
                    items.Add("source.change[" + i + "]=r" + c.revision + " " + c.kind + " " + c.path +
                        ";bytes=" + c.bytesAfter + ";types=" + c.typesAfter + ";balanced=" + c.syntaxBalanced.ToString().ToLowerInvariant());
                }
                for(int i = 0; i < report.limitations.Length && items.Count < TutorSourceIndex.MaxItems; i++)
                    items.Add("source.limitation[" + i + "]=" + report.limitations[i]);
                return items.ToArray();
            }
        }

        internal static string[] BuildItems(SourceIndexReport report)
        {
            return Builder.BuildItems(report);
        }
    }
}
