using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using TutorStudy;

namespace TutorStudy.Tests
{
    public sealed class TutorV136VisualCaptureRegression
    {
        private static VisualRgbaImage Solid(int width, int height, byte r, byte g, byte b, byte a = 255)
        {
            byte[] pixels = new byte[width * height * 4];
            for(int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = r;
                pixels[i + 1] = g;
                pixels[i + 2] = b;
                pixels[i + 3] = a;
            }
            return new VisualRgbaImage(width, height, pixels);
        }

        private static string TempRoot(string tag)
        {
            string path = Path.Combine(Path.GetTempPath(), "TutorV136-" + tag + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return Path.GetFullPath(path);
        }

        private static void DeleteRoot(string path)
        {
            try { if(Directory.Exists(path)) Directory.Delete(path, true); } catch(Exception) { }
        }

        private static string SessionId(int n)
        {
            return "vc-20261226T12000" + n + "Z-0000000" + n;
        }

        private static VisualCaptureManifest CreateSession(string root, string id, string label, DateTime utc, params VisualRgbaImage[] images)
        {
            var request = new VisualCaptureRequest {
                label = label,
                frameCount = images.Length,
                intervalSeconds = .25f,
                maxDimension = 128
            };
            var staging = TutorVisualCaptureStore.BeginStaging(root, id, request, "test-1.0", utc);
            for(int i = 0; i < images.Length; i++)
                TutorVisualCaptureStore.AppendFrame(root, staging, images[i], i * .25);
            return TutorVisualCaptureStore.Commit(root, staging, utc.AddSeconds(1)).manifest;
        }

        [Test]
        public void VisualCaptureRequestPolicyAndApprovalAreBounded()
        {
            var normalized = TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest {
                label = "  Before   After  ", frameCount = 4, intervalSeconds = .5f, maxDimension = 640
            });
            Assert.AreEqual("Before After", normalized.label);
            Assert.AreEqual(4, normalized.frameCount);
            Assert.AreEqual(.5f, normalized.intervalSeconds);
            Assert.AreEqual("capture", TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { label = "   " }).label);

            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(null));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { label = "bad/path" }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { label = "bad\nlabel" }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { frameCount = 9 }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { intervalSeconds = .05f }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { intervalSeconds = float.NaN }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { frameCount = 8, intervalSeconds = 2f }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { maxDimension = 127 }));
            Assert.Throws<ArgumentException>(() => TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest { maxDimension = 1025 }));

            Assert.Throws<InvalidOperationException>(() => TutorVisualCapturePolicy.ValidateStart(false, true, false, true, false));
            TutorVisualCapturePolicy.ValidateStart(true, true, false, true, false);
            Assert.Throws<InvalidOperationException>(() => TutorVisualCapturePolicy.ValidateStart(true, true, false, true, true));
            Assert.Throws<InvalidOperationException>(() => TutorVisualCapturePolicy.ValidateStart(true, false, false, true, false));
            Assert.Throws<InvalidOperationException>(() => TutorVisualCapturePolicy.ValidateStart(true, true, true, true, false));
            Assert.Throws<InvalidOperationException>(() => TutorVisualCapturePolicy.ValidateStart(true, true, false, false, false));

            string created = TutorVisualCapturePolicy.CreateSessionId(new DateTime(2026, 12, 26, 12, 34, 56, DateTimeKind.Utc));
            Assert.IsTrue(TutorVisualCapturePolicy.IsValidSessionId(created));
            StringAssert.StartsWith("vc-20261226T123456Z-", created);
            Assert.IsFalse(TutorVisualCapturePolicy.IsValidSessionId("../escape"));
            Assert.IsFalse(TutorVisualCapturePolicy.IsValidSessionId("vc-20261226T123456Z-ABCDEF12"));
            Assert.AreEqual("Before After", VisualCapture.Validate(new VisualCaptureRequest { label = "Before After" }).label);
            StringAssert.EndsWith(Path.Combine("Library", "TutorStudy", "VisualCaptures"), VisualCapture.StoreRoot);
        }

        [Test]
        public void VisualPngCodecAndImageMathOperateOnActualPixels()
        {
            var image = new VisualRgbaImage(2, 2, new byte[] {
                255, 0, 0, 255, 0, 255, 0, 255,
                0, 0, 255, 255, 255, 255, 255, 128
            });
            byte[] png = VisualPng.Encode(image);
            Assert.Greater(png.Length, 20);
            var decoded = VisualPng.Decode(png, 2, 2);
            CollectionAssert.AreEqual(image.Pixels, decoded.Pixels);
            Assert.Throws<InvalidDataException>(() => VisualPng.Decode(png, 1, 2));
            Assert.Throws<InvalidDataException>(() => VisualPng.Decode(png.Concat(new byte[] { 0 }).ToArray(), 2, 2));
            Assert.Throws<InvalidDataException>(() => VisualPng.Decode(png.Take(png.Length - 3).ToArray(), 2, 2));
            byte[] crcTampered = (byte[])png.Clone();
            crcTampered[29] ^= 1;
            Assert.Throws<InvalidDataException>(() => VisualPng.Decode(crcTampered, 2, 2));

            var fourByFour = new VisualRgbaImage(4, 4, new byte[4 * 4 * 4]);
            for(int y = 0; y < 4; y++)
            {
                for(int x = 0; x < 4; x++)
                {
                    int p = (y * 4 + x) * 4;
                    if(y < 2 && x < 2) { fourByFour.Pixels[p] = 200; fourByFour.Pixels[p + 3] = 255; }
                    else if(y < 2) { fourByFour.Pixels[p + 1] = 100; fourByFour.Pixels[p + 3] = 127; }
                    else if(x < 2) { fourByFour.Pixels[p + 2] = 50; fourByFour.Pixels[p + 3] = 255; }
                    else { fourByFour.Pixels[p] = 250; fourByFour.Pixels[p + 1] = 250; fourByFour.Pixels[p + 2] = 250; fourByFour.Pixels[p + 3] = 255; }
                }
            }
            var down = VisualImageMath.FitDownscale(fourByFour, 2);
            Assert.AreEqual(2, down.Width);
            Assert.AreEqual(2, down.Height);
            CollectionAssert.AreEqual(new byte[] {
                200, 0, 0, 255, 0, 100, 0, 127,
                0, 0, 50, 255, 250, 250, 250, 255
            }, down.Pixels);
            Assert.AreEqual(4, VisualImageMath.FitDownscale(fourByFour, 10).Width);
            Assert.AreEqual(2, VisualImageMath.FitDownscale(Solid(8, 4, 1, 2, 3), 4).Height);

            Assert.AreEqual(0, VisualImageMath.AverageLuma(Solid(2, 2, 0, 0, 0)));
            Assert.AreEqual(255, VisualImageMath.AverageLuma(Solid(2, 2, 255, 255, 255)));
            Assert.AreEqual(54, VisualImageMath.AverageLuma(Solid(1, 1, 255, 0, 0)));

            var before = Solid(10, 10, 10, 20, 30);
            var after = new VisualRgbaImage(10, 10, (byte[])before.Pixels.Clone());
            after.Pixels[(3 * 10 + 4) * 4] = 60;
            var minor = VisualImageMath.Diff(before, after, 0);
            Assert.IsTrue(minor.dimensionsMatch);
            Assert.AreEqual(1, minor.changedPixels);
            Assert.AreEqual(.01, minor.changedRatio, 1e-9);
            Assert.AreEqual(50.0 / 400.0, minor.meanAbsDelta, 1e-9);
            Assert.AreEqual("minor-change", minor.classification);
            Assert.IsTrue(minor.hasChangeBounds);
            Assert.AreEqual(4, minor.changeX);
            Assert.AreEqual(3, minor.changeY);
            Assert.AreEqual(1, minor.changeWidth);
            Assert.AreEqual(1, minor.changeHeight);
            Assert.AreEqual(50, minor.maxChannelDelta);
            Assert.AreEqual("identical", VisualImageMath.Diff(before, after, 50).classification);
            Assert.AreEqual("substantial-change", VisualImageMath.Diff(before, Solid(10, 10, 200, 200, 200), 0).classification);
            var mismatch = VisualImageMath.Diff(before, Solid(2, 2, 1, 2, 3), 0);
            Assert.IsFalse(mismatch.dimensionsMatch);
            Assert.AreEqual("dimensions-differ", mismatch.classification);
            Assert.AreEqual(-1, mismatch.changedPixels);
            Assert.AreEqual(-1.0, mismatch.changedRatio);
            Assert.Throws<ArgumentOutOfRangeException>(() => VisualImageMath.Diff(before, after, 256));
            Assert.AreEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                VisualCaptureHash.Sha256Hex(Encoding.UTF8.GetBytes("abc")));
        }

        [Test]
        public void VisualCaptureStorePersistsBoundedEvidenceAndVerifiesOperations()
        {
            string root = TempRoot("store");
            try
            {
                var utc = new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);
                var beforeImage = Solid(10, 10, 100, 0, 0);
                var afterImage = new VisualRgbaImage(10, 10, (byte[])beforeImage.Pixels.Clone());
                afterImage.Pixels[(2 * 10 + 3) * 4] = 140;
                string beforeId = SessionId(1), afterId = SessionId(2);
                var before = CreateSession(root, beforeId, "before", utc, beforeImage);
                var after = CreateSession(root, afterId, "after", utc.AddMinutes(1), afterImage);

                var staging = TutorVisualCaptureStore.BeginStaging(root, SessionId(3),
                    new VisualCaptureRequest { label = "discard", frameCount = 1, intervalSeconds = .25f, maxDimension = 128 }, "test-1.0", utc);
                Assert.AreEqual(0, staging.CapturedFrameCount);
                Assert.IsTrue(TutorVisualCaptureStore.DiscardStaging(root, staging));
                Assert.IsFalse(Directory.Exists(staging.StagingPath));
                Assert.Throws<InvalidOperationException>(() => TutorVisualCaptureStore.AppendFrame(root, staging, Solid(2, 2, 1, 2, 3), 0));

                var incomplete = TutorVisualCaptureStore.BeginStaging(root, SessionId(4),
                    new VisualCaptureRequest { label = "incomplete", frameCount = 2, intervalSeconds = .25f, maxDimension = 128 }, "test-1.0", utc);
                Assert.Throws<InvalidOperationException>(() => TutorVisualCaptureStore.Commit(root, incomplete, utc.AddSeconds(1)));
                Assert.Throws<InvalidOperationException>(() => TutorVisualCaptureStore.AppendFrame(root, incomplete, Solid(129, 1, 1, 2, 3), 0));
                Assert.IsTrue(TutorVisualCaptureStore.DiscardStaging(root, incomplete));

                var summary = TutorVisualCaptureStore.GetSummary(root, beforeId);
                Assert.AreEqual("before", summary.label);
                Assert.AreEqual(1, summary.frameCount);
                Assert.AreEqual(10, summary.width);
                Assert.AreEqual(10, summary.height);
                Assert.AreEqual(before.totalBytes, summary.totalBytes);
                var list = TutorVisualCaptureStore.List(root, 8);
                Assert.AreEqual(2, list.Length);
                Assert.AreEqual(afterId, list[0].sessionId);
                Assert.AreEqual(beforeId, list[1].sessionId);

                var frame = TutorVisualCaptureStore.GetFrame(root, beforeId, 0);
                Assert.IsTrue(frame.hashVerified && frame.pngVerified && frame.readOnly && frame.bounded);
                byte[] expectedPng = TutorVisualCaptureStore.GetFrameBytes(root, beforeId, 0);
                Assert.AreEqual(before.frames[0].sha256, VisualCaptureHash.Sha256Hex(expectedPng));
                CollectionAssert.AreEqual(expectedPng, Convert.FromBase64String(frame.base64));
                CollectionAssert.AreEqual(beforeImage.Pixels, VisualPng.Decode(expectedPng, 128, 128).Pixels);
                Assert.LessOrEqual(frame.base64.Length, TutorVisualCaptureLimits.MaxFrameBase64Chars);

                var replay = TutorVisualCaptureStore.Replay(root, afterId);
                Assert.IsTrue(replay.verified && replay.verifiedOnly && replay.readOnly && replay.bounded);
                Assert.IsFalse(replay.inputReplay);
                Assert.IsFalse(replay.progressMutation);
                Assert.AreEqual(1, replay.frames.Length);
                Assert.IsTrue(replay.frames[0].hashVerified && replay.frames[0].pngVerified);
                Assert.IsFalse(replay.frames[0].hasPrevious);

                var comparison = TutorVisualCaptureStore.Compare(root, beforeId, 0, afterId, 0, 0);
                Assert.IsTrue(comparison.dimensionsMatch);
                Assert.AreEqual("minor-change", comparison.classification);
                Assert.AreEqual(1, comparison.changedPixels);
                Assert.AreEqual(40, comparison.maxChannelDelta);
                Assert.AreEqual(.01, comparison.changedRatio, 1e-9);
                Assert.AreEqual(3, comparison.changeX);
                Assert.AreEqual(2, comparison.changeY);
                Assert.AreEqual("identical", TutorVisualCaptureStore.Compare(root, beforeId, 0, afterId, 0, 40).classification);
                Assert.Throws<ArgumentOutOfRangeException>(() => TutorVisualCaptureStore.Compare(root, beforeId, 0, afterId, 0, 256));

                string json = VisualCaptureManifestJson.Serialize(before);
                Assert.IsFalse(json.Contains(root));
                Assert.IsFalse(json.Contains(":\\\\"));
                Assert.Throws<InvalidDataException>(() => VisualCaptureManifestJson.ParseAndValidate(json.Replace("\"backgroundCapture\":false", "\"backgroundCapture\":true"), beforeId));
                Assert.Throws<InvalidDataException>(() => VisualCaptureManifestJson.ParseAndValidate(json.Replace("\"relativePath\":\"frames/000.png\"", "\"relativePath\":\"../escape.png\""), beforeId));
                Assert.Throws<InvalidDataException>(() => VisualCaptureManifestJson.ParseAndValidate(json + " {}", beforeId));
                Assert.Throws<InvalidDataException>(() => VisualCaptureManifestJson.ParseAndValidate("{\"schema\":\"a\",\"schema\":\"b\"}", beforeId));

                var manifestPath = Path.Combine(root, beforeId, "manifest.json");
                string originalManifest = File.ReadAllText(manifestPath);
                File.WriteAllText(manifestPath, originalManifest.Replace(beforeId, afterId));
                Assert.Throws<InvalidDataException>(() => TutorVisualCaptureStore.GetSummary(root, beforeId));
                File.WriteAllText(manifestPath, originalManifest);

                string framePath = Path.Combine(root, beforeId, "frames", "000.png");
                byte[] originalFrame = File.ReadAllBytes(framePath);
                byte[] tampered = (byte[])originalFrame.Clone();
                tampered[tampered.Length - 5] ^= 0x55;
                File.WriteAllBytes(framePath, tampered);
                Assert.Throws<InvalidDataException>(() => TutorVisualCaptureStore.GetFrame(root, beforeId, 0));
                Assert.Throws<InvalidDataException>(() => TutorVisualCaptureStore.GetFrameBytes(root, beforeId, 0));
                Assert.Throws<InvalidDataException>(() => TutorVisualCaptureStore.Replay(root, beforeId));
                Assert.Throws<InvalidDataException>(() => TutorVisualCaptureStore.Compare(root, beforeId, 0, afterId, 0, 0));
                File.WriteAllBytes(framePath, originalFrame);

                Assert.Throws<ArgumentException>(() => TutorVisualCaptureStore.GetSummary(root, "../escape"));
                Assert.Throws<ArgumentException>(() => TutorVisualCaptureStore.GetFrame(root, "../escape", 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => TutorVisualCaptureStore.GetFrame(root, beforeId, 1));
            }
            finally { DeleteRoot(root); }
        }

        [Test]
        public void VisualCaptureStoreRetainsAndRecoversBoundEndpointsSafely()
        {
            string root = TempRoot("retention");
            try
            {
                var utc = new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);
                for(int n = 1; n <= 5; n++)
                    CreateSession(root, SessionId(n), "session-" + n, utc.AddMinutes(n), Solid(8, 8, (byte)(n * 20), 5, 6));
                var list = TutorVisualCaptureStore.List(root, 8);
                Assert.AreEqual(4, list.Length);
                Assert.AreEqual(SessionId(5), list[0].sessionId);
                Assert.AreEqual(SessionId(2), list[3].sessionId);
                Assert.IsFalse(Directory.Exists(Path.Combine(root, SessionId(1))));
                Assert.Throws<InvalidDataException>(() => TutorVisualCaptureStore.GetSummary(root, SessionId(1)));

                string missingRoot = Path.Combine(root, "missing");
                var missing = TutorVisualCaptureStore.RecoverStale(missingRoot, utc);
                Assert.AreEqual(0, missing.scannedEntries);
                Assert.IsFalse(Directory.Exists(missingRoot));

                var stale = TutorVisualCaptureStore.BeginStaging(root, SessionId(6),
                    new VisualCaptureRequest { label = "stale", frameCount = 1, intervalSeconds = .25f, maxDimension = 128 }, "test-1.0", utc);
                TutorVisualCaptureStore.AppendFrame(root, stale, Solid(4, 4, 3, 4, 5), 0);
                string corruptDir = Path.Combine(root, SessionId(7));
                Directory.CreateDirectory(Path.Combine(corruptDir, "frames"));
                File.WriteAllText(Path.Combine(corruptDir, "manifest.json"), "not json");
                File.WriteAllBytes(Path.Combine(corruptDir, "frames", "000.png"), new byte[] { 1, 2, 3 });
                string unsafeCorrupt = Path.Combine(root, SessionId(8));
                Directory.CreateDirectory(unsafeCorrupt);
                File.WriteAllText(Path.Combine(unsafeCorrupt, "manifest.json"), "not json");
                File.WriteAllText(Path.Combine(unsafeCorrupt, "user-notes.txt"), "keep");
                File.WriteAllText(Path.Combine(root, "unrelated.txt"), "keep");

                var before = SnapshotFiles(root);
                TutorVisualCaptureStore.List(root, 8);
                TutorVisualCaptureStore.GetSummary(root, SessionId(5));
                TutorVisualCaptureStore.Replay(root, SessionId(5));
                CollectionAssert.AreEqual(before, SnapshotFiles(root));
                Assert.IsTrue(Directory.Exists(stale.StagingPath));
                Assert.IsTrue(Directory.Exists(corruptDir));

                var recovery = TutorVisualCaptureStore.RecoverStale(root, utc.AddHours(1));
                Assert.AreEqual(1, recovery.removedStaging);
                Assert.AreEqual(1, recovery.removedCorrupt);
                Assert.IsFalse(Directory.Exists(stale.StagingPath));
                Assert.IsFalse(Directory.Exists(corruptDir));
                Assert.IsTrue(Directory.Exists(unsafeCorrupt));
                Assert.IsTrue(File.Exists(Path.Combine(root, "unrelated.txt")));
                Assert.IsTrue(recovery.retainedSessionIds.Contains(SessionId(5)));
                Assert.IsFalse(recovery.retainedSessionIds.Contains(SessionId(8)));
                Assert.IsFalse(recovery.items.Any(i => i.Contains(root)));
                Assert.IsFalse(recovery.limitations.Any(i => i.Contains(root)));
                Assert.AreEqual(4, TutorVisualCaptureStore.List(root, 8).Length);
            }
            finally { DeleteRoot(root); }
        }

        private static List<string> SnapshotFiles(string root)
        {
            var result = new List<string>();
            foreach(string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
                result.Add(file + ":" + Convert.ToBase64String(File.ReadAllBytes(file)));
            return result;
        }
    }
}
