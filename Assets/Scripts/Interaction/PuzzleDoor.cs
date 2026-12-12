using System;
using UnityEngine;
using UnityEngine.AI;

public class PuzzleDoor : MonoBehaviour
{
    private Collider col;
    private Renderer rend;
    private NavMeshObstacle obstacle;
    
    private void Awake()
    {
        col =  GetComponent<Collider>();
        rend = GetComponent<Renderer>();
        obstacle = GetComponent<NavMeshObstacle>();
    }

    public void SetOpen(bool isOpen)
    {
        col.enabled = !isOpen;
        rend.enabled = !isOpen;
        obstacle.enabled = !isOpen;
    }
}
