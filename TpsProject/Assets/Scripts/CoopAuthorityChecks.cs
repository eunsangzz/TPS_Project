#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

// Development-only, opt-in process fixtures. Commands still travel through production RPCs.
public static class CoopAuthorityChecks
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] Cases = { "walk", "sprint", "diagonal", "aim", "rotate", "flood",
        "invalid", "silence", "neutral", "wall", "slope", "position", "old-input", "shot", "wall-shot", "burst", "shot-flood", "old-shot", "invalid-shot", "ownership" };
    private static readonly Vector3 Start = new(0, 100.05f, 0);
    private static string PathFor(string folder, string name) => Path.Combine(folder, name);
    private static void Mark(string folder, string name) => File.WriteAllText(PathFor(folder, name), "ok");
    private static bool Has(string folder, string name) => File.Exists(PathFor(folder, name));
    private static T Field<T>(CoopPlayer player, string name) => (T)typeof(CoopPlayer).GetField(name, Private).GetValue(player);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception("Authority: " + message); }
    private static GameObject Box(string name, Vector3 position, Vector3 scale)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name; box.transform.position = position; box.transform.localScale = scale;
        return box;
    }
    private static void Place(CoopPlayer player, Vector3 position, Quaternion rotation)
    {
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(position, rotation);
        player.GetComponent<CoopOwnerTransform>().Teleport(position, rotation, player.transform.localScale);
        controller.enabled = true;
    }

    public static Vector3 ClearShotPosition(CoopPlayer player)
    {
        for (int i = 0; i < 16; i++)
        {
            Vector3 direction = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
            if (Physics.SphereCastAll(player.transform.position + Vector3.up * 1.2f, 0.6f, direction, 3.5f, ~0, QueryTriggerInteraction.Ignore)
                .Any(hit => hit.collider.GetComponentInParent<CoopPlayer>() == null)) continue;
            player.GetComponent<CoopOwnerTransform>().Teleport(player.transform.position, Quaternion.LookRotation(direction), player.transform.localScale);
            return player.transform.position + direction * 3;
        }
        throw new Exception("No unobstructed shot fixture position.");
    }

    public static IEnumerator Server(string folder, CoopPlayer player)
    {
        Directory.CreateDirectory(folder);
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<CoopEnemy>(FindObjectsSortMode.None)) enemy.StopCombat();
        var other = CoopMatchController.Instance.Players.First(p => p != player);
        var original = player.transform.position;
        var rotation = player.transform.rotation;
        var floor = Box("AuthorityFloor", new Vector3(0, 99.5f, 0), new Vector3(100, 1, 100));
        var wall = Box("AuthorityWall", new Vector3(0, 102, 2), new Vector3(10, 5, 0.5f));
        var ramp = Box("AuthorityRamp", new Vector3(0, 100, 5), new Vector3(8, 0.5f, 10));
        ramp.transform.rotation = Quaternion.Euler(-15, 0, 0);
        var target = UnityEngine.Object.FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None).First();
        var targetPosition = target.transform.position;
        var agent = target.GetComponent<UnityEngine.AI.NavMeshAgent>();
        agent.enabled = false;
        float originalHealth = target.currentHealth;
        float originalRegen = target.regenPerSecond;
        target.regenPerSecond = 0;
        for (int i = 0; i < Cases.Length; i++)
        {
            wall.SetActive(Cases[i] == "wall" || Cases[i] == "wall-shot");
            ramp.SetActive(Cases[i] == "slope");
            target.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(i >= 13 ? new Vector3(0, 100, 6) : targetPosition, target.transform.rotation, target.transform.localScale);
            Place(player, Start, Quaternion.identity);
            player.BeginWave(Start, 100);
            Physics.SyncTransforms();
            // Let previous traffic drain and replenish the request budget before each case.
            double until = Time.realtimeSinceStartupAsDouble + 0.4;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            int ammo = player.Ammo.Value;
            float hp = target.currentHealth;
            Vector3 otherPosition = other.transform.position;
            File.WriteAllText(PathFor(folder, "case-" + i + ".writing"), player.ControlEpoch.Value.ToString());
            File.Move(PathFor(folder, "case-" + i + ".writing"), PathFor(folder, "case-" + i));
            while (!Has(folder, "started-" + i)) yield return null;
            until = Time.realtimeSinceStartupAsDouble + 0.8;
            while (Time.realtimeSinceStartupAsDouble < until)
            {
                double ageAtStep = player.TestControlStepTime - Field<double>(player, "lastInputTime");
                if (Cases[i] == "silence" && ageAtStep > CoopControl.InputTimeout && ageAtStep < 1)
                    Require(player.MoveSpeed.Value == 0 && !player.Aiming.Value, "Expired input survived a physics step after 250ms.");
                yield return null;
            }
            Vector3 from = player.transform.position;
            double sampleTime = Time.fixedTimeAsDouble;
            until = Time.realtimeSinceStartupAsDouble + 1;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            Vector3 delta = Vector3.ProjectOnPlane(player.transform.position - from, Vector3.up);
            float speed = delta.magnitude / (float)(Time.fixedTimeAsDouble - sampleTime);
            string test = Cases[i];
            if (test == "walk" || test == "diagonal" || test == "aim" || test == "rotate" || test == "flood")
                Require(Mathf.Abs(speed - 5.5f) < 0.35f, test + " speed=" + speed);
            if (test == "sprint") Require(Mathf.Abs(speed - 8) < 0.35f, "sprint speed=" + speed);
            if (test == "diagonal") Require(Mathf.Abs(delta.x - delta.z) < 0.15f, "Diagonal axes differ.");
            if (test == "aim") Require(player.Aiming.Value, "Aim was not server approved.");
            if (test == "rotate") Require(delta.x > 4 && Mathf.Abs(delta.z) < 0.1f && Quaternion.Angle(player.transform.rotation, Quaternion.Euler(0, 90, 0)) < 2, "Yaw/rotation not simulated.");
            if (test == "invalid") Require(Field<uint>(player, "lastInput") == 100 && delta.magnitude < 0.01f, "Invalid/duplicate/reverse inputs accepted.");
            if (test == "silence" || test == "neutral")
                Require(delta.magnitude < 0.01f && !player.Aiming.Value && player.MoveSpeed.Value == 0, test + " did not stop.");
            if (test == "wall") Require(player.transform.position.z < 1.5f && delta.magnitude < 0.01f, "Server walked through wall.");
            if (test == "slope") Require(player.transform.position.y > 100.5f && player.transform.position.z > 5, "Slope collision failed.");
            if (test == "position") Require(Vector3.ProjectOnPlane(player.transform.position - Start, Vector3.up).magnitude < 0.01f, "Client position changed server position.");
            if (test == "old-input") Require(Field<uint>(player, "lastInput") == 0 && delta.magnitude < 0.01f, "Old epoch input accepted.");
            if (test == "shot") Require(player.Ammo.Value == ammo - 1 && target.currentHealth < hp, "Server view shot missed.");
            if (test == "wall-shot") Require(player.Ammo.Value == ammo - 1 && target.currentHealth == hp, $"Wall shot: ammo {ammo}->{player.Ammo.Value}, health {hp}->{target.currentHealth}.");
            if (test == "burst" || test == "shot-flood") Require(player.Ammo.Value == ammo - 1, "Burst requests accumulated shots.");
            if (test == "old-shot" || test == "invalid-shot") Require(player.Ammo.Value == ammo && target.currentHealth == hp, "Invalid shot spent ammo/damaged.");
            if (test == "ownership") Require(Has(folder, "ownership-rejected") && Vector3.Distance(otherPosition, other.transform.position) < 0.05f && Field<uint>(other, "lastInput") < 100000, "Other owner request accepted.");
            Debug.Log($"[Authority] PASS {test}: speed={speed:F3}, position={player.transform.position}, ammo={player.Ammo.Value}");
            Mark(folder, "stop-" + i);
            while (!Has(folder, "stopped-" + i)) yield return null;
        }
        Place(player, original, rotation);
        player.BeginWave(original, 3);
        target.currentHealth = originalHealth;
        target.regenPerSecond = originalRegen;
        target.GetComponent<CoopEnemy>().Health.Value = originalHealth;
        target.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(targetPosition, target.transform.rotation, target.transform.localScale);
        UnityEngine.Object.Destroy(floor); UnityEngine.Object.Destroy(wall); UnityEngine.Object.Destroy(ramp);
        File.WriteAllText(PathFor(folder, "complete.writing"), JsonUtility.ToJson(original));
        File.Move(PathFor(folder, "complete.writing"), PathFor(folder, "complete"));
        while (!Has(folder, "restored")) yield return null;
    }

    public static IEnumerator Client(string folder, CoopPlayer player)
    {
        Require(!player.GetComponent<CharacterController>().enabled, "Client controller enabled.");
        uint lastEpoch = player.ControlEpoch.Value;
        player.TestSuspendInput = true;
        for (int i = 0; i < Cases.Length; i++)
        {
            while (!Has(folder, "case-" + i)) yield return null;
            uint epoch = uint.Parse(File.ReadAllText(PathFor(folder, "case-" + i)));
            while (player.ControlEpoch.Value != epoch) yield return null;
            lastEpoch = epoch;
            string test = Cases[i];
            var command = new CoopInputState { Epoch = epoch, Active = true, Move = Vector2.up,
                Sprint = test == "sprint" || test == "aim", Aim = test == "aim", Yaw = test == "rotate" ? 90 : 0 };
            if (test == "diagonal") command.Move = Vector2.one;
            uint sequence = 0;
            double started = Time.realtimeSinceStartupAsDouble, next = 0;
            bool once = false;
            Mark(folder, "started-" + i);
            while (!Has(folder, "stop-" + i))
            {
                double elapsed = Time.realtimeSinceStartupAsDouble - started;
                if (test == "invalid" && !once)
                {
                    var bad = command; bad.Sequence = 100; bad.Move = Vector2.zero;
                    player.TestSubmit(bad);
                    bad.Move = Vector2.up; player.TestSubmit(bad); // duplicate
                    bad.Sequence = 99; player.TestSubmit(bad); // reversed
                    bad.Sequence = 101; bad.Move = new Vector2(float.NaN, 0); player.TestSubmit(bad);
                    bad.Move = new Vector2(float.PositiveInfinity, 0); player.TestSubmit(bad);
                    bad.Move = new Vector2(1.01f, 0); player.TestSubmit(bad);
                    bad.Move = Vector2.up; bad.Yaw = 181; player.TestSubmit(bad);
                    bad.Yaw = 0; bad.Pitch = 71; player.TestSubmit(bad);
                    bad.Pitch = float.NegativeInfinity; player.TestSubmit(bad);
                    once = true;
                }
                else if (test == "position") player.transform.position = new Vector3(200, 200, 200);
                else if (test == "old-input" && elapsed >= next)
                {
                    command.Epoch = epoch - 1; command.Sequence = ++sequence;
                    player.TestSubmit(command); next = elapsed + 0.04;
                }
                else if ((test == "shot" || test == "wall-shot" || test == "burst" || test == "shot-flood" || test == "old-shot" || test == "invalid-shot") && !once)
                {
                    if (test == "shot" || test == "wall-shot") player.TestFireAt(new Vector3(0, 101, 6));
                    else for (uint shot = 1; shot <= (test == "shot-flood" ? 20 : 8); shot++)
                        player.TestSubmitShot(new CoopShotRequest { Epoch = test == "old-shot" ? epoch - 1 : epoch,
                            Sequence = shot, ViewTime = CoopLagCompensation.ViewTime(player.NetworkManager),
                            Yaw = test == "invalid-shot" ? float.NaN : 0, Pitch = 0, Aim = true });
                    once = true;
                }
                else if (test == "ownership" && !once)
                {
                    var other = CoopMatchController.Instance.Players.First(p => p != player);
                    try { command.Sequence = 100000; other.TestSubmit(command); }
                    catch (Unity.Netcode.RpcException) { Mark(folder, "ownership-rejected"); }
                    once = true;
                }
                else if ((i <= 5 || test == "silence" || test == "neutral" || test == "wall" || test == "slope") && elapsed >= next)
                {
                    if (test != "silence" || elapsed < 0.2)
                    {
                        if (test == "neutral" && elapsed > 0.2) command.Active = false;
                        for (int n = 0; n < (test == "flood" ? 30 : 1); n++)
                        { command.Sequence = ++sequence; player.TestSubmit(command); }
                    }
                    next = elapsed + (test == "flood" ? 0 : 1.0 / 30);
                }
                yield return null;
            }
            if (test == "shot-flood") Require(player.DisplayAmmo == player.Ammo.Value, "Rejected shots left pending ammo prediction.");
            Mark(folder, "stopped-" + i);
        }
        while (!Has(folder, "complete")) yield return null;
        Vector3 original = JsonUtility.FromJson<Vector3>(File.ReadAllText(PathFor(folder, "complete")));
        while (player.ControlEpoch.Value == lastEpoch || Vector3.Distance(player.transform.position, original) > 0.5f) yield return null;
        player.TestSuspendInput = false;
        player.TestMove(Vector3.zero);
        Mark(folder, "restored");
    }
}
#endif
