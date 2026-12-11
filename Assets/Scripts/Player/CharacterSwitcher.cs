using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;

public class CharacterSwitcher : MonoBehaviour
{
    [SerializeField] private GameObject player;
    [SerializeField] private GameObject companion;
    [SerializeField] private CinemachineCamera playerCamera;
    [SerializeField] private CrystalHUD crystalHUD;

    private GameObject controlled;
    private PlayerInput playerInput;
    private CharacterController characterController;

    private void Start()
    {
        controlled = player;
        playerInput = controlled.GetComponent<PlayerInput>();
        characterController = controlled.GetComponent<CharacterController>();
    }
    private void Update()
    {
        if (playerInput.actions["Next"].WasPressedThisFrame() && characterController.isGrounded)
        {
            SetControlled(controlled, false);
            controlled = controlled == player ? companion : player;
            crystalHUD.SetInventory(controlled.GetComponent<PlayerInventory>());
            SetControlled(controlled, true);
        }
    }

    public void SetControlled(GameObject character, bool isEnabled)
    {
        character.GetComponent<PlayerMovement>().enabled = isEnabled;
        character.GetComponent<PlayerInteraction>().enabled = isEnabled;
        characterController = character.GetComponent<CharacterController>();
        if (isEnabled)
            playerCamera.Target.TrackingTarget = character.transform;
    }
}
