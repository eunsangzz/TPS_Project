using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class ChallengePlayChecks
{
    private const string Key = "TPS.ChallengeTest";
    private static IEnumerator run;
    private static int frame;
    private static double deadline;

    static ChallengePlayChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            SessionState.SetBool(Key, false);
            EditorApplication.LockReloadAssemblies();
            run = Check();
            deadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update += Tick;
        };
    }

    public static void RunBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity");
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Prepare()
    {
        if (!SessionState.GetBool(Key, false)) return;
        RunSelection.Selected = Array.IndexOf(Environment.GetCommandLineArgs(), "-missionTest") >= 0 ? RunMode.Mission : RunMode.Challenge;
        RunSelection.Invincible = true;
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Encounter timed out.");
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (run.MoveNext()) return;
            Debug.Log("[ChallengePlay] PASS " + RunSelection.Selected + ": complete sequence, rewards and final result.");
            EditorApplication.UnlockReloadAssemblies();
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.UnlockReloadAssemblies(); EditorApplication.Exit(1); }
    }

    private static IEnumerator Check()
    {
        yield return null;
        var manager = UnityEngine.Object.FindAnyObjectByType<StageManager>();
        var player = UnityEngine.Object.FindAnyObjectByType<PlayerHealth>();
        bool mission = RunSelection.Selected == RunMode.Mission;
        if (manager == null || player == null || manager.Mode != (mission ? RunMode.Mission : RunMode.Challenge))
            throw new Exception("Missing run setup.");
        int last = mission ? 3 : 5;
        for (int wave = 1; wave <= last; wave++)
        {
            var expected = manager.WaveFor(manager.Mode, wave);
            while (manager.Living.Count < expected.Count) yield return null;
            yield return null;
            if (manager.CurrentStage != wave || manager.Living.Count != expected.Count) throw new Exception("Roster mismatch.");
            var roles = manager.Living.Select(h => h.TryGetComponent<SpecialEnemy>(out var e) ? e.Role :
                h.GetComponent<EnemyAI>().enemyType == EnemyType.Ranged ? EncounterRole.Ranged : EncounterRole.Melee);
            if (!roles.OrderBy(x => x).SequenceEqual(expected.Roster(false).OrderBy(x => x))) throw new Exception("Role mismatch.");
            Debug.Log($"[ChallengePlay] Wave {wave}: {expected.Count} enemies.");
            if (mission)
            {
                var body = player.GetComponent<CharacterController>();
                body.enabled = false;
                player.transform.position = manager.GetComponent<SoloMission>().Zone + Vector3.up * 0.1f;
                body.enabled = true;
            }
            if (!mission && wave == last)
            {
                var boss = manager.Living.Single();
                var special = boss.GetComponent<SpecialEnemy>();
                if (!WardenArrival.Playing || special.State.Move != SpecialMove.Arrival ||
                    Vector3.Distance(player.transform.position, WardenArena.PlayerSpawn()) > 0.4f)
                    throw new Exception("Chapel court transition failed.");
                boss.ApplyDamage(12);
                float limit = Time.time + WardenArena.IntroSeconds + 1;
                while (WardenArrival.Playing || special.State.Move == SpecialMove.Arrival)
                {
                    if (boss.currentHealth != boss.maxHealth || Time.time > limit ||
                        Vector3.Distance(boss.transform.position, WardenArena.BossSpawn) > 0.4f)
                        throw new Exception("Boss moved, took damage or failed to finish arrival.");
                    yield return null;
                }
                Debug.Log("[ChallengePlay] Chapel court and arrival passed.");
                foreach (var role in new[] { EncounterRole.Defender, EncounterRole.Support })
                {
                    boss.ApplyDamage(boss.maxHealth * (role == EncounterRole.Defender ? 0.51f : 0.25f));
                    float deadline = Time.time + 10;
                    while (!manager.Living.Any(h => h.GetComponent<SpecialEnemy>().Role == role))
                    {
                        if (Time.time >= deadline) throw new Exception($"Missing {role} in boss phase.");
                        yield return null;
                    }
                    var ally = manager.Living.Single(h => h.GetComponent<SpecialEnemy>().Role == role);
                    if (Vector3.Distance(ally.transform.position, boss.transform.position) >= 15f ||
                        Vector3.Distance(ally.transform.position, player.transform.position) < 7.5f)
                        throw new Exception("Boss reinforcement placement.");
                }
                if (manager.Living.Count != 3) throw new Exception("Unexpected reinforcement count.");
                boss.ApplyDamage(100000);
                break;
            }
            foreach (var health in manager.Living.ToArray())
            {
                for (int hit = 0; hit < 3 && !health.IsDead; hit++) health.ApplyDamage(100000);
            }
            if (wave == last) break;
            while (!manager.IsChoosingSkill) yield return null;
            float ready = Time.unscaledTime + 0.3f;
            while (Time.unscaledTime < ready) yield return null;
            if (!UnityEngine.Object.FindAnyObjectByType<SkillSelectionUI>().TryChoose(0)) throw new Exception("Reward failed.");
        }
        while (UnityEngine.Object.FindAnyObjectByType<RunResultUI>() == null) yield return null;
        if (!manager.Finished || player.IsDead || manager.IsChoosingSkill || !manager.AllCleared ||
            player.GetComponent<PlayerSkills>().SelectionCount != last - 1) throw new Exception("Bad victory state.");
    }
}
