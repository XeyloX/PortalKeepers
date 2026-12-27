using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // Bounded portable lesson sharing: validated JSON bundles with SHA-256
    // integrity, redacted previews and safe local Library handoff. Never writes
    // Assets/progress/saves, imports automatically or exposes hint text.
    public static class TutorLessonSharing
    {
        public const string Schema = "tutor-lesson-share-1";
        public const int MaxBundleChars = 90000, MaxSteps = 100, MaxAuthor = 48;

        [Serializable] public class Bundle
        {
            public string schema = Schema, version, lessonId, title, requires, author, exportedUtc, packJson, packSha256;
            public bool portable;
        }
        [Serializable] public class Preview
        {
            public string schema = Schema, version, lessonId, title, requires, author, packSha256, file, status;
            public int stepCount, hintCount;
            public bool valid, portable, bounded = true, hintsRedacted = true, progressMutation;
            public string[] issues, limitations, items;
        }

        public static Bundle CreateBundle(string lessonId, string author = "")
        {
            var pack = Lessons.FindPack(lessonId);
            var issues = TutorTeaching.ValidatePortable(pack);
            if(issues.Length > 0) throw new InvalidDataException("Lesson is not portable: " + issues[0].code + " " + issues[0].detail);
            string safeAuthor = SanitizeLabel(author, MaxAuthor, "Author");
            string json = JsonUtility.ToJson(pack);
            string sha;
            using(var sha256 = SHA256.Create())
                sha = BitConverter.ToString(sha256.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "").ToLowerInvariant();
            return new Bundle {
                version = LocalBridge.Version, lessonId = pack.id, title = pack.title, requires = pack.requires ?? "",
                author = safeAuthor, exportedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                packJson = json, packSha256 = sha, portable = true
            };
        }

        public static string SerializeBundle(Bundle bundle) => JsonUtility.ToJson(bundle, false);

        private static string SanitizeLabel(string value, int max, string label)
        {
            string s = (value ?? "").Trim();
            if(s.Length > max || s.Any(char.IsControl)) throw new ArgumentException(label + " must be <= " + max + " printable characters.");
            string lower = s.ToLowerInvariant();
            foreach(var bad in new[] {"trust" + "key", "trust_" + "key", "pass" + "word", "secret" + "=", "token" + "=", "bear" + "er "})
                if(lower.Contains(bad)) throw new ArgumentException(label + " must not contain credential-like text.");
            return s.Length == 0 ? "anonymous" : s;
        }

        private static Preview BuildPreview(Bundle bundle, string packText, bool checksumOk, Lessons.Pack pack, TutorTeaching.PortableIssue[] issues)
        {
            var p = new Preview {
                version = LocalBridge.Version, lessonId = bundle?.lessonId ?? "none", title = bundle?.title ?? "none",
                requires = bundle?.requires ?? "", author = bundle?.author ?? "anonymous", packSha256 = bundle?.packSha256 ?? "",
                stepCount = pack?.steps == null ? 0 : pack.steps.Length,
                hintCount = pack?.steps == null ? 0 : pack.steps.Count(s => s != null && !string.IsNullOrWhiteSpace(s.hint)),
                valid = checksumOk && issues.Length == 0 && bundle != null && bundle.schema == Schema,
                portable = issues.Length == 0, progressMutation = false,
                issues = issues.Take(12).Select(i => i.code + "@" + i.step + ":" + i.detail).ToArray(),
                limitations = new[] {
                    "Shared lesson content is untrusted authoring input; preview redacts hints and never auto-imports, runs or advances progress.",
                    "Bundle integrity is SHA-256 over the supplied pack JSON, not a signature or trust credential.",
                    "Importing/sharing never overwrites existing lesson progress; learner must explicitly activate lessons/temporaries in their own environment."
                }
            };
            var items = new List<string> {
                "share.schema=" + Schema, "share.version=" + p.version, "share.lesson=" + p.lessonId, "share.title=" + p.title,
                "share.author=" + p.author, "share.sha256=" + p.packSha256, "share.steps=" + p.stepCount + ";hints=" + p.hintCount,
                "share.valid=" + p.valid.ToString().ToLowerInvariant() + ";portable=" + p.portable.ToString().ToLowerInvariant(),
                "share.hintsRedacted=true;progressMutation=false;bounded=true", "share.status=" + p.status
            };
            foreach(var issue in p.issues) items.Add("share.issue=" + issue);
            p.items = items.Take(32).ToArray();
            return p;
        }

        public static Preview InspectPreview(string bundleJson)
        {
            if(string.IsNullOrWhiteSpace(bundleJson) || bundleJson.Length > MaxBundleChars)
            {
                var p = BuildPreview(null, "", false, null, new[] {new TutorTeaching.PortableIssue {step = -1, code = "bundle-size", detail = "Bundle must be 1-90000 characters."}});
                p.status = "invalid";
                return p;
            }
            Bundle bundle;
            try { bundle = JsonUtility.FromJson<Bundle>(bundleJson); }
            catch(Exception e)
            {
                var p = BuildPreview(null, "", false, null, new[] {new TutorTeaching.PortableIssue {step = -1, code = "bundle-json", detail = e.Message}});
                p.status = "invalid";
                return p;
            }
            if(bundle == null || bundle.schema != Schema)
            {
                var p = BuildPreview(bundle, bundle?.packJson ?? "", false, null, new[] {new TutorTeaching.PortableIssue {step = -1, code = "schema", detail = "Expected schema " + Schema + "."}});
                p.status = "invalid";
                return p;
            }
            string packJson = bundle.packJson ?? "";
            string sha;
            using(var sha256 = SHA256.Create())
                sha = BitConverter.ToString(sha256.ComputeHash(Encoding.UTF8.GetBytes(packJson))).Replace("-", "").ToLowerInvariant();
            bool checksumOk = string.Equals(sha, bundle.packSha256, StringComparison.OrdinalIgnoreCase);
            Lessons.Pack pack = null;
            var issues = new List<TutorTeaching.PortableIssue>();
            if(string.IsNullOrWhiteSpace(bundle.lessonId) || !Regex.IsMatch(bundle.lessonId, "^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$"))
                issues.Add(new TutorTeaching.PortableIssue {step = -1, code = "lesson-id", detail = "Lesson id is not portable."});
            try { pack = JsonUtility.FromJson<Lessons.Pack>(packJson); }
            catch(Exception e) { issues.Add(new TutorTeaching.PortableIssue {step = -1, code = "pack-json", detail = e.Message}); }
            if(pack != null)
            {
                foreach(var issue in TutorTeaching.ValidatePortable(pack)) issues.Add(issue);
                if(!string.Equals(pack.id, bundle.lessonId, StringComparison.Ordinal))
                    issues.Add(new TutorTeaching.PortableIssue {step = -1, code = "id-mismatch", detail = "Bundle lessonId differs from pack id."});
                bundle.lessonId = pack.id;
                bundle.title = pack.title;
                bundle.requires = pack.requires ?? "";
            }
            if(!checksumOk)
                issues.Add(new TutorTeaching.PortableIssue {step = -1, code = "checksum", detail = "SHA-256 of packJson does not match packSha256."});
            try { bundle.author = SanitizeLabel(bundle.author, MaxAuthor, "Author"); }
            catch(Exception e) { issues.Add(new TutorTeaching.PortableIssue {step = -1, code = "author", detail = e.Message}); bundle.author = "anonymous"; }
            var preview = BuildPreview(bundle, packJson, checksumOk, pack, issues.ToArray());
            preview.status = preview.valid ? "ready" : "invalid";
            return preview;
        }

        public static string SharedDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "TutorStudy", "Shared"));
        public static string WriteSharedBundle(string bundleJson, out Preview preview)
        {
            preview = InspectPreview(bundleJson);
            if(!preview.valid || !preview.portable) throw new InvalidDataException("Shared lesson bundle is not valid/portable.");
            string root = SharedDirectory;
            Directory.CreateDirectory(root);
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            foreach(var rel in new[] {"Library", "Library/TutorStudy", "Library/TutorStudy/Shared"})
                if(TutorSecurityPrivacy.IsReparsePoint(Path.Combine(project, rel))) throw new InvalidOperationException("Unsafe share directory.");
            string file = Path.Combine(root, preview.lessonId + "-" + preview.packSha256.Substring(0, 12) + ".json");
            if(!TutorSecurityPrivacy.IsPathWithin(root, file) || !TutorSecurityPrivacy.SafeExportName(Path.GetFileName(file)))
                throw new InvalidOperationException("Unsafe share path.");
            TutorSecurityPrivacy.WriteTextAtomic(file, bundleJson, null, file + ".tmp");
            preview.file = "Library/TutorStudy/Shared/" + Path.GetFileName(file);
            var items = (preview.items ?? Array.Empty<string>()).ToList();
            items.Add("share.file=" + preview.file);
            preview.items = items.Take(32).ToArray();
            return preview.file;
        }

        public static string ExportToShared(string lessonId, string author, out Preview preview)
        {
            var bundle = CreateBundle(lessonId, author);
            return WriteSharedBundle(SerializeBundle(bundle), out preview);
        }
    }
}
