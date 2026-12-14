using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

public enum SpecialMove : byte { Ready, Warning, Dash, Sweep, Slam, Summon, Heal, Recover, Stagger, Stopped, Arrival, Leap, Spin, Shockwave }

// One atomic snapshot per transition. Direction and origin stay locked during a warning,
// even when the server selects a different player or the client interpolates its transform.
public struct SpecialEnemyState : INetworkSerializable, IEquatable<SpecialEnemyState>
{
    public EncounterRole Role;
    public SpecialMove Move;
    public byte Phase;
    public float Shield, Duration;
    public double EndsAt;
    public Vector3 Origin, Forward;
    public ulong HealTarget;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Role);
        serializer.SerializeValue(ref Move);
        serializer.SerializeValue(ref Phase);
        serializer.SerializeValue(ref Shield);
        serializer.SerializeValue(ref Duration);
        serializer.SerializeValue(ref EndsAt);
        serializer.SerializeValue(ref Origin);
        serializer.SerializeValue(ref Forward);
        serializer.SerializeValue(ref HealTarget);
    }

    public bool Equals(SpecialEnemyState other) =>
        Role == other.Role && Move == other.Move && Phase == other.Phase && Shield == other.Shield &&
        EndsAt == other.EndsAt && Duration == other.Duration && Origin.Equals(other.Origin) &&
        Forward.Equals(other.Forward) && HealTarget == other.HealTarget;
}

[DefaultExecutionOrder(-150)] // Pose before EnemyAI follows the animated hand in LateUpdate.
[DisallowMultipleComponent]
public sealed class SpecialEnemy : MonoBehaviour
{
    public const float DashRange = 12f, DashSpeed = 14f, DashWarning = 1.2f, DashCooldown = 6f;
    public const float SweepRange = 3.5f, SweepAngle = 140f, SlamRange = 4.5f;
    public const float LeapRadius = 3.6f, SpinRadius = 4.1f, WaveRadius = 12f;
    internal const float LeapTime = 1.65f, SpinTime = 1.85f, WaveTime = 3f;
    internal const float LeapWindup = 0.50f, SpinWindup = 0.52f, WaveWindup = 0.45f;
    internal const float WaveHalfWidth = 0.32f;
    public const float ShieldCapacity = 120f;
    private const float MinWallImpactTravel = 1.5f;
    private const float HealRange = 14f;
    private EnemyAI ai;
    private EnemyCombat combat;
    private NavMeshAgent agent;
    private CoopEnemy network;
    private Action<EncounterRole> summon;
    private SpecialEnemyState state;
    private EnemyHealth healTarget;
    private readonly HashSet<Transform> hitPlayers = new();
    private RaycastHit[] obstacles = new RaycastHit[12];
    private float travelled;
    private double nextDash, nextCast, nextLaneCheck;
    private double nextLeap, nextSpin, nextWave, nextLandingCheck;
    private Vector3 takeoff;
    private float previousFront, attackFront;
    private bool secondDash, nextSlam;
    private int attacks;
    private byte summonPhase = 1;
    private SpecialEnemyVisuals visuals;

    public EncounterRole Role => state.Role;
    public SpecialEnemyState State => state;
    internal bool Busy => state.Move != SpecialMove.Ready;
    internal bool Dashing => state.Move == SpecialMove.Dash;
    private bool Boss => Role == EncounterRole.Boss;
    internal float DashRadius => Boss ? 1.25f : 0.95f;
    private bool Online => network != null && network.IsSpawned;
    private double Now => Online ? network.NetworkManager.ServerTime.Time : Time.timeAsDouble;

    public static SpecialEnemy Configure(EnemyAI ai, EncounterRole role, Action<EncounterRole> summon)
    {
        if (role == EncounterRole.Melee || role == EncounterRole.Ranged) return null;
        var special = ai.gameObject.AddComponent<SpecialEnemy>();
        special.ai = ai;
        special.agent = ai.GetComponent<NavMeshAgent>();
        special.combat = ai.GetComponent<EnemyCombat>();
        special.network = ai.GetComponent<CoopEnemy>();
        special.summon = summon;
        special.state.Role = role;
        special.state.Phase = 1;
        // The threat comes from the telegraphed skill, not a flurry of basic hits.
        if (role == EncounterRole.Charger || role == EncounterRole.Defender)
            special.combat.meleeAttackRate = 0.85f;
        if (role == EncounterRole.Defender) special.state.Shield = ShieldCapacity;
        if (ai.health == null) ai.health = ai.GetComponent<EnemyHealth>();
        ai.Special = ai.health.Special = special;
        if (role == EncounterRole.Boss)
        {
            ai.health.regenPerSecond = 0;
            // Keep the full-body death clip visible through the final camera fade on every peer.
            ai.health.destroyDelay = Mathf.Max(ai.health.destroyDelay, WardenArena.DefeatSeconds + 0.3f);
            ai.health.Damaged += special.OnBossDamaged;
            ai.transform.localScale = Vector3.one * 1.45f;
            ai.GetComponent<EnemyTactics>().useTactics = false;
            ai.GetComponent<EnemyPerception>().horizontalViewAngleTotal = 360f;
        }
        if (Application.isPlaying && !CoopLaunch.IsServer)
            special.visuals = new SpecialEnemyVisuals(special, ai.health);
        return special;
    }

    internal void ApplyReplica(SpecialEnemyState snapshot)
    {
        state = snapshot;
        if (state.Move == SpecialMove.Heal && network.NetworkManager.SpawnManager.SpawnedObjects
            .TryGetValue(state.HealTarget, out NetworkObject target))
            healTarget = target.GetComponent<EnemyHealth>();
    }

    private void Update() => visuals?.RestorePose();

    private void LateUpdate()
    {
        if (visuals == null) return;
        if (ai.health == null || ai.health.IsDead || state.Move == SpecialMove.Stopped ||
            (Online && CoopMatchController.Instance != null && CoopMatchController.Instance.Phase.Value == CoopMatchPhase.GameOver))
        {
            ReleaseVisuals();
            return;
        }
        if (Boss && WardenCourtEffects.Current != null) WardenCourtEffects.Current.Observe(this);
        visuals.Refresh(state, (float)(state.EndsAt - Now), healTarget);
        if (Online && !network.IsServer) ai.FollowBlade();
    }

    private void OnBossDamaged(EnemyHealth health, Vector3 point, Vector3 direction)
    {
        if (health.IsDead || state.Move == SpecialMove.Stopped) return;
        bool exposed = state.Move == SpecialMove.Stagger && Now < state.EndsAt;
        if (direction.sqrMagnitude < 0.001f)
        {
            direction = -transform.forward;
            point = transform.position + Vector3.up * 1.8f - direction * 0.55f;
        }
        PresentBossHit(point, direction, health.LastDamageAmount, exposed);
        if (Online && network.IsServer)
            network.BossImpactRpc(transform.InverseTransformPoint(point), transform.InverseTransformDirection(direction),
                health.LastDamageAmount, exposed);
    }

    internal void PresentBossHit(Vector3 point, Vector3 direction, float damage, bool exposed) =>
        visuals?.Hit(point, direction, damage, exposed);

    public void StopCombat()
    {
        if (state.Move == SpecialMove.Leap && agent != null && agent.enabled && !agent.updatePosition)
        {
            // Death or a lost target in flight must not leave a suspended body.
            Vector3 ground = transform.position;
            ground.y = takeoff.y;
            Land(ground);
        }
        state.Move = SpecialMove.Stopped;
        healTarget = null;
        summon = null;
        if (combat != null) combat.CancelPendingAttack();
        ReleaseVisuals();
    }

    private void ReleaseVisuals()
    {
        visuals?.Dispose();
        visuals = null;
    }

    private void OnDestroy()
    {
        if (ai != null && ai.health != null) ai.health.Damaged -= OnBossDamaged;
        ReleaseVisuals();
    }

    internal void BeginArrival(double deadline)
    {
        Begin(SpecialMove.Arrival, WardenArena.IntroSeconds);
        state.EndsAt = deadline;
        state.Origin = transform.position;
        state.Forward = transform.forward;
    }

    internal float ModifyDamage(float amount, Vector3 direction)
    {
        if (state.Move == SpecialMove.Arrival) return 0;
        if (state.Move == SpecialMove.Heal)
        {
            healTarget = null;
            nextCast = Now + 5;
            Begin(SpecialMove.Stagger, 1.2f);
        }
        if (Boss && state.Move == SpecialMove.Stagger && Now < state.EndsAt) return amount * 1.5f;
        if (state.Shield <= 0f || Vector3.Dot(transform.forward, -Flat(direction).normalized) < 0.5f)
            return amount;

        float absorbed = Mathf.Min(state.Shield, amount * 0.8f);
        state.Shield -= absorbed;
        if (state.Shield <= 0f) Begin(SpecialMove.Stagger, 2f);
        return amount - absorbed;
    }

    public static byte PhaseAt(float fraction) => fraction <= 0.25f ? (byte)3 : fraction <= 0.5f ? (byte)2 : (byte)1;
    public static bool InDashRange(float distance) => distance >= 5f && distance <= DashRange;
    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // Called only by the enabled authority AI. Normal patrol, pursuit and basic attacks
    // resume when the special releases the agent.
    internal bool Tick(bool canSee)
    {
        if (state.Move == SpecialMove.Stopped) return true;
        if (Online && (!network.IsServer || CoopMatchController.Instance == null || !CoopMatchController.Instance.Fighting))
            return true;
        if (ai.player == null || (!Online && ai.player.TryGetComponent<PlayerHealth>(out var solo) && solo.IsDead))
        {
            if (!Online) StopCombat();
            return true;
        }
        if (!agent.enabled || !agent.isOnNavMesh) return false;

        if (Boss)
        {
            byte phase = PhaseAt(ai.health.currentHealth / ai.health.maxHealth);
            if (phase > state.Phase) state.Phase = phase;
        }

        if (Busy)
        {
            if (state.Move == SpecialMove.Leap) AdvanceLeap();
            else if (state.Move == SpecialMove.Spin || state.Move == SpecialMove.Shockwave) AdvanceFront();
            else if (Dashing) AdvanceDash();
            else if (Now >= state.EndsAt) Resolve();
            return Busy;
        }

        if (Boss && state.Phase > summonPhase && summon != null)
        {
            // Commit once per phase. Burst damage during the cast must not swap the add.
            summonPhase = state.Phase;
            Begin(SpecialMove.Summon, 1.5f);
        }
        else if (Role == EncounterRole.Support && Now >= nextCast)
            TryHeal();
        else if (canSee && (Boss || Role == EncounterRole.Charger))
        {
            float distance = Flat(ai.player.position - transform.position).magnitude;
            if (Boss && state.Phase >= 2 && TryPattern(distance)) return true;
            if (Now >= nextDash && InDashRange(distance) && Now >= nextLaneCheck && HasChargeLane())
            {
                secondDash = Boss && state.Phase >= 2;
                Begin(SpecialMove.Warning, DashWarning);
            }
            else if (Boss && distance <= (nextSlam ? SlamRange : SweepRange))
            {
                Begin(nextSlam ? SpecialMove.Slam : SpecialMove.Sweep, nextSlam ? 1.25f : 0.85f);
                nextSlam = !nextSlam;
            }
        }
        return Busy;
    }

    private bool TryPattern(float distance)
    {
        if (state.Phase >= 3 && Now >= nextWave && distance <= WaveRadius)
        {
            Begin(SpecialMove.Shockwave, WaveTime);
            nextWave = Now + 14;
            return true;
        }
        if (distance <= SpinRadius && Now >= nextSpin)
        {
            Begin(SpecialMove.Spin, SpinTime);
            nextSpin = Now + 8;
            return true;
        }
        if (distance < 5 || distance > 14 || Now < nextLeap || Now < nextLandingCheck) return false;
        nextLandingCheck = Now + 0.2;
        Vector3 direction = Flat(ai.player.position - transform.position).normalized;
        Vector3 target = transform.position + direction * (distance - 1.65f);
        // The court is flat. Require a clear lane for the airborne capsule and
        // a walkable landing short of the target, leaving room for a stationary player.
        if (!NavMesh.SamplePosition(target, out var landing, 0.45f, agent.areaMask) ||
            agent.Raycast(landing.position, out _) ||
            ChargeClearance(transform.position, direction, distance - 1.65f) < distance - 1.65f ||
            !NavMesh.FindClosestEdge(landing.position, out var edge, agent.areaMask) || edge.distance < 0.2f)
            return false;
        Begin(SpecialMove.Leap, LeapTime);
        takeoff = transform.position;
        // For Leap the replicated attack center is the landing mark. The network
        // transform carries the body itself, including its height above the court.
        state.Origin = landing.position;
        nextLeap = Now + 9;
        return true;
    }

    private void AdvanceLeap()
    {
        float elapsed = 1 - (float)(state.EndsAt - Now) / state.Duration;
        float flight = Mathf.InverseLerp(LeapWindup, 1, elapsed);
        if (flight <= 0) return;
        if (flight < 1)
        {
            agent.updatePosition = false;
            Vector3 floor = Vector3.Lerp(takeoff, state.Origin, flight);
            transform.position = floor + Vector3.up * (4 * 3.4f * flight * (1 - flight));
            return;
        }
        if (Land(state.Origin)) HitPlayers(state.Origin, state.Origin);
        FinishAttack(false);
    }

    private bool Land(Vector3 point)
    {
        bool landed = agent.Warp(point);
        if (!landed) agent.Warp(takeoff);
        agent.updatePosition = true;
        return landed;
    }

    // Sweep the interval since the prior simulation step so a low frame rate
    // cannot skip a player. The same progress drives the warning geometry.
    private void AdvanceFront()
    {
        bool spin = state.Move == SpecialMove.Spin;
        float elapsed = 1 - (float)(state.EndsAt - Now) / state.Duration;
        previousFront = attackFront;
        attackFront = Mathf.InverseLerp(spin ? SpinWindup : WaveWindup, 1, elapsed);
        if (attackFront <= previousFront) return;
        if (spin) transform.rotation = Quaternion.AngleAxis(-360 * attackFront, Vector3.up) *
            Quaternion.LookRotation(state.Forward);
        HitPlayers(state.Origin, state.Origin);
        if (attackFront >= 1) FinishAttack(false);
    }

    private float BodyRadius => Boss ? 0.7f : 0.5f;

    private float ChargeClearance(Vector3 from, Vector3 direction, float distance)
    {
        // The scaled boss pivot can sit below the ground mesh. Keep the horizontal
        // sweep above the floor. NavMesh raycasts still stop us at low obstacles.
        return ClearDistance(from + Vector3.up * (BodyRadius + 0.8f), direction, distance, BodyRadius);
    }

    private bool HasChargeLane()
    {
        nextLaneCheck = Now + 0.15;
        Vector3 from = transform.position;
        Vector3 offset = Flat(ai.player.position - from);
        float distance = offset.magnitude;
        if (distance < 2f || distance > DashRange) return false;
        // A visible target across a gravestone may still be unreachable by the charging body.
        // Only check up to contact. A wall behind the player remains a dodge opportunity.
        float contact = distance - DashRadius;
        Vector3 direction = offset / distance;
        return !agent.Raycast(from + direction * contact, out _) &&
            ChargeClearance(from, direction, contact) >= contact;
    }

    private void Begin(SpecialMove move, float duration)
    {
        state.Move = move;
        state.Duration = duration;
        state.EndsAt = Now + duration;
        bool pattern = move == SpecialMove.Leap || move == SpecialMove.Spin || move == SpecialMove.Shockwave;
        if (pattern)
        {
            previousFront = attackFront = 0;
            hitPlayers.Clear();
        }
        if (pattern || move == SpecialMove.Warning || move == SpecialMove.Sweep || move == SpecialMove.Slam)
        {
            if (agent.enabled && agent.isOnNavMesh) agent.velocity = Vector3.zero;
            state.Origin = transform.position;
            state.Forward = Flat(ai.player.position - transform.position).normalized;
            if (state.Forward == Vector3.zero) state.Forward = transform.forward;
            transform.forward = state.Forward;
        }
        if (move != SpecialMove.Ready) combat.CancelPendingAttack();
        if (agent.enabled && agent.isOnNavMesh) agent.isStopped = move != SpecialMove.Ready;
    }

    private void Resolve()
    {
        switch (state.Move)
        {
            case SpecialMove.Warning:
                hitPlayers.Clear();
                travelled = 0;
                Begin(SpecialMove.Dash, DashRange / DashSpeed);
                break;
            case SpecialMove.Sweep:
            case SpecialMove.Slam:
                // The Warden swing is already at contact when the warning ends.
                HitPlayers(transform.position, transform.position);
                FinishAttack(false);
                break;
            case SpecialMove.Summon:
                summon?.Invoke(summonPhase == 2 ? EncounterRole.Defender : EncounterRole.Support);
                if (state.Move == SpecialMove.Stopped) return;
                Begin(SpecialMove.Recover, 0.5f);
                break;
            case SpecialMove.Heal:
                if (ValidAlly(healTarget))
                    healTarget.currentHealth = Mathf.Min(healTarget.maxHealth, healTarget.currentHealth + 30f);
                healTarget = null;
                nextCast = Now + 6;
                Begin(SpecialMove.Recover, 0.5f);
                break;
            default:
                Begin(SpecialMove.Ready, 0f);
                break;
        }
    }

    private void FinishAttack(bool wall)
    {
        if (Dashing) nextDash = Now + DashCooldown;
        if (wall && travelled < MinWallImpactTravel)
        {
            Begin(SpecialMove.Recover, 0.65f);
            return;
        }
        if (wall || (Boss && ++attacks >= 3))
        {
            attacks = 0;
            Begin(SpecialMove.Stagger, Boss && wall ? 4f : 2.5f);
        }
        else Begin(SpecialMove.Recover, Boss ? 1.1f : 0.65f);
    }

    private void AdvanceDash()
    {
        Vector3 from = transform.position;
        float step = Mathf.Min(DashSpeed * Time.deltaTime, DashRange - travelled);
        if (step <= 0f) return;
        Vector3 destination = from + state.Forward * step;
        // Both dynamic scenery and baked NavMesh boundaries stop a charge.
        bool wall = agent.Raycast(destination, out NavMeshHit edge);
        if (wall) step = Mathf.Clamp(Vector3.Dot(edge.position - from, state.Forward) - 0.02f, 0f, step);
        float clearance = ChargeClearance(from, state.Forward, step);
        wall |= clearance < step;
        agent.Move(state.Forward * clearance);
        travelled += clearance;
        HitPlayers(from, from + state.Forward * clearance);
        if (!wall && travelled + 0.001f < DashRange) return;
        if (!wall && secondDash && HasChargeLane())
        {
            secondDash = false;
            Begin(SpecialMove.Warning, DashWarning);
        }
        else FinishAttack(wall);
    }

    private void HitPlayers(Vector3 start, Vector3 end)
    {
        if (!Online) TryHit(ai.player, start, end);
        else foreach (var player in CoopMatchController.Instance.Players)
            if (player.CanAct) TryHit(player.transform, start, end);
    }

    private void TryHit(Transform player, Vector3 start, Vector3 end)
    {
        bool once = Dashing || state.Move == SpecialMove.Spin || state.Move == SpecialMove.Shockwave ||
            state.Move == SpecialMove.Leap;
        if (once && hitPlayers.Contains(player)) return;
        Vector3 closest = start + state.Forward * Mathf.Clamp(Vector3.Dot(player.position - start, state.Forward),
            0f, Vector3.Distance(start, end));
        Vector3 offset = player.position - closest;
        float distance = Flat(offset).magnitude;
        float range = state.Move switch
        {
            SpecialMove.Dash => DashRadius,
            SpecialMove.Slam => SlamRange,
            SpecialMove.Leap => LeapRadius,
            SpecialMove.Spin => SpinRadius,
            SpecialMove.Shockwave => WaveRadius,
            _ => SweepRange
        };
        if (Mathf.Abs(offset.y) > 1.8f || distance > range) return;
        if (state.Move == SpecialMove.Shockwave &&
            (distance < previousFront * range - WaveHalfWidth || distance > attackFront * range + WaveHalfWidth)) return;
        if (state.Move == SpecialMove.Spin)
        {
            float bearing = Vector3.SignedAngle(state.Forward, Flat(offset), Vector3.up);
            float fraction = Mathf.Repeat(90 - bearing, 360) / 360;
            if (fraction < previousFront || fraction > attackFront) return;
        }
        if (state.Move == SpecialMove.Sweep && Vector3.Angle(Flat(offset), state.Forward) > SweepAngle * 0.5f) return;
        if (!ClearLine(closest, player.position)) return;
        // Consume the crossing even when the player's dodge absorbs it.
        if (once) hitPlayers.Add(player);
        float multiplier = state.Move switch
        {
            SpecialMove.Dash => Boss ? 1.5f : 1.6f,
            SpecialMove.Slam => 1.6f,
            SpecialMove.Leap => 1.5f,
            SpecialMove.Spin => 1.2f,
            SpecialMove.Shockwave => 1.1f,
            _ => 1f
        };
        float damage = combat.meleeDamage * multiplier;
        player.GetComponentInParent<IDamageable>()?.TakeDamage(damage, player.position, Dashing ? state.Forward : offset.normalized);
    }

    private bool ClearLine(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        return ClearDistance(from + Vector3.up, offset.normalized, offset.magnitude, 0f) >= offset.magnitude;
    }

    private float ClearDistance(Vector3 origin, Vector3 direction, float distance, float radius)
    {
        if (distance <= 0f) return 0f;
        int count;
        do
        {
            count = radius > 0f
                ? Physics.CapsuleCastNonAlloc(origin - Vector3.up * 0.2f, origin + Vector3.up * 0.3f,
                    radius, direction, obstacles, distance, ~0, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(origin, direction, obstacles, distance, ~0, QueryTriggerInteraction.Ignore);
            if (count < obstacles.Length) break;
            Array.Resize(ref obstacles, count * 2);
        } while (true);
        for (int i = 0; i < count; i++)
        {
            var hit = obstacles[i];
            if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;
            distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - 0.02f));
        }
        return distance;
    }

    private bool ValidAlly(EnemyHealth target) => target != null && !target.IsDead && target != ai.health &&
        target.currentHealth < target.maxHealth && (target.Special == null || !target.Special.Boss) &&
        (target.transform.position - transform.position).sqrMagnitude <= HealRange * HealRange &&
        ClearLine(transform.position, target.transform.position);

    private void TryHeal()
    {
        nextCast = Now + 0.5;
        float lowest = 1f;
        var allies = EnemyAI.Active;
        for (int i = 0; i < allies.Count; i++)
        {
            var ally = allies[i];
            if (ally == null || !ValidAlly(ally.health)) continue;
            float fraction = ally.health.currentHealth / ally.health.maxHealth;
            if (fraction >= lowest) continue;
            lowest = fraction;
            healTarget = ally.health;
        }
        if (healTarget == null) return;
        if (Online) state.HealTarget = healTarget.GetComponent<CoopEnemy>().NetworkObjectId;
        Begin(SpecialMove.Heal, 1.5f);
    }
}
