using System;
using Unity.Netcode;

public struct CombatStatsSnapshot : INetworkSerializable, IEquatable<CombatStatsSnapshot>
{
    public int Kills, Deaths, Assists;
    public int Downs, Revives;
    public float BossDamage;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Kills);
        serializer.SerializeValue(ref Deaths);
        serializer.SerializeValue(ref Assists);
        serializer.SerializeValue(ref Downs);
        serializer.SerializeValue(ref Revives);
        serializer.SerializeValue(ref BossDamage);
    }
    public bool Equals(CombatStatsSnapshot other) => Kills == other.Kills && Deaths == other.Deaths &&
        Assists == other.Assists && Downs == other.Downs && Revives == other.Revives && BossDamage == other.BossDamage;
}

public interface ICombatStatsOwner
{
    CombatStatsSnapshot CombatStats { get; }
    void CreditKill();
    void CreditAssist();
}
