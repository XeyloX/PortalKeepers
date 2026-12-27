using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV135TrustRegression
    {
        private static LocalBridge.Request Req(TutorAutomation.TrustConfig trust)
        {
            return new LocalBridge.Request {id = Guid.NewGuid().ToString("N"), clientId = trust.clientId, trustKey = trust.trustKey};
        }

        private static string NewTrustPath(string label)
        {
            return Path.Combine(Path.GetTempPath(), "tutor-v135-trust-" + label + "-" + Guid.NewGuid().ToString("N") + ".json");
        }

        private static string NewRequestId() => Guid.NewGuid().ToString("N");
        private static void SetBridge(bool reads, bool actions)
        {
            if(LocalBridge.ReadsEnabled != reads) LocalBridge.Toggle();
            if(LocalBridge.ActionsEnabled != actions) LocalBridge.ToggleActions();
        }
        private static void RunPoll()
        {
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            var field = typeof(LocalBridge).GetField("next", flags);
            Assert.IsNotNull(field, "LocalBridge.next should exist");
            field.SetValue(null, 0d);
            typeof(LocalBridge).GetMethod("Poll", flags).Invoke(null, null);
        }
        private static LocalBridge.Response ReadResponse(string id)
        {
            string path = Path.Combine(LocalBridge.Root, id + ".json");
            Assert.IsTrue(File.Exists(path), "Expected response " + path);
            return JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(path));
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
            return ReadResponse(request.id);
        }

        private static void WriteLegacy(string path, bool enabled, string clientId, string trustKey)
        {
            File.WriteAllText(path, "{\"enabled\":" + (enabled ? "true" : "false") +
                ",\"clientId\":\"" + clientId + "\",\"trustKey\":\"" + trustKey +
                "\",\"createdUtc\":\"2026-01-01T00:00:00.0000000Z\"}");
        }

        [Test]
        public void PerClientCredentialsAndCapabilitiesRemainIsolatedAcrossRotation()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("isolation");
            try
            {
                TutorAutomation.TrustPathOverride = file;
                TutorAutomation.ClearAllScopes();
                var profileA = TutorAutomation.EnableTrust("profile-a");
                var profileB = TutorAutomation.EnableTrust("profile-b");
                Assert.AreNotEqual(profileA.trustKey, profileB.trustKey);
                Assert.AreEqual(2, TutorAutomation.TrustedClientCount);
                Assert.IsTrue(TutorAutomation.TrustConfigured);
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(profileA)));
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(profileB)));
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = profileA.clientId, trustKey = profileB.trustKey}));
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = profileB.clientId, trustKey = profileA.trustKey}));
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = "unknown", trustKey = profileA.trustKey}));

                string statusJson = JsonUtility.ToJson(TutorAutomation.TrustStatus());
                StringAssert.Contains("profile-a", statusJson);
                StringAssert.Contains("profile-b", statusJson);
                StringAssert.DoesNotContain(profileA.trustKey, statusJson);
                StringAssert.DoesNotContain(profileB.trustKey, statusJson);
                StringAssert.DoesNotContain("trustKey", statusJson);

                TutorAutomation.AddScopes(profileA.clientId, new[] {"playmode"}, 60, Guid.NewGuid().ToString("N"));
                TutorAutomation.AddScopes(profileB.clientId, new[] {"input"}, 60, Guid.NewGuid().ToString("N"));
                Assert.IsTrue(TutorAutomation.IsTrustedWithCapability(Req(profileA), "playmode"));
                Assert.IsFalse(TutorAutomation.IsTrustedWithCapability(Req(profileA), "input"));
                Assert.IsTrue(TutorAutomation.IsTrustedWithCapability(Req(profileB), "input"));
                Assert.IsFalse(TutorAutomation.IsTrustedWithCapability(Req(profileB), "playmode"));
                Assert.IsFalse(TutorAutomation.IsTrustedWithCapability(new LocalBridge.Request {clientId = profileB.clientId, trustKey = profileA.trustKey}, "playmode"));
                Assert.IsFalse(TutorAutomation.IsTrustedWithCapability(new LocalBridge.Request {clientId = profileA.clientId, trustKey = profileA.trustKey}, "input"));

                var rotatedA = TutorAutomation.EnableTrust("profile-a");
                Assert.AreNotEqual(profileA.trustKey, rotatedA.trustKey);
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(Req(profileA)), "Rotated credential must be invalid immediately.");
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(rotatedA)));
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(profileB)), "Rotating one client must not invalidate another client.");
                Assert.IsFalse(TutorAutomation.HasScope(profileA.clientId, "playmode"), "Rotating a client clears that client's scopes.");
                Assert.IsTrue(TutorAutomation.HasScope(profileB.clientId, "input"), "Another client's scope must survive rotation.");
                Assert.AreEqual(2, TutorAutomation.TrustedClientCount);
                StringAssert.DoesNotContain(rotatedA.trustKey, JsonUtility.ToJson(TutorAutomation.TrustStatus()));
                StringAssert.DoesNotContain(profileB.trustKey, JsonUtility.ToJson(TutorAutomation.TrustStatus()));
            }
            finally
            {
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void RevokingOneClientClearsOnlyItsPermissionAndFailureStaysBlockedInSession()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("revoke-one");
            try
            {
                TutorAutomation.TrustPathOverride = file;
                TutorAutomation.ClearAllScopes();
                var alpha = TutorAutomation.EnableTrust("alpha");
                var beta = TutorAutomation.EnableTrust("beta");
                TutorAutomation.AddScopes(alpha.clientId, new[] {"playmode"}, 60, "scope-alpha");
                TutorAutomation.AddScopes(beta.clientId, new[] {"input"}, 60, "scope-beta");
                TutorAutomation.RevokeTrust("beta");
                Assert.IsFalse(TutorAutomation.LastRevocationIncomplete);
                Assert.AreEqual("", TutorAutomation.LastRevocationError);
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(alpha)));
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(Req(beta)));
                Assert.IsFalse(TutorAutomation.HasScope("beta", "input"));
                Assert.IsTrue(TutorAutomation.HasScope("alpha", "playmode"));
                Assert.AreEqual(1, TutorAutomation.TrustedClientCount);
                Assert.IsFalse(File.ReadAllText(file).Contains(beta.trustKey));

                using(var locked = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    TutorAutomation.RevokeTrust("alpha");
                Assert.IsTrue(TutorAutomation.LastRevocationIncomplete);
                Assert.IsFalse(string.IsNullOrEmpty(TutorAutomation.LastRevocationError));
                Assert.IsFalse(TutorAutomation.LastRevocationError.Contains(alpha.trustKey));
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(Req(alpha)));
                Assert.IsNull(TutorAutomation.LoadTrust());
                Assert.IsFalse(TutorAutomation.TrustConfigured);
                Assert.AreEqual("revoked-in-session", TutorAutomation.TrustStatus().state);
                Assert.IsFalse(TutorAutomation.HasScope("alpha", "playmode"));

                var gamma = TutorAutomation.EnableTrust("gamma");
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(gamma)));
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(Req(alpha)), "Failed revocation target must remain denied after session recovery.");
                Assert.AreEqual(1, TutorAutomation.TrustedClientCount, "Recovery must not resurrect a revoked credential.");
                Assert.IsFalse(TutorAutomation.LastRevocationIncomplete);
                StringAssert.DoesNotContain(alpha.trustKey, File.ReadAllText(file));
            }
            finally
            {
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void LegacyMigrationIsExplicitAtomicAndFailClosed()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("legacy");
            try
            {
                TutorAutomation.TrustPathOverride = file;
                TutorAutomation.ClearAllScopes();
                string legacyKey = new string('a', 64);
                WriteLegacy(file, true, "legacy-client", legacyKey);
                string before = File.ReadAllText(file);
                Assert.IsFalse(TutorAutomation.TrustConfigured);
                Assert.IsNull(TutorAutomation.LoadTrust());
                Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = "legacy-client", trustKey = legacyKey}));
                var status = TutorAutomation.TrustStatus();
                Assert.IsTrue(status.migrationRequired);
                Assert.AreEqual("migration-required", status.state);
                Assert.IsFalse(JsonUtility.ToJson(status).Contains(legacyKey));
                Assert.Throws<InvalidOperationException>(() => TutorAutomation.EnableTrust("new-client"));
                Assert.AreEqual(before, File.ReadAllText(file), "Refused enable must not overwrite legacy trust.");

                using(var locked = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var lockedMigration = TutorAutomation.MigrateLegacyTrust();
                    Assert.IsFalse(lockedMigration.migrated);
                }
                Assert.AreEqual(before, File.ReadAllText(file));
                var migrated = TutorAutomation.MigrateLegacyTrust();
                Assert.IsTrue(migrated.migrated, migrated.error);
                Assert.IsTrue(TutorAutomation.TrustConfigured);
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = "legacy-client", trustKey = legacyKey}));
                Assert.AreEqual(1, TutorAutomation.TrustedClientCount);
                StringAssert.Contains("tutor-trust-2", File.ReadAllText(file));
                var again = TutorAutomation.MigrateLegacyTrust();
                Assert.IsFalse(again.migrated);
                Assert.IsTrue(again.alreadyCurrent);

                string disabledFile = NewTrustPath("legacy-disabled");
                try
                {
                    TutorAutomation.TrustPathOverride = disabledFile;
                    WriteLegacy(disabledFile, false, "legacy-client", legacyKey);
                    string disabledBefore = File.ReadAllText(disabledFile);
                    var disabled = TutorAutomation.MigrateLegacyTrust();
                    Assert.IsFalse(disabled.migrated);
                    Assert.AreEqual("legacy-disabled", disabled.error);
                    Assert.AreEqual(disabledBefore, File.ReadAllText(disabledFile));
                    Assert.IsFalse(TutorAutomation.IsTrustedRequest(new LocalBridge.Request {clientId = "legacy-client", trustKey = legacyKey}));
                }
                finally { try { if(File.Exists(disabledFile)) File.Delete(disabledFile); } catch { } }

                string corruptFile = NewTrustPath("corrupt");
                try
                {
                    TutorAutomation.TrustPathOverride = corruptFile;
                    string corrupt = "{\"schema\":\"tutor-trust-2\",\"revision\":1,\"clients\":[],\"extra\":true}";
                    File.WriteAllText(corruptFile, corrupt);
                    Assert.IsFalse(TutorAutomation.TrustConfigured);
                    Assert.Throws<InvalidDataException>(() => TutorAutomation.EnableTrust("new-client"));
                    Assert.AreEqual(corrupt, File.ReadAllText(corruptFile));
                    Assert.IsFalse(TutorAutomation.MigrateLegacyTrust().migrated);
                }
                finally { try { if(File.Exists(corruptFile)) File.Delete(corruptFile); } catch { } }
            }
            finally
            {
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void BridgeIdentityAndLearnerBindingUseMatchedPerClientCredential()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("bridge-identity");
            try
            {
                TutorAutomation.TrustPathOverride = file;
                var alpha = TutorAutomation.EnableTrust("profile-alpha");
                var beta = TutorAutomation.EnableTrust("profile-beta");
                Assert.AreEqual("profile-alpha", LocalBridge.AuthenticatedProfile(Req(alpha)));
                Assert.AreEqual("profile-beta", LocalBridge.AuthenticatedProfile(Req(beta)));
                Assert.AreEqual("default", LocalBridge.AuthenticatedProfile(new LocalBridge.Request {clientId = "profile-alpha", trustKey = beta.trustKey}));
                Assert.AreEqual("default", LocalBridge.AuthenticatedProfile(new LocalBridge.Request {clientId = "profile-beta", trustKey = alpha.trustKey}));
                Assert.AreEqual("profile-alpha", LocalBridge.AuthenticatedLearner(Req(alpha), "profile-alpha"));
                Assert.AreEqual("profile-beta", LocalBridge.AuthenticatedLearner(Req(beta), ""));
                Assert.Throws<UnauthorizedAccessException>(() => LocalBridge.AuthenticatedLearner(Req(alpha), "profile-beta"));
                Assert.Throws<UnauthorizedAccessException>(() => LocalBridge.AuthenticatedLearner(new LocalBridge.Request {clientId = "profile-beta", trustKey = alpha.trustKey}, "profile-beta"));

                var inspectAlpha = LocalBridge.Inspect(new LocalBridge.Request {id = "v135-a", action = "lesson.developer", clientId = alpha.clientId, trustKey = alpha.trustKey});
                Assert.AreEqual("OK", inspectAlpha.status, inspectAlpha.detail);
                StringAssert.Contains("developer=profile-alpha", string.Join("\n", inspectAlpha.items));
                var inspectBeta = LocalBridge.Inspect(new LocalBridge.Request {id = "v135-b", action = "lesson.developer", clientId = beta.clientId, trustKey = beta.trustKey});
                Assert.AreEqual("OK", inspectBeta.status, inspectBeta.detail);
                StringAssert.Contains("developer=profile-beta", string.Join("\n", inspectBeta.items));
                var mismatch = LocalBridge.Inspect(new LocalBridge.Request {id = "v135-x", action = "lesson.developer", clientId = "profile-beta", trustKey = alpha.trustKey});
                Assert.AreEqual("OK", mismatch.status, mismatch.detail);
                StringAssert.Contains("developer=default", string.Join("\n", mismatch.items));
                StringAssert.DoesNotContain(alpha.trustKey, JsonUtility.ToJson(inspectAlpha));
                StringAssert.DoesNotContain(beta.trustKey, JsonUtility.ToJson(inspectBeta));
            }
            finally
            {
                Lessons.UseDeveloper("");
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void InvalidCredentialsFailClosedAndCannotCancelOrReadOtherClientOperations()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("auth-hardening");
            bool reads = LocalBridge.ReadsEnabled, actions = LocalBridge.ActionsEnabled;
            Directory.CreateDirectory(LocalBridge.Root);
            string requestPath = Path.Combine(LocalBridge.Root, "request.json");
            string backup = File.Exists(requestPath) ? File.ReadAllText(requestPath) : null;
            var ids = new List<string>();
            try
            {
                SetBridge(true, true);
                TutorAutomation.TrustPathOverride = file;
                TutorAutomation.ClearAllScopes();
                var alpha = TutorAutomation.EnableTrust("profile-alpha");
                var beta = TutorAutomation.EnableTrust("profile-beta");
                TutorAutomation.AddScopes(beta.clientId, new[] {"playmode"}, 60, NewRequestId());

                // Bad credentials must not silently fall back to enabled local reads/actions allowances.
                string badReadId = NewRequestId(); ids.Add(badReadId);
                var badRead = Send(new LocalBridge.Request {id = badReadId, action = "status", clientId = alpha.clientId, trustKey = new string('0', 64)});
                Assert.AreEqual("ERROR", badRead.status);
                Assert.AreEqual("AUTH_FAILED", badRead.errorCode);
                Assert.IsFalse(badRead.trusted);

                string badActionId = NewRequestId(); ids.Add(badActionId);
                var badAction = Send(new LocalBridge.Request {id = badActionId, action = "lesson.reload", approved = true, clientId = alpha.clientId, trustKey = new string('1', 64)});
                Assert.AreEqual("ERROR", badAction.status);
                Assert.AreEqual("AUTH_FAILED", badAction.errorCode);

                // Trusted reply stored by id must not be returned to a caller with bad credentials.
                string cachedId = NewRequestId(); ids.Add(cachedId);
                var cached = Send(new LocalBridge.Request {id = cachedId, action = "status", clientId = alpha.clientId, trustKey = alpha.trustKey});
                Assert.AreEqual("OK", cached.status, cached.detail);
                Assert.IsTrue(cached.trusted);
                Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(cached.trustedClientHash ?? "", "^[0-9a-f]{64}$"), "Trusted response must carry a client binding hash, never a raw id.");
                string cachedFile = Path.Combine(LocalBridge.Root, cachedId + ".json");
                string cachedBefore = File.ReadAllText(cachedFile);
                Send(new LocalBridge.Request {id = cachedId, action = "status", clientId = alpha.clientId, trustKey = new string('2', 64)});
                string conflictFile = Path.Combine(LocalBridge.Root, cachedId + ".conflict.json");
                Assert.IsTrue(File.Exists(conflictFile), "Unauthorized replay must record a conflict marker.");
                var conflict = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(conflictFile));
                Assert.AreEqual("ERROR", conflict.status);
                Assert.AreEqual("AUTH_FAILED", conflict.errorCode);
                StringAssert.DoesNotContain(alpha.trustKey, File.ReadAllText(conflictFile));
                Assert.AreEqual(cachedBefore, File.ReadAllText(cachedFile), "Original trusted evidence must be preserved.");

                // A forged credential claiming another client must not cancel that client's active operation.
                string runningId = NewRequestId(); ids.Add(runningId);
                var running = Send(new LocalBridge.Request {id = runningId, action = "play.exit", clientId = beta.clientId, trustKey = beta.trustKey});
                Assert.AreEqual("RUNNING", running.status, running.detail);
                Assert.IsTrue(TutorAutomation.AutomationActive);
                string attackerId = NewRequestId(); ids.Add(attackerId);
                var attacker = Send(new LocalBridge.Request {id = attackerId, action = "lesson.reload", approved = false, clientId = beta.clientId, trustKey = new string('3', 64)});
                Assert.AreEqual("ERROR", attacker.status);
                Assert.AreEqual("AUTH_FAILED", attacker.errorCode);
                Assert.IsTrue(TutorAutomation.AutomationActive, "Untrusted request must not cancel another client's active operation.");

                TutorAutomation.RevokeTrust(beta.clientId);
                Assert.IsFalse(TutorAutomation.AutomationActive, "Explicit per-client revocation must still stop the matching active operation.");
                Assert.IsTrue(TutorAutomation.IsTrustedRequest(Req(alpha)), "Revoking beta must preserve alpha.");
            }
            finally
            {
                if(TutorAutomation.AutomationActive) TutorAutomation.CancelActive("Test cleanup.");
                SetBridge(reads, actions);
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                if(File.Exists(requestPath)) File.Delete(requestPath);
                if(backup != null) File.WriteAllText(requestPath, backup);
                foreach(var id in ids.Distinct(StringComparer.Ordinal))
                    foreach(var suffix in new[] {".json", ".conflict.json", ".staging"})
                        try { string response = Path.Combine(LocalBridge.Root, id + suffix); if(File.Exists(response)) File.Delete(response); } catch { }
                TutorAutomation.PublishDiscovery();
            }
        }

        [Test]
        public void TrustedAutomationCompletionBindsOwnerClientIdentity()
        {
            string oldPath = TutorAutomation.TrustPathOverride;
            string file = NewTrustPath("automation-binding");
            string trustedId = NewRequestId();
            string missingId = NewRequestId();
            string untrustedId = NewRequestId();
            try
            {
                TutorAutomation.TrustPathOverride = file;
                TutorAutomation.ClearAllScopes();
                var owner = TutorAutomation.EnableTrust("automation-owner");
                string ownerHash;
                using(var sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(owner.clientId));
                    var sb = new System.Text.StringBuilder(bytes.Length * 2);
                    foreach(byte b in bytes) sb.Append(b.ToString("x2"));
                    ownerHash = sb.ToString();
                }
                LocalBridge.CompleteAutomation(trustedId, "OK", "completed", null, true, owner.clientId);
                var trusted = ReadResponse(trustedId);
                Assert.IsTrue(trusted.trusted);
                Assert.AreEqual(ownerHash, trusted.trustedClientHash, "Trusted automation results must stay bound to the submitting client.");
                StringAssert.Contains("\"trustedClientHash\":\"" + ownerHash + "\"", File.ReadAllText(Path.Combine(LocalBridge.Root, trustedId + ".json")));

                LocalBridge.CompleteAutomation(missingId, "OK", "completed", null, true, null);
                var missing = ReadResponse(missingId);
                Assert.IsTrue(missing.trusted);
                Assert.IsTrue(string.IsNullOrEmpty(missing.trustedClientHash), "A trusted automation completion without an owner identity must stay unbound so recovery fails closed.");

                LocalBridge.CompleteAutomation(untrustedId, "OK", "completed", null, false, owner.clientId);
                var untrusted = ReadResponse(untrustedId);
                Assert.IsFalse(untrusted.trusted);
                Assert.AreEqual("", untrusted.trustedClientHash, "Untrusted automation results must not carry a trusted client binding.");
            }
            finally
            {
                TutorAutomation.ClearAllScopes();
                TutorAutomation.TrustPathOverride = oldPath;
                try { if(File.Exists(file)) File.Delete(file); } catch { }
                foreach(var id in new[] {trustedId, missingId, untrustedId})
                    try { string response = Path.Combine(LocalBridge.Root, id + ".json"); if(File.Exists(response)) File.Delete(response); } catch { }
            }
        }
    }
}
