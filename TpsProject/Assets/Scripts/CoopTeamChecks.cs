#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using UnityEngine;

// The dedicated smoke driver owns the timeout and stops enemy AI before invoking this scenario.
public static class CoopTeamChecks
{
    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new Exception("[CoopTeam] " + detail);
    }

    public static IEnumerator Server(string folder, CoopPlayer helper)
    {
        var other = helper.Teammate;
        Vector3 start = helper.transform.position;
        Vector3 near = Vector3.Lerp(start, CoopAuthorityChecks.ClearShotPosition(helper), 0.6f);
        var body = other.GetComponent<CharacterController>();
        body.enabled = false;
        other.transform.position = start + Vector3.right * 2.6f;
        Require(!helper.CanReach(other), "Rescue allowed beyond 2.5m.");
        other.transform.position = near;
        other.GetComponent<CoopOwnerTransform>().Teleport(near, other.transform.rotation, other.transform.localScale);
        body.enabled = true;
        helper.BeginWave(start, 0);
        other.BeginWave(near, 0);
        Physics.SyncTransforms();
        Require(helper.CanReach(other), "Invalid fixture position.");
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = Vector3.Lerp(start, near, 0.5f) + Vector3.up;
        wall.transform.localScale = Vector3.one * 0.25f;
        Physics.SyncTransforms();
        Require(!helper.CanReach(other), "Rescue allowed through a wall.");
        wall.SetActive(false);
        UnityEngine.Object.Destroy(wall);
        other.TakeDamage(10000, near, Vector3.zero);
        other.TakeDamage(10000, near, Vector3.zero);
        Require(other.Downed && !other.CanAct && other.CombatStats.Downs == 1 && other.CombatStats.Deaths == 0,
            "Down attribution or control lock failed.");
        Require(Math.Abs(other.DownDeadline.Value - helper.NetworkManager.ServerTime.Time - 30) < 0.1, "Incorrect down window.");
        while (helper.RescueDeadline.Value == 0 || helper.Ping.Value.Until == 0) yield return null;
        Require(helper.TestAcceptedPings == 1, "Second ping bypassed the cooldown.");
        helper.TakeDamage(1, start, Vector3.zero);
        Require(helper.RescueDeadline.Value == 0, "Damage did not interrupt rescue.");
        while (!File.Exists(Path.Combine(folder, "rescue-release")))
        {
            Require(helper.RescueDeadline.Value == 0, "Rescue restarted before releasing E.");
            yield return null;
        }
        while (helper.RescueDeadline.Value == 0) yield return null;
        while (helper.RescueDeadline.Value > 0) yield return null;
        Require(other.Downed, "Early E release revived teammate.");
        while (helper.RescueDeadline.Value == 0) yield return null;
        while (helper.RescueDeadline.Value > 0) yield return null;
        Require(other.Downed, "Movement did not interrupt rescue.");
        while (helper.RescueDeadline.Value == 0) yield return null;
        double finish = helper.RescueDeadline.Value;
        while (other.Downed) yield return null;
        Require(helper.NetworkManager.ServerTime.Time >= finish && helper.CombatStats.Revives == 1 &&
            other.CombatStats.Deaths == 0 && Mathf.Approximately(other.Health.Value, other.MaxHealth.Value * 0.3f),
            "Incorrect rescue timing, health, or stats.");
        other.TakeDamage(10000, near, Vector3.zero);
        Require(other.CanAct, "Rescue immunity missing.");
        while (!File.Exists(Path.Combine(folder, "rescue-observed"))) yield return null;
        while (helper.NetworkManager.ServerTime.Time < finish + 2.2) yield return null;
        Require(helper.TestAcceptedPings == 1 && helper.Ping.Value.Until < helper.NetworkManager.ServerTime.Time,
            "Unexpected ping count or expiry.");
        other.TakeDamage(10000, near, Vector3.zero);
        Require(other.Downed, "Rescue immunity did not end.");
        other.DownDeadline.Value = helper.NetworkManager.ServerTime.Time - 0.01;
        while (other.Downed) yield return null;
        Require(other.Health.Value == 0 && other.CombatStats.Deaths == 1 && other.CombatStats.Downs == 2, "Expiry failed.");
        other.BeginWave(near, 0);
        Require(other.CombatStats.Deaths == 1, "Wave respawn counted expiry twice.");
        File.WriteAllText(Path.Combine(folder, "roll"), "ok");
        while (!helper.Dodging.Value) yield return null;
        float hp = helper.Health.Value;
        double rolling = Time.fixedTimeAsDouble;
        while (Time.fixedTimeAsDouble < rolling + 0.15) yield return null;
        helper.TakeDamage(10, start, Vector3.zero);
        Require(helper.Dodging.Value && helper.Health.Value == hp, "Dodge immunity failed.");
        while (helper.Dodging.Value) yield return null;
        Require(Time.fixedTimeAsDouble - rolling < 0.85, "Dodge bypassed cooldown.");
        helper.TakeDamage(1, start, Vector3.zero);
        Require(helper.Health.Value < hp, "Dodge immunity persisted.");
        Debug.Log("[CoopTeam] PASS server down, ping, damage and release cancellation, revive, immunity, expiry and dodge.");
    }

    public static IEnumerator Client(string folder, CoopPlayer helper)
    {
        while (helper.Teammate == null || !helper.Teammate.Downed || !helper.TestPredictionFresh) yield return null;
        var hold = new CoopInputState { Active = true, Rescue = true };
        helper.TestPing(0, -30);
        helper.TestPing(0, 65);
        helper.TestInput = hold;
        while (helper.Health.Value == helper.MaxHealth.Value || helper.Ping.Value.Until == 0) yield return null;
        double until = Time.realtimeSinceStartupAsDouble + 0.3;
        while (Time.realtimeSinceStartupAsDouble < until) yield return null;
        File.WriteAllText(Path.Combine(folder, "rescue-release"), "ok");
        helper.TestMove(Vector3.zero);
        until = Time.realtimeSinceStartupAsDouble + 0.35;
        while (Time.realtimeSinceStartupAsDouble < until) yield return null;
        helper.TestInput = hold;
        while (helper.RescueDeadline.Value == 0) yield return null;
        helper.TestMove(Vector3.zero);
        while (helper.RescueDeadline.Value > 0) yield return null;
        helper.TestInput = hold;
        while (helper.RescueDeadline.Value == 0) yield return null;
        helper.TestInput = new CoopInputState { Active = true, Move = Vector2.right * 0.1f, Rescue = true };
        while (helper.RescueDeadline.Value > 0) yield return null;
        helper.TestInput = hold;
        while (helper.Teammate.Downed || helper.CombatStats.Revives != 1) yield return null;
        helper.TestMove(Vector3.zero);
        Require(helper.Teammate.CanAct && helper.Teammate.CombatStats.Deaths == 0, "Replica did not recover controls.");
        File.WriteAllText(Path.Combine(folder, "rescue-observed"), "ok");
        while (!File.Exists(Path.Combine(folder, "roll"))) yield return null;
        helper.TestInput = new CoopInputState { Active = true, Dodge = true, Yaw = 180 };
        while (!helper.Dodging.Value) yield return null;
        helper.TestMove(Vector3.zero);
        while (helper.Dodging.Value) yield return null;
        Debug.Log("[CoopTeam] PASS client replicated down, ping, revival and dodge.");
    }
}
#endif
