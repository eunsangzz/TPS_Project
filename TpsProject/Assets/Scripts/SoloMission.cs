using UnityEngine;
using UnityEngine.AI;

public static class MissionRules
{
    public const int LastStage = 3;
    public const float Timeout = 150f;
    public const float Radius = 4f;
    public static WaveDefinition Wave(int stage) => stage switch
    {
        1 => new WaveDefinition { melee = 5, ranged = 2, coopExtraMelee = 2, spawnInterval = 0.6f },
        2 => new WaveDefinition { melee = 3, defenders = 1, supports = 1, coopExtraMelee = 2 },
        _ => new WaveDefinition { melee = 5, ranged = 2, chargers = 1, coopExtraMelee = 2 }
    };

    public static Vector3 Position(Vector3 start, int stage)
    {
        var path = new NavMeshPath();
        for (int i = 0; i < 16; i++)
        {
            var direction = Quaternion.Euler(0, 70 * stage + i * 137.5f, 0) * Vector3.forward;
            if (!NavMesh.SamplePosition(start + direction * (16 + stage * 3), out var hit, 5, NavMesh.AllAreas)) continue;
            if (NavMesh.CalculatePath(start, hit.position, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete) return hit.position;
        }
        return start;
    }

    public static bool InRange(Vector3 position, Vector3 zone) => (position - zone).sqrMagnitude <= Radius * Radius;
    private static float Duration(int wave) => wave == 1 ? 12 : wave == 2 ? 3 : 5;
    public static int Percent(int wave, float held) => Mathf.Clamp((int)(100 * held / Duration(wave)), 0, 100);
    public static bool Advance(int wave, bool any, bool all, bool cleared, float dt, ref float held)
    {
        if (any && (wave == 1 || cleared) && (wave != LastStage || all))
            held = Mathf.Min(Duration(wave), held + dt);
        else if (wave != 1) held = 0;
        return cleared && held >= Duration(wave);
    }
}

public class SoloMission : MonoBehaviour
{
    private StageManager stage;
    private Transform player;
    private float held;
    public float Deadline { get; private set; }
    public Vector3 Zone { get; private set; }
    public int Progress => MissionRules.Percent(stage.CurrentStage, held);

    public void Initialize(StageManager owner, Transform target)
    {
        stage = owner;
        player = target;
        gameObject.AddComponent<MissionDisplay>();
    }

    public void Begin(int wave)
    {
        Zone = MissionRules.Position(player.position, wave);
        Deadline = Time.time + MissionRules.Timeout;
        held = 0;
        enabled = true;
    }

    private void Update()
    {
        if (stage.Finished || stage.IsChoosingSkill || player == null || Time.timeScale == 0) return;
        bool inside = MissionRules.InRange(player.position, Zone);
        bool expired = Time.time >= Deadline;
        if (!expired && !MissionRules.Advance(stage.CurrentStage, inside, inside, stage.AllCleared, Time.deltaTime, ref held)) return;
        enabled = false;
        stage.MissionComplete(!expired);
    }
}
