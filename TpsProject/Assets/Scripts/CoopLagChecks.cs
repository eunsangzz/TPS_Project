#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Unity.Netcode.Components;

// Real request RPCs; only fixtures and a 100ms client-side send delay are injected.
public static class CoopLagChecks
{
    private static readonly string[] Cases = { "past-hit", "present-miss", "moving-origin", "input-order", "wall", "barrel-wall", "piercing",
        "old-time", "future-time", "nan-time", "old-epoch", "missing-input", "dead-target" };
    private static readonly Vector3 Start = new(0, 300.08f, 0);
    private static string FilePath(string folder, string name) => Path.Combine(folder, name);
    private static bool Has(string folder, string name) => File.Exists(FilePath(folder, name));
    private static void Mark(string folder, string name) => File.WriteAllText(FilePath(folder, name), "ok");
    private static void Require(bool condition, string message) { if (!condition) throw new Exception("Lag: " + message); }
    private static GameObject Box(string name, Vector3 position, Vector3 scale)
    {
        var value = GameObject.CreatePrimitive(PrimitiveType.Cube);
        value.name = name; value.transform.position = position; value.transform.localScale = scale;
        Physics.SyncTransforms(); return value;
    }
    private static void Place(CoopPlayer player, Vector3 position, Quaternion rotation)
    {
        var body = player.GetComponent<CharacterController>();
        body.enabled = false;
        player.transform.SetPositionAndRotation(position, rotation);
        player.GetComponent<CoopOwnerTransform>().Teleport(position, rotation, player.transform.localScale);
        body.enabled = true; player.BeginWave(position, 3);
    }
    public static IEnumerator Server(string folder, CoopPlayer player)
    {
        Directory.CreateDirectory(folder);
        while (!Has(folder, "ready")) yield return null;
        var targets = CoopMatchController.Instance.LivingEnemies.Take(2).ToArray();
        var originalPositions = targets.Select(t => t.transform.position).ToArray();
        var originalHealth = targets.Select(t => t.currentHealth).ToArray();
        var originalMaxHealth = targets.Select(t => t.maxHealth).ToArray();
        var originalRegen = targets.Select(t => t.regenPerSecond).ToArray();
        Vector3 original = player.transform.position;
        Quaternion rotation = player.transform.rotation;
        var skills = player.Skills.State.Value;
        float playerHealth = player.Health.Value;
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
        foreach (var target in targets) { target.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false; target.regenPerSecond = 0; }
        var floor = Box("LagFloor", new Vector3(0, 299.5f, 0), new Vector3(100, 1, 100));
        var wall = Box("LagWall", Start + Vector3.forward * 3 + Vector3.up, new Vector3(10, 5, 0.2f));
        for (int i = 0; i < Cases.Length; i++)
        {
            string test = Cases[i];
            Place(player, Start, Quaternion.identity);
            player.Skills.State.Value = test == "piercing" ? new CoopSkillState { Piercing = 1, LifeSteal = 3 } : default;
            player.Health.Value = 50;
            wall.SetActive(test == "wall" || test == "barrel-wall");
            wall.transform.position = Start + Vector3.forward * (test == "barrel-wall" ? 0.78f : 3) + Vector3.up;
            for (int n = 0; n < targets.Length; n++)
            {
                targets[n].maxHealth = targets[n].currentHealth = 1000;
                targets[n].GetComponent<NetworkTransform>().Teleport(new Vector3(n == 0 || test == "piercing" ? 0 : 20, 300, 8 + n * 3), Quaternion.identity, targets[n].transform.localScale);
                targets[n].GetComponent<CoopEnemy>().HitHistory.Clear();
            }
            Physics.SyncTransforms();
            double until = Time.realtimeSinceStartupAsDouble + 0.5;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            File.WriteAllText(FilePath(folder, "case-" + i + ".writing"), player.ControlEpoch.Value.ToString());
            File.Move(FilePath(folder, "case-" + i + ".writing"), FilePath(folder, "case-" + i));
            while (!Has(folder, "armed-" + i)) yield return null;
            uint accepted = player.TestAcceptedShots;
            int ammo = player.Ammo.Value;
            double movedAt = Time.realtimeSinceStartupAsDouble;
            if (test == "dead-target") targets[0].currentHealth = 0;
            while (!Has(folder, "done-" + i))
            {
                if (test == "past-hit" || test == "present-miss")
                    targets[0].transform.position = new Vector3((float)Math.Min(2.8, (Time.realtimeSinceStartupAsDouble - movedAt) * 20), 300, 8);
                // Control query deliberately asks for receipt-time geometry, not the client's displayed time.
                if (test == "present-miss" && !Has(folder, "present-time") && Time.realtimeSinceStartupAsDouble - movedAt >= 0.1)
                {
                    File.WriteAllText(FilePath(folder, "present-time.writing"), player.NetworkManager.ServerTime.Time.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    File.Move(FilePath(folder, "present-time.writing"), FilePath(folder, "present-time"));
                }
                yield return null;
            }
            bool rejected = test == "old-time" || test == "future-time" || test == "nan-time" || test == "old-epoch" || test == "missing-input";
            bool hit = test == "past-hit" || test == "moving-origin" || test == "input-order" || test == "piercing";
            Require(player.Ammo.Value == ammo - (rejected ? 0 : 1), test + " ammo validation failed: " + player.TestShotRejection);
            Require(player.TestAcceptedShots == accepted + (rejected ? 0 : 1), test + " duplicate/rejected shot executed.");
            Require(test == "dead-target" ? targets[0].currentHealth == 0 : (targets[0].currentHealth < 1000) == hit,
                test + " hit outcome incorrect: hp=" + targets[0].currentHealth);
            if (test == "piercing")
            {
                Require(Mathf.Abs(targets[1].currentHealth - (1000 - player.RifleStats.Damage * 0.5f)) < 0.01f, "Historical piercing did not halve second damage.");
                Require(player.Health.Value == 52, "Historical shot did not heal exactly once.");
            }
            if (test == "past-hit" || test == "present-miss") Require(targets[0].transform.position.x > 2, "Historical query changed live enemy position.");
            if (test == "moving-origin" || test == "input-order")
            {
                Vector3 predictedOrigin = JsonUtility.FromJson<Vector3>(File.ReadAllText(FilePath(folder, "origin")));
                Require(Vector3.Distance(player.TestLastShotOrigin, predictedOrigin) < 0.25f, "Shot did not use the server pose for the captured movement input.");
            }
            Debug.Log($"[Lag] PASS server {test}: hp={targets[0].currentHealth}, ammo={player.Ammo.Value}");
        }
        for (int n = 0; n < targets.Length; n++)
        {
            targets[n].maxHealth = originalMaxHealth[n]; targets[n].currentHealth = originalHealth[n]; targets[n].regenPerSecond = originalRegen[n];
            targets[n].GetComponent<NetworkTransform>().Teleport(originalPositions[n], targets[n].transform.rotation, targets[n].transform.localScale);
            targets[n].GetComponent<CoopEnemy>().HitHistory.Clear();
        }
        player.Skills.State.Value = skills; player.Health.Value = playerHealth;
        Place(player, original, rotation);
        Mark(folder, "complete");
        while (!Has(folder, "restored")) yield return null;
        UnityEngine.Object.Destroy(wall); UnityEngine.Object.Destroy(floor);
    }
    public static IEnumerator Client(string folder, CoopPlayer player)
    {
        player.TestSuspendInput = true;
        while (!Directory.Exists(folder)) yield return null;
        Mark(folder, "ready");
        var floor = Box("LagFloor", new Vector3(0, 299.5f, 0), new Vector3(100, 1, 100));
        for (int i = 0; i < Cases.Length; i++)
        {
            string test = Cases[i];
            player.TestNetworkDelay = 0;
            while (!Has(folder, "case-" + i)) yield return null;
            uint epoch = uint.Parse(File.ReadAllText(FilePath(folder, "case-" + i)));
            double setupDeadline = Time.realtimeSinceStartupAsDouble + 10;
            while (player.ControlEpoch.Value != epoch || Vector3.Distance(player.PredictedPosition, Start) > 0.2f)
            {
                Require(Time.realtimeSinceStartupAsDouble < setupDeadline, $"{test} setup stalled at {player.PredictedPosition}");
                yield return null;
            }
            double until = Time.realtimeSinceStartupAsDouble + 0.2;
            if (test == "moving-origin" || test == "input-order")
            {
                if (test == "input-order") player.TestNetworkDelay = 0.08;
                player.TestMove(Vector3.right); player.TestSuspendInput = false;
                until = Time.realtimeSinceStartupAsDouble + 1;
            }
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            var request = player.TestPrepareShot(new Vector3(0, 301, 8));
            if (test == "moving-origin" || test == "input-order") File.WriteAllText(FilePath(folder, "origin"), JsonUtility.ToJson(player.PredictedPosition));
            if (test == "old-time") request.ViewTime -= 2;
            if (test == "future-time") request.ViewTime += 2;
            if (test == "nan-time") request.ViewTime = double.NaN;
            if (test == "old-epoch") request.Epoch--;
            if (test == "missing-input") request.InputSequence += 1000;
            Mark(folder, "armed-" + i);
            until = Time.realtimeSinceStartupAsDouble + (test == "input-order" ? 0 : 0.1);
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            if (test == "present-miss")
            {
                while (!Has(folder, "present-time")) yield return null;
                request.ViewTime = double.Parse(File.ReadAllText(FilePath(folder, "present-time")), System.Globalization.CultureInfo.InvariantCulture);
            }
            player.TestSubmitShot(request);
            player.TestSubmitShot(request); // An identical reliable request must never spend a second round.
            until = Time.realtimeSinceStartupAsDouble + 0.5;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            player.TestMove(Vector3.zero); player.TestSuspendInput = true;
            Require(player.DisplayAmmo == player.Ammo.Value, "Rejected/delayed shot left predicted ammunition pending.");
            Mark(folder, "done-" + i);
            Debug.Log("[Lag] PASS client " + test);
        }
        while (!Has(folder, "complete")) yield return null;
        while (player.transform.position.y > 200 || player.PredictedPosition.y > 200) yield return null;
        player.TestSuspendInput = false; player.TestMove(Vector3.zero);
        Mark(folder, "restored"); UnityEngine.Object.Destroy(floor);
    }
}
#endif
