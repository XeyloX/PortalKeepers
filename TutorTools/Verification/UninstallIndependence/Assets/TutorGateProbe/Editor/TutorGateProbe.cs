using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using IndependenceFixtureEditor;
using TutorStudy;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace IndependenceFixtureProbe
{
    [Serializable]
    public sealed class ProbeCheck
    {
        public string name;
        public bool passed;
        public string detail;
    }

    [Serializable]
    public sealed class ProbeRuntimeCheck
    {
        public string label;
        public bool passed;
        public string kind;
        public string target;
        public string component;
        public string expected;
        public string actual;
        public string detail;
    }

    [Serializable]
    public sealed class ProbeReport
    {
        public string schema = "tutor-uninstall-tutor-probe-1";
        public bool ok;
        public string unityVersion = "";
        public string tutorVersion = "";
        public string projectSchema = "";
        public string packageRecord = "";
        public bool packagePresent;
        public string editorSchema = "";
        public string editorScope = "";
        public int hierarchyCount;
        public int missingScriptCount;
        public int brokenReferenceCount;
        public string prefabAssetPath = "";
        public int prefabInstanceCount;
        public string assetsSchema = "";
        public int assetsItemCount;
        public string settingsSchema = "";
        public string settingsUnityVersionItem = "";
        public int runtimeCheckCount;
        public ProbeRuntimeCheck[] runtimeChecks = new ProbeRuntimeCheck[0];
        public ProbeCheck[] checks = new ProbeCheck[0];
        public string error = "";
    }

    public static class TutorGateProbe
    {
        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == name) return args[i + 1];
            return "";
        }

        private static void WriteJson(string file, object value)
        {
            string full = Path.GetFullPath(file);
            string directory = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(full, JsonUtility.ToJson(value, true) + "\n", new UTF8Encoding(false));
        }

        public static void Run()
        {
            string resultFile = Arg("-fixtureProbeResult");
            ProbeReport report = new ProbeReport
            {
                unityVersion = Application.unityVersion,
                tutorVersion = LocalBridge.Version
            };
            List<ProbeCheck> checks = new List<ProbeCheck>();
            Action<string, bool, string> add = (name, passed, detail) =>
                checks.Add(new ProbeCheck { name = name, passed = passed, detail = detail ?? "" });

            try
            {
                EditorSceneManager.OpenScene(FixtureGateSetup.ScenePath, OpenSceneMode.Single);

                TutorProjectInspection.Report project = TutorProjectInspection.Build();
                report.projectSchema = project.schema ?? "";
                report.packageRecord = project.packages != null
                    ? project.packages.FirstOrDefault(p => p != null && p.StartsWith("com.tutorstudy.editor@", StringComparison.Ordinal)) ?? ""
                    : "";
                report.packagePresent = !string.IsNullOrEmpty(report.packageRecord);
                add("project.schema", project.schema == "tutor-project-settings-1", report.projectSchema);
                add("project.package", report.packagePresent, report.packageRecord);
                add("project.unityVersion", project.unityVersion == Application.unityVersion,
                    project.unityVersion + " vs " + Application.unityVersion);

                TutorInspection.Report editor = TutorInspection.Run("inspect.editor");
                report.editorSchema = editor.schema ?? "";
                report.editorScope = editor.scope ?? "";
                add("inspection.editor.schema", editor.schema == "tutor-inspection-1", report.editorSchema);
                add("inspection.editor.scope", editor.scope == "inspect.editor", report.editorScope);
                TutorEditorInspection.Report details = editor.editorDetails;
                if (details == null)
                {
                    add("inspection.editor.details", false, "editorDetails is null");
                }
                else
                {
                    report.hierarchyCount = details.hierarchyCount;
                    report.missingScriptCount = details.missingScriptCount;
                    report.brokenReferenceCount = details.brokenReferenceCount;
                    report.prefabInstanceCount = details.prefabInstanceCount;
                    add("inspection.editor.missingScripts", details.missingScriptCount == 0,
                        details.missingScriptCount.ToString());
                    add("inspection.editor.brokenReferences", details.brokenReferenceCount == 0,
                        details.brokenReferenceCount.ToString());
                    string[] paths = details.hierarchy != null
                        ? details.hierarchy.Where(h => h != null).Select(h => h.path).ToArray()
                        : new string[0];
                    foreach (string name in new[] { "Player", "LevelRoot", "CrystalPickup", "Main Camera" })
                        add("inspection.editor.hierarchy." + name,
                            paths.Any(pathName => pathName == name || pathName.EndsWith("/" + name, StringComparison.Ordinal)),
                            string.Join(",", paths));
                    TutorEditorInspection.PrefabRelation prefab = details.prefabInstances != null
                        ? details.prefabInstances.FirstOrDefault(r => r != null &&
                            r.assetPath == FixtureGateSetup.PrefabPath &&
                            r.target != null && r.target.EndsWith("CrystalPickup", StringComparison.Ordinal))
                        : null;
                    report.prefabAssetPath = prefab != null ? prefab.assetPath ?? "" : "";
                    add("inspection.editor.prefabLink", prefab != null, report.prefabAssetPath);
                }

                TutorInspection.Report assets = TutorInspection.Run("inspect.assets");
                report.assetsSchema = assets.schema ?? "";
                report.assetsItemCount = assets.items != null ? assets.items.Length : 0;
                add("inspection.assets.schema", assets.schema == "tutor-inspection-1" && assets.scope == "inspect.assets",
                    report.assetsSchema + ":" + assets.scope);
                add("inspection.assets.items", report.assetsItemCount > 0, report.assetsItemCount.ToString());

                TutorInspection.Report settings = TutorInspection.Run("inspect.settings");
                report.settingsSchema = settings.schema ?? "";
                report.settingsUnityVersionItem = settings.items != null
                    ? settings.items.FirstOrDefault(i => i != null && i.StartsWith("application.unityVersion=", StringComparison.Ordinal)) ?? ""
                    : "";
                add("inspection.settings.schema", settings.schema == "tutor-inspection-1" && settings.scope == "inspect.settings",
                    report.settingsSchema + ":" + settings.scope);
                add("inspection.settings.unityVersion",
                    report.settingsUnityVersionItem == "application.unityVersion=" + Application.unityVersion,
                    report.settingsUnityVersionItem);

                RuntimeChecks.Step[] steps = new[]
                {
                    new RuntimeChecks.Step { label = "Player exists", kind = "exists", target = "Player" },
                    new RuntimeChecks.Step { label = "Player has PlayerMotor", kind = "component", target = "Player", component = "PlayerMotor" },
                    new RuntimeChecks.Step { label = "Player is active", kind = "active", target = "Player", expected = "true" },
                    new RuntimeChecks.Step { label = "Player starts at origin", kind = "position", target = "Player", vector = Vector3.zero },
                    new RuntimeChecks.Step { label = "LevelRoot has ScoreKeeper", kind = "component", target = "LevelRoot", component = "ScoreKeeper" },
                    new RuntimeChecks.Step { label = "CrystalPickup has Pickup", kind = "component", target = "CrystalPickup", component = "Pickup" },
                    new RuntimeChecks.Step { label = "CrystalPickup is a prefab instance", kind = "prefabInstance", target = "CrystalPickup", expected = FixtureGateSetup.PrefabPath },
                    new RuntimeChecks.Step { label = "Pickup component script is Pickup.cs", kind = "script", target = "CrystalPickup", component = "Pickup", expected = "Assets/Gameplay/Pickup.cs" },
                    new RuntimeChecks.Step { label = "LevelRoot has FixtureLevel", kind = "component", target = "LevelRoot", component = "FixtureLevel" },
                    new RuntimeChecks.Step { label = "ScoreKeeper score starts at zero", kind = "property", target = "LevelRoot", component = "ScoreKeeper", property = "score", expected = "0" }
                };
                List<ProbeRuntimeCheck> rows = new List<ProbeRuntimeCheck>();
                try
                {
                    RuntimeChecks.Check[] results = RuntimeChecks.Evaluate(steps);
                    foreach (RuntimeChecks.Check check in results)
                    {
                        rows.Add(new ProbeRuntimeCheck
                        {
                            label = check.label ?? "",
                            passed = check.passed,
                            kind = check.kind ?? "",
                            target = check.target ?? "",
                            component = check.component ?? "",
                            expected = check.expected ?? "",
                            actual = check.actual ?? "",
                            detail = check.detail ?? ""
                        });
                    }
                }
                catch (Exception error)
                {
                    add("runtime.evaluate", false, error.GetType().Name + ": " + error.Message);
                }
                report.runtimeCheckCount = rows.Count;
                report.runtimeChecks = rows.ToArray();
                add("runtime.count", rows.Count == steps.Length, rows.Count + " of " + steps.Length);
                string failedLabels = string.Join(",", rows.Where(r => !r.passed).Select(r => r.label));
                add("runtime.allPassed", rows.Count == steps.Length && rows.All(r => r.passed), failedLabels);
            }
            catch (Exception error)
            {
                report.error = error.GetType().Name + ": " + error.Message;
                add("probe.exception", false, report.error);
            }

            report.checks = checks.ToArray();
            report.ok = string.IsNullOrEmpty(report.error) && checks.Count > 0 && checks.All(c => c.passed);
            if (!string.IsNullOrEmpty(resultFile))
            {
                try { WriteJson(resultFile, report); }
                catch (Exception error)
                {
                    report.ok = false;
                    report.error = error.GetType().Name + ": " + error.Message;
                }
            }
            EditorApplication.Exit(report.ok ? 0 : 1);
        }
    }
}
