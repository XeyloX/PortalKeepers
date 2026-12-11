using UnityEngine;
using TMPro;

public class CrystalHUD : MonoBehaviour
{
    [SerializeField] private PlayerInventory inventory;
    private TMP_Text tmpText;
    
    void Awake()
    {
        tmpText = GetComponent<TMP_Text>();
    }

    private void OnEnable()
    {
        if (inventory != null && tmpText != null)
        {
            inventory.OnCrystalCountChanged += UpdateText;
            UpdateText(inventory.GetCrystalCount());
        }
    }

    private void OnDisable()
    {
        if (inventory != null && tmpText != null)
        {
            inventory.OnCrystalCountChanged -= UpdateText;
        }
    }
    
    public void UpdateText(int count)
    {
        tmpText.text = $"Crystals: {count}";
    }

    public void SetInventory(PlayerInventory newInventory)
    {
        if (newInventory == null || newInventory == inventory) 
            return; 
        if (inventory != null)
            inventory.OnCrystalCountChanged -= UpdateText;
        inventory = newInventory;
        if (isActiveAndEnabled)
        {
            inventory.OnCrystalCountChanged += UpdateText;
            UpdateText(inventory.GetCrystalCount());
        }
    }
}
