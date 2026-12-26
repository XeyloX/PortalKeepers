using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV136IntegrationRegression
    {
        private static string NewTrustPath(string label)
        {
            return Path.Combine(Path.GetTempPath(), "tutor-v136-integration-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");
        }

        private static LocalBridge.Request TrustedRequest(TutorAutomation.TrustConfig trust, string action)
        {
            return new LocalBridge.Request {id = Guid.NewGuid().ToString("N"), action = action, clientId = trust.clientId, trustKey = trust.trustKey};
        }

        private static void RunPoll()
        {
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            var field = typeof(LocalBridge).GetField("next", flags);
            Assert.IsNotNull(field, "LocalBridge.next should exist");
            field.SetValue(null, 0d);
            typeof(LocalBridge).GetMethod("Poll", flags).Invoke(null, null);
        }

        private static LocalBridge.Response Send(LocalBridge.Request request)
        {
            Directory.CreateDirectory(LocalBridge.Root);
            string path = Path.Combine(LocalBridge.Root, "request.json");
            string staging = Path.Combine(LocalBridge.Root, request.id + ".staging");
            File.WriteAllText(staging, JsonUtility.ToJson(request));
            if(File.Exists(path)) File.Delete(path);
            File.Move(staging, path);
            RunPoll();
            string output = Path.Combine(LocalBridge.Root, request.id + ".json");
            Assert.IsTrue(File.Exists(output), "Expected response " + output);
            return JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output));
        }

        private static void CleanupResponse(string id)
        {
            try { string path = Path.Combine(LocalBridge.Root, id + ".json"); if(File.Exists(path)) File.Delete(path); } catch { }
        }

        [Test]
        public void VisualCapabilitiesScopesCollaborationAndSecurityPolicyAreWired()
        {
            TutorAutomation.ClearAllScopes();
            try
            {
                var caps = LocalBridge.CapabilityList();
                foreach(string action in new[] {"visual.capture.status", "visual.capture.start", "visual.capture.cancel", "visual.capture.list", "visual.capture.replay", "visual.capture.frame", "visual.capture.compare"})
                    CollectionAssert.Contains(caps, action);
                Assert.AreEqual("", LocalBridge.ActiveVisualIdValue);

                TutorAutomation.AddScopes("visual-client", new[] {"visual"}, 60, Guid.NewGuid().ToString("N"));
                Assert.IsTrue(TutorAutomation.HasScope("visual-client", "visual"));
                Assert.Throws<ArgumentException>(() => TutorAutomation.AddScopes("visual-client", new[] {"camera"}, 60, Guid.NewGuid().ToString("N")));

                Assert.IsTrue(TutorCollaboration.IsUnsafeAction("visual.capture.start"));
                foreach(string safe in new[] {"visual.capture.status", "visual.capture.list", "visual.capture.replay", "visual.capture.frame", "visual.capture.compare", "visual.capture.cancel"})
                    CollectionAssert.Contains(TutorCollaboration.SafeOperations, safe);
                StringAssert.Contains("visual capture", TutorCollaboration.Guideline.ToLowerInvariant());

                var security = TutorSecurityPrivacy.Capture();
                StringAssert.Contains("No automatic, background, desktop, OS-window or clipboard capture", security.screenshotPolicy);
                StringAssert.Contains("Library/TutorStudy/VisualCaptures", security.screenshotPolicy);
                StringAssert.Contains("base64", security.screenshotPolicy.ToLowerInvariant());
                Assert.IsTrue(security.stores.Any(s => s.kind == "visual-captures" && s.fileName == "VisualCaptures"), "visual capture store should be audited");
                Assert.IsTrue(security.items.Any(i => i.StartsWith("security.visualCapture=", StringComparison.Ordinal)), "visual capture policy item missing");
                Assert.IsTrue(security.items.Any(i => i.Contains("responseFileChars:" + LocalBridge.MaxResponseFileChars)), "response file cap missing");
            }
            finally
            {
                TutorAutomation.ClearAllScopes();
            }
        }

        [Test]
        public void TrustedVisualCaptureRequiresApprovalAndScopeThenFailsWithoutPlayMode()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("gate");
            bool oldReads = LocalBridge.ReadsEnabled;
            bool oldActions = LocalBridge.ActionsEnabled;
            var ids = new System.Collections.Generic.List<string>();
            try
            {
                TutorAutomation.TrustPathOverride = file;
                TutorAutomation.ClearAllScopes();
                var trust = TutorAutomation.EnableTrust("visual-gate");

                var noApproval = TrustedRequest(trust, "visual.capture.start"); ids.Add(noApproval.id);
                var deniedApproval = Send(noApproval);
                Assert.AreEqual("ERROR", deniedApproval.status);
                Assert.AreEqual("APPROVAL_REQUIRED", deniedApproval.errorCode);

                var noScope = TrustedRequest(trust, "visual.capture.start"); noScope.approved = true; ids.Add(noScope.id);
                var deniedScope = Send(noScope);
                Assert.AreEqual("ERROR", deniedScope.status);
                Assert.AreEqual("SCOPE_REQUIRED", deniedScope.errorCode);

                var cancelNoScope = TrustedRequest(trust, "visual.capture.cancel"); ids.Add(cancelNoScope.id);
                var deniedCancel = Send(cancelNoScope);
                Assert.AreEqual("ERROR", deniedCancel.status);
                Assert.AreEqual("SCOPE_REQUIRED", deniedCancel.errorCode);

                TutorAutomation.AddScopes(trust.clientId, new[] {"visual"}, 60, Guid.NewGuid().ToString("N"));

                var start = TrustedRequest(trust, "visual.capture.start"); start.approved = true; ids.Add(start.id);
                var started = Send(start);
                Assert.AreEqual("ERROR", started.status, "Outside Play Mode capture must be refused.");
                StringAssert.Contains("Play mode", started.detail ?? "");

                var cancel = TrustedRequest(trust, "visual.capture.cancel"); ids.Add(cancel.id);
                var cancelled = Send(cancel);
                Assert.AreEqual("OK", cancelled.status);
                Assert.AreEqual("Idle", cancelled.detail);
            }
            finally
            {
                foreach(string id in ids) CleanupResponse(id);
                if(LocalBridge.ReadsEnabled != oldReads) LocalBridge.Toggle();
                if(LocalBridge.ActionsEnabled != oldActions) LocalBridge.ToggleActions();
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                TutorAutomation.PublishDiscovery();
                try { string request = Path.Combine(LocalBridge.Root, "request.json"); if(File.Exists(request)) File.Delete(request); } catch { }
            }
        }

        [Test]
        public void OversizedResponseFileFailsClosedWithBoundedErrorAndCleansTemporary()
        {
            string id = Guid.NewGuid().ToString("N");
            string output = Path.Combine(LocalBridge.Root, id + ".json");
            var method = typeof(LocalBridge).GetMethod("WriteResponseFile", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method, "WriteResponseFile should exist");
            try
            {
                var response = new LocalBridge.Response {
                    id = id,
                    status = "OK",
                    detail = "oversized",
                    tutorVersion = "1.36.0",
                    items = new[] {new string('x', LocalBridge.MaxResponseFileChars + 64)}
                };
                method.Invoke(null, new object[] {output, response});
                Assert.IsTrue(File.Exists(output), "bounded error response should be written");
                string text = File.ReadAllText(output);
                Assert.Less(text.Length, 2000, "oversized payload must be replaced by a small bounded error");
                var parsed = JsonUtility.FromJson<LocalBridge.Response>(text);
                Assert.AreEqual("ERROR", parsed.status);
                Assert.AreEqual("RESPONSE_TOO_LARGE", parsed.errorCode);
                Assert.IsFalse(parsed.retryable);
                Assert.AreEqual(id, parsed.id);
            }
            finally
            {
                try { if(File.Exists(output)) File.Delete(output); } catch { }
            }
        }
    }
}
