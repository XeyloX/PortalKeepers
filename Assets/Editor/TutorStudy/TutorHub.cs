using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    // Consolidated primary learning entry points and read-only status snapshots.
    // Trust keys are never read into displayed text or copied configuration.
    public static class TutorHub
    {
        public const string OpenMenu = "Tools/Unity Tutor/Open Unity Tutor";
        public const string ConnectionMenu = "Tools/Unity Tutor/AI Connection";
        public const string SettingsMenu = "Tools/Unity Tutor/Settings";
        public const string AdvancedPrefix = "Tools/Unity Tutor/Advanced Tools";
        public static readonly string[] PrimaryMenus = {OpenMenu, ConnectionMenu, SettingsMenu,
            "Tools/Unity Tutor/Advanced Tools"};
        private const string EvidencePref = "TutorStudy.Settings.ShowEvidenceSummary";
        private const string OnboardingPref = "TutorStudy.Settings.OnboardingComplete";
        private const string AutoHighlightPref = "TutorStudy.Settings.AutoHighlight";

        public static bool ShowEvidenceSummary
        {
            get { return EditorPrefs.GetBool(EvidencePref, true); }
            set { EditorPrefs.SetBool(EvidencePref, value); }
        }
        public static bool OnboardingComplete
        {
            get { return EditorPrefs.GetBool(OnboardingPref, false); }
            set { EditorPrefs.SetBool(OnboardingPref, value); }
        }
        public static bool AutoHighlight
        {
            get { return EditorPrefs.GetBool(AutoHighlightPref, true); }
            set { EditorPrefs.SetBool(AutoHighlightPref, value); }
        }
        public static bool TrustedHighlightAllowed => TutorAutomation.TrustConfigured && ShowEvidenceSummary && AutoHighlight;

        public static string[] ConnectionSnapshot()
        {
            var items = new List<string> {
                "version=" + LocalBridge.Version,
                "trustConfigured=" + (TutorAutomation.TrustConfigured ? "true" : "false"),
                "trustedClient=" + (TutorAutomation.LoadTrust() != null ? TutorAutomation.LoadTrust().clientId : "none"),
                "readsEnabled=" + (LocalBridge.ReadsEnabled ? "true" : "false"),
                "actionsEnabled=" + (LocalBridge.ActionsEnabled ? "true" : "false"),
                "automationActive=" + (TutorAutomation.AutomationActive ? "true" : "false"),
                "activeAutomation=" + (TutorAutomation.AutomationActive ? TutorAutomation.ActiveAutomationAction : "none"),
                "activeClient=" + (TutorAutomation.AutomationActive ? TutorAutomation.ActiveAutomationClientId : "none"),
                "trustKeyExposed=false"
            };
            try
            {
                var scopes = TutorAutomation.ScopeViews();
                items.Add("taskScopes=" + (scopes == null ? 0 : scopes.Length));
                if(scopes != null) for(int i = 0; i < scopes.Length && i < 8; i++)
                    items.Add("scope=" + scopes[i].capability + ";client=" + scopes[i].clientId + ";expiresIn=" + scopes[i].expiresInSeconds + "s");
            }
            catch(Exception e) { items.Add("taskScopes=unavailable:" + e.Message); }
            items.Add("collaborationMode=" + (TutorCollaboration.Connected ? TutorCollaboration.Mode : "standard"));
            items.Add("protocol=tutor-study-bridge-2");
            return items.ToArray();
        }

        public static string[] SettingsSnapshot()
        {
            return new[] {
                "showEvidenceSummary=" + (ShowEvidenceSummary ? "true" : "false"),
                "autoHighlight=" + (AutoHighlight ? "true" : "false"),
                "compactMode=" + (TutorLearningPanel.CompactMode ? "true" : "false"),
                "largeText=" + (TutorLearningPanel.LargeText ? "true" : "false"),
                "highContrast=" + (TutorLearningPanel.HighContrast ? "true" : "false"),
                "rightToLeft=" + (TutorLearningPanel.RightToLeft ? "true" : "false"),
                "automaticHighlightRequiresTrust=true",
                "onboardingComplete=" + (OnboardingComplete ? "true" : "false"),
                "learnerProgressStorage=UserSettings",
                "trustStorage=UserSettings/TutorStudy/trust.json",
                "secretsDisplayed=false"
            };
        }

        private static string McpServerScript()
        {
            try
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TutorHub).Assembly);
                if(info != null && !string.IsNullOrEmpty(info.resolvedPath))
                {
                    string packaged = Path.Combine(info.resolvedPath, "Tools", "tutor-mcp.mjs");
                    if(File.Exists(packaged)) return Path.GetFullPath(packaged);
                }
            }
            catch { }
            string project = LocalBridge.ProjectPath;
            string source = Path.Combine(project, "TutorTools", "tutor-mcp.mjs");
            if(File.Exists(source)) return Path.GetFullPath(source);
            return Path.Combine(project, "Library", "PackageCache", "com.tutorstudy.editor@" + LocalBridge.Version, "Tools", "tutor-mcp.mjs");
        }

        public static string[] OnboardingItems()
        {
            string project = LocalBridge.ProjectPath.Replace('\\', '/');
            string script = McpServerScript().Replace('\\', '/');
            return new[] {
                "step=1;title=Package installed;detail=Tutor Study " + LocalBridge.Version + " is loaded in this project.;done=true",
                "step=2;title=Local authorization;detail=Enable local trust only for an assistant you control; read-only diagnostics then run without toggling each request.;done=" + (TutorAutomation.TrustConfigured ? "true" : "false"),
                "step=3;title=Connect AI client;detail=Use node \"" + script + "\" --print-config --client <claude-desktop|claude-code|cursor|vscode|windsurf|opencode> --project \"" + project + "\";done=false",
                "step=4;title=Open Unity Tutor;detail=Use Open Unity Tutor for guided lessons, progress, review and diagnostics.;done=" + (OnboardingComplete ? "true" : "false")
            };
        }

        public static string[] StateItems(string windowName, bool open, bool focused)
        {
            return new[] {"window=" + windowName, "open=" + (open ? "true" : "false"),
                "focused=" + (focused ? "true" : "false"), "secretsDisplayed=false"};
        }
    }

    public sealed class TutorConnectionWindow : EditorWindow
    {
        [MenuItem(TutorHub.ConnectionMenu, false, -90)]
        public static void Open()
        {
            var window = GetWindow<TutorConnectionWindow>("Tutor AI Connection");
            window.Show();
            window.Focus();
            window.Repaint();
        }
        public static string[] StateItems()
        {
            bool open = HasOpenInstances<TutorConnectionWindow>();
            bool focused = false;
            if(open)
            {
                var existing = Resources.FindObjectsOfTypeAll<TutorConnectionWindow>().FirstOrDefault();
                if(existing != null) focused = EditorWindow.focusedWindow == existing;
            }
            var lines = new List<string>(TutorHub.StateItems("connection", open, focused));
            lines.AddRange(TutorHub.ConnectionSnapshot());
            return lines.ToArray();
        }
        private void OnInspectorUpdate() { Repaint(); }
        private void OnGUI()
        {
            GUILayout.Label("Tutor Study - AI Connection and Permissions", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Trust keys are stored by Unity and are never displayed here. Read-only diagnostics are available after local authorization; runtime and mutating actions keep their own boundaries.", MessageType.Info);
            foreach(string line in TutorHub.ConnectionSnapshot()) EditorGUILayout.LabelField(line);
            EditorGUILayout.Space();
            using(new EditorGUILayout.HorizontalScope())
            {
                if(!TutorAutomation.TrustConfigured && GUILayout.Button("Enable Local Trust"))
                {
                    TutorAutomation.EnableTrust();
                    Debug.Log("Tutor Study: trusted local assistant enabled for this project.");
                    Repaint();
                }
                if(TutorAutomation.TrustConfigured && GUILayout.Button("Revoke Trust and Task Scopes"))
                {
                    TutorAutomation.RevokeTrust();
                    Debug.Log("Tutor Study: trusted local assistant and task scopes revoked.");
                    Repaint();
                }
                if(TutorAutomation.AutomationActive && GUILayout.Button("Cancel Active Automation"))
                {
                    try { if(VirtualInput.Busy) VirtualInput.Cancel(); LocalBridge.StopDependentOperations("Cancelled from AI Connection."); }
                    catch(Exception e) { Debug.LogWarning("Tutor Study cancel: " + e.Message); }
                    Repaint();
                }
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button("Guided Setup")) TutorOnboardingWindow.Open();
                if(GUILayout.Button("Open Unity Tutor")) StudyWindow.ShowLessons();
                if(GUILayout.Button("Settings")) TutorSettingsWindow.Open();
                if(GUILayout.Button("Refresh")) Repaint();
            }
        }
    }

    public sealed class TutorSettingsWindow : EditorWindow
    {
        [MenuItem(TutorHub.SettingsMenu, false, -80)]
        public static void Open()
        {
            var window = GetWindow<TutorSettingsWindow>("Tutor Settings");
            window.Show();
            window.Focus();
            window.Repaint();
        }
        public static string[] StateItems()
        {
            bool open = HasOpenInstances<TutorSettingsWindow>();
            bool focused = false;
            if(open)
            {
                var existing = Resources.FindObjectsOfTypeAll<TutorSettingsWindow>().FirstOrDefault();
                if(existing != null) focused = EditorWindow.focusedWindow == existing;
            }
            var lines = new List<string>(TutorHub.StateItems("settings", open, focused));
            lines.AddRange(TutorHub.SettingsSnapshot());
            return lines.ToArray();
        }
        private void OnGUI()
        {
            GUILayout.Label("Tutor Study - Settings", EditorStyles.boldLabel);
            bool evidence = EditorGUILayout.Toggle("Show evidence guidance in learning view", TutorHub.ShowEvidenceSummary);
            if(evidence != TutorHub.ShowEvidenceSummary) TutorHub.ShowEvidenceSummary = evidence;
            bool autoHighlight = EditorGUILayout.Toggle("Auto-highlight verified lesson targets when trusted", TutorHub.AutoHighlight);
            if(autoHighlight != TutorHub.AutoHighlight) TutorHub.AutoHighlight = autoHighlight;
            bool onboarding = EditorGUILayout.Toggle("Onboarding complete", TutorHub.OnboardingComplete);
            if(onboarding != TutorHub.OnboardingComplete) TutorHub.OnboardingComplete = onboarding;
            bool compact = EditorGUILayout.Toggle("Compact learning header", TutorLearningPanel.CompactMode);
            if(compact != TutorLearningPanel.CompactMode) TutorLearningPanel.CompactMode = compact;
            bool large = EditorGUILayout.Toggle("Large learning text", TutorLearningPanel.LargeText);
            if(large != TutorLearningPanel.LargeText) TutorLearningPanel.LargeText = large;
            bool contrast = EditorGUILayout.Toggle("High contrast learning summary", TutorLearningPanel.HighContrast);
            if(contrast != TutorLearningPanel.HighContrast) TutorLearningPanel.HighContrast = contrast;
            bool rtl = EditorGUILayout.Toggle("Right-to-left learning summary labels", TutorLearningPanel.RightToLeft);
            if(rtl != TutorLearningPanel.RightToLeft) TutorLearningPanel.RightToLeft = rtl;
            EditorGUILayout.HelpBox("Learner progress, review history and local trust are stored outside the package so upgrades preserve them. Trust secrets are never displayed.", MessageType.None);
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button("Open AI Connection")) TutorConnectionWindow.Open();
                if(GUILayout.Button("Guided Setup")) TutorOnboardingWindow.Open();
                if(GUILayout.Button("Reset Onboarding")) { TutorHub.OnboardingComplete = false; Repaint(); }
                if(GUILayout.Button("Reset UI layout")) { TutorLearningPanel.ResetUiPreferences(); Repaint(); }
            }
        }
    }

    public sealed class TutorOnboardingWindow : EditorWindow
    {
        public static void Open()
        {
            var window = GetWindow<TutorOnboardingWindow>("Tutor Guided Setup");
            window.Show();
            window.Focus();
            window.Repaint();
        }
        public static string[] StateItems()
        {
            bool open = HasOpenInstances<TutorOnboardingWindow>();
            bool focused = false;
            if(open)
            {
                var existing = Resources.FindObjectsOfTypeAll<TutorOnboardingWindow>().FirstOrDefault();
                if(existing != null) focused = EditorWindow.focusedWindow == existing;
            }
            var lines = new List<string>(TutorHub.StateItems("onboarding", open, focused));
            lines.AddRange(TutorHub.OnboardingItems());
            return lines.ToArray();
        }
        private void OnGUI()
        {
            GUILayout.Label("Tutor Study - Guided Setup", EditorStyles.boldLabel);
            foreach(string line in TutorHub.OnboardingItems()) EditorGUILayout.HelpBox(line, MessageType.None);
            using(new EditorGUILayout.HorizontalScope())
            {
                if(!TutorAutomation.TrustConfigured && GUILayout.Button("Enable Local Trust"))
                {
                    TutorAutomation.EnableTrust();
                    Repaint();
                }
                if(GUILayout.Button("AI Connection")) TutorConnectionWindow.Open();
                if(GUILayout.Button("Open Unity Tutor")) StudyWindow.ShowLessons();
                if(GUILayout.Button("Mark Onboarding Complete")) { TutorHub.OnboardingComplete = true; Repaint(); }
            }
        }
    }
}
