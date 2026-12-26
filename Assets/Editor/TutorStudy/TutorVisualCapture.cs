using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TutorStudy
{
    [Serializable]
    public sealed class VisualCaptureReport
    {
        public string schema = TutorVisualCaptureLimits.Schema, version, status, detail, stopReason, sessionId, label, startedUtc, endedUtc;
        public bool approved, supported = true, focusedOnly = true, backgroundCapture = false, desktopCapture = false;
        public bool bounded = true, progressMutation = false, activeOnlyWhileFocused = true;
        public int requestedFrameCount, capturedFrameCount, maxFrameCount = TutorVisualCaptureLimits.MaxFramesPerSession;
        public int maxDimension, requestedDimension, maxFrameBytes = TutorVisualCaptureLimits.MaxFrameBytes;
        public int maxSessionBytes = TutorVisualCaptureLimits.MaxSessionBytes, maxStoreBytes = TutorVisualCaptureLimits.MaxStoreBytes;
        public int maxRetainedSessions = TutorVisualCaptureLimits.MaxRetainedSessions, totalBytes;
        public int texturesCreated, texturesReleased, recoveredStagingCount, recoveredCorruptCount;
        public int recoveredRetainedCount, retainedSessionCount;
        public float intervalSeconds, requestedDurationSeconds, observedDurationSeconds;
        public long retainedStoreBytes;
        public VisualFrameMetadata[] frames = Array.Empty<VisualFrameMetadata>();
        public string[] items = Array.Empty<string>(), limitations = Array.Empty<string>(), prunedSessionIds = Array.Empty<string>();
    }

    // Explicitly approved, focused, bounded Game view evidence capture.
    // Frames use ScreenCapture.CaptureScreenshotAsTexture at end of frame in
    // unpaused Play Mode, are downscaled to a bounded dimension and stored as
    // verified PNG evidence under Library/TutorStudy/VisualCaptures. No desktop,
    // background, OS-window or network capture exists in this component.
    [InitializeOnLoad]
    public static class VisualCapture
    {
        public const string Schema = TutorVisualCaptureLimits.Schema;

        public static event Action<string, string, VisualCaptureReport> Finished;

        private static bool active, finishing, updateHooked, runnerDestroyed = true;
        private static bool stagingPublished, stagingRemoved;
        private static double startedAt;
        private static TutorVisualCaptureRunner runner;
        private static VisualCaptureStaging staging;
        private static string storeRoot;
        private static VisualCaptureReport activeReport, lastReport;
        private static CleanupReport cleanupReport = new CleanupReport { overall = "none", items = Array.Empty<CleanupItem>() };
        private static VisualCaptureRecoveryResult recoveryResult;
        private static VisualCaptureCommitResult commitResult;
        private static readonly List<VisualFrameMetadata> frames = new List<VisualFrameMetadata>();
        private static int capturedCount, totalBytes, texturesCreated, texturesReleased;
        private static bool pendingFinish;
        private static string pendingStatus, pendingDetail, pendingStopReason;

        static VisualCapture()
        {
            AssemblyReloadEvents.beforeAssemblyReload += BeforeAssemblyReload;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        public static bool Busy { get { return active; } }
        public static string Status
        {
            get
            {
                if(activeReport != null) return "Capturing Game view frames...";
                return lastReport != null ? "Idle - " + lastReport.status : "Idle";
            }
        }
        public static VisualCaptureReport LastReport { get { return lastReport; } }
        public static VisualCaptureReport CurrentReport { get { return activeReport ?? lastReport; } }
        public static CleanupReport Cleanup { get { return cleanupReport; } }
        public static string StoreRoot
        {
            get { return Path.GetFullPath(Path.Combine(LocalBridge.Root, "VisualCaptures")); }
        }

        public static VisualCaptureRequest Validate(VisualCaptureRequest request)
        {
            return TutorVisualCapturePolicy.ValidateRequest(request);
        }

        public static void Start(VisualCaptureRequest request, bool approved)
        {
            if(!approved) throw new InvalidOperationException("Explicit approval required for Game view capture.");
            var normalized = TutorVisualCapturePolicy.ValidateRequest(request);
            TutorVisualCapturePolicy.ValidateStart(true, EditorApplication.isPlaying, EditorApplication.isPaused, Focused(), active);

            string root = StoreRoot;
            VisualCaptureStaging newStaging = null;
            VisualCaptureRecoveryResult recovery = null;
            VisualCaptureReport report = null;
            bool runnerCreated = false;
            try
            {
                recovery = TutorVisualCaptureStore.RecoverStale(root, DateTime.UtcNow);
                string sessionId = TutorVisualCapturePolicy.CreateSessionId(DateTime.UtcNow);
                newStaging = TutorVisualCaptureStore.BeginStaging(root, sessionId, normalized, LocalBridge.Version, DateTime.UtcNow);
                report = new VisualCaptureReport {
                    version = LocalBridge.Version,
                    status = "recording",
                    detail = "Capturing Game view frames while the Game view stays focused.",
                    sessionId = sessionId,
                    label = normalized.label,
                    startedUtc = newStaging.CreatedAtUtc,
                    approved = true,
                    focusedOnly = true,
                    backgroundCapture = false,
                    desktopCapture = false,
                    bounded = true,
                    progressMutation = false,
                    activeOnlyWhileFocused = true,
                    requestedFrameCount = normalized.frameCount,
                    capturedFrameCount = 0,
                    maxFrameCount = TutorVisualCaptureLimits.MaxFramesPerSession,
                    requestedDimension = normalized.maxDimension,
                    maxDimension = normalized.maxDimension,
                    intervalSeconds = normalized.intervalSeconds,
                    requestedDurationSeconds = (float)((normalized.frameCount - 1) * (double)normalized.intervalSeconds),
                    maxFrameBytes = TutorVisualCaptureLimits.MaxFrameBytes,
                    maxSessionBytes = TutorVisualCaptureLimits.MaxSessionBytes,
                    maxStoreBytes = TutorVisualCaptureLimits.MaxStoreBytes,
                    maxRetainedSessions = TutorVisualCaptureLimits.MaxRetainedSessions,
                    recoveredStagingCount = recovery.removedStaging,
                    recoveredCorruptCount = recovery.removedCorrupt,
                    recoveredRetainedCount = recovery.retainedSessionIds != null ? recovery.retainedSessionIds.Length : 0,
                    retainedSessionCount = recovery.retainedSessionIds != null ? recovery.retainedSessionIds.Length : 0,
                    retainedStoreBytes = recovery.retainedBytes,
                    frames = Array.Empty<VisualFrameMetadata>(),
                    items = Array.Empty<string>(),
                    limitations = Array.Empty<string>(),
                    prunedSessionIds = Array.Empty<string>()
                };

                active = true;
                finishing = false;
                pendingFinish = false;
                pendingStatus = null;
                pendingDetail = null;
                pendingStopReason = null;
                storeRoot = root;
                staging = newStaging;
                stagingPublished = false;
                stagingRemoved = false;
                commitResult = null;
                recoveryResult = recovery;
                activeReport = report;
                frames.Clear();
                capturedCount = 0;
                totalBytes = 0;
                texturesCreated = 0;
                texturesReleased = 0;
                startedAt = Time.realtimeSinceStartupAsDouble;

                updateHooked = true;
                EditorApplication.update += Tick;
                var go = new GameObject("TutorVisualCaptureRunner") { hideFlags = HideFlags.HideAndDontSave };
                runner = go.AddComponent<TutorVisualCaptureRunner>();
                if(runner == null) throw new InvalidOperationException("Visual capture runner could not be created.");
                runnerCreated = true;
                runnerDestroyed = false;
                runner.Run(RunSession());
            }
            catch(Exception e)
            {
                // Failed starts never publish a report or fire Finished.
                if(runner != null)
                {
                    try { runner.StopAll(); } catch(Exception) { }
                    try { UnityEngine.Object.DestroyImmediate(runner.gameObject); } catch(Exception) { }
                    runner = null;
                }
                if(updateHooked)
                {
                    EditorApplication.update -= Tick;
                    updateHooked = false;
                }
                if(!runnerDestroyed && runnerCreated) runnerDestroyed = runner == null;
                if(newStaging != null && !stagingPublished)
                {
                    try { TutorVisualCaptureStore.DiscardStaging(root, newStaging); } catch(Exception) { }
                }
                active = false;
                finishing = false;
                pendingFinish = false;
                activeReport = null;
                staging = null;
                storeRoot = null;
                recoveryResult = null;
                commitResult = null;
                frames.Clear();
                capturedCount = 0;
                totalBytes = 0;
                texturesCreated = 0;
                texturesReleased = 0;
                stagingPublished = false;
                stagingRemoved = false;
                runnerDestroyed = true;
                throw new InvalidOperationException("Visual capture could not start: " + e.GetType().Name);
            }
        }

        public static void Cancel()
        {
            if(!active) return;
            Finish("CANCELLED", "Cancelled", "cancelled");
        }

        public static VisualCaptureSessionSummary[] ListSessions()
        {
            return TutorVisualCaptureStore.List(StoreRoot, TutorVisualCaptureLimits.MaxListResults);
        }

        public static VisualCaptureReplay Replay(string sessionId)
        {
            return TutorVisualCaptureStore.Replay(StoreRoot, sessionId);
        }

        public static VisualCaptureFrameResult GetFrame(string sessionId, int frameIndex)
        {
            return TutorVisualCaptureStore.GetFrame(StoreRoot, sessionId, frameIndex);
        }

        public static VisualCaptureComparison Compare(string beforeSessionId, int beforeFrame, string afterSessionId, int afterFrame, int tolerance = 0)
        {
            return TutorVisualCaptureStore.Compare(StoreRoot, beforeSessionId, beforeFrame, afterSessionId, afterFrame, tolerance);
        }

        private static bool Focused()
        {
            return InFocusedGameView();
        }

        private static bool InFocusedGameView()
        {
            return EditorApplication.isPlaying && !EditorApplication.isPaused &&
                   EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType().Name == "GameView" &&
                   UnityEditorInternal.InternalEditorUtility.isApplicationActive;
        }

        private static void BeforeAssemblyReload()
        {
            if(active) Finish("CANCELLED", "Editor reload interrupted visual capture.", "reload");
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if(state == PlayModeStateChange.ExitingPlayMode && active)
                Finish("CANCELLED", "Play mode interrupted; visual capture stopped.", "interrupted");
        }

        private static void Tick()
        {
            if(!active)
            {
                UnhookUpdate();
                return;
            }
            try
            {
                if(pendingFinish)
                {
                    Finish(pendingStatus, pendingDetail, pendingStopReason);
                    return;
                }
                if(!EditorApplication.isPlaying || EditorApplication.isPaused)
                {
                    Finish("CANCELLED", "Play mode interrupted; visual capture stopped.", "interrupted");
                    return;
                }
                if(!Focused())
                {
                    Finish("CANCELLED", "Game view focus lost; visual capture stopped and background capture is disabled.", "focus-lost");
                    return;
                }
                if(Time.realtimeSinceStartupAsDouble - startedAt > TutorVisualCaptureLimits.MaxCaptureTimeoutSeconds)
                {
                    Finish("ERROR", "Game view capture timed out waiting for frames.", "timeout");
                    return;
                }
            }
            catch(Exception e)
            {
                Finish("ERROR", "Game view capture failed: " + e.GetType().Name, "error");
            }
        }

        private static void UnhookUpdate()
        {
            if(!updateHooked) return;
            EditorApplication.update -= Tick;
            updateHooked = false;
        }

        private static IEnumerator RunSession()
        {
            while(active && !pendingFinish)
            {
                bool shouldCapture = false;
                bool stop = false;
                try
                {
                    if(!EditorApplication.isPlaying || EditorApplication.isPaused)
                    {
                        RequestFinish("CANCELLED", "Play mode interrupted; visual capture stopped.", "interrupted");
                        stop = true;
                    }
                    else if(!Focused())
                    {
                        RequestFinish("CANCELLED", "Game view focus lost; visual capture stopped and background capture is disabled.", "focus-lost");
                        stop = true;
                    }
                    else
                    {
                        double interval = activeReport != null ? activeReport.intervalSeconds : .25;
                        double target = startedAt + capturedCount * interval;
                        if(Time.realtimeSinceStartupAsDouble >= target) shouldCapture = true;
                    }
                }
                catch(Exception e)
                {
                    RequestFinish("ERROR", "Game view capture failed: " + e.GetType().Name, "error");
                    stop = true;
                }
                if(stop) yield break;
                if(!shouldCapture)
                {
                    yield return null;
                    continue;
                }

                yield return new WaitForEndOfFrame();
                if(!active || pendingFinish) yield break;

                bool continueLoop = true;
                try
                {
                    if(!EditorApplication.isPlaying || EditorApplication.isPaused)
                    {
                        RequestFinish("CANCELLED", "Play mode interrupted; visual capture stopped.", "interrupted");
                        continueLoop = false;
                    }
                    else if(!Focused())
                    {
                        RequestFinish("CANCELLED", "Game view focus lost; visual capture stopped and background capture is disabled.", "focus-lost");
                        continueLoop = false;
                    }
                    else
                    {
                        CaptureCurrentFrame();
                        if(capturedCount >= activeReport.requestedFrameCount)
                        {
                            PublishStaging();
                            RequestFinish("OK", "Visual capture session completed.", "completed");
                            continueLoop = false;
                        }
                    }
                }
                catch(Exception e)
                {
                    RequestFinish("ERROR", "Game view capture failed: " + e.GetType().Name, "error");
                    continueLoop = false;
                }
                if(!continueLoop) yield break;
            }
        }

        private static void CaptureCurrentFrame()
        {
            Texture2D texture = null;
            try
            {
                texture = ScreenCapture.CaptureScreenshotAsTexture();
                if(texture == null) throw new InvalidOperationException("Game view capture returned no image.");
                texturesCreated++;
                int width = texture.width, height = texture.height;
                if(width < 1 || height < 1 || width > TutorVisualCaptureLimits.MaxSourceDimension ||
                   height > TutorVisualCaptureLimits.MaxSourceDimension ||
                   (long)width * height > TutorVisualCaptureLimits.MaxSourcePixels)
                    throw new InvalidOperationException("Game view capture dimensions exceed bounds.");
                Color32[] pixels = texture.GetPixels32();
                if(pixels == null || pixels.Length != width * height)
                    throw new InvalidOperationException("Game view capture pixels are unavailable.");
                byte[] rgba = new byte[checked(width * height * 4)];
                for(int y = 0; y < height; y++)
                {
                    int sourceRow = (height - 1 - y) * width;
                    int destinationRow = y * width * 4;
                    for(int x = 0; x < width; x++)
                    {
                        Color32 pixel = pixels[sourceRow + x];
                        int d = destinationRow + x * 4;
                        rgba[d] = pixel.r;
                        rgba[d + 1] = pixel.g;
                        rgba[d + 2] = pixel.b;
                        rgba[d + 3] = pixel.a;
                    }
                }
                var image = new VisualRgbaImage(width, height, rgba);
                var scaled = VisualImageMath.FitDownscale(image, activeReport.maxDimension);
                double elapsed = Math.Max(0, Time.realtimeSinceStartupAsDouble - startedAt);
                var metadata = TutorVisualCaptureStore.AppendFrame(storeRoot, staging, scaled, elapsed);
                frames.Add(metadata);
                capturedCount = frames.Count;
                totalBytes += metadata.bytes;
                activeReport.capturedFrameCount = capturedCount;
                activeReport.totalBytes = totalBytes;
                activeReport.frames = frames.ToArray();
            }
            finally
            {
                if(texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                    texturesReleased++;
                }
                if(activeReport != null)
                {
                    activeReport.texturesCreated = texturesCreated;
                    activeReport.texturesReleased = texturesReleased;
                }
            }
        }

        private static void PublishStaging()
        {
            if(staging == null || stagingPublished) return;
            var result = TutorVisualCaptureStore.Commit(storeRoot, staging, DateTime.UtcNow);
            commitResult = result;
            stagingPublished = true;
        }

        private static void RequestFinish(string status, string detail, string stopReason)
        {
            if(pendingFinish) return;
            pendingFinish = true;
            pendingStatus = status;
            pendingDetail = detail;
            pendingStopReason = stopReason;
        }

        private static void Finish(string status, string detail, string stopReason)
        {
            if(!active && activeReport == null) return;
            if(finishing) return;
            finishing = true;
            active = false;
            UnhookUpdate();
            StopAndDestroyRunner();
            if(staging != null)
            {
                if(!stagingPublished)
                {
                    bool discarded = false;
                    try { discarded = TutorVisualCaptureStore.DiscardStaging(storeRoot, staging); }
                    catch(Exception) { discarded = false; }
                    stagingRemoved = discarded || !DirectoryExistsSafe(staging.StagingPath);
                }
                else
                {
                    stagingRemoved = !DirectoryExistsSafe(staging.StagingPath);
                }
            }
            else
            {
                stagingRemoved = true;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            var report = activeReport ?? new VisualCaptureReport { version = LocalBridge.Version, approved = true };
            report.version = LocalBridge.Version;
            report.status = status;
            report.detail = detail;
            report.stopReason = stopReason;
            report.endedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            report.observedDurationSeconds = (float)Math.Max(0, now - startedAt);
            report.capturedFrameCount = frames.Count;
            report.totalBytes = totalBytes;
            report.frames = frames.ToArray();
            report.texturesCreated = texturesCreated;
            report.texturesReleased = texturesReleased;
            report.prunedSessionIds = commitResult != null && commitResult.prunedSessionIds != null
                ? commitResult.prunedSessionIds : Array.Empty<string>();
            if(commitResult != null)
            {
                report.retainedSessionCount = commitResult.retainedSessionIds != null ? commitResult.retainedSessionIds.Length : 0;
                report.retainedStoreBytes = commitResult.retainedBytes;
            }
            else if(recoveryResult != null)
            {
                report.retainedSessionCount = recoveryResult.retainedSessionIds != null ? recoveryResult.retainedSessionIds.Length : 0;
                report.retainedStoreBytes = recoveryResult.retainedBytes;
            }
            report.maxFrameCount = TutorVisualCaptureLimits.MaxFramesPerSession;
            report.maxFrameBytes = TutorVisualCaptureLimits.MaxFrameBytes;
            report.maxSessionBytes = TutorVisualCaptureLimits.MaxSessionBytes;
            report.maxStoreBytes = TutorVisualCaptureLimits.MaxStoreBytes;
            report.maxRetainedSessions = TutorVisualCaptureLimits.MaxRetainedSessions;

            bool sessionRestored = !active && !updateHooked && runner == null && runnerDestroyed;
            bool stagingRestored = stagingRemoved && (staging == null || !DirectoryExistsSafe(staging.StagingPath));
            bool texturesRestored = texturesCreated == texturesReleased;
            bool independent = sessionRestored && stagingRestored && texturesRestored && !report.backgroundCapture && !report.desktopCapture;
            cleanupReport = BuildCleanup(sessionRestored, stagingRestored, texturesRestored, independent);
            report.items = BuildItems(report, cleanupReport, stagingPublished);
            report.limitations = BuildLimitations();

            lastReport = report;
            activeReport = null;
            staging = null;
            storeRoot = null;
            commitResult = null;
            recoveryResult = null;
            frames.Clear();
            capturedCount = 0;
            totalBytes = 0;
            texturesCreated = 0;
            texturesReleased = 0;
            stagingPublished = false;
            stagingRemoved = false;
            pendingFinish = false;
            pendingStatus = pendingDetail = pendingStopReason = null;
            startedAt = 0;
            finishing = false;

            NotifyFinished(status, detail, report);
        }

        private static void StopAndDestroyRunner()
        {
            if(runner != null)
            {
                try { runner.StopAll(); } catch(Exception) { }
                try { UnityEngine.Object.DestroyImmediate(runner.gameObject); } catch(Exception) { }
                runner = null;
            }
            runnerDestroyed = runner == null;
        }

        private static CleanupReport BuildCleanup(bool sessionRestored, bool stagingRestored, bool texturesRestored, bool independent)
        {
            var items = new List<CleanupItem>();
            items.Add(new CleanupItem {
                name = "captureSession",
                restored = sessionRestored,
                status = sessionRestored ? "restored" : "failed",
                detail = "Explicit visual capture session stopped; Editor update hook removed and hidden runner destroyed."
            });
            items.Add(new CleanupItem {
                name = "stagingArtifacts",
                restored = stagingRestored,
                status = stagingRestored ? "restored" : "failed",
                detail = stagingPublished
                    ? "Published visual capture session was committed atomically; no staging directory remains."
                    : "Unpublished staging directory was discarded or is absent; stale recovery remains available if deletion failed."
            });
            items.Add(new CleanupItem {
                name = "backgroundCapture",
                restored = true,
                status = "restored",
                detail = "No background or desktop capture was enabled; capture runs only while approved and focused in the Game view."
            });
            items.Add(new CleanupItem {
                name = "ownedTextures",
                restored = texturesRestored,
                status = texturesRestored ? "restored" : "failed",
                detail = "Captured textures created=" + texturesCreated.ToString(CultureInfo.InvariantCulture) +
                    "; released=" + texturesReleased.ToString(CultureInfo.InvariantCulture) + "; release requested for every created texture."
            });
            items.Add(new CleanupItem {
                name = "independentRestoration",
                restored = independent,
                status = independent ? "restored" : "failed",
                detail = "active=" + (active ? "true" : "false") +
                    ";updateHandlerHooked=" + (updateHooked ? "true" : "false") +
                    ";runnerPresent=" + (runner != null ? "true" : "false") +
                    ";stagingPresent=" + (staging != null && DirectoryExistsSafe(staging.StagingPath) ? "true" : "false") +
                    ";backgroundCapture=false;desktopCapture=false;texturesBalanced=" + (texturesRestored ? "true" : "false")
            });
            bool allRestored = items.TrueForAll(i => i.restored);
            bool anyRestored = items.Exists(i => i.restored);
            return new CleanupReport {
                overall = allRestored ? "full" : anyRestored ? "partial" : "failed",
                items = items.ToArray()
            };
        }

        private static string[] BuildItems(VisualCaptureReport r, CleanupReport cleanup, bool published)
        {
            var items = new List<string> {
                "visual.capture.schema=" + Schema,
                "visual.capture.status=" + r.status + ";stopReason=" + r.stopReason + ";sessionId=" + r.sessionId +
                    ";frames=" + r.capturedFrameCount + "/" + r.requestedFrameCount + "/" + r.maxFrameCount +
                    ";totalBytes=" + r.totalBytes + "/" + r.maxSessionBytes,
                "visual.capture.policy=approved=true;focusedOnly=true;backgroundCapture=false;desktopCapture=false;bounded=true;activeOnlyWhileFocused=true;progressMutation=false;localOnly=true",
                "visual.capture.limits=maxFrameBytes=" + r.maxFrameBytes + ";maxDimension=" + r.maxDimension +
                    ";maxRetainedSessions=" + r.maxRetainedSessions + ";maxStoreBytes=" + r.maxStoreBytes +
                    ";maxSourceDimension=" + TutorVisualCaptureLimits.MaxSourceDimension +
                    ";maxSourcePixels=" + TutorVisualCaptureLimits.MaxSourcePixels,
                "visual.capture.store=Library/TutorStudy/VisualCaptures;stagingPublished=" + (published ? "true" : "false") +
                    ";cleanupOverall=" + cleanup.overall + ";texturesCreated=" + r.texturesCreated + ";texturesReleased=" + r.texturesReleased
            };
            if(recoveryResult != null)
            {
                items.Add("visual.capture.recovery=scanned=" + recoveryResult.scannedEntries.ToString(CultureInfo.InvariantCulture) +
                    ";truncated=" + (recoveryResult.truncated ? "true" : "false") +
                    ";removedStaging=" + r.recoveredStagingCount.ToString(CultureInfo.InvariantCulture) +
                    ";removedCorrupt=" + r.recoveredCorruptCount.ToString(CultureInfo.InvariantCulture) +
                    ";retained=" + r.retainedSessionCount.ToString(CultureInfo.InvariantCulture));
            }
            for(int i = 0; i < r.frames.Length && i < TutorVisualCaptureLimits.MaxFramesPerSession; i++)
            {
                var frame = r.frames[i];
                items.Add("visual.capture.frame[" + i.ToString(CultureInfo.InvariantCulture) + "]=" + frame.relativePath +
                    "; " + frame.width.ToString(CultureInfo.InvariantCulture) + "x" + frame.height.ToString(CultureInfo.InvariantCulture) +
                    "; " + frame.bytes.ToString(CultureInfo.InvariantCulture) + "B; luma=" + frame.averageLuma.ToString(CultureInfo.InvariantCulture) +
                    "; sha256=" + frame.sha256);
            }
            if(r.prunedSessionIds != null && r.prunedSessionIds.Length > 0)
            {
                items.Add("visual.capture.retention=pruned=" + string.Join(",", r.prunedSessionIds) +
                    ";retained=" + r.retainedSessionCount.ToString(CultureInfo.InvariantCulture) +
                    ";retainedBytes=" + r.retainedStoreBytes.ToString(CultureInfo.InvariantCulture));
            }
            for(int i = 0; i < items.Count; i++) items[i] = SafeText(items[i]);
            return items.ToArray();
        }

        private static string[] BuildLimitations()
        {
            return new[] {
                "Capture is limited to an explicitly approved, focused Game view in unpaused Play Mode using ScreenCapture.CaptureScreenshotAsTexture at end of frame; background, desktop, OS-window, clipboard and offscreen capture are disabled.",
                "Frames are downscaled lossless PNGs stored locally under Library/TutorStudy/VisualCaptures with bounded frame count, dimensions, per-frame bytes, per-session bytes and retained store bytes; stored frames may contain game content.",
                "Replay re-hashes and re-decodes stored PNG evidence only; it does not replay gameplay input or reconstruct game state, and pixel comparisons do not judge gameplay correctness, visual quality, accessibility or mastery.",
                "No network, telemetry, clipboard, scene, asset, project-setting or progress write occurs; stale staging is bounded-recovered on a later approved start, and frames should stay within authorized local review."
            };
        }

        private static bool DirectoryExistsSafe(string path)
        {
            if(string.IsNullOrEmpty(path)) return false;
            try { return Directory.Exists(path); } catch(Exception) { return false; }
        }

        private static string SafeText(string value)
        {
            if(value == null) return "";
            if(value.Length > TutorVisualCaptureLimits.MaxTextChars)
                value = value.Substring(0, TutorVisualCaptureLimits.MaxTextChars);
            return value;
        }

        private static void NotifyFinished(string status, string detail, VisualCaptureReport report)
        {
            var handlers = Finished;
            if(handlers == null) return;
            foreach(var handler in handlers.GetInvocationList())
            {
                try { ((Action<string, string, VisualCaptureReport>)handler)(status, detail, report); }
                catch(Exception e) { Debug.LogWarning("Visual capture completion listener failed: " + e.GetType().Name); }
            }
        }
    }
}
