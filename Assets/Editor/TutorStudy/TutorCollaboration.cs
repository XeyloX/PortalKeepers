using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Collaboration safety policy for Stage B S01-S10. Scene Fusion is detected
    // through the existing optional reflection probe; no service is contacted.
    public static class TutorCollaboration
    {
        public const string BlockedCode = "COLLABORATION_BLOCKED";
        public static readonly string[] BlockedActions = {
            "play.enter", "play.exit", "verify.run", "input.sequence", "input.start", "input.observe", "edit.apply", "edit.rollback",
            "lesson.package.apply", "visual.capture.start"
        };
        public static readonly string[] SafeOperations = {
            "status", "project", "selected", "timing", "frames", "catalog", "lesson.current",
            "check", "navigation", "runtime.assert", "input.status", "bridge.diagnostics",
            "inspect.all", "inspect.capabilities", "inspect.input", "inspect.camera",
            "inspect.settings", "inspect.performance", "inspect.editor", "inspect.assets",
            "inspect.subsystems", "inspect.collaboration", "task.begin", "task.end",
            "window.open", "window.focus", "lesson.select", "lesson.reload",
            "lesson.temporary", "lesson.clearTemporary", "input.cancel",
            "lesson.package.templates", "lesson.package.preview", "lesson.package.draft",
            "visual.capture.status", "visual.capture.list", "visual.capture.replay", "visual.capture.frame", "visual.capture.compare", "visual.capture.cancel"
        };

        [Serializable] public class BlockedException : InvalidOperationException
        {
            public BlockedException(string message) : base(message) { }
        }

        public static bool Connected
        {
            get
            {
                string status = (TutorAutomation.SceneFusionStatus() ?? "").Trim();
                return string.Equals(status, "connected", StringComparison.OrdinalIgnoreCase);
            }
        }
        public static string Mode => Connected ? "collaboration-safety" : "standard";
        public static string PlayOwner => TutorAutomation.AutomationActive
            ? (TutorAutomation.OwnedPlay ? "tutor-automation" : "automation-existing-session")
            : EditorApplication.isPlaying ? "learner-or-external" : "none";
        public static string[] CapabilityNames => new[] {
            "collaboration-safety", "collaboration-safe-operations", "input-restoration-independent"
        };

        public static bool IsUnsafeAction(string action)
        {
            if(string.IsNullOrWhiteSpace(action)) return false;
            for(int i = 0; i < BlockedActions.Length; i++)
                if(string.Equals(BlockedActions[i], action.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string Rejection(string action)
        {
            if(!Connected || !IsUnsafeAction(action)) return null;
            return "Scene Fusion collaboration is connected; " + (action ?? "").Trim() +
                " is blocked to avoid affecting shared state. Use read-only inspection, runtime diagnostics, " +
                "cancellation, or the learner's own Play Mode controls. " + Guideline;
        }

        public static void Guard(string action)
        {
            string reason = Rejection(action);
            if(!string.IsNullOrEmpty(reason)) throw new BlockedException(reason);
        }

        public static string Guideline =>
            "Collaboration mode permits read-only inspection, runtime diagnostics and local task/window/lesson management; " +
            "autonomous Play entry/exit, verification, virtual input and starting visual capture remain blocked while connected; cancelling and reading local visual capture sessions remain safe.";

        public static string PolicySummary() =>
            "mode=" + Mode + ";playOwner=" + PlayOwner + ";connected=" + (Connected ? "true" : "false") +
            ";blockedActions=" + string.Join(",", BlockedActions) +
            ";safeOperations=" + string.Join(",", SafeOperations);
    }
}
