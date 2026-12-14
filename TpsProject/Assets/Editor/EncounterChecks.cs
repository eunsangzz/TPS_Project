using System;
using System.Linq;
using UnityEngine;

public static class EncounterChecks
{
    public static void RunBatch()
    {
        var catalog = EnemySpawnCatalog.Load();
        if (catalog == null || catalog.Validate() != null) throw new Exception(catalog == null ? "Catalog missing." : catalog.Validate());
        var waves = catalog.challenge.waves;
        if (!waves.Select(w => w.Count).SequenceEqual(new[] { 4, 6, 7, 11, 1 })) throw new Exception("Unexpected demo roster.");
        if (waves[2].Roster(false).Count(r => r == EncounterRole.Charger) != 1 ||
            waves[4].Roster(true).Single() != EncounterRole.Boss) throw new Exception("Missing special enemy.");
        foreach (var w in waves)
            if (w.Roster(true).Length != w.Count + w.coopExtraMelee) throw new Exception("Co-op roster mismatch.");
        var copy = JsonUtility.FromJson<StageDefinition>(JsonUtility.ToJson(catalog.challenge));
        copy.waves[0].clearHealPercent = 25;
        if (copy.Validate() != null || copy.waves[0].ClearHeal(120) != 30) throw new Exception("Invalid clear reward.");
        copy.waves[0].clearHealPercent = -1;
        if (copy.Validate() == null) throw new Exception("Negative reward accepted.");
        copy.waves[0].clearHealPercent = 0;
        copy.waves[4].clearHealPercent = 5;
        if (copy.Validate() == null) throw new Exception("Reward after victory.");
        float held = 0;
        if (MissionRules.Advance(3, true, false, true, 10, ref held) || MissionRules.Advance(3, true, true, false, 10, ref held)
            || !MissionRules.Advance(3, true, true, true, 5, ref held)) throw new Exception("Extraction conditions failed.");
        SpecialEnemyChecks.RunAll();
        SkillRegression.CheckGrowth();
        CoopRulesChecks.RunBatch();
        Debug.Log("[EncounterChecks] PASS catalog, quotas, extraction, skills, co-op rules.");
    }
}
