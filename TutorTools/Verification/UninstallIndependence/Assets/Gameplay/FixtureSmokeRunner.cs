using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IndependenceFixture
{
    [Serializable]
    public sealed class SmokeCheck
    {
        public string name;
        public bool passed;
        public string expected;
        public string actual;
    }

    [Serializable]
    public sealed class SmokeResult
    {
        public string schema = "tutor-uninstall-smoke-1";
        public bool allAssertionsPassed;
        public int totalChecks;
        public int failedChecks;
        public string scene = "";
        public string summary = "";
        public SmokeCheck[] checks = new SmokeCheck[0];
    }

    public sealed class FixtureSmokeRunner : MonoBehaviour
    {
        private static string Vec(Vector3 value)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:0.###},{1:0.###},{2:0.###})", value.x, value.y, value.z);
        }

        private static string Number(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == name) return args[i + 1];
            return "";
        }

        private static void WriteResult(string path, SmokeResult result)
        {
            if (string.IsNullOrEmpty(path)) return;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, JsonUtility.ToJson(result, true) + "\n", new UTF8Encoding(false));
        }

        private void Start()
        {
            string resultPath = Arg("-fixtureSmokeResult");
            SmokeResult result;
            try
            {
                if (string.IsNullOrEmpty(resultPath)) throw new InvalidOperationException("Missing -fixtureSmokeResult");
                result = RunChecks();
            }
            catch (Exception error)
            {
                result = new SmokeResult
                {
                    allAssertionsPassed = false,
                    totalChecks = 1,
                    failedChecks = 1,
                    scene = SceneManager.GetActiveScene().name ?? "",
                    summary = "FAILED exception",
                    checks = new[]
                    {
                        new SmokeCheck
                        {
                            name = "smoke.exception",
                            passed = false,
                            expected = "no exception",
                            actual = error.GetType().Name + ": " + error.Message
                        }
                    }
                };
            }
            if (!string.IsNullOrEmpty(resultPath))
            {
                try { WriteResult(resultPath, result); }
                catch (Exception error) { Debug.LogError("FixtureSmokeRunner result write failed: " + error.Message); }
            }
            int exitCode = result.allAssertionsPassed ? 0 : 1;
            Debug.Log("FixtureSmokeRunner " + result.summary);
            Application.Quit(exitCode);
        }

        private SmokeResult RunChecks()
        {
            Scene scene = SceneManager.GetActiveScene();
            GameObject playerGo = GameObject.Find("Player");
            GameObject levelRootGo = GameObject.Find("LevelRoot");
            GameObject pickupGo = GameObject.Find("CrystalPickup");
            GameObject cameraGo = GameObject.Find("Main Camera");
            Transform cameraTransform = cameraGo != null ? cameraGo.transform : null;

            PlayerMotor playerMotor = playerGo != null ? playerGo.GetComponent<PlayerMotor>() : null;
            ScoreKeeper scoreKeeper = levelRootGo != null ? levelRootGo.GetComponent<ScoreKeeper>() : null;
            FixtureLevel fixtureLevel = levelRootGo != null ? levelRootGo.GetComponent<FixtureLevel>() : null;
            Pickup pickup = pickupGo != null ? pickupGo.GetComponent<Pickup>() : null;
            Camera cameraComponent = cameraGo != null ? cameraGo.GetComponent<Camera>() : null;

            List<SmokeCheck> checks = new List<SmokeCheck>();
            Action<string, bool, string, string> add = (name, passed, expected, actual) =>
                checks.Add(new SmokeCheck { name = name, passed = passed, expected = expected, actual = actual });

            add("scene.name", scene.name == "Gameplay", "Gameplay", scene.name ?? "");
            add("objects.player", playerGo != null, "present", playerGo != null ? "present" : "missing");
            add("objects.levelRoot", levelRootGo != null, "present", levelRootGo != null ? "present" : "missing");
            add("objects.crystalPickup", pickupGo != null, "present", pickupGo != null ? "present" : "missing");
            add("objects.mainCamera", cameraGo != null, "present", cameraGo != null ? "present" : "missing");

            add("components.playerMotor", playerMotor != null, "present", playerMotor != null ? "present" : "missing");
            add("components.scoreKeeper", scoreKeeper != null, "present", scoreKeeper != null ? "present" : "missing");
            add("components.fixtureLevel", fixtureLevel != null, "present", fixtureLevel != null ? "present" : "missing");
            add("components.pickup", pickup != null, "present", pickup != null ? "present" : "missing");
            add("components.camera", cameraComponent != null, "present", cameraComponent != null ? "present" : "missing");

            add("reference.player.cameraTarget",
                playerMotor != null && cameraTransform != null && ReferenceEquals(playerMotor.CameraTarget, cameraTransform),
                "Main Camera transform",
                playerMotor != null && playerMotor.CameraTarget != null ? playerMotor.CameraTarget.name : "<null>");
            add("reference.player.pickupTarget",
                playerMotor != null && pickup != null && ReferenceEquals(playerMotor.PickupTarget, pickup),
                "CrystalPickup Pickup",
                playerMotor != null && playerMotor.PickupTarget != null ? playerMotor.PickupTarget.name : "<null>");
            add("reference.player.moveSpeed",
                playerMotor != null && Mathf.Approximately(playerMotor.MoveSpeed, 2.5f),
                "2.5",
                playerMotor != null ? Number(playerMotor.MoveSpeed) : "<missing>");
            add("reference.scoreKeeper.player",
                scoreKeeper != null && playerMotor != null && ReferenceEquals(scoreKeeper.Player, playerMotor),
                "PlayerMotor",
                scoreKeeper != null && scoreKeeper.Player != null ? scoreKeeper.Player.name : "<null>");
            add("reference.scoreKeeper.pickup",
                scoreKeeper != null && pickup != null && ReferenceEquals(scoreKeeper.Pickup, pickup),
                "Pickup",
                scoreKeeper != null && scoreKeeper.Pickup != null ? scoreKeeper.Pickup.name : "<null>");
            add("reference.scoreKeeper.score",
                scoreKeeper != null && scoreKeeper.Score == 0,
                "0",
                scoreKeeper != null ? scoreKeeper.Score.ToString(CultureInfo.InvariantCulture) : "<missing>");
            add("reference.level.player",
                fixtureLevel != null && playerMotor != null && ReferenceEquals(fixtureLevel.Player, playerMotor),
                "PlayerMotor",
                fixtureLevel != null && fixtureLevel.Player != null ? fixtureLevel.Player.name : "<null>");
            add("reference.level.scoreKeeper",
                fixtureLevel != null && scoreKeeper != null && ReferenceEquals(fixtureLevel.ScoreKeeper, scoreKeeper),
                "ScoreKeeper",
                fixtureLevel != null && fixtureLevel.ScoreKeeper != null ? fixtureLevel.ScoreKeeper.name : "<null>");
            add("reference.level.pickup",
                fixtureLevel != null && pickup != null && ReferenceEquals(fixtureLevel.Pickup, pickup),
                "Pickup",
                fixtureLevel != null && fixtureLevel.Pickup != null ? fixtureLevel.Pickup.name : "<null>");
            add("reference.level.levelId",
                fixtureLevel != null && fixtureLevel.LevelId == "gate-fixture",
                "gate-fixture",
                fixtureLevel != null ? fixtureLevel.LevelId : "<missing>");
            add("reference.pickup.visual",
                pickup != null && pickup.Visual != null && pickup.Visual.name == "Visual" &&
                pickupGo != null && pickup.Visual.parent == pickupGo.transform,
                "Visual child transform",
                pickup != null && pickup.Visual != null ? pickup.Visual.name : "<null>");
            add("reference.pickup.value",
                pickup != null && pickup.Value == 5,
                "5",
                pickup != null ? pickup.Value.ToString(CultureInfo.InvariantCulture) : "<missing>");
            add("prefab.instance.parent",
                pickupGo != null && levelRootGo != null && pickupGo.transform.parent == levelRootGo.transform,
                "LevelRoot/CrystalPickup",
                pickupGo != null && pickupGo.transform.parent != null
                    ? pickupGo.transform.parent.name + "/" + pickupGo.name
                    : "<unparented>");

            Transform visualBefore = pickup != null ? pickup.Visual : null;
            Vector3 initial = playerGo != null ? playerGo.transform.position : new Vector3(float.NaN, 0f, 0f);
            add("behavior.move.initial", playerGo != null && initial == new Vector3(0f, 0f, 0f), "(0,0,0)", Vec(initial));
            Vector3 first = playerMotor != null ? playerMotor.SimulateMove(0.5f) : new Vector3(float.NaN, 0f, 0f);
            add("behavior.move.first", playerMotor != null && first == new Vector3(1.25f, 0f, 0f), "(1.25,0,0)", Vec(first));
            Vector3 second = playerMotor != null ? playerMotor.SimulateMove(0.2f) : new Vector3(float.NaN, 0f, 0f);
            add("behavior.move.second", playerMotor != null && second == new Vector3(1.75f, 0f, 0f), "(1.75,0,0)", Vec(second));

            int awarded = -1;
            if (pickup != null && scoreKeeper != null) awarded = pickup.Collect(scoreKeeper);
            int scoreAfter = scoreKeeper != null ? scoreKeeper.Score : -1;
            add("behavior.pickup.collect",
                pickup != null && scoreKeeper != null && awarded == 5 && scoreAfter == 5,
                "awarded=5;score=5",
                "awarded=" + awarded.ToString(CultureInfo.InvariantCulture) + ";score=" + scoreAfter.ToString(CultureInfo.InvariantCulture));
            int scoreAdded = scoreKeeper != null ? scoreKeeper.AddScore(3) : -1;
            add("behavior.score.add",
                scoreKeeper != null && scoreAdded == 8,
                "score=8",
                "score=" + scoreAdded.ToString(CultureInfo.InvariantCulture));
            Vector3 visualScale = pickup != null && pickup.Visual != null ? pickup.Visual.localScale : new Vector3(float.NaN, 0f, 0f);
            add("behavior.pickup.visualScale",
                pickup != null && pickup.Visual != null && visualScale == new Vector3(0.5f, 0.5f, 0.5f),
                "(0.5,0.5,0.5)",
                Vec(visualScale));
            add("behavior.references.stable",
                pickup != null && visualBefore != null && ReferenceEquals(pickup.Visual, visualBefore) &&
                playerMotor != null && pickup != null && ReferenceEquals(playerMotor.PickupTarget, pickup),
                "references unchanged",
                pickup != null && ReferenceEquals(pickup.Visual, visualBefore) ? "references unchanged" : "references mismatch");

            SmokeCheck[] array = checks.ToArray();
            int failed = 0;
            foreach (SmokeCheck check in array) if (!check.passed) failed++;
            return new SmokeResult
            {
                allAssertionsPassed = failed == 0,
                totalChecks = array.Length,
                failedChecks = failed,
                scene = scene.name ?? "",
                summary = (failed == 0 ? "ALL_PASS " : "FAILED ") + (array.Length - failed).ToString(CultureInfo.InvariantCulture) + "/" + array.Length.ToString(CultureInfo.InvariantCulture),
                checks = array
            };
        }
    }
}
