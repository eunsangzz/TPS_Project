using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

[InitializeOnLoad]
public static class CombatRecordRegression
{
    private const string Active = "CombatRecordRegression.Active";
    private static IEnumerator flow;
    private static double deadline;
    private static int lastFrame;
    private static Keyboard keyboard;
    private static bool error;
    static CombatRecordRegression()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Active, false)) return;
            deadline = EditorApplication.timeSinceStartup + 90;
            flow = Checks();
            error = false;
            Application.logMessageReceived += Log;
            EditorApplication.update += Tick;
        };
    }
    public static void RunBatch()
    {
        CheckOffers();
        EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }
    private static void Log(string message, string stack, LogType type)
    { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) error = true; }
    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Combat record regression timed out.");
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            if (flow.MoveNext()) return;
            Require(!error, "Unity logged an error.");
            Debug.Log("[CombatRecordRegression] PASS: attribution, skill pool/caps, solo death/reset, Tab input/modal/focus handling and full skill layout at 720p/1080p.");
            Finish(0);
        }
        catch (Exception exception) { Application.logMessageReceived -= Log; Debug.LogException(exception); Finish(1); }
    }
    private static void Finish(int code)
    {
        if (keyboard != null) InputSystem.RemoveDevice(keyboard);
        Time.timeScale = 1;
        Application.logMessageReceived -= Log;
        EditorApplication.update -= Tick;
        SessionState.SetBool(Active, false);
        EditorApplication.Exit(code);
    }
    private static void CheckOffers()
    {
        var state = new CoopSkillState();
        foreach (PlayerSkill excluded in new[] { PlayerSkill.PowerRounds, PlayerSkill.HeavyStrike, PlayerSkill.RifleUnlock, PlayerSkill.ShotgunUnlock, PlayerSkill.SniperUpgrade })
            Require(!state.Acquire(excluded), "Unsupported skill accepted.");
        for (int stage = 0; stage < 80; stage++)
        {
            var offers = state.RollOffers();
            Require(offers.Length == 3 && offers.Distinct().Count() == 3 && offers.All(state.CanAcquire), "Invalid offers.");
            Require(state.Acquire(offers[0]), "Offer could not be acquired.");
        }
        Require(state.Rifle == 3 && state.Toughness == 3 && state.LifeSteal == 3 && state.Piercing == 1, "Permanent cap/fallback failed.");
        Require(state.RollOffers().All(s => !PlayerSkills.IsPermanentUpgrade(s)), "Capped skill offered again.");
        Require(state.Snapshot().Sum(s => s.level) == 80, "Repeatable skill history lost.");
    }
    private sealed class Actor : ICombatStatsOwner
    {
        private CombatStatsSnapshot value;
        public CombatStatsSnapshot CombatStats => value;
        public void CreditKill() => value.Kills++;
        public void CreditAssist() => value.Assists++;
    }
    private static EnemyHealth Target()
    {
        var target = new GameObject("AttributionFixture").AddComponent<EnemyHealth>();
        target.DespawnExternally = true;
        target.regenPerSecond = 0;
        return target;
    }
    private static IEnumerator Checks()
    {
        for (int i = 0; i < 10; i++) yield return null;
        foreach (var ai in UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
        { ai.enabled = false; ai.GetComponent<EnemyCombat>().enabled = false; }
        var player = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
        player.GrantInvulnerability(90);
        var stats = player.GetComponent<SoloCombatStats>();
        Require(stats != null && CombatRecordUI.Instance != null, "Solo record was not installed.");
        var a = new Actor(); var b = new Actor();
        var enemy = Target();
        enemy.TakeDamage(1, Vector3.zero, Vector3.forward, a);
        enemy.currentHealth = enemy.maxHealth; // Regeneration must not erase contribution.
        typeof(EnemyHealth).GetField("lastHitTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(enemy, Time.time - 100);
        enemy.TakeDamage(200, Vector3.zero, Vector3.forward, b);
        enemy.TakeDamage(200, Vector3.zero, Vector3.forward, b);
        Require(a.CombatStats.Assists == 1 && a.CombatStats.Kills == 0 && b.CombatStats.Kills == 1 && b.CombatStats.Assists == 0, "Final hit / persistent contribution / deduplication failed.");
        var unknown = Target();
        unknown.TakeDamage(1, Vector3.zero, Vector3.forward, a);
        unknown.ApplyDamage(200);
        Require(a.CombatStats.Assists == 1 && a.CombatStats.Kills == 0, "Unattributed removal awarded credit.");
        var ownTarget = Target();
        ownTarget.TakeDamage(float.NaN, Vector3.zero, Vector3.forward, stats);
        Require(ownTarget.currentHealth == ownTarget.maxHealth, "Invalid damage changed health.");
        ownTarget.TakeDamage(200, Vector3.zero, Vector3.forward, stats);
        Require(stats.CombatStats.Kills == 1 && stats.CombatStats.Assists == 0, "Solo kill not recorded.");
        var skills = player.GetComponent<PlayerSkills>();
        foreach (PlayerSkill skill in Enum.GetValues(typeof(PlayerSkill)))
            for (int i = 0; i < 3 && skills.CanAcquire(skill); i++) skills.Acquire(skill);
        var ui = CombatRecordUI.Instance;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        ui.SendMessage("OnApplicationFocus", true);
        Cursor.lockState = CursorLockMode.Locked;
        keyboard = InputSystem.AddDevice<Keyboard>();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
        InputSystem.Update();
        for (int i = 0; i < 3; i++) yield return null;
        Require(ui.IsOpen && Time.timeScale == 1, $"Holding Tab did not open record: held={CombatRecordUI.Held}, focus={Application.isFocused}, time={Time.timeScale}, cursor={Cursor.lockState}.");
        Capture("TabRecord-720", 1280, 720);
        Capture("TabRecord-1080", 1920, 1080);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        InputSystem.Update();
        for (int i = 0; i < 3; i++) yield return null;
        Require(!ui.IsOpen, "Tab release did not close record.");
        var cameraController = player.GetComponent<ThirdPersonShooter>().ShooterCamera.GetComponentInParent<ThirdPersonCamera>();
        typeof(ThirdPersonCamera).GetMethod("LockCursor", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cameraController, new object[] { false });
        ui.Refresh(true); Require(!ui.IsOpen, "Escape cursor menu did not hide record.");
        typeof(ThirdPersonCamera).GetMethod("LockCursor", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cameraController, new object[] { true });
        ui.SendMessage("OnApplicationFocus", false);
        ui.Refresh(true); Require(!ui.IsOpen, "Unfocused record remained visible.");
        ui.SendMessage("OnApplicationFocus", true);
        var choice = new GameObject("SkillChoiceFixture", typeof(RectTransform)).AddComponent<SkillSelectionUI>();
        Require(choice.Show(skills, 1, () => { }), "Solo selection failed.");
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
        InputSystem.Update();
        for (int i = 0; i < 20; i++) yield return null;
        // EditorApplication.update reads the Editor buffer; switch to the runtime input update.
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
        InputSystem.Update();
        keyboard.MakeCurrent();
        ui.Refresh(CombatRecordUI.Held);
        typeof(SkillSelectionUI).GetField("openedAt", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(choice, Time.unscaledTime - 1);
        Require(ui.IsOpen && !choice.TryChoose(0), $"Hidden skill choice: record={ui.IsOpen}, held={CombatRecordUI.Held}, selection={choice.IsOpen}.");
        choice.Cancel();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        InputSystem.Update();
        typeof(PlayerHealth).GetField("invulnerableUntil", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, -1f);
        player.TakeDamage(10000); player.TakeDamage(10000);
        Require(stats.CombatStats.Deaths == 1, "Duplicate solo death counted.");
        ui.Refresh(true); Require(ui.IsOpen, "Record unavailable on result screen.");
        var fresh = new GameObject("FreshRun", typeof(PlayerHealth)).GetComponent<SoloCombatStats>();
        Require(fresh.CombatStats.Equals(default), "New run did not reset statistics.");
    }
    private static void Capture(string name, int width, int height)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var camera = Camera.main;
        var target = new RenderTexture(width, height, 24);
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
        var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.renderMode == RenderMode.ScreenSpaceOverlay && c.isActiveAndEnabled).ToArray();
        try
        {
            foreach (var canvas in canvases) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 0.5f; }
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            camera.Render(); RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
            System.IO.File.WriteAllBytes("Logs/" + name + ".png", pixels.EncodeToPNG());
        }
        finally
        {
            foreach (var canvas in canvases) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null; }
            camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
            target.Release(); UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(pixels);
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
