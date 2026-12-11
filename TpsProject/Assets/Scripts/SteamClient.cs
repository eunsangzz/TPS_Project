#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
using System;
using Steamworks;
using UnityEngine;

// Local Steam profile only. Game login and room approval still require their own credentials.
public sealed class SteamClient : MonoBehaviour
{
    public const uint TestAppId = 480;
    private static uint ExpectedAppId => GameAuthClient.Configured ? GameAuthClient.OnlineAppId : TestAppId;
    public static SteamClient Instance { get; private set; }
    public bool Initialized { get; private set; }
    public bool LoggedOn => SteamId != 0;
    public bool DisabledByUser { get; } = Array.IndexOf(Environment.GetCommandLineArgs(), "-noSteam") >= 0;
    public ulong SteamId { get; private set; }
    public string DisplayName { get; private set; } = "";
    public Texture2D Avatar { get; private set; }

    private int avatarHandle;
    private float nextRefresh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void StartClient()
    {
        if ((Debug.isDebugBuild || GameAuthClient.Configured) && !CoopLaunch.IsServer && Instance == null)
            new GameObject(nameof(SteamClient)).AddComponent<SteamClient>();
    }

    private void OnEnable()
    {
        if ((!Debug.isDebugBuild && !GameAuthClient.Configured) || CoopLaunch.IsServer || (Instance != null && Instance != this))
        {
            Destroy(this);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        try
        {
            if (DisabledByUser || !SteamAPI.IsSteamRunning())
            {
                Debug.Log("[Steam] Client disabled or not running. Continuing offline.");
                return;
            }
            var result = SteamAPI.InitEx(out _);
            if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                Debug.LogWarning("[Steam] Initialization failed (" + result + "). Check Steam login and steam_appid.txt.");
                return;
            }
            Initialized = true;
            if (SteamUtils.GetAppID().m_AppId != ExpectedAppId)
            {
                Debug.LogWarning("[Steam] Unexpected App ID. Skipping the development profile.");
                Shutdown();
                return;
            }
            Debug.Log("[Steam] Initialized for App ID " + ExpectedAppId + ".");
            RefreshProfile();
        }
        catch (Exception ex)
        {
            HandleFailure(ex);
        }
    }

    public void Retry()
    {
        if (LoggedOn || DisabledByUser || !isActiveAndEnabled) return;
        enabled = false;
        enabled = true;
    }

    private void Update()
    {
        if (!Initialized) return;
        try
        {
            SteamAPI.RunCallbacks();
            if (Time.unscaledTime >= nextRefresh) RefreshProfile();
        }
        catch (Exception ex)
        {
            HandleFailure(ex);
        }
    }

    private void RefreshProfile()
    {
        nextRefresh = Time.unscaledTime + 2f;
        var user = SteamUser.BLoggedOn() ? SteamUser.GetSteamID() : CSteamID.Nil;
        if (!user.IsValid())
        {
            if (LoggedOn) Debug.Log("[Steam] Signed out. Local profile cleared.");
            ClearProfile();
            return;
        }
        if (user.m_SteamID != SteamId)
        {
            ClearProfile();
            SteamId = user.m_SteamID;
            Debug.Log("[Steam] Local account connected.");
        }
        DisplayName = SteamFriends.GetPersonaName();
        int handle = SteamFriends.GetMediumFriendAvatar(user);
        if (handle == avatarHandle) return;
        if (Avatar != null) Destroy(Avatar);
        Avatar = null;
        avatarHandle = 0;
        if (handle <= 0 || !SteamUtils.GetImageSize(handle, out uint width, out uint height) ||
            width == 0 || height == 0 || width > 256 || height > 256) return;

        byte[] pixels = new byte[width * height * 4];
        if (!SteamUtils.GetImageRGBA(handle, pixels, pixels.Length)) return;
        // Steam supplies rows top first. Unity textures start at the bottom left.
        int stride = (int)width * 4;
        for (int y = 0; y < height / 2; y++)
        {
            int top = y * stride, bottom = pixels.Length - top - stride;
            for (int x = 0; x < stride; x++)
                (pixels[top + x], pixels[bottom + x]) = (pixels[bottom + x], pixels[top + x]);
        }
        Avatar = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
        Avatar.LoadRawTextureData(pixels);
        Avatar.Apply(false, true);
        avatarHandle = handle;
    }

    private void ClearProfile()
    {
        if (Avatar != null) Destroy(Avatar);
        Avatar = null;
        avatarHandle = 0;
        SteamId = 0;
        DisplayName = "";
    }

    private void HandleFailure(Exception ex)
    {
        Debug.LogWarning("[Steam] Client unavailable (" + ex.GetType().Name + "). Continuing offline.");
        Shutdown();
    }

    private void Shutdown()
    {
        ClearProfile();
        if (!Initialized) return;
        Initialized = false;
        SteamAPI.Shutdown();
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        Instance = null;
        Shutdown();
    }
}
#endif
