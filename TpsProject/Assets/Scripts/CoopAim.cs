using UnityEngine;

// Identical geometry for the local camera and headless server's aim ray.
public static class CoopAim
{
    public static Ray ViewRay(Vector3 position, float yaw, float pitch, bool aiming, double? rewindTime = null)
    {
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
        Vector3 pivot = position + Vector3.up * 1.8f;
        Vector3 offset = rotation * new Vector3(aiming ? 0.5f : 0.25f, 0, aiming ? -2 : -3);
        float distance = offset.magnitude;
        foreach (RaycastHit hit in Physics.SphereCastAll(pivot, 0.2f, offset.normalized, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<CoopPlayer>() != null) continue;
            if (rewindTime.HasValue && hit.collider.GetComponentInParent<CoopEnemy>() != null) continue;
            distance = Mathf.Min(distance, Mathf.Max(0.15f, hit.distance - 0.1f));
        }
        if (rewindTime.HasValue && CoopMatchController.Instance != null)
            foreach (var enemy in CoopMatchController.Instance.LivingEnemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                var target = enemy.GetComponent<CoopEnemy>();
                if (target.HitHistory.Sample(rewindTime.Value, out var pose) &&
                    CoopLagCompensation.CapsuleRay(pivot, offset.normalized, pose.A, pose.B, pose.Radius + 0.2f, out float hit))
                    distance = Mathf.Min(distance, Mathf.Max(0.15f, hit - 0.1f));
            }
        return new Ray(pivot + offset.normalized * distance, rotation * Vector3.forward);
    }
}
