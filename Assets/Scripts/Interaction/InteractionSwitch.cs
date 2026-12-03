using UnityEngine;

public class InteractionSwitch : MonoBehaviour, IInteractable
{
    private bool isSwitchActive;
    private Renderer rend;
    private Color originalColor;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        rend = GetComponent<Renderer>();
        originalColor = rend.material.color;
    }

    public void Interact()
    {
        isSwitchActive = !isSwitchActive;
        rend.material.color = isSwitchActive ? Color.green : originalColor;
    }
}
