using System;
using Unity.Netcode;

public struct TimedEffect : INetworkSerializable, IEquatable<TimedEffect>
{
    private int stacks;
    private double expiresAt;
    public int Count(double now) => now < expiresAt ? stacks : 0;

    public void Apply(double now, float duration, int limit = 1)
    {
        if (limit < 1 || duration <= 0f || !float.IsFinite(duration)) return;
        stacks = Math.Min(limit, Count(now) + 1);
        expiresAt = now + duration;
    }

    public void Clear() => this = default;
    public bool Equals(TimedEffect other) => stacks == other.stacks && expiresAt == other.expiresAt;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref stacks);
        serializer.SerializeValue(ref expiresAt);
    }
}

public struct PlayerBoosts : INetworkSerializable, IEquatable<PlayerBoosts>
{
    private TimedEffect haste, recovery;
    public float MovementScale(double now) => 1f + 0.1f * haste.Count(now);
    public float HealingScale(double now) => 1f + 0.25f * recovery.Count(now);

    public void OnKill(double now, bool toughness, bool lifeSteal)
    {
        if (toughness) haste.Apply(now, 4f, 2);
        if (lifeSteal) recovery.Apply(now, 4f, 2);
    }

    public bool Equals(PlayerBoosts other) => haste.Equals(other.haste) && recovery.Equals(other.recovery);
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref haste);
        serializer.SerializeValue(ref recovery);
    }
}
