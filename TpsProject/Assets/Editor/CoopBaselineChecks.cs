using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CoopBaselineChecks
{
    private const string Active = "CoopBaselineChecks.Active";
    private static IEnumerator checks;
    private static double deadline;
    private static int frame;

    static CoopBaselineChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Active, false)) return;
            checks = Check();
            deadline = EditorApplication.timeSinceStartup + 90;
            EditorApplication.update += Tick;
        };
    }

    public static void RunBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Baseline Play check timed out.");
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (checks.MoveNext()) return;
            Debug.Log("[CoopBaseline] PASS: MainScene Play, player/camera/motor, shot ammo consumption, enemy damage and stage spawn.");
            Finish(0);
        }
        catch (Exception exception) { Debug.LogException(exception); Finish(1); }
    }

    private static void Finish(int code)
    {
        EditorApplication.update -= Tick;
        SessionState.SetBool(Active, false);
        EditorApplication.Exit(code);
    }

    private static IEnumerator Check()
    {
        for (int i = 0; i < 10; i++) yield return null;
        var player = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
        var shooter = UnityEngine.Object.FindFirstObjectByType<ThirdPersonShooter>();
        var stage = UnityEngine.Object.FindFirstObjectByType<StageManager>();
        if (player == null || shooter == null || stage == null || stage.CurrentStage != 1)
            throw new Exception("Solo scene failed to initialize.");
        if (shooter.ShooterCamera == null || player.GetComponent<ThirdPersonMotor>() == null)
            throw new Exception("Player camera/motor missing.");
        player.GrantInvulnerability(60);
        var enemies = UnityEngine.Object.FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        if (enemies.Length == 0) throw new Exception("No stage enemies spawned.");
        var enemy = enemies[0];
        float before = enemy.currentHealth;
        enemy.ApplyDamage(1);
        if (enemy.currentHealth != before - 1) throw new Exception("Enemy damage failed.");
        var runtime = (WeaponRuntime)typeof(ThirdPersonShooter).GetField("runtime", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shooter);
        int ammo = runtime.AmmoInMag;
        typeof(ThirdPersonShooter).GetMethod("ShootOnce", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(shooter, null);
        if (runtime.AmmoInMag != ammo - 1) throw new Exception("Shot did not consume ammo.");
    }
}
