using System;
using System.Collections.Generic;
using System.Globalization;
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
        public static readonly string[] SupportedClients = {
            "claude-desktop", "claude-code", "cursor", "vscode", "windsurf", "opencode", "codex", "gemini-cli", "generic-stdio"
        };
        private const string EvidencePref = "TutorStudy.Settings.ShowEvidenceSummary";
        private const string OnboardingPref = "TutorStudy.Settings.OnboardingComplete";
        private const string AutoHighlightPref = "TutorStudy.Settings.AutoHighlight";
        private const string AutoAdvancePref = "TutorStudy.Settings.AutoAdvance";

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
        public static bool AutoAdvance
        {
            get { return EditorPrefs.GetBool(AutoAdvancePref, true); }
            set { EditorPrefs.SetBool(AutoAdvancePref, value); }
        }
        public static bool TrustedHighlightAllowed => TutorAutomation.TrustConfigured && ShowEvidenceSummary && AutoHighlight;

        public static string ClientDisplayName(string client)
        {
            switch((client ?? "").Trim().ToLowerInvariant())
            {
                case "claude-desktop": return "Claude Desktop";
                case "claude-code": return "Claude Code";
                case "cursor": return "Cursor";
                case "vscode": return "VS Code";
                case "windsurf": return "Windsurf";
                case "opencode": return "OpenCode";
                case "codex": return "Codex";
                case "gemini-cli": return "Gemini CLI";
                case "generic-stdio": return "Other MCP-capable client";
                default: return string.IsNullOrWhiteSpace(client) ? "Unsupported client" : client.Trim();
            }
        }

        public static string ClientInstructions(string client)
        {
            switch((client ?? "").Trim().ToLowerInvariant())
            {
                case "claude-desktop": return "Add the generated server entry to Claude Desktop's MCP configuration, keep any other entries, then restart Claude Desktop.";
                case "claude-code": return "Run the generated Claude Code command once from a terminal in this project, then start a new Claude Code conversation.";
                case "cursor": return "Add the generated server entry to Cursor's MCP configuration, keep any other entries, then restart Cursor or its MCP server.";
                case "vscode": return "Add the generated stdio server entry to VS Code's MCP configuration, keep any other servers, then restart the MCP server.";
                case "windsurf": return "Add the generated server entry to Windsurf's MCP configuration, keep any other entries, then restart Windsurf.";
                case "opencode": return "Add the generated local MCP entry to your OpenCode configuration, keep any other entries, then restart OpenCode.";
                case "codex": return "Add the generated managed tutor-study TOML block to Codex configuration, keep any other entries, then restart Codex.";
                case "gemini-cli": return "Add the generated server entry to Gemini CLI settings, keep any other entries, then restart Gemini CLI.";
                case "generic-stdio": return "Use this generic stdio server entry with any MCP-capable client, or share it with your assistant for the client you use.";
                default: return "This client has no built-in setup template. Use generic-stdio for any MCP-capable client, or ask your assistant to use the local file bridge fallback.";
            }
        }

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
                "autoAdvance=" + (AutoAdvance ? "true" : "false"),
                "compactMode=" + (TutorLearningPanel.CompactMode ? "true" : "false"),
                "largeText=" + (TutorLearningPanel.LargeText ? "true" : "false"),
                "highContrast=" + (TutorLearningPanel.HighContrast ? "true" : "false"),
                "rightToLeft=" + (TutorLearningPanel.RightToLeft ? "true" : "false"),
                "rightToLeftOverride=" + TutorLearningPanel.RightToLeftOverride,
                "automaticHighlightRequiresTrust=true",
                "onboardingComplete=" + (OnboardingComplete ? "true" : "false"),
                "learnerProgressStorage=UserSettings",
                "trustStorage=UserSettings/TutorStudy/trust.json",
                "secretsDisplayed=false"
            };
        }

        public static string[] SettingsSummary()
        {
            string direction = TutorLearningPanel.RightToLeftOverride == TutorLearningPanel.DirectionAuto
                ? "Automatic (" + (TutorLearningPanel.RightToLeft ? "right-to-left" : "left-to-right") + ")"
                : TutorLearningPanel.RightToLeftOverride == TutorLearningPanel.DirectionRightToLeft ? "Right-to-left (manual)" : "Left-to-right (manual)";
            return new[] {
                "Guidance details: " + (ShowEvidenceSummary ? "shown" : "hidden"),
                "Auto-highlight target: " + (AutoHighlight ? "on when trusted" : "off"),
                "Automatic step advance: " + (AutoAdvance ? "on for verified steps" : "off (manual Next)"),
                "Compact mode: " + (TutorLearningPanel.CompactMode ? "on" : "off"),
                "Text size: " + TutorLearningPanel.TextScalePercent + "%",
                "High contrast: " + (TutorLearningPanel.HighContrast ? "on" : "off"),
                "Reading direction: " + direction,
                "Guided setup: " + (OnboardingComplete ? "marked complete" : "not marked complete"),
                "Privacy: progress and review history stay in this project; credentials are never shown."
            };
        }

        public static string[] ConnectionHealth()
        {
            var lines = new List<string>();
            try
            {
                var env = TutorEnvironment.Capture();
                if(env.bridgeFresh)
                    lines.Add("Unity bridge: ready (live editor heartbeat).");
                else if(env.bridgeManifestExists)
                    lines.Add("Unity bridge: not responding (the heartbeat is stale). Wait for Unity to finish updating or reopen this project.");
                else
                    lines.Add("Unity bridge: not running in this project yet. Open the project in Unity and wait a few seconds.");

                bool trusted = TutorAutomation.TrustConfigured;
                lines.Add("Local authorization: " + (trusted ? "enabled for this project." : "off. Enable it only for an AI assistant you control."));
                lines.Add("Session controls: read-only checks " + (LocalBridge.ReadsEnabled ? "on" : "off") +
                    ", local actions " + (LocalBridge.ActionsEnabled ? "on" : "off") + "." +
                    (trusted ? " Trusted assistants do not need these toggles for routine actions." : ""));
                if(env.nodeFound && env.nodeVersionSupported && env.mcpScriptExists)
                    lines.Add("Optional MCP adapter: available.");
                else if(!env.mcpScriptExists)
                    lines.Add("Optional MCP adapter: bundled server script is not available. Ask your assistant to use the local file bridge fallback.");
                else if(!env.nodeFound)
                    lines.Add("Optional MCP adapter: Node.js was not found. Install Node.js 18+ for the adapter, or ask your assistant to use the local file bridge fallback.");
                else
                    lines.Add("Optional MCP adapter: Node.js is older than 18. Install Node.js 18+ or ask your assistant to use the local file bridge fallback.");

                string last = TutorAutomation.LastContactUtc;
                if(string.IsNullOrWhiteSpace(last))
                    lines.Add("Assistant activity: no authorized request has reached Unity yet.");
                else if(DateTime.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
                    lines.Add("Assistant activity: last authorized request received " +
                        at.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ".");
                else
                    lines.Add("Assistant activity: an authorized request has reached Unity.");
                lines.Add("Unity cannot detect whether an external AI client is open. Use this check and ask your assistant to call tutor_status.");
            }
            catch
            {
                lines.Add("Connection check is unavailable right now. Ask your assistant to call tutor_status from this project.");
            }
            return lines.ToArray();
        }

        public static bool TryClientSetupPreview(string client, out string preview, out string error)
        {
            preview = "";
            error = "";
            string id = (client ?? "").Trim().ToLowerInvariant();
            if(!SupportedClients.Contains(id))
            {
                error = "This client has no built-in setup template. Use “Other MCP-capable client” (generic-stdio), or ask your assistant to use the local file bridge fallback.";
                return false;
            }
            var env = TutorEnvironment.Capture();
            if(!env.mcpScriptExists)
            {
                error = "The bundled MCP server script was not found. Reinstall Tutor Study from the verified package archive, or ask your assistant to use the local file bridge fallback.";
                return false;
            }
            if(!env.nodeFound || !env.nodeVersionSupported || string.IsNullOrWhiteSpace(env.nodePath))
            {
                error = "Node.js 18+ is required to preview the optional MCP client setup. Your assistant can still use the local file bridge fallback without Node.js.";
                return false;
            }
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo {
                    FileName = env.nodePath,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                start.ArgumentList.Add(env.mcpScriptPath);
                start.ArgumentList.Add("--print-config");
                start.ArgumentList.Add("--client");
                start.ArgumentList.Add(id);
                start.ArgumentList.Add("--project");
                start.ArgumentList.Add(LocalBridge.ProjectPath);
                using var process = System.Diagnostics.Process.Start(start);
                if(process == null)
                {
                    error = "The setup preview could not be started. Ask your assistant to generate the client setup with tutor_client_setup.";
                    return false;
                }
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(5000))
                {
                    try { process.Kill(); } catch { }
                    error = "The setup preview timed out. Ask your assistant to generate the client setup with tutor_client_setup.";
                    return false;
                }
                string text = (stdout.GetAwaiter().GetResult() ?? "").Trim();
                process.StandardError.ReadToEndAsync().GetAwaiter().GetResult();
                if(process.ExitCode != 0 || text.Length == 0)
                {
                    error = "The setup preview could not be generated. Check that Node.js 18+ and the bundled MCP server are available, or ask your assistant to use the local file bridge fallback.";
                    return false;
                }
                if(text.Length > 16000)
                {
                    error = "The setup preview is larger than expected. Ask your assistant to generate the client setup with tutor_client_setup.";
                    return false;
                }
                preview = text;
                return true;
            }
            catch
            {
                error = "The setup preview could not be generated. Check that Node.js 18+ and the bundled MCP server are available, or ask your assistant to use the local file bridge fallback.";
                return false;
            }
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
                "step=3;title=Connect AI client;detail=Use node \"" + script + "\" --print-config --client <claude-desktop|claude-code|cursor|vscode|windsurf|opencode|codex|gemini-cli|generic-stdio> --project \"" + project + "\";done=false",
                "step=4;title=Open Unity Tutor;detail=Use Open Unity Tutor for guided lessons, progress, review and diagnostics.;done=" + (OnboardingComplete ? "true" : "false")
            };
        }

        public static string[] StateItems(string windowName, bool open, bool focused)
        {
            return new[] {"window=" + windowName, "open=" + (open ? "true" : "false"),
                "focused=" + (focused ? "true" : "false"), "secretsDisplayed=false"};
        }
    }

    [Serializable]
    public sealed class TutorSetupFlowState
    {
        public string selectedClient = "claude-desktop";
        public string preview = "", previewError = "";
        public string[] health;
        public bool showAdvanced;
        public Vector2 scroll;

        public void RefreshHealth() => health = TutorHub.ConnectionHealth();
        public void ClearPreview() { preview = ""; previewError = ""; }
    }

    // Shared accessible setup flow used by both AI Connection and Guided Setup.
    // It exposes only the existing trust and MCP client setup contracts.
    public static class TutorSetupFlowUI
    {
        private static void ToggleHelp(TutorAccessibilitySession session, string id, string label, bool on, Action onClick, bool toolbar = false)
        {
            if(TutorAccessibilityUI.Button(session, id, label, selected: on, toolbar: toolbar) && onClick != null) onClick();
        }
        private static AccessibilityTone ToneFor(string line)
        {
            if(string.IsNullOrEmpty(line)) return AccessibilityTone.Info;
            if(line.StartsWith("Unity bridge: ready", StringComparison.Ordinal) ||
               line.StartsWith("Local authorization: enabled", StringComparison.Ordinal) ||
               line.StartsWith("Optional MCP adapter: available", StringComparison.Ordinal)) return AccessibilityTone.Success;
            if(line.StartsWith("Unity bridge:", StringComparison.Ordinal) ||
               line.StartsWith("Optional MCP adapter:", StringComparison.Ordinal)) return AccessibilityTone.Warning;
            return AccessibilityTone.Info;
        }
        public static void Draw(TutorSetupFlowState state, TutorAccessibilitySession session, bool guided, EditorWindow window)
        {
            if(state == null) return;
            if(state.health == null) state.RefreshHealth();
            TutorAccessibilityUI.Label(session, guided ? "Guided Setup" : "AI Connection", bold: true);
            TutorAccessibilityUI.Label(session, "Connect the AI assistant you already use to this Unity project. Tutor Study does not include a chat and never changes AI client settings without your approval.", muted: true);
            GUILayout.Space(6);

            TutorAccessibilityUI.Label(session, "Connection status", bold: true);
            if(TutorAccessibilityUI.Button(session, "setup.test", "Check connection", toolbar: true))
            {
                state.RefreshHealth();
                if(window != null) window.Repaint();
            }
            foreach(string line in state.health ?? Array.Empty<string>())
                TutorAccessibilityUI.Status(session, AccessibleStatus.Create(ToneFor(line), line));
            GUILayout.Space(6);

            TutorAccessibilityUI.Label(session, "1. Choose your AI client", bold: true);
            var clientButtons = new List<TutorAccessibilityButton>();
            foreach(string client in TutorHub.SupportedClients)
            {
                string id = client;
                clientButtons.Add(new TutorAccessibilityButton {
                    Id = "setup.client." + id,
                    Label = TutorHub.ClientDisplayName(id),
                    Selected = state.selectedClient == id,
                    Toolbar = true,
                    OnClick = () => {
                        if(state.selectedClient != id)
                        {
                            state.selectedClient = id;
                            state.ClearPreview();
                        }
                    }
                });
            }
            TutorAccessibilityUI.ButtonRow(session, clientButtons);
            TutorAccessibilityUI.Label(session, "Selected: " + TutorHub.ClientDisplayName(state.selectedClient));

            TutorAccessibilityUI.Label(session, "2. Prepare your client", bold: true);
            TutorAccessibilityUI.Label(session, TutorHub.ClientInstructions(state.selectedClient));
            if(TutorAccessibilityUI.Button(session, "setup.preview", "Show setup steps and preview"))
            {
                if(TutorHub.TryClientSetupPreview(state.selectedClient, out string preview, out string error))
                {
                    state.preview = preview;
                    state.previewError = "";
                }
                else
                {
                    state.preview = "";
                    state.previewError = error;
                }
            }
            if(!string.IsNullOrEmpty(state.previewError))
                TutorAccessibilityUI.Status(session, AccessibleStatus.Create(AccessibilityTone.Warning, state.previewError));
            if(!string.IsNullOrEmpty(state.preview))
            {
                TutorAccessibilityUI.Label(session, "Preview or command (read-only; select and copy if you configure the client yourself):", muted: true);
                TutorAccessibilityUI.SelectableText(session, state.preview, 96f);
                TutorAccessibilityUI.Label(session, "To apply or roll back this client configuration with a backup, ask your AI assistant to use tutor_client_setup with your explicit approval. This window does not edit client configuration files.", muted: true);
            }
            GUILayout.Space(6);

            TutorAccessibilityUI.Label(session, "3. Authorize this project", bold: true);
            if(TutorAutomation.TrustConfigured)
            {
                TutorAccessibilityUI.Label(session, "Local authorization is on. Only the assistant credential stored on this computer can use protected controls.");
                TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton> {
                    new TutorAccessibilityButton {
                        Id = "setup.revoke", Label = "Revoke authorization",
                        OnClick = () => { TutorAutomation.RevokeTrust(); state.RefreshHealth(); if(window != null) window.Repaint(); }
                    },
                    new TutorAccessibilityButton {
                        Id = "setup.cancel-active", Label = "Cancel active operation", Enabled = TutorAutomation.AutomationActive || VirtualInput.Busy || PhysicalInput.Busy,
                        OnClick = () => {
                            try {
                                VirtualInput.Cancel();
                                PhysicalInput.Cancel();
                                LocalBridge.StopDependentOperations("Cancelled by learner.");
                            } catch { }
                            state.RefreshHealth();
                            if(window != null) window.Repaint();
                        }
                    }
                });
            }
            else
            {
                TutorAccessibilityUI.Label(session, "Local authorization is off. Enable it only while working with an AI assistant you control on this computer. No key is displayed.");
                if(TutorAccessibilityUI.Button(session, "setup.authorize", "Authorize this project"))
                {
                    TutorAutomation.EnableTrust();
                    state.RefreshHealth();
                    if(window != null) window.Repaint();
                }
            }
            GUILayout.Space(6);

            TutorAccessibilityUI.Label(session, "4. Start or resume a lesson", bold: true);
            TutorAccessibilityUI.Label(session, "Open Tutor Study to work with your assistant, or browse the optional lesson library. Saved progress is kept.");
            TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton> {
                new TutorAccessibilityButton {Id = "setup.study", Label = "Open Tutor Study", OnClick = () => StudyWindow.ShowLessons()},
                new TutorAccessibilityButton {Id = "setup.library", Label = "Lesson library", OnClick = () => TutorLessonLibraryWindow.Open()},
                new TutorAccessibilityButton {Id = "setup.settings", Label = "Settings", OnClick = () => TutorSettingsWindow.Open()},
                new TutorAccessibilityButton {Id = "setup.link", Label = guided ? "Open AI Connection" : "Guided Setup", OnClick = () => {
                    if(guided) TutorConnectionWindow.Open(); else TutorOnboardingWindow.Open();
                }}
            });
            GUILayout.Space(6);
            ToggleHelp(session, "setup.advanced", state.showAdvanced ? "Hide technical details" : "Technical details", state.showAdvanced,
                () => state.showAdvanced = !state.showAdvanced, true);
            if(state.showAdvanced)
            {
                TutorAccessibilityUI.Label(session, "Technical diagnostics (no credentials are shown; local paths appear below).", muted: true);
                foreach(string line in TutorHub.ConnectionSnapshot()) TutorAccessibilityUI.Label(session, line, mini: true);
                foreach(string line in TutorHub.OnboardingItems()) TutorAccessibilityUI.Label(session, line, mini: true);
                TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton> {
                    new TutorAccessibilityButton {Id = "setup.packs", Label = "Lesson Packs", OnClick = () => TutorLessonPackWindow.Open()}
                });
            }
        }
    }

    public sealed class TutorConnectionWindow : EditorWindow
    {
        [SerializeField] private TutorSetupFlowState flow = new TutorSetupFlowState();
        [NonSerialized] private TutorAccessibilitySession accessibility;
        private TutorAccessibilitySession Accessibility => accessibility ??= new TutorAccessibilitySession();
        private void OnEnable() { accessibility = new TutorAccessibilitySession(); if(flow == null) flow = new TutorSetupFlowState(); }
        private void OnFocus() { if(flow != null) flow.RefreshHealth(); }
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
            string selected = "claude-desktop";
            if(open)
            {
                var existing = Resources.FindObjectsOfTypeAll<TutorConnectionWindow>().FirstOrDefault();
                if(existing != null)
                {
                    focused = EditorWindow.focusedWindow == existing;
                    if(existing.flow != null) selected = existing.flow.selectedClient;
                }
            }
            var lines = new List<string>(TutorHub.StateItems("connection", open, focused));
            lines.Add("selectedClient=" + selected);
            lines.AddRange(TutorHub.ConnectionHealth());
            return lines.ToArray();
        }
        private void OnGUI()
        {
            var session = Accessibility;
            TutorAccessibilityUI.Begin(session, position.width);
            try
            {
                flow.scroll = TutorAccessibilityUI.BeginScrollView(flow.scroll);
                TutorSetupFlowUI.Draw(flow, session, false, this);
            }
            finally
            {
                TutorAccessibilityUI.EndScrollView();
                TutorAccessibilityUI.End(session);
            }
        }
    }

    // Serialized inside StudyWindow so Settings scroll and advanced disclosure
    // survive domain reload independently from Lesson and Review scroll state.
    [Serializable]
    public sealed class TutorSettingsDrawerState
    {
        public Vector2 scroll;
        public bool showAdvanced;
    }

    // Single source for the Settings controls, drawn inside the Study window.
    // TutorSettingsWindow remains only as a compatibility/migration facade.
    public static class TutorSettingsDrawer
    {
        public static void Draw(TutorAccessibilitySession session, TutorSettingsDrawerState state, string returnLabel, Action returnAction, Action repaint)
        {
            if(state == null) return;
            state.scroll = TutorAccessibilityUI.BeginScrollView(state.scroll);
            try
            {
                TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton> {
                    new TutorAccessibilityButton {
                        Id = "settings.back",
                        Label = string.IsNullOrEmpty(returnLabel) ? "Back to Tutor Study" : returnLabel,
                        Toolbar = true,
                        OnClick = () => { if(returnAction != null) returnAction(); }
                    }
                });
                GUILayout.Space(4);
                TutorAccessibilityUI.Label(session, "Tutor Settings", bold: true);
                TutorAccessibilityUI.Label(session, "Grouped learning, appearance, language, connection, privacy and advanced options.", muted: true);

                GUILayout.Space(6);
                TutorAccessibilityUI.Label(session, "Learning", bold: true);
                Toggle(session, "settings.evidence", "Detailed evidence guidance", TutorHub.ShowEvidenceSummary, v => TutorHub.ShowEvidenceSummary = v);
                Toggle(session, "settings.auto-highlight", "Auto-highlight the verified target when trusted", TutorHub.AutoHighlight, v => TutorHub.AutoHighlight = v);
                Toggle(session, "settings.auto-advance", "Advance verified steps automatically", TutorHub.AutoAdvance, v => { TutorHub.AutoAdvance = v; if(repaint != null) repaint(); });
                TutorAccessibilityUI.Label(session, "Verified steps show DONE briefly and continue automatically. Turn this off to advance only with Next; review checkpoints always need your confirmation.", muted: true);
                TutorAccessibilityUI.Label(session, "The active lesson shows only its objective, one feedback message and the next useful action.", muted: true);
                TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton> {
                    new TutorAccessibilityButton {Id = "settings.library", Label = "Open lesson library", OnClick = () => TutorLessonLibraryWindow.Open()},
                    new TutorAccessibilityButton {Id = "settings.study", Label = "Open Tutor Study", OnClick = () => StudyWindow.ShowLessons()}
                });

                GUILayout.Space(8);
                TutorAccessibilityUI.Label(session, "Appearance and accessibility", bold: true);
                Toggle(session, "settings.compact", "Compact mode", TutorLearningPanel.CompactMode, v => TutorLearningPanel.CompactMode = v);
                if(TutorAccessibilityUI.Button(session, "settings.text-size", "Text size: " + TutorLearningPanel.TextScalePercent + "%"))
                    TutorLearningPanel.TextScalePercent = AccessibilityScale.Next(TutorLearningPanel.TextScalePercent);
                Toggle(session, "settings.high-contrast", "High contrast", TutorLearningPanel.HighContrast, v => TutorLearningPanel.HighContrast = v);
                if(TutorAccessibilityUI.Button(session, "settings.reset-layout", "Reset appearance and layout"))
                    TutorLearningPanel.ResetUiPreferences();

                GUILayout.Space(8);
                TutorAccessibilityUI.Label(session, "Language and reading direction", bold: true);
                string direction = TutorLearningPanel.RightToLeftOverride == TutorLearningPanel.DirectionAuto
                    ? "Automatic (" + (TutorLearningPanel.RightToLeft ? "right-to-left" : "left-to-right") + ")"
                    : TutorLearningPanel.RightToLeftOverride == TutorLearningPanel.DirectionRightToLeft ? "Right-to-left (manual)" : "Left-to-right (manual)";
                if(TutorAccessibilityUI.Button(session, "settings.direction", "Reading direction: " + direction))
                {
                    int current = TutorLearningPanel.RightToLeftOverride;
                    TutorLearningPanel.RightToLeftOverride = current == TutorLearningPanel.DirectionAuto ? TutorLearningPanel.DirectionLeftToRight :
                        current == TutorLearningPanel.DirectionLeftToRight ? TutorLearningPanel.DirectionRightToLeft : TutorLearningPanel.DirectionAuto;
                }
                TutorAccessibilityUI.Label(session, "Automatic mode detects Hebrew or Arabic lesson text and keeps code and English names readable. You can override it here at any time.", muted: true);

                GUILayout.Space(8);
                TutorAccessibilityUI.Label(session, "AI connection and permissions", bold: true);
                TutorAccessibilityUI.Label(session, TutorAutomation.TrustConfigured
                    ? "Local authorization is on for this project. You can revoke it here or in AI Connection."
                    : "Local authorization is off. Enable it only for an AI assistant you control.");
                var connectionButtons = new List<TutorAccessibilityButton> {
                    new TutorAccessibilityButton {Id = "settings.connection", Label = "AI Connection and Setup", OnClick = () => TutorConnectionWindow.Open()},
                    new TutorAccessibilityButton {Id = "settings.guided-setup", Label = "Guided Setup", OnClick = () => TutorOnboardingWindow.Open()}
                };
                if(TutorAutomation.TrustConfigured)
                    connectionButtons.Add(new TutorAccessibilityButton {Id = "settings.revoke", Label = "Revoke authorization", OnClick = () => { TutorAutomation.RevokeTrust(); if(repaint != null) repaint(); }});
                TutorAccessibilityUI.ButtonRow(session, connectionButtons);

                GUILayout.Space(8);
                TutorAccessibilityUI.Label(session, "Privacy", bold: true);
                TutorAccessibilityUI.Label(session, "Learner progress, review history and local authorization stay in this project's UserSettings folder. Nothing is sent over a network, and credentials are never shown in Tutor Study.");
                if(TutorAccessibilityUI.Button(session, "settings.reset-onboarding", "Reset guided setup completion"))
                    TutorHub.OnboardingComplete = false;

                GUILayout.Space(8);
                if(TutorAccessibilityUI.Button(session, "settings.advanced-toggle", state.showAdvanced ? "Hide advanced settings and tools" : "Advanced settings and tools", toolbar: true))
                    state.showAdvanced = !state.showAdvanced;
                if(state.showAdvanced)
                {
                    TutorAccessibilityUI.Label(session, "Technical settings (for developers; no credentials are shown).", muted: true);
                    foreach(string line in TutorHub.SettingsSnapshot()) TutorAccessibilityUI.Label(session, line, mini: true);
                    TutorAccessibilityUI.ButtonRow(session, new List<TutorAccessibilityButton> {
                        new TutorAccessibilityButton {Id = "settings.packs", Label = "Lesson Packs", OnClick = () => TutorLessonPackWindow.Open()},
                        new TutorAccessibilityButton {Id = "settings.builder", Label = "Lesson Builder", OnClick = () => EditorApplication.ExecuteMenuItem("Tools/Unity Tutor/Advanced Tools/Lesson Builder")},
                        new TutorAccessibilityButton {Id = "settings.review", Label = "Spaced Review", OnClick = () => StudyWindow.ShowView(false)},
                        new TutorAccessibilityButton {Id = "settings.runtime-lab", Label = "Runtime Lab", OnClick = () => EditorApplication.ExecuteMenuItem("Tools/Unity Tutor/Advanced Tools/Runtime Lab")},
                        new TutorAccessibilityButton {Id = "settings.debug-lab", Label = "Debug Lab", OnClick = () => EditorApplication.ExecuteMenuItem("Tools/Unity Tutor/Advanced Tools/Debug Lab")},
                        new TutorAccessibilityButton {Id = "settings.live-watch", Label = "Live Watch", OnClick = () => EditorApplication.ExecuteMenuItem("Tools/Unity Tutor/Advanced Tools/Live Watch")}
                    });
                }
            }
            finally
            {
                TutorAccessibilityUI.EndScrollView();
            }
        }

        private static void Toggle(TutorAccessibilitySession session, string id, string label, bool value, Action<bool> set)
        {
            if(TutorAccessibilityUI.Button(session, id, label + ": " + (value ? "On" : "Off"), selected: value)) set(!value);
        }
    }

    // Compatibility facade only: Settings is no longer a separate window.
    // Existing callers and old serialized instances redirect to StudyWindow.
    public sealed class TutorSettingsWindow : EditorWindow
    {
        [NonSerialized] private bool redirectScheduled;

        private void OnEnable() { ScheduleRedirect(); }
        private void OnGUI() { ScheduleRedirect(); }

        [MenuItem(TutorHub.SettingsMenu, false, -80)]
        public static void Open()
        {
            CloseLegacyInstances();
            StudyWindow.ShowSettings();
        }

        internal static void CloseLegacyInstances()
        {
            foreach(var legacy in Resources.FindObjectsOfTypeAll<TutorSettingsWindow>())
                if(legacy != null) legacy.Close();
        }

        private void ScheduleRedirect()
        {
            if(redirectScheduled) return;
            redirectScheduled = true;
            EditorApplication.delayCall += () => {
                if(this == null) return;
                StudyWindow.ShowSettings();
                if(this != null) Close();
            };
        }

        public static string[] StateItems()
        {
            var lines = new List<string>(StudyWindow.StateItems());
            lines.AddRange(TutorHub.SettingsSummary());
            return lines.ToArray();
        }
    }

    public sealed class TutorOnboardingWindow : EditorWindow
    {
        [SerializeField] private TutorSetupFlowState flow = new TutorSetupFlowState();
        [NonSerialized] private TutorAccessibilitySession accessibility;
        private TutorAccessibilitySession Accessibility => accessibility ??= new TutorAccessibilitySession();
        private void OnEnable() { accessibility = new TutorAccessibilitySession(); if(flow == null) flow = new TutorSetupFlowState(); }
        private void OnFocus() { if(flow != null) flow.RefreshHealth(); }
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
            string selected = "claude-desktop";
            if(open)
            {
                var existing = Resources.FindObjectsOfTypeAll<TutorOnboardingWindow>().FirstOrDefault();
                if(existing != null)
                {
                    focused = EditorWindow.focusedWindow == existing;
                    if(existing.flow != null) selected = existing.flow.selectedClient;
                }
            }
            var lines = new List<string>(TutorHub.StateItems("onboarding", open, focused));
            lines.Add("selectedClient=" + selected);
            lines.AddRange(TutorHub.ConnectionHealth());
            return lines.ToArray();
        }
        private void OnGUI()
        {
            var session = Accessibility;
            TutorAccessibilityUI.Begin(session, position.width);
            try
            {
                flow.scroll = TutorAccessibilityUI.BeginScrollView(flow.scroll);
                TutorSetupFlowUI.Draw(flow, session, true, this);
            }
            finally
            {
                TutorAccessibilityUI.EndScrollView();
                TutorAccessibilityUI.End(session);
            }
        }
    }
}
