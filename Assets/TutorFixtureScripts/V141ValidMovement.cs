using UnityEngine;

namespace TutorStudy.Fixtures
{
    // v1.41 regression fixture: a compiled MonoBehaviour with executable
    // movement code. Static inspection can verify that method bodies exist;
    // runtime behavior still requires a separate Play Mode runtime check.
    public sealed class V141ValidMovement : MonoBehaviour
    {
        [SerializeField] private float speed = 3f;
        private CharacterController controller;

        void Start()
        {
            controller = GetComponent<CharacterController>();
        }

        void Update()
        {
            Vector3 horizontal = new Vector3(1f, 0f, 0f) * speed * Time.deltaTime;
            if (controller != null && controller.enabled)
                controller.Move(horizontal);
        }
    }
}
