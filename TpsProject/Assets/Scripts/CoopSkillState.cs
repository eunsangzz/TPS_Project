using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public struct CoopSkillState : INetworkSerializable, IEquatable<CoopSkillState>
{
    public int Rifle, Piercing, LifeSteal, Toughness, FirstAid, Vitality, Supply;
    public int Level(PlayerSkill skill) => skill switch
    {
        PlayerSkill.RifleUpgrade => Rifle, PlayerSkill.PiercingRounds => Piercing,
        PlayerSkill.LifeSteal => LifeSteal, PlayerSkill.Toughness => Toughness,
        PlayerSkill.FirstAid => FirstAid, PlayerSkill.Vitality => Vitality, PlayerSkill.Supply => Supply, _ => 0
    };
    public bool CanAcquire(PlayerSkill skill) => Array.IndexOf(Supported, skill) >= 0 && Level(skill) < PlayerSkills.MaxLevel(skill);
    public bool Acquire(PlayerSkill skill)
    {
        if (!CanAcquire(skill)) return false;
        switch (skill)
        {
            case PlayerSkill.RifleUpgrade: Rifle++; break;
            case PlayerSkill.PiercingRounds: Piercing++; break;
            case PlayerSkill.LifeSteal: LifeSteal++; break;
            case PlayerSkill.Toughness: Toughness++; break;
            case PlayerSkill.FirstAid: FirstAid++; break;
            case PlayerSkill.Vitality: Vitality++; break;
            case PlayerSkill.Supply: Supply++; break;
        }
        return true;
    }
    public static readonly PlayerSkill[] Supported = { PlayerSkill.RifleUpgrade, PlayerSkill.PiercingRounds,
        PlayerSkill.LifeSteal, PlayerSkill.Toughness, PlayerSkill.FirstAid, PlayerSkill.Vitality, PlayerSkill.Supply };
    public PlayerSkill[] RollOffers()
    {
        var available = new List<PlayerSkill>();
        foreach (var skill in Supported) if (PlayerSkills.IsPermanentUpgrade(skill) && CanAcquire(skill)) available.Add(skill);
        var result = new List<PlayerSkill>();
        while (result.Count < 3 && available.Count > 0)
        {
            float total = 0;
            foreach (var skill in available) total += skill == PlayerSkill.RifleUpgrade ? 1.5f : 1;
            float roll = UnityEngine.Random.value * total;
            int chosen = available.Count - 1;
            for (int i = 0; i < available.Count; i++)
            {
                roll -= available[i] == PlayerSkill.RifleUpgrade ? 1.5f : 1;
                if (roll < 0) { chosen = i; break; }
            }
            result.Add(available[chosen]); available.RemoveAt(chosen);
        }
        var supplies = new List<PlayerSkill> { PlayerSkill.FirstAid, PlayerSkill.Vitality, PlayerSkill.Supply };
        while (result.Count < 3)
        {
            int index = UnityEngine.Random.Range(0, supplies.Count);
            result.Add(supplies[index]); supplies.RemoveAt(index);
        }
        for (int i = result.Count - 1; i > 0; i--)
        { int other = UnityEngine.Random.Range(0, i + 1); (result[i], result[other]) = (result[other], result[i]); }
        return result.ToArray();
    }
    public ScoreSkillRecord[] Snapshot()
    {
        var result = new List<ScoreSkillRecord>();
        foreach (var skill in Supported) if (Level(skill) > 0) result.Add(new ScoreSkillRecord { id = skill.ToString(), level = Level(skill) });
        return result.ToArray();
    }
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Rifle); serializer.SerializeValue(ref Piercing);
        serializer.SerializeValue(ref LifeSteal); serializer.SerializeValue(ref Toughness);
        serializer.SerializeValue(ref FirstAid); serializer.SerializeValue(ref Vitality); serializer.SerializeValue(ref Supply);
    }
    public bool Equals(CoopSkillState other) => Rifle == other.Rifle && Piercing == other.Piercing && LifeSteal == other.LifeSteal &&
        Toughness == other.Toughness && FirstAid == other.FirstAid && Vitality == other.Vitality && Supply == other.Supply;
}

public struct CoopSkillOffer : INetworkSerializable, IEquatable<CoopSkillOffer>
{
    public int Round, First, Second, Third;
    public PlayerSkill[] Choices => new[] { (PlayerSkill)First, (PlayerSkill)Second, (PlayerSkill)Third };
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Round); serializer.SerializeValue(ref First);
        serializer.SerializeValue(ref Second); serializer.SerializeValue(ref Third);
    }
    public bool Equals(CoopSkillOffer other) => Round == other.Round && First == other.First && Second == other.Second && Third == other.Third;
}
