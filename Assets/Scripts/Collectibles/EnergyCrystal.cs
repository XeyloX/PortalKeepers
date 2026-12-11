using System;
using UnityEngine;

public class EnergyCrystal : MonoBehaviour
{
    private float rotationSpeed = 120f;
    
    private void Update()
    {
        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void OnTriggerEnter(Collider other)
    {
        var inventory = other.CompareTag("Player") ? other.GetComponent<PlayerInventory>() : null;
        if (!other.CompareTag("Player") || !inventory)
            return;
        Debug.Log("Collected Energy Crystal");
        inventory.AddCrystal();
        Destroy(gameObject);
    }
}
