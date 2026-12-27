using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Marks fixtures created by the permission-controlled Editor transaction API.
    [Serializable]
    public class TutorStudyOwnedFixture : MonoBehaviour
    {
        public string fixtureId;
    }

    // X13 v1.24 bounded, explicit edit transactions. Only TutorStudyPractice_*
    // fixtures are changed; no arbitrary code, assets or learner objects are edited.
    public static class TutorControlledEditing
    {
        public const string Schema = "tutor-controlled-edit-1";
        public const string PlanSchema = "tutor-controlled-edit-preview-1";
        public const string Capability = "edit";
        public const int MaxHistory = 16, MaxValueLength = 160, MaxNameLength = 64;
        public static readonly string[] Operations = {"create-fixture", "add-component", "set-property"};
        public static readonly string[] AllowedComponents = {
            "BoxCollider", "SphereCollider", "CapsuleCollider", "Rigidbody", "CharacterController",
            "AudioSource", "Light", "Camera", "Animator", "MeshFilter", "MeshRenderer"
        };

        [Serializable] public class Plan
        {
            public string schema = PlanSchema, version, generatedUtc, planId, operation, target, component, property, value;
            public string sceneName, stateSeal, requiresCapability = Capability, expectedChange, currentState, proposedState;
            public bool readOnly = true, dryRun = true, allowed, owned, requiresApproval = true, sceneDirty;
            public string[] issues, limitations, items;
        }
        [Serializable] public class Entry
        {
            public string id, timestampUtc, operation, target, component, property, value, previousValue, planId, stateSeal, attribution = "tutor-controlled-edit", sceneName;
            public bool rolledBack, createdObject, ownedComponent;
            public long ownedComponentId;
            public string[] items;
        }
        [Serializable] public class Result
        {
            public string schema = Schema, version, generatedUtc, planId, entryId, operation, target;
            public bool applied, rolledBack, denied, conflict, requiresApproval = true, requiresCapability = true;
            public string capability = Capability, verification, attribution = "tutor-controlled-edit", sceneName;
            public bool sceneDirtyBefore, sceneDirtyAfter;
            public string[] issues, limitations, items;
        }
        [Serializable] public class HistoryReport
        {
            public string schema = Schema, version;
            public int total, rolledBack, active;
            public Entry[] entries;
            public string[] items;
        }

        private static readonly List<Entry> History = new List<Entry>();

        public static void ClearHistory() => History.Clear();
        public static HistoryReport GetHistory()
        {
            var entries = History.ToArray();
            var items = new List<string> {
                "history.count=" + entries.Length, "history.bound=" + MaxHistory,
                "history.active=" + entries.Count(e => !e.rolledBack), "history.rolledBack=" + entries.Count(e => e.rolledBack),
                "history.note=in-memory session journal; no learner objects, assets or scripts are edited"
            };
            foreach(var e in entries) items.Add("history[" + e.id + "]=" + e.operation + ";" + e.target + ";rolledBack=" + e.rolledBack);
            return new HistoryReport {
                version = LocalBridge.Version, total = entries.Length, rolledBack = entries.Count(e => e.rolledBack),
                active = entries.Count(e => !e.rolledBack), entries = entries, items = items.ToArray()
            };
        }

        public static Plan Preview(string operation, string target, string component = "", string property = "", string value = "")
        {
            operation = (operation ?? "").Trim().ToLowerInvariant();
            target = (target ?? "").Trim();
            component = (component ?? "").Trim();
            property = (property ?? "").Trim();
            value = value ?? "";
            var scene = SceneManager.GetActiveScene();
            var p = new Plan {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                operation = operation, target = target, component = component, property = property, value = value,
                sceneName = scene.IsValid() ? scene.name : "none", sceneDirty = scene.IsValid() && scene.isDirty,
                issues = Array.Empty<string>(), limitations = new[] {
                    "Preview is read-only; apply requires trusted task scope 'edit' and approved=true.",
                    "Only TutorStudyPractice_* fixtures and an allowlisted component/property set are editable; arbitrary scripts, assets and learner objects are rejected.",
                    "No automatic scene save is performed; unsaved scene state is reported before and after apply."
                }
            };
            var issues = new List<string>();
            if(!Operations.Contains(operation))
                issues.Add("Unsupported operation. Allowed: " + string.Join(", ", Operations) + "; script edits and asset creation are not auto-applied.");
            if(!scene.IsValid() || !scene.isLoaded) issues.Add("No loaded active scene.");
            if(EditorApplication.isPlayingOrWillChangePlaymode) issues.Add("Controlled editing is only available in Edit mode, not during Play mode transitions.");
            if(target.Length == 0 || target.Length > MaxNameLength) issues.Add("Target name must be 1-" + MaxNameLength + " characters.");
            if(value.Length > MaxValueLength) issues.Add("Value exceeds " + MaxValueLength + " characters.");
            var existing = target.Length == 0 ? null : FindFixture(target);
            if(operation == "create-fixture")
            {
                if(!target.StartsWith("TutorStudyPractice_", StringComparison.Ordinal)) issues.Add("Created fixtures must use the TutorStudyPractice_ prefix.");
                if(existing != null) issues.Add("A TutorStudy-owned fixture with that name already exists; delete it manually or choose a new name.");
                if(component.Length > 0 && !AllowedComponents.Contains(component)) issues.Add("Component is not in the controlled-edit allowlist.");
                p.currentState = "absent";
                p.proposedState = "GameObject(" + target + ")+TutorStudyOwnedFixture" + (component.Length > 0 ? "+" + component : "");
                p.expectedChange = "create owned practice fixture";
            }
            else if(operation == "add-component")
            {
                if(existing == null) issues.Add("Only an existing TutorStudy-owned fixture may receive a component.");
                if(!AllowedComponents.Contains(component)) issues.Add("Component is not in the controlled-edit allowlist.");
                if(existing != null && component.Length > 0 && FindComponent(existing, component) != null) issues.Add("Fixture already has " + component + ".");
                p.owned = existing != null;
                p.currentState = existing == null ? "missing" : "owned fixture components=" + existing.GetComponents<Component>().Length;
                p.proposedState = existing == null ? "rejected" : "add " + component;
                p.expectedChange = "add allowlisted component to owned fixture";
            }
            else if(operation == "set-property")
            {
                if(existing == null) issues.Add("Only an existing TutorStudy-owned fixture property may be set.");
                p.owned = existing != null;
                string previous;
                string error;
                if(existing != null)
                {
                    previous = ReadCurrent(existing, component, property, out error);
                    if(!string.IsNullOrEmpty(error)) issues.Add(error);
                    p.currentState = previous ?? "unresolved";
                    p.proposedState = property + "=" + value;
                    p.expectedChange = "set " + (string.IsNullOrEmpty(component) ? "Transform" : component) + "." + property;
                }
                else { p.currentState = "missing"; p.proposedState = "rejected"; p.expectedChange = "none"; }
            }
            else { p.currentState = "unsupported"; p.proposedState = "rejected"; p.expectedChange = "none"; }
            p.issues = issues.Take(16).ToArray();
            p.allowed = issues.Count == 0;
            p.stateSeal = existing != null ? StateFingerprint(existing) : "absent|" + SceneFingerprint(scene);
            p.planId = Hash(operation + "|" + target + "|" + component + "|" + property + "|" + value + "|" +
                (scene.IsValid() ? scene.path : "") + "|" + (existing != null ? TutorIdentity.ObjectIdText(existing) : "none") + "|" + p.stateSeal + "|" + History.Count);
            p.items = new[] {
                "plan.id=" + p.planId, "plan.operation=" + p.operation, "plan.target=" + p.target,
                "plan.allowed=" + (p.allowed ? "true" : "false"), "plan.dryRun=true", "plan.readOnly=true",
                "plan.requiresCapability=" + Capability, "plan.requiresApproval=true", "plan.scene=" + p.sceneName,
                "plan.sceneDirty=" + (p.sceneDirty ? "true" : "false"), "plan.expected=" + p.expectedChange,
                "plan.issueCount=" + p.issues.Length
            }.Concat(p.issues.Select(i => "plan.issue=" + i)).ToArray();
            return p;
        }

        public static Result Apply(Plan preview, bool capabilityGranted, bool approved)
        {
            if(preview == null) throw new ArgumentNullException(nameof(preview));
            var scene = SceneManager.GetActiveScene();
            var result = new Result {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                planId = preview.planId ?? "", operation = preview.operation ?? "", target = preview.target ?? "",
                sceneName = preview.sceneName ?? "", sceneDirtyBefore = preview.sceneDirty,
                issues = Array.Empty<string>(), limitations = new[] {
                    "Applies only one bounded allowlisted transaction to TutorStudyPractice_* fixtures; never saves scenes, edits scripts/assets or changes learner progress.",
                    "Rollback uses the session journal and refuses when learner changes or children are detected; restarting the Editor clears undo entries and owned fixtures may require manual cleanup."
                }
            };
            var issues = new List<string>();
            if(!capabilityGranted) { result.denied = true; issues.Add("Trusted task capability 'edit' is required; no change applied."); }
            if(!approved) { result.denied = true; issues.Add("Explicit learner approved=true is required; no change applied."); }
            var fresh = Preview(preview.operation, preview.target, preview.component, preview.property, preview.value);
            if(!fresh.allowed) issues.AddRange(fresh.issues);
            if(fresh.planId != preview.planId) { result.conflict = true; issues.Add("Plan is stale or conflicting; preview again before applying."); }
            if(issues.Count > 0)
            {
                result.issues = issues.Take(16).ToArray();
                result.items = new[] {"edit.applied=false", "edit.denied=" + (result.denied ? "true" : "false"), "edit.conflict=" + (result.conflict ? "true" : "false")}
                    .Concat(result.issues.Select(i => "edit.issue=" + i)).ToArray();
                return result;
            }
            var entry = new Entry {
                id = Guid.NewGuid().ToString("N"), timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                operation = preview.operation, target = preview.target, component = preview.component, property = preview.property,
                value = preview.value, planId = preview.planId, sceneName = scene.name
            };
            try
            {
                GameObject appliedGo = null;
                if(preview.operation == "create-fixture")
                {
                    var go = new GameObject(preview.target);
                    appliedGo = go;
                    var marker = go.AddComponent<TutorStudyOwnedFixture>();
                    marker.fixtureId = entry.id;
                    entry.createdObject = true;
                    if(!string.IsNullOrEmpty(preview.component))
                    {
                        var added = AddAllowed(go, preview.component);
                        marker.fixtureId = entry.id;
                        if(added != null) { entry.component = preview.component; entry.ownedComponent = true; }
                    }
                }
                else
                {
                    var go = FindFixture(preview.target);
                    appliedGo = go;
                    if(preview.operation == "add-component")
                    {
                        var added = AddAllowed(go, preview.component);
                        if(added == null) throw new InvalidOperationException("Component could not be added: " + preview.component);
                        entry.ownedComponent = true;
                        entry.ownedComponentId = TutorIdentity.ObjectId(added);
                    }
                    else if(preview.operation == "set-property")
                    {
                        string error;
                        entry.previousValue = WriteValue(go, preview.component, preview.property, preview.value, out error);
                        if(!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
                    }
                }
                entry.stateSeal = StateFingerprint(appliedGo);
                entry.items = new[] {"entry.id=" + entry.id, "entry.operation=" + entry.operation, "entry.target=" + entry.target,
                    "entry.attribution=tutor-controlled-edit", "entry.applied=true"};
                History.Add(entry);
                if(History.Count > MaxHistory) History.RemoveAt(0);
                result.applied = true;
                result.entryId = entry.id;
                result.verification = VerifyApplied(preview);
                result.sceneDirtyAfter = scene.IsValid() && scene.isDirty;
                result.items = new[] {
                    "edit.applied=true", "edit.entry=" + entry.id, "edit.operation=" + preview.operation,
                    "edit.target=" + preview.target, "edit.attribution=tutor-controlled-edit",
                    "edit.sceneDirtyBefore=" + (result.sceneDirtyBefore ? "true" : "false"),
                    "edit.sceneDirtyAfter=" + (result.sceneDirtyAfter ? "true" : "false"),
                    "edit.verification=" + result.verification
                };
            }
            catch(Exception e)
            {
                result.applied = false;
                result.issues = new[] {e.GetType().Name + ": " + e.Message};
                result.items = new[] {"edit.applied=false", "edit.issue=" + e.Message, "edit.attribution=tutor-controlled-edit"};
            }
            return result;
        }

        public static Result Rollback(string entryId, bool capabilityGranted, bool approved)
        {
            var result = new Result {
                version = LocalBridge.Version, generatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                operation = "rollback", issues = Array.Empty<string>(),
                limitations = new[] {"Rollback undoes only the latest matching session-journal entry owned by TutorStudy; no learner objects or assets are touched."}
            };
            var issues = new List<string>();
            if(!capabilityGranted) { result.denied = true; issues.Add("Trusted task capability 'edit' is required; no rollback applied."); }
            if(!approved) { result.denied = true; issues.Add("Explicit learner approved=true is required; no rollback applied."); }
            Entry entry = null;
            if(!string.IsNullOrEmpty(entryId)) entry = History.LastOrDefault(e => e.id == entryId && !e.rolledBack);
            else entry = History.LastOrDefault(e => !e.rolledBack);
            if(entry == null) issues.Add("No active owned transaction matches the rollback request.");
            if(issues.Count > 0 || entry == null)
            {
                result.issues = issues.ToArray();
                result.items = new[] {"edit.rolledBack=false"}.Concat(issues.Select(i => "edit.issue=" + i)).ToArray();
                return result;
            }
            var rollbackGo = FindFixture(entry.target);
            if(rollbackGo == null)
            {
                result.conflict = true;
                result.rolledBack = false;
                result.issues = new[] {"Owned fixture is missing; rollback cannot locate it."};
                result.items = new[] {"edit.rolledBack=false", "edit.conflict=true", "edit.issue=" + result.issues[0]};
                return result;
            }
            if(entry.operation == "create-fixture" || entry.operation == "add-component")
            {
                bool changed = rollbackGo.transform.childCount > 0 || (!string.IsNullOrEmpty(entry.stateSeal) && StateFingerprint(rollbackGo) != entry.stateSeal);
                if(changed)
                {
                    result.conflict = true;
                    result.rolledBack = false;
                    result.issues = new[] {"Rollback refused: learner changes or additional children/components were detected after apply. No object or component was destroyed."};
                    result.items = new[] {"edit.rolledBack=false", "edit.conflict=true", "edit.issue=" + result.issues[0]};
                    return result;
                }
            }
            if(entry.operation == "set-property")
            {
                string currentError;
                string current = ReadCurrent(rollbackGo, entry.component, entry.property, out currentError);
                if(!string.IsNullOrEmpty(currentError) || current != entry.value)
                {
                    result.conflict = true;
                    result.rolledBack = false;
                    result.issues = new[] {"Rollback refused: the property changed after apply and would overwrite learner state."};
                    result.items = new[] {"edit.rolledBack=false", "edit.conflict=true", "edit.issue=" + result.issues[0]};
                    return result;
                }
            }
            try
            {
                var go = rollbackGo;
                if(entry.operation == "create-fixture")
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
                else if(entry.operation == "add-component")
                {
                    var c = entry.ownedComponentId != 0 ? go.GetComponents<Component>().FirstOrDefault(x => x != null && TutorIdentity.ObjectId(x) == entry.ownedComponentId) : FindComponent(go, entry.component);
                    if(c == null) throw new InvalidOperationException("Controlled component no longer exists; rollback cannot locate the owned component.");
                    UnityEngine.Object.DestroyImmediate(c);
                }
                else if(entry.operation == "set-property")
                {
                    string error;
                    WriteValue(go, entry.component, entry.property, entry.previousValue, out error);
                    if(!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
                }
                entry.rolledBack = true;
                result.rolledBack = true;
                result.entryId = entry.id;
                result.target = entry.target;
                result.operation = entry.operation;
                result.verification = "owned transaction marked rolledBack=true; scene saved=false";
                result.sceneDirtyAfter = SceneManager.GetActiveScene().IsValid() && SceneManager.GetActiveScene().isDirty;
                result.items = new[] {"edit.rolledBack=true", "edit.entry=" + entry.id, "edit.target=" + entry.target,
                    "edit.operation=" + entry.operation, "edit.verification=" + result.verification};
            }
            catch(Exception e)
            {
                result.rolledBack = false;
                result.issues = new[] {e.GetType().Name + ": " + e.Message};
                result.items = new[] {"edit.rolledBack=false", "edit.issue=" + e.Message};
            }
            return result;
        }

        private static string StateFingerprint(GameObject go)
        {
            if(go == null) return "missing";
            try
            {
                var sb = new StringBuilder();
                sb.Append(go.name).Append('|').Append(TutorIdentity.ObjectId(go));
                sb.Append('|').Append(Fmt(go.transform.position)).Append('|').Append(Fmt(go.transform.eulerAngles)).Append('|').Append(Fmt(go.transform.localScale));
                var transforms = go.GetComponentsInChildren<Transform>(true).OrderBy(t => TutorIdentity.ObjectId(t)).ToArray();
                foreach(var t in transforms)
                    sb.Append("|t:").Append(t == null ? "null" : (t.name + "#" + TutorIdentity.ObjectId(t) + "@" + TutorIdentity.ObjectIdText(t.parent)));
                var components = go.GetComponents<Component>().OrderBy(c => TutorIdentity.ObjectId(c)).ToArray();
                foreach(var c in components)
                {
                    if(c == null) { sb.Append("|null"); continue; }
                    string json = "";
                    try { json = EditorJsonUtility.ToJson(c); } catch { json = c.GetType().Name; }
                    sb.Append('|').Append(c.GetType().Name).Append('#').Append(TutorIdentity.ObjectId(c)).Append(':').Append(Hash(json));
                }
                return Hash(sb.ToString());
            }
            catch { return "unavailable"; }
        }
        private static string SceneFingerprint(Scene scene)
        {
            if(!scene.IsValid() || !scene.isLoaded) return "none";
            try
            {
                var sb = new StringBuilder(scene.name).Append('|').Append(scene.path).Append('|').Append(scene.rootCount);
                foreach(var root in scene.GetRootGameObjects().OrderBy(g => TutorIdentity.ObjectId(g)).Take(256))
                    sb.Append('|').Append(root.name).Append('#').Append(TutorIdentity.ObjectId(root));
                return Hash(sb.ToString());
            }
            catch { return "unavailable"; }
        }
        private static GameObject FindFixture(string name)
        {
            var scene = SceneManager.GetActiveScene();
            if(!scene.IsValid() || string.IsNullOrEmpty(name)) return null;
            foreach(var root in scene.GetRootGameObjects())
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
                if(t.name == name && t.GetComponent<TutorStudyOwnedFixture>() != null) return t.gameObject;
            return null;
        }
        private static Component FindComponent(GameObject go, string componentName)
        {
            if(go == null || string.IsNullOrEmpty(componentName)) return null;
            return go.GetComponents<Component>().FirstOrDefault(c => c != null && string.Equals(c.GetType().Name, componentName, StringComparison.Ordinal));
        }
        private static Component AddAllowed(GameObject go, string componentName)
        {
            if(go == null || !AllowedComponents.Contains(componentName)) throw new InvalidOperationException("Component is not allowlisted.");
            Type type = AllowedComponents.Contains(componentName) ? Type.GetType("UnityEngine." + componentName + ", UnityEngine") : null;
            if(type == null) type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine." + componentName)).FirstOrDefault(t => t != null);
            if(type == null || !typeof(Component).IsAssignableFrom(type)) throw new InvalidOperationException("Component type unavailable: " + componentName);
            return go.AddComponent(type);
        }
        private static string ReadCurrent(GameObject go, string component, string property, out string error)
        {
            error = null;
            try
            {
                if(string.IsNullOrEmpty(component) || component == "Transform")
                {
                    switch(property)
                    {
                        case "position": return Fmt(go.transform.position);
                        case "rotation": case "eulerAngles": return Fmt(go.transform.eulerAngles);
                        case "localPosition": return Fmt(go.transform.localPosition);
                        case "localRotation": case "localEulerAngles": return Fmt(go.transform.localEulerAngles);
                        case "localScale": case "scale": return Fmt(go.transform.localScale);
                    }
                    error = "Supported Transform properties: position, rotation, eulerAngles, localPosition, localRotation, localEulerAngles, localScale, scale.";
                    return null;
                }
                var c = FindComponent(go, component);
                if(c == null) { error = "Component not found on owned fixture: " + component; return null; }
                var so = new SerializedObject(c); var p = so.FindProperty(property);
                if(p == null) { error = "Serialized property not found: " + component + "." + property; return null; }
                return ReadProperty(p);
            }
            catch(Exception e) { error = e.GetType().Name + ": " + e.Message; return null; }
        }
        private static string WriteValue(GameObject go, string component, string property, string value, out string error)
        {
            error = null;
            try
            {
                if(string.IsNullOrEmpty(component) || component == "Transform")
                {
                    Vector3 v; if(!TryVector(value, out v)) { error = "Expected a Vector3 value like 1,2,3."; return null; }
                    string transformPrevious = ReadCurrent(go, component, property, out error); if(!string.IsNullOrEmpty(error)) return null;
                    switch(property)
                    {
                        case "position": go.transform.position = v; return transformPrevious;
                        case "rotation": case "eulerAngles": go.transform.eulerAngles = v; return transformPrevious;
                        case "localPosition": go.transform.localPosition = v; return transformPrevious;
                        case "localRotation": case "localEulerAngles": go.transform.localEulerAngles = v; return transformPrevious;
                        case "localScale": case "scale": go.transform.localScale = v; return transformPrevious;
                    }
                    error = "Unsupported Transform property.";
                    return null;
                }
                var c = FindComponent(go, component);
                if(c == null) { error = "Component not found on owned fixture: " + component; return null; }
                var so = new SerializedObject(c); var p = so.FindProperty(property);
                if(p == null) { error = "Serialized property not found: " + component + "." + property; return null; }
                string previous = ReadProperty(p);
                switch(p.propertyType)
                {
                    case SerializedPropertyType.Boolean: bool b; if(!bool.TryParse(value, out b)) { error = "Expected true or false."; return null; } p.boolValue = b; break;
                    case SerializedPropertyType.Integer: int n; if(!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) { error = "Expected integer."; return null; } p.intValue = n; break;
                    case SerializedPropertyType.Float: float f; if(!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) { error = "Expected float."; return null; } p.floatValue = f; break;
                    case SerializedPropertyType.String: p.stringValue = value; break;
                    default: error = "Only bool/int/float/string serialized properties are editable in this bounded transaction."; return null;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                return previous;
            }
            catch(Exception e) { error = e.GetType().Name + ": " + e.Message; return null; }
        }
        private static string ReadProperty(SerializedProperty p)
        {
            switch(p.propertyType)
            {
                case SerializedPropertyType.Boolean: return p.boolValue ? "true" : "false";
                case SerializedPropertyType.Integer: return p.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Float: return p.floatValue.ToString("R", CultureInfo.InvariantCulture);
                case SerializedPropertyType.String: return p.stringValue ?? "";
                default: return "";
            }
        }
        private static string VerifyApplied(Plan p)
        {
            var go = FindFixture(p.target);
            if(go == null) return "failed:fixture-missing";
            if(p.operation == "create-fixture") return "verified:fixture-created;components=" + go.GetComponents<Component>().Length;
            if(p.operation == "add-component") return "verified:component-present=" + (FindComponent(go, p.component) != null);
            if(p.operation == "set-property")
            {
                string error; string actual = ReadCurrent(go, p.component, p.property, out error);
                return string.IsNullOrEmpty(error) && actual == p.value ? "verified:property=" + actual : "failed:property=" + (error ?? actual);
            }
            return "verified:owned";
        }
        private static bool TryVector(string text, out Vector3 value)
        {
            value = default(Vector3);
            var parts = (text ?? "").Split(',');
            if(parts.Length != 3) return false;
            float x, y, z;
            return float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
                float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y) &&
                float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out z) &&
                (value = new Vector3(x, y, z)) == value;
        }
        private static string Fmt(Vector3 v) => v.x.ToString("R", CultureInfo.InvariantCulture) + "," +
            v.y.ToString("R", CultureInfo.InvariantCulture) + "," + v.z.ToString("R", CultureInfo.InvariantCulture);
        private static string Hash(string text)
        {
            using(var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""))).Replace("-", "").ToLowerInvariant();
        }
    }
}
