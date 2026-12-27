using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using TutorStudy;

namespace TutorStudy.Tests
{
    // Primitive identity and intent-aware validation regressions. Uses only
    // disposable scene GameObjects; the live sandbox and owner lesson are not
    // touched.
    public sealed class TutorV140PrimitiveIdentityRegression
    {
        private const BindingFlags F = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static string Unique(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        private static GameObject Primitive(string name, PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            return go;
        }

        private static void SetMesh(GameObject go, Mesh mesh)
        {
            var filter = go.GetComponent<MeshFilter>();
            if(filter == null) filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
        }

        private static void AddRenderer(GameObject go)
        {
            if(go.GetComponent<MeshRenderer>() == null) go.AddComponent<MeshRenderer>();
        }

        private static Type TypeOf(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);

        private static object FieldOrProperty(object target, string name)
        {
            var type = target.GetType();
            var field = type.GetField(name, F);
            if(field != null) return field.GetValue(target);
            var prop = type.GetProperty(name, F);
            return prop != null ? prop.GetValue(target) : null;
        }

        private static object[] LegacyEvaluate(Array steps, Type stepType)
        {
            var array = Array.CreateInstance(stepType, steps.Length);
            for(int i = 0; i < steps.Length; i++) array.SetValue(steps.GetValue(i), i);
            var tools = TypeOf("UnityTutorTools");
            return ((System.Collections.IEnumerable)tools.GetMethod("Evaluate", F).Invoke(null, new object[] { array })).Cast<object>().ToArray();
        }

        [Test]
        public void GeometryIdentityRejectsSphereNamedTargetAndAcceptsCapsuleOrCustomGeometry()
        {
            var sphere = Primitive(Unique("SphereNamedPlayer"), PrimitiveType.Sphere);
            var capsule = Primitive(Unique("CapsulePlayer"), PrimitiveType.Capsule);
            var ground = Primitive(Unique("GroundPlane"), PrimitiveType.Plane);
            Mesh renamed = null;
            try
            {
                var wrong = TutorPrimitiveIdentity.Assess(sphere, "Capsule");
                Assert.IsFalse(wrong.passed, "A Sphere named Player must not satisfy a Capsule requirement.");
                Assert.AreEqual("Sphere", wrong.actualShape);
                Assert.AreEqual("wrong-primitive", wrong.outcome);
                Assert.That(wrong.detail, Does.Contain("Sphere").And.Contain("Capsule").And.Contain("Nothing was changed automatically"));

                // Renaming the mesh to Capsule must not defeat geometry analysis.
                renamed = UnityEngine.Object.Instantiate(sphere.GetComponent<MeshFilter>().sharedMesh);
                renamed.name = "Capsule";
                SetMesh(sphere, renamed);
                var renamedResult = TutorPrimitiveIdentity.Assess(sphere, "Capsule");
                Assert.IsFalse(renamedResult.passed, "A Sphere geometry with a Capsule mesh name is still a Sphere.");
                Assert.AreEqual("Sphere", renamedResult.actualShape);

                var exact = TutorPrimitiveIdentity.Assess(capsule, "Capsule");
                Assert.IsTrue(exact.passed && exact.outcome == "matched" && exact.dimensionsValid, exact.detail);
                Assert.AreEqual("Capsule", exact.actualShape);

                // Equivalent custom-named capsule geometry (prefab/custom mesh path).
                Mesh customCapsule = UnityEngine.Object.Instantiate(capsule.GetComponent<MeshFilter>().sharedMesh);
                customCapsule.name = "CustomCharacterBody";
                var custom = Primitive(Unique("CustomCapsulePlayer"), PrimitiveType.Capsule);
                try
                {
                    SetMesh(custom, customCapsule);
                    var customResult = TutorPrimitiveIdentity.Assess(custom, "Capsule");
                    Assert.IsTrue(customResult.passed, "Capsule geometry should pass even with a custom mesh name.");
                    Assert.AreEqual("Capsule", customResult.actualShape);
                    Assert.IsTrue(customResult.basis.Contains("mesh-vertices"));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(custom);
                    UnityEngine.Object.DestroyImmediate(customCapsule);
                }

                // Ground plane scaling is intentional in the next step and must not invalidate Plane identity.
                ground.transform.localScale = new Vector3(3f, 1f, 3f);
                var scaledPlane = TutorPrimitiveIdentity.Assess(ground, "Plane");
                Assert.IsTrue(scaledPlane.passed && scaledPlane.actualShape == "Plane", scaledPlane.detail);
            }
            finally
            {
                if(renamed != null) UnityEngine.Object.DestroyImmediate(renamed);
                UnityEngine.Object.DestroyImmediate(sphere);
                UnityEngine.Object.DestroyImmediate(capsule);
                UnityEngine.Object.DestroyImmediate(ground);
            }
        }

        [Test]
        public void ColliderDimensionsMissingComponentsAmbiguityAndUnknownEvidenceFailClosed()
        {
            string capsuleName = Unique("TutorCapsuleDims");
            var capsule = Primitive(capsuleName, PrimitiveType.Capsule);
            var sphere = Primitive(Unique("TutorSphereAlt"), PrimitiveType.Sphere);
            var custom = new GameObject(Unique("TutorCustomMesh"));
            Mesh empty = null;
            Mesh readableCustom = null;
            try
            {
                var collider = capsule.GetComponent<CapsuleCollider>();
                collider.height = 1f;
                var wrongHeight = TutorPrimitiveIdentity.Assess(capsule, "Capsule");
                Assert.IsFalse(wrongHeight.passed);
                Assert.AreEqual("wrong-dimensions", wrongHeight.outcome);
                Assert.That(wrongHeight.detail, Does.Contain("height").And.Contain("Capsule Collider").And.Contain("Height 2").And.Contain("Nothing was changed automatically"));
                collider.height = 2f;
                collider.radius = .25f;
                var wrongRadius = TutorPrimitiveIdentity.Assess(capsule, "Capsule");
                Assert.IsFalse(wrongRadius.passed);
                Assert.AreEqual("wrong-dimensions", wrongRadius.outcome);
                collider.radius = .5f;
                Assert.IsTrue(TutorPrimitiveIdentity.Assess(capsule, "Capsule").passed);

                collider.enabled = false;
                Assert.IsFalse(TutorPrimitiveIdentity.Assess(capsule, "Capsule").passed, "Disabled support must not pass.");
                collider.enabled = true;
                var meshOnly = Lessons.Evaluate(new Lessons.Step { kind = "mesh", target = capsuleName, value = "Capsule" });
                Assert.IsTrue(meshOnly.passed, meshOnly.detail);
                var componentCheck = Lessons.Evaluate(new Lessons.Step { kind = "component", target = capsuleName, component = "CapsuleCollider", alternatives = new[] { "CharacterController" } });
                Assert.IsTrue(componentCheck.passed, componentCheck.detail);
                UnityEngine.Object.DestroyImmediate(collider);
                var missingComponent = Lessons.Evaluate(new Lessons.Step { kind = "component", target = capsuleName, component = "CapsuleCollider", alternatives = new[] { "CharacterController" } });
                Assert.IsFalse(missingComponent.passed);
                Assert.That(missingComponent.detail, Does.Contain("CapsuleCollider").And.Contain("CharacterController"));

                // Sphere alternative requires actual capsule-compatible support dimensions.
                string sphereName = sphere.name;
                var meshStep = new Lessons.Step { kind = "mesh", target = sphereName, value = "Capsule", alternatives = new[] { "Sphere" } };
                Assert.IsFalse(Lessons.Evaluate(meshStep).passed, "Raw Sphere with only SphereCollider is not a compatible capsule.");
                var sphereCollider = sphere.AddComponent<CapsuleCollider>();
                sphereCollider.height = 1f;
                sphereCollider.radius = .25f;
                var badSupport = Lessons.Evaluate(meshStep);
                Assert.IsFalse(badSupport.passed);
                Assert.That(badSupport.detail, Does.Contain("Height 2").And.Contain("Radius 0.5"));
                sphereCollider.height = 2f;
                sphereCollider.radius = .5f;
                var compatible = Lessons.Evaluate(meshStep);
                Assert.IsTrue(compatible.passed, compatible.detail);
                Assert.That(compatible.detail, Does.Contain("Compatible alternative").And.Contain("Nothing was changed automatically"));
                var functional = TutorPrimitiveIdentity.Assess(sphere, "Capsule", new[] { "Sphere" }, true);
                Assert.IsTrue(functional.passed && functional.alternative && functional.outcome == "compatible-alternative", functional.detail);
                // Without an explicit alternatives contract the same sphere still fails.
                Assert.IsFalse(TutorPrimitiveIdentity.Assess(sphere, "Capsule").passed);

                // Missing mesh, ambiguous meshes and unknown geometry never pass.
                var noMesh = new GameObject(Unique("TutorNoMesh"));
                try
                {
                    var missing = TutorPrimitiveIdentity.Assess(noMesh, "Capsule");
                    Assert.IsFalse(missing.passed);
                    Assert.AreEqual("missing", missing.outcome);
                    custom.AddComponent<MeshFilter>().sharedMesh = null;
                    AddRenderer(custom);
                    var childA = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    var childB = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    childA.transform.SetParent(custom.transform, false);
                    childB.transform.SetParent(custom.transform, false);
                    var ambiguous = TutorPrimitiveIdentity.Assess(custom, "Capsule");
                    Assert.IsFalse(ambiguous.passed);
                    Assert.AreEqual("ambiguous", ambiguous.outcome);
                    UnityEngine.Object.DestroyImmediate(childA);
                    UnityEngine.Object.DestroyImmediate(childB);

                    empty = new Mesh { name = "Capsule" };
                    SetMesh(custom, empty);
                    var unknown = TutorPrimitiveIdentity.Assess(custom, "Capsule");
                    Assert.IsFalse(unknown.passed, "An empty mesh named Capsule must not pass.");
                    Assert.AreEqual("unknown-geometry", unknown.outcome);
                    Assert.That(unknown.detail, Does.Contain("not the object name").And.Contain("never treated as a pass"));

                    // A readable non-primitive mesh is classified as Custom, not matched by name.
                    readableCustom = new Mesh { name = "Capsule" };
                    readableCustom.vertices = new[] { new Vector3(0, 1, 0), Vector3.right, Vector3.left, Vector3.forward, new Vector3(.2f, .7f, .3f) };
                    readableCustom.RecalculateBounds();
                    SetMesh(custom, readableCustom);
                    var customResult = TutorPrimitiveIdentity.Assess(custom, "Capsule");
                    Assert.IsFalse(customResult.passed);
                    Assert.AreEqual("Custom", customResult.actualShape);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(noMesh);
                }
            }
            finally
            {
                if(empty != null) UnityEngine.Object.DestroyImmediate(empty);
                if(readableCustom != null) UnityEngine.Object.DestroyImmediate(readableCustom);
                UnityEngine.Object.DestroyImmediate(capsule);
                UnityEngine.Object.DestroyImmediate(sphere);
                UnityEngine.Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void LegacyMovementPackRejectsWrongPrimitiveAndValidatesAlternativeDimensions()
        {
            string playerName = Unique("LegacyPlayer");
            var sphere = Primitive(playerName, PrimitiveType.Sphere);
            try
            {
                var packType = TypeOf("UnityTutorPack");
                var pack = packType.GetMethod("Load", F).Invoke(null, new object[] { "movement-setup" });
                var steps = (Array)FieldOrProperty(pack, "steps");
                object playerStep = null;
                foreach(var step in steps)
                {
                    string text = (string)FieldOrProperty(step, "text") ?? "";
                    if(text.IndexOf("Create a Capsule", StringComparison.OrdinalIgnoreCase) >= 0) { playerStep = step; break; }
                }
                Assert.IsNotNull(playerStep, "movement-setup should include the Player capsule step.");
                var checks = (Array)FieldOrProperty(playerStep, "checks");
                var stepType = checks.Length > 0 ? checks.GetValue(0).GetType() : TypeOf("UnityTutorTools+Step");
                var checkArray = new object[checks.Length];
                for(int i = 0; i < checks.Length; i++) checkArray[i] = checks.GetValue(i);
                // Use a unique disposable target so the test cannot touch a User scene's Player.
                var targetField = stepType.GetField("target", F);
                foreach(var check in checkArray)
                    if(targetField != null && string.Equals((string)targetField.GetValue(check), "Player", StringComparison.Ordinal))
                        targetField.SetValue(check, playerName);
                var failed = LegacyEvaluate(checkArray, stepType);
                Assert.IsTrue(failed.Length >= 2);
                Assert.IsFalse((bool)FieldOrProperty(failed[0], "passed"), "Sphere named Player must fail the mesh check.");
                Assert.That((string)FieldOrProperty(failed[0], "detail"), Does.Contain("Sphere").And.Contain("Capsule").And.Contain("Nothing was changed automatically"));
                Assert.IsFalse((bool)FieldOrProperty(failed[1], "passed"), "SphereCollider default is not an accepted capsule support.");

                // A compatible sphere alternative needs valid capsule dimensions.
                var capsuleCollider = sphere.AddComponent<CapsuleCollider>();
                capsuleCollider.height = 1f;
                capsuleCollider.radius = .5f;
                var badDims = LegacyEvaluate(checkArray, stepType);
                Assert.IsFalse((bool)FieldOrProperty(badDims[0], "passed"), badDims[0].GetType().GetField("detail", F).GetValue(badDims[0]) as string);
                Assert.That((string)FieldOrProperty(badDims[0], "detail"), Does.Contain("Height 2").And.Contain("Radius 0.5"));
                capsuleCollider.height = 2f;
                capsuleCollider.radius = .5f;
                var compatible = LegacyEvaluate(checkArray, stepType);
                Assert.IsTrue((bool)FieldOrProperty(compatible[0], "passed"), (string)FieldOrProperty(compatible[0], "detail"));
                Assert.IsTrue((bool)FieldOrProperty(compatible[1], "passed"), (string)FieldOrProperty(compatible[1], "detail"));
                Assert.That((string)FieldOrProperty(compatible[0], "detail"), Does.Contain("Compatible alternative"));

                // Changing collider dimensions later makes the same check fail again.
                capsuleCollider.radius = .25f;
                var regressed = LegacyEvaluate(checkArray, stepType);
                Assert.IsFalse((bool)FieldOrProperty(regressed[0], "passed"));
                Assert.That((string)FieldOrProperty(regressed[0], "detail"), Does.Contain("Sphere geometry").And.Contain("Radius 0.5"));

                // Checklist exposes actual identity and expected profile without adding warnings/buttons.
                var queueStep = Activator.CreateInstance(TypeOf("UnityTutorQueue+QueueStep"), true);
                var queueStepType = queueStep.GetType();
                queueStepType.GetField("advance", F).SetValue(queueStep, "validate");
                var typedChecks = Array.CreateInstance(stepType, checkArray.Length);
                for(int i = 0; i < checkArray.Length; i++) typedChecks.SetValue(checkArray[i], i);
                queueStepType.GetField("checks", F).SetValue(queueStep, typedChecks);
                var rows = ((System.Collections.IEnumerable)TypeOf("UnityTutorQueue").GetMethod("BuildChecklist", F).Invoke(null, new object[] { queueStep })).Cast<object>().ToArray();
                Assert.AreEqual(2, rows.Length);
                Assert.That((string)FieldOrProperty(rows[0], "current"), Does.Contain("geometry=Sphere").And.Contain("worldSize="));
                Assert.That((string)FieldOrProperty(rows[0], "expected"), Does.Contain("Capsule"));
                Assert.That((string)FieldOrProperty(rows[0], "detail"), Does.Contain("Radius 0.5"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sphere);
            }
        }

        [Test]
        public void LegacyQueueRevalidatesEarlierValidationBeforeAdvancingOrDone()
        {
            var queue = TypeOf("UnityTutorQueue");
            var queueStepType = TypeOf("UnityTutorQueue+QueueStep");
            var checkType = TypeOf("UnityTutorTools+Step");
            string first = Unique("QueuePrereqTarget"), second = Unique("QueueDoneTarget");
            var firstObject = new GameObject(first);
            var secondObject = new GameObject(second);
            var collider = firstObject.AddComponent<BoxCollider>();
            string id = Unique("queue-prereq");
            try
            {
                object MakeStep(string text, object check)
                {
                    var step = Activator.CreateInstance(queueStepType, true);
                    queueStepType.GetField("text", F).SetValue(step, text);
                    queueStepType.GetField("mode", F).SetValue(step, "message");
                    queueStepType.GetField("advance", F).SetValue(step, "validate");
                    queueStepType.GetField("autoSkip", F).SetValue(step, true);
                    if(check != null) queueStepType.GetField("check", F).SetValue(step, check);
                    return step;
                }
                object Check(string kind, string target, string component = null)
                {
                    var check = Activator.CreateInstance(checkType, true);
                    checkType.GetField("kind", F).SetValue(check, kind);
                    checkType.GetField("target", F).SetValue(check, target);
                    if(component != null) checkType.GetField("component", F).SetValue(check, component);
                    return check;
                }
                void Tick()
                {
                    queue.GetField("nextTick", F).SetValue(null, 0d);
                    queue.GetMethod("Tick", F).Invoke(null, null);
                }
                var steps = Array.CreateInstance(queueStepType, 2);
                var firstCheck = Check("component", first, "BoxCollider");
                var secondCheck = Check("object", second);
                steps.SetValue(MakeStep("First validation", firstCheck), 0);
                steps.SetValue(MakeStep("Second validation", secondCheck), 1);
                var secondDirect = LegacyEvaluate(new object[] { secondCheck }, checkType);
                Assert.IsTrue((bool)FieldOrProperty(secondDirect[0], "passed"), "Second check should resolve its object: " + (string)FieldOrProperty(secondDirect[0], "detail"));
                queue.GetMethod("Start", F).Invoke(null, new object[] { id, steps, false, null });
                var activeField = queue.GetField("active", F);
                Assert.IsNotNull(activeField.GetValue(null));
                Tick();
                Assert.AreEqual(1, (int)FieldOrProperty(activeField.GetValue(null), "index"), "First step should advance to step 2.");

                // Regress the earlier prerequisite while the current step still passes.
                UnityEngine.Object.DestroyImmediate(collider);
                Tick();
                Assert.AreEqual(1, (int)FieldOrProperty(activeField.GetValue(null), "index"), "Regressed earlier validation must block advance.");
                var state = queue.GetField("state", F).GetValue(null);
                string detail = (string)FieldOrProperty(state, "detail");
                Assert.That(detail, Does.Contain("Earlier step 1").And.Contain("BoxCollider"), "state=" + UnityEngine.JsonUtility.ToJson(state));
                Assert.AreEqual("ACTIVE", (string)FieldOrProperty(state, "status"));
                Assert.IsFalse((bool)FieldOrProperty(state, "conditionMet"));
                Tick();
                Assert.AreEqual(detail, (string)FieldOrProperty(queue.GetField("state", F).GetValue(null), "detail"),
                    "Repeated ticks must not queue duplicate warnings.");
                queue.GetMethod("Cancel", F).Invoke(null, null);

                // Restoring the prerequisite allows DONE; final completion revalidated all validation steps.
                collider = firstObject.AddComponent<BoxCollider>();
                queue.GetMethod("Start", F).Invoke(null, new object[] { id, steps, false, null });
                Tick();
                Tick();
                var finalState = queue.GetField("state", F).GetValue(null);
                Assert.AreEqual("DONE", (string)FieldOrProperty(finalState, "status"));
                Assert.IsNull(activeField.GetValue(null));
            }
            finally
            {
                try { queue.GetMethod("Cancel", F).Invoke(null, null); } catch { }
                UnityEngine.Object.DestroyImmediate(firstObject);
                UnityEngine.Object.DestroyImmediate(secondObject);
            }
        }

        [Test]
        public void FlowBlocksDoneAutoAdvanceAndManualNextWhenEarlierGeometryRegresses()
        {
            string oldDeveloper = Lessons.ActiveDeveloper;
            bool oldAutoAdvance = TutorHub.AutoAdvance;
            bool oldAutoHighlight = TutorHub.AutoHighlight;
            foreach(var open in Resources.FindObjectsOfTypeAll<StudyWindow>().ToArray()) if(open != null) UnityEngine.Object.DestroyImmediate(open);
            string targetName = Unique("FlowPlayer");
            string dev = Unique("primitive-flow");
            var player = Primitive(targetName, PrimitiveType.Capsule);
            var sphere = Primitive(Unique("FlowSphereGeometry"), PrimitiveType.Sphere);
            try
            {
                Lessons.UseDeveloper(dev);
                TutorHub.AutoAdvance = true;
                TutorHub.AutoHighlight = false;
                TutorLessonFlow.TestReset();
                var pack = new Lessons.Pack {
                    id = Unique("primitive-flow-lesson"), title = "Primitive flow", steps = new[] {
                        new Lessons.Step { text = "Create a capsule player.", kind = "mesh", target = targetName, value = "Capsule" },
                        new Lessons.Step { text = "Confirm the player exists.", kind = "exists", target = targetName }
                    }
                };
                Lessons.SetTemporary(pack);
                var active = Lessons.FindPack(pack.id);
                Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var first));
                Assert.IsTrue(first.passed, "Initial capsule geometry passes.");
                TutorLessonFlow.TestFrame(first, 100d);
                Assert.AreEqual("pending", TutorLessonFlow.Current().state);
                Assert.IsTrue(TutorLessonFlow.TestCommitDue(100d + TutorLessonFlow.DonePulseSeconds + .05d));
                Assert.AreEqual(1, Lessons.ProgressFor(active).index);

                // Replace the capsule geometry/collider with Sphere while on step 2.
                SetMesh(player, sphere.GetComponent<MeshFilter>().sharedMesh);
                UnityEngine.Object.DestroyImmediate(player.GetComponent<CapsuleCollider>());
                player.AddComponent<SphereCollider>();

                Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var regressed));
                Assert.IsFalse(regressed.passed, "Earlier geometry regression must block current step DONE/advance.");
                TutorLessonFlow.TestFrame(regressed, 102d);
                Assert.AreEqual("idle", TutorLessonFlow.Current().state);
                TutorLessonFlow.TestFrame(regressed, 102.4d);
                Assert.AreEqual("idle", TutorLessonFlow.Current().state, "Repeated frames show the same single warning state, not queued prompts.");
                Assert.IsFalse(TutorLessonFlow.TestCommitDue(103d));
                Assert.AreEqual(1, Lessons.ProgressFor(active).index, "No progression occurred while prerequisite geometry was regressed.");
                var controls = Lessons.CaptureLessonControls();
                Assert.IsFalse(controls.Passed);
                Assert.IsFalse(controls.NextEnabled, "Manual Next is blocked while an earlier step is invalid.");
                var combined = Lessons.EvaluateWithPrerequisites(active, 1);
                Assert.IsFalse(combined.passed);
                Assert.That(combined.detail, Does.Contain("Earlier step 1").And.Contain("Sphere").And.Contain("Back").And.Contain("Nothing was changed automatically"));
                var assess = TutorTeaching.Assess(pack.id, 1);
                Assert.IsFalse(assess.checkPassed);
                Assert.That(assess.detail, Does.Contain("Earlier step 1"));

                // Restore valid capsule geometry and confirm normal advance resumes.
                var restoreCapsule = Primitive(Unique("FlowCapsuleRestore"), PrimitiveType.Capsule);
                SetMesh(player, restoreCapsule.GetComponent<MeshFilter>().sharedMesh);
                UnityEngine.Object.DestroyImmediate(restoreCapsule);
                UnityEngine.Object.DestroyImmediate(player.GetComponent<SphereCollider>());
                var restoredCollider = player.AddComponent<CapsuleCollider>();
                restoredCollider.height = 2f;
                restoredCollider.radius = .5f;
                Assert.IsTrue(Lessons.TryCaptureFlowObservation(out var restored));
                Assert.IsTrue(restored.passed, "Restored capsule geometry should pass again.");
                TutorLessonFlow.TestFrame(restored, 104d);
                Assert.AreEqual("pending", TutorLessonFlow.Current().state);
                Assert.IsTrue(TutorLessonFlow.TestCommitDue(104d + TutorLessonFlow.DonePulseSeconds + .05d));
                Assert.AreEqual(2, Lessons.ProgressFor(active).index);
            }
            finally
            {
                TutorLessonFlow.TestReset();
                try { Lessons.ClearTemporary(); } catch { }
                Lessons.UseDeveloper(oldDeveloper ?? "");
                TutorHub.AutoAdvance = oldAutoAdvance;
                TutorHub.AutoHighlight = oldAutoHighlight;
                UnityEngine.Object.DestroyImmediate(player);
                UnityEngine.Object.DestroyImmediate(sphere);
            }
        }
    }
}
