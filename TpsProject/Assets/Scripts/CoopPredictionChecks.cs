#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Application-layer fault injection; does not claim to test physical network failure.
public static class CoopPredictionChecks
{
    private static readonly string[] Cases = { "response", "delay-loss", "wall", "slope", "correction", "snapshot-timeout", "epoch" };
    private static readonly Vector3 Start = new(0, 200.08f, 0);
    private static string FilePath(string folder, string name) => Path.Combine(folder, name);
    private static void Mark(string folder, string name) => File.WriteAllText(FilePath(folder, name), "ok");
    private static bool Has(string folder, string name) => File.Exists(FilePath(folder, name));
    private static void Require(bool value, string reason) { if (!value) throw new Exception("Prediction: " + reason); }
    private static GameObject Floor()
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "PredictionFixtureFloor";
        floor.transform.position = new Vector3(0, 199.5f, 0);
        floor.transform.localScale = new Vector3(100, 1, 100);
        Physics.SyncTransforms();
        return floor;
    }
    private static GameObject Obstacle(string test)
    {
        if (test != "wall" && test != "slope") return null;
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "PredictionFixture" + test;
        box.transform.position = test == "wall" ? new Vector3(0, 202, 2) : new Vector3(0, 200, 5);
        box.transform.localScale = test == "wall" ? new Vector3(10, 5, 0.5f) : new Vector3(8, 0.5f, 10);
        if (test == "slope") box.transform.rotation = Quaternion.Euler(-15, 0, 0);
        Physics.SyncTransforms();
        return box;
    }
    private static void Place(CoopPlayer player, Vector3 position, Quaternion rotation)
    {
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(position, rotation);
        player.GetComponent<CoopOwnerTransform>().Teleport(position, rotation, player.transform.localScale);
        controller.enabled = true;
        player.BeginWave(position, 3);
    }
    public static IEnumerator Server(string folder, CoopPlayer player)
    {
        Directory.CreateDirectory(folder);
        var floor = Floor();
        Vector3 original = player.transform.position;
        Quaternion rotation = player.transform.rotation;
        for (int i = 0; i < Cases.Length; i++)
        {
            var obstacle = Obstacle(Cases[i]);
            Place(player, Start, Quaternion.identity);
            File.WriteAllText(FilePath(folder, "case-" + i + ".writing"), player.ControlEpoch.Value.ToString());
            File.Move(FilePath(folder, "case-" + i + ".writing"), FilePath(folder, "case-" + i));
            double time = Time.fixedTimeAsDouble;
            bool changed = false;
            while (!Has(folder, "done-" + i))
            {
                if (Cases[i] == "epoch" && Has(folder, "change-epoch") && !changed)
                { Place(player, Start, Quaternion.identity); changed = true; }
                float distance = Vector3.ProjectOnPlane(player.transform.position - Start, Vector3.up).magnitude;
                Require(distance <= 8 * (Time.fixedTimeAsDouble - time) + 0.2, "Prediction increased server speed.");
                yield return null;
            }
            if (Cases[i] == "correction" || Cases[i] == "epoch")
                Require(Vector3.ProjectOnPlane(player.transform.position - Start, Vector3.up).magnitude < 0.1, "Local correction/old epoch changed server position.");
            if (Cases[i] == "wall") Require(player.transform.position.z < 1.3f, "Server crossed wall.");
            if (Cases[i] == "slope") Require(player.transform.position.y > 200.5f, "Server did not climb ramp.");
            Debug.Log("[Prediction] PASS server " + Cases[i]);
            if (obstacle != null) UnityEngine.Object.Destroy(obstacle);
        }
        Place(player, original, rotation);
        File.WriteAllText(FilePath(folder, "complete.writing"), JsonUtility.ToJson(original));
        File.Move(FilePath(folder, "complete.writing"), FilePath(folder, "complete"));
        while (!Has(folder, "restored")) yield return null;
        UnityEngine.Object.Destroy(floor);
    }
    public static IEnumerator Client(string folder, CoopPlayer player)
    {
        var floor = Floor();
        for (int i = 0; i < Cases.Length; i++)
        {
            var obstacle = Obstacle(Cases[i]);
            player.TestMove(Vector3.zero);
            player.TestNetworkDelay = 0; player.TestDropEvery = 0; player.TestSuspendSnapshots = false;
            while (!Has(folder, "case-" + i)) yield return null;
            uint epoch = uint.Parse(File.ReadAllText(FilePath(folder, "case-" + i)));
            while (player.ControlEpoch.Value != epoch || !player.TestPredictionFresh || Vector3.Distance(player.PredictedPosition, Start) > 0.2f) yield return null;
            double until = Time.realtimeSinceStartupAsDouble + 0.2;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            string test = Cases[i];
            if (test == "response" || test == "delay-loss")
            {
                player.TestNetworkDelay = 0.1;
                player.TestDropEvery = test == "delay-loss" ? 3 : 0;
                Vector3 initial = player.PredictedPosition;
                player.TestMove(Vector3.forward);
                until = Time.realtimeSinceStartupAsDouble + 0.065;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                float predicted = Vector3.ProjectOnPlane(player.PredictedPosition - initial, Vector3.up).magnitude;
                float authoritative = Vector3.ProjectOnPlane(player.transform.position - initial, Vector3.up).magnitude;
                Require(predicted > 0.015f && authoritative < 0.015f, $"Input did not move before server response: predicted={predicted}, authoritative={authoritative}");
                Debug.Log($"[Prediction] Immediate movement={predicted:F4}, authoritative={authoritative:F4}, injected one-way delay=100ms");
                until = Time.realtimeSinceStartupAsDouble + 2;
                while (Time.realtimeSinceStartupAsDouble < until)
                {
                    Require(player.TestPendingInputs <= CoopPrediction.HistoryLimit && player.TestPredictionFresh, "History overflow or acknowledgement starvation.");
                    yield return null;
                }
                Require(player.TestPendingInputs > 0 && player.TestAcknowledged > 0, "No pending input replay/acknowledgement.");
                var old = player.TestLastSnapshot;
                player.TestMove(Vector3.zero);
                until = Time.realtimeSinceStartupAsDouble + 1.2;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(Vector3.Distance(player.PredictedPosition, player.transform.position) < 0.15f, "Prediction did not converge after stop.");
                Vector3 before = player.PredictedPosition;
                player.TestSnapshot(old);
                Require(Vector3.Distance(before, player.PredictedPosition) < 0.001f, "Out-of-order snapshot rewound prediction.");
            }
            else if (test == "wall" || test == "slope")
            {
                player.TestNetworkDelay = 0.1;
                player.TestMove(Vector3.forward);
                until = Time.realtimeSinceStartupAsDouble + (test == "wall" ? 2 : 1.65);
                while (Time.realtimeSinceStartupAsDouble < until)
                {
                    if (test == "wall") Require(player.PredictedPosition.z < 1.3f, "Local prediction crossed wall before correction.");
                    Require(player.TestPredictionFresh, "Terrain collision stalled acknowledgements.");
                    yield return null;
                }
                player.TestMove(Vector3.zero);
                until = Time.realtimeSinceStartupAsDouble + 1;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                if (test == "slope") Require(player.PredictedPosition.y > 200.5f, "Local prediction did not climb ramp.");
                Require(Vector3.Distance(player.PredictedPosition, player.transform.position) < 0.15f, "Terrain prediction did not converge.");
            }
            else if (test == "correction")
            {
                player.TestPredictionOffset(Vector3.right * 3);
                until = Time.realtimeSinceStartupAsDouble + 0.3;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(Vector3.Distance(player.PredictedPosition, Start) < 0.15f, "Large local position error did not reconcile.");
                player.TestPredictionOffset(Vector3.right * 0.2f);
                until = Time.realtimeSinceStartupAsDouble + 0.4;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(Vector3.Distance(player.PresentationPosition, Start) < 0.15f, "Small visual correction did not settle.");
            }
            else if (test == "snapshot-timeout")
            {
                player.TestSuspendSnapshots = true;
                player.TestMove(Vector3.forward);
                until = Time.realtimeSinceStartupAsDouble + 0.8;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(!player.TestPredictionFresh && player.TestPendingInputs <= CoopPrediction.HistoryLimit, "Prediction did not bound missing acknowledgements.");
                Vector3 before = player.PredictedPosition;
                until = Time.realtimeSinceStartupAsDouble + 0.2;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(Vector3.ProjectOnPlane(player.PredictedPosition - before, Vector3.up).magnitude < 0.01f, "Stale prediction kept moving.");
                player.TestMove(Vector3.zero); player.TestSuspendSnapshots = false;
                until = Time.realtimeSinceStartupAsDouble + 0.5;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(player.TestPredictionFresh && Vector3.Distance(player.PredictedPosition, player.transform.position) < 0.15f, "Prediction did not recover after snapshots resumed.");
            }
            else
            {
                player.TestNetworkDelay = 0.1;
                player.TestMove(Vector3.forward);
                until = Time.realtimeSinceStartupAsDouble + 0.08;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(player.TestPendingInputs > 0, "No pending inputs at epoch reset.");
                player.TestMove(Vector3.zero);
                var old = player.TestLastSnapshot;
                Mark(folder, "change-epoch");
                while (player.ControlEpoch.Value == epoch || !player.TestPredictionFresh) yield return null;
                player.TestSnapshot(old);
                until = Time.realtimeSinceStartupAsDouble + 0.5;
                while (Time.realtimeSinceStartupAsDouble < until) yield return null;
                Require(Vector3.Distance(player.PredictedPosition, Start) < 0.15f, "Old epoch prediction survived reset.");
            }
            player.TestMove(Vector3.zero);
            Debug.Log("[Prediction] PASS client " + test);
            Mark(folder, "done-" + i);
            if (obstacle != null) UnityEngine.Object.Destroy(obstacle);
        }
        player.TestNetworkDelay = 0; player.TestDropEvery = 0; player.TestSuspendSnapshots = false;
        while (!Has(folder, "complete")) yield return null;
        Vector3 original = JsonUtility.FromJson<Vector3>(File.ReadAllText(FilePath(folder, "complete")));
        while (Vector3.Distance(player.PredictedPosition, original) > 0.5f || Vector3.Distance(player.transform.position, original) > 0.5f) yield return null;
        Mark(folder, "restored");
        UnityEngine.Object.Destroy(floor);
    }
}
#endif
