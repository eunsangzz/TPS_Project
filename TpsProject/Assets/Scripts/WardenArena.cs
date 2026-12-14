using UnityEngine;
using UnityEngine.AI;

public static class WardenArena
{
    // Outside the playable city and its camera range. All peers load the same baked prefab.
    public static readonly Vector3 Center = new(3000, 0, 0);
    public static readonly Vector3 BossSpawn = Center + new Vector3(0, 0.1f, 11);
    public static readonly Quaternion BossFacing = Quaternion.Euler(0, 180, 0);
    public const float IntroSeconds = 4.6f;
    public const float DefeatSeconds = 2.6f;

    public static Vector3 PlayerSpawn(int side = 0) => Center + new Vector3(side * 1.6f, 0.12f, -10);
    public static bool IsFinale(RunMode mode, int wave) => mode == RunMode.Challenge && wave == 5;

    public static GameObject Create()
    {
        var prefab = Resources.Load<GameObject>("WardenArena");
        if (prefab == null) return null;
        var court = Object.Instantiate(prefab, Center, Quaternion.identity);
        if (!CoopLaunch.IsServer) court.AddComponent<WardenCourtEffects>();
        Physics.SyncTransforms();
        if (NavMesh.SamplePosition(BossSpawn, out _, 0.4f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(PlayerSpawn(), out _, 0.4f, NavMesh.AllAreas)) return court;
        Object.Destroy(court);
        return null;
    }
}
