using System;
using Unity.Netcode;

public struct CombatStatsSnapshot : INetworkSerializable, IEquatable<CombatStatsSnapshot>
{
    public int Kills, Deaths, Assists;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Kills);
        serializer.SerializeValue(ref Deaths);
        serializer.SerializeValue(ref Assists);
    }
    public bool Equals(CombatStatsSnapshot other) => Kills == other.Kills && Deaths == other.Deaths && Assists == other.Assists;
}

public interface ICombatStatsOwner
{
    CombatStatsSnapshot CombatStats { get; }
    void CreditKill();
    void CreditAssist();
}
