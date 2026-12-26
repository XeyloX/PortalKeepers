using System;
using UnityEditor;

namespace TutorStudy
{
    // Continuously refreshes the portable source index while the Editor is
    // idle in Edit Mode. It polls file content hashes and reparses changed
    // files without waiting for compilation or domain reload. Polling can be
    // paused with Enabled=false; tests and bridge actions can call
    // TutorCodeAnalysis.RefreshSourceIndex() directly.
    [InitializeOnLoad]
    public static class TutorSourceIndexWatcher
    {
        public const double PollSeconds = 2.0;
        public static bool Enabled = true;
        public static string LastError = "";
        private static double _nextPoll;

        static TutorSourceIndexWatcher()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void ResetTimer()
        {
            _nextPoll = 0;
        }

        private static void Tick()
        {
            if(!Enabled) return;
            if(EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            double now = EditorApplication.timeSinceStartup;
            if(now < _nextPoll) return;
            _nextPoll = now + PollSeconds;
            try
            {
                TutorCodeAnalysis.RefreshSourceIndex();
                LastError = "";
            }
            catch(Exception e)
            {
                LastError = e.GetType().Name;
            }
        }
    }
}
