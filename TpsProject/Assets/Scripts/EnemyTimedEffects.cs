using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyTimedEffects : MonoBehaviour
{
    private sealed class Burn
    {
        public ICombatStatsOwner Source;
        public TimedEffect Effect;
        public double NextTick;
    }

    private readonly List<Burn> burns = new(2);
    private EnemyHealth health;
    private TimedEffect slow, stagger;
    private double nextStagger;
    public float MovementScale => 1f - 0.15f * slow.Count(Time.timeAsDouble);
    public bool Staggered => stagger.Count(Time.timeAsDouble) > 0;

    private void Awake()
    {
        if (TryGetComponent<EnemyAI>(out var ai)) ai.TimedEffects = this;
    }

    // Called by solo combat and the authoritative co-op player only.
    public static void Apply(EnemyHealth enemy, ICombatStatsOwner source, bool slow, bool burn, bool stagger)
    {
        if (enemy == null || enemy.IsDead || (!slow && !burn && !stagger)) return;
        if (!enemy.TryGetComponent<EnemyTimedEffects>(out var effects))
            effects = enemy.gameObject.AddComponent<EnemyTimedEffects>();
        effects.health = enemy;
        effects.enabled = true;
        double now = Time.timeAsDouble;
        if (slow) effects.slow.Apply(now, 2f, 2);
        if (stagger && now >= effects.nextStagger)
        {
            effects.stagger.Apply(now, 0.3f);
            effects.nextStagger = now + 2;
            enemy.GetComponent<EnemyCombat>()?.CancelPendingAttack();
        }
        if (burn) effects.Ignite(source, now);
    }

    private void Ignite(ICombatStatsOwner source, double now)
    {
        // Each player owns their own ticks. Refreshes never postpone a pending tick.
        foreach (var existing in burns)
        {
            if (!ReferenceEquals(existing.Source, source)) continue;
            if (existing.Effect.Count(now) == 0) existing.NextTick = now + 0.5;
            existing.Effect.Apply(now, 2f, 3);
            return;
        }
        var burn = new Burn { Source = source, NextTick = now + 0.5 };
        burn.Effect.Apply(now, 2f, 3);
        burns.Add(burn);
    }

    private void Update() => Tick(Time.timeAsDouble);

    private void Tick(double now)
    {
        if (health == null || health.IsDead) { enabled = false; return; }
        for (int i = burns.Count - 1; i >= 0; i--)
        {
            var burn = burns[i];
            if (burn.Source is CoopPlayer coop && (coop == null || !coop.IsServer || !coop.IsSpawned ||
                CoopMatchController.Instance == null || !CoopMatchController.Instance.Fighting))
            {
                burns.RemoveAt(i);
                continue;
            }
            while (burn.NextTick <= now && burn.Effect.Count(burn.NextTick) > 0)
            {
                float damage = 2f * burn.Effect.Count(burn.NextTick);
                burn.NextTick += 0.5;
                health.TakeDamage(damage, transform.position + Vector3.up, Vector3.zero, burn.Source);
                if (!isActiveAndEnabled || health == null || health.IsDead) return;
            }
            if (burn.Effect.Count(now) == 0) burns.RemoveAt(i);
        }
        if (burns.Count == 0 && slow.Count(now) == 0 && now >= nextStagger) enabled = false;
    }

    private void OnDisable()
    {
        slow.Clear();
        stagger.Clear();
        nextStagger = 0;
        burns.Clear();
    }
}
