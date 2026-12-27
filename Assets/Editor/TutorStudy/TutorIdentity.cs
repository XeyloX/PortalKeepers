using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TutorStudy
{
    // Central Unity object, scene and serialized-property identity adapter.
    // Unity 7 replaces instance IDs with 64-bit entity IDs and marks the
    // legacy instance APIs obsolete-as-error. Long preserves all 64 bits on
    // 7000+ while returning the exact legacy int values on 6000.3.
    public static class TutorIdentity
    {
        public static long ObjectId(Object obj)
        {
            if(obj == null) return 0;
#if UNITY_7000_0_OR_NEWER
            return unchecked((long)EntityId.ToULong(obj.GetEntityId()));
#else
            return obj.GetInstanceID();
#endif
        }

        public static string ObjectIdText(Object obj) => ObjectId(obj).ToString(CultureInfo.InvariantCulture);
        public static string ObjectIdText(long id) => id.ToString(CultureInfo.InvariantCulture);

        public static long SelectionId()
        {
#if UNITY_7000_0_OR_NEWER
            return unchecked((long)EntityId.ToULong(Selection.activeEntityId));
#else
            return Selection.activeInstanceID;
#endif
        }

        public static long SceneId(Scene scene)
        {
            if(!scene.IsValid()) return 0;
#if UNITY_7000_0_OR_NEWER
            return unchecked((long)scene.handle.GetRawData());
#else
            return (int)scene.handle;
#endif
        }

        public static bool HasSerializedReferenceId(SerializedProperty property)
        {
            if(property == null || property.propertyType != SerializedPropertyType.ObjectReference) return false;
#if UNITY_7000_0_OR_NEWER
            return property.objectReferenceEntityIdValue != EntityId.None;
#else
            return property.objectReferenceInstanceIDValue != 0;
#endif
        }

        public static bool IsMissingObjectReference(SerializedProperty property)
        {
            return property != null && property.propertyType == SerializedPropertyType.ObjectReference &&
                property.objectReferenceValue == null && HasSerializedReferenceId(property);
        }
    }
}
