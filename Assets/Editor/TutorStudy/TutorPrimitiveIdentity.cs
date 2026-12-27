using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace TutorStudy
{
    // Read-only primitive geometry and support inspection for lesson checks.
    // It identifies shapes from mesh bounds/vertices plus collider or controller
    // dimensions, never from the GameObject name alone. Unknown evidence is
    // reported explicitly and never treated as a pass.
    [Serializable]
    public sealed class TutorPrimitiveAssessment
    {
        public string schema = TutorPrimitiveIdentity.Schema;
        public string expectedShape = "", actualShape = "", outcome = "unknown", evidence = "observed", basis = "", confidence = "medium";
        public bool passed, alternative, fallback, supportPresent, dimensionsValid = true;
        public string detail = "", guidance = "", summary = "", current = "", expected = "";
        public float meshHeight, meshWidth, supportHeight, supportRadius;
        public string[] components = Array.Empty<string>();
        public string[] blockers = Array.Empty<string>();
    }

    public static class TutorPrimitiveIdentity
    {
        public const string Schema = "tutor-primitive-identity-1";
        public const int MaxVisualComponents = 32, MaxRenderers = 128, MaxVertices = 60000, MaxSupportComponents = 64;
        public const float DimensionTolerance = 0.04f, RadiusTolerance = 0.02f, CenterTolerance = 0.05f;

        public static string CanonicalShape(string raw)
        {
            string value = (raw ?? "").Trim().ToLowerInvariant();
            if(value == "capsule") return "Capsule";
            if(value == "sphere") return "Sphere";
            if(value == "cube" || value == "box") return "Cube";
            if(value == "cylinder") return "Cylinder";
            if(value == "plane") return "Plane";
            if(value == "quad") return "Quad";
            return "";
        }

        private static string Number(float value) => value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        public static TutorPrimitiveAssessment Assess(GameObject target, string expectedValue, string[] allowedShapeAlternatives = null, bool allowFunctionalAlternatives = false)
        {
            var result = new TutorPrimitiveAssessment();
            string rawExpected = (expectedValue ?? "").Trim();
            string expected = CanonicalShape(rawExpected);
            result.expectedShape = expected.Length > 0 ? expected : rawExpected;
            if(target == null)
            {
                result.outcome = "missing";
                result.detail = "Target object was not found in the active scene.";
                result.guidance = "Add the target object or check its name in the Hierarchy.";
                return result;
            }
            result.components = Components(target);
            result.expected = ExpectedDescription(expected, rawExpected);

            Mesh mesh = null;
            Transform meshTransform = null;
            string ambiguous = "";
            string meshName = "";
            int visualCount = FindVisualMesh(target, out mesh, out meshTransform, out ambiguous);
            if(visualCount == 0)
            {
                result.outcome = "missing";
                result.detail = "No MeshFilter or SkinnedMeshRenderer mesh was found on " + target.name + " or its children.";
                result.guidance = "Add a visual primitive or assign a mesh in the Inspector (Mesh Filter > Mesh), then re-check. Nothing was changed automatically.";
                result.current = "mesh=none";
                return result;
            }
            if(visualCount > 1)
            {
                result.outcome = "ambiguous";
                result.detail = "More than one visual mesh is attached to " + target.name + " (" + ambiguous + "); geometry cannot be attributed to one shape.";
                result.guidance = "Use one visual mesh for the checked object or use a full hierarchy path. Nothing was changed automatically.";
                result.current = "meshes=" + visualCount + "; " + ambiguous;
                return result;
            }
            meshName = mesh != null ? (mesh.name ?? "") : "";
            if(mesh == null)
            {
                result.outcome = "missing";
                result.detail = "The visual renderer on " + target.name + " has no mesh assigned.";
                result.guidance = "Assign a mesh in the Inspector (Mesh Filter > Mesh). Nothing was changed automatically.";
                result.current = "mesh=none";
                return result;
            }

            string actual;
            string basis;
            string signature;
            bool fallback;
            string classifyDetail;
            ClassifyMesh(mesh, out actual, out basis, out fallback, out signature, out classifyDetail);
            bool unreadable = !mesh.isReadable || mesh.vertexCount <= 0 || mesh.vertexCount > MaxVertices;
            if(actual.Length == 0)
            {
                bool invalidBounds = !string.IsNullOrEmpty(classifyDetail) && (classifyDetail == "bounds:invalid" || classifyDetail == "bounds:zero");
                // Bounds/name fallback only when vertices cannot be read. The
                // bounds must corroborate the canonical name; a wrong name with
                // incompatible dimensions is never accepted.
                if(!invalidBounds && unreadable && !string.IsNullOrEmpty(classifyDetail) && classifyDetail.StartsWith("bounds:", StringComparison.Ordinal))
                {
                    string fromBounds = ShapeFromBounds(mesh, meshName);
                    if(fromBounds.Length > 0)
                    {
                        actual = fromBounds;
                        basis = "mesh-bounds+name";
                        fallback = true;
                        signature = classifyDetail;
                    }
                    else
                    {
                        actual = "";
                        basis = "mesh-bounds-unidentified";
                        fallback = true;
                        signature = classifyDetail;
                    }
                }
                if(actual.Length == 0 && !unreadable && !invalidBounds)
                {
                    actual = "Custom";
                    basis = "mesh-vertices";
                    signature = classifyDetail ?? "";
                }
                if(actual.Length == 0)
                {
                    actual = "Unknown";
                    result.basis = string.IsNullOrEmpty(result.basis) ? "unknown" : result.basis;
                }
            }
            result.actualShape = actual.Length > 0 ? actual : "Unknown";
            result.basis = basis;
            result.fallback = fallback;

            Vector3 meshScale = meshTransform != null ? Abs(meshTransform.lossyScale) : Vector3.one;
            Vector3 localSize = mesh.bounds.size;
            result.meshHeight = localSize.y * meshScale.y;
            result.meshWidth = Mathf.Max(localSize.x * meshScale.x, localSize.z * meshScale.z);
            string meshEvidence = "mesh=" + (meshName.Length > 0 ? meshName : "(unnamed)") + "; geometry=" + result.actualShape +
                "; worldSize=" + Number(localSize.x * meshScale.x) + "x" + Number(result.meshHeight) + "x" + Number(localSize.z * meshScale.z);
            if(signature.Length > 0) meshEvidence += "; signature=" + signature;
            result.current = meshEvidence;

            if(expected.Length > 0)
            {
                result.expected = "geometry=" + expected + "; height=" + Number(expected == "Capsule" || expected == "Cylinder" ? 2f : expected == "Plane" ? 0f : 1f) +
                    (expected == "Plane" ? "; width=10" : expected == "Capsule" || expected == "Cylinder" ? "; diameter=1" : expected == "Sphere" || expected == "Cube" ? "; size=1" : "");
            }

            if(expected.Length == 0)
            {
                // Legacy/custom mesh names are not standard primitives; keep
                // exact mesh-name matching as an explicit low-assurance fallback.
                bool nameMatch = rawExpected.Length > 0 && string.Equals(meshName, rawExpected, StringComparison.Ordinal);
                result.basis = nameMatch ? "mesh-name-fallback" : "mesh-name";
                result.confidence = "low";
                result.outcome = nameMatch ? "matched" : "wrong-primitive";
                result.passed = nameMatch;
                result.detail = nameMatch
                    ? "Verified by mesh name only; geometry was not classified as a standard primitive."
                    : target.name + " mesh should be " + rawExpected + "; found " + (meshName.Length > 0 ? meshName : "none") + ".";
                result.guidance = nameMatch ? "" : "Assign the expected mesh in the Inspector (Mesh Filter > Mesh).";
                result.current += "; evidence=mesh-name-only";
                return result;
            }

            // Collect supporting collision components on the target hierarchy.
            var support = Support(target);
            Capability supportInfo = SupportProfile(target, support, expected);
            result.supportPresent = supportInfo.present;
            result.supportHeight = supportInfo.height;
            result.supportRadius = supportInfo.radius;
            result.dimensionsValid = true;

            bool shapeMatches = string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
            bool alternativeAllowed = shapeMatches == false &&
                Allows(allowedShapeAlternatives, actual) &&
                string.Equals(expected, "Capsule", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(actual, "Sphere", StringComparison.OrdinalIgnoreCase);
            // Generic explicit alternatives: any listed shape may be considered
            // only when support evidence satisfies the expected collision profile.
            bool genericAlternative = !shapeMatches && actual.Length > 0 && actual != "Unknown" &&
                Allows(allowedShapeAlternatives, actual) && !string.Equals(expected, "Capsule", StringComparison.OrdinalIgnoreCase);

            if(shapeMatches)
            {
                bool dimensionFailure = false;
                string dimensionDetail = "";
                if(expected == "Capsule" || expected == "Cylinder")
                {
                    // The expected capsule profile is height 2, width 1 at the
                    // mesh level. If a capsule support component exists it must
                    // agree with the mesh and with a capsule-like 2:1 profile.
                    if(supportInfo.kind.Length > 0 && supportInfo.validProfile)
                    {
                        float h = result.meshHeight, w = result.meshWidth;
                        float tolH = Mathf.Max(DimensionTolerance, h * 0.03f);
                        float tolW = Mathf.Max(DimensionTolerance, w * 0.03f);
                        if(Mathf.Abs(supportInfo.height - h) > tolH || Mathf.Abs(supportInfo.radius * 2f - w) > tolW)
                        {
                            dimensionFailure = true;
                            dimensionDetail = supportInfo.kind + " world height " + Number(supportInfo.height) + " and diameter " + Number(supportInfo.radius * 2f) +
                                " do not match the " + actual + " mesh world height " + Number(h) + " and diameter " + Number(w) + ".";
                        }
                    }
                    if(!dimensionFailure && supportInfo.kind.Length > 0 && supportInfo.present && supportInfo.blocker.Length > 0)
                    {
                        dimensionFailure = true;
                        dimensionDetail = supportInfo.blocker;
                    }
                }
                else if(expected == "Sphere")
                {
                    if(supportInfo.kind == "SphereCollider" && (Mathf.Abs(supportInfo.radius * 2f - result.meshWidth) > Mathf.Max(RadiusTolerance, result.meshWidth * 0.04f)))
                    {
                        dimensionFailure = true;
                        dimensionDetail = "SphereCollider world diameter " + Number(supportInfo.radius * 2f) + " does not match the Sphere mesh world diameter " + Number(result.meshWidth) + ".";
                    }
                }
                else if(expected == "Cube")
                {
                    if(supportInfo.kind == "BoxCollider" && (Mathf.Abs(supportInfo.height - result.meshHeight) > Mathf.Max(DimensionTolerance, result.meshHeight * 0.04f) ||
                        Mathf.Abs(supportInfo.radius * 2f - result.meshWidth) > Mathf.Max(DimensionTolerance, result.meshWidth * 0.04f)))
                    {
                        dimensionFailure = true;
                        dimensionDetail = "BoxCollider world size does not match the Cube mesh world size.";
                    }
                }
                if(dimensionFailure)
                {
                    result.outcome = "wrong-dimensions";
                    result.passed = false;
                    result.dimensionsValid = false;
                    result.detail = target.name + " " + dimensionDetail + " " + GuidanceForDimensions(expected);
                    result.guidance = result.detail;
                    result.blockers = new[] { dimensionDetail };
                    return result;
                }
                result.outcome = "matched";
                result.passed = true;
                result.detail = fallback ? "Verified (geometry identified from mesh bounds/name and collider evidence; enable Read/Write for full vertex inspection)." : "Verified";
                result.summary = result.detail;
                return result;
            }

            if(alternativeAllowed || genericAlternative || (allowFunctionalAlternatives && (result.actualShape == "Unknown" || result.actualShape == "Custom") && CapsuleLikeBounds(mesh, result.meshWidth, result.meshHeight) && supportInfo.kind.Length > 0 && supportInfo.validProfile))
            {
                // Alternative visuals are accepted only when the actual support
                // component matches the expected capsule/primitive dimensions.
                bool supportOk = supportInfo.present && supportInfo.validProfile && supportInfo.enabled;
                string failure = "";
                if(!supportOk)
                {
                    if(supportInfo.kind.Length == 0)
                        failure = "No enabled CharacterController or CapsuleCollider was found for the compatible capsule profile.";
                    else if(!supportInfo.enabled)
                        failure = supportInfo.kind + " is disabled.";
                    else if(!supportInfo.validProfile)
                        failure = supportInfo.kind + " dimensions do not form the expected capsule profile.";
                    else
                        failure = "Support dimensions do not match.";
                }
                if(supportOk && expected == "Capsule")
                {
                    float expectedHeight = 2f, expectedRadius = .5f;
                    // The movement-setup sample uses Transform scale (1,1,1). For
                    // alternative shapes require the canonical capsule profile,
                    // scaled consistently with the object's transform if uniform.
                    Vector3 rootScale = Abs(target.transform.lossyScale);
                    float sx = Mathf.Max(rootScale.x, rootScale.z);
                    if(Mathf.Abs(supportInfo.height - expectedHeight * rootScale.y) > Mathf.Max(DimensionTolerance, expectedHeight * rootScale.y * 0.04f) ||
                       Mathf.Abs(supportInfo.radius - expectedRadius * sx) > Mathf.Max(RadiusTolerance, expectedRadius * sx * 0.05f) ||
                       Mathf.Abs(supportInfo.height - supportInfo.radius * 4f) > Mathf.Max(DimensionTolerance, supportInfo.height * 0.04f))
                    {
                        supportOk = false;
                        failure = supportInfo.kind + " has height " + Number(supportInfo.height) + " and radius " + Number(supportInfo.radius) +
                            "; the compatible capsule profile needs Height 2 and Radius 0.5 at Scale (1,1,1).";
                    }
                }
                if(supportOk)
                {
                    result.outcome = "compatible-alternative";
                    result.passed = true;
                    result.alternative = true;
                    result.detail = "Compatible alternative: " + result.actualShape + " visual geometry with " + supportInfo.kind + " world height " +
                        Number(supportInfo.height) + " and radius " + Number(supportInfo.radius) + " provides the required " + expected + " profile. Keep it or replace it with a " +
                        expected + " if you prefer the sample shape. Nothing was changed automatically.";
                    result.summary = result.detail;
                    result.guidance = "";
                    return result;
                }
                result.outcome = supportInfo.kind.Length == 0 || !supportInfo.present ? "wrong-primitive" : "wrong-dimensions";
                result.passed = false;
                result.dimensionsValid = supportInfo.kind.Length > 0 && supportInfo.present;
                result.detail = target.name + " uses " + result.actualShape + " geometry; the lesson contract allows compatible alternatives, but " + failure +
                    " Fix: select " + target.name + " and in the Inspector open Add Component > Character Controller (Height 2, Radius 0.5, Center 0,0,0) or Capsule Collider (Height 2, Radius 0.5, Center 0,0,0), keep Transform Scale (1,1,1), and make sure only one enabled support is active. Why: the movement controller and grounding depend on capsule-sized collision. Nothing was changed automatically.";
                result.guidance = result.detail;
                result.blockers = new[] { failure };
                return result;
            }

            result.outcome = result.actualShape == "Unknown" ? "unknown-geometry" : "wrong-primitive";
            result.passed = false;
            if(result.actualShape == "Unknown")
            {
                result.detail = target.name + " mesh geometry could not be identified: " +
                    (string.IsNullOrEmpty(basis) ? "vertices and bounds did not match a known primitive." : "only partial bounds evidence is available.") +
                    " Expected " + expected + ". Fix: in the Project window select the mesh asset and enable Read/Write (mesh geometry must be readable), or use a standard primitive/readable capsule-shaped mesh; then verify Transform Scale and Collider dimensions in the Inspector. Why: the lesson checks actual shape evidence, not the object name, and unknown geometry is never treated as a pass. Nothing was changed automatically.";
                result.guidance = result.detail;
                result.blockers = new[] { "geometry could not be identified" };
                return result;
            }
            string allowedText = allowedShapeAlternatives != null && allowedShapeAlternatives.Length > 0 ? " Allowed alternatives: " + string.Join(", ", allowedShapeAlternatives) + "." : "";
            result.detail = target.name + " uses " + result.actualShape + " geometry (" + ResultWorldSize(localSize, meshScale) + "), not " + expected + "." + allowedText +
                " " + GuidanceForWrongPrimitive(target.name, expected, result.actualShape, allowedShapeAlternatives != null && allowedShapeAlternatives.Length > 0);
            result.guidance = result.detail;
            result.blockers = new[] { "actual geometry is " + result.actualShape };
            return result;
        }

        private static string ResultWorldSize(Vector3 size, Vector3 scale)
        {
            return Number(size.x * scale.x) + "x" + Number(size.y * scale.y) + "x" + Number(size.z * scale.z);
        }

        private static bool Allows(string[] values, string actual)
        {
            if(values == null) return false;
            foreach(var value in values)
            {
                if(string.IsNullOrWhiteSpace(value)) continue;
                if(string.Equals(value.Trim(), actual, StringComparison.OrdinalIgnoreCase)) return true;
                if(string.Equals(CanonicalShape(value), actual, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string GuidanceForDimensions(string expected)
        {
            if(expected == "Capsule")
                return "Fix: select the object, open the Inspector, and align the support component with the mesh: Capsule Collider > Height 2, Radius 0.5, Center (0,0,0) or Character Controller > Height 2, Radius 0.5, Center (0,0,0); keep Transform Scale (1,1,1) and make sure the component is enabled. Why: mismatched collision dimensions cause floating or blocked movement. Nothing was changed automatically.";
            if(expected == "Sphere")
                return "Fix: select the object and set Transform Scale (1,1,1) and Sphere Collider Radius 0.5 in the Inspector. Why: the collision shape should match the visual sphere. Nothing was changed automatically.";
            if(expected == "Cube")
                return "Fix: select the object, set Transform Scale (1,1,1) and Box Collider Size (1,1,1). Why: the collision shape should match the cube mesh. Nothing was changed automatically.";
            return "Fix the support component dimensions in the Inspector so they match the mesh bounds. Nothing was changed automatically.";
        }

        private static string GuidanceForWrongPrimitive(string target, string expected, string actualShape, bool alternativesAllowed)
        {
            if(expected == "Capsule")
            {
                string menu = "GameObject > 3D Object > Capsule";
                string alternative = alternativesAllowed
                    ? " If the lesson contract allows compatible alternatives, keep the current object only after adding and sizing a Character Controller or Capsule Collider (Height 2, Radius 0.5, Center 0,0,0) at Transform Scale (1,1,1)."
                    : "";
                return "Fix: in the Hierarchy select " + target + "; if you need the required teaching shape, create a new capsule with " + menu + " and rename it to " + target + " (or use an equivalent custom capsule mesh), then set Transform Scale (1,1,1), Position, and Capsule Collider Height 2, Radius 0.5." + alternative +
                    " Why: " + (actualShape == "Sphere" ? "a Sphere has the wrong silhouette and default Sphere Collider for this capsule movement profile." : "the visual and collision geometry should match the lesson contract.") + " Nothing was changed automatically.";
            }
            if(expected == "Sphere")
                return "Fix: create the required sphere with GameObject > 3D Object > Sphere, or assign a sphere-shaped mesh in Mesh Filter, then verify Transform Scale and Sphere Collider Radius in the Inspector. Nothing was changed automatically.";
            if(expected == "Cube")
                return "Fix: create the required cube with GameObject > 3D Object > Cube, or assign a box-shaped mesh in Mesh Filter, then verify Box Collider Size in the Inspector. Nothing was changed automatically.";
            if(expected == "Plane" || expected == "Quad")
                return "Fix: create the required " + expected + " primitive or assign a matching flat mesh in Mesh Filter, then verify the Transform and collider in the Inspector. Nothing was changed automatically.";
            if(expected == "Cylinder")
                return "Fix: create the required cylinder with GameObject > 3D Object > Cylinder or assign a matching mesh, then verify Transform Scale and collider dimensions in the Inspector. Nothing was changed automatically.";
            return "Fix the mesh or geometry in the Inspector and re-check. Nothing was changed automatically.";
        }

        private static string ExpectedDescription(string expected, string raw)
        {
            if(expected == "Capsule") return "Capsule geometry; world height 2.00, diameter 1.00; Capsule Collider or Character Controller Height 2, Radius 0.5";
            if(expected == "Sphere") return "Sphere geometry; diameter 1.00; Sphere Collider Radius 0.5 when present";
            if(expected == "Cube") return "Cube geometry; size 1.00; Box Collider Size (1,1,1) when present";
            if(expected == "Cylinder") return "Cylinder geometry; height 2.00, diameter 1.00";
            if(expected == "Plane") return "Horizontal Plane geometry";
            if(expected == "Quad") return "Vertical Quad geometry";
            return "Mesh named " + (raw ?? "");
        }

        private static int FindVisualMesh(GameObject target, out Mesh mesh, out Transform meshTransform, out string ambiguous)
        {
            mesh = null;
            meshTransform = null;
            ambiguous = "";
            var found = new List<MeshFilter>();
            var seenTransforms = new HashSet<Transform>();
            var buffer = new List<Transform>();
            buffer.Add(target.transform);
            for(int i = 0; i < buffer.Count && buffer.Count <= MaxRenderers; i++)
            {
                Transform t = buffer[i];
                if(t == null || !seenTransforms.Add(t)) continue;
                var mf = t.GetComponent<MeshFilter>();
                if(mf != null && mf.sharedMesh != null) found.Add(mf);
                else
                {
                    var smr = t.GetComponent<SkinnedMeshRenderer>();
                    if(smr != null && smr.sharedMesh != null)
                    {
                        mesh = smr.sharedMesh;
                        meshTransform = t;
                        found.Add(null);
                    }
                }
                for(int c = 0; c < t.childCount && buffer.Count <= MaxRenderers; c++)
                {
                    Transform child = t.GetChild(c);
                    if(child != null) buffer.Add(child);
                }
            }
            int count = 0;
            foreach(var mf in found)
            {
                if(mf == null) { count++; continue; }
                count++;
                if(mesh == null)
                {
                    mesh = mf.sharedMesh;
                    meshTransform = mf.transform;
                }
            }
            if(count > 1)
            {
                mesh = null;
                meshTransform = null;
                var names = new List<string>();
                foreach(var mf in found.Take(4))
                    if(mf != null && mf.sharedMesh != null)
                        names.Add((mf.sharedMesh.name ?? "mesh") + " on " + mf.gameObject.name);
                ambiguous = string.Join(", ", names);
            }
            return count;
        }

        private static string[] Components(GameObject target)
        {
            var names = new List<string>();
            try
            {
                foreach(var component in target.GetComponentsInChildren<Component>(true).Take(64))
                {
                    if(component == null) continue;
                    string name = component.GetType().Name;
                    if(name == "Transform" || name == "MeshFilter" || name == "MeshRenderer") continue;
                    if(!names.Contains(name)) names.Add(name);
                }
            }
            catch { }
            names.Sort(StringComparer.Ordinal);
            return names.ToArray();
        }

        private sealed class SupportSet
        {
            public CapsuleCollider[] capsuleColliders = Array.Empty<CapsuleCollider>();
            public CharacterController[] controllers = Array.Empty<CharacterController>();
            public SphereCollider[] sphereColliders = Array.Empty<SphereCollider>();
            public BoxCollider[] boxColliders = Array.Empty<BoxCollider>();
        }

        private static SupportSet Support(GameObject target)
        {
            var set = new SupportSet();
            try
            {
                set.capsuleColliders = Safe(target.GetComponentsInChildren<CapsuleCollider>(true));
                set.controllers = Safe(target.GetComponentsInChildren<CharacterController>(true));
                set.sphereColliders = Safe(target.GetComponentsInChildren<SphereCollider>(true));
                set.boxColliders = Safe(target.GetComponentsInChildren<BoxCollider>(true));
            }
            catch { }
            return set;
        }

        private static T[] Safe<T>(T[] values) where T : Component => values == null ? Array.Empty<T>() : values.Where(v => v != null).Take(16).ToArray();

        private sealed class Capability
        {
            public string kind = "", blocker = "";
            public bool present, enabled, validProfile;
            public float height, radius;
        }

        private static Capability SupportProfile(GameObject target, SupportSet support, string expected)
        {
            var result = new Capability();
            if(expected == "Capsule")
            {
                foreach(var capsule in support.capsuleColliders)
                {
                    Vector3 scale = Abs(capsule.transform.lossyScale);
                    float axisScale = capsule.direction == 1 ? scale.y : capsule.direction == 0 ? scale.x : scale.z;
                    float radialScale = capsule.direction == 1 ? Mathf.Max(scale.x, scale.z) : capsule.direction == 0 ? Mathf.Max(scale.y, scale.z) : Mathf.Max(scale.x, scale.y);
                    result.present = true;
                    result.kind = "CapsuleCollider";
                    result.blocker = "";
                    result.enabled = capsule.enabled && !capsule.isTrigger;
                    result.height = capsule.height * Mathf.Abs(axisScale);
                    result.radius = capsule.radius * Mathf.Abs(radialScale);
                    result.validProfile = capsule.direction == 1 && Vector3.Distance(capsule.center, Vector3.zero) <= CenterTolerance && capsule.height >= 0f && capsule.radius > 0f;
                    if(!result.enabled) result.blocker = "CapsuleCollider is disabled or marked as a trigger.";
                    else if(!result.validProfile) result.blocker = "CapsuleCollider Direction must be Y-Axis and Center (0,0,0).";
                    if(result.enabled && result.validProfile && result.blocker.Length == 0) return result;
                }
                foreach(var controller in support.controllers)
                {
                    Vector3 scale = Abs(controller.transform.lossyScale);
                    result.present = true;
                    result.kind = "CharacterController";
                    result.blocker = "";
                    result.enabled = controller.enabled;
                    result.height = controller.height * Mathf.Abs(scale.y);
                    result.radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                    result.validProfile = Vector3.Distance(controller.center, Vector3.zero) <= CenterTolerance && controller.height >= 0f && controller.radius > 0f;
                    if(!result.enabled) result.blocker = "CharacterController is disabled.";
                    else if(!result.validProfile) result.blocker = "CharacterController Center must be (0,0,0).";
                    if(result.enabled && result.validProfile && result.blocker.Length == 0) return result;
                }
                if(result.present && result.kind.Length == 0) result.kind = "CapsuleCollider";
                return result;
            }
            if(expected == "Sphere" && support.sphereColliders.Length > 0)
            {
                var sphere = support.sphereColliders[0];
                Vector3 scale = Abs(sphere.transform.lossyScale);
                result.present = true;
                result.kind = "SphereCollider";
                result.enabled = sphere.enabled && !sphere.isTrigger;
                result.radius = sphere.radius * Mathf.Max(scale.x, scale.y, scale.z);
                result.height = result.radius * 2f;
                result.validProfile = true;
                return result;
            }
            if(expected == "Cube" && support.boxColliders.Length > 0)
            {
                var box = support.boxColliders[0];
                Vector3 scale = Abs(box.transform.lossyScale);
                result.present = true;
                result.kind = "BoxCollider";
                result.enabled = box.enabled && !box.isTrigger;
                result.height = box.size.y * scale.y;
                result.radius = Mathf.Max(box.size.x * scale.x, box.size.z * scale.z) * .5f;
                result.validProfile = true;
                return result;
            }
            return result;
        }

        private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));

        private static void ClassifyMesh(Mesh mesh, out string shape, out string basis, out bool fallback, out string signature, out string note)
        {
            shape = "";
            basis = "";
            fallback = false;
            signature = "";
            note = "";
            Vector3 size = mesh.bounds.size;
            if(!Finite(size) || size.x <= 0f || size.y <= 0f && size.z <= 0f || size.z <= 0f && size.x <= 0f)
            {
                note = "bounds:invalid";
                return;
            }
            float max2 = Mathf.Max(size.x, size.z);
            float maxAll = Mathf.Max(max2, size.y);
            if(maxAll <= 0f)
            {
                note = "bounds:zero";
                return;
            }
            if(size.y <= 0.02f * max2 && size.x > 0.01f * maxAll && size.z > 0.01f * maxAll)
            {
                shape = "Plane";
                basis = "mesh-bounds";
                signature = "flatY";
                return;
            }
            if(size.z <= 0.02f * Mathf.Max(size.x, size.y) && size.x > 0.01f * maxAll && size.y > 0.01f * maxAll)
            {
                shape = "Quad";
                basis = "mesh-bounds";
                signature = "flatZ";
                return;
            }
            if(mesh.vertexCount <= 0)
            {
                note = "bounds:" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ";vertices=0";
                return;
            }
            if(!mesh.isReadable || mesh.vertexCount > MaxVertices)
            {
                note = "bounds:" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                    (mesh.isReadable ? ";vertices=" + mesh.vertexCount : ";vertices-not-readable");
                return;
            }
            Vector3[] vertices;
            try { vertices = mesh.vertices; }
            catch
            {
                note = "bounds:" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ";vertices-unavailable";
                return;
            }
            if(vertices == null || vertices.Length == 0)
            {
                note = "bounds:" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ";vertices=0";
                return;
            }
            Vector3 center = mesh.bounds.center;
            float hx = Mathf.Max(size.x * .5f, 1e-5f), hy = Mathf.Max(size.y * .5f, 1e-5f), hz = Mathf.Max(size.z * .5f, 1e-5f);
            float maxR = 0f, maxLateral = 0f, minR = 10f;
            int sideCount = 0, taperCount = 0;
            foreach(var vertex in vertices)
            {
                float nx = (vertex.x - center.x) / hx, ny = (vertex.y - center.y) / hy, nz = (vertex.z - center.z) / hz;
                float r = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                float lateral = Mathf.Sqrt(nx * nx + nz * nz);
                maxR = Mathf.Max(maxR, r);
                minR = Mathf.Min(minR, r);
                maxLateral = Mathf.Max(maxLateral, lateral);
                if(Mathf.Abs(ny) > .55f && Mathf.Abs(ny) < .95f)
                {
                    sideCount++;
                    if(lateral > .1f && lateral < .95f) taperCount++;
                }
            }
            bool cubeBounds = Ratio(size.y, max2) >= .88f && Ratio(size.y, max2) <= 1.12f && Ratio(size.x, size.z) >= .85f && Ratio(size.x, size.z) <= 1.18f;
            bool tallBounds = Ratio(size.y, max2) >= 1.65f && Ratio(size.y, max2) <= 2.35f && Ratio(size.x, size.z) >= .85f && Ratio(size.x, size.z) <= 1.18f;
            string sig = "maxR=" + maxR.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ";maxLateral=" + maxLateral.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ";side=" + sideCount + ";taper=" + taperCount;
            if(cubeBounds)
            {
                if(maxLateral <= 1.2f && maxR <= 1.1f) { shape = "Sphere"; basis = "mesh-vertices"; signature = sig; }
                else if(maxLateral > 1.2f && maxR > 1.25f) { shape = "Cube"; basis = "mesh-vertices"; signature = sig; }
                else { signature = sig; note = "bounds:" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }
                return;
            }
            if(tallBounds && maxLateral <= 1.2f)
            {
                if(sideCount >= 4 && taperCount >= Mathf.Max(1, sideCount / 10))
                {
                    shape = "Capsule";
                    basis = "mesh-vertices";
                }
                else if(sideCount == 0 || taperCount == 0)
                {
                    shape = "Cylinder";
                    basis = "mesh-vertices";
                }
                signature = sig;
                return;
            }
            note = "bounds:" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x" + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ";" + sig;
        }

        private static string ShapeFromBounds(Mesh mesh, string meshName)
        {
            Vector3 size = mesh.bounds.size;
            float max2 = Mathf.Max(size.x, size.z);
            float maxAll = Mathf.Max(max2, size.y);
            if(maxAll <= 0f) return "";
            if(size.y <= 0.02f * max2 && size.x > 0.01f * maxAll && size.z > 0.01f * maxAll) return "Plane";
            if(size.z <= 0.02f * Mathf.Max(size.x, size.y) && size.x > 0.01f * maxAll && size.y > 0.01f * maxAll) return "Quad";
            string canonical = CanonicalShape(meshName);
            bool cube = Ratio(size.y, max2) >= .88f && Ratio(size.y, max2) <= 1.12f && Ratio(size.x, size.z) >= .85f && Ratio(size.x, size.z) <= 1.18f;
            bool tall = Ratio(size.y, max2) >= 1.65f && Ratio(size.y, max2) <= 2.35f && Ratio(size.x, size.z) >= .85f && Ratio(size.x, size.z) <= 1.18f;
            if(cube && (canonical == "Sphere" || canonical == "Cube")) return canonical;
            if(tall && (canonical == "Capsule" || canonical == "Cylinder")) return canonical;
            return "";
        }

        private static bool CapsuleLikeBounds(Mesh mesh, float width, float height)
        {
            Vector3 size = mesh.bounds.size;
            if(width <= 0f || height <= 0f) return false;
            float max2 = Mathf.Max(size.x, size.z);
            return Ratio(size.y, max2) >= 1.65f && Ratio(size.y, max2) <= 2.35f && Ratio(size.x, size.z) >= .85f && Ratio(size.x, size.z) <= 1.18f;
        }

        private static float Ratio(float a, float b) => Mathf.Abs(b) <= 1e-6f ? 0f : a / b;

        private static bool Finite(Vector3 value) => !float.IsNaN(value.x + value.y + value.z) && !float.IsInfinity(value.x + value.y + value.z);
    }
}
