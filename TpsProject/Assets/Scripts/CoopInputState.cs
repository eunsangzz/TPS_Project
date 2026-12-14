using Unity.Netcode;
using UnityEngine;

public struct CoopInputState : INetworkSerializable
{
    public uint Epoch, Sequence;
    public Vector2 Move;
    public float Yaw, Pitch;
    public bool Active, Sprint, Aim, Rescue, Dodge;

    public bool Valid => Sequence != 0 && CoopControl.ValidView(Yaw, Pitch) &&
        float.IsFinite(Move.x) && float.IsFinite(Move.y) && Mathf.Abs(Move.x) <= 1 && Mathf.Abs(Move.y) <= 1;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Epoch); serializer.SerializeValue(ref Sequence);
        serializer.SerializeValue(ref Move); serializer.SerializeValue(ref Yaw); serializer.SerializeValue(ref Pitch);
        serializer.SerializeValue(ref Active); serializer.SerializeValue(ref Sprint); serializer.SerializeValue(ref Aim);
        serializer.SerializeValue(ref Rescue); serializer.SerializeValue(ref Dodge);
    }
}

public struct CoopShotRequest : INetworkSerializable
{
    public uint Epoch, Sequence;
    public uint InputSequence;
    public double ViewTime;
    public float Yaw, Pitch;
    public bool Aim;
    public bool Valid => Sequence != 0 && CoopControl.ValidView(Yaw, Pitch) && double.IsFinite(ViewTime) && ViewTime >= 0;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Epoch); serializer.SerializeValue(ref Sequence);
        serializer.SerializeValue(ref InputSequence); serializer.SerializeValue(ref ViewTime);
        serializer.SerializeValue(ref Yaw); serializer.SerializeValue(ref Pitch); serializer.SerializeValue(ref Aim);
    }
}

// Six recent fixed-step inputs recover short unreliable packet loss without resimulating time on the server.
public struct CoopInputBatch : INetworkSerializable
{
    public byte Count;
    private CoopInputState a, b, c, d, e, f;
    public CoopInputState this[int index]
    {
        get => index switch { 0 => a, 1 => b, 2 => c, 3 => d, 4 => e, _ => f };
        set { switch (index) { case 0: a = value; break; case 1: b = value; break; case 2: c = value; break; case 3: d = value; break; case 4: e = value; break; default: f = value; break; } }
    }
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Count);
        if (Count > 6) return;
        for (int i = 0; i < Count; i++) { var value = this[i]; serializer.SerializeValue(ref value); this[i] = value; }
    }
}

public static class CoopControl
{
    public const double InputTimeout = 0.25;
    public static bool Newer(uint value, uint previous) => unchecked((int)(value - previous)) > 0;
    public static bool ValidView(float yaw, float pitch) => float.IsFinite(yaw) && float.IsFinite(pitch) &&
        yaw >= -180 && yaw <= 180 && pitch >= -35 && pitch <= 70;
}

// Server-clock budget. A burst never creates extra simulation steps.
public sealed class CoopRequestBudget
{
    private double tokens = 10;
    private double lastTime;
    public bool Take(double now)
    {
        tokens = System.Math.Min(10, tokens + System.Math.Max(0, now - lastTime) * 60);
        lastTime = now;
        if (tokens < 1) return false;
        tokens--;
        return true;
    }
}
