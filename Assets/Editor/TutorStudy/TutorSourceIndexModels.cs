using System;

namespace TutorStudy
{
    // Portable, source-only semantic index models. These types intentionally
    // depend on System only so the index can be exercised without Unity.
    [Serializable]
    public sealed class SourceIndexFile
    {
        public string path = "", sha256 = "";
        public int bytes, lines, typeCount, memberCount, line;
        public bool syntaxBalanced, unterminated, lexTruncated, parseTruncated;
        public string[] usings = Array.Empty<string>();
        public string[] typeKeys = Array.Empty<string>();
        public string[] diagnostics = Array.Empty<string>();
    }

    [Serializable]
    public sealed class SourceIndexSymbol
    {
        public string owner = "", ownerKind = "", name = "", kind = "", signature = "";
        public string returnType = "", resolvedReturnType = "";
        public string[] modifiers = Array.Empty<string>();
        public string[] attributes = Array.Empty<string>();
        public string[] typeParameters = Array.Empty<string>();
        public string[] parameterTypes = Array.Empty<string>();
        public string[] resolvedParameterTypes = Array.Empty<string>();
        public string[] references = Array.Empty<string>();
        public int line, endLine, genericArity, parameterCount;
        public bool isStatic, isPublic, isPrivate, isProtected, isInternal, isReadonly, isConst, isAsync;
        public bool isVirtual, isOverride, isAbstract, isPartial, isNew, isSealed, isUnsafe, isExtern;
        public bool hasInitializer, isSerializedField, isEvent, isLifecycleHook;
    }

    [Serializable]
    public sealed class SourceIndexType
    {
        public string key = "", fullName = "", name = "", ns = "", kind = "class", declaringType = "";
        public string baseList = "", baseClass = "";
        public string[] baseTypes = Array.Empty<string>();
        public string[] resolvedBases = Array.Empty<string>();
        public string[] interfaces = Array.Empty<string>();
        public string[] baseChain = Array.Empty<string>();
        public string[] attributes = Array.Empty<string>();
        public string[] lifecycleHooks = Array.Empty<string>();
        public string[] dependsOn = Array.Empty<string>();
        public string[] referencedBy = Array.Empty<string>();
        public int arity, line, endLine, declarationCount, memberCount;
        public bool partial, isStatic, isAbstract, isSealed, isPublic, isPrivate, isProtected, isInternal;
        public bool isReadonly, isNew, isUnityBehaviour;
        public string[] sourceFiles = Array.Empty<string>();
        public SourceIndexSymbol[] members = Array.Empty<SourceIndexSymbol>();
        // Compiler overlay fields. They remain empty/false for source-only fallback.
        public bool compilerVerified, compilerUnityBehaviour, compilerUnityBehaviourKnown;
        public string compilerStatus = "not-observed", compilerBaseClass = "";
        public string[] compilerInterfaces = Array.Empty<string>();
    }

    [Serializable]
    public sealed class SourceIndexReference
    {
        public string fromType = "", fromMember = "", file = "";
        public string toType = "", toMember = "", target = "", kind = "", confidence = "";
        public int line;
        public bool resolved, crossFile;
        // Explicit provenance and compiler comparison result. Source-only
        // fallback keeps these at their neutral defaults.
        public string provenance = "source-index", compilerStatus = "not-observed";
        public string compilerTarget = "", compilerKind = "";
        public bool compilerVerified;
    }

    [Serializable]
    public sealed class SourceIndexCompilationUnit
    {
        public string name = "";
        public string[] sourceFiles = Array.Empty<string>();
        public string[] metadataReferences = Array.Empty<string>();
        public string[] preprocessorSymbols = Array.Empty<string>();
    }

    [Serializable]
    public sealed class SourceIndexCompilerContext
    {
        public SourceIndexCompilationUnit[] units = Array.Empty<SourceIndexCompilationUnit>();
        public string roslynDirectory = "";
        public string[] probeDirectories = Array.Empty<string>();
        public bool allowLoadedAssemblies = true;
        public int maxDiagnostics = 24;
        public int maxCompilerOccurrences = 12000;
        public int maxCompilationUnits = 64;
        public int maxMetadataReferences = 512;
    }

    [Serializable]
    public sealed class SourceIndexChange
    {
        public string kind = "", path = "", detail = "";
        public string beforeSha256 = "", afterSha256 = "";
        public int bytesBefore, bytesAfter, typesAfter, revision;
        public bool syntaxBalanced = true;
    }

    [Serializable]
    public sealed class SourceIndexChangeBatch
    {
        public string schema = TutorSourceIndex.ChangesSchema, generatedUtc = "";
        public int revision, trackedFiles, added, modified, removed, changeCount;
        public bool changed, truncated, readErrors;
        public string[] limitations = Array.Empty<string>();
        public SourceIndexChange[] changes = Array.Empty<SourceIndexChange>();
    }

    [Serializable]
    public sealed class SourceIndexReport
    {
        public string schema = TutorSourceIndex.Schema, version = "", generatedUtc = "";
        public string mode = TutorSourceIndex.Mode, filter = "";
        public bool readOnly = true, bounded = true, truncated;
        public int revision, filesIndexed, filesSkipped, skippedLarge, skippedBudget, totalBytes;
        public int filesRehashed, filesStatReused;
        public bool fullContentVerification;
        public int typeCount, symbolCount, memberCount, methodCount, fieldCount, propertyCount;
        public int eventCount, lifecycleHookCount, serializedFieldCount, diagnosticCount;
        public int referenceCount, resolvedReferenceCount, unresolvedReferenceCount, crossFileReferenceCount;
        public int changeCount;
        // Compiler backend provenance and comparison counters.
        public string semanticBackend = "source-only", semanticStatus = "fallback";
        public bool fallback = true, compilerAvailable;
        public string fallbackReason = "No compiler context supplied; using source-only index.", compilerVersion = "", compilerLocation = "";
        public string[] provenance = Array.Empty<string>();
        public int compilerRunCount, compilerUnitsCompiled, compilerUnitsReused, compilerUnitsFailed;
        public int compilerSyntaxTreesParsed, compilerSyntaxTreesReused;
        public int compilerFilesCovered, compilerFilesTotal;
        public int compilerDiagnosticCount, compilerErrorCount, compilerWarningCount, compilerMissingReferenceCount;
        public string[] compilerDiagnostics = Array.Empty<string>();
        public int compilerValidatedReferenceCount, compilerUpgradedReferenceCount, compilerExternalReferenceCount;
        public int compilerConflictCount, compilerAmbiguousReferenceCount, compilerUnresolvedReferenceCount;
        public int compilerTypeVerifiedCount, compilerTypeConflictCount;
        public string[] limitations = Array.Empty<string>();
        public string[] items = Array.Empty<string>();
        public SourceIndexFile[] files = Array.Empty<SourceIndexFile>();
        public SourceIndexType[] types = Array.Empty<SourceIndexType>();
        public SourceIndexReference[] references = Array.Empty<SourceIndexReference>();
        public SourceIndexChange[] changes = Array.Empty<SourceIndexChange>();
    }

    public static class TutorSourceIndex
    {
        public const string Schema = "tutor-source-index-1";
        public const string ChangesSchema = "tutor-source-index-changes-1";
        public const string Mode = "semantic-source-index";

        public const int MaxFiles = 512;
        public const int MaxFileBytes = 512 * 1024;
        public const int MaxTotalBytes = 8 * 1024 * 1024;
        public const int MaxTypes = 2000;
        public const int MaxMembersPerType = 2048;
        public const int MaxReferences = 6000;
        public const int MaxReportFiles = 512;
        public const int MaxReportTypes = 2000;
        public const int MaxReportMembers = 24000;
        public const int MaxChangeLog = 128;
        public const int MaxItems = 180;

        // Canonical Unity message order used for lifecycle summaries. It is an
        // ordering aid, not proof that the engine will invoke a hook.
        public static readonly string[] LifecycleNames = {
            "Awake", "OnEnable", "Start", "FixedUpdate", "Update", "LateUpdate",
            "OnDisable", "OnDestroy", "OnValidate", "Reset", "OnGUI",
            "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D",
            "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit", "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D",
            "OnApplicationQuit", "OnBecameVisible", "OnBecameInvisible"
        };

        public static readonly string[] Limitations = {
            "Source-only name resolution: engine, package and BCL members are external and are not resolved without compiler/assembly evidence.",
            "The index parses the current working tree directly and never waits for compilation, but it does not prove compilation, serialization or runtime behavior.",
            "Source snapshots read saved working-tree files directly; unsaved Editor buffers are not visible and a compiler-validated report does not imply Unity's own last compilation succeeded.",
            "Metadata-unchanged files (same path, length and last-write time) reuse parsed content between periodic full content-verification refreshes; filesRehashed, filesStatReused and fullContentVerification expose the most recent refresh path.",
            "Preprocessor directives are skipped and both conditional branches are indexed as ordinary source; disabled branches can produce extra symbols.",
            "Lifecycle ordering is canonical Unity message order, not execution evidence; static hooks and overloads with more than one parameter are excluded from lifecycle summaries.",
            "Partial declarations are merged by full type name and arity; per-file, per-type, token and report caps mark the report truncated when reached."
        };
    }
}
