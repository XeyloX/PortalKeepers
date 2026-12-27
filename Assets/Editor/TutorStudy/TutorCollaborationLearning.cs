using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TutorStudy
{
    // Local, bounded collaborative learning profiles/objectives with explicit
    // consent and isolation. No network, automatic Scene Fusion actions, AI
    // ownership claims, shared credentials or live two-developer acceptance.
    public static class TutorCollaborationLearning
    {
        public const string Schema = "tutor-collab-learning-1";
        public const int MaxParticipants = 16, MaxObjectives = 64, MaxSharedWith = 8, MaxItems = 160;
        public static string StorePathOverride;

        [Serializable] public class Participant
        {
            public string id, displayName, role, updatedUtc;
            public bool independentAi, consentToShare;
        }
        [Serializable] public class Objective
        {
            public string id, title, owner, status, updatedUtc;
            public string[] sharedWith;
            public bool completed;
        }
        [Serializable] private class Store
        {
            public string schema = Schema;
            public List<Participant> participants = new List<Participant>();
            public List<Objective> objectives = new List<Objective>();
        }
        [Serializable] public class ParticipantView
        {
            public string id, role;
            public bool independentAi, consentToShare;
        }
        [Serializable] public class ObjectiveView
        {
            public string id, title, owner, status;
            public string[] sharedWith;
            public bool completed, ownedByViewer, sharedWithViewer;
        }
        [Serializable] public class Report
        {
            public string schema = Schema, version, generatedUtc, viewer, collaborationMode, playOwner;
            public bool readOnly = true, bounded = true, connected, progressMutation;
            public int participantCount, objectiveCount, sharedObjectiveCount, conflictCount;
            public ParticipantView[] participants;
            public ObjectiveView[] objectives;
            public string[] conflicts, items, limitations, twoDeveloperProcedure;
        }

        private static string StorePath => string.IsNullOrWhiteSpace(StorePathOverride)
            ? Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "UserSettings", "TutorCollabLearning-v1.json")
            : StorePathOverride;

        private static bool ValidId(string id) =>
            !string.IsNullOrWhiteSpace(id) && Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9_.-]{0,47}$");
        private static void CheckText(string value, int max, string label, bool allowEmpty)
        {
            string s = value ?? "";
            if((!allowEmpty && s.Trim().Length == 0) || s.Length > max || s.Any(char.IsControl))
                throw new ArgumentException(label + " must be " + (allowEmpty ? "0" : "1") + "-" + max + " printable characters.");
            string lower = s.ToLowerInvariant();
            foreach(var bad in new[] {"trust" + "key", "trust_" + "key", "pass" + "word", "secret" + "=", "token" + "=", "bear" + "er "})
                if(lower.Contains(bad)) throw new ArgumentException(label + " must not contain credential-like text.");
        }

        private static Store Load()
        {
            string path = StorePath;
            if(!File.Exists(path) && !File.Exists(path + ".tmp") && !File.Exists(path + ".previous")) return new Store();
            foreach(var suffix in new[] { "", ".tmp", ".previous" })
            {
                string candidate = path + suffix;
                if(!TutorSecurityPrivacy.TryReadBoundedText(candidate, TutorSecurityPrivacy.MaxStoreBytes, out var json)) continue;
                try
                {
                    var s = JsonUtility.FromJson<Store>(json);
                    if(Valid(s)) return s;
                }
                catch { }
            }
            throw new InvalidDataException("Cannot validate collaboration learning store. Original files retained.");
        }
        private static bool ValidLabel(string value, int max, bool allowEmpty)
        {
            string s = value ?? "";
            if((!allowEmpty && s.Trim().Length == 0) || s.Length > max || s.Any(char.IsControl)) return false;
            return !TutorSecurityPrivacy.IsCredentialLike(s);
        }
        private static bool ValidUtc(string value) =>
            !string.IsNullOrWhiteSpace(value) && DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);
        private static bool Valid(Store s) => s != null && s.schema == Schema && s.participants != null && s.objectives != null &&
            s.participants.Count <= MaxParticipants && s.objectives.Count <= MaxObjectives &&
            s.participants.All(p => p != null && ValidId(p.id) && ValidLabel(p.displayName, 64, false) &&
                ValidLabel(p.role, 32, false) && ValidUtc(p.updatedUtc)) &&
            s.objectives.All(o => o != null && ValidId(o.id) && ValidLabel(o.title, 120, false) &&
                o.owner != null && ValidId(o.owner) && ValidUtc(o.updatedUtc) && o.sharedWith != null && o.sharedWith.Length <= MaxSharedWith &&
                o.sharedWith.All(peer => ValidId(peer)) &&
                (o.status == "shared" || o.status == "completed") &&
                s.participants.Any(p => p.id == o.owner));
        private static void Save(Store s)
        {
            if(!Valid(s)) throw new InvalidDataException("Invalid collaboration learning store.");
            TutorSecurityPrivacy.WriteTextAtomic(StorePath, JsonUtility.ToJson(s, true), StorePath + ".previous", StorePath + ".tmp");
        }

        public static Participant RegisterParticipant(string id, string displayName, string role, bool independentAi, bool consentToShare)
        {
            id = (id ?? "").Trim();
            if(!ValidId(id)) throw new ArgumentException("Participant id must be 1-48 portable characters.");
            CheckText(displayName, 64, "Display name", false);
            role = string.IsNullOrWhiteSpace(role) ? "learner" : role.Trim().ToLowerInvariant();
            if(role.Length > 32) throw new ArgumentException("Role must be <= 32 characters.");
            var store = Load();
            var p = store.participants.FirstOrDefault(x => x.id == id);
            if(p == null)
            {
                if(store.participants.Count >= MaxParticipants) throw new InvalidOperationException("Participant limit reached.");
                p = new Participant {id = id};
                store.participants.Add(p);
            }
            p.displayName = displayName.Trim();
            p.role = role;
            p.independentAi = independentAi;
            p.consentToShare = consentToShare;
            p.updatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            Save(store);
            return p;
        }

        public static Objective PublishObjective(string id, string title, string owner, string[] sharedWith, bool completed)
        {
            id = (id ?? "").Trim();
            if(!ValidId(id)) throw new ArgumentException("Objective id must be 1-48 portable characters.");
            CheckText(title, 120, "Objective title", false);
            var store = Load();
            var ownerEntry = store.participants.FirstOrDefault(p => p.id == owner);
            if(ownerEntry == null) throw new ArgumentException("Owner participant is not registered.");
            if(!ownerEntry.consentToShare) throw new InvalidOperationException("Owner has not consented to sharing.");
            var shared = (sharedWith ?? Array.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim()).Distinct().ToArray();
            if(shared.Length > MaxSharedWith) throw new ArgumentException("At most 8 shared participants.");
            foreach(var peerId in shared)
            {
                if(peerId == owner) continue;
                var peer = store.participants.FirstOrDefault(p => p.id == peerId);
                if(peer == null) throw new ArgumentException("Shared participant is not registered: " + peerId);
                if(!peer.consentToShare) throw new InvalidOperationException("Shared participant has not consented: " + peerId);
            }
            var objective = store.objectives.FirstOrDefault(o => o.id == id);
            if(objective == null)
            {
                if(store.objectives.Count >= MaxObjectives) throw new InvalidOperationException("Objective limit reached.");
                objective = new Objective {id = id};
                store.objectives.Add(objective);
            }
            else if(objective.owner != owner) throw new InvalidOperationException("Objective is owned by another participant.");
            objective.title = title.Trim();
            objective.owner = owner;
            objective.sharedWith = shared;
            objective.completed = completed;
            objective.status = completed ? "completed" : "shared";
            objective.updatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            Save(store);
            return objective;
        }

        public static Objective CompleteObjective(string id, string participant)
        {
            var store = Load();
            var objective = store.objectives.FirstOrDefault(o => o.id == id) ?? throw new ArgumentException("Unknown objective.");
            if(objective.owner != participant) throw new InvalidOperationException("Only the owner can complete this objective.");
            objective.completed = true;
            objective.status = "completed";
            objective.updatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            Save(store);
            return objective;
        }

        private static string[] Conflicts(Store store)
        {
            var conflicts = new List<string>();
            foreach(var group in store.objectives.GroupBy(o => o.title.Trim().ToLowerInvariant()).Where(g => g.Count() > 1))
                conflicts.Add("duplicate-title=" + group.Key + ";objectives=" + string.Join(",", group.Select(o => o.id)));
            foreach(var o in store.objectives)
                foreach(var peer in o.sharedWith ?? Array.Empty<string>())
                {
                    var p = store.participants.FirstOrDefault(x => x.id == peer);
                    if(p != null && !p.consentToShare) conflicts.Add("consent-withdrawn=" + o.id + ";peer=" + peer);
                }
            return conflicts.Take(16).ToArray();
        }

        public static string[] TwoDeveloperProcedure() => new[] {
            "Use separate Windows/macOS/Linux environments and separate Unity projects or explicitly consented workspaces; never share trust keys or credentials.",
            "Each developer enables local trust separately and keeps learner progress isolated per developer/client profile (TutorLessons profiles + this store).",
            "Exchange portable lesson JSON manually (or through version control where intended); run lesson.audit/lesson.diagnostic first and never auto-import credentials or private history.",
            "Keep independent AI assessments: mark participants independentAi where relevant and compare evidence with measured tests, never overwriting the other learner's mastery claims.",
            "Optionally connect Scene Fusion through its own authorized session; Tutor guard blocks autonomous Play/exit/verify/input while connected and never auto-disconnects or edits shared scenes.",
            "Run a dry-run read-only inspect.collaboration and collab.learning snapshot before/after; record uncertainty and conflicts, then verify isolation and restore state independently."
        };

        public static Report Capture(string viewer = "")
        {
            viewer = (viewer ?? "").Trim();
            var store = Load();
            bool hasViewer = viewer.Length > 0;
            var objectives = store.objectives.Where(o => !hasViewer || o.owner == viewer ||
                (o.sharedWith != null && (o.sharedWith.Contains(viewer) || o.sharedWith.Contains("team") || o.sharedWith.Contains("all"))))
                .Take(MaxObjectives).Select(o => new ObjectiveView {
                    id = o.id, title = o.title, owner = o.owner, sharedWith = o.sharedWith ?? Array.Empty<string>(),
                    status = o.status, completed = o.completed, ownedByViewer = hasViewer && o.owner == viewer,
                    sharedWithViewer = hasViewer && (o.sharedWith ?? Array.Empty<string>()).Contains(viewer)
                }).ToArray();
            var conflicts = Conflicts(store);
            var report = new Report {
                version = LocalBridge.Version,
                generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                viewer = hasViewer ? viewer : "local",
                collaborationMode = TutorCollaboration.Mode,
                connected = TutorCollaboration.Connected,
                playOwner = TutorCollaboration.PlayOwner,
                participantCount = store.participants.Count,
                objectiveCount = store.objectives.Count,
                sharedObjectiveCount = store.objectives.Count(o => o.sharedWith != null && o.sharedWith.Length > 0),
                conflictCount = conflicts.Length,
                participants = store.participants.Select(p => new ParticipantView {
                    id = p.id, role = p.role, independentAi = p.independentAi, consentToShare = p.consentToShare
                }).ToArray(),
                objectives = objectives,
                conflicts = conflicts,
                limitations = new[] {
                    "Local profile/objective metadata only; not authentication, ownership proof or live multiplayer.",
                    "Consent flags are explicit local declarations; no network sync, automatic Scene Fusion actions or shared learner progress.",
                    "Independent AI status is a participant declaration; never treat AI-assisted or independent work as verified mastery.",
                    "Two-developer live acceptance remains external and deferred."
                }
            };
            report.twoDeveloperProcedure = TwoDeveloperProcedure();
            var items = new List<string> {
                "collab.schema=" + Schema, "collab.version=" + report.version, "collab.viewer=" + report.viewer,
                "collab.readOnly=true;bounded=true;progressMutation=false",
                "collab.mode=" + report.collaborationMode + ";connected=" + report.connected.ToString().ToLowerInvariant() + ";playOwner=" + report.playOwner,
                "collab.participants=" + report.participantCount + ";objectives=" + report.objectiveCount +
                    ";shared=" + report.sharedObjectiveCount + ";conflicts=" + report.conflictCount
            };
            foreach(var p in report.participants.Take(MaxParticipants))
                items.Add("collab.participant[" + p.id + "]=role=" + p.role + ";independentAi=" + p.independentAi +
                    ";consent=" + p.consentToShare);
            foreach(var o in report.objectives.Take(MaxObjectives))
                items.Add("collab.objective[" + o.id + "]=title=" + o.title + ";owner=" + o.owner + ";status=" + o.status +
                    ";sharedWith=" + string.Join(",", o.sharedWith) + ";ownedByViewer=" + o.ownedByViewer + ";sharedWithViewer=" + o.sharedWithViewer);
            foreach(var conflict in conflicts) items.Add("collab.conflict=" + conflict);
            for(int i = 0; i < report.twoDeveloperProcedure.Length; i++) items.Add("collab.twoDeveloper[" + i + "]=" + report.twoDeveloperProcedure[i]);
            report.items = items.Take(MaxItems).ToArray();
            return report;
        }
    }
}
