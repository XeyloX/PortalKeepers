using UnityEngine;
using System;

public class PlayerInventory : MonoBehaviour
{
    #region Actions
    public event Action<int> OnCrystalCountChanged;
    #endregion
    
    #region Varaibles and components
    private int crystalCount = 0;
    #endregion
    
    public void AddCrystal()
    {
        crystalCount++;
        OnCrystalCountChanged?.Invoke(crystalCount);
    }

    public void RemoveCrystal()
    {
        if (crystalCount > 0)
        {
            crystalCount--;
            OnCrystalCountChanged?.Invoke(crystalCount);
        }
        
    }

    public int GetCrystalCount()
    {
        return crystalCount;
    }
}
