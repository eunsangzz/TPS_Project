using UnityEngine;

public static class CoopRules
{
    public const int MaxPlayers = 2;
    public const int KillScore = 100;
    public const ushort Protocol = 12;

    public static bool ValidDirection(Vector3 direction) =>
        float.IsFinite(direction.x) && float.IsFinite(direction.y) && float.IsFinite(direction.z) &&
        direction.sqrMagnitude > 0.5f && direction.sqrMagnitude < 1.5f;

    public static bool CanFire(bool fighting, float health, int ammo, bool reloading,
        double now, double nextShot, uint sequence, uint previousSequence) =>
        fighting && health > 0 && ammo > 0 && !reloading && now >= nextShot && sequence > previousSequence;
}
