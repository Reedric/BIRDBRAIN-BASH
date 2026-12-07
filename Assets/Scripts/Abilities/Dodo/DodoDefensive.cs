using System.Collections.Generic;
using UnityEngine;

// Dodo Tower: the two dodos from De-extinction poof in under the dodo and stack up, lifting it high for a moment.
// The tower walks along underneath while the dodo moves, and any dodo in it can reach the ball (the hit counts
// as the player's). Using the ability again while the tower is up hops off early.
public class DodoDefensive : BirdAbility
{
	public Animator animator;

	[Header("Dodo Tower")]
	[SerializeField] private float towerDuration = 6f;
	[Tooltip("How much of each dodo's height the tower gains from it. Below 1 the dodos sink into each other a little, so they look like they're standing on each other.")]
	[SerializeField] private float stackOverlap = 0.85f;
	[Tooltip("How fast the dodo has to be moving for the bottom of the tower to walk.")]
	[SerializeField] private float walkingSpeed = 0.5f;
	[SerializeField] private LayerMask groundLayers = 1 << 6; // The court

	private DodoOffensive dodoOffensive;
	private BallInteract ballInteract;
	private CharacterMovement characterMovement;
	private Rigidbody rb;
	private Collider bodyCollider;

	private readonly List<DodoCompanion> towerDodos = new();
	private readonly List<float> towerDodoHeights = new(); // Height of each tower dodo's root above the ground
	private float groundY;
	private float playerHeight; // Height of the player's root above the ground while on top
	private float towerTimeRemaining;
	private bool restoreGravity;

	private bool TowerActive => towerDodos.Count > 0;

	private void Awake()
	{
		AbilitySlot = AbilitySlot.Defensive;
		_delayCooldownStart = true; // Starts when the tower comes down

		if (animator == null)
			animator = GetComponent<Animator>();

		dodoOffensive = GetComponent<DodoOffensive>();
		ballInteract = GetComponent<BallInteract>();
		characterMovement = GetComponent<CharacterMovement>();
		rb = GetComponent<Rigidbody>();
		bodyCollider = GetComponent<Collider>();
	}

	protected override bool Activate()
	{
		if (TowerActive)
		{
			CollapseTower();
			return true;
		}

		if (!GameManager.PointInProgress() || rb == null)
			return false;

		// Macaw copying this ability has no De-extinction of its own, so borrow the companions from the Dodo on the court
		if (dodoOffensive == null)
			dodoOffensive = FindAnyObjectByType<DodoOffensive>(FindObjectsInactive.Include);

		GameObject firstPrefab = dodoOffensive != null ? dodoOffensive.FirstDodoPrefab : null;
		GameObject secondPrefab = dodoOffensive != null ? dodoOffensive.SecondDodoPrefab : null;
		if (firstPrefab == null || secondPrefab == null)
		{
			Debug.LogWarning("DodoDefensive: the Dodo Tower uses DodoOffensive's two companion prefabs, so assign those first.");
			return false;
		}

		groundY = FindGroundY();
		float stackTop = 0f; // Height of the top of the tower so far
		stackTop = AddTowerDodo(firstPrefab, stackTop);
		stackTop = AddTowerDodo(secondPrefab, stackTop);

		// Put the dodo on top
		float playerRootAboveFeet = bodyCollider != null ? transform.position.y - bodyCollider.bounds.min.y : 0f;
		playerHeight = stackTop + playerRootAboveFeet;
		Vector3 topPosition = new Vector3(transform.position.x, groundY + playerHeight, transform.position.z);
		rb.position = topPosition;
		transform.position = topPosition;
		rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

		// Gravity off so it stays up there. Not grounded, so it can't jump off the top
		restoreGravity = rb.useGravity;
		rb.useGravity = false;
		if (characterMovement != null)
			characterMovement.grounded = false;

		towerTimeRemaining = towerDuration;
		PositionTower();

		if (animator != null)
			animator.SetTriggerSynced("DefensiveAbility");

		AudioManager.PlayBirdSound(BirdType.DODO, SoundType.DEFENSIVE, 1.0f);

		return true;
	}

	// Poofs in a tower dodo standing on stackTop, and returns the new top of the tower
	private float AddTowerDodo(GameObject prefab, float stackTop)
	{
		Vector3 spawnPosition = new Vector3(transform.position.x, groundY + stackTop, transform.position.z);
		GameObject dodo = NetworkFx.Instantiate(prefab, spawnPosition, transform.rotation);

		// Measure it before InitializeAsTowerPiece turns its colliders off (a disabled collider has no bounds)
		float rootAboveFeet = 0f;
		float height = 1.5f;
		Collider dodoCollider = dodo.GetComponent<Collider>();
		if (dodoCollider == null)
			dodoCollider = dodo.GetComponentInChildren<Collider>();
		if (dodoCollider != null)
		{
			Physics.SyncTransforms();
			rootAboveFeet = dodo.transform.position.y - dodoCollider.bounds.min.y;
			height = dodoCollider.bounds.size.y;
		}

		DodoCompanion companion = dodo.GetComponent<DodoCompanion>();
		if (companion == null)
			companion = dodo.AddComponent<DodoCompanion>();
		companion.InitializeAsTowerPiece();

		towerDodos.Add(companion);
		towerDodoHeights.Add(stackTop + rootAboveFeet);

		// Every dodo in the tower can hit the ball
		if (ballInteract != null)
		{
			Transform dodoContactPoint = dodo.transform.Find("ContactPoint");
			ballInteract.extraContactPoints.Add(dodoContactPoint != null ? dodoContactPoint : dodo.transform);
		}

		PlayVfx(dodoOffensive.SpawnVfxPrefab, dodo.transform.position);
		return stackTop + height * stackOverlap;
	}

	private float FindGroundY()
	{
		Vector3 rayStart = transform.position + Vector3.up * 0.5f;
		if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 50f, groundLayers, QueryTriggerInteraction.Ignore))
			return hit.point.y;

		// No court underneath: build up from wherever the dodo's feet are
		return bodyCollider != null ? bodyCollider.bounds.min.y : transform.position.y;
	}

	private void FixedUpdate()
	{
		if (!TowerActive)
			return;

		towerTimeRemaining -= Time.fixedDeltaTime;
		if (towerTimeRemaining <= 0f || !GameManager.PointInProgress())
		{
			CollapseTower();
			return;
		}

		// Keep the dodo standing on top. It can still move around, and the tower follows
		Vector3 position = rb.position;
		position.y = groundY + playerHeight;
		rb.position = position;
		rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
	}

	private void LateUpdate()
	{
		if (TowerActive)
			PositionTower();
	}

	// Lines the tower dodos up under the player
	private void PositionTower()
	{
		for (int i = 0; i < towerDodos.Count; i++)
		{
			if (towerDodos[i] == null)
				continue;

			Vector3 position = new Vector3(transform.position.x, groundY + towerDodoHeights[i], transform.position.z);
			towerDodos[i].transform.SetPositionAndRotation(position, transform.rotation);
		}

		// Only the bottom dodo's feet are on the ground
		if (towerDodos[0] != null)
		{
			Vector2 planarVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z);
			towerDodos[0].SetWalking(planarVelocity.magnitude > walkingSpeed);
		}
	}

	private void CollapseTower()
	{
		if (!TowerActive)
			return;

		ClearTower();

		// Hop down
		if (rb != null)
			rb.useGravity = restoreGravity;

		BeginCooldown();
		if (HUDManager.Instance != null && ballInteract != null)
			HUDManager.Instance.TriggerDefensiveCooldown(ballInteract.playerID, _cooldownTime);
	}

	private void ClearTower()
	{
		foreach (DodoCompanion dodo in towerDodos)
		{
			if (dodo == null)
				continue;

			if (dodoOffensive != null)
				PlayVfx(dodoOffensive.DespawnVfxPrefab, dodo.transform.position);
			Destroy(dodo.gameObject);
		}

		towerDodos.Clear();
		towerDodoHeights.Clear();
		if (ballInteract != null)
			ballInteract.extraContactPoints.Clear();
	}

	private void PlayVfx(GameObject vfxPrefab, Vector3 position)
	{
		if (vfxPrefab == null)
			return;

		GameObject vfx = NetworkFx.Instantiate(vfxPrefab, position, Quaternion.identity);
		Destroy(vfx, 5f);
	}

	// e.g. Phoenix turning the dodo into a chicken while it's on the tower. FixedUpdate stops with it,
	// so the tower would otherwise stay up for good.
	private void OnDisable()
	{
		if (TowerActive && gameObject.scene.isLoaded)
			CollapseTower();
	}

	private void OnDestroy()
	{
		if (TowerActive && gameObject.scene.isLoaded)
			ClearTower();
	}
}
