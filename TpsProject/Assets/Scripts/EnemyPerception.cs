using UnityEngine;
using Unity.Profiling;

public class EnemyPerception : MonoBehaviour
{
    private static readonly ProfilerMarker VisionMarker = new("TPS.Enemy.Vision");
    private RaycastHit[] sightHits;
    [Header("References")]
    public Transform self;
    public Transform head;
    public Transform player;

    [Header("Vision")]
    public float viewDistance = 15f;
    [Range(10f, 360f)]
    public float viewAngleTotal = 100f;
    [Range(10f, 360f)] public float horizontalViewAngleTotal = 100f;
    [Range(0f, 89f)] public float verticalViewAngleUp = 70f;
    [Range(0f, 89f)] public float verticalViewAngleDown = 70f;
    public float rangedDetectDistance = 25f;
    public LayerMask obstacleMask = ~0;
    public bool useLineOfSight = true;
    public float eyeHeight = 1.2f;

    private void Awake()
    {
        if (self == null) self = transform;
        if (head == null) head = transform;
    }

    public bool CanSeePlayer(bool isRanged)
    {
        using var sample = VisionMarker.Auto();
        if (player == null || head == null) return false;

        Vector3 origin = head.position;
        Vector3 playerEye = player.position + Vector3.up * eyeHeight;
        Vector3 toPlayer = playerEye - origin;

        float maxDist = isRanged ? rangedDetectDistance : viewDistance;
        if (toPlayer.sqrMagnitude > maxDist * maxDist) return false;

        Vector3 dir = toPlayer.normalized;

        if (!IsInsideViewCone(dir))
        {
            return false;
        }

        if (!useLineOfSight) return true;

        return HasLineOfSight(origin, dir, toPlayer.magnitude);
    }

    private bool HasLineOfSight(Vector3 origin, Vector3 direction, float distance)
    {
        if (!TryNearestHit(new Ray(origin, direction), distance, obstacleMask, QueryTriggerInteraction.Ignore,
            self, ref sightHits, out var hit)) return true;
        return hit.collider.transform.IsChildOf(player);
    }

    // NonAlloc results are unordered and can omit even the nearest wall on overflow.
    // Retry a saturated query before selecting the closest non-self collider.
    internal static bool TryNearestHit(Ray ray, float range, int mask, QueryTriggerInteraction triggers,
        Transform self, ref RaycastHit[] hits, out RaycastHit closest, Transform alsoIgnore = null)
    {
        hits ??= new RaycastHit[8];
        int count;
        while ((count = Physics.RaycastNonAlloc(ray, hits, range, mask, triggers)) == hits.Length)
            System.Array.Resize(ref hits, count * 2);

        closest = default;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance >= distance) continue;
            var candidate = hits[i].collider.transform;
            if (self != null && candidate.IsChildOf(self)) continue;
            if (alsoIgnore != null && candidate.IsChildOf(alsoIgnore)) continue;
            closest = hits[i];
            distance = closest.distance;
        }
        return distance < float.PositiveInfinity;
    }

    private bool IsInsideViewCone(Vector3 worldDir)
    {
        Transform basis = head != null ? head : transform;
        Vector3 forward = basis.forward;

        if (horizontalViewAngleTotal < 359.9f)
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(forward, Vector3.up);
            Vector3 flatDir = Vector3.ProjectOnPlane(worldDir, Vector3.up);

            if (flatForward.sqrMagnitude < 0.0001f) flatForward = transform.forward;
            if (flatDir.sqrMagnitude < 0.0001f) return true;

            float horizontalAngle = Vector3.Angle(flatForward.normalized, flatDir.normalized);
            if (horizontalAngle > horizontalViewAngleTotal * 0.5f) return false;
        }

        Vector3 localDir = basis.InverseTransformDirection(worldDir);
        float verticalAngle = Mathf.Atan2(localDir.y, new Vector2(localDir.x, localDir.z).magnitude) * Mathf.Rad2Deg;

        if (verticalAngle > verticalViewAngleUp) return false;
        if (verticalAngle < -verticalViewAngleDown) return false;

        return true;
    }

    public float DistanceToPlayer()
    {
        if (player == null || self == null) return float.MaxValue;
        return Vector3.Distance(self.position, player.position);
    }

    public Vector3 PlayerPosition()
    {
        return player != null ? player.position : Vector3.zero;
    }

    public Vector3 PlayerAimPoint()
    {
        return player != null ? player.position + Vector3.up * 1.2f : Vector3.zero;
    }

    public bool HasPlayer()
    {
        return player != null;
    }

    private void OnDrawGizmos()
    {
        if (self == null) self = transform;
        if (head == null) head = transform;

        float dist = viewDistance;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, dist);

        Vector3 origin = head.position + Vector3.up * 0.1f;
        float half = horizontalViewAngleTotal * 0.5f;

        Vector3 forward = (head != null ? head.forward : transform.forward);
        Vector3 leftDir = Quaternion.AngleAxis(-half, Vector3.up) * forward;
        Vector3 rightDir = Quaternion.AngleAxis(half, Vector3.up) * forward;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(origin, origin + forward * dist);
        Gizmos.DrawLine(origin, origin + leftDir * dist);
        Gizmos.DrawLine(origin, origin + rightDir * dist);
    }
}
