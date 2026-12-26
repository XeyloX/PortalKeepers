using System;
using System.Collections.Generic;
using System.Linq;
using IndependenceFixture;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IndependenceFixtureEditor
{
    [Serializable]
    public sealed class ReferenceCheck
    {
        public string name;
        public bool passed;
        public string expected;
        public string actual;
    }

    [Serializable]
    public sealed class ReferenceReport
    {
        public string schema = "tutor-uninstall-reference-1";
        public bool ok;
        public string unityVersion = "";
        public string scenePath = FixtureGateSetup.ScenePath;
        public string prefabPath = FixtureGateSetup.PrefabPath;
        public int missingScriptCount;
        public int brokenReferenceCount;
        public int checkCount;
        public bool prefabInstanceLinked;
        public string prefabAssetPath = "";
        public string error = "";
        public string[] hierarchy = new string[0];
        public ReferenceCheck[] checks = new ReferenceCheck[0];
    }

    public static class FixtureGateVerify
    {
        private static GameObject FindObject(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
                    if (transform.name == name) return transform.gameObject;
            return null;
        }

        private static void CollectHierarchy(GameObject root, string prefix, List<string> output)
        {
            string path = string.IsNullOrEmpty(prefix) ? root.name : prefix + "/" + root.name;
            output.Add(path);
            foreach (Transform child in root.transform)
                CollectHierarchy(child.gameObject, path, output);
        }

        private static SerializedProperty Find(UnityEngine.Object target, string field, SerializedPropertyType type)
        {
            if (target == null) return null;
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null || property.propertyType != type) return null;
            return property;
        }

        private static bool RefIs(UnityEngine.Object target, string field, UnityEngine.Object expected)
        {
            if (expected == null) return false;
            SerializedProperty property = Find(target, field, SerializedPropertyType.ObjectReference);
            return property != null && property.objectReferenceValue == expected;
        }

        private static bool FloatIs(UnityEngine.Object target, string field, float expected)
        {
            SerializedProperty property = Find(target, field, SerializedPropertyType.Float);
            return property != null && Mathf.Abs(property.floatValue - expected) < 0.0001f;
        }

        private static bool IntIs(UnityEngine.Object target, string field, int expected)
        {
            SerializedProperty property = Find(target, field, SerializedPropertyType.Integer);
            return property != null && property.intValue == expected;
        }

        private static bool StringIs(UnityEngine.Object target, string field, string expected)
        {
            SerializedProperty property = Find(target, field, SerializedPropertyType.String);
            return property != null && property.stringValue == expected;
        }

        public static ReferenceReport Capture()
        {
            ReferenceReport report = new ReferenceReport { unityVersion = Application.unityVersion };
            List<ReferenceCheck> checks = new List<ReferenceCheck>();
            List<string> hierarchy = new List<string>();
            Action<string, bool, string, string> add = (name, passed, expected, actual) =>
                checks.Add(new ReferenceCheck { name = name, passed = passed, expected = expected, actual = actual });

            try
            {
                Scene scene = EditorSceneManager.OpenScene(FixtureGateSetup.ScenePath, OpenSceneMode.Single);
                if (!scene.IsValid()) throw new InvalidOperationException("Gameplay scene could not be opened.");
                add("scene.path", scene.path == FixtureGateSetup.ScenePath, FixtureGateSetup.ScenePath, scene.path);
                add("scene.name", scene.name == "Gameplay", "Gameplay", scene.name);
                bool buildSceneEnabled = EditorBuildSettings.scenes.Any(s => s.path == FixtureGateSetup.ScenePath && s.enabled);
                add("scene.buildSettings", buildSceneEnabled, "enabled", buildSceneEnabled ? "enabled" : "missing");

                foreach (GameObject root in scene.GetRootGameObjects()) CollectHierarchy(root, "", hierarchy);
                report.hierarchy = hierarchy.ToArray();

                GameObject playerGo = FindObject(scene, "Player");
                GameObject levelRoot = FindObject(scene, "LevelRoot");
                GameObject pickupGo = FindObject(scene, "CrystalPickup");
                GameObject cameraGo = FindObject(scene, "Main Camera");
                GameObject visualGo = FindObject(scene, "Visual");

                add("object.player", playerGo != null, "present", playerGo != null ? "present" : "missing");
                add("object.levelRoot", levelRoot != null, "present", levelRoot != null ? "present" : "missing");
                add("object.crystalPickup", pickupGo != null, "present", pickupGo != null ? "present" : "missing");
                add("object.mainCamera", cameraGo != null, "present", cameraGo != null ? "present" : "missing");
                add("object.visual", visualGo != null && pickupGo != null && visualGo.transform.parent == pickupGo.transform,
                    "Visual child of CrystalPickup", visualGo != null ? visualGo.transform.parent != null ? visualGo.transform.parent.name : "<none>" : "missing");

                PlayerMotor playerMotor = playerGo != null ? playerGo.GetComponent<PlayerMotor>() : null;
                ScoreKeeper scoreKeeper = levelRoot != null ? levelRoot.GetComponent<ScoreKeeper>() : null;
                FixtureLevel fixtureLevel = levelRoot != null ? levelRoot.GetComponent<FixtureLevel>() : null;
                Pickup pickup = pickupGo != null ? pickupGo.GetComponent<Pickup>() : null;
                Camera cameraComponent = cameraGo != null ? cameraGo.GetComponent<Camera>() : null;
                FixtureSmokeRunner smokeRunner = levelRoot != null ? levelRoot.GetComponent<FixtureSmokeRunner>() : null;

                add("component.playerMotor", playerMotor != null, "present", playerMotor != null ? "present" : "missing");
                add("component.scoreKeeper", scoreKeeper != null, "present", scoreKeeper != null ? "present" : "missing");
                add("component.fixtureLevel", fixtureLevel != null, "present", fixtureLevel != null ? "present" : "missing");
                add("component.pickup", pickup != null, "present", pickup != null ? "present" : "missing");
                add("component.camera", cameraComponent != null, "present", cameraComponent != null ? "present" : "missing");
                add("component.smokeRunner", smokeRunner != null, "present", smokeRunner != null ? "present" : "missing");

                add("reference.player.cameraTarget",
                    playerMotor != null && cameraGo != null && RefIs(playerMotor, "cameraTarget", cameraGo.transform),
                    "Main Camera transform", RefIs(playerMotor, "cameraTarget", cameraGo != null ? cameraGo.transform : null) ? "linked" : "missing");
                add("reference.player.pickupTarget",
                    playerMotor != null && pickup != null && RefIs(playerMotor, "pickupTarget", pickup),
                    "CrystalPickup Pickup", RefIs(playerMotor, "pickupTarget", pickup) ? "linked" : "missing");
                add("reference.player.moveSpeed",
                    playerMotor != null && FloatIs(playerMotor, "moveSpeed", 2.5f),
                    "2.5", playerMotor != null ? "checked" : "missing");
                add("reference.scoreKeeper.player",
                    scoreKeeper != null && playerMotor != null && RefIs(scoreKeeper, "player", playerMotor),
                    "PlayerMotor", RefIs(scoreKeeper, "player", playerMotor) ? "linked" : "missing");
                add("reference.scoreKeeper.pickup",
                    scoreKeeper != null && pickup != null && RefIs(scoreKeeper, "pickup", pickup),
                    "Pickup", RefIs(scoreKeeper, "pickup", pickup) ? "linked" : "missing");
                add("reference.scoreKeeper.score",
                    scoreKeeper != null && IntIs(scoreKeeper, "score", 0),
                    "0", scoreKeeper != null ? "checked" : "missing");
                add("reference.level.player",
                    fixtureLevel != null && playerMotor != null && RefIs(fixtureLevel, "player", playerMotor),
                    "PlayerMotor", RefIs(fixtureLevel, "player", playerMotor) ? "linked" : "missing");
                add("reference.level.scoreKeeper",
                    fixtureLevel != null && scoreKeeper != null && RefIs(fixtureLevel, "scoreKeeper", scoreKeeper),
                    "ScoreKeeper", RefIs(fixtureLevel, "scoreKeeper", scoreKeeper) ? "linked" : "missing");
                add("reference.level.pickup",
                    fixtureLevel != null && pickup != null && RefIs(fixtureLevel, "pickup", pickup),
                    "Pickup", RefIs(fixtureLevel, "pickup", pickup) ? "linked" : "missing");
                add("reference.level.levelId",
                    fixtureLevel != null && StringIs(fixtureLevel, "levelId", "gate-fixture"),
                    "gate-fixture", fixtureLevel != null ? "checked" : "missing");
                add("reference.pickup.visual",
                    pickup != null && visualGo != null && RefIs(pickup, "visual", visualGo.transform),
                    "Visual transform", RefIs(pickup, "visual", visualGo != null ? visualGo.transform : null) ? "linked" : "missing");
                add("reference.pickup.value",
                    pickup != null && IntIs(pickup, "value", 5),
                    "5", pickup != null ? "checked" : "missing");

                report.prefabInstanceLinked = pickupGo != null &&
                    PrefabUtility.IsPartOfPrefabInstance(pickupGo) &&
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(pickupGo) == FixtureGateSetup.PrefabPath;
                report.prefabAssetPath = pickupGo != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(pickupGo) : "";
                add("prefab.instanceLink", report.prefabInstanceLinked, FixtureGateSetup.PrefabPath, report.prefabAssetPath);
                add("prefab.parent",
                    pickupGo != null && levelRoot != null && pickupGo.transform.parent == levelRoot.transform,
                    "LevelRoot", pickupGo != null && pickupGo.transform.parent != null ? pickupGo.transform.parent.name : "<none>");

                add("asset.scene", AssetDatabase.LoadAssetAtPath<SceneAsset>(FixtureGateSetup.ScenePath) != null,
                    "present", AssetDatabase.LoadAssetAtPath<SceneAsset>(FixtureGateSetup.ScenePath) != null ? "present" : "missing");
                add("asset.prefab", AssetDatabase.LoadAssetAtPath<GameObject>(FixtureGateSetup.PrefabPath) != null,
                    "present", AssetDatabase.LoadAssetAtPath<GameObject>(FixtureGateSetup.PrefabPath) != null ? "present" : "missing");
                foreach (string scriptPath in new[]
                {
                    "Assets/Gameplay/PlayerMotor.cs",
                    "Assets/Gameplay/Pickup.cs",
                    "Assets/Gameplay/ScoreKeeper.cs",
                    "Assets/Gameplay/FixtureLevel.cs",
                    "Assets/Gameplay/FixtureSmokeRunner.cs"
                })
                {
                    bool present = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath) != null;
                    add("asset.script." + System.IO.Path.GetFileNameWithoutExtension(scriptPath), present,
                        "present", present ? "present" : "missing");
                }

                int missing = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
                        missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
                report.missingScriptCount = missing;
                add("scripts.missingCount", missing == 0, "0", missing.ToString());
            }
            catch (Exception error)
            {
                report.error = FixtureGateIo.ErrorText(error);
                add("verify.exception", false, "no exception", report.error);
            }

            report.checks = checks.ToArray();
            report.checkCount = checks.Count;
            report.brokenReferenceCount = checks.Count(c => !c.passed);
            report.ok = string.IsNullOrEmpty(report.error) && report.missingScriptCount == 0 && report.brokenReferenceCount == 0 && report.prefabInstanceLinked;
            return report;
        }
    }
}
