using System;
using System.Collections.Generic;
using UnityEngine;

public enum RunMode : byte { Survival, Challenge, Mission }
public enum EncounterRole : byte { Melee, Ranged, Charger, Boss, Defender, Support }

public static class RunSelection
{
    public static RunMode Selected;
    public static int PreviewWave;
    public static int StressCount;
    public static bool Invincible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Selected = RunMode.Survival;
        PreviewWave = StressCount = 0;
        Invincible = false;
        if (!Debug.isDebugBuild) return;
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-runMode");
        if (i >= 0 && i + 1 < args.Length && Enum.TryParse(args[i + 1], true, out RunMode mode) &&
            Enum.IsDefined(typeof(RunMode), mode)) Selected = mode;
    }
}

[Serializable]
public class EnemyDefinition
{
    public EncounterRole role;
    public GameObject soloPrefab, coopPrefab;
    [Min(1)] public float health;
    [Min(0.1f)] public float speed;
    [Min(0)] public float damage;
    public EnemyType Type => role == EncounterRole.Ranged || role == EncounterRole.Support ? EnemyType.Ranged : EnemyType.Melee;
}

[Serializable]
public class WaveDefinition
{
    [Min(0)] public int melee, ranged, chargers, bosses, defenders, supports;
    [Min(0)] public float spawnInterval;
    [Min(0)] public int coopExtraMelee;
    [Tooltip("Heal living players on wave clear, before skill selection. Leave at zero for the boss.")]
    [Range(0, 100)] public int clearHealPercent;
    public float ClearHeal(float maximum) => maximum * clearHealPercent / 100f;
    public int Count => melee + ranged + chargers + bosses + defenders + supports;
    public EncounterRole[] Roster(bool coop)
    {
        var roster = new List<EncounterRole>(Count + (coop ? coopExtraMelee : 0));
        void Add(EncounterRole role, int count) { for (int i = 0; i < count; i++) roster.Add(role); }
        Add(EncounterRole.Melee, melee + (coop ? coopExtraMelee : 0));
        Add(EncounterRole.Ranged, ranged);
        Add(EncounterRole.Charger, chargers);
        Add(EncounterRole.Defender, defenders);
        Add(EncounterRole.Support, supports);
        Add(EncounterRole.Boss, bosses);
        return roster.ToArray();
    }
}

[Serializable]
public class StageDefinition
{
    public WaveDefinition[] waves;
    [Range(1, 3)] public float coopHealthScale = 1.35f;

    public string Validate()
    {
        if (waves == null || waves.Length != 5) return "Five waves required.";
        for (int i = 0; i < waves.Length; i++)
        {
            var w = waves[i];
            if (w == null || w.melee < 0 || w.ranged < 0 || w.chargers < 0 || w.defenders < 0 ||
                w.supports < 0 || w.coopExtraMelee < 0 || w.Count < 1 || w.Count + w.coopExtraMelee > 100 ||
                !float.IsFinite(w.spawnInterval) || w.spawnInterval < 0 || w.spawnInterval > 10)
                return $"Invalid roster or interval in wave {i + 1}.";
            if (w.clearHealPercent < 0 || w.clearHealPercent > 100 || (i == 4 && w.clearHealPercent != 0))
                return $"Invalid clear reward in wave {i + 1}. Only waves 1-4 can heal surviving players.";
            if (w.bosses != (i == 4 ? 1 : 0) || (i == 4 && w.Count + w.coopExtraMelee != 1))
                return "Only the last wave starts with a boss, alone.";
        }
        return null;
    }
}

[CreateAssetMenu(menuName = "TPS/Enemy Spawn Catalog")]
public class EnemySpawnCatalog : ScriptableObject
{
    public EnemyDefinition[] enemies;
    public StageDefinition challenge;
    public static EnemySpawnCatalog Load() => Resources.Load<EnemySpawnCatalog>("EncounterCatalog");
    public EnemyDefinition Get(EncounterRole role) => Array.Find(enemies, e => e != null && e.role == role);

    public string Validate()
    {
        if (enemies == null || enemies.Length != Enum.GetValues(typeof(EncounterRole)).Length)
            return "One definition per enemy role is required.";
        foreach (EncounterRole role in Enum.GetValues(typeof(EncounterRole)))
        {
            var d = Get(role);
            if (d == null || !d.soloPrefab || !d.coopPrefab || !d.coopPrefab.GetComponent<CoopEnemy>() ||
                !(d.health > 0 && d.speed > 0 && d.damage >= 0) || !float.IsFinite(d.health + d.speed + d.damage))
                return $"Invalid definition or prefab for {role}.";
        }
        if (challenge == null || !(challenge.coopHealthScale >= 1 && challenge.coopHealthScale <= 3))
            return "Invalid challenge settings.";
        return challenge.Validate();
    }
}
