using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// One player's own ball in the training court. Looks and bounces like the match ball, but keeps its own rally,
// never scores, and only touches the player it belongs to. Made from the Resources/PracticeBall prefab, which
// BIRDBRAIN > Apply Network Setup creates. Online, the host runs it and clients only show it.
public class PracticeBall : NetworkBehaviour, IRally, IRallyBall
{
    public const string ResourcePath = "PracticeBall";

    private const float fallOutHeight = -5f;
    private const float stallSeconds = 1.5f; // Sitting still this long (on the net, on a bird) counts as landing
    private const float maxFlightSeconds = 10f;

    // The out-of-bounds floor runs under the court and can register first, so wait a moment before calling it out
    // (same as ScoreManager)
    private const float outCheckSeconds = 0.2f;
    private static readonly Vector3 parkedPosition = new Vector3(0f, -50f, 0f);

    private static readonly List<PracticeBall> all = new();
    public static IReadOnlyList<PracticeBall> All => all;

    public BallInteract Owner { get; private set; } // Host only
    public Rigidbody Rb { get; private set; }

    public event Action<PracticeBall> Landed;

    public enum Landing { Nowhere, LeftCourt, RightCourt, Out }
    public Landing LastLanding { get; private set; }

    // Shown on every machine. Online, clients get these from the host.
    private bool inPlay;
    private bool visible;
    private bool glowing;
    private int ownerPlayerID;
    private readonly NetworkVariable<bool> inPlayNet = new();
    private readonly NetworkVariable<bool> visibleNet = new();
    private readonly NetworkVariable<bool> glowingNet = new();
    private readonly NetworkVariable<int> ownerPlayerIDNet = new();

    private bool IsClientCopy => IsSpawned && !IsServer;

    // From being fed until it lands
    public bool InPlay
    {
        get => IsClientCopy ? inPlayNet.Value : inPlay;
        private set
        {
            inPlay = value;
            if (IsSpawned && IsServer) inPlayNet.Value = value;
        }
    }

    public int OwnerPlayerID => IsClientCopy ? ownerPlayerIDNet.Value : ownerPlayerID;

    // IRally
    public GameManager.GameState gameState { get; set; } = GameManager.GameState.PointEnd;
    public GameObject lastHit { get; set; }
    public bool leftAttack { get; set; }
    public GameObject server { get; set; }

    // IRallyBall. No abilities in the drills, so nothing is unblockable, and spikes don't speed up.
    public Vector3 goingTo { get; set; }
    public bool offCourse { get; set; }
    public GameObject unblockableOwner { get => null; set { } }
    public void addSpikeSpeed() { }
    public void incSpikeSpeed() { }

    private Collider ballCollider;
    private Renderer[] renderers;
    private readonly List<Collider> ignoredColliders = new();
    private bool passThroughOwner;
    private float stalledTime;
    private float flightTime;
    private float outTouchTime = -1f;

    private Material[] normalMaterials;
    private MeshRenderer meshRenderer;

    // Made on the host (or locally) and spawned for clients when online. Returns null if the prefab is missing.
    public static PracticeBall Create(BallManager matchBall, BallInteract owner)
    {
        PracticeBall prefab = Resources.Load<PracticeBall>(ResourcePath);
        if (prefab == null)
        {
            Debug.LogError($"PracticeBall: there's no Resources/{ResourcePath} prefab. BIRDBRAIN > Apply Network Setup makes it.");
            return null;
        }

        PracticeBall ball = Instantiate(prefab);
        ball.name = $"Practice Ball (P{owner.playerID + 1})";
        ball.Owner = owner;
        ball.ownerPlayerID = owner.playerID;
        ball.CopyLookFrom(matchBall);

        // Set before spawning, so clients get it with the ball
        if (NetworkSession.IsServer && ball.TryGetComponent(out NetworkObject netObj))
        {
            ball.ownerPlayerIDNet.Value = owner.playerID;
            netObj.Spawn(true);
        }

        ball.Park();
        return ball;
    }

    private void Awake()
    {
        Rb = GetComponent<Rigidbody>();
        ballCollider = GetComponent<Collider>();
        meshRenderer = GetComponent<MeshRenderer>();
        all.Add(this);
    }

    public override void OnDestroy()
    {
        all.Remove(this);
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer) return;

        if (BallManager.Instance != null) CopyLookFrom(BallManager.Instance);
        visibleNet.OnValueChanged += (_, shown) => ApplyVisible(shown);
        glowingNet.OnValueChanged += (_, glow) => ApplyGlow(glow);
        ApplyVisible(visibleNet.Value);
        ApplyGlow(glowingNet.Value);
    }

    // Each map's ball can look different, so the practice balls copy whichever one is in the scene
    private void CopyLookFrom(BallManager matchBall)
    {
        GameObject source = matchBall.gameObject;
        gameObject.layer = source.layer;
        transform.localScale = source.transform.lossyScale;

        // Balls never touch each other (or the hidden match ball). Unlike IgnoreCollision, this can't get undone.
        if (Rb != null) Rb.excludeLayers |= 1 << source.layer;

        if (source.TryGetComponent(out MeshFilter sourceMesh) && TryGetComponent(out MeshFilter mesh))
            mesh.sharedMesh = sourceMesh.sharedMesh;

        if (source.TryGetComponent(out MeshRenderer sourceRenderer) && meshRenderer != null)
            meshRenderer.sharedMaterials = sourceRenderer.sharedMaterials;

        if (source.TryGetComponent(out SphereCollider sourceSphere) && ballCollider is SphereCollider sphere)
        {
            sphere.radius = sourceSphere.radius;
            sphere.center = sourceSphere.center;
            sphere.sharedMaterial = sourceSphere.sharedMaterial;
        }

        if (source.TryGetComponent(out Rigidbody sourceRb) && Rb != null)
        {
            Rb.mass = sourceRb.mass;
            Rb.linearDamping = sourceRb.linearDamping;
            Rb.angularDamping = sourceRb.angularDamping;
            Rb.interpolation = sourceRb.interpolation;
            Rb.collisionDetectionMode = sourceRb.collisionDetectionMode;
        }

        renderers = GetComponentsInChildren<Renderer>();
        if (meshRenderer != null) normalMaterials = meshRenderer.sharedMaterials;
    }

    // The same glow FresnelManager gives the match ball when it's in someone's reach
    private Material GlowMaterial
    {
        get
        {
            List<Material> glowMaterials = FindFirstObjectByType<FresnelManager>()?.playerFresnelMaterials;
            int id = OwnerPlayerID;
            return glowMaterials != null && id >= 0 && id < glowMaterials.Count ? glowMaterials[id] : null;
        }
    }

    private void Update()
    {
        if (!NetworkSession.HasAuthority) return;

        bool glow = InPlay && Owner != null && Owner.CanHit() && Owner.IsPlayerNearBall();
        if (glow == glowing) return;

        glowing = glow;
        if (IsSpawned) glowingNet.Value = glow;
        ApplyGlow(glow);
    }

    private void ApplyGlow(bool glow)
    {
        if (meshRenderer == null || normalMaterials == null) return;

        Material glowMaterial = glow ? GlowMaterial : null;
        meshRenderer.sharedMaterials = glowMaterial != null ? new[] { glowMaterial } : normalMaterials;
    }

    public void IgnoreCollisionsWith(Collider other)
    {
        if (other == null || other == ballCollider || ignoredColliders.Contains(other)) return;
        ignoredColliders.Add(other);
        ApplyIgnoredCollision(other);
    }

    // IgnoreCollision only works on enabled colliders (ragdoll parts often aren't), so this gets redone on every Feed
    private void ApplyIgnoredCollision(Collider other)
    {
        if (other != null && other.enabled && other.gameObject.activeInHierarchy)
            Physics.IgnoreCollision(ballCollider, other, true);
    }

    // Used by the block drill. A bird jumping at the net is in the spike's way, and bouncing off it would send the
    // ball back over before the block button can do anything.
    public void SetPassThroughOwner(bool passThrough)
    {
        passThroughOwner = passThrough;
        ApplyOwnerCollisions();
    }

    private void ApplyOwnerCollisions()
    {
        if (Owner == null) return;

        foreach (Collider ownerCollider in Owner.GetComponentsInChildren<Collider>())
        {
            if (ownerCollider.enabled && ownerCollider.gameObject.activeInHierarchy)
                Physics.IgnoreCollision(ballCollider, ownerCollider, passThroughOwner);
        }
    }

    // Puts the ball in play, partway through a rally. For example, a ball for bumping is fed as Served by the other team.
    public void Feed(Vector3 position, Vector3 velocity, GameManager.GameState state, bool leftAttack, GameObject server = null)
    {
        SetVisible(true);
        Rb.isKinematic = false;
        MoveTo(position);
        Rb.linearVelocity = velocity;
        Rb.angularVelocity = Vector3.zero;

        // Hangs in the air while waiting to be served, like the match ball
        Rb.useGravity = state != GameManager.GameState.PointStart;

        gameState = state;
        this.leftAttack = leftAttack;
        this.server = server;
        lastHit = null;
        goingTo = position;
        offCourse = false;

        stalledTime = 0f;
        flightTime = 0f;
        outTouchTime = -1f;
        LastLanding = Landing.Nowhere;
        InPlay = true;

        if (Owner != null) Owner.ResetForNewBall();

        foreach (Collider other in ignoredColliders) ApplyIgnoredCollision(other);
        if (passThroughOwner) ApplyOwnerCollisions();
    }

    // Sends a ball that was fed in the PointStart state on its way. Without gravity it flies straight, like a spike.
    public void Launch(Vector3 velocity, GameManager.GameState state, bool gravity, Vector3 target)
    {
        gameState = state;
        goingTo = target;
        Rb.useGravity = gravity;
        Rb.linearVelocity = velocity;
        stalledTime = 0f;
        flightTime = 0f;
    }

    // Takes the ball out of play and hides it until it's fed again
    public void Park()
    {
        InPlay = false;
        gameState = GameManager.GameState.PointEnd;
        lastHit = null;
        server = null;

        if (!Rb.isKinematic)
        {
            Rb.linearVelocity = Vector3.zero;
            Rb.angularVelocity = Vector3.zero;
        }
        Rb.isKinematic = true;
        MoveTo(parkedPosition);
        SetVisible(false);
    }

    // Teleports online, so clients don't see it slide between spots
    private void MoveTo(Vector3 position)
    {
        NetworkSession.Teleport(gameObject, position);
        transform.position = position;
        Rb.position = position;
    }

    private void SetVisible(bool shown)
    {
        visible = shown;
        if (IsSpawned && IsServer) visibleNet.Value = shown;
        ApplyVisible(shown);
    }

    private void ApplyVisible(bool shown)
    {
        if (renderers == null) return;

        foreach (Renderer ballRenderer in renderers)
        {
            if (ballRenderer != null) ballRenderer.enabled = shown;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!NetworkSession.HasAuthority) return;

        // Spikes and full blocks fly straight until they hit something, same as BallManager
        if (!Rb.useGravity && gameState != GameManager.GameState.PointStart) Rb.useGravity = true;

        if (!InPlay) return;

        Collider other = collision.collider;
        if (other.CompareTag("Side1")) Land(Landing.LeftCourt);
        else if (other.CompareTag("Side2")) Land(Landing.RightCourt);
        else if (other.CompareTag("Out")) { if (outTouchTime < 0f) outTouchTime = Time.time; }
        else offCourse = true;
    }

    private void FixedUpdate()
    {
        if (!NetworkSession.HasAuthority || !InPlay) return;

        if (gameState == GameManager.GameState.PointStart)
        {
            Rb.linearVelocity = Vector3.zero;
            Rb.angularVelocity = Vector3.zero;
            return;
        }

        if (outTouchTime >= 0f && Time.time - outTouchTime >= outCheckSeconds)
        {
            Land(Landing.Out);
            return;
        }

        flightTime += Time.fixedDeltaTime;
        if (Rb.position.y < fallOutHeight || flightTime > maxFlightSeconds)
        {
            Land(Landing.Nowhere);
            return;
        }

        if (Rb.linearVelocity.sqrMagnitude > 0.25f)
        {
            stalledTime = 0f;
        }
        else
        {
            stalledTime += Time.fixedDeltaTime;
            if (stalledTime >= stallSeconds) Land(Landing.Nowhere);
        }
    }

    private void Land(Landing landing)
    {
        InPlay = false;
        LastLanding = landing;
        outTouchTime = -1f;
        gameState = GameManager.GameState.PointEnd;
        Landed?.Invoke(this);
    }
}
