using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

[Flags]
public enum SkillSynergy { None = 0, Overheal = 1, DeepPierce = 2, Shockwave = 4 }

public static class SkillGrowth
{
    public const float ShockwaveExtension = 1.5f;
    public const float ShockwaveDamage = 0.5f;

    public static SkillSynergy Synergies(Func<PlayerSkill, int> level)
    {
        SkillSynergy result = SkillSynergy.None;
        if (level(PlayerSkill.LifeSteal) > 0 && level(PlayerSkill.Toughness) > 0) result |= SkillSynergy.Overheal;
        if (level(PlayerSkill.PiercingRounds) > 0 && level(PlayerSkill.RifleUpgrade) > 0) result |= SkillSynergy.DeepPierce;
        if (level(PlayerSkill.HeavyStrike) > 0 && level(PlayerSkill.WideSwing) > 0) result |= SkillSynergy.Shockwave;
        return result;
    }

    public static string Summary(SkillSynergy active)
    {
        if (active == SkillSynergy.None) return string.Empty;
        var names = new List<string>(3);
        if ((active & SkillSynergy.Overheal) != 0) names.Add("OVERHEAL");
        if ((active & SkillSynergy.DeepPierce) != 0) names.Add("DEEP PIERCE");
        if ((active & SkillSynergy.Shockwave) != 0) names.Add("SHOCKWAVE");
        return string.Join(" / ", names);
    }

    public static string Preview(PlayerSkill offer, Func<PlayerSkill, int> level)
    {
        var added = Synergies(skill => skill == offer ? level(skill) + 1 : level(skill)) & ~Synergies(level);
        return added switch
        {
            SkillSynergy.Overheal => $"OVERHEAL   +{OverhealShield.Cap} shield max / {OverhealShield.Duration}s",
            SkillSynergy.DeepPierce => "DEEP PIERCE   3 rifle targets",
            SkillSynergy.Shockwave => "SHOCKWAVE   50% area damage",
            _ => string.Empty
        };
    }

    public static float HealPerHit(int level) => level > 0 ? 0.5f + 0.5f * level : 0f;
    public static int RifleTargets(bool piercing, int rifle) => !piercing ? 1 : rifle > 0 ? 3 : 2;

    // Reserve one weapon slot while any are locked. A reroll prefers fresh cards
    // in each pool, without replacing permanent upgrades with consumables.
    public static PlayerSkill[] RollOffers(Func<PlayerSkill, bool> canAcquire, float weaponWeight, PlayerSkill[] previous)
    {
        var unlocks = new List<PlayerSkill>();
        var upgrades = new List<PlayerSkill>();
        var supplies = new List<PlayerSkill>();
        foreach (PlayerSkill skill in Enum.GetValues(typeof(PlayerSkill)))
        {
            if (!canAcquire(skill)) continue;
            if (PlayerSkills.IsWeaponUnlock(skill)) unlocks.Add(skill);
            else if (PlayerSkills.IsPermanentUpgrade(skill)) upgrades.Add(skill);
            else supplies.Add(skill);
        }
        var offers = new PlayerSkill[3];
        for (int i = 0; i < offers.Length; i++)
        {
            var pool = i == 0 && unlocks.Count > 0 ? unlocks : upgrades.Count > 0 ? upgrades : supplies;
            var fresh = previous == null ? pool : pool.FindAll(s => Array.IndexOf(previous, s) < 0);
            PlayerSkill choice = Pick(fresh.Count == 0 ? pool : fresh, weaponWeight);
            pool.Remove(choice);
            int slot = Random.Range(0, i + 1);
            offers[i] = offers[slot];
            offers[slot] = choice;
        }
        if (previous != null && previous.Length > 0 && offers[0] == previous[0])
            (offers[0], offers[1]) = (offers[1], offers[0]);
        return offers;
    }

    private static PlayerSkill Pick(List<PlayerSkill> pool, float weaponWeight)
    {
        float Weight(PlayerSkill skill) => skill switch
        {
            PlayerSkill.RifleUpgrade or PlayerSkill.ShotgunUpgrade or PlayerSkill.SniperUpgrade => Mathf.Max(1f, weaponWeight),
            _ => 1f
        };
        float total = 0f;
        foreach (var skill in pool) total += Weight(skill);
        float roll = Random.value * total;
        foreach (var skill in pool)
        {
            roll -= Weight(skill);
            if (roll < 0f) return skill;
        }
        return pool[pool.Count - 1];
    }
}

// The owner and server use the same expiry time. No per-frame replication is needed.
public struct OverhealShield : INetworkSerializable, IEquatable<OverhealShield>
{
    public const float Cap = 20f;
    public const float Duration = 8f;
    private float amount;
    private double expiresAt;

    public float Remaining(double now) => now < expiresAt ? amount : 0f;

    public void Add(float excess, double now)
    {
        if (excess <= 0f || !float.IsFinite(excess)) return;
        amount = Mathf.Min(Cap, Remaining(now) + excess);
        expiresAt = now + Duration;
    }

    public float Absorb(float damage, double now)
    {
        if (!float.IsFinite(damage) || damage <= 0f) return 0f;
        float absorbed = Mathf.Min(Remaining(now), damage);
        amount -= absorbed;
        return damage - absorbed;
    }

    public bool Equals(OverhealShield other) => amount == other.amount && expiresAt == other.expiresAt;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref amount);
        serializer.SerializeValue(ref expiresAt);
    }
}
