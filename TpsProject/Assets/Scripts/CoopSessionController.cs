using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CoopSessionController : MonoBehaviour
{
    public static CoopSessionController Instance { get; private set; }
    public NetworkManager Network { get; private set; }
    public RunMode Mode { get; private set; }
    public bool Busy { get; private set; }
    public bool Started { get; private set; }
    public bool Visible { get; private set; }
    public bool Dedicated { get; private set; }
    public bool Direct { get; private set; }
    public bool Listening => Network != null && Network.IsListening;
    public string Endpoint { get; private set; } = "";
    public int LobbyCount { get; private set; }
    public int ReadyCount { get; private set; }
    public bool LocalReady { get; private set; }
    public string LobbyStatus { get; private set; } = "";
    public string Status { get; private set; } = "Create a room or enter an invitation code.";
    public string Code => session?.Code ?? (localTest ? "LOCAL TEST" : "");
    public bool Connected => Network != null && Network.IsListening && Network.IsConnectedClient;
    public bool CanStart => !Busy && Connected && Network.IsHost && !Started && Network.ConnectedClients.Count == 2;
    private ISession session;
    private bool leaving;
    private bool localTest;
    private const string RelayTicketPrefix = "TPS_AUTH2:";
    private readonly Dictionary<ulong, string> relayAccounts = new();
    private int operation;
    private double loadDeadline;
    private CoopUI ui;
    internal static readonly string ReadyMessage = "TPS.Ready." + CoopRules.Protocol;
    private static readonly string LobbyMessage = "TPS.Lobby." + CoopRules.Protocol;
    private static string ConnectionKey(bool direct) => (direct ? "TPS_DIRECT_" : "TPS_COOP_") + CoopRules.Protocol;
    private readonly HashSet<ulong> approved = new();
    private readonly HashSet<ulong> ready = new();
    private ulong[] matchClients = Array.Empty<ulong>();
    private ushort serverPort;
    private double connectDeadline;
    private bool serverFailed;
    private AsyncOperation pendingSceneLoad;

    public static void Open()
    {
        if (Instance == null) new GameObject("CoopSession").AddComponent<CoopSessionController>();
        if (!Instance.Listening) Instance.Mode = RunSelection.Selected;
        Instance.Visible = !CoopLaunch.IsServer;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Application.runInBackground = true;
        if (!CoopLaunch.IsServer) ui = gameObject.AddComponent<CoopUI>();
    }

    private void CreateNetwork()
    {
        if (Network != null) throw new InvalidOperationException("A network is already active.");
        CoopAssets assets = Resources.Load<CoopAssets>("CoopAssets");
        if (assets == null) throw new InvalidOperationException("Coop assets missing. Run Tools/Coop/Build Scene And Prefabs.");
        var root = new GameObject("CoopNetwork");
        DontDestroyOnLoad(root);
        var transport = root.AddComponent<UnityTransport>();
        Network = root.AddComponent<NetworkManager>();
        Network.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = transport,
            EnableSceneManagement = true,
            ConnectionApproval = true,
            ProtocolVersion = Direct || localTest ? CoopRules.Protocol : (ushort)(CoopRules.Protocol + 1),
            TickRate = 30,
            LoadSceneTimeOut = 90,
            ConnectionData = Encoding.UTF8.GetBytes(ConnectionKey(Direct))
        };
        Network.AddNetworkPrefab(assets.playerPrefab);
        Network.AddNetworkPrefab(assets.meleePrefab);
        Network.AddNetworkPrefab(assets.rangedPrefab);
        var registered = new HashSet<GameObject> { assets.meleePrefab, assets.rangedPrefab };
        var catalog = EnemySpawnCatalog.Load();
        if (catalog != null && catalog.Validate() == null)
            foreach (var entry in catalog.enemies)
                if (registered.Add(entry.coopPrefab)) Network.AddNetworkPrefab(entry.coopPrefab);
        Network.ConnectionApprovalCallback = Approve;
        Network.OnClientConnectedCallback += OnConnected;
        Network.OnClientDisconnectCallback += OnDisconnected;
        Network.OnTransportFailure += OnTransportFailure;
        Network.OnServerStarted += TrackSceneLoads;
        Network.OnClientStarted += TrackSceneLoads;
    }

    private void TrackSceneLoads()
    {
        if (!Direct && !Network.IsServer)
            Network.CustomMessagingManager.RegisterNamedMessageHandler(LobbyMessage, ReceiveLobby);
        Network.SceneManager.OnSceneEvent -= OnSceneEvent;
        Network.SceneManager.OnSceneEvent += OnSceneEvent;
    }

    private void OnSceneEvent(SceneEvent sceneEvent)
    {
        if (sceneEvent.SceneEventType == SceneEventType.Load && sceneEvent.SceneName == "CoopScene")
            pendingSceneLoad = sceneEvent.AsyncOperation;
    }

    private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        if (!Direct && !localTest)
        {
            response.CreatePlayerObject = false;
            if (request.ClientNetworkId == NetworkManager.ServerClientId)
            {
                var auth = GameSession.Instance?.AuthClient;
                response.Approved = auth != null && auth.IsSignedIn;
                if (response.Approved) relayAccounts[request.ClientNetworkId] = auth.CurrentUser.id;
                return;
            }
            string payload = Encoding.ASCII.GetString(request.Payload);
            response.Reason = "Invalid room admission.";
            if (Started || leaving || session == null || payload.Length != RelayTicketPrefix.Length + 64 ||
                !payload.StartsWith(RelayTicketPrefix, StringComparison.Ordinal)) return;
            response.Pending = true;
            _ = VerifyRelayMember(request.ClientNetworkId, payload.Substring(RelayTicketPrefix.Length), response);
            return;
        }
        bool version = Encoding.UTF8.GetString(request.Payload) == ConnectionKey(Dedicated);
        response.Approved = !Started && !leaving && version &&
            (Dedicated ? approved.Count : Network.ConnectedClients.Count) < CoopRules.MaxPlayers;
        if (response.Approved && Dedicated) approved.Add(request.ClientNetworkId);
        response.CreatePlayerObject = false;
        response.Pending = false;
        response.Reason = Started ? "The game has already started." : !version ? "Game versions differ." : "The room is full.";
    }

    private async Task VerifyRelayMember(ulong client, string proof, NetworkManager.ConnectionApprovalResponse response)
    {
        NetworkManager network = Network;
        try
        {
            string account = await GameSession.Instance.AuthClient.RedeemRoomTicket(Code, proof);
            if (network == null || network != Network || !network.PendingClients.ContainsKey(client) ||
                Started || leaving || string.IsNullOrEmpty(account)) return;
            if (relayAccounts.ContainsValue(account)) { response.Reason = "This account is already in the room."; return; }
            if (relayAccounts.Count >= CoopRules.MaxPlayers) { response.Reason = "The room is full."; return; }
            relayAccounts.Add(client, account);
            response.Approved = true;
        }
        catch (Exception) { response.Reason = "Room admission failed. Sign in and try again."; }
        finally { response.Pending = false; }
    }

    public async void CreateRoom() => await Connect(null);
    public async void JoinRoom(string code) => await Connect(code.Trim().ToUpperInvariant());

    private async Task Connect(string code)
    {
        if (Busy || Listening || leaving) return;
        var auth = GameSession.Instance?.AuthClient;
        if (auth == null || !auth.IsSignedIn) { Status = "Sign in with Steam first."; return; }
        if (code != null && string.IsNullOrWhiteSpace(code)) { Status = "Enter an invitation code."; return; }
        Busy = true;
        Direct = false;
        localTest = false;
        int ticket = ++operation;
        Status = "Connecting...";
        try
        {
            string loginToken = auth.Token;
            var tokens = await auth.GetMultiplayerTokens();
            if (ticket != operation) return;
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();
                options.SetProfile(Profile());
                await UnityServices.InitializeAsync(options);
            }
            if (ticket != operation) return;
            if (auth.Token != loginToken) throw new InvalidOperationException("Login changed.");
            if (AuthenticationService.Instance.IsSignedIn) AuthenticationService.Instance.SignOut(true);
            AuthenticationService.Instance.ProcessAuthenticationTokens(tokens.accessToken, tokens.sessionToken);
            string roomTicket = code == null ? null : await auth.GetRoomTicket(code);
            if (ticket != operation) return;
            if (auth.Token != loginToken) throw new InvalidOperationException("Login changed.");
            CreateNetwork();
            if (code != null)
                Network.NetworkConfig.ConnectionData = Encoding.ASCII.GetBytes(RelayTicketPrefix + roomTicket);
            ISession created = code == null
                ? await MultiplayerService.Instance.CreateSessionAsync(new SessionOptions { MaxPlayers = 2, IsPrivate = true }.WithRelayNetwork())
                : await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            if (ticket != operation) { await created.LeaveAsync(); return; }
            session = created;
            session.SessionHostChanged += OnHostChanged;
            session.RemovedFromSession += OnRemoved;
            session.Deleted += OnRemoved;
            Status = "Connected. Waiting for both players and the host to start.";
            Debug.Log("[Coop] Relay session connected.");
        }
        catch (Exception exception)
        {
            if (ticket == operation) { Status = FriendlyError(exception); await Cleanup(); }
        }
        finally { if (ticket == operation) Busy = false; }
    }

    private static string Profile()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-coopProfile") return args[i + 1];
        return Application.isEditor ? "coop-editor" : "coop-player";
    }

    private static string FriendlyError(Exception exception)
    {
        // MPS wraps Lobby errors. Use typed causes rather than displaying service payloads.
        for (Exception cause = exception; cause != null; cause = cause.InnerException)
        {
            if (cause is LobbyServiceException lobby)
            {
                if (lobby.Reason == LobbyExceptionReason.LobbyFull) return "The room is full (2 players).";
                if (lobby.Reason == LobbyExceptionReason.LobbyLocked) return "The game has already started.";
                if (lobby.Reason == LobbyExceptionReason.InvalidJoinCode || lobby.Reason == LobbyExceptionReason.LobbyNotFound)
                    return "Invalid or expired invitation code.";
            }
            if (cause is SessionException error && (error.Error == SessionError.SessionNotFound || error.Error == SessionError.SessionDeleted || error.Error == SessionError.InvalidSessionIdentifier || error.Error == SessionError.InvalidParameter))
                return "Invalid or expired invitation code.";
        }
        Debug.LogWarning("[Coop] Connection failed: " + exception.GetType().Name);
        return "Connection failed. Check the internet connection and Unity Authentication / Lobby / Relay setup, then retry.";
    }

    public async void StartMatch()
    {
        if (Dedicated ? Busy || Started || !Listening || Network.ConnectedClients.Count != 2 || ready.Count != 2 : !CanStart) return;
        Busy = true;
        try
        {
            Started = true; // Close the approval gate before the service request.
            matchClients = Network.ConnectedClientsIds.ToArray();
            if (Dedicated) BroadcastLobby();
            if (session != null)
            {
                IHostSession host = session.AsHost();
                host.IsLocked = true;
                await host.SavePropertiesAsync();
            }
            if (Network == null || Network.ConnectedClients.Count != 2) throw new InvalidOperationException("A player left.");
            Network.SceneManager.OnLoadEventCompleted += OnSceneReady;
            loadDeadline = Time.realtimeSinceStartupAsDouble + 100;
            Status = "Loading the cooperative map...";
            if (Network.SceneManager.LoadScene("CoopScene", LoadSceneMode.Single) != SceneEventProgressStatus.Started)
                throw new InvalidOperationException("Could not load CoopScene.");
        }
        catch (Exception) { await EndSession("Could not start the match. Create a new room."); }
        finally { Busy = false; }
    }

    private void OnSceneReady(string scene, LoadSceneMode mode, System.Collections.Generic.List<ulong> completed, System.Collections.Generic.List<ulong> timedOut)
    {
        if (scene != "CoopScene") return;
        Network.SceneManager.OnLoadEventCompleted -= OnSceneReady;
        if (timedOut.Count > 0 || matchClients.Length != 2 || matchClients.Any(id => !completed.Contains(id)) ||
            SceneManager.GetActiveScene().name != "CoopScene")
        { _ = EndSession("A player did not finish loading."); return; }
        var match = FindFirstObjectByType<CoopMatchController>();
        if (match == null) { _ = EndSession("The cooperative map is missing its match controller."); return; }
        match.Mode.Value = Mode;
        match.SpawnPlayers();
        loadDeadline = 0;
    }

    private void Update()
    {
        if (connectDeadline > 0 && Time.realtimeSinceStartupAsDouble > connectDeadline)
        { connectDeadline = 0; _ = EndSession("Connection timed out. Check the server address and UDP port."); }
        if (loadDeadline > 0 && Time.realtimeSinceStartupAsDouble > loadDeadline)
        { loadDeadline = 0; _ = EndSession("Map loading timed out."); }
        if (Connected && SceneManager.GetActiveScene().name == "CoopScene") Started = true;
    }

    private void OnConnected(ulong client)
    {
        if (Dedicated) { BroadcastLobby(); return; }
        if (Direct)
        {
            connectDeadline = 0;
            Busy = false;
            Status = "Connected. Both players must select READY.";
            SendReady(2); // Request a fresh snapshot after NGO scene synchronization.
        }
        else
        {
            if (Network.IsServer && client != Network.LocalClientId) BroadcastLobby();
            Status = "Connected. Waiting for the host to start.";
        }
    }
    private void OnDisconnected(ulong client)
    {
        if (leaving || Network == null) return;
        if (Network.IsHost && !Direct && !localTest && !relayAccounts.Remove(client)) return;
        if (Dedicated)
        {
            bool member = approved.Remove(client);
            ready.Remove(client);
            // Rejected extra connections must never end a running match.
            if (!member) return;
            if (Started) _ = EndSession("A player disconnected. The session has ended.");
            else { ready.Clear(); BroadcastLobby(); }
            return;
        }
        if (Started || !Network.IsServer || client == Network.LocalClientId)
            _ = EndSession(string.IsNullOrEmpty(Network.DisconnectReason) ? "A player disconnected. The session has ended." : Network.DisconnectReason);
        else Status = "The other player left. Waiting for a new player.";
    }
    private void OnTransportFailure()
    {
        if (Dedicated) { FailServer("UDP transport failed. Check whether the port is already in use."); return; }
        if (!leaving) _ = EndSession("Network connection failed. Check the server address and UDP port.");
    }
    private void OnRemoved() { if (!leaving) _ = EndSession("The room was closed."); }
    private void OnHostChanged(string id) { if (!leaving) _ = EndSession("The host left. Create a new room."); }

    public async void Leave() => await EndSession("Session closed. Create or join another room.");
    public void CloseMenu() { if (!Busy && !Connected) Visible = false; }

    public async Task EndSession(string reason)
    {
        if (leaving) return;
        leaving = true;
        ++operation;
        Busy = true;
        Status = reason;
        AsyncOperation loading = pendingSceneLoad;
        bool returnToLogin = Started || loading != null || SceneManager.GetActiveScene().name != "Login";
        if (Dedicated && Network != null && Network.IsListening)
            foreach (ulong id in Network.ConnectedClientsIds.ToArray()) Network.DisconnectClient(id, reason);
        await Cleanup();
        // NGO shutdown cannot cancel Unity's scene IO. Wait for it before returning
        // to Login, otherwise a late CoopScene activation can strand the client.
        while (loading != null && !loading.isDone) await Task.Yield();
        pendingSceneLoad = null;
        Started = false;
        loadDeadline = 0;
        Time.timeScale = 1;
        connectDeadline = 0;
        ready.Clear(); approved.Clear(); matchClients = Array.Empty<ulong>();
        LobbyCount = ReadyCount = 0; LocalReady = false; LobbyStatus = "";
        if (!Dedicated) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (returnToLogin)
            await LoadLogin();
        leaving = false;
        Busy = false;
        if (Dedicated && !serverFailed) StartDedicated(serverPort);
    }

    private static async Task LoadLogin()
    {
        AsyncOperation load = SceneManager.LoadSceneAsync("Login");
        while (load != null && !load.isDone) await Task.Yield();
    }

    private async Task Cleanup()
    {
        relayAccounts.Clear();
        ISession old = session;
        session = null;
        if (old != null)
        {
            old.SessionHostChanged -= OnHostChanged;
            old.RemovedFromSession -= OnRemoved;
            old.Deleted -= OnRemoved;
        }
        NetworkManager oldNetwork = Network;
        Network = null;
        if (oldNetwork != null)
        {
            oldNetwork.CustomMessagingManager?.UnregisterNamedMessageHandler(ReadyMessage);
            oldNetwork.CustomMessagingManager?.UnregisterNamedMessageHandler(LobbyMessage);
            oldNetwork.OnClientConnectedCallback -= OnConnected;
            oldNetwork.OnClientDisconnectCallback -= OnDisconnected;
            oldNetwork.OnTransportFailure -= OnTransportFailure;
            oldNetwork.OnServerStarted -= TrackSceneLoads;
            oldNetwork.OnClientStarted -= TrackSceneLoads;
            if (oldNetwork.SceneManager != null)
            {
                oldNetwork.SceneManager.OnLoadEventCompleted -= OnSceneReady;
                oldNetwork.SceneManager.OnSceneEvent -= OnSceneEvent;
            }
            oldNetwork.Shutdown();
        }
        if (old != null)
        {
            try { await old.LeaveAsync(); }
            catch (Exception) { Debug.LogWarning("[Coop] Room cleanup could not reach the service; local network was shut down."); }
        }
        if (oldNetwork != null)
        {
            while (oldNetwork != null && oldNetwork.ShutdownInProgress) await Task.Yield();
            if (oldNetwork != null) Destroy(oldNetwork.gameObject);
            await Task.Yield();
        }
    }

    public void StartDedicated(ushort port)
    {
        if (!Debug.isDebugBuild) return;
        if (Listening || leaving || serverFailed) return;
        Dedicated = Direct = true;
        Visible = false;
        serverPort = port;
        Endpoint = "0.0.0.0:" + port;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        try
        {
            CreateNetwork();
            Network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (!Network.StartServer()) { FailServer("Could not bind UDP port " + port); return; }
            Network.CustomMessagingManager.RegisterNamedMessageHandler(ReadyMessage, ReceiveReady);
            Status = "Waiting for two players.";
            Debug.Log("[CoopServer] Listening on " + Endpoint);
        }
        catch (Exception exception) { FailServer(exception.Message); }
    }

    private void FailServer(string reason)
    {
        if (serverFailed) return;
        serverFailed = true;
        Debug.LogError("[CoopServer] Startup/transport failure: " + reason);
        Application.Quit(1);
    }

    public void JoinDirect(string address, string portText)
    {
        if (!Debug.isDebugBuild) return;
        if (Busy || Listening || leaving || Dedicated) return;
        address = address?.Trim();
        if (!CoopLaunch.ValidAddress(address)) { Status = "Enter a valid IPv4 address (for example 192.168.0.10)."; return; }
        if (!CoopLaunch.ValidPort(portText, out ushort port)) { Status = "Enter a port from 1 to 65535."; return; }
        Direct = true; localTest = false; Busy = true; Visible = true;
        Endpoint = address + ":" + port;
        Status = "Connecting to " + Endpoint + "...";
        connectDeadline = Time.realtimeSinceStartupAsDouble + 15;
        try
        {
            CreateNetwork();
            Network.GetComponent<UnityTransport>().SetConnectionData(address, port);
            if (!Network.StartClient()) throw new InvalidOperationException("Client startup failed.");
            Network.CustomMessagingManager.RegisterNamedMessageHandler(LobbyMessage, ReceiveLobby);
        }
        catch (Exception) { _ = EndSession("Connection failed. Check the server address and UDP port."); }
    }

    public void ToggleReady()
    {
        if (Direct && !Dedicated && Connected && !Busy && !Started) SendReady(LocalReady ? (byte)0 : (byte)1);
    }

    private void SendReady(byte value)
    {
        using var writer = new FastBufferWriter(1, Allocator.Temp);
        writer.WriteValueSafe(value);
        Network.CustomMessagingManager.SendNamedMessage(ReadyMessage, NetworkManager.ServerClientId, writer);
    }

    private void ReceiveReady(ulong sender, FastBufferReader reader)
    {
        if (!Dedicated || leaving || Started || !Network.ConnectedClients.ContainsKey(sender) || reader.Length - reader.Position != 1) return;
        reader.ReadValueSafe(out byte value);
        if (value > 2) return;
        if (value == 1) ready.Add(sender);
        else if (value == 0) ready.Remove(sender);
        BroadcastLobby();
        if (Network.ConnectedClients.Count == 2 && ready.Count == 2) StartMatch();
    }

    private void BroadcastLobby()
    {
        if (!Listening || leaving) return;
        ulong[] ids = Network.ConnectedClientsIds.OrderBy(id => id).ToArray();
        LobbyCount = ids.Length;
        ReadyCount = ids.Count(id => ready.Contains(id));
        using var writer = new FastBufferWriter(32, Allocator.Temp);
        writer.WriteValueSafe((byte)Mode);
        writer.WriteValueSafe((byte)ids.Length);
        writer.WriteValueSafe((byte)(Started ? 1 : 0));
        foreach (ulong id in ids)
        {
            writer.WriteValueSafe(id);
            writer.WriteValueSafe((byte)(ready.Contains(id) ? 1 : 0));
        }
        Network.CustomMessagingManager.SendNamedMessage(LobbyMessage, ids, writer);
    }

    private void ReceiveLobby(ulong sender, FastBufferReader reader)
    {
        if (Network.IsServer || sender != NetworkManager.ServerClientId || reader.Length - reader.Position < 3 || leaving) return;
        reader.ReadValueSafe(out byte mode);
        if (mode > (byte)RunMode.Mission) return;
        reader.ReadValueSafe(out byte count);
        reader.ReadValueSafe(out byte starting);
        if (count > 2 || starting > 1 || reader.Length - reader.Position != count * 9) return;
        var ids = new HashSet<ulong>();
        int readyCount = 0;
        bool ownReady = false;
        string text = "";
        for (int i = 0; i < count; i++)
        {
            reader.ReadValueSafe(out ulong id);
            reader.ReadValueSafe(out byte value);
            if (!ids.Add(id) || value > 1) return;
            if (value == 1) readyCount++;
            bool own = id == Network.LocalClientId;
            if (own) ownReady = value == 1;
            text += $"PLAYER {i + 1}{(own ? " (YOU)" : "")}: {(value == 1 ? "READY" : "NOT READY")}\n";
        }
        if (count < 2) text += "PLAYER 2: WAITING";
        Mode = (RunMode)mode;
        LobbyCount = count; ReadyCount = readyCount; LocalReady = ownReady; LobbyStatus = text;
        if (starting == 1) { Started = true; Status = "Loading the cooperative map..."; }
    }

    // Explicit development harness: never selected by the player-facing Relay UI.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public void StartLocalTest(bool host, ushort port = 7777)
    {
        localTest = true;
        Visible = true;
        CreateNetwork();
        Network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port);
        bool success = host ? Network.StartHost() : Network.StartClient();
        if (!success) throw new InvalidOperationException("Local test network could not start.");
    }
#endif

    private void OnDestroy() { if (Instance == this) Instance = null; }
}
