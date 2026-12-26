using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV112Regression
    {
        [Test]
        public void EnvironmentInspectionReportsActionableDependencyAndHealthChecks()
        {
            Assert.IsFalse(TutorAutomation.IsAssetImportWorker, "EditMode test host is not an asset import worker.");
            var response = LocalBridge.Inspect(new LocalBridge.Request {id = "v112-environment", action = "environment.status"});
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.environment);
            var env = response.environment;
            Assert.AreEqual("tutor-environment-1", env.schema);
            Assert.AreEqual(LocalBridge.Version, env.version);
            Assert.AreEqual(LocalBridge.Version, env.packageVersion);
            bool sourceCheckout = env.packageVersion == "source";
            Assert.AreEqual(!sourceCheckout, env.packageResolved, env.packageResolvedPath);
            Assert.AreEqual(sourceCheckout ? "source" : "com.tutorstudy.editor", env.packageSource);
            Assert.IsTrue(env.manifestConsistent, env.manifestSpec + " vs " + env.manifestVersion);
            Assert.IsTrue(env.lockConsistent, env.lockVersion);
            Assert.AreEqual(env.manifestVersion, env.lockVersion);
            Assert.IsTrue(env.mcpScriptExists, env.mcpScriptPath);
            Assert.IsTrue(File.Exists(env.mcpScriptPath));
            Assert.AreEqual("tutor-study-bridge-2", env.bridgeProtocol);
            Assert.IsFalse(string.IsNullOrEmpty(env.progressStorage));
            Assert.IsTrue(env.progressStorage.Contains("UserSettings"), env.progressStorage);

            Assert.GreaterOrEqual(env.checks.Length, 8);
            foreach(var check in env.checks)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(check.id), "check id");
                Assert.IsFalse(string.IsNullOrWhiteSpace(check.status), check.id);
                Assert.IsFalse(string.IsNullOrWhiteSpace(check.detail), check.id);
                if(!check.ok) Assert.IsFalse(string.IsNullOrWhiteSpace(check.nextStep), check.id + " needs actionable nextStep");
            }
            Assert.IsTrue(env.checks.Any(c => c.id == "package-resolved" && c.ok == !sourceCheckout), "package-resolved check");
            if(env.mcpScriptExists) Assert.IsTrue(env.checks.Any(c => c.id == "mcp-server-script" && c.ok), "mcp-server-script check");
            Assert.IsTrue(env.checks.Any(c => c.id == "progress-storage"), "progress-storage check");
            Assert.IsTrue(env.dependencies.Any(d => d.name == "com.unity.inputsystem" && d.listed), "Input System dependency");
            Assert.IsTrue(env.dependencies.Any(d => d.name == "com.unity.test-framework" && d.listed), "Test Framework dependency");
            foreach(var d in env.dependencies)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(d.name));
                Assert.IsFalse(string.IsNullOrWhiteSpace(d.status));
                Assert.IsFalse(string.IsNullOrWhiteSpace(d.version));
            }
            Assert.IsTrue(env.items.Any(i => i.StartsWith("environment.package.version=", StringComparison.Ordinal)));
            Assert.IsTrue(env.items.Any(i => i.StartsWith("environment.node.found=", StringComparison.Ordinal)));
            Assert.IsTrue(env.items.Any(i => i.StartsWith("environment.mcp.script=", StringComparison.Ordinal)));

            if(env.nodeFound)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(env.nodeVersion), "node version reported when found");
                int major;
                Assert.IsTrue(TutorEnvironment.NodeVersionSupported(env.nodeVersion, out major));
                Assert.GreaterOrEqual(major, 18);
            }

            string trustPath = Path.Combine(LocalBridge.ProjectPath, "UserSettings", "TutorStudy", "trust.json");
            if(File.Exists(trustPath))
            {
                string trustJson = File.ReadAllText(trustPath);
                int idx = trustJson.IndexOf("\"trustKey\"", StringComparison.Ordinal);
                if(idx >= 0)
                {
                    int first = trustJson.IndexOf('"', idx + 10);
                    int second = first >= 0 ? trustJson.IndexOf('"', first + 1) : -1;
                    if(first >= 0 && second > first + 8)
                    {
                        string key = trustJson.Substring(first + 1, second - first - 1);
                        Assert.IsFalse(JsonUtility.ToJson(env).Contains(key), "environment report must not expose trust key");
                        Assert.IsFalse(string.Join("\n", response.items ?? Array.Empty<string>()).Contains(key), "environment items must not expose trust key");
                    }
                }
            }
        }

        [Test]
        public void EnvironmentParsersHandleManifestLockAndNodeVersionsPortably()
        {
            const string manifest = "{\"dependencies\":{\"com.tutorstudy.editor\":\"file:C:/Temp/com.tutorstudy.editor-1.12.0.tgz\",\"com.unity.inputsystem\":\"1.20.1\"}}";
            Assert.IsTrue(TutorEnvironment.ParseDependencySpec(manifest, "com.tutorstudy.editor", out string spec, out string version));
            Assert.AreEqual("file:C:/Temp/com.tutorstudy.editor-1.12.0.tgz", spec);
            Assert.AreEqual("1.12.0", version);
            Assert.IsTrue(TutorEnvironment.ParseDependencySpec(manifest, "com.unity.inputsystem", out spec, out version));
            Assert.AreEqual("1.20.1", spec);
            Assert.AreEqual("1.20.1", version);
            Assert.IsFalse(TutorEnvironment.ParseDependencySpec(manifest, "com.missing.package", out _, out _));

            const string lockJson = "{\"dependencies\":{\"com.other.package\":{\"version\":\"9.9.9\",\"depth\":0},\"com.tutorstudy.editor\":{\"version\":\"1.12.0\",\"depth\":0,\"source\":\"local-tarball\"}}}";
            Assert.AreEqual("1.12.0", TutorEnvironment.ParseLockedVersion(lockJson, "com.tutorstudy.editor"));
            Assert.AreEqual("9.9.9", TutorEnvironment.ParseLockedVersion(lockJson, "com.other.package"));
            Assert.IsNull(TutorEnvironment.ParseLockedVersion(lockJson, "com.missing.package"));
            Assert.IsNull(TutorEnvironment.ParseLockedVersion("", "com.tutorstudy.editor"));

            Assert.IsTrue(TutorEnvironment.NodeVersionSupported("v26.15.1", out int major));
            Assert.AreEqual(26, major);
            Assert.IsTrue(TutorEnvironment.NodeVersionSupported("18.0.0", out major));
            Assert.AreEqual(18, major);
            Assert.IsFalse(TutorEnvironment.NodeVersionSupported("v16.20.0", out major));
            Assert.AreEqual(16, major);
            Assert.IsFalse(TutorEnvironment.NodeVersionSupported("not-a-version", out _));
            Assert.IsFalse(TutorEnvironment.NodeVersionSupported(null, out _));
        }
    }
}
