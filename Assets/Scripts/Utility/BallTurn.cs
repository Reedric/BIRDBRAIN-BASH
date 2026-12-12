using UnityEngine;

/// <summary>
/// Whose turn it is to hit the ball, from the match state (which is synced online, so every machine agrees).
/// Used by the ball's highlights: the outline (FresnelManager) and the floor ring (BallVisibilityAids).
/// </summary>
public static class BallTurn
{
    /// <summary>
    /// True if the bird is on the team that should hit the ball next and isn't the one that just touched it.
    /// After a serve, spike or block that's the other team; after a bump or set it's the same team (the teammate).
    /// </summary>
    public static bool IsBirdsTurn(GameObject bird)
    {
        GameManager gameManager = GameManager.Instance;
        if (bird == null) return false;
        if (gameManager == null) return true;

        // Nobody hits the ball twice in a row
        if (bird == gameManager.lastHit) return false;

        bool birdOnLeft = bird == gameManager.leftPlayer1 || bird == gameManager.leftPlayer2;
        bool onAttackingTeam = birdOnLeft == gameManager.leftAttack;

        switch (gameManager.gameState)
        {
            case GameManager.GameState.Served:
            case GameManager.GameState.Spiked:
                return !onAttackingTeam;

            // Either team can play a blocked ball, whichever side it's on (same as BallInteract.CanHit).
            // Usually that's the team that got blocked, but a block can drop on the blockers' side too.
            case GameManager.GameState.Blocked:
                if (BallManager.Instance == null) return !onAttackingTeam;
                bool ballOnLeft = BallManager.Instance.transform.position.x < 0f;
                return ballOnLeft == birdOnLeft;

            case GameManager.GameState.Bumped:
            case GameManager.GameState.Set:
                return onAttackingTeam;

            case GameManager.GameState.PointStart:
                return bird == gameManager.server;

            default:
                return false;
        }
    }
}
