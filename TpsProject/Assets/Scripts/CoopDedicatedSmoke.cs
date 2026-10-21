#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit opt-in process test. Files coordinate the test, never the game protocol.
public class CoopDedicatedSmoke : MonoBehaviour
{
    private string role, folder, scenario;
    private IEnumerator flow;
    private double deadline;
    private bool failed;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private CoopSessionController Session => CoopSessionController.Instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartTest()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-coopDedicatedSmoke");
        if (index < 0 || index + 1 >= args.Length) return;
        var driver = new GameObject("DedicatedSmoke").AddComponent<CoopDedicatedSmoke>();
        DontDestroyOnLoad(driver.gameObject);
        driver.role = args[index + 1];
        index = Array.IndexOf(args, "-coopTestDir");
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing -coopTestDir");
        driver.folder = args[index + 1];
        Directory.CreateDirectory(driver.folder);
        index = Array.IndexOf(args, "-coopScenario");
        driver.scenario = index >= 0 && index + 1 < args.Length ? args[index + 1] : "full";
        driver.deadline = Time.realtimeSinceStartupAsDouble + 240;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        Application.logMessageReceived += driver.OnLog;
        driver.flow = driver.Run();
    }

    private void OnLog(string message, string trace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) failed = true;
    }

    private void Update()
    {
        if (flow == null) return;
        try
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Timed out: " + role);
            if (flow.MoveNext()) return;
            Require(!failed, "Unity logged an error.");
            Debug.Log("[DedicatedSmoke] PASS " + role + " / " + scenario);
            Mark("pass-" + role);
            flow = null;
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Application.logMessageReceived -= OnLog;
            Debug.LogError("[DedicatedSmoke] FAIL " + role + ": " + exception);
            flow = null;
            Application.Quit(1);
        }
    }

    private void Mark(string name) => File.WriteAllText(Path.Combine(folder, name), "ok");
    private bool Has(string name) => File.Exists(Path.Combine(folder, name));
    private IEnumerator Run()
    {
        while (Session == null) yield return null;
        var steps = role == "server" ? Server() : Client();
        while (steps.MoveNext()) yield return steps.Current;
    }

    private IEnumerator Server()
    {
        while (!Session.Listening || Session.LobbyCount != 2) yield return null;
        Require(Session.Network.IsServer && !Session.Network.IsClient, "Server also acts as client.");
        Require(FindFirstObjectByType<LoginScreenUI>() == null && GameSession.Instance == null, "Server initialized account UI/services.");
        Mark("lobby");
        // Leave time for capacity probes without allowing a third participant in.
        double lobbyUntil = Time.realtimeSinceStartupAsDouble + 12;
        while (Time.realtimeSinceStartupAsDouble < lobbyUntil) yield return null;
        while (!Has("cancelled-a")) yield return null;
        Require(!Session.Started && Session.ReadyCount == 0, "Ready cancellation failed.");
        Mark("ready");
        if (scenario == "loading" || scenario == "timeout")
        {
            if (scenario == "loading")
                while (!Has("left-b")) yield return null;
            else
            {
                while (!Session.Started) yield return null;
                // Expire the production load deadline without a 100-second test wait.
                typeof(CoopSessionController).GetField("loadDeadline", Private).SetValue(Session, Time.realtimeSinceStartupAsDouble - 1);
            }
            while (Session.Busy || !Session.Listening || Session.Started || Session.LobbyCount != 0) yield return null;
            Mark("reset");
            while (!Has("done-a") || !Has("done-b")) yield return null;
            yield break;
        }
        while (CoopMatchController.Instance == null || !CoopMatchController.Instance.Fighting) yield return null;
        var match = CoopMatchController.Instance;
        Require(match.Players.Count == 2 && match.Players.All(p => !p.IsOwner), "Server spawned a local/extra player.");
        Require(CoopPlayer.Local == null && FindObjectsByType<Camera>(FindObjectsSortMode.None).Length == 0 &&
            !FindObjectsByType<ThirdPersonInput>(FindObjectsSortMode.None).Any(p => p.enabled) &&
            FindObjectsByType<Canvas>(FindObjectsSortMode.None).Length == 0, "Server has local presentation/input.");
        foreach (var enemy in FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
        var shooter = match.Players.OrderBy(p => p.OwnerClientId).First();
        // Client A is identified by its reported owner ID, independent of connect order.
        while (!Has("id-a")) yield return null;
        ulong owner = ulong.Parse(File.ReadAllText(Path.Combine(folder, "id-a")));
        shooter = match.Players.Single(p => p.OwnerClientId == owner);
        if (scenario == "authority")
        {
            var checks = CoopAuthorityChecks.Server(folder, shooter);
            while (checks.MoveNext()) yield return checks.Current;
            checks = CoopPredictionChecks.Server(Path.Combine(folder, "prediction"), shooter);
            while (checks.MoveNext()) yield return checks.Current;
        }
        if (scenario == "lag")
        {
            var checks = CoopLagChecks.Server(Path.Combine(folder, "lag"), shooter);
            while (checks.MoveNext()) yield return checks.Current;
        }
        Vector3 initial = shooter.transform.position;
        Mark("move");
        while (!Has("moved-a")) yield return null;
        double until = Time.realtimeSinceStartupAsDouble + 1;
        while (Time.realtimeSinceStartupAsDouble < until) yield return null;
        Debug.Log($"[DedicatedSmoke] Server movement: {initial} -> {shooter.transform.position}");
        Require(Vector3.ProjectOnPlane(shooter.transform.position - initial, Vector3.up).magnitude > 0.4f, "Movement not replicated.");
        var target = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None).First();
        target.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
        target.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(CoopAuthorityChecks.ClearShotPosition(shooter),
            target.transform.rotation, target.transform.localScale);
        Physics.SyncTransforms();
        float hp = target.currentHealth;
        Mark("fire");
        while (!Has("reloaded-a")) yield return null;
        Require(target == null || target.currentHealth < hp, "Server did not apply client shot.");
        Require(shooter.Ammo.Value == shooter.RifleStats.MagazineSize, "Reload did not refill ammo.");
        Debug.Log("[DedicatedSmoke] Movement, client fire and reload passed.");
        while (Time.realtimeSinceStartupAsDouble < until + 5) yield return null;
        uint epoch = shooter.ControlEpoch.Value;
        shooter.TakeDamage(10000, shooter.transform.position, Vector3.forward);
        Require(shooter.Health.Value == 0 && shooter.ControlEpoch.Value != epoch, "Server death/control invalidation failed.");
        epoch = shooter.ControlEpoch.Value;
        foreach (var enemy in FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None))
            enemy.TakeDamage(10000, enemy.transform.position, Vector3.forward, match.Players.First(p => p != shooter));
        Require(shooter.ControlEpoch.Value != epoch, "Reward did not invalidate controls.");
        epoch = shooter.ControlEpoch.Value;
        while (match.Wave.Value < 2 || !match.Fighting) yield return null;
        Require(shooter.Health.Value == shooter.MaxHealth.Value && shooter.CombatStats.Deaths == 1 && shooter.ControlEpoch.Value != epoch, "Revive/control invalidation failed.");
        Require(match.Players.All(p => p.Skills.State.Value.Snapshot().Sum(s => s.level) == 1), "Skill choice was not applied.");
        Require(match.Score.Value > 0, "Score was not awarded.");
        foreach (var enemy in FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
        until = Time.realtimeSinceStartupAsDouble + 6;
        while (Time.realtimeSinceStartupAsDouble < until) yield return null;
        foreach (var player in match.Players) player.TakeDamage(10000, player.transform.position, Vector3.forward);
        while (match.Phase.Value != CoopMatchPhase.GameOver) yield return null;
        Mark("defeat");
        while (!Has("result-a") || !Has("result-b")) yield return null;
        Require(Session.Started && Session.Network.ConnectedClients.Count == 2, "Results were closed before players left.");
        Mark("leave");
        while (!Has("gone-a") || !Has("gone-b") || Session.Busy || !Session.Listening || Session.Started) yield return null;
        Require(Session.LobbyCount == 0 && Session.ReadyCount == 0 && CoopMatchController.Instance == null, "Match cleanup failed.");
        Mark("reconnect");
        while (CoopMatchController.Instance == null || !CoopMatchController.Instance.Fighting) yield return null;
        match = CoopMatchController.Instance;
        Require(match.Wave.Value == 1 && match.Score.Value == 0 && match.Players.Count == 2 &&
            match.Players.All(p => p.CombatStats.Deaths == 0 && p.Skills.State.Value.Snapshot().Length == 0), "Second match retained previous state.");
        Mark("disconnect");
        while (!Has("done-a") || !Has("done-b") || Session.Busy || !Session.Listening || Session.Started) yield return null;
        Require(Session.LobbyCount == 0, "Server did not return to an empty lobby.");
        Debug.Log("[DedicatedSmoke] Skills, revive, defeat, same-process second match and disconnect reset passed.");
    }

    private IEnumerator Client()
    {
        while (!Session.Connected || !Has("lobby")) yield return null;
        File.WriteAllText(Path.Combine(folder, "id-" + role), Session.Network.LocalClientId.ToString());
        if (role == "a")
        {
            // A malformed packet and a request claiming an extra ID must be ignored.
            using (var writer = new FastBufferWriter(9, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)1); writer.WriteValueSafe(999UL);
                Session.Network.CustomMessagingManager.SendNamedMessage("TPS.Ready.6", NetworkManager.ServerClientId, writer);
            }
            Session.ToggleReady();
            while (!Session.LocalReady) yield return null;
            Require(!Session.Started, "One player started the game.");
            Session.ToggleReady();
            while (Session.LocalReady) yield return null;
            Mark("cancelled-a");
        }
        while (!Has("ready")) yield return null;
        if (scenario == "loading" && role == "b")
            Session.Network.SceneManager.OnSceneEvent += LeaveDuringLoad;
        Session.ToggleReady();
        if (scenario == "loading" || scenario == "timeout")
        {
            while (!Has("reset") || Session.Connected || Session.Busy) yield return null;
            Require(SceneManager.GetActiveScene().name == "Login", "Load disconnect did not return to Login.");
            Mark("done-" + role);
            yield break;
        }
        while (CoopPlayer.Local == null || CoopMatchController.Instance == null || !CoopMatchController.Instance.Fighting) yield return null;
        var own = CoopPlayer.Local;
        Require(FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.enabled) == 1 &&
            FindObjectsByType<ThirdPersonInput>(FindObjectsSortMode.None).Count(p => p.enabled) == 1, "Client camera/input isolation failed.");
        if (scenario == "authority" && role == "a")
        {
            var checks = CoopAuthorityChecks.Client(folder, own);
            while (checks.MoveNext()) yield return checks.Current;
            checks = CoopPredictionChecks.Client(Path.Combine(folder, "prediction"), own);
            while (checks.MoveNext()) yield return checks.Current;
        }
        if (scenario == "lag" && role == "a")
        {
            var checks = CoopLagChecks.Client(Path.Combine(folder, "lag"), own);
            while (checks.MoveNext()) yield return checks.Current;
        }
        while (!Has("move")) yield return null;
        if (role == "a")
        {
            Vector3 direction = ClearDirection(own);
            Vector3 initial = own.transform.position;
            double until = Time.realtimeSinceStartupAsDouble + 5;
            while (Time.realtimeSinceStartupAsDouble < until && Vector3.ProjectOnPlane(own.transform.position - initial, Vector3.up).magnitude < 0.8f)
            {
                own.TestMove(direction);
                yield return null;
            }
            own.TestMove(Vector3.zero);
            Debug.Log($"[DedicatedSmoke] Client movement: {initial} -> {own.transform.position}, direction={direction}");
            Mark("moved-a");
            while (!Has("fire")) yield return null;
            bool reload = false, sawReload = false;
            double next = 0;
            while (!sawReload || own.Reloading.Value)
            {
                if (own.Reloading.Value) sawReload = true;
                if (!reload && FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None).Any(e => e.Health.Value < e.MaxHealth.Value))
                {
                    own.TestReload();
                    reload = true;
                }
                if (!reload && Time.realtimeSinceStartupAsDouble >= next)
                {
                    var target = FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None).FirstOrDefault(e => Vector3.Distance(e.transform.position, own.transform.position) < 8);
                    if (target != null)
                    {
                        own.TestFireAt(target.transform.position + Vector3.up);
                    }
                    next = Time.realtimeSinceStartupAsDouble + 0.5;
                }
                yield return null;
            }
            Mark("reloaded-a");
        }
        var match = CoopMatchController.Instance;
        while (match.Phase.Value != CoopMatchPhase.SkillSelection || own.Skills.Offer.Value.Round != 1) yield return null;
        own.Skills.RequestChoice(role == "a" ? 0 : 1);
        while (!Has("defeat") || match.Phase.Value != CoopMatchPhase.GameOver) yield return null;
        Require(match.Wave.Value == 2 && match.Score.Value > 0 && own.Skills.State.Value.Snapshot().Sum(s => s.level) == 1,
            "Client state did not replicate.");
        Mark("result-" + role);
        while (!Has("leave")) yield return null;
        if (role == "b") Session.Leave();
        while (Session.Connected || Session.Busy) yield return null;
        Require(CoopPlayer.Local == null && Time.timeScale == 1 && SceneManager.GetActiveScene().name == "Login", "Client exit cleanup failed.");
        Mark("gone-" + role);
        while (!Has("reconnect")) yield return null;
        string[] endpoint = Session.Endpoint.Split(':');
        Session.JoinDirect(endpoint[0], endpoint[1]);
        while (!Session.Connected) yield return null;
        Session.ToggleReady();
        while (!Has("disconnect") || CoopPlayer.Local == null || !CoopMatchController.Instance.Fighting) yield return null;
        if (role == "a") Session.Leave();
        while (Session.Connected || Session.Busy) yield return null;
        Mark("done-" + role);
    }

    private void LeaveDuringLoad(SceneEvent sceneEvent)
    {
        if (sceneEvent.SceneEventType != SceneEventType.Load || sceneEvent.SceneName != "CoopScene") return;
        Session.Network.SceneManager.OnSceneEvent -= LeaveDuringLoad;
        Session.Leave();
        Mark("left-b");
    }

    private static Vector3 ClearDirection(CoopPlayer player)
    {
        Vector3 origin = player.transform.position;
        for (int i = 0; i < 16; i++)
        {
            Vector3 direction = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
            if (Physics.CapsuleCastAll(origin + Vector3.up * 0.7f, origin + Vector3.up * 1.45f, 0.55f, direction, 1.3f, ~0, QueryTriggerInteraction.Ignore)
                .All(hit => hit.collider.GetComponentInParent<CoopPlayer>() == player)) return direction;
        }
        throw new Exception("No clear movement direction.");
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
#endif
