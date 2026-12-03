using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    #region Serialized variables
    [SerializeField] private float interactionRange = 2f;
    [SerializeField] private GameObject interactionPrompt;
    #endregion
    
    #region Varaibles and components
    private PlayerInput playerInput;
    #endregion
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        playerInput = GetComponent<PlayerInput>();
        interactionPrompt.SetActive(false);
    }

    // Update is called once per frame
    void Update()
    {
        IInteractable target = null;
        bool active = Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, interactionRange) 
                      && hit.collider.TryGetComponent<IInteractable>(out target);
        if (interactionPrompt.activeSelf != active)
        {
            interactionPrompt.SetActive(active);
        }
        
        if (active && playerInput.actions["Interact"].WasPressedThisFrame())
        {
            target.Interact();
        }
    }
}
