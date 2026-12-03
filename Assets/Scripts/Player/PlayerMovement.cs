using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    #region Serialized fields
    [SerializeField] private float rotationSpeed = 720f;

    

    #endregion



    #region Varaibles
    private float speed = 3f;
    private float gravity = -9.81f;
    private float verticalVelocity = 0f;
    
    private PlayerInput playerInput;
    private CharacterController controller;
    private Transform cameraTransform;
    #endregion
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        playerInput = GetComponent<PlayerInput>();
        controller = GetComponent<CharacterController>();
        cameraTransform = Camera.main.transform;
    }

    // Update is called once per frame
    void Update()
    {
        #region Turn input to movement
        Vector2 input = playerInput.actions["Move"].ReadValue<Vector2>();
        Vector3 cameraForward = cameraTransform.forward;
        Vector3 cameraRight = cameraTransform.right;
        cameraForward.y = 0f;
        cameraRight.y = 0f;
        cameraForward.Normalize();
        cameraRight.Normalize();
        Vector3 direction = input.x * cameraRight + input.y  * cameraForward;
        #endregion

        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation =
                Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
        }
            
        #region Calculate gravity
        if (controller.isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }
        verticalVelocity += gravity * Time.deltaTime;
        #endregion
        
        #region Calculate movement
        float distance = speed * Time.deltaTime;
        Vector3 movement = direction * distance;
        movement.y = verticalVelocity * Time.deltaTime;
        controller.Move(movement);
        #endregion
    }
}
