using UnityEngine;

namespace IndependenceFixture
{
    public sealed class ScoreKeeper : MonoBehaviour
    {
        [SerializeField] private PlayerMotor player;
        [SerializeField] private Pickup pickup;
        [SerializeField] private int score;

        public PlayerMotor Player => player;
        public Pickup Pickup => pickup;
        public int Score => score;

        public int AddScore(int amount)
        {
            score += amount;
            return score;
        }
    }
}
