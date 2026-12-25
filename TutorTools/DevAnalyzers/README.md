# Development-only Unity analyzers

These tools are for Unity Tutor development and diagnostics. They are not part of `TutorTools/package.mjs`, the release tarball, or any end-user dependency.

1. Restore the dev-only analyzer package into the NuGet cache:

   `dotnet restore TutorTools/DevAnalyzers/DevAnalyzers.csproj`

2. This restores `Microsoft.Unity.Analyzers` 1.28.0. The root `Directory.Build.targets` conditionally adds its analyzer only to `TutorStudy.Editor.csproj`, `TutorStudy.Input.Editor.csproj`, and `UnityTutor.EditModeTests.csproj` when `EnableUnityTutorDevAnalyzers` is not `false`. Unity-generated project files are not edited.

3. Root `.editorconfig` restricts analyzer rules to `Assets/Editor/**/*.cs`. All UNT rules except selected correctness/type-safety rules are disabled to avoid warning churn.

4. Run the deterministic baseline check:

   `node TutorTools/check-analyzers.mjs`

   The check builds the three dev projects with `--no-incremental`, parses `UNTxxxx` diagnostics, and compares them with `TutorTools/analyzers-baseline.json`. Use `node TutorTools/check-analyzers.mjs --update-baseline` only after intentionally accepting a change.

Current baseline: 18 existing UNT0008 warnings (12 in `LessonBuilder.cs`, 6 in `Lessons.cs`). No analyzer dependency is required for building or using the released Unity package.
