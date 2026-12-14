using System;
using System.Collections.Generic;
using Unity.Netcode;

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
    public PlayerSkill[] RollOffers(PlayerSkill[] previous = null) => SkillGrowth.RollOffers(CanAcquire, 1.5f, previous);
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
    public bool Rerolled;
    public CoopSkillOffer(int round, PlayerSkill[] choices, bool rerolled)
    {
        Round = round;
        First = (int)choices[0]; Second = (int)choices[1]; Third = (int)choices[2];
        Rerolled = rerolled;
    }
    public PlayerSkill[] Choices => new[] { (PlayerSkill)First, (PlayerSkill)Second, (PlayerSkill)Third };
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Round); serializer.SerializeValue(ref First);
        serializer.SerializeValue(ref Second); serializer.SerializeValue(ref Third);
        serializer.SerializeValue(ref Rerolled);
    }
    public bool Equals(CoopSkillOffer other) => Round == other.Round && Rerolled == other.Rerolled &&
        First == other.First && Second == other.Second && Third == other.Third;
}
