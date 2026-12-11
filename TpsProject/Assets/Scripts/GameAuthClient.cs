using System;
using System.Collections;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
using Steamworks;
#endif

public class GameAuthClient : MonoBehaviour
{
    // Public deployment settings only. A zero App ID keeps Spacewar in local mode.
    public static readonly uint OnlineAppId = 0;
    public static readonly string ServerUrl = "";
    public static bool Configured => OnlineAppId != 0 && OnlineAppId != 480 &&
        Uri.TryCreate(ServerUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(url.UserInfo) && string.IsNullOrEmpty(url.Query) && string.IsNullOrEmpty(url.Fragment);

    private Coroutine pendingLogin;
    private ulong steamOwner;
    private double expiresAt;

    public string Token { get; private set; }
    public AuthUser CurrentUser { get; private set; }
    public string LastError { get; private set; }
    public bool IsBusy { get; private set; }
    public bool IsSignedIn => !string.IsNullOrEmpty(Token) && CurrentUser != null;
    public string ServerBaseUrl => ServerUrl.TrimEnd('/');

    [Serializable] public class MultiplayerTokens { public string accessToken; public string sessionToken; }
    [Serializable] private class RoomRequest { public string room; public string ticket; }
    [Serializable] private class RoomTicket { public string ticket; }
    [Serializable] private class RoomMember { public string userId; }

    public Task<MultiplayerTokens> GetMultiplayerTokens() =>
        PostMultiplayer<MultiplayerTokens>("/multiplayer/auth", "{}");

    public async Task<string> GetRoomTicket(string room) =>
        (await PostMultiplayer<RoomTicket>("/multiplayer/tickets", JsonUtility.ToJson(new RoomRequest { room = room }))).ticket;

    public async Task<string> RedeemRoomTicket(string room, string ticket) =>
        (await PostMultiplayer<RoomMember>("/multiplayer/tickets/redeem", JsonUtility.ToJson(new RoomRequest { room = room, ticket = ticket }))).userId;

    private async Task<T> PostMultiplayer<T>(string path, string json)
    {
        if (!IsSignedIn) throw new InvalidOperationException("Sign in first.");
        using var request = new UnityWebRequest(ServerBaseUrl + path, "POST");
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Authorization", "Bearer " + Token);
        request.redirectLimit = 0;
        request.timeout = path.EndsWith("/redeem") ? 8 : 90;
        await request.SendWebRequest();
        return JsonUtility.FromJson<T>(request.downloadHandler.text);
    }

    public event Action<AuthUser> SignedIn;
    public event Action<string> SignInFailed;

    public void ClearSession()
    {
        Token = null;
        CurrentUser = null;
        steamOwner = 0;
    }

    public void LoginWithSteam()
    {
        if (IsBusy) return;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
        var client = SteamClient.Instance;
        if (client == null || !client.LoggedOn) { Fail("Sign in to Steam to play online."); return; }
        if (!Configured) { Fail("Steam online play requires a dedicated game App ID and server."); return; }
        steamOwner = client.SteamId;
        IsBusy = true;
        LastError = "";
        pendingLogin = StartCoroutine(ExchangeTicket(client));
#else
        Fail("Steam is unavailable on this platform.");
#endif
    }

    private void Fail(string reason)
    {
        ClearSession();
        IsBusy = false;
        LastError = reason;
        SignInFailed?.Invoke(reason);
    }

#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
    private HAuthTicket handle = HAuthTicket.Invalid;
    private Callback<GetTicketForWebApiResponse_t> callback;
    private string proof;

    private void ReleaseTicket()
    {
        callback?.Dispose();
        callback = null;
        proof = null;
        if (handle != HAuthTicket.Invalid && SteamClient.Instance != null && SteamClient.Instance.Initialized)
            SteamUser.CancelAuthTicket(handle);
        handle = HAuthTicket.Invalid;
    }

    private void ReceiveTicket(GetTicketForWebApiResponse_t result)
    {
        if (result.m_hAuthTicket != handle) return;
        proof = result.m_eResult == EResult.k_EResultOK && result.m_cubTicket > 0 &&
            result.m_rgubTicket != null && result.m_cubTicket <= result.m_rgubTicket.Length
            ? BitConverter.ToString(result.m_rgubTicket, 0, result.m_cubTicket).Replace("-", "") : "";
    }

    private IEnumerator RequestTicket()
    {
        callback = Callback<GetTicketForWebApiResponse_t>.Create(ReceiveTicket);
        handle = SteamUser.GetAuthTicketForWebApi("tps-project");
        double deadline = Time.realtimeSinceStartupAsDouble + 10;
        while (handle != HAuthTicket.Invalid && proof == null && Time.realtimeSinceStartupAsDouble < deadline)
            yield return null;
    }

#if UNITY_EDITOR
    // Check the native callback without sending or exposing the development ticket.
    public IEnumerator ProbeSteamTicket(Action<bool> done)
    {
        if (IsBusy || IsSignedIn || Configured) { done(false); yield break; }
        yield return RequestTicket();
        bool received = !string.IsNullOrEmpty(proof);
        ReleaseTicket();
        done(received);
    }
#endif

    private IEnumerator ExchangeTicket(SteamClient client)
    {
        yield return RequestTicket();
        if (string.IsNullOrEmpty(proof) || !SameAccount())
        {
            ReleaseTicket();
            Fail("Steam ticket unavailable. Please retry.");
            yield break;
        }

        string json = JsonUtility.ToJson(new SteamRequest { ticket = proof, displayName = client.DisplayName });
        using var request = new UnityWebRequest(ServerBaseUrl + "/auth/steam", "POST");
        request.timeout = 20;
        request.redirectLimit = 0;
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        yield return request.SendWebRequest();
        ReleaseTicket();
        pendingLogin = null;
        AuthResponse response = null;
        if (request.result == UnityWebRequest.Result.Success && SameAccount())
        {
            try { response = JsonUtility.FromJson<AuthResponse>(request.downloadHandler.text); }
            catch (ArgumentException) { }
        }
        if (string.IsNullOrEmpty(response?.token) || string.IsNullOrEmpty(response.user?.id))
        {
            Fail("Steam verification failed. Please retry.");
            yield break;
        }
        Token = response.token;
        CurrentUser = response.user;
        expiresAt = Time.realtimeSinceStartupAsDouble + 12 * 3600 - 60;
        IsBusy = false;
        SignedIn?.Invoke(CurrentUser);
    }

    private bool SameAccount() => SteamClient.Instance != null && SteamClient.Instance.SteamId == steamOwner;

    private void Update()
    {
        if (steamOwner == 0 || (SameAccount() && (!IsSignedIn || Time.realtimeSinceStartupAsDouble < expiresAt))) return;
        CancelLogin();
        var coop = CoopSessionController.Instance;
        if (coop != null && !coop.Direct && (coop.Busy || coop.Listening)) coop.Leave();
        Fail("Steam session ended. Sign in again.");
    }
#endif

    public void CancelLogin()
    {
        if (pendingLogin != null) StopCoroutine(pendingLogin);
        pendingLogin = null;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
        ReleaseTicket();
#endif
        IsBusy = false;
    }

    private void OnDestroy() => CancelLogin();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Development checks require a server-verified Steam session.
    public async Task UseSmokeSession(string token)
    {
        if (!Configured) throw new InvalidOperationException("Configure the Steam server first.");
        if (string.IsNullOrEmpty(token)) throw new InvalidOperationException("Set TPS_COOP_TEST_TOKEN for this Relay smoke process.");
        using var request = UnityWebRequest.Get(ServerBaseUrl + "/auth/me");
        request.redirectLimit = 0;
        request.SetRequestHeader("Authorization", "Bearer " + token);
        request.timeout = 90;
        await request.SendWebRequest();
        var identity = JsonUtility.FromJson<AuthResponse>(request.downloadHandler.text);
        CurrentUser = identity.user;
        Token = token;
    }
#endif

    [Serializable]
    private class SteamRequest
    {
        public string ticket;
        public string displayName;
    }

    [Serializable]
    private class AuthResponse
    {
        public string token;
        public AuthUser user;
    }

    [Serializable]
    public class AuthUser
    {
        public string id;
        public string displayName;
    }
}
