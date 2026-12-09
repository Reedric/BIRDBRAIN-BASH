using System.Collections.Generic;
using UnityEngine;
using Trainee = TrainingCourt.Trainee;

// One step of the training court. Everyone does it at once, and it ends when they've all done RepsNeeded.
// Players who finish early keep going until everyone's done.
public abstract class TrainingDrill
{
    // Each side of the court runs 9 back from the net (x = 0) and 4.5 either side of the middle
    protected const float CourtLength = 9f;
    protected const float CourtHalfWidth = 4.5f;

    public abstract string Title { get; }
    public abstract string Instructions { get; }

    // Shown under a player's card after a few misses
    public virtual string Hint => null;

    // The input action whose button shows on the cards
    public abstract string ActionName { get; }

    // Shown before the main button on the cards, like "Space + Q" for jumping then spiking
    public virtual string LeadActionName => null;

    // Shown on the cards instead of the action's button, for actions with several (like moving)
    public virtual string ButtonLabel(bool keyboard) => null;

    public virtual int RepsNeeded => 3;

    public virtual string Progress(Trainee trainee) => $"{trainee.Reps}/{RepsNeeded}";
    public virtual string DoneLabel => "DONE!";

    // Shown under a card for the whole drill, when there's no feedback or hint
    public virtual string StandingTip(Trainee trainee, bool keyboard) => null;

    public virtual string ClearedTitle => "Nice!";
    public virtual string ClearedMessage => "Everyone's got it.";

    // Uses the match ball, the AI and the real rules instead of practice balls
    public virtual bool PlaysRealPoints => false;

    public virtual void Begin(TrainingCourt court, Trainee trainee) => court.FeedSoon(trainee, 0.5f);

    public virtual void End(TrainingCourt court, Trainee trainee)
    {
        trainee.Ball.Park();
        trainee.Marker.Hide();
    }

    public virtual void Feed(TrainingCourt court, Trainee trainee) { }

    public virtual void Tick(TrainingCourt court, Trainee trainee) { }

    public virtual void OnTouch(TrainingCourt court, Trainee trainee, BallInteract.TouchType touch) { }

    public virtual void OnLanded(TrainingCourt court, Trainee trainee) => court.FeedSoon(trainee, 0.6f);

    // The closest x to the one given that's on the player's side, at least distanceFromNet from the net
    protected static float OwnSideX(Trainee trainee, float x, float distanceFromNet = 1.5f)
    {
        float fromNet = Mathf.Clamp(-trainee.TowardNet * x, distanceFromNet, CourtLength - 0.5f);
        return -trainee.TowardNet * fromNet;
    }

    protected static float CourtZ(float z) => Mathf.Clamp(z, -CourtHalfWidth + 0.5f, CourtHalfWidth - 0.5f);

    // Velocity to throw a ball from one point to another, peaking at apexHeight
    protected static Vector3 ArcVelocity(Vector3 from, Vector3 to, float apexHeight)
    {
        float gravity = Mathf.Abs(Physics.gravity.y);
        float apex = Mathf.Max(apexHeight, from.y + 0.1f, to.y + 0.1f);
        float upSpeed = Mathf.Sqrt(2f * gravity * (apex - from.y));
        float flightTime = upSpeed / gravity + Mathf.Sqrt(2f * (apex - to.y) / gravity);
        return new Vector3((to.x - from.x) / flightTime, upSpeed, (to.z - from.z) / flightTime);
    }

    // Further back on the player's side, where a teammate would pass from
    protected static Vector3 TeammateSpot(Trainee trainee)
    {
        Vector3 bird = trainee.Bird.transform.position;
        return new Vector3(
            OwnSideX(trainee, bird.x - trainee.TowardNet * 3f),
            bird.y + 1f,
            CourtZ(bird.z + (bird.z > 0f ? -2.5f : 2.5f)));
    }

    protected static bool LandedOnOtherSide(Trainee trainee)
    {
        PracticeBall.Landing otherCourt = trainee.OnLeft ? PracticeBall.Landing.RightCourt : PracticeBall.Landing.LeftCourt;
        return trainee.Ball.LastLanding == otherCourt;
    }
}

public class MoveDrill : TrainingDrill
{
    private const float minDistance = 3f; // From the bird to the next ring

    public override string Title => "Move";
    public override string Instructions => "Run onto the glowing ring in your color!";
    public override string ActionName => "Move";
    public override string ButtonLabel(bool keyboard) => keyboard ? "WASD" : "Left Stick";

    public override void Begin(TrainingCourt court, Trainee trainee) => PlaceMarker(trainee);

    public override void Tick(TrainingCourt court, Trainee trainee)
    {
        if (!trainee.Marker.Contains(trainee.Bird.transform.position)) return;

        court.CountRep(trainee);
        if (!trainee.Done) PlaceMarker(trainee);
    }

    private static void PlaceMarker(Trainee trainee)
    {
        Vector3 bird = trainee.Bird.transform.position;
        Vector3 spot = bird;

        for (int attempt = 0; attempt < 20; attempt++)
        {
            spot = new Vector3(
                -trainee.TowardNet * Random.Range(1.5f, CourtLength - 1.5f),
                bird.y,
                Random.Range(-CourtHalfWidth + 1f, CourtHalfWidth - 1f));

            Vector3 offset = spot - bird;
            offset.y = 0f;
            if (offset.magnitude >= minDistance) break;
        }

        trainee.Marker.Show(spot);
    }
}

public class JumpDrill : TrainingDrill
{
    private const float takeOffSpeed = 2f;

    private readonly Dictionary<Trainee, bool> wasGrounded = new();

    public override string Title => "Jump";
    public override string Instructions => "Hop up! You'll jump before you spike and block.";
    public override string ActionName => "Jump";

    public override void Begin(TrainingCourt court, Trainee trainee)
    {
        wasGrounded[trainee] = trainee.Movement != null && trainee.Movement.grounded;
    }

    // A jump is leaving the ground while moving up fast
    public override void Tick(TrainingCourt court, Trainee trainee)
    {
        if (trainee.Movement == null || trainee.Body == null) return;

        bool grounded = trainee.Movement.grounded;
        if (wasGrounded.TryGetValue(trainee, out bool was) && was && !grounded
            && trainee.Body.linearVelocity.y > takeOffSpeed)
        {
            court.CountRep(trainee);
        }

        wasGrounded[trainee] = grounded;
    }
}

public class BumpDrill : TrainingDrill
{
    private const float dropHeight = 7f;

    public override string Title => "Bump";
    public override string Instructions => "A ball will drop on you. Bump it back up!";
    public override string Hint => "Get under the ball. It glows when you can hit it!";
    public override string ActionName => "Defensive Action";

    public override void Feed(TrainingCourt court, Trainee trainee)
    {
        Vector3 bird = trainee.Bird.transform.position;
        Vector3 dropFrom = new Vector3(OwnSideX(trainee, bird.x), bird.y + dropHeight, CourtZ(bird.z));

        // Served by the other team, so it's this player's to bump
        trainee.Ball.Feed(dropFrom, Vector3.zero, GameManager.GameState.Served, leftAttack: !trainee.OnLeft);
    }

    public override void OnTouch(TrainingCourt court, Trainee trainee, BallInteract.TouchType touch)
    {
        if (touch == BallInteract.TouchType.Bump) court.CountRep(trainee);
    }
}

public class SetDrill : TrainingDrill
{
    private const float passHeight = 6.5f;

    public override string Title => "Set";
    public override string Instructions => "Your teammate bumps it to you. Press BUMP again to set it up!";
    public override string Hint => "Wait for the ball to start falling, then press";
    public override string ActionName => "Defensive Action";

    public override void Feed(TrainingCourt court, Trainee trainee)
    {
        Vector3 bird = trainee.Bird.transform.position;
        Vector3 from = TeammateSpot(trainee);
        Vector3 to = new Vector3(bird.x, bird.y + 1.5f, bird.z);

        // Bumped by their own team, so it's theirs to set
        trainee.Ball.Feed(from, ArcVelocity(from, to, bird.y + passHeight), GameManager.GameState.Bumped, leftAttack: trainee.OnLeft);
    }

    public override void OnTouch(TrainingCourt court, Trainee trainee, BallInteract.TouchType touch)
    {
        if (touch == BallInteract.TouchType.Set) court.CountRep(trainee);
    }
}

// Only spikes from the air count, so players get used to jumping first
public class SpikeDrill : TrainingDrill
{
    private const float setHeight = 7f;

    private readonly Dictionary<Trainee, bool> spikedInAir = new();

    public override string Title => "Jump + Spike";
    public override string Instructions => "Your teammate sets it up high. JUMP, then SPIKE it over the net while you're in the air!";
    public override string Hint => "Jump as the ball comes down, then press spike at the top of your jump";
    public override string ActionName => "Offensive Action";
    public override string LeadActionName => "Jump";

    public override void Feed(TrainingCourt court, Trainee trainee)
    {
        Vector3 bird = trainee.Bird.transform.position;
        Vector3 from = TeammateSpot(trainee);
        Vector3 to = new Vector3(OwnSideX(trainee, bird.x + trainee.TowardNet), bird.y + 2f, CourtZ(bird.z));

        // Set by their own team, so it's theirs to spike
        trainee.Ball.Feed(from, ArcVelocity(from, to, bird.y + setHeight), GameManager.GameState.Set, leftAttack: trainee.OnLeft);
    }

    public override void OnTouch(TrainingCourt court, Trainee trainee, BallInteract.TouchType touch)
    {
        if (touch != BallInteract.TouchType.Spike) return;

        bool inAir = trainee.Movement == null || !trainee.Movement.grounded;
        spikedInAir[trainee] = inAir;
        if (!inAir) court.ShowFeedback(trainee, "Jump first, then spike!");
    }

    public override void OnLanded(TrainingCourt court, Trainee trainee)
    {
        if (trainee.LastTouch == BallInteract.TouchType.Spike && spikedInAir.TryGetValue(trainee, out bool inAir) && inAir)
        {
            if (LandedOnOtherSide(trainee))
                court.CountRep(trainee);
            else if (trainee.Ball.LastLanding == PracticeBall.Landing.Out)
                court.ShowFeedback(trainee, "Out! Keep it inside the lines");
            else
                court.ShowFeedback(trainee, "Didn't get over! Spike it while it's higher");
        }

        spikedInAir.Remove(trainee);
        base.OnLanded(court, trainee);
    }
}

public class ServeDrill : TrainingDrill
{
    private const float serveDistance = 10f; // Same as GameManager's serve spot

    public override string Title => "Serve";
    public override string Instructions => "Every point starts with a serve. Press SPIKE to serve it over!";
    public override string Hint => "It only counts if it lands in the other court";
    public override string ActionName => "Offensive Action";
    public override int RepsNeeded => 2;

    public override void Begin(TrainingCourt court, Trainee trainee) => court.FeedSoon(trainee, 0.2f);

    // Set up like GameManager.NextPoint: server and ball a unit off the floor, ball one unit toward the net
    public override void Feed(TrainingCourt court, Trainee trainee)
    {
        Vector3 spot = new Vector3(-trainee.TowardNet * serveDistance, 0f, court.LaneZ(trainee));
        spot.y = BallVisibilityAids.FloorHeightBelow(spot) + 1f;
        TrainingCourt.Teleport(trainee, spot);

        Vector3 ballSpot = spot + new Vector3(trainee.TowardNet, 0f, 0f);
        trainee.Ball.Feed(ballSpot, Vector3.zero, GameManager.GameState.PointStart, leftAttack: trainee.OnLeft,
            server: trainee.Bird.gameObject);
    }

    public override void OnLanded(TrainingCourt court, Trainee trainee)
    {
        if (trainee.LastTouch == BallInteract.TouchType.Serve && LandedOnOtherSide(trainee)) court.CountRep(trainee);
        court.FeedSoon(trainee, 0.8f);
    }

    public override void End(TrainingCourt court, Trainee trainee)
    {
        base.End(court, trainee);

        // BallInteract freezes a server until they serve
        if (trainee.Movement != null)
        {
            trainee.Movement.controlMovement(true, true);
            trainee.Movement.overrideRotation = false;
        }
    }
}

// Spikes come from the other side for the player to block at the net. The ball passes through their own bird.
public class BlockDrill : TrainingDrill
{
    private const float netStandDistance = 1f; // BallInteract only lets birds within 1.5 of the net block
    private const float startDistance = 5f;
    private const float targetDistance = 6f;
    private const float netClearance = 0.7f;
    private const float spikeSpeed = 9f; // Slower than a real spike
    private const float windUpSeconds = 0.8f; // The ball hangs in the air this long before it's spiked
    private const float fallbackNetHeight = 2.5f;

    private readonly Dictionary<Trainee, float> launchTimes = new();
    private float netTop = -1f;

    public override string Title => "Jump + Block";
    public override string Instructions => "Spikes are coming! JUMP at the net and BLOCK them as they come over!";
    public override string Hint => "Stay on your ring. Jump as the ball comes, then press block in the air";
    public override string ActionName => "Block";
    public override string LeadActionName => "Jump";
    public override int RepsNeeded => 2;

    public override void Begin(TrainingCourt court, Trainee trainee)
    {
        if (netTop < 0f) netTop = FindNetTop();

        Vector3 spot = new Vector3(-trainee.TowardNet * netStandDistance, trainee.Bird.transform.position.y, court.LaneZ(trainee));
        TrainingCourt.Teleport(trainee, spot);
        trainee.Marker.Show(spot);
        trainee.Ball.SetPassThroughOwner(true);
        court.FeedSoon(trainee, 0.6f);
    }

    // Waits in the air on the other side until Tick spikes it
    public override void Feed(TrainingCourt court, Trainee trainee)
    {
        Vector3 from = new Vector3(trainee.TowardNet * startDistance, 0f, CourtZ(trainee.Bird.transform.position.z));
        float floor = BallVisibilityAids.FloorHeightBelow(from);

        // High enough that the straight line to the target just clears the net
        from.y = floor + (netTop - floor + netClearance) * (startDistance + targetDistance) / targetDistance;

        trainee.Ball.Feed(from, Vector3.zero, GameManager.GameState.PointStart, leftAttack: !trainee.OnLeft);
        launchTimes[trainee] = Time.time + windUpSeconds;
    }

    public override void Tick(TrainingCourt court, Trainee trainee)
    {
        if (!launchTimes.TryGetValue(trainee, out float launchTime) || Time.time < launchTime) return;
        launchTimes.Remove(trainee);
        if (!trainee.Ball.InPlay) return;

        Vector3 from = trainee.Ball.transform.position;
        Vector3 target = new Vector3(-trainee.TowardNet * targetDistance, 0f, from.z);
        target.y = BallVisibilityAids.FloorHeightBelow(target);

        Vector3 velocity = (target - from).normalized * spikeSpeed;
        trainee.Ball.Launch(velocity, GameManager.GameState.Spiked, gravity: false, target);
    }

    // Block touches count too, since the timing was right
    public override void OnTouch(TrainingCourt court, Trainee trainee, BallInteract.TouchType touch)
    {
        if (touch == BallInteract.TouchType.Block)
        {
            court.CountRep(trainee);
            court.ShowFeedback(trainee, "BLOCKED!");
        }
        else if (touch == BallInteract.TouchType.BlockTouch)
        {
            court.CountRep(trainee);
            court.ShowFeedback(trainee, "Got a touch! Jump to stop it dead");
        }
    }

    public override void OnLanded(TrainingCourt court, Trainee trainee) => court.FeedSoon(trainee, 0.8f);

    public override void End(TrainingCourt court, Trainee trainee)
    {
        launchTimes.Remove(trainee);
        trainee.Ball.SetPassThroughOwner(false);
        base.End(court, trainee);
    }

    private static float FindNetTop()
    {
        GameObject[] nets;
        try
        {
            nets = GameObject.FindGameObjectsWithTag("Net");
        }
        catch (UnityException)
        {
            return fallbackNetHeight;
        }

        float top = float.MinValue;
        foreach (GameObject net in nets)
        {
            foreach (Collider netCollider in net.GetComponentsInChildren<Collider>())
            {
                if (!netCollider.isTrigger) top = Mathf.Max(top, netCollider.bounds.max.y);
            }
        }

        // Ignore anything that can't be the net
        return top > 0.5f && top < 8f ? top : fallbackNetHeight;
    }
}

// Real points with the match ball, AI in empty spots and abilities on, but no score.
// Ends when everyone has pressed ready (pressing again takes it back).
public class FreePracticeDrill : TrainingDrill
{
    public override string Title => "Free Practice";
    public override string Instructions => TrainingCourt.FreePracticeOnly
        ? "Try your bird out on some real points, abilities and all! Press READY when you're done."
        : "Play some real points, abilities and all! Press your READY button when you're set.";
    public override string ActionName => "Reset"; // Backspace or the controller's back button, which nothing else uses
    public override string DoneLabel => "READY!";
    public override string ClearedTitle => "Everyone's ready!";
    public override string ClearedMessage => TrainingCourt.NextUpMessage;
    public override bool PlaysRealPoints => true;

    public override string Progress(Trainee trainee) => "Ready?";

    public override string StandingTip(Trainee trainee, bool keyboard)
    {
        string defensive = TrainingCourtUI.ButtonFor(trainee, "Defensive Ability", keyboard);
        string offensive = TrainingCourtUI.ButtonFor(trainee, "Offensive Ability", keyboard);
        return $"Abilities: {defensive} and {offensive}";
    }

    public override void Begin(TrainingCourt court, Trainee trainee) { }
    public override void End(TrainingCourt court, Trainee trainee) { }

    public override void Tick(TrainingCourt court, Trainee trainee)
    {
        if (trainee.ReadyPressed) court.SetDone(trainee, !trainee.Done);
    }
}
