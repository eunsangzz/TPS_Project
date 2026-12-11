#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
using System;
using System.IO;
using Steamworks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

[InitializeOnLoad]
public static class SteamClientChecks
{
    private const string Active = "SteamClientChecks.Active";
    private static double deadline;
    private static bool returning;
    private static SteamClient originalClient;

    static SteamClientChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Active, false)) return;
            EditorApplication.delayCall += Check;
        };
    }

    public static void RunBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Login.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Check()
    {
        SessionState.SetBool(Active, false);
        try
        {
            if (UnityEngine.Object.FindAnyObjectByType<LoginScreenUI>() == null || GameSession.Instance?.AuthClient == null)
                throw new Exception("Login screen or account client missing.");
            var client = SteamClient.Instance;
            if (client == null || UnityEngine.Object.FindObjectsByType<SteamClient>().Length != 1)
                throw new Exception("Expected exactly one Steam client at startup.");
            if (File.ReadAllText("steam_appid.txt").Trim() != "480" || SteamClient.TestAppId != 480)
                throw new Exception("Expected the development App ID.");
            if (GameSession.Instance.AuthClient.IsSignedIn)
                throw new Exception("A local Steam profile must not grant game access.");
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-requireSteam") >= 0 && !client.LoggedOn)
                throw new Exception("Live Steam profile required.");
            if (Array.IndexOf(args, "-noSteam") >= 0 && (client.Initialized || client.LoggedOn))
                throw new Exception("Steam was initialized despite -noSteam.");
            if (client.LoggedOn)
            {
                if (!client.Initialized || client.SteamId != SteamUser.GetSteamID().m_SteamID ||
                    string.IsNullOrEmpty(client.DisplayName) || client.DisplayName != SteamFriends.GetPersonaName())
                    throw new Exception("Steam profile does not match the active account.");
            }
            else if (client.DisplayName != "" || client.Avatar != null)
                throw new Exception("Unexpected Steam state without an account.");
            CheckLoginScreen(client);
            originalClient = client;
            if (Array.IndexOf(args, "-requireSteam") >= 0)
            {
                var auth = GameSession.Instance.AuthClient;
                auth.StartCoroutine(auth.ProbeSteamTicket(ok =>
                {
                    if (!ok || auth.IsSignedIn)
                    {
                        Debug.LogError("[SteamCheck] No development ticket or unexpected server session.");
                        EditorApplication.Exit(1);
                        return;
                    }
                    Debug.Log("[SteamCheck] Steam issued a Web API ticket. Cancelled locally without server exchange.");
                    StartSolo();
                }));
                return;
            }
            StartSolo();
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    private static void StartSolo()
    {
        try
        {
            returning = false;
            deadline = EditorApplication.timeSinceStartup + 75;
            GameObject.Find("SoloButton").GetComponent<Button>().onClick.Invoke();
            EditorApplication.update += CheckSolo;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    private static void CheckSolo()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Solo scene transition timed out.");
            if (!returning)
            {
                if (SceneManager.GetActiveScene().name != "MainScene") return;
                GameSession.Instance.ScoreClient.QueueScore(100);
                if (GameSession.Instance.ScoreClient.HasPendingScore || GameSession.Instance.AuthClient.IsSignedIn)
                    throw new Exception("Local solo should not submit or queue online scores.");
                returning = true;
                SceneManager.LoadScene("Login");
                return;
            }
            if (SceneManager.GetActiveScene().name != "Login" || GameObject.Find("SoloButton") == null) return;
            EditorApplication.update -= CheckSolo;
            var client = SteamClient.Instance;
            if (client == null || client != originalClient)
                throw new Exception("Steam session changed across scenes.");
            CheckLoginScreen(client);
            bool connected = client.LoggedOn;
            bool hasAvatar = client.Avatar != null;
            client.enabled = false;
            UnityEngine.Object.FindAnyObjectByType<LoginScreenUI>().SendMessage("Update");
            if (GameObject.Find("ProfileName").GetComponent<TextMeshProUGUI>().text != "Guest" ||
                GameObject.Find("ProfileAvatar") != null)
                throw new Exception("Steam profile remained visible after disconnect.");
            if (SteamClient.Instance != null || client.Initialized || client.LoggedOn || client.Avatar != null || client.DisplayName != "")
                throw new Exception("Steam session survived shutdown.");
            Debug.Log("[SteamCheck] PASS. Profile connected = " + connected + ", avatar = " + hasAvatar + ". Login, solo, return and cleanup OK.");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            EditorApplication.update -= CheckSolo;
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    private static void CheckLoginScreen(SteamClient client)
    {
        var session = GameSession.Instance;
        if (GameObject.Find("ProfileName") == null || GameObject.Find("SoloButton") == null)
            throw new Exception("Steam or offline guest should reach the solo menu automatically.");
        var name = GameObject.Find("ProfileName").GetComponent<TextMeshProUGUI>();
        Canvas.ForceUpdateCanvases();
        name.ForceMeshUpdate();
        if (name.textInfo.characterCount == 0) throw new Exception("Profile name is clipped.");
        if (name.richText || name.text != (client.LoggedOn ? client.DisplayName : "Guest"))
            throw new Exception("Incorrect local nickname or unsafe markup.");
        if (client.Avatar != null && GameObject.Find("ProfileAvatar")?.GetComponent<RawImage>().texture != client.Avatar)
            throw new Exception("Steam avatar missing.");
        if (GameObject.Find("PasswordInput") != null || session.ScoreClient.IsLoadingLeaderboard ||
            session.AuthClient.IsBusy || session.AuthClient.IsSignedIn)
            throw new Exception("Local startup should not request game services.");
        GameObject.Find("CoopButton").GetComponent<Button>().onClick.Invoke();
        Canvas.ForceUpdateCanvases();
        if (CoopSessionController.Instance != null || GameObject.Find("GuestButton") != null ||
            GameObject.Find("LoginButton") != null || GameObject.Find("PasswordInput") != null ||
            GameObject.Find("UsernameInput") != null || session.AuthClient.IsBusy || session.AuthClient.IsSignedIn)
            throw new Exception("An unverified Steam profile must not open online play or legacy login.");
        var status = GameObject.Find("SteamStatus")?.GetComponent<Text>();
        if (status == null || !status.text.Contains("Steam") || GameObject.Find("SoloButton") == null)
            throw new Exception("Show Steam requirements without blocking offline solo.");
    }
}
#endif
