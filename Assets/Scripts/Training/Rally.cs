using UnityEngine;

// The rally state BallInteract reads and writes. GameManager in a match, or a PracticeBall in the training court.
public interface IRally
{
    GameManager.GameState gameState { get; set; }
    GameObject lastHit { get; set; }
    bool leftAttack { get; set; }
    GameObject server { get; }
}

// The ball BallInteract hits. BallManager in a match, or a PracticeBall in the training court.
public interface IRallyBall
{
    GameObject gameObject { get; }
    Transform transform { get; }
    Vector3 goingTo { get; set; }
    bool offCourse { get; set; }
    GameObject unblockableOwner { get; set; }
    void addSpikeSpeed();
    void incSpikeSpeed();
}
