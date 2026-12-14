using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

public enum CoopMatchPhase : byte { Loading, Fighting, Intermission, GameOver, SkillSelection, BossArrival }

public class CoopMatchController : NetworkBehaviour
{
    public static CoopMatchController Instance { get; private set; }
    public StageManager tuning;
    public Vector3 firstSpawn;
    public Quaternion spawnRotation = Quaternion.identity;
    public readonly NetworkVariable<CoopMatchPhase> Phase = new(CoopMatchPhase.Loading);
    public readonly NetworkVariable<RunMode> Mode = new();
    public readonly NetworkVariable<Vector3> Objective = new();
    public readonly NetworkVariable<int> ObjectiveProgress = new();
    public readonly NetworkVariable<double> MissionDeadline = new();
    private EnemyHealth boss;
    private double runStart, nextSpawn;
    private int nextRole;
    private EncounterRole[] roster;
    private float interval, held;
    private Transform[] targets;
    private bool bossDefeated, courtLoaded, defeatShown;
    public readonly NetworkVariable<int> Wave = new();
    public readonly NetworkVariable<int> Enemies = new();
    public readonly NetworkVariable<int> Score = new();
    public readonly NetworkVariable<double> SelectionDeadline = new();
    public readonly NetworkVariable<Unity.Collections.FixedString128Bytes> Result = new();
    public readonly List<CoopPlayer> Players = new();
    private readonly HashSet<EnemyHealth> livingEnemies = new();
    public IEnumerable<EnemyHealth> LivingEnemies => livingEnemies;
    private readonly HashSet<ulong> ready = new();
    public readonly NetworkVariable<double> NextWave = new();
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
        if (!IsSpawned) return;
        if (IsClient && Mode.Value == RunMode.Mission && !TryGetComponent<MissionDisplay>(out _))
            gameObject.AddComponent<MissionDisplay>();
        if (IsClient && !courtLoaded && WardenArena.IsFinale(Mode.Value, Wave.Value))
        {
            courtLoaded = true;
            if (!tuning.PrepareArena())
            {
                _ = CoopSessionController.Instance.EndSession("Could not load chapel court.");
                return;
            }
            if (Phase.Value == CoopMatchPhase.BossArrival)
                WardenArrival.Play(tuning.Arena, NextWave.Value, this);
        }
        // Victory and score are already authoritative. Only presentation waits for the outro.
        if (IsClient && courtLoaded && !defeatShown && Phase.Value == CoopMatchPhase.GameOver &&
            NextWave.Value > NetworkManager.ServerTime.Time && Result.Value.ToString().StartsWith("CHALLENGE CLEAR"))
        {
            defeatShown = true;
            WardenArrival.PlayDefeat(tuning.Arena, NextWave.Value, this);
        }
        if (!IsServer) return;
        if (Phase.Value == CoopMatchPhase.BossArrival && NetworkManager.ServerTime.Time >= NextWave.Value)
            Phase.Value = CoopMatchPhase.Fighting;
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
        else if (Fighting && bossDefeated)
            Victory("CHALLENGE CLEAR");
        else if (Fighting)
        {
            SpawnDue();
            if (Fighting && Mode.Value == RunMode.Mission) AdvanceMission();
        }
        else if (Phase.Value == CoopMatchPhase.Intermission && NetworkManager.ServerTime.Time >= NextWave.Value)
            BeginWave();
        else if (Phase.Value == CoopMatchPhase.SkillSelection)
        {
            if (NetworkManager.ServerTime.Time >= SelectionDeadline.Value)
                foreach (var player in Players) if (!player.Skills.Selected.Value) player.Skills.TryChoose(Wave.Value, 0);
            if (Players.Count == 2 && Players.All(p => p.Skills.Selected.Value))
            {
                Phase.Value = CoopMatchPhase.Intermission;
                NextWave.Value = NetworkManager.ServerTime.Time + tuning.CoopStageDelay;
            }
        }
    }

    private void BeginWave()
    {
        if (!IsServer || Players.Count != 2) return;
        Wave.Value++;
        bool arrival = WardenArena.IsFinale(Mode.Value, Wave.Value);
        if (arrival && !tuning.PrepareArena()) { EndGame("Could not load chapel court."); return; }
        float intro = arrival ? WardenArena.IntroSeconds : 0;
        foreach (var player in Players)
        {
            Vector3 respawn = player.transform.position;
            if (arrival) respawn = WardenArena.PlayerSpawn(player == Players[0] ? -1 : 1);
            else if (player.Health.Value <= 0)
            {
                var survivor = Players.FirstOrDefault(p => p.Health.Value > 0);
                var occupied = Players.Where(p => p != player && p.Health.Value > 0).Select(p => p.transform.position).ToList();
                Vector3 anchor = survivor != null ? survivor.transform.position : firstSpawn;
                if (!TryPlayerSpawn(anchor, occupied, out respawn) && !TryPlayerSpawn(firstSpawn, occupied, out respawn))
                { EndGame("Could not find a safe revive location."); return; }
            }
            player.BeginWave(respawn, tuning.CoopInvulnerability + intro, arrival);
        }
        tuning.PrepareCoopStage(Wave.Value, Players[0].transform);
        if (Wave.Value == 1) runStart = NetworkManager.ServerTime.Time;
        if (Mode.Value != RunMode.Survival && (tuning.Catalog == null || tuning.Catalog.Validate() != null))
        { EndGame("Invalid encounter catalog."); return; }
        var wave = tuning.WaveFor(Mode.Value, Wave.Value);
        roster = wave.Roster(true);
        targets = Players.Select(p => p.transform).ToArray();
        interval = wave.spawnInterval;
        nextRole = 0;
        nextSpawn = NetworkManager.ServerTime.Time;
        if (arrival) NextWave.Value = nextSpawn + intro;
        Phase.Value = arrival ? CoopMatchPhase.BossArrival : CoopMatchPhase.Fighting;
        if (Mode.Value == RunMode.Mission)
        {
            Objective.Value = MissionRules.Position(targets[0].position, Wave.Value);
            MissionDeadline.Value = NetworkManager.ServerTime.Time + MissionRules.Timeout;
            ObjectiveProgress.Value = 0;
            held = 0;
        }
        SpawnDue();
        Debug.Log($"[Coop] {Mode.Value} wave {Wave.Value}: {Enemies.Value} enemies, {Players.Count} players.");
    }

    private void SpawnDue()
    {
        while (nextRole < roster.Length && NetworkManager.ServerTime.Time >= nextSpawn)
        {
            if (!SpawnEnemy(roster[nextRole])) { EndGame("Could not find a safe enemy spawn."); return; }
            nextRole++;
            nextSpawn = NetworkManager.ServerTime.Time + interval;
        }
        Enemies.Value = livingEnemies.Count + roster.Length - nextRole;
    }

    private bool SpawnEnemy(EncounterRole role)
    {
        if (role == EncounterRole.Boss && Phase.Value == CoopMatchPhase.BossArrival)
            return SpawnEnemyAt(role, WardenArena.BossSpawn, WardenArena.BossFacing);
        Vector3 position = default;
        bool found = false;
        for (int attempt = 0; attempt < 20 && !found; attempt++) found = tuning.TryCoopSpawn(targets, out position);
        if (!found) return false;
        return SpawnEnemyAt(role, position, Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0));
    }

    private bool SpawnEnemyAt(EncounterRole role, Vector3 position, Quaternion facing)
    {
        bool survival = Mode.Value == RunMode.Survival;
        var prefab = survival ? (role == EncounterRole.Melee ? assets.meleePrefab : assets.rangedPrefab) :
            tuning.Catalog.Get(role).coopPrefab;
        GameObject instance = Instantiate(prefab, position, facing);
        var ai = survival ? tuning.ConfigureCoopEnemy(instance) : tuning.ConfigureRole(instance, role, true, Summon);
        var health = ai.GetComponent<EnemyHealth>();
        if (role == EncounterRole.Boss)
        {
            boss = health;
            if (Phase.Value == CoopMatchPhase.BossArrival) ai.Special.BeginArrival(NextWave.Value);
        }
        tuning.TrackNetworkEnemy(health);
        health.Died += EnemyDied;
        livingEnemies.Add(health);
        instance.GetComponent<NetworkObject>().Spawn();
        return true;
    }

    private void Summon(EncounterRole role)
    {
        if (!Fighting || !tuning.TryReinforcement(boss, targets, role, out var position, out var facing)) return;
        SpawnEnemyAt(role, position, facing);
        Enemies.Value = livingEnemies.Count;
    }

    private void Victory(string title)
    {
        if (bossDefeated) NextWave.Value = NetworkManager.ServerTime.Time + WardenArena.DefeatSeconds;
        int seconds = (int)(NetworkManager.ServerTime.Time - runStart);
        EndGame($"{title}   {seconds / 60:00}:{seconds % 60:00}   KILLS {Score.Value / CoopRules.KillScore}");
        foreach (var health in livingEnemies)
        {
            health.Died -= EnemyDied;
            var net = health.GetComponent<NetworkObject>();
            if (net.IsSpawned) net.Despawn();
        }
        livingEnemies.Clear();
        Enemies.Value = 0;
    }

    private void AdvanceMission()
    {
        if (NetworkManager.ServerTime.Time > MissionDeadline.Value) { EndGame("Mission timed out."); return; }
        bool any = false, all = true;
        foreach (var player in Players)
        {
            if (player.Health.Value <= 0) continue;
            bool inside = MissionRules.InRange(player.transform.position, Objective.Value);
            any |= inside;
            all &= inside;
        }
        bool complete = MissionRules.Advance(Wave.Value, any, all, Enemies.Value == 0, Time.deltaTime, ref held);
        ObjectiveProgress.Value = MissionRules.Percent(Wave.Value, held);
        if (!complete) return;
        if (Wave.Value == MissionRules.LastStage) Victory("EXTRACTED");
        else BeginRewards();
    }

    private void EnemyDied(EnemyHealth enemy)
    {
        enemy.Died -= EnemyDied;
        if (!IsServer || !livingEnemies.Remove(enemy)) return;
        if (Phase.Value != CoopMatchPhase.Fighting) return;
        Score.Value += CoopRules.KillScore;
        Enemies.Value = livingEnemies.Count + roster.Length - nextRole;
        if (Mode.Value == RunMode.Challenge && enemy == boss)
        {
            bossDefeated = true;
            foreach (var add in livingEnemies) add.GetComponent<CoopEnemy>().StopCombat();
        }
        if (bossDefeated) return;
        if (Enemies.Value != 0 || Mode.Value == RunMode.Mission) return;
        BeginRewards();
    }

    private void BeginRewards()
    {
        if (!Players.Any(p => p.Health.Value > 0))
        {
            EndGame("Both players were defeated.");
            return;
        }
        Phase.Value = CoopMatchPhase.SkillSelection;
        SelectionDeadline.Value = NetworkManager.ServerTime.Time + 30;
        var reward = Mode.Value == RunMode.Challenge ? tuning.WaveFor(Mode.Value, Wave.Value) : null;
        foreach (var player in Players)
        {
            if (reward != null) player.Heal(reward.ClearHeal(player.MaxHealth.Value));
            player.Skills.BeginSelection(Wave.Value);
        }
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
