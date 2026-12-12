using System;
using UnityEngine;
using System.Collections.Generic;

public class PressurePlate : MonoBehaviour
{
    [SerializeField] private PuzzleDoor puzzleDoor;
    
    #region Varaibles and components
    private HashSet<Collider> occupants = new();
    private bool isPlateActive;
    private Renderer rend;
    private Color originalColor;
    #endregion

    void Start()
    {
        rend = GetComponent<Renderer>();
        originalColor = rend.material.color;
    }
    

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        Debug.Log("Enter Pressure Plate");
        occupants.Add(other);
        if (occupants.Count == 1)
            UpdatePlateState();
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        Debug.Log("Exit Pressure Plate");
        occupants.Remove(other);
        if (occupants.Count == 0)
            UpdatePlateState();
    }

    private void UpdatePlateState()
    {
        isPlateActive = occupants.Count > 0;
        rend.material.color = isPlateActive ? Color.green : originalColor;
        puzzleDoor?.SetOpen(isPlateActive);
    }
}
