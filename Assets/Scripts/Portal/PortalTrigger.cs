using System;
using UnityEngine;

public class PortalTrigger : MonoBehaviour
{
    #region Serialized variables
    [SerializeField] private Transform destination;
    [SerializeField] private bool isActivated = true;
    #endregion

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;
        if (isActivated)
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
        else
            Debug.LogWarning("Portal is inactive");
    }

    public void SetActivation(bool state)
    {
        isActivated = state;
    }
}
