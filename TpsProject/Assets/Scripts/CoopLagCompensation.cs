using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// Read-only historical queries. Live colliders, transforms, AI and health are never rewound.
public static class CoopLagCompensation
{
    public const double MaxRewind = 0.5;
    public const double FutureTolerance = 0.05;
    public const double InputWait = 0.2;
    public const int Capacity = 64;
    public static double ViewTime(NetworkManager network) => network.IsServer ? network.ServerTime.Time :
        network.ServerTime.Time - (1.0 + Unity.Netcode.Components.NetworkTransform.InterpolationBufferTickOffset) / network.NetworkConfig.TickRate;

    public static bool ValidTime(double requested, double now, double rtt, double previous)
    {
        double budget = Math.Min(MaxRewind, Math.Max(0, rtt) + 0.2);
        return double.IsFinite(requested) && requested >= 0 && requested >= previous &&
            requested <= now + FutureTolerance && now - requested <= budget;
    }

    public struct Hit
    {
        public Collider Collider;
        public EnemyHealth Enemy;
        public Vector3 Point;
        public float Distance;
    }

    public static List<Hit> Raycast(Vector3 origin, Vector3 direction, float range, int mask, double? time)
    {
        var hits = new List<Hit>();
        if (range <= 0 || direction.sqrMagnitude < 0.0001f) return hits;
        direction.Normalize();
        foreach (var hit in Physics.RaycastAll(origin, direction, range, mask, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<CoopPlayer>() != null) continue;
            var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            // Historical queries must not also hit the enemy's present-day collider.
            if (time.HasValue && hit.collider.GetComponentInParent<CoopEnemy>() != null) continue;
            hits.Add(new Hit { Collider = hit.collider, Enemy = enemy, Point = hit.point, Distance = hit.distance });
        }
        var match = CoopMatchController.Instance;
        if (time.HasValue && match != null)
            foreach (var enemy in match.LivingEnemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                var networkEnemy = enemy.GetComponent<CoopEnemy>();
                var collider = networkEnemy.HitCapsule;
                if (!networkEnemy.IsSpawned || collider == null || !collider.enabled || collider.isTrigger ||
                    (mask & (1 << collider.gameObject.layer)) == 0 || !networkEnemy.HitHistory.Sample(time.Value, out var pose)) continue;
                if (CapsuleRay(origin, direction, pose.A, pose.B, pose.Radius, out float distance) && distance <= range)
                    hits.Add(new Hit { Collider = collider, Enemy = enemy, Point = origin + direction * distance, Distance = distance });
            }
        hits.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        return hits;
    }

    // Analytic capsule intersection, including rays starting inside and parallel to the axis.
    public static bool CapsuleRay(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, float radius, out float distance)
    {
        Vector3 axis = b - a, offset = origin - a;
        float length2 = axis.sqrMagnitude;
        float along = length2 > 0.000001f ? Mathf.Clamp01(Vector3.Dot(offset, axis) / length2) : 0;
        if ((origin - (a + axis * along)).sqrMagnitude <= radius * radius) { distance = 0; return true; }
        distance = float.PositiveInfinity;
        float ad = Vector3.Dot(axis, direction), ao = Vector3.Dot(axis, offset);
        float qa = length2 - ad * ad, qb = length2 * Vector3.Dot(offset, direction) - ao * ad;
        float qc = length2 * (offset.sqrMagnitude - radius * radius) - ao * ao;
        float discriminant = qb * qb - qa * qc;
        if (qa > 0.000001f && discriminant >= 0)
        {
            float t = (-qb - Mathf.Sqrt(discriminant)) / qa;
            float y = ao + t * ad;
            if (t >= 0 && y >= 0 && y <= length2) distance = t;
        }
        for (int i = 0; i < 2; i++)
        {
            var center = i == 0 ? a : b;
            Vector3 oc = origin - center;
            float projection = Vector3.Dot(oc, direction);
            float disc = projection * projection - oc.sqrMagnitude + radius * radius;
            if (disc < 0) continue;
            float t = -projection - Mathf.Sqrt(disc);
            if (t >= 0) distance = Mathf.Min(distance, t);
        }
        return float.IsFinite(distance);
    }
}

public sealed class CoopCapsuleHistory
{
    public struct Pose { public double Time; public Vector3 A, B; public float Radius; }
    private readonly Pose[] poses = new Pose[CoopLagCompensation.Capacity];
    private int count, next;
    private Pose At(int index) => poses[(next - count + index + poses.Length) % poses.Length];
    public void Clear() { count = next = 0; }
    public void Record(CapsuleCollider collider, double time)
    {
        if (collider == null || !collider.enabled) { Clear(); return; }
        Vector3 scale = collider.transform.lossyScale;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        int axis = collider.direction, side1 = (axis + 1) % 3, side2 = (axis + 2) % 3;
        float radius = collider.radius * Mathf.Max(scale[side1], scale[side2]);
        Vector3 direction = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        Vector3 extent = collider.transform.rotation * direction * Mathf.Max(0, collider.height * scale[axis] * 0.5f - radius);
        Vector3 center = collider.transform.TransformPoint(collider.center);
        Add(new Pose { Time = time, A = center - extent, B = center + extent, Radius = radius });
    }
    public void Add(Pose pose)
    {
        if (count > 0)
        {
            var last = At(count - 1);
            // No interpolation across clock resets, teleports or an unrecorded simulation gap.
            if (pose.Time < last.Time || pose.Time - last.Time > 0.1 || (pose.A - last.A).sqrMagnitude > 9) Clear();
            else if (pose.Time == last.Time) { poses[(next - 1 + poses.Length) % poses.Length] = pose; return; }
        }
        poses[next] = pose; next = (next + 1) % poses.Length; count = Math.Min(count + 1, poses.Length);
    }
    public bool Sample(double time, out Pose pose)
    {
        pose = default;
        if (count == 0 || time < At(0).Time || time > At(count - 1).Time + CoopLagCompensation.FutureTolerance) return false;
        pose = At(count - 1);
        for (int i = 1; i < count; i++)
        {
            var after = At(i);
            if (after.Time < time) continue;
            var before = At(i - 1);
            float t = (float)((time - before.Time) / (after.Time - before.Time));
            pose = new Pose { Time = time, A = Vector3.Lerp(before.A, after.A, t), B = Vector3.Lerp(before.B, after.B, t),
                Radius = Mathf.Lerp(before.Radius, after.Radius, t) };
            break;
        }
        return true;
    }
}

public sealed class CoopShotOriginHistory
{
    public struct Pose { public uint Input; public double Time; public Vector3 Position, Muzzle; public Quaternion Rotation; }
    private readonly Pose[] poses = new Pose[CoopLagCompensation.Capacity];
    private int count, next;
    public void Clear() { count = next = 0; }
    public void Record(Pose pose)
    {
        if (count > 0 && poses[(next - 1 + poses.Length) % poses.Length].Input == pose.Input) return;
        poses[next] = pose; next = (next + 1) % poses.Length; count = Math.Min(count + 1, poses.Length);
    }
    public bool Find(uint input, double now, out Pose pose)
    {
        for (int i = 0; i < count; i++)
        {
            pose = poses[(next - 1 - i + poses.Length) % poses.Length];
            if (pose.Input == input && now - pose.Time <= CoopLagCompensation.MaxRewind) return true;
        }
        pose = default; return false;
    }
}
