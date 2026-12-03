using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    #region Serialized varaiables
    [SerializeField] private float rotationSpeed = 720f;
    [SerializeField] private float jumpHeight = 1.5f;
    [SerializeField] private float walkSpeed = 3f;
    [SerializeField] private float sprintSpeed = 6f;
    private float currentSpeed = 0f;
    

    #endregion

    #region Varaibles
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
        currentSpeed = walkSpeed;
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

        #region Sprint

        if (playerInput.actions["Sprint"].IsPressed())
        {
            currentSpeed = sprintSpeed;
        }
        else if  (currentSpeed >= sprintSpeed)
        {
            currentSpeed = walkSpeed;
        }
        

        #endregion
        #region Jump
        bool jumped = playerInput.actions["Jump"].WasPressedThisFrame();
        if (controller.isGrounded && jumped)
        {
            verticalVelocity = Mathf.Sqrt(-2*gravity*jumpHeight);
        }
        

        #endregion
        
        #region Rotation
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation =
                Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
        }
        #endregion
            
        #region Calculate gravity
        if (controller.isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }
        verticalVelocity += gravity * Time.deltaTime;
        #endregion
        
        #region Calculate movement
        float distance = currentSpeed * Time.deltaTime;
        Vector3 movement = direction * distance;
        movement.y = verticalVelocity * Time.deltaTime;
        controller.Move(movement);
        #endregion
    }
}
