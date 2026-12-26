using System;
using System.IO;
using System.Linq;
using IndependenceFixture;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IndependenceFixtureEditor
{
    [Serializable]
    public sealed class SetupReport
    {
        public string schema = "tutor-uninstall-fixture-setup-1";
        public bool ok;
        public string unityVersion = "";
        public string scenePath = FixtureGateSetup.ScenePath;
        public string prefabPath = FixtureGateSetup.PrefabPath;
        public int objectCount;
        public string error = "";
    }

    public static class FixtureGateSetup
    {
        public const string ScenePath = "Assets/Scenes/Gameplay.unity";
        public const string PrefabPath = "Assets/Prefabs/CrystalPickup.prefab";

        private static void SetRef(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new InvalidOperationException("Missing serialized field " + field);
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(UnityEngine.Object target, string field, int value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new InvalidOperationException("Missing serialized field " + field);
            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(UnityEngine.Object target, string field, float value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new InvalidOperationException("Missing serialized field " + field);
            property.floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(UnityEngine.Object target, string field, string value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new InvalidOperationException("Missing serialized field " + field);
            property.stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Run()
        {
            string resultFile = FixtureGateIo.Arg("-fixtureSetupResult");
            SetupReport report = new SetupReport { unityVersion = Application.unityVersion };
            try
            {
                Directory.CreateDirectory("Assets/Prefabs");
                Directory.CreateDirectory("Assets/Scenes");
                AssetDatabase.Refresh();

                if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
                    AssetDatabase.DeleteAsset(PrefabPath);

                GameObject prefabRoot = new GameObject("CrystalPickup");
                Pickup pickup = prefabRoot.AddComponent<Pickup>();
                prefabRoot.AddComponent<BoxCollider>();
                GameObject visual = new GameObject("Visual");
                visual.transform.SetParent(prefabRoot.transform, false);
                visual.transform.localPosition = new Vector3(0f, 0.5f, 0f);
                SetRef(pickup, "visual", visual.transform);
                SetInt(pickup, "value", 5);
                GameObject prefabAsset = PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
                UnityEngine.Object.DestroyImmediate(prefabRoot);
                if (prefabAsset == null) throw new InvalidOperationException("Prefab asset was not saved.");

                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                GameObject cameraGo = new GameObject("Main Camera");
                cameraGo.tag = "MainCamera";
                cameraGo.transform.position = new Vector3(0f, 1f, -10f);
                cameraGo.AddComponent<Camera>();

                GameObject playerGo = new GameObject("Player");
                PlayerMotor playerMotor = playerGo.AddComponent<PlayerMotor>();

                GameObject levelRoot = new GameObject("LevelRoot");
                FixtureLevel fixtureLevel = levelRoot.AddComponent<FixtureLevel>();
                ScoreKeeper scoreKeeper = levelRoot.AddComponent<ScoreKeeper>();
                levelRoot.AddComponent<FixtureSmokeRunner>();

                GameObject loadedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (loadedPrefab == null) throw new InvalidOperationException("Prefab asset could not be loaded.");
                GameObject pickupGo = (GameObject)PrefabUtility.InstantiatePrefab(loadedPrefab);
                pickupGo.name = "CrystalPickup";
                pickupGo.transform.SetParent(levelRoot.transform, false);
                pickupGo.transform.position = new Vector3(3f, 0f, 2f);
                Pickup pickupComponent = pickupGo.GetComponent<Pickup>();
                if (pickupComponent == null) throw new InvalidOperationException("Instantiated prefab is missing Pickup.");

                SetRef(playerMotor, "cameraTarget", cameraGo.transform);
                SetRef(playerMotor, "pickupTarget", pickupComponent);
                SetFloat(playerMotor, "moveSpeed", 2.5f);
                SetRef(scoreKeeper, "player", playerMotor);
                SetRef(scoreKeeper, "pickup", pickupComponent);
                SetInt(scoreKeeper, "score", 0);
                SetRef(fixtureLevel, "player", playerMotor);
                SetRef(fixtureLevel, "scoreKeeper", scoreKeeper);
                SetRef(fixtureLevel, "pickup", pickupComponent);
                SetString(fixtureLevel, "levelId", "gate-fixture");

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException("Scene was not saved.");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                PlayerSettings.productName = "IndependenceFixture";
                PlayerSettings.companyName = "LocalGate";
                PlayerSettings.bundleVersion = "1.0.0";
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                report.objectCount = scene.GetRootGameObjects()
                    .Sum(root => root.GetComponentsInChildren<Transform>(true).Length);
                report.ok = report.objectCount >= 5;
            }
            catch (Exception error)
            {
                report.ok = false;
                report.error = FixtureGateIo.ErrorText(error);
            }
            if (!string.IsNullOrEmpty(resultFile))
            {
                try { FixtureGateIo.WriteJson(resultFile, report); }
                catch (Exception error) { report.ok = false; report.error = FixtureGateIo.ErrorText(error); }
            }
            EditorApplication.Exit(report.ok ? 0 : 1);
        }
    }
}
