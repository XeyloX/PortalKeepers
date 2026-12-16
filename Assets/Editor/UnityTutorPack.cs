using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

internal static class UnityTutorPack
{
    [Serializable] internal class Pack
    {
        public string id, title;
        public UnityTutorQueue.QueueStep[] steps;
    }

    [Serializable] private class Review
    {
        public string id, pack, status, createdUtc, reviewedUtc, instruction, prompt, scene, scriptPath, scriptSha256, note;
        public UnityTutorTools.Check[] checks;
        public UnityTutorTools.Sample player;
        public bool sceneDirty, playing;
    }

    private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/UnityTutor/reviews"));
    private static readonly string Packs = Path.GetFullPath(Path.Combine(Application.dataPath, "../TutorialPacks"));
    private const string ChatKey = "UnityTutor.reviewChatUrl";
    private static bool SafeId(string id) => !string.IsNullOrEmpty(id) && id.Length <= 80 &&
        id.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

    internal static Pack Load(string id)
    {
        if (!SafeId(id)) throw new ArgumentException("Invalid pack ID");
        var path = Path.Combine(Packs, id + ".json");
        var pack = JsonUtility.FromJson<Pack>(File.ReadAllText(path));
        if (pack == null || pack.id != id || pack.steps == null || pack.steps.Length < 2 ||
            pack.steps.Length > 100 || pack.steps.Any(s => s == null) ||
            pack.steps.Last().advance != "review" ||
            pack.steps.Take(pack.steps.Length - 1).Any(s => s.advance != "validate" ||
                !s.autoSkip || (s.checks == null || s.checks.Length == 0) && s.check == null))
            throw new ArgumentException("Packs must contain automatic validation steps and end with one AI review");
        return pack;
    }

    private static string ReviewPath(string id)
    {
        if (!SafeId(id)) throw new ArgumentException("Invalid review ID");
        return Path.Combine(Root, id + ".json");
    }

    private static Review ReadReview(string id) => JsonUtility.FromJson<Review>(File.ReadAllText(ReviewPath(id)));

    private static void Write(Review review)
    {
        Directory.CreateDirectory(Root);
        var path = ReviewPath(review.id);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonUtility.ToJson(review, true));
        if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
    }

    internal static void CreateReview(string id, string pack, string instruction, UnityTutorTools.Check[] checks)
    {
        if (checks == null || checks.Length == 0 || checks.Any(c => !c.passed))
            throw new InvalidOperationException("Review prerequisites are not satisfied");
        if (File.Exists(ReviewPath(id)))
        {
            var previous = ReadReview(id);
            if (previous.status == "PENDING" && previous.pack == pack) return;
            throw new InvalidOperationException("Review ID already used; start with a new run ID");
        }
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var review = new Review {
            id = id, pack = pack, status = "PENDING", createdUtc = DateTime.UtcNow.ToString("o"),
            instruction = instruction, scene = scene.path, sceneDirty = scene.isDirty,
            playing = EditorApplication.isPlaying, checks = checks,
            prompt = "Unity Tutor review " + id + " is ready. Read the saved review report in Portal Keepers, independently verify the current scene and script, and continue the lesson from its AI checkpoint. Do not write the exercise solution for me."
        };
        try { review.player = UnityTutorTools.Snapshot(new UnityTutorTools.Command { target = "Player" }); }
        catch (Exception e) { review.note = "Player snapshot unavailable: " + e.Message; }
        const string script = "Assets/Scripts/Player/PlayerMovement.cs";
        string physical = Path.Combine(Application.dataPath, "Scripts/Player/PlayerMovement.cs");
        if (File.Exists(physical))
        {
            review.scriptPath = script;
            using (var sha = SHA256.Create())
                review.scriptSha256 = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(physical))).Replace("-", "").ToLowerInvariant();
        }
        Write(review);
    }

    internal static void MarkReviewed(string id, string note)
    {
        var review = ReadReview(id);
        if (review.status != "PENDING") throw new InvalidOperationException("Review is not pending");
        if (string.IsNullOrWhiteSpace(note)) throw new ArgumentException("Review evidence note required");
        review.status = "REVIEWED";
        review.reviewedUtc = DateTime.UtcNow.ToString("o");
        review.note = note;
        Write(review);
    }

    internal static void CancelReview(string id)
    {
        if (string.IsNullOrEmpty(id) || !File.Exists(ReviewPath(id))) return;
        var review = ReadReview(id);
        if (review.status == "PENDING") { review.status = "CANCELLED"; Write(review); }
    }

    internal static void CopyReview(string id)
    {
        var review = ReadReview(id);
        EditorGUIUtility.systemCopyBuffer = review.prompt;
        string url = EditorPrefs.GetString(ChatKey, "");
        if (ValidChat(url)) Application.OpenURL(url);
        else EditorUtility.DisplayDialog("Review request copied",
            "Return to the ChatGPT conversation, paste the copied message and send it. No message has been sent automatically.", "OK");
    }

    private static bool ValidChat(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out Uri uri) &&
            uri.Scheme == "https" && uri.Host == "chatgpt.com" &&
            (uri.AbsolutePath.StartsWith("/c/", StringComparison.Ordinal) ||
             uri.AbsolutePath.StartsWith("/g/", StringComparison.Ordinal) && uri.AbsolutePath.Contains("/c/"));
    }

    [MenuItem("Tools/Unity Tutor/Set review chat URL from clipboard")]
    private static void SetReviewChat()
    {
        var url = EditorGUIUtility.systemCopyBuffer.Trim();
        if (!ValidChat(url)) { EditorUtility.DisplayDialog("Unity Tutor", "Copy the exact ChatGPT conversation URL first.", "OK"); return; }
        if (EditorUtility.DisplayDialog("Set review conversation", url, "Use this chat", "Cancel"))
            EditorPrefs.SetString(ChatKey, url);
    }

    internal static UnityTutorQueue.QueueState SelfTest()
    {
        var pack = Load("movement-setup");
        var checks = pack.steps.Where(s => s.advance == "validate").SelectMany(s => s.checks ?? new[] { s.check }).ToArray();
        // Keep the historical lesson intact. Validate the replacement collider on later scenes.
        if (UnityTutorTools.Resolve("Player").GetComponent<CharacterController>())
        {
            var replacement = Load("character-controller-setup").steps.SelectMany(s => s.checks ?? new[] { s.check })
                .Where(s => s != null && s.target == "Player" &&
                    ((s.kind == "componentAbsent" && s.component == "CapsuleCollider") ||
                     (s.kind == "component" && s.component == "CharacterController"))).ToArray();
            if (replacement.Length != 2) throw new InvalidOperationException("Missing controller fixture");
            checks = checks.Where(s => !(s.kind == "component" && s.target == "Player" && s.component == "CapsuleCollider"))
                .Concat(replacement).ToArray();
        }
        var results = UnityTutorTools.Evaluate(checks);
        var bad = UnityTutorTools.Evaluate(new[] { new UnityTutorTools.Step {
            kind = "object", target = "__MissingTutorTestObject__" },
            new UnityTutorTools.Step { kind = "position", target = "Player", vector = new Vector3(999,999,999) } });
        bool ok = pack.steps.Last().advance == "review" && results.All(x => x.passed) && bad.All(x => !x.passed) &&
            !ValidChat("https://example.com/c/test") && !ValidChat("https://chatgpt.com/g/project");
        return new UnityTutorQueue.QueueState { status = ok ? "OK" : "FAIL",
            detail = "Pack schema, live prerequisites, negative checks and URL validation", checks = results.Concat(bad).ToArray() };
    }
}
