#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using System.Text;
using UnityEngine;

// Rejection and cancellation tests launched without -coopConnect.
public class CoopDirectProbe : MonoBehaviour
{
    private string mode;
    private string port;
    private IEnumerator flow;
    private double deadline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartProbe()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-coopProbe");
        if (index < 0 || index + 1 >= args.Length) return;
        var probe = new GameObject("DirectProbe").AddComponent<CoopDirectProbe>();
        DontDestroyOnLoad(probe.gameObject);
        probe.mode = args[index + 1];
        index = Array.IndexOf(args, "-coopPort");
        probe.port = index >= 0 && index + 1 < args.Length ? args[index + 1] : "7777";
        probe.deadline = Time.realtimeSinceStartupAsDouble + 45;
        probe.flow = probe.Check();
    }

    private void Update()
    {
        if (flow == null) return;
        try
        {
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new Exception("Probe timed out.");
            if (flow.MoveNext()) return;
            Debug.Log("[DirectProbe] PASS " + mode);
            flow = null;
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Debug.LogError("[DirectProbe] FAIL " + mode + ": " + exception);
            flow = null;
            Application.Quit(1);
        }
    }

    private IEnumerator Check()
    {
        CoopSessionController.Open();
        var session = CoopSessionController.Instance;
        if (mode == "invalid")
        {
            foreach (string address in new[] { "", "127.1", "localhost", "256.0.0.1", "0.0.0.0", "224.0.0.1" })
            {
                session.JoinDirect(address, port);
                Require(!session.Listening && !session.Busy && session.Status.Contains("IPv4"), "Invalid address accepted.");
            }
            foreach (string value in new[] { "0", "65536", "abc", "-1" })
            {
                session.JoinDirect("127.0.0.1", value);
                Require(!session.Listening && !session.Busy && session.Status.Contains("port"), "Invalid port accepted.");
            }
            yield break;
        }
        session.JoinDirect("127.0.0.1", port);
        if (mode == "version") session.Network.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes("TPS_DIRECT_OLD");
        if (mode == "protocol") session.Network.NetworkConfig.ProtocolVersion = 1;
        if (mode == "ui")
        {
            while (!session.Connected || session.LobbyCount != 1) yield return null;
            session.ToggleReady();
            while (!session.LocalReady) yield return null;
            double until = Time.realtimeSinceStartupAsDouble + 2;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            string output = System.IO.Path.Combine(Application.dataPath, "..", "CoopDirectLobby.png");
            CaptureLobby(output);
            until = Time.realtimeSinceStartupAsDouble + 3;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(System.IO.File.Exists(output), "Lobby screenshot was not saved.");
            session.Leave();
        }
        else if (mode == "wait")
        {
            while (!session.Connected) yield return null;
            while (session.LobbyCount < 2) yield return null;
            session.ToggleReady();
            while (!session.LocalReady) yield return null;
            double until = Time.realtimeSinceStartupAsDouble + 4;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            session.Leave();
        }
        else if (mode == "survivor")
        {
            while (!session.Connected || session.LobbyCount < 2) yield return null;
            while (session.ReadyCount < 1) yield return null;
            while (session.LobbyCount != 1) yield return null;
            Require(!session.Started && !session.LocalReady && session.ReadyCount == 0, "Lobby departure did not reset readiness.");
            session.Leave();
        }
        else if (mode == "cancel") session.Leave();
        while (session.Busy || session.Listening) yield return null;
        string expected = mode == "full" ? "full" : mode == "busy" ? "started" : mode == "version" ? "versions" : "";
        Require(expected.Length == 0 || session.Status.Contains(expected), "Unexpected reason: " + session.Status);
        Require(!session.Connected && CoopPlayer.Local == null && Time.timeScale == 1, "Incomplete cleanup.");
        Debug.Log("[DirectProbe] End status: " + session.Status);
    }

    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }

    private static void CaptureLobby(string path)
    {
        // Hidden test windows do not present frames; render the actual UI offscreen.
        var root = new GameObject("LobbyCapture", typeof(Camera));
        var camera = root.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        var texture = new RenderTexture(1280, 720, 24);
        var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
        try
        {
            foreach (var canvas in canvases) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 0.5f; }
            camera.targetTexture = texture;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = texture;
            pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            pixels.Apply();
            System.IO.File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            foreach (var canvas in canvases) if (canvas != null) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null; }
            RenderTexture.active = previous;
            texture.Release();
            Destroy(texture); Destroy(pixels); Destroy(root);
        }
    }
}
#endif
