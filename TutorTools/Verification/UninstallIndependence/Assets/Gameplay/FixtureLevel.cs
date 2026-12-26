using UnityEngine;

namespace IndependenceFixture
{
    public sealed class FixtureLevel : MonoBehaviour
    {
        [SerializeField] private PlayerMotor player;
        [SerializeField] private ScoreKeeper scoreKeeper;
        [SerializeField] private Pickup pickup;
        [SerializeField] private string levelId = "gate-fixture";

        public PlayerMotor Player => player;
        public ScoreKeeper ScoreKeeper => scoreKeeper;
        public Pickup Pickup => pickup;
        public string LevelId => levelId;
    }
}
