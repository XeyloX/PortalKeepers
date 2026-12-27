using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy.Tests
{
    public sealed class TutorV1371IdentityCompatibilityRegression
    {
        [Test]
        public void ObjectIdsAreStableDistinctAndNullSafe()
        {
            var first = new GameObject("TutorIdentityTest_A_" + Guid.NewGuid().ToString("N"));
            var second = new GameObject("TutorIdentityTest_B_" + Guid.NewGuid().ToString("N"));
            try
            {
                long firstId = TutorIdentity.ObjectId(first);
                long secondId = TutorIdentity.ObjectId(second);
                Assert.AreNotEqual(0L, firstId);
                Assert.AreNotEqual(0L, secondId);
                Assert.AreNotEqual(firstId, secondId);
                Assert.AreEqual(firstId, TutorIdentity.ObjectId(first), "Object identity must stay stable while alive.");
                Assert.AreEqual(secondId, TutorIdentity.ObjectId(second));
                Assert.AreEqual(0L, TutorIdentity.ObjectId(null));
                Assert.AreEqual("0", TutorIdentity.ObjectIdText(null));
                Assert.AreEqual(firstId.ToString(System.Globalization.CultureInfo.InvariantCulture), TutorIdentity.ObjectIdText(first));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void SelectionIdTracksActiveObjectAndRestoresSelection()
        {
            UnityEngine.Object[] previous = Selection.objects ?? Array.Empty<UnityEngine.Object>();
            var target = new GameObject("TutorIdentitySelection_" + Guid.NewGuid().ToString("N"));
            try
            {
                Selection.activeGameObject = target;
                Assert.AreEqual(TutorIdentity.ObjectId(target), TutorIdentity.SelectionId());
            }
            finally
            {
                Selection.objects = previous;
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void SceneIdIsStableForValidSceneAndZeroWhenInvalid()
        {
            Scene active = SceneManager.GetActiveScene();
            Assert.IsTrue(active.IsValid());
            long handle = TutorIdentity.SceneId(active);
            Assert.AreNotEqual(0L, handle);
            Assert.AreEqual(handle, TutorIdentity.SceneId(active));
            Assert.AreEqual(0L, TutorIdentity.SceneId(default(Scene)));
        }

        [Test]
        public void SerializedReferenceIdentityDetectsUnassignedAssignedAndMissingReferences()
        {
            var go = new GameObject("TutorIdentityReference_" + Guid.NewGuid().ToString("N"));
            try
            {
                var filter = go.AddComponent<MeshFilter>();
                var serialized = new SerializedObject(filter);
                var property = serialized.FindProperty("m_Mesh");
                Assert.IsNotNull(property);
                Assert.IsFalse(TutorIdentity.HasSerializedReferenceId(property), "Unassigned reference must have no identity.");
                Assert.IsFalse(TutorIdentity.IsMissingObjectReference(property));

                var mesh = new Mesh();
                property.objectReferenceValue = mesh;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsTrue(TutorIdentity.HasSerializedReferenceId(property));
                Assert.IsFalse(TutorIdentity.IsMissingObjectReference(property), "Assigned reference is valid, not missing.");
                Assert.AreEqual(TutorIdentity.ObjectId(mesh), (long)TutorIdentity.ObjectId(property.objectReferenceValue));

                property.objectReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsFalse(TutorIdentity.HasSerializedReferenceId(property));
                Assert.IsFalse(TutorIdentity.IsMissingObjectReference(property));

#if UNITY_7000_0_OR_NEWER
                property.objectReferenceEntityIdValue = EntityId.FromULong(0x7FFFFFFFFFFFFFFEUL);
#else
                property.objectReferenceInstanceIDValue = int.MaxValue - 1;
#endif
                Assert.IsTrue(TutorIdentity.HasSerializedReferenceId(property), "Missing reference must retain identity for detection.");
                Assert.IsNull(property.objectReferenceValue);
                Assert.IsTrue(TutorIdentity.IsMissingObjectReference(property), "Null value with retained identity is a missing reference.");
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
