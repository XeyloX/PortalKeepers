using UnityEngine;

public class InteractionSwitch : MonoBehaviour, IInteractable
{
    #region Serialized varaiables
    [SerializeField] PortalTrigger portalTrigger;
    #endregion
    
    #region Varaibles and components
    private bool isSwitchActive;
    private Renderer rend;
    private Color originalColor;
    #endregion
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        rend = GetComponent<Renderer>();
        originalColor = rend.material.color;
        portalTrigger?.SetActivation(isSwitchActive);
    }

    public void Interact()
    {
        isSwitchActive = !isSwitchActive;
        rend.material.color = isSwitchActive ? Color.green : originalColor;
        portalTrigger?.SetActivation(isSwitchActive);
    }
}
