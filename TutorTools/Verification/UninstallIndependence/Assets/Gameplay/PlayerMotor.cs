using UnityEngine;

namespace IndependenceFixture
{
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private Transform cameraTarget;
        [SerializeField] private Pickup pickupTarget;
        [SerializeField] private float moveSpeed = 2.5f;

        public Transform CameraTarget => cameraTarget;
        public Pickup PickupTarget => pickupTarget;
        public float MoveSpeed => moveSpeed;

        public Vector3 SimulateMove(float deltaSeconds)
        {
            Vector3 right = cameraTarget != null ? cameraTarget.right : Vector3.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();
            transform.position += right * (moveSpeed * deltaSeconds);
            return transform.position;
        }
    }
}
