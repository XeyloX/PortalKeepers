using UnityEngine;

public class PlayerInventory : MonoBehaviour
{
    private int crystalCount;
    
    public void AddCrystal()
    {
        crystalCount++;
    }

    public int GetCrystalCount()
    {
        return crystalCount;
    }
}
