using System;
using System.Collections;
using UnityEngine;
using TMPro;

public class NotificationHUD : MonoBehaviour
{
    [SerializeField] private float duration = 2f;
    
    private TMP_Text tmpText;
    Coroutine runningRoutine;

    private void Awake()
    {
        tmpText = GetComponent<TMP_Text>();
        if (tmpText)
            tmpText.text = "";
    }

    public void ShowMessage(string message)
    {
        if (tmpText)
        {
            if (runningRoutine != null)
                StopCoroutine(runningRoutine);
            runningRoutine = StartCoroutine(DisplayMessageRoutine(message));
        }
    }

    private IEnumerator DisplayMessageRoutine(string message)
    {
        tmpText.text = message;
        yield return new WaitForSeconds(duration);
        tmpText.text = "";
        runningRoutine = null;
    }
    
}
