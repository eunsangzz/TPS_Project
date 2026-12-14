using System;
using UnityEditor;
using UnityEngine;

public static class CoopRulesChecks
{
    public static void RunBatch()
    {
        void Check(bool value, string message) { if (!value) throw new Exception(message); }
        Check(CoopRules.Protocol == 12, "Wrong control protocol.");
        Check(CoopLagCompensation.ValidTime(9.85, 10, 0.02, 9.8), "Normal lag-compensated shot rejected.");
        Check(!CoopLagCompensation.ValidTime(double.NaN, 10, 0, 0) &&
            !CoopLagCompensation.ValidTime(double.PositiveInfinity, 10, 0, 0) &&
            !CoopLagCompensation.ValidTime(10.1, 10, 0, 0) && !CoopLagCompensation.ValidTime(9.49, 10, 1, 0) &&
            !CoopLagCompensation.ValidTime(9.7, 10, 0, 0) && !CoopLagCompensation.ValidTime(9.9, 10, 1, 9.95), "Untrusted rewind time accepted.");
        Check(CoopLagCompensation.CapsuleRay(Vector3.zero, Vector3.forward, new Vector3(0, -1, 5), new Vector3(0, 1, 5), 0.5f, out float distance) && Mathf.Abs(distance - 4.5f) < 0.001f, "Capsule side intersection incorrect.");
        Check(CoopLagCompensation.CapsuleRay(Vector3.zero, Vector3.up, new Vector3(0, 3, 0), new Vector3(0, 5, 0), 0.5f, out distance) && Mathf.Abs(distance - 2.5f) < 0.001f, "Parallel capsule intersection incorrect.");
        Check(CoopLagCompensation.CapsuleRay(new Vector3(0, 4, 0), Vector3.up, new Vector3(0, 3, 0), new Vector3(0, 5, 0), 0.5f, out distance) && distance == 0, "Inside capsule ray incorrect.");
        Check(!CoopLagCompensation.CapsuleRay(Vector3.zero, Vector3.back, new Vector3(0, -1, 5), new Vector3(0, 1, 5), 0.5f, out _), "Capsule behind ray was hit.");
        var history = new CoopCapsuleHistory();
        history.Add(new CoopCapsuleHistory.Pose { Time = 1, A = Vector3.zero, B = Vector3.up, Radius = 0.5f });
        history.Add(new CoopCapsuleHistory.Pose { Time = 1.02, A = Vector3.right, B = Vector3.right + Vector3.up, Radius = 0.5f });
        Check(history.Sample(1.01, out var historical) && Mathf.Abs(historical.A.x - 0.5f) < 0.001f, "History interpolation incorrect.");
        Check(!history.Sample(0.99, out _) && !history.Sample(1.1, out _), "History extrapolated outside its bounds.");
        history.Add(new CoopCapsuleHistory.Pose { Time = 1.04, A = Vector3.right * 20, B = Vector3.up, Radius = 0.5f });
        Check(!history.Sample(1.01, out _), "History crossed a teleport.");
        history.Clear(); Check(!history.Sample(1.04, out _), "History survived cleanup.");
        Check(CoopControl.ValidView(-180, -35) && CoopControl.ValidView(180, 70), "View boundary rejected.");
        Check(!CoopControl.ValidView(float.NaN, 0) && !CoopControl.ValidView(0, float.PositiveInfinity) &&
            !CoopControl.ValidView(181, 0) && !CoopControl.ValidView(0, -36), "Invalid view accepted.");
        Check(CoopControl.Newer(1, uint.MaxValue) && !CoopControl.Newer(9, 9) && !CoopControl.Newer(8, 9), "Sequence ordering broken.");
        var budget = new CoopRequestBudget();
        for (int i = 0; i < 10; i++) Check(budget.Take(1), "Burst budget too small.");
        Check(!budget.Take(1) && !budget.Take(1.01) && budget.Take(1.02), "Input rate limit bypassed.");
        Check(Mathf.Abs(Time.fixedDeltaTime - 0.02f) < 0.00001f, "Unexpected physics interval: " + Time.fixedDeltaTime);
        Check(CoopRules.CanFire(true, 100, 30, false, 1, 0, 1, 0), "Valid shot rejected.");
        Check(!CoopRules.CanFire(true, 100, 30, false, 1, 0, 2, 2), "Duplicate shot accepted.");
        Check(!CoopRules.CanFire(true, 100, 30, false, 1, 0, 1, 2), "Stale shot accepted.");
        Check(!CoopRules.CanFire(true, 100, 30, false, 1, 2, 1, 0), "Fire rate bypassed.");
        Check(!CoopRules.CanFire(true, 0, 30, false, 1, 0, 1, 0), "Dead player can fire.");
        Check(!CoopRules.CanFire(true, 100, 0, false, 1, 0, 1, 0), "Empty weapon can fire.");
        Check(!CoopRules.CanFire(true, 100, 30, true, 1, 0, 1, 0), "Reloading weapon can fire.");
        Check(!CoopRules.CanFire(false, 100, 30, false, 1, 0, 1, 0), "Shot outside combat accepted.");
        Check(!CoopRules.ValidDirection(new Vector3(float.NaN, 0, 1)), "NaN accepted.");
        Check(!CoopRules.ValidDirection(new Vector3(0, float.PositiveInfinity, 1)), "Infinity accepted.");
        Check(!CoopRules.ValidDirection(Vector3.zero), "Zero direction accepted.");
        var errorMethod = typeof(CoopSessionController).GetMethod("FriendlyError", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        string Error(Unity.Services.Lobbies.LobbyExceptionReason reason) => (string)errorMethod.Invoke(null, new object[]
        { new Exception("Wrapped service failure", new Unity.Services.Lobbies.LobbyServiceException(reason, "private payload")) });
        Check(Error(Unity.Services.Lobbies.LobbyExceptionReason.LobbyFull).Contains("full"), "Room-full cause was lost.");
        Check(Error(Unity.Services.Lobbies.LobbyExceptionReason.LobbyLocked).Contains("started"), "Room-locked cause was lost.");
        Check(Error(Unity.Services.Lobbies.LobbyExceptionReason.InvalidJoinCode).Contains("code"), "Invalid-code cause was lost.");
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Login.unity");
        EnemyCombatRegression.RunAll();
        Debug.Log("[CoopRules] PASS: input validation, rate budget, shot validation and existing enemy combat regression.");
    }
}
