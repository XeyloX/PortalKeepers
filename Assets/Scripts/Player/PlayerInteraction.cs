using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    #region Serialized variables
    [SerializeField] private float interactionRange = 2f;
    
    

    #endregion
    
    #region Varaibles and components
    private PlayerInput playerInput;
    #endregion
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        playerInput = GetComponent<PlayerInput>();
    }

    // Update is called once per frame
    void Update()
    {
        if (playerInput.actions["Interact"].WasPressedThisFrame())
        {
            if (Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, interactionRange))
            {
                if (hit.collider.TryGetComponent<IInteractable>(out var target))
                {
                    target.Interact();
                }
            }
        }
    }
}
