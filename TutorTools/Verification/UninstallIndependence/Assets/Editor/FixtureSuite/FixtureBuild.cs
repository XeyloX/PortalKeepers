using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace IndependenceFixtureEditor
{
    [Serializable]
    public sealed class BuildOutcome
    {
        public string schema = "tutor-uninstall-build-1";
        public string status = "failed";
        public string unityVersion = "";
        public string scenePath = FixtureGateSetup.ScenePath;
        public string buildTarget = "StandaloneWindows64";
        public bool buildSupportAvailable;
        public string result = "";
        public int totalErrors;
        public int totalWarnings;
        public double totalSizeBytes;
        public string executablePath = "";
        public bool executableExists;
        public string error = "";
    }

    public static class FixtureGateBuild
    {
        public static void RunInstalled()
        {
            Build();
        }

        public static void RunRemovedVerifyAndBuild()
        {
            string referenceFile = FixtureGateIo.Arg("-fixtureReferenceResult");
            ReferenceReport reference = FixtureGateVerify.Capture();
            if (!string.IsNullOrEmpty(referenceFile))
            {
                try { FixtureGateIo.WriteJson(referenceFile, reference); }
                catch (Exception error) { reference.ok = false; reference.error = FixtureGateIo.ErrorText(error); }
            }
            if (!reference.ok)
            {
                BuildOutcome outcome = NewOutcome();
                outcome.status = "reference-failed";
                outcome.error = "Post-uninstall scene/reference verification failed: " +
                    (string.IsNullOrEmpty(reference.error) ? "checks failed" : reference.error);
                WriteOutcome(outcome);
                EditorApplication.Exit(3);
                return;
            }
            Build();
        }

        private static BuildOutcome NewOutcome()
        {
            BuildOutcome outcome = new BuildOutcome
            {
                unityVersion = Application.unityVersion,
                executablePath = FixtureGateIo.Arg("-fixtureBuildOutput")
            };
            return outcome;
        }

        private static void WriteOutcome(BuildOutcome outcome)
        {
            string reportFile = FixtureGateIo.Arg("-fixtureBuildReport");
            if (string.IsNullOrEmpty(reportFile)) return;
            FixtureGateIo.WriteJson(reportFile, outcome);
        }

        private static void Build()
        {
            BuildOutcome outcome = NewOutcome();
            try
            {
                if (string.IsNullOrEmpty(outcome.executablePath))
                    throw new InvalidOperationException("Missing -fixtureBuildOutput");
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(FixtureGateSetup.ScenePath) == null)
                    throw new InvalidOperationException("Gameplay scene asset is missing.");

                bool supported = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
                outcome.buildSupportAvailable = supported;
                if (!supported)
                {
                    outcome.status = "blocked";
                    outcome.error = "StandaloneWindows64 build support module is not installed.";
                    WriteOutcome(outcome);
                    EditorApplication.Exit(2);
                    return;
                }

                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                {
                    bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(
                        BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
                    if (!switched)
                        throw new InvalidOperationException("StandaloneWindows64 build target could not be activated.");
                }

                string output = Path.GetFullPath(outcome.executablePath);
                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = new[] { FixtureGateSetup.ScenePath },
                    locationPathName = output,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report != null ? report.summary : default(BuildSummary);
                outcome.result = report != null ? summary.result.ToString() : "MissingReport";
                outcome.totalErrors = report != null ? summary.totalErrors : 1;
                outcome.totalWarnings = report != null ? summary.totalWarnings : 0;
                outcome.totalSizeBytes = report != null ? (double)summary.totalSize : 0d;
                outcome.executablePath = output;
                outcome.executableExists = File.Exists(output);
                bool ok = report != null && summary.result == BuildResult.Succeeded && outcome.executableExists && outcome.totalErrors == 0;
                outcome.status = ok ? "succeeded" : "failed";
                if (!ok) outcome.error = "Build did not succeed, reported errors, or did not produce the executable.";
            }
            catch (Exception error)
            {
                outcome.status = "failed";
                outcome.error = FixtureGateIo.ErrorText(error);
            }
            try { WriteOutcome(outcome); }
            catch (Exception error)
            {
                outcome.status = "failed";
                outcome.error = (string.IsNullOrEmpty(outcome.error) ? "" : outcome.error + "; ") + FixtureGateIo.ErrorText(error);
            }
            int exitCode = outcome.status == "succeeded" ? 0 : outcome.status == "blocked" ? 2 : 1;
            EditorApplication.Exit(exitCode);
        }
    }
}
