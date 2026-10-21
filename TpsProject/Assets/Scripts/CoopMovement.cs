using Unity.Netcode;
using UnityEngine;

public struct CoopMotorState : INetworkSerializable
{
    public Vector3 Position, Velocity;
    public Quaternion Rotation;
    public float FallSpeed;
    public bool Grounded;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Position); serializer.SerializeValue(ref Rotation);
        serializer.SerializeValue(ref Velocity); serializer.SerializeValue(ref FallSpeed);
        serializer.SerializeValue(ref Grounded);
    }
}

public struct CoopMovementSnapshot : INetworkSerializable
{
    public uint Epoch, Tick, Acknowledged;
    public CoopMotorState State;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Epoch); serializer.SerializeValue(ref Tick);
        serializer.SerializeValue(ref Acknowledged); serializer.SerializeValue(ref State);
    }
}

// The server and prediction replay use the same fixed-duration motor. Never accept client delta time.
public static class CoopMovement
{
    public const float Step = 0.02f;
    public static CoopMotorState At(Transform target) => new() { Position = target.position, Rotation = target.rotation };

    public static float Simulate(CharacterController controller, ref CoopMotorState state, CoopInputState input, bool alive, bool active)
    {
        active &= alive && input.Active;
        Vector2 raw = active ? Vector2.ClampMagnitude(input.Move, 1) : Vector2.zero;
        Vector3 forward = Quaternion.Euler(0, input.Yaw, 0) * Vector3.forward;
        Vector3 right = Quaternion.Euler(0, input.Yaw, 0) * Vector3.right;
        float speed = input.Sprint && !input.Aim ? 8 : 5.5f;
        state.Velocity = active ? Vector3.MoveTowards(state.Velocity, (forward * raw.y + right * raw.x) * speed, 12 * Step) : Vector3.zero;
        Vector3 before = controller.transform.position;
        if (alive && controller.enabled)
        {
            state.FallSpeed = state.Grounded && state.FallSpeed < 0 ? -3 : Mathf.Max(-40, state.FallSpeed - 20 * Step);
            controller.Move((state.Velocity + Vector3.up * state.FallSpeed) * Step);
            state.Grounded = controller.isGrounded;
        }
        if (active && (input.Aim || state.Velocity.sqrMagnitude > 0.01f))
            controller.transform.rotation = Quaternion.Slerp(controller.transform.rotation,
                Quaternion.LookRotation(input.Aim ? forward : state.Velocity.normalized), 14 * Step);
        state.Position = controller.transform.position;
        state.Rotation = controller.transform.rotation;
        return Mathf.Clamp01(Vector3.ProjectOnPlane(state.Position - before, Vector3.up).magnitude / (8 * Step));
    }
}
