using UnityEngine;

namespace TutorStudy.Fixtures
{
    // v1.41 regression fixture: a compiled MonoBehaviour whose lifecycle
    // methods are empty. It represents the owner-reported empty movement
    // script that must not be treated as implemented gameplay behavior.
    public sealed class V141EmptyMovement : MonoBehaviour
    {
        void Start()
        {
        }

        void Update()
        {
            // Intentionally empty: compiles and attaches, but does nothing.
        }
    }
}
