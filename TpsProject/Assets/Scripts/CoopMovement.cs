using Unity.Netcode;
using UnityEngine;

public struct CoopMotorState : INetworkSerializable
{
    public Vector3 Position, Velocity;
    public Quaternion Rotation;
    public float FallSpeed;
    public bool Grounded;
    public byte DodgeTicks, CooldownTicks;
    public bool Dodging => DodgeTicks > 0;
    public float DodgeProgress => 1f - DodgeTicks / (float)CoopMovement.RollTicks;
    public bool AvoidsDamage => Dodging && DodgeProgress >= 0.08f && DodgeProgress <= 0.78f;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Position); serializer.SerializeValue(ref Rotation);
        serializer.SerializeValue(ref Velocity); serializer.SerializeValue(ref FallSpeed);
        serializer.SerializeValue(ref Grounded);
        serializer.SerializeValue(ref DodgeTicks); serializer.SerializeValue(ref CooldownTicks);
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
    public const byte RollTicks = 33, RollCooldown = 50;
    public static CoopMotorState At(Transform target) => new() { Position = target.position, Rotation = target.rotation };

    public static float Simulate(CharacterController controller, ref CoopMotorState state, CoopInputState input,
        bool alive, bool active, float movementScale)
    {
        active &= alive && input.Active;
        Vector2 raw = active ? Vector2.ClampMagnitude(input.Move, 1) : Vector2.zero;
        Vector3 forward = Quaternion.Euler(0, input.Yaw, 0) * Vector3.forward;
        Vector3 right = Quaternion.Euler(0, input.Yaw, 0) * Vector3.right;
        Vector3 direction = forward * raw.y + right * raw.x;
        // Snapshot both timers so replay can start mid-roll without restarting the action.
        if (state.CooldownTicks > 0) state.CooldownTicks--;
        if (state.DodgeTicks > 0 && --state.DodgeTicks == 0) state.Velocity = Vector3.zero;
        if (!active) state.DodgeTicks = 0;
        if (active && input.Dodge && state.Grounded && state.CooldownTicks == 0)
        {
            state.DodgeTicks = RollTicks;
            state.CooldownTicks = RollCooldown;
            controller.transform.rotation = Quaternion.LookRotation(direction.sqrMagnitude > 0.001f ? direction : forward);
        }
        if (state.Dodging)
            state.Velocity = controller.transform.forward * (8.5f * 1.15f * Mathf.Lerp(1, 0.45f, state.DodgeProgress));
        else
        {
            float speed = (input.Sprint && !input.Aim ? 8 : 5.5f) * movementScale;
            state.Velocity = active ? Vector3.MoveTowards(state.Velocity, direction * speed, 12 * Step) : Vector3.zero;
        }
        Vector3 before = controller.transform.position;
        if (alive && controller.enabled)
        {
            state.FallSpeed = state.Grounded && state.FallSpeed < 0 ? -3 : Mathf.Max(-40, state.FallSpeed - 20 * Step);
            controller.Move((state.Velocity + Vector3.up * state.FallSpeed) * Step);
            state.Grounded = controller.isGrounded;
        }
        if (active && !state.Dodging && (input.Aim || state.Velocity.sqrMagnitude > 0.01f))
            controller.transform.rotation = Quaternion.Slerp(controller.transform.rotation,
                Quaternion.LookRotation(input.Aim ? forward : state.Velocity.normalized), 14 * Step);
        state.Position = controller.transform.position;
        state.Rotation = controller.transform.rotation;
        return Mathf.Clamp01(Vector3.ProjectOnPlane(state.Position - before, Vector3.up).magnitude / (8 * Step));
    }
}
