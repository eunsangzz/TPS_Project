using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

public enum CoopMatchPhase : byte { Loading, Fighting, Intermission, GameOver, SkillSelection }

public class CoopMatchController : NetworkBehaviour
{
    public static CoopMatchController Instance { get; private set; }
    public StageManager tuning;
    public Vector3 firstSpawn;
    public Quaternion spawnRotation = Quaternion.identity;
    public readonly NetworkVariable<CoopMatchPhase> Phase = new(CoopMatchPhase.Loading);
    public readonly NetworkVariable<int> Wave = new();
    public readonly NetworkVariable<int> Enemies = new();
    public readonly NetworkVariable<int> Score = new();
    public readonly NetworkVariable<double> SelectionDeadline = new();
    public readonly NetworkVariable<Unity.Collections.FixedString128Bytes> Result = new();
    public readonly List<CoopPlayer> Players = new();
    private readonly HashSet<EnemyHealth> livingEnemies = new();
    public IEnumerable<EnemyHealth> LivingEnemies => livingEnemies;
    private readonly HashSet<ulong> ready = new();
    private double nextWave;
    private double readyDeadline;
    private CoopAssets assets;
    public bool Fighting => IsSpawned && Phase.Value == CoopMatchPhase.Fighting;

    private void Awake() { Instance = this; assets = Resources.Load<CoopAssets>("CoopAssets"); }
    public override void OnNetworkSpawn() { Instance = this; }
    public override void OnNetworkDespawn() { if (Instance == this) Instance = null; }

    public void SpawnPlayers()
    {
        if (!IsServer || Players.Count != 0) return;
        var occupied = new List<Vector3>();
        foreach (ulong id in NetworkManager.ConnectedClientsIds.ToArray())
        {
            if (!TryPlayerSpawn(firstSpawn, occupied, out Vector3 position))
            { EndGame("Player spawn is outside the NavMesh."); return; }
            occupied.Add(position);
            var player = Instantiate(assets.playerPrefab, position, spawnRotation).GetComponent<CoopPlayer>();
            player.NetworkObject.SpawnAsPlayerObject(id);
        }
        readyDeadline = Time.realtimeSinceStartupAsDouble + 30;
    }

    private bool TryPlayerSpawn(Vector3 anchor, List<Vector3> occupied, out Vector3 position)
    {
        position = default;
        for (int attempt = 0; attempt < 49; attempt++)
        {
            Vector3 offset = attempt == 0 ? Vector3.zero : Quaternion.Euler(0, (attempt - 1) * 22.5f, 0) * Vector3.right * (2.5f + (attempt - 1) / 16 * 2);
            if (!NavMesh.SamplePosition(anchor + offset, out NavMeshHit hit, 2, NavMesh.AllAreas)) continue;
            Vector3 candidate = hit.position + Vector3.up * 0.1f;
            if (occupied.Any(other => Vector3.ProjectOnPlane(candidate - other, Vector3.up).sqrMagnitude < 4)) continue;
            if (Physics.CheckCapsule(candidate + Vector3.up * 0.65f, candidate + Vector3.up * 1.5f, 0.55f, ~0, QueryTriggerInteraction.Ignore)) continue;
            var path = new NavMeshPath();
            if (occupied.Count > 0 && (!NavMesh.CalculatePath(hit.position, occupied[0], NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)) continue;
            position = candidate;
            return true;
        }
        return false;
    }

    public void Register(CoopPlayer player) { if (!Players.Contains(player)) Players.Add(player); }
    public void Unregister(CoopPlayer player) { Players.Remove(player); }
    public void MarkReady(ulong id) { if (IsServer) ready.Add(id); }

    private void Update()
    {
        if (!IsServer || !IsSpawned) return;
        if (Phase.Value == CoopMatchPhase.Loading && Players.Count == 2 && ready.Count == 2)
            BeginWave();
        else if (Phase.Value == CoopMatchPhase.Loading && readyDeadline > 0 && Time.realtimeSinceStartupAsDouble > readyDeadline)
        {
            readyDeadline = 0;
            if (CoopSessionController.Instance != null && CoopSessionController.Instance.Dedicated)
                _ = CoopSessionController.Instance.EndSession("Player initialization timed out.");
            else EndGame("Player initialization timed out.");
        }
        else if ((Phase.Value == CoopMatchPhase.Fighting || Phase.Value == CoopMatchPhase.Intermission) && Players.Count > 0 && Players.All(p => p.Health.Value <= 0))
            EndGame("Both players were defeated.");
        else if (Phase.Value == CoopMatchPhase.Intermission && NetworkManager.ServerTime.Time >= nextWave)
            BeginWave();
        else if (Phase.Value == CoopMatchPhase.SkillSelection)
        {
            if (NetworkManager.ServerTime.Time >= SelectionDeadline.Value)
                foreach (var player in Players) if (!player.Skills.Selected.Value) player.Skills.TryChoose(Wave.Value, 0);
            if (Players.Count == 2 && Players.All(p => p.Skills.Selected.Value))
            {
                Phase.Value = CoopMatchPhase.Intermission;
                nextWave = NetworkManager.ServerTime.Time + tuning.CoopStageDelay;
            }
        }
    }

    private void BeginWave()
    {
        if (!IsServer || Players.Count != 2) return;
        Wave.Value++;
        foreach (var player in Players)
        {
            Vector3 respawn = player.transform.position;
            if (player.Health.Value <= 0)
            {
                var survivor = Players.FirstOrDefault(p => p.Health.Value > 0);
                var occupied = Players.Where(p => p != player && p.Health.Value > 0).Select(p => p.transform.position).ToList();
                Vector3 anchor = survivor != null ? survivor.transform.position : firstSpawn;
                if (!TryPlayerSpawn(anchor, occupied, out respawn) && !TryPlayerSpawn(firstSpawn, occupied, out respawn))
                { EndGame("Could not find a safe revive location."); return; }
            }
            player.BeginWave(respawn, tuning.CoopInvulnerability);
        }
        tuning.PrepareCoopStage(Wave.Value, Players[0].transform);
        int count = tuning.EnemyCountForStage(Wave.Value);
        int melee = tuning.MeleeCountForStage(Wave.Value, count);
        var targets = Players.Select(p => p.transform).ToArray();
        for (int i = 0; i < count; i++)
        {
            Vector3 position = default;
            bool found = false;
            for (int attempt = 0; attempt < 20 && !found; attempt++) found = tuning.TryCoopSpawn(targets, out position);
            if (!found) { EndGame("Could not find a safe enemy spawn. Check the map NavMesh."); return; }
            GameObject instance = Instantiate(i < melee ? assets.meleePrefab : assets.rangedPrefab, position, Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0));
            EnemyAI enemy = tuning.ConfigureCoopEnemy(instance);
            EnemyHealth health = enemy.GetComponent<EnemyHealth>();
            health.Died += EnemyDied;
            livingEnemies.Add(health);
            instance.GetComponent<NetworkObject>().Spawn();
        }
        Enemies.Value = livingEnemies.Count;
        Phase.Value = CoopMatchPhase.Fighting;
        Debug.Log($"[Coop] Wave {Wave.Value}: {Enemies.Value} enemies, {Players.Count} players.");
    }

    private void EnemyDied(EnemyHealth enemy)
    {
        enemy.Died -= EnemyDied;
        if (!IsServer || !livingEnemies.Remove(enemy)) return;
        if (Phase.Value != CoopMatchPhase.Fighting) return;
        Score.Value += CoopRules.KillScore;
        Enemies.Value = livingEnemies.Count;
        if (Enemies.Value != 0) return;
        Phase.Value = CoopMatchPhase.SkillSelection;
        SelectionDeadline.Value = NetworkManager.ServerTime.Time + 30;
        foreach (var player in Players) player.Skills.BeginSelection(Wave.Value);
    }

    public void EndGame(string reason)
    {
        if (!IsServer || Phase.Value == CoopMatchPhase.GameOver) return;
        Phase.Value = CoopMatchPhase.GameOver;
        foreach (var player in Players) player.CancelCombatForReward();
        Result.Value = reason;
        foreach (var enemy in FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
        Debug.Log("[Coop] Match ended: " + reason);
    }

    public override void OnDestroy()
    {
        foreach (var health in livingEnemies) if (health != null) health.Died -= EnemyDied;
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }
}
