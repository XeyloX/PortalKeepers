using System;
using UnityEngine;

public class PortalTrigger : MonoBehaviour
{
    #region Serialized variables
    [SerializeField] private Transform destination;
    [SerializeField] private bool isActivated = true;
    [SerializeField] private int requiredCrystals = 0;
    [SerializeField] private NotificationHUD notificationHUD;
    #endregion

    private void OnTriggerEnter(Collider other)
    {
        var inventory = other.GetComponent<PlayerInventory>();
        if (!other.CompareTag("Player") || inventory == null)
            return;
        if (isActivated && inventory.GetCrystalCount() >= requiredCrystals)
        {
            Debug.Log("Player entered portal");
            CharacterController controller = other.GetComponent<CharacterController>();
            if (controller != null && destination != null)
            {
                controller.enabled = false;
                other.transform.position = destination.position;
                controller.enabled = true;
            }
            else
            {
                if (controller == null)
                    Debug.LogWarning("Player has no CharacterController");

                if (destination == null)
                    Debug.LogWarning("Portal has no destination");
            }
        }
        else if (!isActivated && notificationHUD != null)
            notificationHUD.ShowMessage("Portal is inactive");
        else if (inventory.GetCrystalCount() < requiredCrystals && notificationHUD != null)
            notificationHUD.ShowMessage($"You need {requiredCrystals-inventory.GetCrystalCount()} more crystal(s)");
        else if (notificationHUD == null)
            Debug.Log("Portal has no notification hud");
    }

    public void SetActivation(bool state)
    {
        isActivated = state;
    }
}
