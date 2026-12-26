using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TutorStudy
{
    // Pure deterministic revision, incremental diff and stale-context evaluation
    // helpers for M04. No Unity or filesystem dependency so behavior can be
    // exercised in an isolated offline compile harness.
    [Serializable] public class AttributeRevision
    {
        public string key, revision;
    }
    [Serializable] public class SectionRevisions
    {
        public string name, revision;
        public AttributeRevision[] attributes;
    }
    [Serializable] public class KeyRevision
    {
        public string key, revision;
    }
    [Serializable] public class ContextExpectation
    {
        public string revision, generatedUtc, attemptRevision;
        public int maxAgeSeconds;
        public KeyRevision[] sections, attributes;
    }
    [Serializable] public class RevisionConflict
    {
        public string scope, key, expected, current;
    }
    [Serializable] public class ContextDiff
    {
        public bool unchanged;
        public string[] changedSections, unchangedSections, changedAttributes, unchangedAttributes;
    }
    [Serializable] public class ContextBaseline
    {
        public string revision, generatedUtc;
        public SectionRevisions[] sections;
    }
    [Serializable] public class FreshnessResult
    {
        public bool fresh = true, stale, requiresFreshVerification, safeResume = true, expired;
        public string resumeMode = "safe-resume", resumeInstruction, evaluatedUtc;
        public int ageSeconds = -1;
        public string[] staleReasons, changedSections, changedAttributes;
        public RevisionConflict[] conflicts;
    }

    public static class TutorContextRevision
    {
        public const int AttributeRevisionLength = 16, ContextRevisionLength = 24, MaxEvaluatedItems = 32;

        public static string Fingerprint(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""))).Replace("-", "").ToLowerInvariant();
        }

        public static AttributeRevision[] BuildAttributes(string sectionName, IEnumerable<string> facts)
        {
            string section = sectionName ?? "";
            var order = new List<string>();
            var grouped = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach(var raw in facts ?? Array.Empty<string>())
            {
                if(string.IsNullOrEmpty(raw)) continue;
                int separator = raw.IndexOf('=');
                string local = separator > 0 ? raw.Substring(0, separator) : raw;
                string full = section + "." + local;
                if(!grouped.TryGetValue(full, out var lines))
                {
                    lines = new List<string>();
                    grouped[full] = lines;
                    order.Add(full);
                }
                lines.Add(raw);
            }
            return order.Select(full => new AttributeRevision {
                key = full,
                revision = Fingerprint("attribute\n" + section + "\n" + full + "\n" + string.Join("\n", grouped[full])).Substring(0, AttributeRevisionLength)
            }).ToArray();
        }

        public static string BuildSectionRevision(string name, IEnumerable<AttributeRevision> attributes)
        {
            string text = string.Join("\n", (attributes ?? Array.Empty<AttributeRevision>()).Select(a => (a?.key ?? "") + ":" + (a?.revision ?? "")));
            return Fingerprint("section\n" + (name ?? "") + "\n" + text);
        }

        public static SectionRevisions BuildSection(string name, IEnumerable<string> facts)
        {
            var attributes = BuildAttributes(name, facts);
            return new SectionRevisions {name = name ?? "", revision = BuildSectionRevision(name, attributes), attributes = attributes};
        }

        public static string CombineRevision(IEnumerable<SectionRevisions> sections)
        {
            string text = string.Join("|", (sections ?? Array.Empty<SectionRevisions>()).Select(s => (s?.name ?? "") + ":" + (s?.revision ?? "")));
            return Fingerprint("context\n" + text).Substring(0, ContextRevisionLength);
        }

        public static ContextBaseline CreateBaseline(string revision, string generatedUtc, IEnumerable<SectionRevisions> sections)
        {
            return new ContextBaseline {
                revision = revision ?? "",
                generatedUtc = generatedUtc ?? "",
                sections = (sections ?? Array.Empty<SectionRevisions>()).Select(s => new SectionRevisions {
                    name = s?.name ?? "",
                    revision = s?.revision ?? "",
                    attributes = (s?.attributes ?? Array.Empty<AttributeRevision>()).Select(a => new AttributeRevision {key = a?.key ?? "", revision = a?.revision ?? ""}).ToArray()
                }).ToArray()
            };
        }

        public static ContextDiff Diff(ContextBaseline previous, IEnumerable<SectionRevisions> currentSections)
        {
            var current = (currentSections ?? Array.Empty<SectionRevisions>()).Where(s => s != null).ToList();
            var changedSections = new List<string>();
            var unchangedSections = new List<string>();
            var changedAttributes = new List<string>();
            var unchangedAttributes = new List<string>();
            if(previous == null)
            {
                foreach(var section in current)
                {
                    changedSections.Add(section.name);
                    foreach(var attr in section.attributes ?? Array.Empty<AttributeRevision>()) changedAttributes.Add(attr.key);
                }
                return new ContextDiff {
                    unchanged = false, changedSections = changedSections.ToArray(), unchangedSections = Array.Empty<string>(),
                    changedAttributes = changedAttributes.Distinct(StringComparer.Ordinal).ToArray(), unchangedAttributes = Array.Empty<string>()
                };
            }
            var previousSections = (previous.sections ?? Array.Empty<SectionRevisions>()).Where(s => s != null)
                .GroupBy(s => s.name ?? "", StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var previousAttributes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach(var section in previousSections.Values)
                foreach(var attr in section.attributes ?? Array.Empty<AttributeRevision>())
                    if(attr != null && !string.IsNullOrEmpty(attr.key)) previousAttributes[attr.key] = attr.revision;
            var currentAttributeKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach(var section in current)
            {
                string name = section.name ?? "";
                bool sectionChanged = !previousSections.TryGetValue(name, out var oldSection) ||
                    !string.Equals(oldSection.revision, section.revision, StringComparison.Ordinal);
                if(sectionChanged) changedSections.Add(name); else unchangedSections.Add(name);
                foreach(var attr in section.attributes ?? Array.Empty<AttributeRevision>())
                {
                    if(attr == null) continue;
                    string key = attr.key ?? "";
                    currentAttributeKeys.Add(key);
                    bool attributeChanged = !previousAttributes.TryGetValue(key, out var oldRevision) ||
                        !string.Equals(oldRevision, attr.revision, StringComparison.Ordinal);
                    if(attributeChanged) changedAttributes.Add(key); else unchangedAttributes.Add(key);
                }
            }
            foreach(var oldKey in previousAttributes.Keys)
                if(!currentAttributeKeys.Contains(oldKey)) changedAttributes.Add(oldKey);
            var diff = new ContextDiff {
                changedSections = changedSections.Distinct(StringComparer.Ordinal).ToArray(),
                unchangedSections = unchangedSections.Distinct(StringComparer.Ordinal).ToArray(),
                changedAttributes = changedAttributes.Distinct(StringComparer.Ordinal).ToArray(),
                unchangedAttributes = unchangedAttributes.Distinct(StringComparer.Ordinal).ToArray()
            };
            diff.unchanged = diff.changedSections.Length == 0 && diff.changedAttributes.Length == 0;
            return diff;
        }

        public static bool MatchesRevision(string left, string right) =>
            string.Equals((left ?? "").Trim(), (right ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        public static FreshnessResult Evaluate(IEnumerable<SectionRevisions> currentSections, string currentRevision,
            ContextExpectation expectation, DateTime nowUtc, string currentAttemptRevision = null)
        {
            DateTime now = nowUtc.Kind == DateTimeKind.Utc ? nowUtc : nowUtc.ToUniversalTime();
            var result = new FreshnessResult {
                evaluatedUtc = now.ToString("O", CultureInfo.InvariantCulture),
                conflicts = Array.Empty<RevisionConflict>(), staleReasons = Array.Empty<string>(),
                changedSections = Array.Empty<string>(), changedAttributes = Array.Empty<string>(),
                fresh = true, stale = false, requiresFreshVerification = false, safeResume = true, resumeMode = "safe-resume",
                resumeInstruction = "No stale expectation was supplied; treat facts as observed at generatedUtc and re-check before state-changing actions."
            };
            if(expectation == null) return result;

            var conflicts = new List<RevisionConflict>();
            if(!string.IsNullOrWhiteSpace(expectation.revision) && !MatchesRevision(currentRevision, expectation.revision))
                conflicts.Add(new RevisionConflict {scope = "revision", key = "revision", expected = expectation.revision.Trim(), current = currentRevision ?? ""});

            var sections = (currentSections ?? Array.Empty<SectionRevisions>()).Where(s => s != null).ToList();
            foreach(var expected in expectation.sections ?? Array.Empty<KeyRevision>())
            {
                if(expected == null || string.IsNullOrWhiteSpace(expected.key)) continue;
                var actual = sections.FirstOrDefault(s => string.Equals(s.name, expected.key, StringComparison.Ordinal));
                if(actual == null || !string.Equals(actual.revision, expected.revision, StringComparison.Ordinal))
                    conflicts.Add(new RevisionConflict {scope = "section", key = expected.key, expected = expected.revision ?? "", current = actual == null ? "missing" : actual.revision});
            }
            foreach(var expected in expectation.attributes ?? Array.Empty<KeyRevision>())
            {
                if(expected == null || string.IsNullOrWhiteSpace(expected.key)) continue;
                AttributeRevision actual = null;
                foreach(var section in sections)
                {
                    actual = (section.attributes ?? Array.Empty<AttributeRevision>()).FirstOrDefault(a => a != null && string.Equals(a.key, expected.key, StringComparison.Ordinal));
                    if(actual != null) break;
                }
                if(actual == null || !string.Equals(actual.revision, expected.revision, StringComparison.Ordinal))
                    conflicts.Add(new RevisionConflict {scope = "attribute", key = expected.key, expected = expected.revision ?? "", current = actual == null ? "missing" : actual.revision});
            }
            if(!string.IsNullOrWhiteSpace(expectation.attemptRevision) &&
               !string.Equals(currentAttemptRevision ?? "", expectation.attemptRevision.Trim(), StringComparison.OrdinalIgnoreCase))
                conflicts.Add(new RevisionConflict {scope = "attempt", key = "attemptRevision", expected = expectation.attemptRevision.Trim(), current = currentAttemptRevision ?? ""});

            if(!string.IsNullOrWhiteSpace(expectation.generatedUtc) && expectation.maxAgeSeconds > 0)
            {
                if(!TryParseCanonicalUtc(expectation.generatedUtc, out var observed))
                    conflicts.Add(new RevisionConflict {scope = "ttl", key = "generatedUtc", expected = "canonical-utc", current = expectation.generatedUtc});
                else
                {
                    int age = (int)Math.Floor((now - observed).TotalSeconds);
                    if(age < 0) age = 0;
                    result.ageSeconds = age;
                    if(age > expectation.maxAgeSeconds)
                    {
                        result.expired = true;
                        conflicts.Add(new RevisionConflict {scope = "ttl", key = "ageSeconds", expected = "<= " + expectation.maxAgeSeconds, current = age.ToString(CultureInfo.InvariantCulture)});
                    }
                }
            }
            if(conflicts.Count == 0) return result;

            result.conflicts = conflicts.Take(MaxEvaluatedItems).ToArray();
            result.staleReasons = result.conflicts.Select(c => c.scope + ":" + c.key).Distinct(StringComparer.Ordinal).ToArray();
            result.changedSections = result.conflicts.Where(c => c.scope == "section").Select(c => c.key).Distinct(StringComparer.Ordinal).ToArray();
            result.changedAttributes = result.conflicts.Where(c => c.scope == "attribute").Select(c => c.key).Distinct(StringComparer.Ordinal).ToArray();
            result.stale = true;
            result.fresh = false;
            result.requiresFreshVerification = true;
            result.safeResume = false;
            result.resumeMode = "reverify-required";
            result.resumeInstruction = "Do not replay previous state-changing requests. Re-read tutor_context, re-verify " +
                string.Join(", ", result.staleReasons.Take(8)) + ", then resume from the current observed state and ask before any approved=true action.";
            return result;
        }

        public static bool TryParseCanonicalUtc(string value, out DateTime parsed)
        {
            parsed = default(DateTime);
            if(string.IsNullOrEmpty(value)) return false;
            if(!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)) return false;
            if(parsed.Kind != DateTimeKind.Utc) return false;
            return string.Equals(value, parsed.ToString("O", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
    }
}
