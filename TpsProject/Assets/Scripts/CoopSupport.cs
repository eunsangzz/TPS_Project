using System;
using Unity.Netcode;
using UnityEngine;

public enum CoopPingType : byte { Location, Enemy, Boss }

public struct CoopPing : INetworkSerializable, IEquatable<CoopPing>
{
    public Vector3 Point;
    public CoopPingType Type;
    public double Until;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Point);
        serializer.SerializeValue(ref Type);
        serializer.SerializeValue(ref Until);
    }

    public bool Equals(CoopPing other) => Point.Equals(other.Point) && Type == other.Type && Until == other.Until;
}

public partial class CoopPlayer
{
    public const double DownDuration = 30, RescueDuration = 3, PingDuration = 5;
    public const float RescueDistance = 2.5f;
    public bool Downed => Health.Value <= 0 && DownDeadline.Value > 0;
    private bool waitForRescueRelease;
    private readonly RaycastHit[] rescueHits = new RaycastHit[16];
    private double nextPingTime;

    public CoopPlayer Teammate
    {
        get
        {
            var match = CoopMatchController.Instance;
            if (match != null)
                foreach (var other in match.Players)
                    if (other != null && other != this && other.IsSpawned) return other;
            return null;
        }
    }

    private void FinishDown()
    {
        if (!Downed) return;
        DownDeadline.Value = 0;
        var stats = Stats.Value;
        stats.Deaths++;
        Stats.Value = stats;
    }

    // Only the server calls this, after consuming an authenticated movement command.
    private void UpdateSupport(bool active, double now)
    {
        if (Downed && now >= DownDeadline.Value) FinishDown();
        if (active && !serverInput.Rescue) waitForRescueRelease = false;
        if (!active || !serverInput.Rescue || waitForRescueRelease || serverInput.Move.sqrMagnitude > 0 ||
            motor.Dodging || motor.Velocity.sqrMagnitude > 0.001f)
        {
            RescueDeadline.Value = 0;
            return;
        }
        var other = Teammate;
        if (other == null || !other.Downed || now >= other.DownDeadline.Value || !CanReach(other))
        {
            RescueDeadline.Value = 0;
            return;
        }
        if (RescueDeadline.Value == 0)
        {
            Reloading.Value = false;
            RescueDeadline.Value = now + RescueDuration;
        }
        if (now < RescueDeadline.Value) return;
        RescueDeadline.Value = 0;
        other.DownDeadline.Value = 0;
        other.Health.Value = other.MaxHealth.Value * 0.3f;
        other.invulnerableUntil = now + 2;
        other.ResetControl();
        var stats = Stats.Value;
        stats.Revives++;
        Stats.Value = stats;
    }

    public bool CanReach(CoopPlayer other)
    {
        Vector3 delta = other.transform.position - transform.position;
        if (delta.sqrMagnitude > RescueDistance * RescueDistance) return false;
        int count = Physics.RaycastNonAlloc(transform.position + Vector3.up, delta.normalized,
            rescueHits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
        if (count == rescueHits.Length) return false;
        for (int i = 0; i < count; i++)
            if (rescueHits[i].collider.GetComponentInParent<CoopPlayer>() == null) return false;
        return true;
    }

    private static bool IsBoss(EnemyHealth enemy) =>
        enemy.TryGetComponent<SpecialEnemy>(out var special) && special.Role == EncounterRole.Boss;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void PingRpc(uint epoch, float yaw, float pitch, bool aim)
    {
        double now = NetworkManager.ServerTime.Time;
        if (epoch != ControlEpoch.Value || !CanAct || now < nextPingTime || !CoopControl.ValidView(yaw, pitch)) return;
        nextPingTime = now + 1.5;
        Ray ray = CoopAim.ViewRay(transform.position, yaw, pitch, aim);
        Vector3 point = Trace(ray.origin, ray.direction, 120, out var hit);
        var type = hit.Enemy == null ? CoopPingType.Location : IsBoss(hit.Enemy) ? CoopPingType.Boss : CoopPingType.Enemy;
        Ping.Value = new CoopPing { Point = point, Type = type, Until = now + PingDuration };
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        TestAcceptedPings++;
#endif
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public int TestAcceptedPings { get; private set; }
    public void TestPing(float yaw, float pitch) => PingRpc(ControlEpoch.Value, yaw, pitch, false);
#endif
}
