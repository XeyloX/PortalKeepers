using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    /// <summary>
    /// Functional lesson templates and read-only, project-aware lesson draft generation.
    /// Generated steps use the existing lesson step and runtime assertion kind vocabulary.
    /// Nothing here writes files, imports lessons, executes code, or mutates progress.
    /// </summary>
    public static class TutorLessonDrafts
    {
        public const string DraftSchema = "tutor-lesson-draft-1";
        public const string ProjectSchema = "tutor-project-facts-1";
        public const string CreateCheckpointId = "create-checkpoint";
        public const string ColliderTriggerId = "collider-trigger";
        public const string InputSystemSetupId = "input-system-setup";
        public const string ProjectTourId = "project-tour";
        private const int MaxFacts = 8;
        private const int MaxProbeFiles = 4096;
        private const int MaxProbeDirectories = 512;
        private const int MaxProbeDepth = 12;
        private const int MaxManifestBytes = 65536;
        private const int MaxPackages = 32;

        private static readonly Regex IdPattern = new Regex("^[a-z][a-z0-9-]{0,47}$", RegexOptions.CultureInvariant);
        private static readonly Regex PackageEntryPattern = new Regex("\"([a-z][a-z0-9_.-]{1,63})\"\\s*:\\s*\"([^\"\\r\\n]{0,32})\"", RegexOptions.CultureInvariant);
        private static readonly string[] SkipDirectories = { "Library", "Temp", "Logs", "obj", ".git", "node_modules", "PackageCache" };
        private static readonly string[] SensitiveAuthorFragments = new[]
        {
            "pass" + "word", "to" + "ken", "se" + "cret", "api" + "_key", "bear" + "er ",
            "private" + " key", "-----" + "begin"
        };
        private static readonly string[] DraftBaseLimitations = new[]
        {
            "Drafts are generated in memory only and are not written, imported, applied, or executed.",
            "Runtime lesson state and user progress are not modified.",
            "An explicit preview and explicit approved apply are still required before use."
        };

        [Serializable]
        public class TemplateInfo
        {
            public string id;
            public string title;
            public string description;
            public string mode;
            public bool projectAware;
            public bool readOnly = true;
            public bool generatesOnly = true;
            public string[] parameters = Array.Empty<string>();
        }

        [Serializable]
        public class ProjectFacts
        {
            public string schema = ProjectSchema;
            public int filesScanned;
            public int scenesFound;
            public int scriptsFound;
            public int prefabsFound;
            public int packagesFound;
            public bool readOnly = true;
            public bool bounded = true;
            public bool truncated;
            public string[] scenes = Array.Empty<string>();
            public string[] scripts = Array.Empty<string>();
            public string[] prefabs = Array.Empty<string>();
            public string[] packages = Array.Empty<string>();
            public string[] items = Array.Empty<string>();
            public string[] limitations = Array.Empty<string>();
        }

        [Serializable]
        public class Draft
        {
            public string schema = DraftSchema;
            public string template;
            public TutorLessonPacks.Package package;
            public TutorLessonPacks.Preview preview;
            public ProjectFacts project;
            public bool generated = true;
            public bool written;
            public bool autoImported;
            public bool progressMutation;
            public bool explicitApprovalRequired = true;
            public string[] items = Array.Empty<string>();
            public string[] limitations = Array.Empty<string>();
        }

        private sealed class ProbeNode
        {
            public string FullPath;
            public int Depth;
        }

        /// <summary>Lists the built-in functional templates. Metadata only; no writes.</summary>
        public static TemplateInfo[] Templates()
        {
            return new[]
            {
                new TemplateInfo
                {
                    id = CreateCheckpointId,
                    title = "Create a Checkpoint",
                    description = "Builds a valid lesson with exists, selected, and bounded position checks for a Checkpoint object.",
                    mode = "generic",
                    projectAware = false,
                    parameters = new[] { "lessonId", "author", "prerequisiteLessonId" }
                },
                new TemplateInfo
                {
                    id = ColliderTriggerId,
                    title = "Collider Trigger Lesson",
                    description = "Builds a valid collider and trigger lesson with alternative collider solutions and a built-in prerequisite option.",
                    mode = "generic",
                    projectAware = false,
                    parameters = new[] { "lessonId", "author", "prerequisiteLessonId" }
                },
                new TemplateInfo
                {
                    id = InputSystemSetupId,
                    title = "Input System Setup",
                    description = "Builds a valid package and inputSystem readiness lesson using actual runtime-supported assertion kinds.",
                    mode = "generic",
                    projectAware = false,
                    parameters = new[] { "lessonId", "author", "prerequisiteLessonId" }
                },
                new TemplateInfo
                {
                    id = ProjectTourId,
                    title = "Project Tour",
                    description = "Generates a draft lesson targeting discovered project scenes, scripts, prefabs, and packages.",
                    mode = "project-aware",
                    projectAware = true,
                    parameters = new[] { "lessonId", "author", "prerequisiteLessonId" }
                }
            };
        }

        /// <summary>
        /// Read-only bounded project probe. Returns only safe Assets/ relative paths and package ids.
        /// </summary>
        public static ProjectFacts ProbeProject(string projectRoot = null)
        {
            string root = ResolveRoot(projectRoot);
            var facts = new ProjectFacts
            {
                scenes = Array.Empty<string>(),
                scripts = Array.Empty<string>(),
                prefabs = Array.Empty<string>(),
                packages = Array.Empty<string>(),
                items = Array.Empty<string>(),
                limitations = Array.Empty<string>()
            };
            var scenes = new List<string>();
            var scripts = new List<string>();
            var prefabs = new List<string>();
            var limitations = new List<string>();
            string assetsRoot = Path.Combine(root, "Assets");
            if (Directory.Exists(assetsRoot))
            {
                var queue = new Queue<ProbeNode>();
                queue.Enqueue(new ProbeNode { FullPath = assetsRoot, Depth = 0 });
                int directories = 0;
                while (queue.Count > 0)
                {
                    var node = queue.Dequeue();
                    directories++;
                    if (directories > MaxProbeDirectories)
                    {
                        facts.truncated = true;
                        break;
                    }
                    string[] entries;
                    try { entries = Directory.GetFileSystemEntries(node.FullPath); }
                    catch (Exception)
                    {
                        facts.truncated = true;
                        continue;
                    }
                    Array.Sort(entries, StringComparer.Ordinal);
                    foreach (var entry in entries)
                    {
                        if (facts.filesScanned >= MaxProbeFiles || queue.Count >= MaxProbeDirectories)
                        {
                            facts.truncated = true;
                            break;
                        }
                        FileAttributes attributes;
                        try { attributes = File.GetAttributes(entry); }
                        catch (Exception) { continue; }
                        if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                        string name = Path.GetFileName(entry);
                        if ((attributes & FileAttributes.Directory) != 0)
                        {
                            if (SkipDirectories.Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase))) continue;
                            if (node.Depth >= MaxProbeDepth)
                            {
                                facts.truncated = true;
                                continue;
                            }
                            queue.Enqueue(new ProbeNode { FullPath = entry, Depth = node.Depth + 1 });
                            continue;
                        }
                        facts.filesScanned++;
                        string rel = RelativeAssetPath(root, entry);
                        if (string.IsNullOrEmpty(rel)) continue;
                        string ext = Path.GetExtension(entry).ToLowerInvariant();
                        if (ext == ".unity")
                        {
                            facts.scenesFound++;
                            if (scenes.Count < MaxFacts) scenes.Add(rel);
                            else facts.truncated = true;
                        }
                        else if (ext == ".cs")
                        {
                            facts.scriptsFound++;
                            if (scripts.Count < MaxFacts) scripts.Add(rel);
                            else facts.truncated = true;
                        }
                        else if (ext == ".prefab")
                        {
                            facts.prefabsFound++;
                            if (prefabs.Count < MaxFacts) prefabs.Add(rel);
                            else facts.truncated = true;
                        }
                    }
                }
            }
            else limitations.Add("Assets directory was not found; project-aware assets are unavailable.");
            scenes.Sort(StringComparer.Ordinal);
            scripts.Sort(StringComparer.Ordinal);
            prefabs.Sort(StringComparer.Ordinal);
            facts.scenes = scenes.ToArray();
            facts.scripts = scripts.ToArray();
            facts.prefabs = prefabs.ToArray();

            var packages = new List<string>();
            string manifest = Path.Combine(root, "Packages", "manifest.json");
            if (File.Exists(manifest))
            {
                try
                {
                    if (new FileInfo(manifest).Length > MaxManifestBytes)
                    {
                        facts.truncated = true;
                        limitations.Add("Packages manifest exceeded the bounded read limit.");
                    }
                    else
                    {
                        string text = File.ReadAllText(manifest, Encoding.UTF8);
                        var found = new HashSet<string>(StringComparer.Ordinal);
                        foreach (Match match in PackageEntryPattern.Matches(text))
                        {
                            string id = match.Groups[1].Value;
                            if (!id.StartsWith("com.", StringComparison.Ordinal)) continue;
                            if (id.StartsWith("com.unity.modules.", StringComparison.Ordinal)) continue;
                            found.Add(id);
                        }
                        packages.AddRange(found.OrderBy(p => p, StringComparer.Ordinal));
                        facts.packagesFound = packages.Count;
                        if (packages.Count > MaxPackages)
                        {
                            packages = packages.Take(MaxPackages).ToList();
                            facts.truncated = true;
                        }
                    }
                }
                catch (Exception)
                {
                    facts.truncated = true;
                    limitations.Add("Packages manifest could not be read.");
                }
            }
            else limitations.Add("Packages manifest was not found; package names are unavailable.");
            facts.packages = packages.ToArray();
            if (facts.truncated) limitations.Add("Project probe reached a safety bound and was truncated.");
            limitations.Add("Project facts are read-only, bounded, and contain project-relative paths only.");
            facts.limitations = limitations.ToArray();
            facts.items = new[]
            {
                "Scanned " + facts.filesScanned + " project file(s) within safety bounds.",
                "Found " + facts.scenesFound + " scene(s), " + facts.scriptsFound + " script(s), " + facts.prefabsFound + " prefab(s).",
                "Found " + facts.packagesFound + " package id(s) from the project manifest."
            };
            return facts;
        }

        /// <summary>
        /// Builds and validates a project-aware or generic lesson package in memory.
        /// No files are written and no runtime state changes.
        /// </summary>
        public static TutorLessonPacks.Package CreatePackage(
            string templateId, string lessonId = null, string author = "", string projectRoot = null, string prerequisiteLessonId = null)
        {
            string root = ResolveRoot(projectRoot);
            var info = FindTemplate(templateId);
            string resolvedId = ResolveLessonId(info, lessonId);
            string resolvedAuthor = ValidateArguments(info, resolvedId, author, prerequisiteLessonId);
            ProjectFacts facts = info.projectAware ? ProbeProject(root) : EmptyFacts(root);
            var package = BuildPackage(info, resolvedId, resolvedAuthor, prerequisiteLessonId, facts);
            string json = JsonUtility.ToJson(package, false);
            var preview = TutorLessonPacks.Inspect(json, root, false);
            if (!preview.valid) throw new InvalidDataException("Generated lesson draft failed validation.");
            return package;
        }

        /// <summary>
        /// Generates a validated draft and a read-only package preview. Never writes or auto-applies.
        /// A valid draft can still have a blocked preview when an explicit prerequisite is missing
        /// or a project conflict needs explicit replacement approval.
        /// </summary>
        public static Draft CreateDraft(
            string templateId, string lessonId = null, string author = "", string projectRoot = null, string prerequisiteLessonId = null)
        {
            string root = ResolveRoot(projectRoot);
            var info = FindTemplate(templateId);
            string resolvedId = ResolveLessonId(info, lessonId);
            string resolvedAuthor = ValidateArguments(info, resolvedId, author, prerequisiteLessonId);
            ProjectFacts facts = ProbeProject(root);
            var package = BuildPackage(info, resolvedId, resolvedAuthor, prerequisiteLessonId, facts);
            string json = JsonUtility.ToJson(package, false);
            var preview = TutorLessonPacks.Inspect(json, root, false);
            if (!preview.valid) throw new InvalidDataException("Generated lesson draft failed validation.");
            var limitations = new List<string>(facts.limitations);
            limitations.AddRange(DraftBaseLimitations);
            return new Draft
            {
                schema = DraftSchema,
                template = info.id,
                package = package,
                preview = preview,
                project = facts,
                generated = true,
                written = false,
                autoImported = false,
                progressMutation = false,
                explicitApprovalRequired = true,
                items = new[]
                {
                    "Generated template " + info.id + " for lesson " + resolvedId + ".",
                    "Lesson contains " + package.lessons[0].steps.Length + " step(s) and " + package.lessons[0].objectives.Length + " objective(s).",
                    "Preview status: " + preview.status + ".",
                    "Draft was generated in memory only; no files were written."
                },
                limitations = limitations.Take(16).ToArray()
            };
        }

        private static ProjectFacts EmptyFacts(string root)
        {
            return new ProjectFacts
            {
                scenes = Array.Empty<string>(),
                scripts = Array.Empty<string>(),
                prefabs = Array.Empty<string>(),
                packages = Array.Empty<string>(),
                items = Array.Empty<string>(),
                limitations = Array.Empty<string>()
            };
        }

        private static TemplateInfo FindTemplate(string templateId)
        {
            if (string.IsNullOrEmpty(templateId)) throw new ArgumentException("Template id is required.", nameof(templateId));
            var info = Templates().FirstOrDefault(t => string.Equals(t.id, templateId, StringComparison.Ordinal));
            if (info == null) throw new ArgumentException("Unknown lesson template.", nameof(templateId));
            return info;
        }

        private static string ResolveLessonId(TemplateInfo info, string lessonId)
        {
            if (lessonId == null)
            {
                if (info.id == CreateCheckpointId) lessonId = "checkpoint-basics";
                else if (info.id == ColliderTriggerId) lessonId = "collider-trigger-basics";
                else if (info.id == InputSystemSetupId) lessonId = "input-system-setup";
                else lessonId = "project-tour";
            }
            if (!SafeId(lessonId)) throw new ArgumentException("Lesson id must be a short portable lowercase identifier.", nameof(lessonId));
            return lessonId;
        }

        private static string ValidateArguments(TemplateInfo info, string lessonId, string author, string prerequisiteLessonId)
        {
            string resolvedAuthor = (author ?? "").Trim();
            if (resolvedAuthor.Length > TutorLessonPacks.MaxAuthor || HasControl(resolvedAuthor) || SensitiveAuthorFragments.Any(f => resolvedAuthor.ToLowerInvariant().Contains(f)))
                throw new ArgumentException("Author is too long or contains disallowed content.", nameof(author));
            if (prerequisiteLessonId != null && prerequisiteLessonId.Length > 0)
            {
                if (!SafeId(prerequisiteLessonId))
                    throw new ArgumentException("Prerequisite lesson id must be a short portable lowercase identifier.", nameof(prerequisiteLessonId));
                if (string.Equals(prerequisiteLessonId, lessonId, StringComparison.Ordinal))
                    throw new ArgumentException("A lesson cannot require itself.", nameof(prerequisiteLessonId));
            }
            return resolvedAuthor;
        }

        private static TutorLessonPacks.Package BuildPackage(
            TemplateInfo info, string lessonId, string author, string prerequisiteLessonId, ProjectFacts facts)
        {
            string title;
            string requires;
            var steps = new List<Lessons.Step>();
            if (info.id == CreateCheckpointId)
            {
                title = "Create a Checkpoint";
                requires = prerequisiteLessonId ?? "";
                steps.Add(Step("Confirm the checkpoint object exists in the scene.", "exists", "Checkpoint"));
                steps.Add(Step("Select the checkpoint object in the Hierarchy.", "selected", "Checkpoint"));
                var position = Step("Set the checkpoint position to (0, 1, 0).", "position", "Checkpoint");
                position.position = Vector3.up;
                position.tolerance = 0.01f;
                steps.Add(position);
            }
            else if (info.id == ColliderTriggerId)
            {
                title = "Collider Trigger Lesson";
                requires = prerequisiteLessonId ?? "first-object";
                var collider = Step("Give the checkpoint a Box Collider or a Sphere Collider.", "component", "Checkpoint");
                collider.component = "BoxCollider";
                collider.alternatives = new[] { "SphereCollider" };
                steps.Add(collider);
                var trigger = Step("Enable Is Trigger on the collider so it detects overlaps.", "trigger", "Checkpoint");
                trigger.expected = true;
                trigger.component = "BoxCollider";
                trigger.alternatives = new[] { "SphereCollider" };
                steps.Add(trigger);
            }
            else if (info.id == InputSystemSetupId)
            {
                title = "Input System Setup";
                requires = prerequisiteLessonId ?? "";
                var package = Step("Install and confirm the Unity Input System package.", "package", "com.unity.inputsystem");
                package.value = "";
                steps.Add(package);
                var input = Step("Confirm the new Input System is enabled for the project.", "inputSystem", "InputSystem");
                input.value = "";
                steps.Add(input);
            }
            else
            {
                title = "Project Tour";
                requires = prerequisiteLessonId ?? "";
                if (facts.scenes.Length > 0)
                    steps.Add(Step("Open the first discovered project scene in Edit mode.", "sceneOpen", facts.scenes[0]));
                if (facts.scripts.Length > 0)
                {
                    var script = Step("Verify the first discovered project script asset is compiled.", "scriptAsset", facts.scripts[0]);
                    script.value = "";
                    steps.Add(script);
                }
                if (facts.prefabs.Length > 0)
                {
                    var prefab = Step("Verify the first discovered project prefab asset is available.", "asset", facts.prefabs[0]);
                    prefab.value = "";
                    steps.Add(prefab);
                }
                if (facts.packages.Length > 0)
                {
                    var package = Step("Confirm the primary project package is installed.", "package", facts.packages[0]);
                    package.value = "";
                    steps.Add(package);
                }
                if (steps.Count == 0)
                {
                    steps.Add(Step("Confirm the checkpoint object exists in the scene.", "exists", "Checkpoint"));
                    var position = Step("Set the checkpoint position to (0, 1, 0).", "position", "Checkpoint");
                    position.position = Vector3.up;
                    position.tolerance = 0.01f;
                    steps.Add(position);
                    steps.Add(Step("Select the checkpoint object in the Hierarchy.", "selected", "Checkpoint"));
                }
            }
            foreach (var step in steps)
                if (!RuntimeChecks.Supports(step.kind))
                    throw new InvalidOperationException("Template uses an assertion kind unsupported by runtime checks.");

            var objectives = new List<TutorLessonPacks.Objective>();
            for (int i = 0; i < steps.Count; i++)
            {
                string label = "Complete: " + steps[i].text;
                if (label.Length > TutorLessonPacks.MaxObjectiveText) label = label.Substring(0, TutorLessonPacks.MaxObjectiveText);
                objectives.Add(new TutorLessonPacks.Objective
                {
                    id = lessonId + "-obj-" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    text = label,
                    step = i
                });
            }
            var lesson = new TutorLessonPacks.Lesson
            {
                id = lessonId,
                title = title,
                requires = requires,
                version = 1,
                objectives = objectives.ToArray(),
                steps = steps.ToArray()
            };
            string packageId = "draft-" + lessonId;
            if (packageId.Length > TutorLessonPacks.MaxId) packageId = packageId.Substring(0, TutorLessonPacks.MaxId);
            string packageTitle = title + " Draft";
            if (packageTitle.Length > TutorLessonPacks.MaxTitle) packageTitle = packageTitle.Substring(0, TutorLessonPacks.MaxTitle);
            return new TutorLessonPacks.Package
            {
                schema = TutorLessonPacks.Schema,
                formatVersion = TutorLessonPacks.FormatVersion,
                id = packageId,
                packVersion = 1,
                title = packageTitle,
                author = author,
                exportedUtc = "",
                lessons = new[] { lesson }
            };
        }

        private static Lessons.Step Step(string text, string kind, string target)
        {
            return new Lessons.Step
            {
                text = text,
                kind = kind,
                target = target,
                component = "",
                hint = "",
                value = "",
                property = "",
                alternatives = Array.Empty<string>(),
                expected = false,
                position = Vector3.zero,
                tolerance = 0f
            };
        }

        private static string ResolveRoot(string projectRoot)
        {
            return string.IsNullOrWhiteSpace(projectRoot)
                ? Path.GetFullPath(Path.Combine(Application.dataPath, ".."))
                : Path.GetFullPath(projectRoot);
        }

        private static string RelativeAssetPath(string root, string full)
        {
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return "";
            string rel = full.Substring(prefix.Length).Replace('\\', '/');
            if (rel.Length == 0 || rel.Length > 240 || HasControl(rel)) return "";
            if (!rel.StartsWith("Assets/", StringComparison.Ordinal)) return "";
            if (rel.Split('/').Any(part => part == "." || part == "..")) return "";
            return rel;
        }

        private static bool SafeId(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length <= TutorLessonPacks.MaxId && IdPattern.IsMatch(value);
        }

        private static bool HasControl(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < value.Length; i++)
                if (char.IsControl(value[i])) return true;
            return false;
        }
    }
}
