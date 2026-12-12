using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;
using UnityEngine.AI;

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
        SetControlled(companion, false);
        SetControlled(player, true);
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

        if (playerInput.actions["ToggleFollow"].WasPressedThisFrame())
        {
            GameObject follower = controlled == player ? companion : player;
            follower.GetComponent<CompanionFollow>().ToggleFollowing();
        }
    }

    public void SetControlled(GameObject character, bool isHumanControlled)
    {
        character.GetComponent<PlayerMovement>().enabled = isHumanControlled;
        character.GetComponent<PlayerInteraction>().enabled = isHumanControlled;
        
        CompanionFollow follow = character.GetComponent<CompanionFollow>();
        follow.enabled = !isHumanControlled;
        
        character.GetComponent<NavMeshAgent>().enabled = !isHumanControlled;
        
        if (!isHumanControlled)
            follow.ResumeFollowing();
        
        if (isHumanControlled)
        {
            characterController = character.GetComponent<CharacterController>();
            playerCamera.Target.TrackingTarget = character.transform;
        }
    }
}
