using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class StageManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private EnemyAI[] enemyPrefabs;
    [SerializeField] private GameObject[] enemyPrefabObjects;
    [SerializeField] private Transform player;
    [SerializeField] private StageStatusUI statusUI;
    [SerializeField] private PatrolArea[] patrolAreas;

    [Header("Stage")]
    [SerializeField] private int firstStageEnemyCount = 3;
    [SerializeField, Range(1, 2)] private int enemiesAddedPerStage = 2;
    [SerializeField, Min(1)] private int enemyCountGrowthEndStage = 8;
    [SerializeField] private float nextStageDelay = 3f;
    [SerializeField, Min(0f)] private float stageStartInvulnerabilityDuration = 3f;
    [SerializeField] private bool startOnAwake = true;

    [Header("Stage Difficulty")]
    [SerializeField, Min(0f)] private float baseMeleeDamage = 10f;
    [SerializeField, Min(0f)] private float baseRangedDamage = 12f;
    [SerializeField, Min(0.01f)] private float baseRangedAttackRate = 0.6f;
    [SerializeField, Min(1f)] private float meleeDamageBoost = 1.5f;
    [SerializeField, Min(1f)] private float meleeMoveSpeedBoost = 1.25f;
    [SerializeField, Min(1f)] private float rangedDamageBoost = 1.5f;
    [SerializeField, Min(1f)] private float rangedFireRateBoost = 1.5f;

    [Header("Spawn")]
    [Tooltip("Spawn across the baked NavMesh. Disable to use the manual bounds and center/edge limits.")]
    [SerializeField] private bool useEntireNavMesh = true;
    [SerializeField] private Vector3 spawnBoundsCenter = new Vector3(550f, 25f, 500f);
    [SerializeField] private Vector3 spawnBoundsSize = new Vector3(900f, 80f, 900f);
    [SerializeField] private float spawnAreaEdgeInset = 0.22f;
    [SerializeField] private float spawnCenterBias = 0.65f;
    [SerializeField] private float minDistanceFromPlayer = 25f;
    [SerializeField] private float navMeshSampleRadius = 8f;
    [SerializeField] private int spawnAttemptsPerEnemy = 80;

    [Header("Enemy Senses")]
    [SerializeField] private float mapWideDetectDistance = 1200f;
    [SerializeField, Range(10f, 360f)] private float meleeHorizontalVisionAngle = 240f;
    [SerializeField] private float rangedVisionDistance = 2400f;
    [SerializeField] private float rangedHorizontalVisionAngle = 30f;
    [SerializeField] private float rangedVerticalVisionUp = 70f;
    [SerializeField] private float rangedVerticalVisionDown = 70f;
    [SerializeField] private bool ignoreLineOfSight = false;

    [Header("Enemy Footsteps")]
    [SerializeField] private AudioClip enemyFootstepClip;
    [SerializeField, Range(0f, 1f)] private float enemyFootstepVolume = 0.35f;

    private readonly List<EnemyHealth> aliveEnemies = new List<EnemyHealth>();
    private int currentStage;
    private bool startingNextStage;
    private bool warnedMissingEnemyPrefabs;
    private NavMeshTriangulation spawnMesh;
    private readonly List<int> spawnTriangles = new List<int>();
    private readonly List<float> spawnTriangleAreas = new List<float>();
    private NavMeshPath spawnPath;
    private float totalSpawnArea;
    private SkillSelectionUI skillSelection;
    private EnemySpawnCatalog catalog;
    private EnemyHealth boss;
    private int pendingSpawns;
    private float startedAt;
    private bool finished;
    public bool Finished => finished;
    public bool AllCleared => aliveEnemies.Count == 0 && pendingSpawns == 0;
    public RunMode Mode { get; private set; }
    public IReadOnlyList<EnemyHealth> Living => aliveEnemies;
    public EnemySpawnCatalog Catalog => catalog != null ? catalog : catalog = EnemySpawnCatalog.Load();

    public WaveDefinition WaveFor(RunMode mode, int stage)
    {
        if (mode == RunMode.Challenge) return Catalog.challenge.waves[stage - 1];
        if (mode == RunMode.Mission) return MissionRules.Wave(stage);
        int total = EnemyCountForStage(stage);
        int melee = MeleeCountForStage(stage, total);
        return new WaveDefinition { melee = melee, ranged = total - melee };
    }

    public EnemyAI ConfigureRole(GameObject instance, EncounterRole role, bool coop, System.Action<EncounterRole> summon)
    {
        var definition = Catalog.Get(role);
        var ai = EnsureSpawnedEnemyComponents(instance, definition.Type);
        ConfigureEnemy(ai);
        var health = ai.GetComponent<EnemyHealth>();
        health.currentHealth = health.maxHealth = definition.health * (coop ? Catalog.challenge.coopHealthScale : 1f);
        health.regenPerSecond = 0;
        ai.meleeMoveSpeed = ai.rangedMoveSpeed = definition.speed;
        ai.GetComponent<NavMeshAgent>().speed = definition.speed;
        var combat = ai.GetComponent<EnemyCombat>();
        combat.meleeDamage = combat.rangedDamage = definition.damage;
        if (role != EncounterRole.Melee && role != EncounterRole.Ranged)
            SpecialEnemy.Configure(ai, role, summon);
        return ai;
    }

    public void TrackNetworkEnemy(EnemyHealth health)
    {
        aliveEnemies.Add(health);
        health.Died += ForgetNetworkEnemy;
    }

    private void ForgetNetworkEnemy(EnemyHealth health)
    {
        health.Died -= ForgetNetworkEnemy;
        aliveEnemies.Remove(health);
    }

    public int CurrentStage => currentStage;
    public float CoopStageDelay => nextStageDelay;
    public float CoopInvulnerability => stageStartInvulnerabilityDuration;

    // Reuse the solo tuning and NavMesh sampler without starting the solo run/UI.
    internal GameObject Arena => arena;
    private GameObject arena;

    internal bool PrepareArena()
    {
        if (arena == null) arena = WardenArena.Create();
        return arena != null;
    }

    public void PrepareCoopStage(int stage, Transform anchor)
    {
        currentStage = stage;
        player = anchor;
        if (arena == null) RebuildSpawnMesh();
    }

    public bool TryCoopSpawn(Transform[] players, out Vector3 position)
    {
        if (!TryFindSpawnPosition(out position)) return false;
        foreach (Transform target in players)
            if (target != null && HorizontalDistanceSquared(position, target.position) < minDistanceFromPlayer * minDistanceFromPlayer)
                return false;
        return true;
    }

    public EnemyAI ConfigureCoopEnemy(GameObject instance)
    {
        EnemyAI enemy = EnsureSpawnedEnemyComponents(instance, InferEnemyType(instance));
        ConfigureEnemy(enemy);
        return enemy;
    }
    public bool IsChoosingSkill => skillSelection != null && skillSelection.IsOpen;

#if UNITY_EDITOR
    private GameObject[] editorFallbackEnemyPrefabObjects;
#endif

    private void Awake()
    {
        if (player == null)
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject != null) player = playerObject.transform;
        }

        if (statusUI == null) statusUI = FindFirstObjectByType<StageStatusUI>();
        if (patrolAreas == null || patrolAreas.Length == 0) patrolAreas = FindObjectsByType<PatrolArea>(FindObjectsSortMode.None);

        EnsureSightIndicatorUI();
    }

    private void Start()
    {
        if (startOnAwake)
        {
            Mode = RunSelection.Selected;
            if (Mode != RunMode.Survival && (Catalog == null || Catalog.Validate() != null))
            {
                Debug.LogError(Catalog == null ? "Missing encounter catalog." : Catalog.Validate());
                return;
            }
            startedAt = Time.time;
            if (Application.isEditor && Mode == RunMode.Challenge) currentStage = Mathf.Clamp(RunSelection.PreviewWave, 1, 5) - 1;
            if (Mode == RunMode.Mission) gameObject.AddComponent<SoloMission>().Initialize(this, player);
            BeginNextStage();
        }
    }

    private void BeginNextStage()
    {
        startingNextStage = false;
        currentStage++;

        ThirdPersonShooter shooter = player != null ? player.GetComponent<ThirdPersonShooter>() : null;
        if (shooter != null) shooter.ResetAmmoForStage();
        PlayerMelee melee = player != null ? player.GetComponent<PlayerMelee>() : null;
        if (melee != null) melee.CancelAttack();
        PlayerHealth playerHealth = player != null ? player.GetComponent<PlayerHealth>() : null;
        bool arrival = WardenArena.IsFinale(Mode, currentStage);
        if (arrival)
        {
            if (!PrepareArena()) { Finish(false, "Could not load chapel court."); return; }
            player.GetComponent<ThirdPersonMotor>().EnterCourt();
            WardenArrival.Play(arena, Time.timeAsDouble + WardenArena.IntroSeconds);
        }
        if (playerHealth != null) playerHealth.GrantInvulnerability(stageStartInvulnerabilityDuration +
            (arrival ? WardenArena.IntroSeconds : 0));

        if (Mode == RunMode.Survival)
            SpawnStage(Debug.isDebugBuild && RunSelection.StressCount > 0 ? RunSelection.StressCount : EnemyCountForStage(currentStage));
        else
            StartCoroutine(SpawnEncounter(WaveFor(Mode, currentStage)));
        if (Debug.isDebugBuild && RunSelection.Invincible && playerHealth != null) playerHealth.GrantInvulnerability(3600);
        if (Mode == RunMode.Mission) GetComponent<SoloMission>().Begin(currentStage);
        RefreshUI();
    }

    private IEnumerator SpawnEncounter(WaveDefinition wave)
    {
        if (arena == null) RebuildSpawnMesh();
        var roles = wave.Roster(false);
        pendingSpawns = roles.Length;
        foreach (var role in roles)
        {
            if (!SpawnRole(role)) { Finish(false, "No safe spawn location"); yield break; }
            pendingSpawns--;
            RefreshUI();
            if (pendingSpawns > 0 && wave.spawnInterval > 0) yield return new WaitForSeconds(wave.spawnInterval);
            if (finished) yield break;
        }
    }

    public bool SpawnRole(EncounterRole role)
    {
        if (finished || !startOnAwake) return false;
        if (role == EncounterRole.Boss && arena != null)
            return SpawnRoleAt(role, WardenArena.BossSpawn, WardenArena.BossFacing);
        if (!TryFindSpawnPosition(out var position)) return false;
        return SpawnRoleAt(role, position, Quaternion.Euler(0, Random.Range(0, 360), 0));
    }

    private bool SpawnRoleAt(EncounterRole role, Vector3 position, Quaternion facing)
    {
        var instance = Instantiate(Catalog.Get(role).soloPrefab, position, facing);
        var ai = ConfigureRole(instance, role, false, Summon);
        var health = ai.GetComponent<EnemyHealth>();
        if (role == EncounterRole.Boss)
        {
            boss = health;
            if (arena != null) ai.Special.BeginArrival(Time.timeAsDouble + WardenArena.IntroSeconds);
        }
        aliveEnemies.Add(health);
        health.Died += HandleEnemyDied;
        return true;
    }

    private void Summon(EncounterRole role)
    {
        if (finished || !TryReinforcement(boss, null, role, out var position, out var facing)) return;
        SpawnRoleAt(role, position, facing);
        RefreshUI();
    }

    // Solo and the co-op server share placement and the one-per-role limit.
    public bool TryReinforcement(EnemyHealth leader, Transform[] teammates, EncounterRole role,
        out Vector3 position, out Quaternion facing)
    {
        position = default;
        facing = Quaternion.identity;
        if (leader == null || leader.IsDead || player == null) return false;
        foreach (var enemy in aliveEnemies)
            if (enemy != null && !enemy.IsDead && enemy.TryGetComponent<SpecialEnemy>(out var special) && special.Role == role)
                return false;

        var center = leader.transform.position;
        if (!NavMesh.SamplePosition(center, out var origin, 2f, NavMesh.AllAreas)) return false;
        var path = new NavMeshPath();
        Transform target = leader.GetComponent<EnemyAI>().player;
        if (target == null) target = player;
        Vector3 forward = Vector3.ProjectOnPlane(center - target.position, Vector3.up).normalized;
        if (forward == Vector3.zero) forward = -leader.transform.forward;
        float best = float.NegativeInfinity;
        for (int i = 0; i < 32; i++)
        {
            Vector3 direction = Quaternion.Euler(0, 25f + i * 137.5f, 0) * forward;
            float radius = 9f + i % 4;
            if (!NavMesh.SamplePosition(center + direction * radius, out var hit, 1.5f, NavMesh.AllAreas)) continue;
            Vector3 point = hit.position;
            if (HorizontalDistanceSquared(point, player.position) < 64f) continue;
            bool crowded = false;
            if (teammates != null)
                foreach (var other in teammates)
                    if (other != null && HorizontalDistanceSquared(point, other.position) < 64f) crowded = true;
            foreach (var enemy in aliveEnemies)
                if (enemy != null && !enemy.IsDead && HorizontalDistanceSquared(point, enemy.transform.position) < 9f)
                    crowded = true;
            if (crowded || !NavMesh.CalculatePath(origin.position, point, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete) continue;
            Vector3 towardSpawn = Vector3.ProjectOnPlane(point - target.position, Vector3.up).normalized;
            // Favor visible flanks on the boss side so the player can see the new threat.
            bool visible = !Physics.Linecast(point + Vector3.up, target.position + Vector3.up, out var obstruction,
                ~0, QueryTriggerInteraction.Ignore) || obstruction.transform.IsChildOf(target);
            float score = Vector3.Dot(forward, towardSpawn) + (visible ? 1f : 0f);
            if (score <= best) continue;
            best = score;
            position = point;
            facing = Quaternion.LookRotation(-towardSpawn);
            if (score >= 1.75f) break;
        }
        return !float.IsNegativeInfinity(best);
    }

    private void Finish(bool victory, string reason)
    {
        if (finished) return;
        finished = true;
        startingNextStage = true;
        foreach (var enemy in aliveEnemies)
            if (enemy != null) { enemy.Died -= HandleEnemyDied; enemy.gameObject.SetActive(false); Destroy(enemy.gameObject); }
        aliveEnemies.Clear();
        StartCoroutine(ShowResult(victory, reason));
    }

    private IEnumerator ShowResult(bool victory, string reason)
    {
        // Let the damage and score callbacks finish, including a simultaneous player death.
        yield return null;
        if (player == null || player.GetComponent<PlayerHealth>().IsDead) yield break;
        float elapsed = Time.time - startedAt;
        if (victory && arena != null && WardenCourtEffects.Current != null)
        {
            player.GetComponent<PlayerHealth>().GrantInvulnerability(WardenArena.DefeatSeconds);
            WardenArrival.PlayDefeat(arena, Time.timeAsDouble + WardenArena.DefeatSeconds);
            while (WardenArrival.Playing) yield return null;
        }
        var hud = FindAnyObjectByType<PlayerHUD>();
        if (hud != null) hud.EndEncounter(victory, reason, elapsed);
    }

    public void MissionComplete(bool success)
    {
        if (finished || Mode != RunMode.Mission) return;
        if (!success || currentStage == MissionRules.LastStage)
            Finish(success, success ? "EXTRACTED" : "TIME EXPIRED");
        else if (!startingNextStage && pendingSpawns == 0 && aliveEnemies.Count == 0)
            StartCoroutine(StartNextStageAfterDelay());
    }

    private void SpawnStage(int enemyCount)
    {
        RebuildSpawnMesh();
        int meleeCount = MeleeCountForStage(currentStage, enemyCount);
        var spawnTypes = new EnemyType[enemyCount];
        for (int i = 0; i < enemyCount; i++) spawnTypes[i] = i < meleeCount ? EnemyType.Melee : EnemyType.Ranged;
        for (int i = enemyCount - 1; i > 0; i--)
        {
            int other = Random.Range(0, i + 1);
            (spawnTypes[i], spawnTypes[other]) = (spawnTypes[other], spawnTypes[i]);
        }
        for (int i = 0; i < enemyCount; i++)
        {
            GameObject prefabObject = PickEnemyPrefabObject(spawnTypes[i]);
            if (prefabObject == null)
            {
                WarnMissingEnemyPrefabs();
                continue;
            }

            if (!TryFindSpawnPosition(out Vector3 position))
            {
                Debug.LogWarning("[StageManager] No valid spawn position. Check baked NavMesh coverage, player connectivity, and Min Distance From Player. No forward fallback was used.", this);
                continue;
            }
            Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            GameObject enemyObject = Instantiate(prefabObject, position, rotation);
            EnemyAI enemy = EnsureSpawnedEnemyComponents(enemyObject, InferEnemyType(prefabObject));
            enemy.name = $"{prefabObject.name}_Stage{currentStage}_{i + 1}";
            ConfigureEnemy(enemy);

            EnemyHealth health = enemy.GetComponent<EnemyHealth>();
            if (health != null)
            {
                health.Died += HandleEnemyDied;
                aliveEnemies.Add(health);
            }
        }
    }

    // Fixed quotas prevent random rolls from reversing the intended majority.
    public int EnemyCountForStage(int stage)
    {
        int cappedStage = Mathf.Clamp(stage, 1, enemyCountGrowthEndStage);
        int completedStages = cappedStage - 1;
        int maxIncrease = Mathf.Clamp(enemiesAddedPerStage, 1, 2);
        int addedEnemies = completedStages;

        // With a maximum increase of two, alternate +2 and +1 to keep growth gradual.
        if (maxIncrease == 2) addedEnemies += (completedStages + 1) / 2;

        return Mathf.Max(1, firstStageEnemyCount + addedEnemies);
    }

    public int MeleeCountForStage(int stage, int total)
    {
        if (stage <= 1) return total;
        int majority = Mathf.Clamp(Mathf.CeilToInt(total * 0.7f), total / 2 + 1, total);
        if (stage >= 4 && stage < 6) return majority;
        if (stage >= 6) return total - majority;
        return Mathf.CeilToInt(total * 0.5f);
    }

    private GameObject PickEnemyPrefabObject(EnemyType type)
    {
        int eligible = 0;
        if (enemyPrefabs != null)
        {
            foreach (EnemyAI candidate in enemyPrefabs)
                if (candidate != null && candidate.enemyType == type) eligible++;
            if (eligible > 0)
            {
                int selected = Random.Range(0, eligible);
                foreach (EnemyAI candidate in enemyPrefabs)
                    if (candidate != null && candidate.enemyType == type && selected-- == 0) return candidate.gameObject;
            }
        }
        GameObject[] objects = GetEnemyPrefabObjects();
        if (objects == null || objects.Length == 0)
            return Catalog != null ? Catalog.Get(type == EnemyType.Ranged ? EncounterRole.Ranged : EncounterRole.Melee)?.soloPrefab : null;
        eligible = 0;
        foreach (GameObject candidate in objects)
            if (candidate != null && InferEnemyType(candidate) == type) eligible++;
        if (eligible == 0) return null;
        int choice = Random.Range(0, eligible);
        foreach (GameObject candidate in objects)
            if (candidate != null && InferEnemyType(candidate) == type && choice-- == 0) return candidate;
        return null;
    }

    private GameObject[] GetEnemyPrefabObjects()
    {
        if (enemyPrefabObjects != null && enemyPrefabObjects.Length > 0) return enemyPrefabObjects;

#if UNITY_EDITOR
        if (editorFallbackEnemyPrefabObjects == null || editorFallbackEnemyPrefabObjects.Length == 0)
        {
            editorFallbackEnemyPrefabObjects = new[]
            {
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SciFiWarriorPBRHPPolyart/Prefabs/MeleeEnemy.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SciFiWarriorPBRHPPolyart/Prefabs/RangedEnemy.prefab")
            };
        }

        return editorFallbackEnemyPrefabObjects;
#else
        return null;
#endif
    }

    private EnemyAI EnsureSpawnedEnemyComponents(GameObject enemyObject, EnemyType enemyType)
    {
        NavMeshAgent agent = EnsureComponent<NavMeshAgent>(enemyObject);
        agent.radius = 0.5f;
        agent.height = 2f;
        agent.speed = enemyType == EnemyType.Ranged ? 2.2f : EnemyAI.DefaultMeleeMoveSpeed;
        agent.angularSpeed = 120f;
        agent.acceleration = 8f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

        CapsuleCollider capsule = EnsureComponent<CapsuleCollider>(enemyObject);
        capsule.radius = 0.5f;
        capsule.height = 2f;
        capsule.center = new Vector3(0f, 1f, 0f);
        capsule.direction = 1;

        EnemyHealth health = EnsureComponent<EnemyHealth>(enemyObject);
        float startingHealth = EnemyHealth.GetStartingHealth(enemyType);
        health.maxHealth = startingHealth;
        health.currentHealth = startingHealth;

        EnemyAI enemy = EnsureComponent<EnemyAI>(enemyObject);
        enemy.enemyType = enemyType;
        enemy.meleeMoveSpeed = EnemyAI.DefaultMeleeMoveSpeed;
        enemy.rangedMoveSpeed = 2.2f;
        enemy.head = enemyObject.transform;
        enemy.modelRoot = enemyObject.transform;
        enemy.health = health;
        enemy.turnSpeed = 50f;

        EnemyCombat combat = EnsureComponent<EnemyCombat>(enemyObject);
        combat.enemyType = enemyType;
        combat.self = enemyObject.transform;

        EnemyPerception perception = EnsureComponent<EnemyPerception>(enemyObject);
        perception.self = enemyObject.transform;
        perception.head = enemyObject.transform;

        EnemyTactics tactics = EnsureComponent<EnemyTactics>(enemyObject);
        tactics.enemyType = enemyType;
        tactics.self = enemyObject.transform;
        tactics.health = health;

        Animator animator = enemyObject.GetComponent<Animator>();
        if (animator != null) animator.applyRootMotion = false;
        enemy.ConfigureFootsteps(enemyFootstepClip, enemyFootstepVolume);

        return enemy;
    }

    private EnemyType InferEnemyType(GameObject prefabObject)
    {
        EnemyAI enemy = prefabObject.GetComponent<EnemyAI>();
        if (enemy != null) return enemy.enemyType;

        return prefabObject.name.ToLowerInvariant().Contains("ranged") ? EnemyType.Ranged : EnemyType.Melee;
    }

    private T EnsureComponent<T>(GameObject gameObject) where T : Component
    {
        T component = gameObject.GetComponent<T>();
        return component != null ? component : gameObject.AddComponent<T>();
    }

    private void WarnMissingEnemyPrefabs()
    {
        if (warnedMissingEnemyPrefabs) return;

        warnedMissingEnemyPrefabs = true;
        Debug.LogError("[StageManager] Enemy prefab slots are empty. Assign MeleeEnemy/RangedEnemy to Enemy Prefab Objects, or keep the default editor fallback paths available.", this);
    }

    private void ConfigureEnemy(EnemyAI enemy)
    {
        ignoreLineOfSight = false;

        enemy.player = player;
        enemy.patrolAreas = patrolAreas;
        enemy.loseSightTime = 9999f;
        enemy.repathInterval = 0.15f;
        bool boostMelee = (currentStage >= 4 && currentStage < 6) || currentStage >= 8;
        bool boostRanged = currentStage >= 6;
        enemy.meleeMoveSpeed = EnemyAI.DefaultMeleeMoveSpeed * (boostMelee ? meleeMoveSpeedBoost : 1f);

        EnemyPerception perception = enemy.GetComponent<EnemyPerception>();
        if (perception != null)
        {
            perception.player = player;
            perception.self = enemy.transform;
            perception.head = enemy.head != null ? enemy.head : enemy.transform;
            if (enemy.enemyType == EnemyType.Ranged)
            {
                perception.viewDistance = rangedVisionDistance;
                perception.rangedDetectDistance = rangedVisionDistance;
                perception.viewAngleTotal = rangedHorizontalVisionAngle;
                perception.horizontalViewAngleTotal = rangedHorizontalVisionAngle;
                perception.verticalViewAngleUp = rangedVerticalVisionUp;
                perception.verticalViewAngleDown = rangedVerticalVisionDown;
                perception.useLineOfSight = !ignoreLineOfSight;
            }
            else
            {
                perception.viewDistance = mapWideDetectDistance;
                perception.rangedDetectDistance = mapWideDetectDistance;
                perception.viewAngleTotal = meleeHorizontalVisionAngle;
                perception.horizontalViewAngleTotal = meleeHorizontalVisionAngle;
                perception.useLineOfSight = !ignoreLineOfSight;
            }
        }

        EnemyCombat combat = enemy.GetComponent<EnemyCombat>();
        if (combat != null)
        {
            combat.meleeDamage = baseMeleeDamage * (boostMelee ? meleeDamageBoost : 1f);
            combat.rangedDamage = baseRangedDamage * (boostRanged ? rangedDamageBoost : 1f);
            combat.rangedAttackRate = baseRangedAttackRate * (boostRanged ? rangedFireRateBoost : 1f);
        }
        if (combat != null && enemy.enemyType == EnemyType.Ranged)
        {
            combat.rangedRange *= 2f;
            combat.accuracy = 0.5f;
            combat.spreadAngle = 18f;
        }

        NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
        if (agent != null) agent.speed = enemy.enemyType == EnemyType.Melee ? enemy.meleeMoveSpeed : enemy.rangedMoveSpeed;
        if (agent != null && agent.enabled)
        {
            agent.Warp(enemy.transform.position);
        }
    }

    private void RebuildSpawnMesh()
    {
        spawnMesh = NavMesh.CalculateTriangulation();
        spawnTriangles.Clear();
        spawnTriangleAreas.Clear();
        totalSpawnArea = 0f;
        for (int i = 0; i < spawnMesh.indices.Length; i += 3)
        {
            Vector3 a = spawnMesh.vertices[spawnMesh.indices[i]];
            Vector3 b = spawnMesh.vertices[spawnMesh.indices[i + 1]];
            Vector3 c = spawnMesh.vertices[spawnMesh.indices[i + 2]];
            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            if (area <= 0.0001f) continue;
            totalSpawnArea += area;
            spawnTriangles.Add(i);
            spawnTriangleAreas.Add(totalSpawnArea);
        }
    }

    private bool TryFindSpawnPosition(out Vector3 position)
    {
        position = Vector3.zero;
        if (spawnTriangles.Count == 0) return false;
        if (spawnPath == null) spawnPath = new NavMeshPath();
        NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        Vector3 playerAnchor = Vector3.zero;
        if (player != null)
        {
            if (!NavMesh.SamplePosition(player.position, out NavMeshHit playerHit, Mathf.Max(0.5f, navMeshSampleRadius), filter))
                return false;
            playerAnchor = playerHit.position;
        }

        bool found = false;
        float bestSpacing = -1f;
        int validCandidates = 0;
        for (int i = 0; i < Mathf.Max(1, spawnAttemptsPerEnemy); i++)
        {
            Vector3 candidate = PickSpawnCandidate();
            // Candidates already lie on triangles: only correct small precision errors,
            // rather than pulling distant points onto the same nearby NavMesh edge.
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.5f, filter)) continue;
            if (!useEntireNavMesh && !IsInsideBiasedSpawnBounds(hit.position)) continue;
            if (player != null && HorizontalDistanceSquared(hit.position, player.position) < minDistanceFromPlayer * minDistanceFromPlayer)
                continue;
            if (player != null && (!NavMesh.CalculatePath(hit.position, playerAnchor, filter, spawnPath) ||
                spawnPath.status != NavMeshPathStatus.PathComplete)) continue;

            float spacing = float.PositiveInfinity;
            foreach (EnemyHealth enemy in aliveEnemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                spacing = Mathf.Min(spacing, HorizontalDistanceSquared(hit.position, enemy.transform.position));
            }
            if (!found || spacing > bestSpacing)
            {
                found = true;
                bestSpacing = spacing;
                position = hit.position;
            }
            // First spawn is uniform by surface area; later spawns prefer open gaps.
            if (float.IsPositiveInfinity(spacing) || ++validCandidates >= 24) break;
        }
        return found;
    }

    private Vector3 PickSpawnCandidate()
    {
        float area = Random.value * totalSpawnArea;
        int triangle = spawnTriangleAreas.BinarySearch(area);
        if (triangle < 0) triangle = ~triangle;
        int index = spawnTriangles[Mathf.Min(triangle, spawnTriangles.Count - 1)];
        Vector3 a = spawnMesh.vertices[spawnMesh.indices[index]];
        Vector3 b = spawnMesh.vertices[spawnMesh.indices[index + 1]];
        Vector3 c = spawnMesh.vertices[spawnMesh.indices[index + 2]];
        float u = Mathf.Sqrt(Random.value);
        float v = Random.value;
        return (1f - u) * a + u * (1f - v) * b + u * v * c;
    }

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x;
        float z = a.z - b.z;
        return x * x + z * z;
    }

    private bool IsInsideBiasedSpawnBounds(Vector3 point)
    {
        float bias = Mathf.Min(Mathf.Clamp01(spawnCenterBias), 1f - 2f * Mathf.Clamp(spawnAreaEdgeInset, 0f, 0.49f));
        Vector3 half = spawnBoundsSize * 0.5f * bias;
        Vector3 delta = point - spawnBoundsCenter;

        return Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.z) <= half.z;
    }

    private void HandleEnemyDied(EnemyHealth enemy)
    {
        enemy.Died -= HandleEnemyDied;
        if (!aliveEnemies.Remove(enemy)) return;
        RefreshUI();

        if (finished || pendingSpawns > 0) return;
        if (Mode == RunMode.Mission) return;
        if (Mode == RunMode.Challenge && enemy == boss)
        {
            Finish(true, "CHALLENGE CLEAR");
            return;
        }
        if (aliveEnemies.Count == 0 && !startingNextStage)
        {
            StartCoroutine(StartNextStageAfterDelay());
        }
    }

    private IEnumerator StartNextStageAfterDelay()
    {
        startingNextStage = true;
        RefreshUI();
        yield return new WaitForSeconds(nextStageDelay);
        PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
        if (player == null || (health != null && health.IsDead)) yield break;
        if (health != null && Mode == RunMode.Challenge)
            health.Heal(WaveFor(Mode, currentStage).ClearHeal(health.MaxHealth));
        PlayerSkills skills = player.GetComponent<PlayerSkills>();
        if (skills == null) skills = player.gameObject.AddComponent<PlayerSkills>();
        if (skillSelection == null)
        {
            GameObject root = new GameObject("SkillSelectionUI", typeof(RectTransform), typeof(SkillSelectionUI));
            root.transform.SetParent(transform, false);
            skillSelection = root.GetComponent<SkillSelectionUI>();
        }
        skillSelection.Show(skills, currentStage, BeginNextStage);
    }

    private void RefreshUI()
    {
        if (statusUI != null)
        {
            statusUI.SetStageStatus(currentStage, aliveEnemies.Count + pendingSpawns, startingNextStage);
        }
    }

    private void EnsureSightIndicatorUI()
    {
        if (FindFirstObjectByType<EnemySightIndicatorUI>() != null) return;

        Canvas canvas = statusUI != null ? statusUI.GetComponentInParent<Canvas>() : FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        GameObject indicatorObject = new GameObject("EnemySightIndicatorUI", typeof(RectTransform), typeof(EnemySightIndicatorUI));
        indicatorObject.transform.SetParent(canvas.transform, false);

        RectTransform rect = indicatorObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void OnDestroy()
    {
        foreach (EnemyHealth enemy in aliveEnemies)
            if (enemy != null) enemy.Died -= HandleEnemyDied;
        if (skillSelection != null) skillSelection.Cancel();
    }
}
