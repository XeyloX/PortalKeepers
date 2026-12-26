using System.Collections;
using UnityEngine;

namespace TutorStudy
{
    // Hidden Play Mode runner owned by an explicit VisualCapture session.
    public sealed class TutorVisualCaptureRunner : MonoBehaviour
    {
        public void Run(IEnumerator routine)
        {
            StartCoroutine(routine);
        }

        public void StopAll()
        {
            StopAllCoroutines();
        }
    }
}
