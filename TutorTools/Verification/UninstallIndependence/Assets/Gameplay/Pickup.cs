using UnityEngine;

namespace IndependenceFixture
{
    public sealed class Pickup : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField] private int value = 5;

        public Transform Visual => visual;
        public int Value => value;

        public int Collect(ScoreKeeper collector)
        {
            if (collector != null) collector.AddScore(value);
            if (visual != null) visual.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            return value;
        }
    }
}
