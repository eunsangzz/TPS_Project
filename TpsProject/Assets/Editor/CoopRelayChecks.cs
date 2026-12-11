using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CoopRelayChecks
{
    private const string Active = "CoopRelayChecks.Active";
    private static double deadline;
    private static bool closing;

    static CoopRelayChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Active, false)) return;
            EditorApplication.delayCall += async () =>
            {
                try
                {
                    await GameSession.GetOrCreate().AuthClient.UseSmokeSession(Environment.GetEnvironmentVariable("TPS_COOP_TEST_TOKEN"));
                }
                catch (Exception)
                {
                    Debug.LogError("[CoopRelay] Set a valid TPS_COOP_TEST_TOKEN before starting this check.");
                    Finish(1);
                    return;
                }
                CoopSessionController.Open();
                CoopSessionController.Instance.CreateRoom();
                deadline = EditorApplication.timeSinceStartup + 100;
                EditorApplication.update += Tick;
            };
        };
    }

    public static void RunBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Login.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        var session = CoopSessionController.Instance;
        if (EditorApplication.timeSinceStartup > deadline)
        { Debug.LogError("[CoopRelay] Service check timed out."); Finish(1); return; }
        if (session == null || session.Busy) return;
        if (closing) { Debug.Log("[CoopRelay] PASS: account authentication, private 2-player session, Relay host, invitation code and leave."); Finish(0); return; }
        if (!session.Connected || string.IsNullOrEmpty(session.Code))
        { Debug.LogError("[CoopRelay] BLOCKED: " + session.Status); Finish(1); return; }
        closing = true;
        session.Leave();
    }

    private static void Finish(int code)
    {
        EditorApplication.update -= Tick;
        SessionState.SetBool(Active, false);
        EditorApplication.Exit(code);
    }
}
