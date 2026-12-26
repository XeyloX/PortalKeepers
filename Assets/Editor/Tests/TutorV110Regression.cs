using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace TutorStudy.Tests
{
    public class TutorV110Regression
    {
        [Test]
        public void PrimaryMenuIsConsolidatedAndLegacyToolsStayAdvanced()
        {
            var methods = typeof(LocalBridge).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
            var menus = methods.Select(m => m.GetCustomAttributes(typeof(MenuItem), false).OfType<MenuItem>()
                    .Select(a => a.menuItem).ToArray())
                .SelectMany(x => x).Where(m => !string.IsNullOrEmpty(m) && m.StartsWith("Tools/Unity Tutor", StringComparison.Ordinal))
                .Distinct().ToArray();
            Assert.GreaterOrEqual(menus.Length, 4, string.Join("\n", menus));
            foreach(string menu in menus)
            {
                Assert.IsTrue(menu == "Tools/Unity Tutor" || menu.StartsWith("Tools/Unity Tutor/", StringComparison.Ordinal), menu);
                if(menu == "Tools/Unity Tutor" || menu == "Tools/Unity Tutor/Advanced Tools") continue;
                string tail = menu.Substring("Tools/Unity Tutor/".Length);
                string first = tail.Split('/')[0];
                CollectionAssert.Contains(new[] {"Open Unity Tutor", "AI Connection", "Settings", "Advanced Tools"}, first, menu);
            }
            CollectionAssert.Contains(menus, "Tools/Unity Tutor/Open Unity Tutor");
            CollectionAssert.Contains(menus, "Tools/Unity Tutor/AI Connection");
            CollectionAssert.Contains(menus, "Tools/Unity Tutor/Settings");
            Assert.IsTrue(menus.Any(m => m.StartsWith("Tools/Unity Tutor/Advanced Tools/", StringComparison.Ordinal)), "Legacy tools should remain reachable under Advanced Tools.");
            Assert.IsFalse(menus.Any(m => m.Contains("Guided Lessons") || m.Contains("Spaced Review") && !m.StartsWith("Tools/Unity Tutor/Advanced Tools/", StringComparison.Ordinal)),
                "Legacy lesson/review menu entries should not remain top-level defaults.");
        }

        [Test]
        public void ConnectionSettingsAndOnboardingSnapshotsNeverExposeTrustSecrets()
        {
            string original = TutorAutomation.TrustPathOverride;
            string dir = Path.Combine(Path.GetTempPath(), "TutorStudyHubTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string trustPath = Path.Combine(dir, "trust.json");
            try
            {
                TutorAutomation.TrustPathOverride = trustPath;
                if(TutorAutomation.TrustConfigured) TutorAutomation.RevokeTrust();
                var config = TutorAutomation.EnableTrust();
                Assert.IsNotNull(config);
                Assert.AreEqual(64, config.trustKey.Length);
                string connection = string.Join("\n", TutorHub.ConnectionSnapshot());
                StringAssert.Contains("trustConfigured=true", connection);
                StringAssert.Contains("trustedClient=local-assistant", connection);
                StringAssert.Contains("trustKeyExposed=false", connection);
                Assert.IsFalse(connection.Contains(config.trustKey), "Connection snapshot must never contain the trust key.");
                Assert.IsFalse(connection.Contains("trust.json"), "Connection snapshot should not display secret storage.");
                string settings = string.Join("\n", TutorHub.SettingsSnapshot());
                StringAssert.Contains("showEvidenceSummary=", settings);
                StringAssert.Contains("secretsDisplayed=false", settings);
                Assert.IsFalse(settings.Contains(config.trustKey));
                var onboarding = TutorHub.OnboardingItems();
                Assert.AreEqual(4, onboarding.Length);
                Assert.IsTrue(onboarding.Any(l => l.Contains("tutor-mcp.mjs") && l.Contains("--print-config")));
                Assert.IsFalse(string.Join("\n", onboarding).Contains(config.trustKey));
                bool originalEvidence = TutorHub.ShowEvidenceSummary;
                bool originalOnboarding = TutorHub.OnboardingComplete;
                try
                {
                    TutorHub.ShowEvidenceSummary = !originalEvidence;
                    TutorHub.OnboardingComplete = true;
                    StringAssert.Contains("showEvidenceSummary=" + (!originalEvidence ? "true" : "false"), string.Join("\n", TutorHub.SettingsSnapshot()));
                    StringAssert.Contains("onboardingComplete=true", string.Join("\n", TutorHub.SettingsSnapshot()));
                }
                finally
                {
                    TutorHub.ShowEvidenceSummary = originalEvidence;
                    TutorHub.OnboardingComplete = originalOnboarding;
                }
            }
            finally
            {
                try { TutorAutomation.RevokeTrust(); } catch { }
                TutorAutomation.TrustPathOverride = original;
                try { if(Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
