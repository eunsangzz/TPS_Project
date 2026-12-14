#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;

// Opt-in development executable checks. No test controls exist in release builds.
public class CoopSmokeDriver : MonoBehaviour
{
    public static bool Running { get; private set; }
    private bool host;
    private double deadline;
    private IEnumerator flow;
    private bool failed;
    private bool relay;
    private string codeFile;
    private string disconnectRole;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoRun()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-coopSmoke");
        if (index < 0 || index + 1 >= args.Length) return;
        var driver = new GameObject("CoopSmokeDriver").AddComponent<CoopSmokeDriver>();
        DontDestroyOnLoad(driver.gameObject);
        driver.host = args[index + 1] == "host";
        int disconnectIndex = Array.IndexOf(args, "-coopDisconnectDuringSelection");
        if (disconnectIndex >= 0 && disconnectIndex + 1 < args.Length) driver.disconnectRole = args[disconnectIndex + 1];
        int codeIndex = Array.IndexOf(args, "-coopCodeFile");
        driver.relay = codeIndex >= 0 && codeIndex + 1 < args.Length;
        if (driver.relay) driver.codeFile = args[codeIndex + 1];
        Running = true;
        driver.deadline = Time.realtimeSinceStartupAsDouble + 300;
        driver.flow = driver.Checks();
        Application.logMessageReceived += driver.OnLog;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
    }

    private void OnLog(string condition, string trace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) failed = true;
    }

    private void Update()
    {
        if (flow == null) return;
        try
        {
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Two-process smoke test timed out.");
            if (flow.MoveNext()) return;
            if (failed) throw new Exception("Unity reported an error during the smoke test.");
            Debug.Log($"[CoopSmoke] PASS {(host ? "host" : "client")}: two players, wave state, damage/respawn and clean session end.");
            flow = null;
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Application.logMessageReceived -= OnLog;
            Debug.LogError("[CoopSmoke] FAIL " + exception);
            flow = null;
            Application.Quit(1);
        }
    }

    private IEnumerator Checks()
    {
        CoopSessionController.Open();
        var session = CoopSessionController.Instance;
        if (relay)
        {
            var signIn = GameSession.GetOrCreate().AuthClient.UseSmokeSession(Environment.GetEnvironmentVariable("TPS_COOP_TEST_TOKEN"));
            while (!signIn.IsCompleted) yield return null;
            signIn.GetAwaiter().GetResult();
        }
        if (!relay) session.StartLocalTest(host, 17877);
        else if (host)
        {
            session.CreateRoom();
            while (session.Busy) yield return null;
            Require(session.Connected, "Relay host failed: " + session.Status);
            System.IO.File.WriteAllText(codeFile + ".writing", session.Code);
            System.IO.File.Move(codeFile + ".writing", codeFile);
        }
        else
        {
            while (!System.IO.File.Exists(codeFile)) yield return null;
            session.JoinRoom(System.IO.File.ReadAllText(codeFile));
            while (session.Busy) yield return null;
            Require(session.Connected, "Relay client failed: " + session.Status);
        }
        while (!session.Connected) yield return null;
        if (host)
        {
            while (!session.CanStart) yield return null;
            session.StartMatch();
        }
        while (CoopMatchController.Instance == null || CoopPlayer.Local == null ||
            (!CoopMatchController.Instance.Fighting && (string.IsNullOrEmpty(disconnectRole) || CoopMatchController.Instance.Phase.Value != CoopMatchPhase.SkillSelection))) yield return null;
        var match = CoopMatchController.Instance;
        while (match.Players.Count != 2) yield return null;
        Require(FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.enabled) == 1, "Exactly one camera must be enabled.");
        Require(FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(c => c.enabled) == 1, "Exactly one audio listener must be enabled.");
        Require(FindObjectsByType<ThirdPersonInput>(FindObjectsSortMode.None).Count(c => c.enabled) == 1, "Remote input must be disabled.");
        Require(FindFirstObjectByType<PlayerHUD>() == null, "Solo score HUD leaked into the cooperative scene.");
        Debug.Log("[CoopSmoke] Both players spawned; local camera/input isolation passed.");
        Require(Vector3.ProjectOnPlane(match.Players[0].transform.position - match.Players[1].transform.position, Vector3.up).magnitude > 1.2f, "Players spawned overlapping.");

        if (!string.IsNullOrEmpty(disconnectRole))
        {
            if (host)
                foreach (var enemy in FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None)) enemy.ApplyDamage(10000);
            while (match.Phase.Value != CoopMatchPhase.SkillSelection) yield return null;
            double until = Time.realtimeSinceStartupAsDouble + 2;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            if ((disconnectRole == "host") == host) session.Leave();
            while (session.Connected || session.Busy || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Login") yield return null;
            Require(CoopPlayer.Local == null && Time.timeScale == 1, "Selection disconnect did not clean local state.");
            Require(FindObjectsByType<SkillSelectionUI>(FindObjectsSortMode.None).Length == 0, "Selection UI survived disconnect.");
            Debug.Log("[CoopSmoke] Disconnect during selection cleaned UI and match on both peers: " + disconnectRole);
            if (host && relay && System.IO.File.Exists(codeFile)) System.IO.File.Delete(codeFile);
            yield break;
        }

        int authorityIndex = Array.IndexOf(Environment.GetCommandLineArgs(), "-coopAuthorityDir");
        if (authorityIndex >= 0)
        {
            string folder = Environment.GetCommandLineArgs()[authorityIndex + 1];
            var checks = host ? CoopAuthorityChecks.Server(folder, match.Players.First(p => !p.IsOwner)) :
                CoopAuthorityChecks.Client(folder, CoopPlayer.Local);
            while (checks.MoveNext()) yield return checks.Current;
            checks = host ? CoopPredictionChecks.Server(System.IO.Path.Combine(folder, "prediction"), match.Players.First(p => !p.IsOwner)) :
                CoopPredictionChecks.Client(System.IO.Path.Combine(folder, "prediction"), CoopPlayer.Local);
            while (checks.MoveNext()) yield return checks.Current;
        }

        int lagIndex = Array.IndexOf(Environment.GetCommandLineArgs(), "-coopLagDir");
        if (lagIndex >= 0)
        {
            string folder = Environment.GetCommandLineArgs()[lagIndex + 1];
            var checks = host ? CoopLagChecks.Server(folder, match.Players.First(p => !p.IsOwner)) :
                CoopLagChecks.Client(folder, CoopPlayer.Local);
            while (checks.MoveNext()) yield return checks.Current;
        }
        if (host)
        {
            foreach (var enemy in FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
            var remote = match.Players.First(p => !p.IsOwner);
            Vector3 initialRemote = remote.transform.position;
            double until = Time.realtimeSinceStartupAsDouble + 4;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            Debug.Log($"[CoopSmoke] Owner movement: {initialRemote} -> {remote.transform.position}");
            Require(Vector3.ProjectOnPlane(initialRemote - remote.transform.position, Vector3.up).magnitude > 0.5f, "Owner movement was not replicated to the host.");
            var target = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None).First();
            Vector3 near = CoopAuthorityChecks.ClearShotPosition(remote);
            // Test placement must not be reprojected by NavMeshAgent into a grave/wall.
            target.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            target.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(near, target.transform.rotation, target.transform.localScale);
            Physics.SyncTransforms();
            Debug.Log($"[CoopSmoke] Fire fixture: remote={remote.transform.position}, target={near}, muzzle={remote.GetComponentInChildren<WeaponVFX>().MuzzlePosition}");
            float hp = target.currentHealth;
            until = Time.realtimeSinceStartupAsDouble + 12;
            while (target.currentHealth >= hp && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(target.currentHealth < hp, "Client fire RPC did not damage the server enemy.");
            Debug.Log("[CoopSmoke] Client fire was validated and applied by the host.");
            Capture();
            until = Time.realtimeSinceStartupAsDouble + 8;
            while (!remote.Reloading.Value && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(remote.Reloading.Value, "Client reload request did not reach the host.");
            while (remote.Reloading.Value && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(remote.Ammo.Value == remote.rifle.magazineSize, "Server reload did not refill the magazine.");
            float teammateHealth = remote.Health.Value;
            var own = CoopPlayer.Local;
            own.TestFireAt(remote.transform.position + Vector3.up);
            until = Time.realtimeSinceStartupAsDouble + 0.2;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(remote.Health.Value == teammateHealth, "Friendly fire changed teammate health.");
            Debug.Log("[CoopSmoke] Owner movement, client reload and friendly-fire exclusion passed.");
            remote.TakeDamage(1000, remote.transform.position, Vector3.forward);
            Require(remote.Health.Value == 0, "Server death failed.");
            int score = 0;
            for (int wave = 1; wave <= 3; wave++)
            {
                while (!match.Fighting || match.Wave.Value != wave) yield return null;
                var enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None).Where(e => !e.IsDead).ToArray();
                for (int i = 0; i < enemies.Length; i++)
                {
                    var killer = i % 2 == 0 ? own : remote;
                    var assistant = i % 2 == 0 ? remote : own;
                    enemies[i].TakeDamage(1, enemies[i].transform.position, Vector3.forward, assistant);
                    enemies[i].TakeDamage(10000, enemies[i].transform.position, Vector3.forward, killer);
                    enemies[i].TakeDamage(10000, enemies[i].transform.position, Vector3.forward, killer);
                }
                score += enemies.Length * CoopRules.KillScore;
                Require(match.Score.Value == score, "Duplicate kill score.");
                Require(match.Enemies.Value == 0, "Enemy count did not reach zero.");
                Require(own.CombatStats.Kills + remote.CombatStats.Kills == score / CoopRules.KillScore, "Individual kills differed from team kills.");
                Require(own.CombatStats.Assists + remote.CombatStats.Assists == score / CoopRules.KillScore, "Contributions were not credited once, including the dead assistant.");
                Require(match.Phase.Value == CoopMatchPhase.SkillSelection && Time.timeScale == 1, "Skill selection paused the game or did not open.");
                Require(!own.Skills.TryChoose(wave - 1, 0) && !own.Skills.TryChoose(wave, 3), "Invalid choice accepted.");
                yield return null;
                if (wave == 1) { Capture("CoopSkills"); CaptureRecord("CoopRecordEmpty"); }
                if (wave <= 2)
                {
                    own.Skills.RequestChoice(0);
                    Require(own.Skills.Selected.Value && !own.Skills.TryChoose(wave, 0), "Duplicate choice was applied.");
                }
                // Wave 1: both select early. Wave 2: client times out. Wave 3: both time out.
                double choiceStarted = Time.realtimeSinceStartupAsDouble;
                while (match.Phase.Value == CoopMatchPhase.SkillSelection) yield return null;
                if (wave >= 2) Require(Time.realtimeSinceStartupAsDouble - choiceStarted >= 28, "Automatic selection fired before the 30-second deadline.");
                Require(own.Skills.State.Value.Snapshot().Sum(s => s.level) == wave && remote.Skills.State.Value.Snapshot().Sum(s => s.level) == wave, "Reward count differs from completed waves.");
                if (wave < 3)
                {
                    while (match.Wave.Value == wave) yield return null;
                    Require(remote.Health.Value == remote.MaxHealth.Value && remote.CombatStats.Deaths == 1, "Revive health or cumulative deaths incorrect.");
                    foreach (var enemy in FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
                }
            }
            while (match.Wave.Value < 4) yield return null;
            foreach (var enemy in FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
            CaptureRecord("CoopRecordSkills");
            VerifySkillEffects(own, match);
            until = Time.realtimeSinceStartupAsDouble + 4;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            foreach (var player in match.Players) player.TakeDamage(1000, player.transform.position, Vector3.forward);
            while (match.Phase.Value != CoopMatchPhase.GameOver) yield return null;
            Require(own.CombatStats.Deaths == 1 && remote.CombatStats.Deaths == 2, "Deaths were duplicated or lost at revival.");
            Debug.Log("[CoopSmoke] Three waves, duplicate death protection, revive and team defeat passed.");
            until = Time.realtimeSinceStartupAsDouble + 3;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            session.Leave();
        }
        else
        {
            var own = CoopPlayer.Local;
            double nextShot = 0;
            uint sequence = 0;
            bool requestedReload = false;
            bool sawDeath = false;
            bool sawRevive = false;
            int chosenRound = 0;
            Vector3 moveDirection = ClearMoveDirection(own);
            Vector3 beforeMoving = own.transform.position;
            double movingUntil = Time.realtimeSinceStartupAsDouble + 0.45;
            while (match != null && match.Phase.Value != CoopMatchPhase.GameOver)
            {
                if (Time.realtimeSinceStartupAsDouble < movingUntil)
                    own.TestMove(moveDirection);
                else if (beforeMoving != Vector3.zero)
                {
                    own.TestMove(Vector3.zero);
                    Debug.Log($"[CoopSmoke] Client movement: {beforeMoving} -> {own.transform.position}, direction={moveDirection}");
                    beforeMoving = Vector3.zero;
                }
                if (own.Health.Value <= 0) sawDeath = true;
                if (sawDeath && own.Health.Value > 0) sawRevive = true;
                if (match.Phase.Value == CoopMatchPhase.SkillSelection && match.Wave.Value == 1 &&
                    own.Skills.Offer.Value.Round == 1 && chosenRound == 0)
                {
                    Require(own.Skills.Offer.Value.Choices.Distinct().Count() == 3, "Client received duplicate offers.");
                    chosenRound = 1;
                    own.Skills.RequestChoice(1);
                }
                if (sequence > 0 && !requestedReload && own.Ammo.Value < own.rifle.magazineSize &&
                    FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None).Any(e => e.Health.Value < e.MaxHealth.Value))
                {
                    requestedReload = true;
                    own.TestReload();
                }
                if (!requestedReload && match.Wave.Value == 1 && own.CanAct && Time.realtimeSinceStartupAsDouble >= nextShot)
                {
                    var target = FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None).FirstOrDefault(e => Vector3.Distance(e.transform.position, own.transform.position) < 8);
                    if (target != null)
                    {
                        nextShot = Time.realtimeSinceStartupAsDouble + 0.4;
                        sequence++;
                        own.TestFireAt(target.transform.position + Vector3.up);
                    }
                }
                yield return null;
            }
            Require(match != null && match.Wave.Value == 4, "Client did not observe three complete waves.");
            Require(sawDeath && sawRevive, "Client did not observe death and revive.");
            Require(match.Score.Value > 0, "Team score was not replicated.");
            Require(match.Players.Sum(p => p.CombatStats.Kills) == match.Score.Value / CoopRules.KillScore, "Client K/D/A was not synchronized.");
            Require(own.CombatStats.Deaths == 2 && own.Skills.State.Value.Snapshot().Sum(s => s.level) == 3, "Client skill/death state missing.");
            CaptureRecord("CoopClientRecord");
            Capture();
            Debug.Log("[CoopSmoke] Client observed health, revive, wave and score replication.");
            while (session.Connected) yield return null;
        }
        while (session.Busy || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Login") yield return null;
        Require(Time.timeScale == 1, "Session exit paused the application.");
        Require(CoopPlayer.Local == null, "Local player reference survived disconnect.");
        if (host && relay && System.IO.File.Exists(codeFile)) System.IO.File.Delete(codeFile);
    }

    private void CaptureRecord(string name)
    {
        var record = CombatRecordUI.Instance;
        record.SendMessage("OnApplicationFocus", true);
        record.Refresh(true);
        Require(record.IsOpen, "Record overlay failed to open.");
        Require(Time.timeScale == 1, "Record overlay paused cooperative play.");
        Capture(name);
        record.Refresh(false);
        Require(!record.IsOpen, "Record overlay did not close.");
    }

    private void VerifySkillEffects(CoopPlayer player, CoopMatchController match)
    {
        var skills = player.Skills;
        var oldState = skills.State.Value;
        var oldOffer = skills.Offer.Value;
        float oldHealth = player.Health.Value, oldMax = player.MaxHealth.Value;
        int oldAmmo = player.Ammo.Value, oldReserve = player.Reserve.Value;
        double oldDeadline = match.SelectionDeadline.Value;
        match.Phase.Value = CoopMatchPhase.SkillSelection;
        skills.ClearEffects();
        skills.State.Value = default;
        match.SelectionDeadline.Value = player.NetworkManager.ServerTime.Time + 30;
        skills.BeginSelection(match.Wave.Value);
        var original = skills.Offer.Value;
        skills.RequestReroll();
        var replacement = skills.Offer.Value;
        Require(replacement.Rerolled && replacement.First != original.First && replacement.Choices.Distinct().Count() == 3,
            "Server did not replace the first card with a valid reroll.");
        typeof(CoopPlayerSkills).GetMethod("RerollRpc", Private).Invoke(skills, new object[] { match.Wave.Value });
        typeof(CoopPlayerSkills).GetMethod("ChooseRpc", Private).Invoke(skills, new object[] { match.Wave.Value, 0, false });
        Require(skills.Offer.Value.Equals(replacement) && !skills.Selected.Value, "Duplicate reroll or stale choice accepted.");
        player.Health.Value = 50;
        player.MaxHealth.Value = 100;
        void Pick(PlayerSkill skill)
        {
            skills.BeginSelection(match.Wave.Value);
            skills.Offer.Value = new CoopSkillOffer { Round = match.Wave.Value, First = (int)skill };
            Require(skills.TryChoose(match.Wave.Value, 0), "Skill effect fixture could not acquire " + skill);
        }
        Pick(PlayerSkill.Toughness);
        Require(player.MaxHealth.Value == 120 && player.Health.Value == 70, "Toughness effect incorrect.");
        Pick(PlayerSkill.Vitality);
        Require(player.MaxHealth.Value == 125 && player.Health.Value == 75, "Vitality effect incorrect.");
        Pick(PlayerSkill.FirstAid); Pick(PlayerSkill.FirstAid);
        Require(player.Health.Value == 125, "First aid exceeded maximum health.");
        player.Health.Value = 0;
        Pick(PlayerSkill.Toughness); Pick(PlayerSkill.FirstAid);
        Require(player.Health.Value == 0 && player.MaxHealth.Value == 145, "Reward revived a dead player early.");
        player.BeginWave(player.transform.position, 0);
        Require(player.Health.Value == 145, "Revival ignored upgraded maximum health.");
        Pick(PlayerSkill.Supply);
        player.BeginWave(player.transform.position, 0);
        Require(player.Reserve.Value == player.stageReserveAmmo + 15, "Supply not applied to next wave.");
        player.BeginWave(player.transform.position, 0);
        Require(player.Reserve.Value == player.stageReserveAmmo, "Supply was applied more than once.");
        for (int i = 0; i < 3; i++) { Pick(PlayerSkill.RifleUpgrade); Pick(PlayerSkill.LifeSteal); }
        Pick(PlayerSkill.PiercingRounds);
        player.BeginWave(player.transform.position, 0);
        Require(player.Ammo.Value == player.rifle.GetStats(3).MagazineSize && player.RifleStats.FireRate == player.rifle.GetStats(3).FireRate, "Rifle upgrade did not affect ammunition/fire rate.");
        skills.BeginSelection(match.Wave.Value);
        match.SelectionDeadline.Value = player.NetworkManager.ServerTime.Time - 1;
        skills.RequestReroll();
        typeof(CoopPlayerSkills).GetMethod("ChooseRpc", Private).Invoke(skills, new object[] { match.Wave.Value, 0, false });
        Require(!skills.Selected.Value && !skills.Offer.Value.Rerolled, "Late client selection or reroll accepted.");
        Require(skills.TryChoose(match.Wave.Value, 0) && !skills.TryChoose(match.Wave.Value, 0), "Timeout/double selection was not idempotent.");
        match.Phase.Value = CoopMatchPhase.Fighting;
        player.Health.Value = 50;
        Vector3 origin = new Vector3(0, 1000, 0);
        var targets = new EnemyHealth[4];
        for (int i = 0; i < targets.Length; i++)
        {
            var root = new GameObject("SkillDamageFixture", typeof(BoxCollider), typeof(EnemyHealth));
            root.transform.position = origin + Vector3.forward * (3 + i * 3);
            targets[i] = root.GetComponent<EnemyHealth>();
            targets[i].maxHealth = targets[i].currentHealth = 1000;
            targets[i].DespawnExternally = true;
        }
        targets[0].gameObject.AddComponent<BoxCollider>();
        Physics.SyncTransforms();
        float damage = player.RifleStats.Damage;
        var trace = typeof(CoopPlayer).GetMethod("DamageTrace", Private);
        trace.Invoke(player, new object[] { origin, Vector3.forward, 20f, damage, new CoopLagCompensation.Hit() });
        Require(targets[0].currentHealth == 1000 - damage && targets[1].currentHealth == 1000 - damage * 0.5f &&
            targets[2].currentHealth == 1000 - damage * 0.5f && targets[3].currentHealth == 1000,
            "Enhanced piercing damage, collider deduplication, or target limit incorrect.");
        Require(player.Health.Value == 52, "Life steal was applied more than once per attack.");
        player.Health.Value = player.MaxHealth.Value - 1;
        skills.OnAttackHit();
        Require(player.Health.Value == player.MaxHealth.Value && skills.Shield == 1 && skills.AbsorbDamage(2) == 1 && skills.Shield == 0,
            "Coop overheal failed to convert only excess healing into shield.");
        player.Health.Value = 52;
        var wall = new GameObject("SkillWallFixture", typeof(BoxCollider));
        wall.transform.position = origin + Vector3.forward * 4.5f;
        Physics.SyncTransforms();
        trace.Invoke(player, new object[] { origin, Vector3.forward, 20f, damage, new CoopLagCompensation.Hit() });
        Require(targets[1].currentHealth == 1000 - damage * 0.5f, "Piercing passed through scenery.");
        foreach (var target in targets) Destroy(target.gameObject);
        Destroy(wall);
        skills.State.Value = oldState; skills.Offer.Value = oldOffer; skills.Selected.Value = true;
        skills.ConsumeAmmoBonus();
        player.MaxHealth.Value = oldMax; player.Health.Value = oldHealth;
        player.Ammo.Value = oldAmmo; player.Reserve.Value = oldReserve;
        match.SelectionDeadline.Value = oldDeadline;
        Debug.Log("[CoopSmoke] All seven skill effects, upgraded revival/ammo, penetration, one heal per shot, late/duplicate request rejection passed.");
    }

    private void Capture(string name = null)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || CoopPlayer.Local?.View == null) return;
        var camera = CoopPlayer.Local.View.Camera;
        var texture = new RenderTexture(1280, 720, 24);
        var previous = RenderTexture.active;
        var target = camera.targetTexture;
        var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.renderMode == RenderMode.ScreenSpaceOverlay && c.isActiveAndEnabled).ToArray();
        try
        {
            foreach (var canvas in canvases) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 0.5f; }
            Canvas.ForceUpdateCanvases();
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            pixels.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.dataPath, "..", name != null ? name + ".png" : host ? "CoopHost.png" : "CoopClient.png"), pixels.EncodeToPNG());
        }
        finally
        {
            foreach (var canvas in canvases) if (canvas != null) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null; }
            camera.targetTexture = target;
            RenderTexture.active = previous;
            texture.Release();
            Destroy(texture); Destroy(pixels);
        }
    }

    private static Vector3 ClearMoveDirection(CoopPlayer player)
    {
        Vector3 origin = player.transform.position;
        for (int i = 0; i < 16; i++)
        {
            Vector3 direction = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
            var hits = Physics.CapsuleCastAll(origin + Vector3.up * 0.7f, origin + Vector3.up * 1.45f, 0.55f, direction, 1.3f, ~0, QueryTriggerInteraction.Ignore);
            if (hits.All(hit => hit.collider.GetComponentInParent<CoopPlayer>() == player)) return direction;
        }
        throw new Exception("No unobstructed movement direction for the smoke fixture.");
    }

    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
#endif
