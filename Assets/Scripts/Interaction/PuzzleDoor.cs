using System;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class PuzzleDoor : MonoBehaviour
{
    private Collider col;
    private Renderer rend;
    private NavMeshObstacle obstacle;
    private HashSet<PressurePlate> activePlates = new();
    
    private void Awake()
    {
        col =  GetComponent<Collider>();
        rend = GetComponent<Renderer>();
        obstacle = GetComponent<NavMeshObstacle>();
    }

    private void SetOpen(bool isOpen)
    {
        col.enabled = !isOpen;
        rend.enabled = !isOpen;
        obstacle.enabled = !isOpen;
    }

    public void SetPlateActive(PressurePlate plate, bool active)
    {
        if (active)
            activePlates.Add(plate);
        else
            activePlates.Remove(plate);
        SetOpen(activePlates.Count > 0);
    }
}
