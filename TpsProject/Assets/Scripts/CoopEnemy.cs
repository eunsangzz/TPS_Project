using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-100)]
public class CoopEnemy : NetworkBehaviour
{
    public readonly NetworkVariable<float> Health = new(100);
    public readonly NetworkVariable<float> MaxHealth = new(100);
    private EnemyAI ai;
    private EnemyHealth health;
    private EnemyCombat combat;
    private EnemyPerception perception;
    private NavMeshAgent agent;
    private float nextTargetScan;
    public CapsuleCollider HitCapsule { get; private set; }
    public CoopCapsuleHistory HitHistory { get; } = new();

    private void Awake()
    {
        ai = GetComponent<EnemyAI>();
        health = GetComponent<EnemyHealth>();
        combat = GetComponent<EnemyCombat>();
        perception = GetComponent<EnemyPerception>();
        agent = GetComponent<NavMeshAgent>();
        health.DespawnExternally = true;
        HitCapsule = GetComponent<CapsuleCollider>();
        // A known render timestamp is required for rewind; remove the additional, variable lerp pass.
        var networkTransform = GetComponent<Unity.Netcode.Components.NetworkTransform>();
        networkTransform.PositionInterpolationType = Unity.Netcode.Components.NetworkTransform.InterpolationTypes.LegacyLerp;
        networkTransform.PositionLerpSmoothing = false;
        // Scene/prefab components are serialized disabled; only the server simulates.
    }

    public override void OnNetworkSpawn()
    {
        HitHistory.Clear();
        ai.enabled = health.enabled = combat.enabled = IsServer;
        agent.enabled = IsServer;
        GetComponent<EnemyTactics>().enabled = IsServer;
        if (IsServer)
        {
            Health.Value = health.currentHealth;
            MaxHealth.Value = health.maxHealth;
            health.Died += OnDied;
            combat.ShotVisual += OnShot;
        }
        else
        {
            health.currentHealth = Health.Value;
            health.maxHealth = MaxHealth.Value;
            var bar = gameObject.AddComponent<EnemyHealthBar>();
            bar.Initialize(health);
        }
    }

    private void FixedUpdate()
    {
        if (IsSpawned && IsServer && !health.IsDead) HitHistory.Record(HitCapsule, NetworkManager.ServerTime.Time);
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (!IsServer) { health.currentHealth = Health.Value; health.maxHealth = MaxHealth.Value; return; }
        Health.Value = health.currentHealth;
        var match = CoopMatchController.Instance;
        if (health.IsDead || match == null || !match.Fighting) return;
        if (Time.time < nextTargetScan) return;
        nextTargetScan = Time.time + 0.2f;
        Transform chosen = null;
        float nearest = float.PositiveInfinity;
        foreach (var player in match.Players)
        {
            if (player.Health.Value <= 0) continue;
            perception.player = player.transform;
            float distance = (player.transform.position - transform.position).sqrMagnitude;
            if (distance < nearest && perception.CanSeePlayer(ai.enemyType == EnemyType.Ranged))
            { chosen = player.transform; nearest = distance; }
        }
        if (chosen == null && ai.player != null && ai.player.TryGetComponent<CoopPlayer>(out var current) && current.Health.Value > 0)
            chosen = ai.player; // Keep the existing investigation/chase memory.
        if (chosen == null)
        {
            nearest = float.PositiveInfinity;
            foreach (var player in match.Players)
            {
                float distance = (player.transform.position - transform.position).sqrMagnitude;
                if (player.Health.Value > 0 && distance < nearest) { chosen = player.transform; nearest = distance; }
            }
        }
        ai.SetCoopTarget(chosen);
        perception.player = chosen;
    }

    public void StopCombat()
    {
        ai.enabled = false;
        combat.CancelPendingAttack();
        combat.enabled = false;
        if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
    }

    private void OnDied(EnemyHealth value)
    {
        Health.Value = 0;
        StartCoroutine(DespawnAfterDeath());
    }

    private IEnumerator DespawnAfterDeath()
    {
        yield return new WaitForSeconds(health.destroyDelay);
        if (IsSpawned && IsServer) NetworkObject.Despawn();
    }

    private void OnShot(Vector3 origin, Vector3 end) => ShotRpc(origin, end);

    [Rpc(SendTo.NotServer)]
    private void ShotRpc(Vector3 origin, Vector3 end)
    {
        WeaponVFX vfx = GetComponentInChildren<WeaponVFX>();
        if (vfx == null) vfx = gameObject.AddComponent<WeaponVFX>();
        vfx.PlayMuzzleFlash();
        vfx.PlayTracer(origin, end, combat.tracerColor);
        if (combat.rangedFireClip != null) AudioSource.PlayClipAtPoint(combat.rangedFireClip, origin, combat.rangedFireVolume);
    }

    public override void OnNetworkDespawn()
    {
        HitHistory.Clear();
        if (health != null) health.Died -= OnDied;
        if (combat != null) combat.ShotVisual -= OnShot;
    }
}
