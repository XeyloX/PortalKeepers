using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TutorStudy
{
    public static class TutorVisualCaptureLimits
    {
        public const string Schema = "tutor-visual-capture-1";
        public const string ReplaySchema = "tutor-visual-replay-1";
        public const string ComparisonSchema = "tutor-visual-capture-compare-1";
        public const string FrameSchema = "tutor-visual-capture-frame-1";
        public const int MaxFramesPerSession = 8;
        public const float MinIntervalSeconds = .1f, MaxIntervalSeconds = 5f;
        public const double MaxSessionRequestSeconds = 10.0, MaxCaptureTimeoutSeconds = 15.0;
        public const int MinDimension = 128, MaxDimension = 1024, DefaultDimension = 640;
        public const int MaxFrameBytes = 1500000, MaxSessionBytes = 6000000, MaxStoreBytes = 12000000;
        public const int MaxRetainedSessions = 4, MaxListResults = 8, MaxRecoveryEntries = 256, MaxListScanEntries = 64;
        public const int MaxManifestBytes = 65536, MaxLabelChars = 80, MaxFrameBase64Chars = 2000000;
        public const int MaxSourceDimension = 4096, MaxSourcePixels = 9000000;
        public const int MaxItems = 160, MaxLimitations = 8, MaxTextChars = 320;
        public const double MinorChangeRatioThreshold = .05;
    }

    [Serializable]
    public sealed class VisualCaptureRequest
    {
        public string label = "";
        public int frameCount = 1;
        public float intervalSeconds = .25f;
        public int maxDimension = 640;
    }

    public static class TutorVisualCapturePolicy
    {
        public static VisualCaptureRequest ValidateRequest(VisualCaptureRequest request)
        {
            if(request == null) throw new ArgumentException("A visual capture request is required.", nameof(request));
            string rawLabel = request.label ?? "";
            if(rawLabel.Length > TutorVisualCaptureLimits.MaxLabelChars)
                throw new ArgumentException("Capture label exceeds the character limit.", nameof(request));
            for(int i = 0; i < rawLabel.Length; i++)
            {
                char c = rawLabel[i];
                if(c < 32 || c == 127)
                    throw new ArgumentException("Capture label contains control characters.", nameof(request));
                if(c == '/' || c == '\\')
                    throw new ArgumentException("Capture label cannot contain path separators.", nameof(request));
            }
            var builder = new StringBuilder(rawLabel.Length);
            bool pendingSpace = false;
            for(int i = 0; i < rawLabel.Length; i++)
            {
                char c = rawLabel[i];
                if(char.IsWhiteSpace(c))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }
                if(pendingSpace)
                {
                    builder.Append(' ');
                    pendingSpace = false;
                }
                builder.Append(c);
            }
            string label = builder.ToString();
            if(label.Length == 0) label = "capture";
            if(label.Length > TutorVisualCaptureLimits.MaxLabelChars)
                throw new ArgumentException("Capture label exceeds the character limit.", nameof(request));

            int frameCount = request.frameCount;
            if(frameCount < 1 || frameCount > TutorVisualCaptureLimits.MaxFramesPerSession)
                throw new ArgumentException("Capture frameCount must be between 1 and 8.", nameof(request));
            float interval = request.intervalSeconds;
            if(float.IsNaN(interval) || float.IsInfinity(interval) ||
               interval < TutorVisualCaptureLimits.MinIntervalSeconds || interval > TutorVisualCaptureLimits.MaxIntervalSeconds)
                throw new ArgumentException("Capture intervalSeconds must be between 0.1 and 5 seconds.", nameof(request));
            double span = (frameCount - 1) * (double)interval;
            if(span > TutorVisualCaptureLimits.MaxSessionRequestSeconds + 1e-4)
                throw new ArgumentException("Capture request duration must not exceed 10 seconds.", nameof(request));
            int maxDimension = request.maxDimension;
            if(maxDimension < TutorVisualCaptureLimits.MinDimension || maxDimension > TutorVisualCaptureLimits.MaxDimension)
                throw new ArgumentException("Capture maxDimension must be between 128 and 1024.", nameof(request));
            return new VisualCaptureRequest {
                label = label,
                frameCount = frameCount,
                intervalSeconds = interval,
                maxDimension = maxDimension
            };
        }

        public static void ValidateStart(bool approved, bool playing, bool paused, bool focused, bool busy)
        {
            if(!approved) throw new InvalidOperationException("Explicit approval required for Game view capture.");
            if(busy) throw new InvalidOperationException("A visual capture session is already active.");
            if(!playing || paused) throw new InvalidOperationException("Visual capture requires unpaused Play mode.");
            if(!focused) throw new InvalidOperationException("Visual capture requires the focused Game view; background and desktop capture are disabled.");
        }

        public static bool IsValidSessionId(string sessionId)
        {
            if(sessionId == null || sessionId.Length != 28) return false;
            if(sessionId[0] != 'v' || sessionId[1] != 'c' || sessionId[2] != '-' ||
               sessionId[11] != 'T' || sessionId[18] != 'Z' || sessionId[19] != '-') return false;
            for(int i = 3; i <= 10; i++) if(sessionId[i] < '0' || sessionId[i] > '9') return false;
            for(int i = 12; i <= 17; i++) if(sessionId[i] < '0' || sessionId[i] > '9') return false;
            for(int i = 20; i <= 27; i++)
            {
                char c = sessionId[i];
                if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        public static string CreateSessionId(DateTime utcNow)
        {
            DateTime utc = utcNow.Kind == DateTimeKind.Local ? utcNow.ToUniversalTime() :
                utcNow.Kind == DateTimeKind.Utc ? utcNow : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
            string stamp = utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            return "vc-" + stamp + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }
    }

    [Serializable]
    public sealed class VisualFrameMetadata
    {
        public int index, width, height, bytes, averageLuma;
        public float elapsedSeconds;
        public string format = "png", relativePath, sha256;
    }

    [Serializable]
    public sealed class VisualCaptureManifest
    {
        public string schema = TutorVisualCaptureLimits.Schema, version, sessionId, label, status = "complete";
        public string createdAtUtc, completedAtUtc;
        public bool approved = true, focusedOnly = true, backgroundCapture = false, bounded = true, progressMutation = false;
        public int frameCount, requestedFrameCount, maxDimension, totalBytes;
        public float intervalSeconds;
        public string[] items, limitations;
        public VisualFrameMetadata[] frames;
    }

    [Serializable]
    public sealed class VisualCaptureSessionSummary
    {
        public string schema = TutorVisualCaptureLimits.Schema, version, sessionId, label, createdAtUtc, completedAtUtc;
        public int frameCount, width, height, totalBytes, maxDimension;
        public float intervalSeconds;
    }

    [Serializable]
    public sealed class VisualCaptureReplayFrame
    {
        public bool hasPrevious, hashVerified, pngVerified;
        public int index, width, height, bytes, averageLuma;
        public int changedPixelsFromPrevious, maxChannelDeltaFromPrevious;
        public float elapsedSeconds;
        public double changedRatioFromPrevious, meanAbsDeltaFromPrevious;
        public string sha256, relativePath;
        public bool hasChangeBoundsFromPrevious;
        public int changeXFromPrevious, changeYFromPrevious, changeWidthFromPrevious, changeHeightFromPrevious;
    }

    [Serializable]
    public sealed class VisualCaptureReplay
    {
        public string schema = TutorVisualCaptureLimits.ReplaySchema, version, status = "verified";
        public string sessionId, label, createdAtUtc, completedAtUtc;
        public bool readOnly = true, bounded = true, verified, verifiedOnly = true, inputReplay = false, progressMutation = false;
        public int frameCount, totalBytes;
        public string[] items, limitations;
        public VisualCaptureReplayFrame[] frames;
    }

    [Serializable]
    public sealed class VisualCaptureComparison
    {
        public string schema = TutorVisualCaptureLimits.ComparisonSchema, version, status = "compared";
        public string beforeSessionId, afterSessionId, beforeLabel, afterLabel, beforeSha256, afterSha256, classification;
        public bool readOnly = true, bounded = true, progressMutation = false, dimensionsMatch, hasChangeBounds;
        public int beforeFrameIndex, afterFrameIndex, beforeWidth, beforeHeight, afterWidth, afterHeight, tolerance;
        public int beforeBytes, afterBytes, changedPixels, maxChannelDelta;
        public int changeX, changeY, changeWidth, changeHeight;
        public double changedRatio, meanAbsDelta;
        public string[] items, limitations;
    }

    [Serializable]
    public sealed class VisualCaptureFrameResult
    {
        public string schema = TutorVisualCaptureLimits.FrameSchema, version, sessionId, frameFormat = "png", sha256, base64;
        public bool readOnly = true, bounded = true, hashVerified = true, pngVerified = true, progressMutation = false;
        public int frameIndex, width, height, bytes;
        public float elapsedSeconds;
        public string[] items, limitations;
    }

    public sealed class VisualCaptureStaging
    {
        public string SessionId { get; internal set; }
        public string CreatedAtUtc { get; internal set; }
        public string StagingPath { get; internal set; }
        public int CapturedFrameCount { get { return frames.Count; } }
        public long TotalFrameBytes { get; internal set; }

        internal string RootFull;
        internal string Version;
        internal VisualCaptureRequest Request;
        internal readonly List<VisualFrameMetadata> frames = new List<VisualFrameMetadata>();
        internal bool HasLastElapsed;
        internal double LastElapsedSeconds;
        internal bool Committed;
        internal bool Discarded;
    }

    [Serializable]
    public sealed class VisualCaptureCommitResult
    {
        public VisualCaptureManifest manifest;
        public string[] prunedSessionIds, retainedSessionIds;
        public long retainedBytes;
        public string[] warnings;
    }

    public sealed class VisualCaptureRecoveryResult
    {
        public int scannedEntries;
        public bool truncated;
        public int removedStaging, removedCorrupt;
        public string[] removedSessionIds = Array.Empty<string>(), retainedSessionIds = Array.Empty<string>();
        public string[] items = Array.Empty<string>(), limitations = Array.Empty<string>();
        public long retainedBytes;
    }

    public static class VisualCaptureManifestJson
    {
        public static string Serialize(VisualCaptureManifest manifest)
        {
            if(manifest == null) throw new ArgumentNullException(nameof(manifest));
            var sb = new StringBuilder(4096);
            sb.Append("{\"schema\":"); AppendString(sb, manifest.schema);
            sb.Append(",\"version\":"); AppendString(sb, manifest.version);
            sb.Append(",\"sessionId\":"); AppendString(sb, manifest.sessionId);
            sb.Append(",\"label\":"); AppendString(sb, manifest.label);
            sb.Append(",\"status\":"); AppendString(sb, manifest.status);
            sb.Append(",\"createdAtUtc\":"); AppendString(sb, manifest.createdAtUtc);
            sb.Append(",\"completedAtUtc\":"); AppendString(sb, manifest.completedAtUtc);
            sb.Append(",\"approved\":").Append(manifest.approved ? "true" : "false");
            sb.Append(",\"focusedOnly\":").Append(manifest.focusedOnly ? "true" : "false");
            sb.Append(",\"backgroundCapture\":").Append(manifest.backgroundCapture ? "true" : "false");
            sb.Append(",\"bounded\":").Append(manifest.bounded ? "true" : "false");
            sb.Append(",\"progressMutation\":").Append(manifest.progressMutation ? "true" : "false");
            sb.Append(",\"frameCount\":").Append(manifest.frameCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"requestedFrameCount\":").Append(manifest.requestedFrameCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"maxDimension\":").Append(manifest.maxDimension.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalBytes\":").Append(manifest.totalBytes.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"intervalSeconds\":").Append(FormatFloat(manifest.intervalSeconds));
            sb.Append(",\"items\":");
            AppendStringArray(sb, manifest.items);
            sb.Append(",\"limitations\":");
            AppendStringArray(sb, manifest.limitations);
            sb.Append(",\"frames\":[");
            if(manifest.frames != null)
            {
                for(int i = 0; i < manifest.frames.Length; i++)
                {
                    if(i > 0) sb.Append(',');
                    var frame = manifest.frames[i];
                    if(frame == null) throw InvalidManifest();
                    sb.Append("{\"index\":").Append(frame.index.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"width\":").Append(frame.width.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"height\":").Append(frame.height.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"format\":"); AppendString(sb, frame.format);
                    sb.Append(",\"relativePath\":"); AppendString(sb, frame.relativePath);
                    sb.Append(",\"bytes\":").Append(frame.bytes.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"elapsedSeconds\":").Append(FormatFloat(frame.elapsedSeconds));
                    sb.Append(",\"averageLuma\":").Append(frame.averageLuma.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"sha256\":"); AppendString(sb, frame.sha256);
                    sb.Append('}');
                }
            }
            sb.Append("]}");
            string json = sb.ToString();
            if(json.Length > TutorVisualCaptureLimits.MaxManifestBytes) throw InvalidManifest();
            ParseAndValidate(json, manifest.sessionId);
            return json;
        }

        public static VisualCaptureManifest ParseAndValidate(string json, string expectedSessionId)
        {
            try
            {
                if(json == null || json.Length > TutorVisualCaptureLimits.MaxManifestBytes) throw InvalidManifest();
                if(!TutorVisualCapturePolicy.IsValidSessionId(expectedSessionId)) throw InvalidManifest();
                object rootValue = new JsonReader(json).Parse();
                var root = rootValue as Dictionary<string, object>;
                if(root == null) throw InvalidManifest();

                string schema = RequireString(root, "schema");
                if(schema != TutorVisualCaptureLimits.Schema) throw InvalidManifest();
                string version = RequireString(root, "version");
                if(version.Length < 1 || version.Length > 64 || HasControl(version)) throw InvalidManifest();
                string sessionId = RequireString(root, "sessionId");
                if(sessionId != expectedSessionId || !TutorVisualCapturePolicy.IsValidSessionId(sessionId)) throw InvalidManifest();
                string label = RequireString(root, "label");
                string normalizedLabel;
                try
                {
                    normalizedLabel = TutorVisualCapturePolicy.ValidateRequest(new VisualCaptureRequest {
                        label = label, frameCount = 1, intervalSeconds = .25f, maxDimension = 128
                    }).label;
                }
                catch(ArgumentException) { throw InvalidManifest(); }
                if(normalizedLabel != label) throw InvalidManifest();
                string status = RequireString(root, "status");
                if(status != "complete") throw InvalidManifest();
                string createdText = RequireString(root, "createdAtUtc");
                string completedText = RequireString(root, "completedAtUtc");
                DateTime created, completed;
                if(!TryParseUtc(createdText, out created) || !TryParseUtc(completedText, out completed) || completed < created)
                    throw InvalidManifest();
                if(RequireBool(root, "approved") != true) throw InvalidManifest();
                if(RequireBool(root, "focusedOnly") != true) throw InvalidManifest();
                if(RequireBool(root, "backgroundCapture") != false) throw InvalidManifest();
                if(RequireBool(root, "bounded") != true) throw InvalidManifest();
                if(RequireBool(root, "progressMutation") != false) throw InvalidManifest();
                int frameCount = RequireInt(root, "frameCount");
                int requestedFrameCount = RequireInt(root, "requestedFrameCount");
                if(requestedFrameCount < 1 || requestedFrameCount > TutorVisualCaptureLimits.MaxFramesPerSession ||
                   frameCount != requestedFrameCount) throw InvalidManifest();
                int maxDimension = RequireInt(root, "maxDimension");
                if(maxDimension < TutorVisualCaptureLimits.MinDimension || maxDimension > TutorVisualCaptureLimits.MaxDimension)
                    throw InvalidManifest();
                int totalBytes = RequireInt(root, "totalBytes");
                if(totalBytes < 1 || totalBytes > TutorVisualCaptureLimits.MaxSessionBytes) throw InvalidManifest();
                float interval = (float)RequireNumber(root, "intervalSeconds");
                if(float.IsNaN(interval) || float.IsInfinity(interval) ||
                   interval < TutorVisualCaptureLimits.MinIntervalSeconds || interval > TutorVisualCaptureLimits.MaxIntervalSeconds)
                    throw InvalidManifest();
                if((requestedFrameCount - 1) * (double)interval > TutorVisualCaptureLimits.MaxSessionRequestSeconds + 1e-4)
                    throw InvalidManifest();

                string[] items = RequireStringArray(root, "items", TutorVisualCaptureLimits.MaxItems);
                string[] limitations = RequireStringArray(root, "limitations", TutorVisualCaptureLimits.MaxLimitations);
                if(items.Length < 1) throw InvalidManifest();
                var framesArray = RequireArray(root, "frames");
                if(framesArray.Count != frameCount) throw InvalidManifest();
                var frames = new VisualFrameMetadata[frameCount];
                long byteSum = 0;
                float previousElapsed = 0;
                for(int i = 0; i < frameCount; i++)
                {
                    var fo = framesArray[i] as Dictionary<string, object>;
                    if(fo == null) throw InvalidManifest();
                    int index = RequireInt(fo, "index");
                    if(index != i) throw InvalidManifest();
                    int width = RequireInt(fo, "width");
                    int height = RequireInt(fo, "height");
                    if(width < 1 || width > maxDimension || height < 1 || height > maxDimension) throw InvalidManifest();
                    if(RequireString(fo, "format") != "png") throw InvalidManifest();
                    string relativePath = RequireString(fo, "relativePath");
                    if(relativePath != "frames/" + i.ToString("000", CultureInfo.InvariantCulture) + ".png") throw InvalidManifest();
                    int bytes = RequireInt(fo, "bytes");
                    if(bytes < 1 || bytes > TutorVisualCaptureLimits.MaxFrameBytes) throw InvalidManifest();
                    float elapsed = (float)RequireNumber(fo, "elapsedSeconds");
                    if(float.IsNaN(elapsed) || float.IsInfinity(elapsed) || elapsed < 0 ||
                       elapsed > TutorVisualCaptureLimits.MaxCaptureTimeoutSeconds) throw InvalidManifest();
                    if(i > 0 && elapsed < previousElapsed) throw InvalidManifest();
                    previousElapsed = elapsed;
                    int averageLuma = RequireInt(fo, "averageLuma");
                    if(averageLuma < 0 || averageLuma > 255) throw InvalidManifest();
                    string sha256 = RequireString(fo, "sha256");
                    if(!IsLowerHex(sha256, 64)) throw InvalidManifest();
                    byteSum += bytes;
                    frames[i] = new VisualFrameMetadata {
                        index = index, width = width, height = height, format = "png", relativePath = relativePath,
                        bytes = bytes, elapsedSeconds = elapsed, averageLuma = averageLuma, sha256 = sha256
                    };
                }
                if(byteSum != totalBytes || byteSum > TutorVisualCaptureLimits.MaxSessionBytes) throw InvalidManifest();
                return new VisualCaptureManifest {
                    schema = schema, version = version, sessionId = sessionId, label = label, status = status,
                    createdAtUtc = createdText, completedAtUtc = completedText,
                    approved = true, focusedOnly = true, backgroundCapture = false, bounded = true, progressMutation = false,
                    frameCount = frameCount, requestedFrameCount = requestedFrameCount, maxDimension = maxDimension,
                    totalBytes = totalBytes, intervalSeconds = interval, items = items, limitations = limitations, frames = frames
                };
            }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw InvalidManifest(); }
        }

        internal static InvalidDataException InvalidManifest()
        {
            return new InvalidDataException("Visual capture manifest is invalid.");
        }

        internal static bool HasControl(string text)
        {
            if(text == null) return true;
            for(int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if(c < 32 || c == 127) return true;
            }
            return false;
        }

        private static bool TryParseUtc(string text, out DateTime value)
        {
            value = default(DateTime);
            if(string.IsNullOrEmpty(text) || text.Length > 64) return false;
            DateTime parsed;
            if(!DateTime.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                return false;
            if(parsed.Kind != DateTimeKind.Utc) return false;
            value = parsed;
            return true;
        }

        private static bool IsLowerHex(string text, int length)
        {
            if(text == null || text.Length != length) return false;
            for(int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        private static object Require(Dictionary<string, object> obj, string key)
        {
            object value;
            if(!obj.TryGetValue(key, out value)) throw InvalidManifest();
            if(value == null) throw InvalidManifest();
            return value;
        }

        private static string RequireString(Dictionary<string, object> obj, string key)
        {
            string value = Require(obj, key) as string;
            if(value == null) throw InvalidManifest();
            return value;
        }

        private static bool RequireBool(Dictionary<string, object> obj, string key)
        {
            object value = Require(obj, key);
            if(!(value is bool)) throw InvalidManifest();
            return (bool)value;
        }

        private static double RequireNumber(Dictionary<string, object> obj, string key)
        {
            object value = Require(obj, key);
            if(!(value is double)) throw InvalidManifest();
            double number = (double)value;
            if(double.IsNaN(number) || double.IsInfinity(number)) throw InvalidManifest();
            return number;
        }

        private static int RequireInt(Dictionary<string, object> obj, string key)
        {
            double number = RequireNumber(obj, key);
            if(Math.Floor(number) != number || number < int.MinValue || number > int.MaxValue) throw InvalidManifest();
            return (int)number;
        }

        private static List<object> RequireArray(Dictionary<string, object> obj, string key)
        {
            var value = Require(obj, key) as List<object>;
            if(value == null) throw InvalidManifest();
            return value;
        }

        private static string[] RequireStringArray(Dictionary<string, object> obj, string key, int maxCount)
        {
            var list = RequireArray(obj, key);
            if(list.Count > maxCount) throw InvalidManifest();
            var result = new string[list.Count];
            for(int i = 0; i < list.Count; i++)
            {
                string text = list[i] as string;
                if(text == null || text.Length > TutorVisualCaptureLimits.MaxTextChars || HasControl(text))
                    throw InvalidManifest();
                result[i] = text;
            }
            return result;
        }

        private static string FormatFloat(float value)
        {
            return value.ToString("G9", CultureInfo.InvariantCulture);
        }

        private static void AppendStringArray(StringBuilder sb, string[] values)
        {
            sb.Append('[');
            if(values != null)
            {
                for(int i = 0; i < values.Length; i++)
                {
                    if(i > 0) sb.Append(',');
                    AppendString(sb, values[i]);
                }
            }
            sb.Append(']');
        }

        private static void AppendString(StringBuilder sb, string value)
        {
            if(value == null) { sb.Append("null"); return; }
            sb.Append('"');
            for(int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch(c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if(c < 32 || c > 126)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private sealed class JsonReader
        {
            private readonly string text;
            private int pos;
            private int depth;
            private const int MaxDepth = 16;

            public JsonReader(string text) { this.text = text; }

            public object Parse()
            {
                SkipWhitespace();
                object value = ParseValue();
                SkipWhitespace();
                if(pos != text.Length) throw InvalidManifest();
                return value;
            }

            private object ParseValue()
            {
                if(++depth > MaxDepth) throw InvalidManifest();
                try
                {
                    SkipWhitespace();
                    if(pos >= text.Length) throw InvalidManifest();
                    char c = text[pos];
                    object value;
                    if(c == '{') value = ParseObject();
                    else if(c == '[') value = ParseArray();
                    else if(c == '"') value = ParseString();
                    else if(c == 't') { ExpectLiteral("true"); value = true; }
                    else if(c == 'f') { ExpectLiteral("false"); value = false; }
                    else if(c == 'n') { ExpectLiteral("null"); value = null; }
                    else if(c == '-' || (c >= '0' && c <= '9')) value = ParseNumber();
                    else throw InvalidManifest();
                    return value;
                }
                finally { depth--; }
            }

            private Dictionary<string, object> ParseObject()
            {
                pos++; // {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if(pos < text.Length && text[pos] == '}') { pos++; return result; }
                while(true)
                {
                    SkipWhitespace();
                    if(pos >= text.Length || text[pos] != '"') throw InvalidManifest();
                    string key = ParseString();
                    if(result.ContainsKey(key)) throw InvalidManifest();
                    SkipWhitespace();
                    if(pos >= text.Length || text[pos] != ':') throw InvalidManifest();
                    pos++;
                    result[key] = ParseValue();
                    SkipWhitespace();
                    if(pos >= text.Length) throw InvalidManifest();
                    if(text[pos] == ',') { pos++; continue; }
                    if(text[pos] == '}') { pos++; return result; }
                    throw InvalidManifest();
                }
            }

            private List<object> ParseArray()
            {
                pos++; // [
                var result = new List<object>();
                SkipWhitespace();
                if(pos < text.Length && text[pos] == ']') { pos++; return result; }
                while(true)
                {
                    result.Add(ParseValue());
                    SkipWhitespace();
                    if(pos >= text.Length) throw InvalidManifest();
                    if(text[pos] == ',') { pos++; continue; }
                    if(text[pos] == ']') { pos++; return result; }
                    throw InvalidManifest();
                }
            }

            private string ParseString()
            {
                pos++; // opening quote
                var sb = new StringBuilder();
                while(pos < text.Length)
                {
                    char c = text[pos++];
                    if(c == '"') return sb.ToString();
                    if(c < 32) throw InvalidManifest();
                    if(c == '\\')
                    {
                        if(pos >= text.Length) throw InvalidManifest();
                        char esc = text[pos++];
                        switch(esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                char code = ParseHex4();
                                if(char.IsHighSurrogate(code))
                                {
                                    if(pos + 1 >= text.Length || text[pos] != '\\' || text[pos + 1] != 'u') throw InvalidManifest();
                                    pos += 2;
                                    char low = ParseHex4();
                                    if(!char.IsLowSurrogate(low)) throw InvalidManifest();
                                    sb.Append(code).Append(low);
                                }
                                else if(char.IsLowSurrogate(code)) throw InvalidManifest();
                                else sb.Append(code);
                                break;
                            default: throw InvalidManifest();
                        }
                        continue;
                    }
                    if(char.IsHighSurrogate(c))
                    {
                        if(pos >= text.Length) throw InvalidManifest();
                        char low = text[pos++];
                        if(!char.IsLowSurrogate(low)) throw InvalidManifest();
                        sb.Append(c).Append(low);
                        continue;
                    }
                    if(char.IsLowSurrogate(c)) throw InvalidManifest();
                    sb.Append(c);
                }
                throw InvalidManifest();
            }

            private char ParseHex4()
            {
                if(pos + 4 > text.Length) throw InvalidManifest();
                int value = 0;
                for(int i = 0; i < 4; i++)
                {
                    char c = text[pos++];
                    int digit;
                    if(c >= '0' && c <= '9') digit = c - '0';
                    else if(c >= 'a' && c <= 'f') digit = c - 'a' + 10;
                    else if(c >= 'A' && c <= 'F') digit = c - 'A' + 10;
                    else throw InvalidManifest();
                    value = (value << 4) | digit;
                }
                return (char)value;
            }

            private double ParseNumber()
            {
                int start = pos;
                if(text[pos] == '-') pos++;
                if(pos >= text.Length) throw InvalidManifest();
                if(text[pos] == '0') { pos++; if(pos < text.Length && text[pos] >= '0' && text[pos] <= '9') throw InvalidManifest(); }
                else if(text[pos] >= '1' && text[pos] <= '9') { while(pos < text.Length && text[pos] >= '0' && text[pos] <= '9') pos++; }
                else throw InvalidManifest();
                if(pos < text.Length && text[pos] == '.')
                {
                    pos++;
                    if(pos >= text.Length || text[pos] < '0' || text[pos] > '9') throw InvalidManifest();
                    while(pos < text.Length && text[pos] >= '0' && text[pos] <= '9') pos++;
                }
                if(pos < text.Length && (text[pos] == 'e' || text[pos] == 'E'))
                {
                    pos++;
                    if(pos < text.Length && (text[pos] == '+' || text[pos] == '-')) pos++;
                    if(pos >= text.Length || text[pos] < '0' || text[pos] > '9') throw InvalidManifest();
                    while(pos < text.Length && text[pos] >= '0' && text[pos] <= '9') pos++;
                }
                double value;
                if(!double.TryParse(text.Substring(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                   double.IsNaN(value) || double.IsInfinity(value)) throw InvalidManifest();
                return value;
            }

            private void ExpectLiteral(string literal)
            {
                if(pos + literal.Length > text.Length || string.CompareOrdinal(text, pos, literal, 0, literal.Length) != 0)
                    throw InvalidManifest();
                pos += literal.Length;
            }

            private void SkipWhitespace()
            {
                while(pos < text.Length)
                {
                    char c = text[pos];
                    if(c == ' ' || c == '\t' || c == '\n' || c == '\r') pos++;
                    else break;
                }
            }
        }
    }

    public static class TutorVisualCaptureStore
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static StringComparison PathComparison
        {
            get { return Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal; }
        }

        private sealed class SessionRecord
        {
            public VisualCaptureManifest Manifest;
            public long Footprint;
            public DateTime CompletedAt;
        }

        public static string DefaultRootPath(string dataPath)
        {
            if(string.IsNullOrWhiteSpace(dataPath)) throw new ArgumentException("An Application.dataPath value is required.", nameof(dataPath));
            return Path.GetFullPath(Path.Combine(dataPath, "../Library/TutorStudy/VisualCaptures"));
        }

        public static VisualCaptureStaging BeginStaging(string root, string sessionId, VisualCaptureRequest request, string version, DateTime utcNow)
        {
            string rootFull = NormalizeRoot(root);
            RequireSessionId(sessionId);
            var normalized = TutorVisualCapturePolicy.ValidateRequest(request);
            if(string.IsNullOrWhiteSpace(version) || version.Length > 64 || VisualCaptureManifestJson.HasControl(version))
                throw new ArgumentException("A valid visual capture version is required.", nameof(version));
            string stagingPath = ResolveUnderRoot(rootFull, sessionId + ".staging");
            bool created = false;
            try
            {
                EnsureRootWritable(rootFull);
                if(Directory.Exists(stagingPath) || File.Exists(stagingPath))
                    throw new InvalidOperationException("A visual capture staging directory already exists.");
                Directory.CreateDirectory(stagingPath);
                created = true;
                string framesPath = Path.Combine(stagingPath, "frames");
                Directory.CreateDirectory(framesPath);
                if(IsReparse(stagingPath) || IsReparse(framesPath))
                    throw new InvalidOperationException("Visual capture staging cannot use reparse points.");
                DateTime utc = ToUtc(utcNow);
                return new VisualCaptureStaging {
                    SessionId = sessionId,
                    CreatedAtUtc = utc.ToString("O", CultureInfo.InvariantCulture),
                    StagingPath = stagingPath,
                    RootFull = rootFull,
                    Version = version,
                    Request = normalized,
                    TotalFrameBytes = 0
                };
            }
            catch(InvalidOperationException) { if(created) TryDeleteOwnedTree(stagingPath, true); throw; }
            catch(ArgumentException) { if(created) TryDeleteOwnedTree(stagingPath, true); throw; }
            catch(Exception) { if(created) TryDeleteOwnedTree(stagingPath, true); throw new InvalidOperationException("Visual capture staging could not be created."); }
        }

        public static VisualFrameMetadata AppendFrame(string root, VisualCaptureStaging session, VisualRgbaImage image, double elapsedSeconds)
        {
            if(session == null) throw new InvalidOperationException("A visual capture staging session is required.");
            if(session.Committed || session.Discarded) throw new InvalidOperationException("Visual capture staging session is no longer active.");
            string rootFull = NormalizeRoot(root);
            if(!string.Equals(rootFull, session.RootFull, PathComparison))
                throw new InvalidOperationException("Visual capture staging belongs to a different store.");
            if(session.frames.Count >= session.Request.frameCount)
                throw new InvalidOperationException("Visual capture frame limit reached.");
            if(image == null) throw new InvalidOperationException("A captured image is required.");
            if(image.Width < 1 || image.Height < 1 || image.Width > session.Request.maxDimension || image.Height > session.Request.maxDimension)
                throw new InvalidOperationException("Captured image exceeds the session dimension bound.");
            if(double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0 ||
               elapsedSeconds > TutorVisualCaptureLimits.MaxCaptureTimeoutSeconds)
                throw new InvalidOperationException("Captured frame timing is out of bounds.");
            if(session.HasLastElapsed && elapsedSeconds < session.LastElapsedSeconds)
                throw new InvalidOperationException("Captured frame timing must be nondecreasing.");
            string tempPath = null;
            try
            {
                byte[] png;
                try { png = VisualPng.Encode(image); }
                catch(Exception) { throw new InvalidOperationException("Captured frame could not be encoded."); }
                if(png.Length < 1 || png.Length > TutorVisualCaptureLimits.MaxFrameBytes)
                    throw new InvalidOperationException("Captured frame exceeds the byte limit.");
                if(session.TotalFrameBytes + png.Length > TutorVisualCaptureLimits.MaxSessionBytes)
                    throw new InvalidOperationException("Visual capture session exceeds the byte limit.");
                int index = session.frames.Count;
                string framesPath = ResolveUnderRoot(rootFull, session.SessionId + ".staging", "frames");
                RequireRegularDirectory(framesPath);
                string fileName = index.ToString("000", CultureInfo.InvariantCulture) + ".png";
                string destination = ResolveUnderRoot(framesPath, fileName);
                if(File.Exists(destination) || Directory.Exists(destination))
                    throw new InvalidOperationException("Visual capture frame already exists.");
                tempPath = destination + ".tmp-" + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(tempPath, png);
                if(IsReparse(tempPath)) throw new InvalidOperationException("Visual capture frame cannot use a reparse point.");
                File.Move(tempPath, destination);
                tempPath = null;
                var metadata = new VisualFrameMetadata {
                    index = index,
                    width = image.Width,
                    height = image.Height,
                    format = "png",
                    relativePath = "frames/" + fileName,
                    bytes = png.Length,
                    elapsedSeconds = (float)elapsedSeconds,
                    averageLuma = VisualImageMath.AverageLuma(image),
                    sha256 = VisualCaptureHash.Sha256Hex(png)
                };
                session.frames.Add(metadata);
                session.TotalFrameBytes += png.Length;
                session.LastElapsedSeconds = elapsedSeconds;
                session.HasLastElapsed = true;
                return metadata;
            }
            catch(InvalidOperationException) { TryDeleteFile(tempPath); throw; }
            catch(ArgumentException) { TryDeleteFile(tempPath); throw; }
            catch(Exception) { TryDeleteFile(tempPath); throw new InvalidOperationException("Visual capture frame could not be stored."); }
        }

        public static VisualCaptureCommitResult Commit(string root, VisualCaptureStaging session, DateTime utcNow)
        {
            if(session == null) throw new InvalidOperationException("A visual capture staging session is required.");
            if(session.Committed || session.Discarded) throw new InvalidOperationException("Visual capture staging session is no longer active.");
            string rootFull = NormalizeRoot(root);
            if(!string.Equals(rootFull, session.RootFull, PathComparison))
                throw new InvalidOperationException("Visual capture staging belongs to a different store.");
            if(session.frames.Count != session.Request.frameCount)
                throw new InvalidOperationException("Visual capture session is incomplete.");
            string manifestTemp = null;
            try
            {
                string stagingPath = ResolveUnderRoot(rootFull, session.SessionId + ".staging");
                if(!string.Equals(stagingPath, session.StagingPath, PathComparison))
                    throw new InvalidOperationException("Visual capture staging path is invalid.");
                RequireRegularDirectory(stagingPath);
                DateTime created = DateTime.ParseExact(session.CreatedAtUtc, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                DateTime completed = ToUtc(utcNow);
                if(completed < created) completed = created;
                string completedText = completed.ToString("O", CultureInfo.InvariantCulture);
                var framesArray = session.frames.ToArray();
                var items = BuildManifestItems(session, framesArray);
                var limitations = BuildManifestLimitations();
                var manifest = new VisualCaptureManifest {
                    schema = TutorVisualCaptureLimits.Schema,
                    version = session.Version,
                    sessionId = session.SessionId,
                    label = session.Request.label,
                    status = "complete",
                    createdAtUtc = session.CreatedAtUtc,
                    completedAtUtc = completedText,
                    approved = true,
                    focusedOnly = true,
                    backgroundCapture = false,
                    bounded = true,
                    progressMutation = false,
                    frameCount = framesArray.Length,
                    requestedFrameCount = session.Request.frameCount,
                    maxDimension = session.Request.maxDimension,
                    totalBytes = checked((int)session.TotalFrameBytes),
                    intervalSeconds = session.Request.intervalSeconds,
                    items = items,
                    limitations = limitations,
                    frames = framesArray
                };
                string json = VisualCaptureManifestJson.Serialize(manifest);
                if(json.Length > TutorVisualCaptureLimits.MaxManifestBytes)
                    throw new InvalidOperationException("Visual capture manifest exceeds the size bound.");
                string manifestPath = Path.Combine(stagingPath, "manifest.json");
                if(File.Exists(manifestPath) || Directory.Exists(manifestPath))
                    throw new InvalidOperationException("Visual capture manifest already exists.");
                manifestTemp = manifestPath + ".tmp-" + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(manifestTemp, StrictUtf8.GetBytes(json));
                if(IsReparse(manifestTemp)) throw new InvalidOperationException("Visual capture manifest cannot use a reparse point.");
                File.Move(manifestTemp, manifestPath);
                manifestTemp = null;

                string finalPath = ResolveUnderRoot(rootFull, session.SessionId);
                if(Directory.Exists(finalPath) || File.Exists(finalPath))
                    throw new InvalidOperationException("Visual capture session already exists.");
                Directory.Move(stagingPath, finalPath);
                session.Committed = true;

                var result = new VisualCaptureCommitResult {
                    manifest = manifest,
                    prunedSessionIds = Array.Empty<string>(),
                    retainedSessionIds = new[] { session.SessionId },
                    retainedBytes = manifest.totalBytes + StrictUtf8.GetByteCount(json),
                    warnings = Array.Empty<string>()
                };
                try
                {
                    var pruned = new List<string>();
                    var retained = new List<string>();
                    var warnings = new List<string>();
                    long retainedBytes;
                    PruneRetention(rootFull, session.SessionId, pruned, retained, out retainedBytes, warnings);
                    result.prunedSessionIds = pruned.ToArray();
                    result.retainedSessionIds = retained.ToArray();
                    result.retainedBytes = retainedBytes;
                    result.warnings = warnings.ToArray();
                }
                catch(Exception)
                {
                    var warnings = new List<string>();
                    warnings.Add("Visual capture retention cleanup was incomplete.");
                    result.warnings = warnings.ToArray();
                }
                return result;
            }
            catch(InvalidOperationException) { TryDeleteFile(manifestTemp); throw; }
            catch(ArgumentException) { TryDeleteFile(manifestTemp); throw; }
            catch(Exception) { TryDeleteFile(manifestTemp); throw new InvalidOperationException("Visual capture session could not be published."); }
        }

        public static bool DiscardStaging(string root, VisualCaptureStaging session)
        {
            if(session == null) throw new ArgumentNullException(nameof(session));
            if(session.Committed) throw new InvalidOperationException("A committed visual capture session cannot be discarded as staging.");
            string rootFull = NormalizeRoot(root);
            if(!string.Equals(rootFull, session.RootFull, PathComparison))
                throw new InvalidOperationException("Visual capture staging belongs to a different store.");
            if(session.Discarded) return !Directory.Exists(session.StagingPath);
            session.Discarded = true;
            if(!Directory.Exists(session.StagingPath)) return true;
            return TryDeleteOwnedTree(session.StagingPath, true);
        }

        public static VisualCaptureRecoveryResult RecoverStale(string root, DateTime utcNow)
        {
            string rootFull = NormalizeRoot(root);
            var result = new VisualCaptureRecoveryResult {
                removedSessionIds = Array.Empty<string>(),
                retainedSessionIds = Array.Empty<string>(),
                limitations = Array.Empty<string>(),
                items = Array.Empty<string>()
            };
            var limitations = new List<string>();
            if(!Directory.Exists(rootFull))
            {
                result.items = new[] { "recovery=no-store;scanned=0;truncated=false;removedStaging=0;removedCorrupt=0;removedPruned=0;retained=0" };
                return result;
            }
            try
            {
                RequireRegularDirectory(rootFull);
                string[] entries;
                bool truncated;
                BoundedEntries(rootFull, TutorVisualCaptureLimits.MaxRecoveryEntries, out entries, out truncated);
                result.scannedEntries = entries.Length;
                result.truncated = truncated;
                if(truncated) AddUnique(limitations, "Recovery scan was truncated at the bounded entry count.");
                var removedIds = new List<string>();
                bool skippedReparse = false;
                foreach(string entry in entries)
                {
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(entry); }
                    catch(Exception) { AddUnique(limitations, "Recovery skipped an unreadable entry."); continue; }
                    if((attributes & FileAttributes.ReparsePoint) != 0) { skippedReparse = true; continue; }
                    string name = Path.GetFileName(entry);
                    if((attributes & FileAttributes.Directory) != 0)
                    {
                        if(name.EndsWith(".staging", StringComparison.Ordinal) && name.Length == 36)
                        {
                            string prefix = name.Substring(0, 28);
                            if(TutorVisualCapturePolicy.IsValidSessionId(prefix))
                            {
                                if(TryDeleteOwnedTree(entry, true))
                                {
                                    result.removedStaging++;
                                    AddUnique(removedIds, prefix);
                                }
                                else AddUnique(limitations, "Recovery left an unsafe or locked staging directory in place.");
                            }
                        }
                        else if(TutorVisualCapturePolicy.IsValidSessionId(name))
                        {
                            SessionRecord record;
                            if(TryLoadStructural(rootFull, name, out record)) continue;
                            if(TryDeleteOwnedTree(entry, false))
                            {
                                result.removedCorrupt++;
                                AddUnique(removedIds, name);
                            }
                            else AddUnique(limitations, "Recovery left an invalid session directory in place because its layout was unsafe.");
                        }
                    }
                }
                if(skippedReparse) AddUnique(limitations, "Recovery skipped reparse points without following them.");
                var pruned = new List<string>();
                var retained = new List<string>();
                var warnings = new List<string>();
                long retainedBytes;
                PruneRetention(rootFull, null, pruned, retained, out retainedBytes, warnings);
                foreach(string id in pruned) AddUnique(removedIds, id);
                foreach(string warning in warnings) AddUnique(limitations, warning);
                result.removedSessionIds = removedIds.ToArray();
                result.retainedSessionIds = retained.ToArray();
                result.retainedBytes = retainedBytes;
                result.items = new[] {
                    "recovery=scanned=" + result.scannedEntries.ToString(CultureInfo.InvariantCulture) +
                        ";truncated=" + (result.truncated ? "true" : "false") +
                        ";removedStaging=" + result.removedStaging.ToString(CultureInfo.InvariantCulture) +
                        ";removedCorrupt=" + result.removedCorrupt.ToString(CultureInfo.InvariantCulture) +
                        ";removedPruned=" + pruned.Count.ToString(CultureInfo.InvariantCulture) +
                        ";retained=" + retained.Count.ToString(CultureInfo.InvariantCulture),
                    "recovery.policy=maintenanceOnly=true;stagingAndInvalidSessionsRemoved=true;unrelatedEntriesPreserved=true;reparsePointsSkipped=true"
                };
                result.limitations = TrimLimitations(limitations);
                return result;
            }
            catch(ArgumentException) { throw; }
            catch(Exception) { throw new InvalidOperationException("Visual capture store recovery failed."); }
        }

        public static VisualCaptureSessionSummary[] List(string root, int limit = 4)
        {
            if(limit < 1 || limit > TutorVisualCaptureLimits.MaxListResults)
                throw new ArgumentOutOfRangeException(nameof(limit));
            try
            {
                string rootFull = NormalizeRoot(root);
                if(!Directory.Exists(rootFull)) return Array.Empty<VisualCaptureSessionSummary>();
                RequireRegularDirectory(rootFull);
                string[] entries;
                bool truncated;
                BoundedEntries(rootFull, TutorVisualCaptureLimits.MaxListScanEntries, out entries, out truncated);
                var records = new List<SessionRecord>();
                foreach(string entry in entries)
                {
                    string name = Path.GetFileName(entry);
                    if(!TutorVisualCapturePolicy.IsValidSessionId(name)) continue;
                    SessionRecord record;
                    if(TryLoadStructural(rootFull, name, out record)) records.Add(record);
                }
                SortRecords(records);
                int count = Math.Min(limit, records.Count);
                var result = new VisualCaptureSessionSummary[count];
                for(int i = 0; i < count; i++) result[i] = BuildSummary(records[i].Manifest);
                return result;
            }
            catch(ArgumentException) { throw; }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw StoreInvalid(); }
        }

        public static VisualCaptureSessionSummary GetSummary(string root, string sessionId)
        {
            RequireSessionId(sessionId);
            try
            {
                string rootFull = NormalizeRoot(root);
                RequireReadableRoot(rootFull);
                SessionRecord record;
                if(!TryLoadStructural(rootFull, sessionId, out record)) throw StoreInvalid();
                return BuildSummary(record.Manifest);
            }
            catch(ArgumentException) { throw; }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw StoreInvalid(); }
        }

        public static byte[] GetFrameBytes(string root, string sessionId, int frameIndex)
        {
            RequireSessionId(sessionId);
            try
            {
                string rootFull = NormalizeRoot(root);
                RequireReadableRoot(rootFull);
                SessionRecord record;
                if(!TryLoadStructural(rootFull, sessionId, out record)) throw StoreInvalid();
                ValidateFrameIndex(frameIndex, record.Manifest.frameCount);
                VisualRgbaImage ignored;
                return ReadVerifiedFrame(rootFull, record.Manifest, frameIndex, out ignored);
            }
            catch(ArgumentException) { throw; }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw StoreInvalid(); }
        }

        public static VisualCaptureFrameResult GetFrame(string root, string sessionId, int frameIndex)
        {
            RequireSessionId(sessionId);
            try
            {
                string rootFull = NormalizeRoot(root);
                RequireReadableRoot(rootFull);
                SessionRecord record;
                if(!TryLoadStructural(rootFull, sessionId, out record)) throw StoreInvalid();
                ValidateFrameIndex(frameIndex, record.Manifest.frameCount);
                VisualRgbaImage decoded;
                byte[] bytes = ReadVerifiedFrame(rootFull, record.Manifest, frameIndex, out decoded);
                int base64Length = ((bytes.Length + 2) / 3) * 4;
                if(base64Length > TutorVisualCaptureLimits.MaxFrameBase64Chars)
                    throw new InvalidDataException("Visual capture frame evidence exceeds the size bound.");
                var meta = record.Manifest.frames[frameIndex];
                return new VisualCaptureFrameResult {
                    schema = TutorVisualCaptureLimits.FrameSchema,
                    version = record.Manifest.version,
                    sessionId = sessionId,
                    frameIndex = frameIndex,
                    frameFormat = "png",
                    width = meta.width,
                    height = meta.height,
                    bytes = bytes.Length,
                    elapsedSeconds = meta.elapsedSeconds,
                    sha256 = meta.sha256,
                    base64 = Convert.ToBase64String(bytes),
                    readOnly = true,
                    bounded = true,
                    hashVerified = true,
                    pngVerified = true,
                    progressMutation = false,
                    items = new[] {
                        "visual.frame.schema=" + TutorVisualCaptureLimits.FrameSchema,
                        "visual.frame.id=" + sessionId + "#" + frameIndex.ToString(CultureInfo.InvariantCulture) + ";format=png;width=" +
                            meta.width.ToString(CultureInfo.InvariantCulture) + ";height=" + meta.height.ToString(CultureInfo.InvariantCulture) +
                            ";bytes=" + bytes.Length.ToString(CultureInfo.InvariantCulture) +
                            ";elapsedSeconds=" + meta.elapsedSeconds.ToString("F2", CultureInfo.InvariantCulture),
                        "visual.frame.policy=readOnly=true;bounded=true;hashVerified=true;pngVerified=true;progressMutation=false;localOnly=true"
                    },
                    limitations = new[] {
                        "Frame evidence comes from an explicitly approved, focused Game view capture and may contain game content.",
                        "The image is a bounded base64 PNG payload; consuming surfaces must not dump the payload into bounded text output."
                    }
                };
            }
            catch(ArgumentException) { throw; }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw StoreInvalid(); }
        }

        public static VisualCaptureReplay Replay(string root, string sessionId)
        {
            RequireSessionId(sessionId);
            try
            {
                string rootFull = NormalizeRoot(root);
                RequireReadableRoot(rootFull);
                SessionRecord record;
                if(!TryLoadStructural(rootFull, sessionId, out record)) throw StoreInvalid();
                var manifest = record.Manifest;
                var frames = new VisualCaptureReplayFrame[manifest.frameCount];
                VisualRgbaImage previous = null;
                for(int i = 0; i < manifest.frameCount; i++)
                {
                    VisualRgbaImage decoded;
                    ReadVerifiedFrame(rootFull, manifest, i, out decoded);
                    var meta = manifest.frames[i];
                    var replayFrame = new VisualCaptureReplayFrame {
                        hasPrevious = i > 0,
                        hashVerified = true,
                        pngVerified = true,
                        index = meta.index,
                        width = meta.width,
                        height = meta.height,
                        bytes = meta.bytes,
                        averageLuma = meta.averageLuma,
                        elapsedSeconds = meta.elapsedSeconds,
                        sha256 = meta.sha256,
                        relativePath = meta.relativePath,
                        changedPixelsFromPrevious = 0,
                        maxChannelDeltaFromPrevious = 0,
                        changedRatioFromPrevious = 0,
                        meanAbsDeltaFromPrevious = 0,
                        hasChangeBoundsFromPrevious = false
                    };
                    if(i > 0)
                    {
                        var diff = VisualImageMath.Diff(previous, decoded, 0);
                        replayFrame.changedPixelsFromPrevious = diff.changedPixels;
                        replayFrame.maxChannelDeltaFromPrevious = diff.maxChannelDelta;
                        replayFrame.changedRatioFromPrevious = diff.changedRatio;
                        replayFrame.meanAbsDeltaFromPrevious = diff.meanAbsDelta;
                        replayFrame.hasChangeBoundsFromPrevious = diff.hasChangeBounds;
                        replayFrame.changeXFromPrevious = diff.changeX;
                        replayFrame.changeYFromPrevious = diff.changeY;
                        replayFrame.changeWidthFromPrevious = diff.changeWidth;
                        replayFrame.changeHeightFromPrevious = diff.changeHeight;
                    }
                    frames[i] = replayFrame;
                    previous = decoded;
                }
                return new VisualCaptureReplay {
                    schema = TutorVisualCaptureLimits.ReplaySchema,
                    version = manifest.version,
                    status = "verified",
                    sessionId = manifest.sessionId,
                    label = manifest.label,
                    createdAtUtc = manifest.createdAtUtc,
                    completedAtUtc = manifest.completedAtUtc,
                    readOnly = true,
                    bounded = true,
                    verified = true,
                    verifiedOnly = true,
                    inputReplay = false,
                    progressMutation = false,
                    frameCount = manifest.frameCount,
                    totalBytes = manifest.totalBytes,
                    items = new[] {
                        "visual.replay.schema=" + TutorVisualCaptureLimits.ReplaySchema,
                        "visual.replay.status=verified;sessionId=" + manifest.sessionId +
                            ";frames=" + manifest.frameCount.ToString(CultureInfo.InvariantCulture) +
                            ";totalBytes=" + manifest.totalBytes.ToString(CultureInfo.InvariantCulture),
                        "visual.replay.policy=readOnly=true;bounded=true;verifiedOnly=true;sha256Verified=true;pngDecoded=true;inputReplay=false;progressMutation=false;localOnly=true"
                    },
                    limitations = new[] {
                        "Replay reads and re-verifies stored PNG evidence only; it does not replay input, reconstruct game state or prove gameplay behavior.",
                        "Frame differences are descriptive pixel measurements and do not judge gameplay correctness, visual quality, accessibility or mastery.",
                        "Stored frames may contain game content; keep evidence local to authorized review and do not transfer it over a network."
                    },
                    frames = frames
                };
            }
            catch(ArgumentException) { throw; }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw StoreInvalid(); }
        }

        public static VisualCaptureComparison Compare(string root, string beforeSessionId, int beforeFrame, string afterSessionId, int afterFrame, int tolerance = 0)
        {
            RequireSessionId(beforeSessionId);
            RequireSessionId(afterSessionId);
            if(tolerance < 0 || tolerance > 255) throw new ArgumentOutOfRangeException(nameof(tolerance));
            try
            {
                string rootFull = NormalizeRoot(root);
                RequireReadableRoot(rootFull);
                SessionRecord beforeRecord, afterRecord;
                if(!TryLoadStructural(rootFull, beforeSessionId, out beforeRecord)) throw StoreInvalid();
                if(!TryLoadStructural(rootFull, afterSessionId, out afterRecord)) throw StoreInvalid();
                ValidateFrameIndex(beforeFrame, beforeRecord.Manifest.frameCount);
                ValidateFrameIndex(afterFrame, afterRecord.Manifest.frameCount);
                VisualRgbaImage beforeImage, afterImage;
                byte[] beforeBytes = ReadVerifiedFrame(rootFull, beforeRecord.Manifest, beforeFrame, out beforeImage);
                byte[] afterBytes = ReadVerifiedFrame(rootFull, afterRecord.Manifest, afterFrame, out afterImage);
                var diff = VisualImageMath.Diff(beforeImage, afterImage, tolerance);
                var beforeMeta = beforeRecord.Manifest.frames[beforeFrame];
                var afterMeta = afterRecord.Manifest.frames[afterFrame];
                return new VisualCaptureComparison {
                    schema = TutorVisualCaptureLimits.ComparisonSchema,
                    version = beforeRecord.Manifest.version,
                    status = "compared",
                    beforeSessionId = beforeSessionId,
                    afterSessionId = afterSessionId,
                    beforeLabel = beforeRecord.Manifest.label,
                    afterLabel = afterRecord.Manifest.label,
                    beforeSha256 = beforeMeta.sha256,
                    afterSha256 = afterMeta.sha256,
                    classification = diff.classification,
                    readOnly = true,
                    bounded = true,
                    progressMutation = false,
                    dimensionsMatch = diff.dimensionsMatch,
                    hasChangeBounds = diff.hasChangeBounds,
                    beforeFrameIndex = beforeFrame,
                    afterFrameIndex = afterFrame,
                    beforeWidth = diff.beforeWidth,
                    beforeHeight = diff.beforeHeight,
                    afterWidth = diff.afterWidth,
                    afterHeight = diff.afterHeight,
                    tolerance = tolerance,
                    beforeBytes = beforeBytes.Length,
                    afterBytes = afterBytes.Length,
                    changedPixels = diff.changedPixels,
                    maxChannelDelta = diff.maxChannelDelta,
                    changeX = diff.changeX,
                    changeY = diff.changeY,
                    changeWidth = diff.changeWidth,
                    changeHeight = diff.changeHeight,
                    changedRatio = diff.changedRatio,
                    meanAbsDelta = diff.meanAbsDelta,
                    items = new[] {
                        "visual.compare.schema=" + TutorVisualCaptureLimits.ComparisonSchema,
                        "visual.compare.pair=before=" + beforeSessionId + "#" + beforeFrame.ToString(CultureInfo.InvariantCulture) +
                            ";after=" + afterSessionId + "#" + afterFrame.ToString(CultureInfo.InvariantCulture) +
                            ";tolerance=" + tolerance.ToString(CultureInfo.InvariantCulture) +
                            ";classification=" + diff.classification,
                        "visual.compare.policy=readOnly=true;bounded=true;sha256Verified=true;pngDecoded=true;progressMutation=false;localOnly=true"
                    },
                    limitations = new[] {
                        "Compare reports pixel differences between two verified frames only; it does not judge gameplay correctness, visual quality, accessibility or learning mastery.",
                        "Tolerance is an absolute per-channel threshold; changed pixels are counted when any RGBA channel differs by more than the tolerance.",
                        "Stored frames may contain game content; keep evidence local to authorized review and do not transfer it over a network."
                    }
                };
            }
            catch(ArgumentException) { throw; }
            catch(InvalidDataException) { throw; }
            catch(Exception) { throw StoreInvalid(); }
        }

        private static string NormalizeRoot(string root)
        {
            if(string.IsNullOrWhiteSpace(root)) throw new ArgumentException("A visual capture store root is required.", nameof(root));
            string full;
            try { full = Path.GetFullPath(root); }
            catch(Exception) { throw new ArgumentException("A valid visual capture store root is required.", nameof(root)); }
            string pathRoot = Path.GetPathRoot(full);
            while(full.Length > (pathRoot == null ? 0 : pathRoot.Length) &&
                  (full.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ||
                   full.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)))
                full = full.Substring(0, full.Length - 1);
            return full;
        }

        private static string ResolveUnderRoot(string rootFull, params string[] parts)
        {
            string combined = rootFull;
            var cleanParts = new List<string>();
            foreach(string part in parts)
            {
                if(part == null) continue;
                cleanParts.Add(part);
            }
            string prefix = rootFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? rootFull :
                rootFull + Path.DirectorySeparatorChar;
            if(cleanParts.Count == 0) throw StoreInvalid();
            foreach(string part in cleanParts)
            {
                if(string.IsNullOrEmpty(part) || part == "." || part == ".." || part.IndexOf('/') >= 0 || part.IndexOf('\\') >= 0 ||
                   part.IndexOf('\0') >= 0) throw StoreInvalid();
                combined = Path.Combine(combined, part);
            }
            string full = Path.GetFullPath(combined);
            if(!full.StartsWith(prefix, PathComparison) || full == rootFull) throw StoreInvalid();
            return full;
        }

        private static void RequireSessionId(string sessionId)
        {
            if(!TutorVisualCapturePolicy.IsValidSessionId(sessionId))
                throw new ArgumentException("A valid visual capture session id is required.", nameof(sessionId));
        }

        private static void ValidateFrameIndex(int frameIndex, int frameCount)
        {
            if(frameIndex < 0 || frameIndex >= frameCount) throw new ArgumentOutOfRangeException(nameof(frameIndex));
        }

        private static InvalidDataException StoreInvalid()
        {
            return new InvalidDataException("Visual capture store data is invalid or unavailable.");
        }

        private static DateTime ToUtc(DateTime value)
        {
            if(value.Kind == DateTimeKind.Local) return value.ToUniversalTime();
            if(value.Kind == DateTimeKind.Utc) return value;
            return DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        private static bool IsReparse(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }

        private static void EnsureRootWritable(string rootFull)
        {
            if(File.Exists(rootFull)) throw new InvalidOperationException("Visual capture store root is not a directory.");
            if(!Directory.Exists(rootFull))
            {
                Directory.CreateDirectory(rootFull);
            }
            if(IsReparse(rootFull)) throw new InvalidOperationException("Visual capture store root cannot be a reparse point.");
        }

        private static void RequireRegularDirectory(string path)
        {
            if(!Directory.Exists(path)) throw StoreInvalid();
            FileAttributes attributes = File.GetAttributes(path);
            if((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
                throw StoreInvalid();
        }

        private static void RequireReadableRoot(string rootFull)
        {
            if(!Directory.Exists(rootFull)) throw StoreInvalid();
            RequireRegularDirectory(rootFull);
        }

        private static void TryDeleteFile(string path)
        {
            if(path == null) return;
            try { if(File.Exists(path)) File.Delete(path); } catch(Exception) { }
        }

        private static void AddUnique(List<string> list, string value)
        {
            if(string.IsNullOrEmpty(value)) return;
            if(!list.Contains(value)) list.Add(value);
        }

        private static string[] TrimLimitations(List<string> source)
        {
            var result = new List<string>();
            for(int i = 0; i < source.Count && result.Count < TutorVisualCaptureLimits.MaxLimitations; i++)
            {
                string value = source[i];
                if(value == null) continue;
                if(value.Length > TutorVisualCaptureLimits.MaxTextChars)
                    value = value.Substring(0, TutorVisualCaptureLimits.MaxTextChars);
                result.Add(value);
            }
            return result.ToArray();
        }

        private static void BoundedEntries(string directory, int maxEntries, out string[] entries, out bool truncated)
        {
            var list = new List<string>();
            bool more;
            try
            {
                using(var enumerator = Directory.EnumerateFileSystemEntries(directory).GetEnumerator())
                {
                    while(list.Count < maxEntries && enumerator.MoveNext()) list.Add(enumerator.Current);
                    more = enumerator.MoveNext();
                }
            }
            catch(Exception) { throw StoreInvalid(); }
            list.Sort(StringComparer.Ordinal);
            entries = list.ToArray();
            truncated = more;
        }

        private static byte[] ReadRegularFileBounded(string path, int maxBytes, int exactLength)
        {
            if(!File.Exists(path)) throw StoreInvalid();
            FileAttributes attributes = File.GetAttributes(path);
            if((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) throw StoreInvalid();
            var info = new FileInfo(path);
            long length = info.Length;
            if(length < 0 || length > maxBytes || (exactLength >= 0 && length != exactLength)) throw StoreInvalid();
            byte[] data = new byte[(int)length];
            using(var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if(exactLength >= 0 && stream.Length != exactLength) throw StoreInvalid();
                int offset = 0;
                while(offset < data.Length)
                {
                    int read = stream.Read(data, offset, data.Length - offset);
                    if(read <= 0) break;
                    offset += read;
                }
                if(offset != data.Length) throw StoreInvalid();
                if(stream.ReadByte() != -1) throw StoreInvalid();
            }
            return data;
        }

        private static bool TryLoadStructural(string rootFull, string sessionId, out SessionRecord record)
        {
            record = null;
            try
            {
                if(!TutorVisualCapturePolicy.IsValidSessionId(sessionId)) return false;
                string sessionPath = ResolveUnderRoot(rootFull, sessionId);
                if(!Directory.Exists(sessionPath)) return false;
                RequireRegularDirectory(sessionPath);
                string[] topEntries = Directory.GetFileSystemEntries(sessionPath);
                if(topEntries.Length != 2) return false;
                string manifestPath = null, framesPath = null;
                foreach(string entry in topEntries)
                {
                    string name = Path.GetFileName(entry);
                    if(name == "manifest.json")
                    {
                        if(manifestPath != null) return false;
                        manifestPath = entry;
                    }
                    else if(name == "frames")
                    {
                        if(framesPath != null) return false;
                        framesPath = entry;
                    }
                    else return false;
                }
                if(manifestPath == null || framesPath == null) return false;
                FileAttributes manifestAttributes = File.GetAttributes(manifestPath);
                if((manifestAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return false;
                RequireRegularDirectory(framesPath);
                var manifestInfo = new FileInfo(manifestPath);
                if(manifestInfo.Length < 1 || manifestInfo.Length > TutorVisualCaptureLimits.MaxManifestBytes) return false;
                byte[] manifestBytes = ReadRegularFileBounded(manifestPath, TutorVisualCaptureLimits.MaxManifestBytes, (int)manifestInfo.Length);
                string json;
                try { json = StrictUtf8.GetString(manifestBytes); }
                catch(Exception) { return false; }
                VisualCaptureManifest manifest;
                try { manifest = VisualCaptureManifestJson.ParseAndValidate(json, sessionId); }
                catch(Exception) { return false; }
                string[] frameEntries = Directory.GetFileSystemEntries(framesPath);
                if(frameEntries.Length != manifest.frameCount) return false;
                for(int i = 0; i < manifest.frameCount; i++)
                {
                    var frame = manifest.frames[i];
                    string expectedName = i.ToString("000", CultureInfo.InvariantCulture) + ".png";
                    string framePath = ResolveUnderRoot(framesPath, expectedName);
                    if(!File.Exists(framePath)) return false;
                    FileAttributes frameAttributes = File.GetAttributes(framePath);
                    if((frameAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return false;
                    var frameInfo = new FileInfo(framePath);
                    if(frameInfo.Length != frame.bytes) return false;
                }
                record = new SessionRecord {
                    Manifest = manifest,
                    Footprint = manifestInfo.Length + manifest.totalBytes,
                    CompletedAt = DateTime.ParseExact(manifest.completedAtUtc, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                };
                return true;
            }
            catch(Exception) { record = null; return false; }
        }

        private static byte[] ReadVerifiedFrame(string rootFull, VisualCaptureManifest manifest, int frameIndex, out VisualRgbaImage decoded)
        {
            decoded = null;
            var meta = manifest.frames[frameIndex];
            string framesPath = ResolveUnderRoot(rootFull, manifest.sessionId, "frames");
            RequireRegularDirectory(framesPath);
            string expectedName = frameIndex.ToString("000", CultureInfo.InvariantCulture) + ".png";
            if(meta.relativePath != "frames/" + expectedName) throw StoreInvalid();
            string framePath = ResolveUnderRoot(framesPath, expectedName);
            byte[] bytes = ReadRegularFileBounded(framePath, TutorVisualCaptureLimits.MaxFrameBytes, meta.bytes);
            if(VisualCaptureHash.Sha256Hex(bytes) != meta.sha256) throw StoreInvalid();
            VisualRgbaImage image;
            try { image = VisualPng.Decode(bytes, manifest.maxDimension, manifest.maxDimension); }
            catch(Exception) { throw StoreInvalid(); }
            if(image.Width != meta.width || image.Height != meta.height) throw StoreInvalid();
            if(VisualImageMath.AverageLuma(image) != meta.averageLuma) throw StoreInvalid();
            decoded = image;
            return bytes;
        }

        private static VisualCaptureSessionSummary BuildSummary(VisualCaptureManifest manifest)
        {
            var first = manifest.frames[0];
            return new VisualCaptureSessionSummary {
                schema = manifest.schema,
                version = manifest.version,
                sessionId = manifest.sessionId,
                label = manifest.label,
                createdAtUtc = manifest.createdAtUtc,
                completedAtUtc = manifest.completedAtUtc,
                frameCount = manifest.frameCount,
                width = first.width,
                height = first.height,
                totalBytes = manifest.totalBytes,
                maxDimension = manifest.maxDimension,
                intervalSeconds = manifest.intervalSeconds
            };
        }

        private static void SortRecords(List<SessionRecord> records)
        {
            records.Sort((a, b) =>
            {
                int byDate = b.CompletedAt.CompareTo(a.CompletedAt);
                if(byDate != 0) return byDate;
                return string.CompareOrdinal(b.Manifest.sessionId, a.Manifest.sessionId);
            });
        }

        private static List<SessionRecord> CollectRecords(string rootFull)
        {
            var records = new List<SessionRecord>();
            string[] entries;
            bool truncated;
            BoundedEntries(rootFull, TutorVisualCaptureLimits.MaxRecoveryEntries, out entries, out truncated);
            foreach(string entry in entries)
            {
                string name = Path.GetFileName(entry);
                if(!TutorVisualCapturePolicy.IsValidSessionId(name)) continue;
                SessionRecord record;
                if(TryLoadStructural(rootFull, name, out record)) records.Add(record);
            }
            SortRecords(records);
            return records;
        }

        private static void PruneRetention(string rootFull, string protectedSessionId, List<string> prunedIds, List<string> retainedIds,
            out long retainedBytes, List<string> warnings)
        {
            retainedBytes = 0;
            List<SessionRecord> records = CollectRecords(rootFull);
            var kept = new List<SessionRecord>();
            long keptBytes = 0;
            SessionRecord protectedRecord = null;
            if(protectedSessionId != null)
            {
                foreach(var record in records)
                {
                    if(record.Manifest.sessionId == protectedSessionId) { protectedRecord = record; break; }
                }
            }
            if(protectedRecord != null)
            {
                kept.Add(protectedRecord);
                keptBytes += protectedRecord.Footprint;
            }
            foreach(var record in records)
            {
                if(protectedRecord != null && ReferenceEquals(record, protectedRecord)) continue;
                if(kept.Count >= TutorVisualCaptureLimits.MaxRetainedSessions) break;
                if(keptBytes + record.Footprint > TutorVisualCaptureLimits.MaxStoreBytes) continue;
                kept.Add(record);
                keptBytes += record.Footprint;
            }
            foreach(var record in records)
            {
                if(kept.Contains(record)) continue;
                string directory = ResolveUnderRoot(rootFull, record.Manifest.sessionId);
                if(TryDeleteOwnedTree(directory, false))
                {
                    AddUnique(prunedIds, record.Manifest.sessionId);
                }
                else
                {
                    AddUnique(warnings, "Visual capture retention could not remove an old session directory.");
                    kept.Add(record);
                    keptBytes += record.Footprint;
                }
            }
            SortRecords(kept);
            retainedBytes = 0;
            foreach(var record in kept)
            {
                retainedIds.Add(record.Manifest.sessionId);
                retainedBytes += record.Footprint;
            }
        }

        private static bool IsAllowedPngName(string name, bool staging)
        {
            if(name.Length < 7) return false;
            if(!(name[0] >= '0' && name[0] <= '9' && name[1] >= '0' && name[1] <= '9' && name[2] >= '0' && name[2] <= '9')) return false;
            if(name[3] != '.' || name[4] != 'p' || name[5] != 'n' || name[6] != 'g') return false;
            if(name.Length == 7) return true;
            if(!staging) return false;
            const string suffix = ".tmp-";
            if(name.Length != 7 + suffix.Length + 32) return false;
            if(string.CompareOrdinal(name, 7, suffix, 0, suffix.Length) != 0) return false;
            for(int i = 12; i < name.Length; i++)
            {
                char c = name[i];
                if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        private static bool IsAllowedManifestName(string name, bool staging)
        {
            if(name == "manifest.json") return true;
            if(!staging) return false;
            const string prefix = "manifest.json.tmp-";
            if(name.Length != prefix.Length + 32) return false;
            if(string.CompareOrdinal(name, 0, prefix, 0, prefix.Length) != 0) return false;
            for(int i = prefix.Length; i < name.Length; i++)
            {
                char c = name[i];
                if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        // Deletes only a validated, owned visual-capture tree: manifest/temp files
        // and frames/{ddd}.png plus optional owned temp files. Never follows links
        // and never recursively deletes unknown entries.
        private static bool TryDeleteOwnedTree(string directoryPath, bool staging)
        {
            try
            {
                if(!Directory.Exists(directoryPath)) return true;
                FileAttributes dirAttributes = File.GetAttributes(directoryPath);
                if((dirAttributes & FileAttributes.Directory) == 0 || (dirAttributes & FileAttributes.ReparsePoint) != 0) return false;
                var topFiles = new List<string>();
                string framesPath = null;
                foreach(string entry in Directory.GetFileSystemEntries(directoryPath))
                {
                    string name = Path.GetFileName(entry);
                    FileAttributes attributes = File.GetAttributes(entry);
                    if((attributes & FileAttributes.ReparsePoint) != 0) return false;
                    if((attributes & FileAttributes.Directory) != 0)
                    {
                        if(name != "frames" || framesPath != null) return false;
                        framesPath = entry;
                    }
                    else
                    {
                        if(!IsAllowedManifestName(name, staging)) return false;
                        topFiles.Add(entry);
                    }
                }
                var frameFiles = new List<string>();
                if(framesPath != null)
                {
                    RequireRegularDirectory(framesPath);
                    foreach(string entry in Directory.GetFileSystemEntries(framesPath))
                    {
                        string name = Path.GetFileName(entry);
                        FileAttributes attributes = File.GetAttributes(entry);
                        if((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return false;
                        if(!IsAllowedPngName(name, staging)) return false;
                        frameFiles.Add(entry);
                    }
                }
                foreach(string file in frameFiles) File.Delete(file);
                if(framesPath != null) Directory.Delete(framesPath, false);
                foreach(string file in topFiles) File.Delete(file);
                Directory.Delete(directoryPath, false);
                return true;
            }
            catch(Exception) { return false; }
        }

        private static string[] BuildManifestItems(VisualCaptureStaging session, VisualFrameMetadata[] frames)
        {
            var items = new List<string> {
                "schema=" + TutorVisualCaptureLimits.Schema,
                "status=complete; sessionId=" + session.SessionId,
                "policy=approved=true; focusedOnly=true; backgroundCapture=false; bounded=true; progressMutation=false; localOnly=true",
                "limits=maxFrames=" + TutorVisualCaptureLimits.MaxFramesPerSession +
                    "; maxFrameBytes=" + TutorVisualCaptureLimits.MaxFrameBytes +
                    "; maxSessionBytes=" + TutorVisualCaptureLimits.MaxSessionBytes +
                    "; maxDimension=" + TutorVisualCaptureLimits.MaxDimension +
                    "; maxRetainedSessions=" + TutorVisualCaptureLimits.MaxRetainedSessions +
                    "; maxStoreBytes=" + TutorVisualCaptureLimits.MaxStoreBytes,
                "store=Library/TutorStudy/VisualCaptures; no network, telemetry, scene or progress writes"
            };
            for(int i = 0; i < frames.Length; i++)
            {
                var frame = frames[i];
                string line = "frame[" + i.ToString(CultureInfo.InvariantCulture) + "]=" + frame.relativePath +
                    "; " + frame.width.ToString(CultureInfo.InvariantCulture) + "x" + frame.height.ToString(CultureInfo.InvariantCulture) +
                    "; " + frame.bytes.ToString(CultureInfo.InvariantCulture) + "B" +
                    "; luma=" + frame.averageLuma.ToString(CultureInfo.InvariantCulture) +
                    "; sha256=" + frame.sha256;
                items.Add(line);
            }
            return items.ToArray();
        }

        private static string[] BuildManifestLimitations()
        {
            return new[] {
                "Capture is limited to an explicitly approved, focused Game view in unpaused Play mode; background, desktop, OS-window, clipboard and offscreen capture are disabled.",
                "Frames are lossless PNG captures taken at end of frame and stored locally with bounded frame count, dimensions, per-frame bytes, per-session bytes and retained store bytes.",
                "Replay re-hashes and re-decodes stored PNG evidence only; it does not replay input, reconstruct game state or prove gameplay behavior.",
                "Pixel differences describe changed pixels only; they do not judge gameplay correctness, visual quality, accessibility or learning mastery.",
                "Stored frames are local project evidence and may contain game content; keep them within authorized review and do not transfer them over a network."
            };
        }
    }
}
