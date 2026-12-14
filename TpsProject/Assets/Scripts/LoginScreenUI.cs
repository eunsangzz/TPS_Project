using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class LoginScreenUI : MonoBehaviour
{
    [SerializeField] private string mainSceneName = "MainScene";

    private GameSession session;
    private Text statusText;
    private Button cancelButton;
    private Button coopButton;
    private Button soloButton;
    private Button refreshButton;
    private Button retrySteamButton;
    private RawImage profileAvatar;
    private Text profileBadge;
    private Text profileSource;
    private Text profileHint;
    private TextMeshProUGUI profileName;
    private Text leaderboardStatus;
    private Text personalBest;
    private Text personalSkills;
    private readonly Text[] ranks = new Text[10];
    private readonly Text[] names = new Text[10];
    private readonly Text[] scores = new Text[10];
    private readonly Text[] skillRecords = new Text[10];
    private RectTransform contentRect;
    private Canvas loginCanvas;
    private bool enteringGame;
    private bool openMultiplayer;
    private bool refreshAfterLoad;
    private GameObject settingsPanel;
    private bool OnlineReady => session.AuthClient.IsSignedIn && session.PlayerData != null &&
        session.PlayerData.userId == session.AuthClient.CurrentUser.id;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateInLoginScene()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        EnsureLoginUI();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureLoginUI();

    private static void EnsureLoginUI()
    {
        if (CoopLaunch.IsServer) return;
        if (SceneManager.GetActiveScene().name != "Login") return;
        if (FindAnyObjectByType<LoginScreenUI>() != null) return;

        GameObject loginObject = new GameObject("LoginScreenUI");
        loginObject.AddComponent<LoginScreenUI>();
    }

    private void Awake()
    {
        session = GameSession.GetOrCreate();
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        BuildUI();
        SetBusy(false, "");
        RefreshProfile();
    }

    private void Start()
    {
        if (OnlineReady) RefreshLeaderboard();
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
        else if (GameAuthClient.Configured && SteamClient.Instance != null && SteamClient.Instance.LoggedOn)
            BeginSteamLogin(false);
#endif
    }

    private void Update()
    {
        float width = Mathf.Min(540f, ((RectTransform)loginCanvas.transform).rect.width - 48f);
        contentRect.sizeDelta = new Vector2(Mathf.Max(240f, width), contentRect.sizeDelta.y);
        RefreshProfile();
        if (OnlineReady)
            personalBest.text = $"{session.AuthClient.CurrentUser.displayName}   BEST {session.ScoreClient.BestScore:N0}   {session.ScoreClient.SaveStatus}";
        else
            personalBest.text = "";
        personalBest.gameObject.SetActive(OnlineReady);
        personalSkills.gameObject.SetActive(OnlineReady);
        if (OnlineReady)
        {
            personalSkills.text = "BEST BUILD: " + ScoreSkillRecord.Format(session.ScoreClient.BestSkills);
            FitSkillText(personalSkills);
        }
        foreach (Text record in skillRecords)
            if (record.gameObject.activeSelf) FitSkillText(record);
    }

    private void OnEnable()
    {
        session.AuthClient.SignedIn += HandleSignedIn;
        session.AuthClient.SignInFailed += HandleFailed;
        session.PlayerDataClient.DataLoaded += HandlePlayerDataLoaded;
        session.PlayerDataClient.RequestFailed += HandleFailed;
        session.ScoreClient.LeaderboardLoaded += HandleLeaderboardLoaded;
        session.ScoreClient.LeaderboardFailed += HandleLeaderboardFailed;
        session.ScoreClient.ScoreSaved += RefreshLeaderboard;
    }

    private void OnDisable()
    {
        GameSettings.Save();
        if (session == null) return;

        if (enteringGame) CancelSignIn();
        session.AuthClient.SignedIn -= HandleSignedIn;
        session.AuthClient.SignInFailed -= HandleFailed;
        session.PlayerDataClient.DataLoaded -= HandlePlayerDataLoaded;
        session.PlayerDataClient.RequestFailed -= HandleFailed;
        session.ScoreClient.LeaderboardLoaded -= HandleLeaderboardLoaded;
        session.ScoreClient.LeaderboardFailed -= HandleLeaderboardFailed;
        session.ScoreClient.ScoreSaved -= RefreshLeaderboard;
    }

    private void BuildUI()
    {
        GameUIInput.EnsureEventSystem(transform);

        Canvas canvas = CreateCanvas();
        loginCanvas = canvas;
        Image background = CreateImage("Background", canvas.transform, new Color(0.05f, 0.07f, 0.09f, 1f));
        Stretch(background.rectTransform);

        Image accent = CreateImage("Accent", canvas.transform, new Color(0.14f, 0.58f, 0.64f, 0.18f));
        RectTransform accentRect = accent.rectTransform;
        accentRect.anchorMin = new Vector2(0f, 0f);
        accentRect.anchorMax = new Vector2(1f, 1f);
        accentRect.offsetMin = new Vector2(0f, 0f);
        accentRect.offsetMax = new Vector2(0f, 0f);

        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
        viewport.transform.SetParent(canvas.transform, false);
        Inset(viewport.GetComponent<RectTransform>(), 16f, 16f);
        viewport.GetComponent<Mask>().showMaskGraphic = false;

        GameObject panelObject = new GameObject("LoginContent", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panelObject.transform.SetParent(viewport.transform, false);
        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 1f);
        panelRect.anchorMax = new Vector2(0.5f, 1f);
        panelRect.pivot = new Vector2(0.5f, 1f);
        panelRect.sizeDelta = new Vector2(540f, 0f);
        contentRect = panelRect;
        ScrollRect scroll = viewport.GetComponent<ScrollRect>();
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = panelRect;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 35f;

        VerticalLayoutGroup layout = panelObject.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(28, 28, 24, 26);
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panelObject.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        CreateText("Title", panelObject.transform, "TPS PROJECT", 32, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.92f, 0.96f, 1f, 1f), 42f);
        BuildProfile(panelObject.transform);
        var modeButton = CreateButton(panelObject.transform, "RunMode", "", null);
        var modeLabel = modeButton.GetComponentInChildren<Text>();
        void RefreshMode() => modeLabel.text = "MODE     <   " + RunSelection.Selected.ToString().ToUpperInvariant() + "   >";
        modeButton.onClick.AddListener(() =>
        {
            RunSelection.Selected = (RunMode)(((int)RunSelection.Selected + 1) % 3);
            RefreshMode();
        });
        RefreshMode();
        modeButton.image.color = new Color(0.12f, 0.26f, 0.32f);
        soloButton = CreateButton(panelObject.transform, "SoloButton", "SOLO", () => SceneManager.LoadScene(mainSceneName));
        coopButton = CreateButton(panelObject.transform, "CoopButton", "MULTIPLAYER (2 PLAYERS)", () =>
        {
            if (OnlineReady || CoopLaunch.ShowDirectMode) CoopSessionController.Open();
            else BeginSteamLogin(true);
        });
        statusText = CreateText("SteamStatus", panelObject.transform, "", 15, FontStyle.Normal,
            TextAnchor.MiddleLeft, new Color(1f, 0.8f, 0.35f), 46f);
        cancelButton = CreateButton(panelObject.transform, "CancelSignIn", "CANCEL", CancelSignIn);
        CreateButton(panelObject.transform, "SettingsButton", "SETTINGS", ToggleSettings).image.color = new Color(0.16f, 0.21f, 0.26f);
        BuildSettings(panelObject.transform);
        personalBest = CreateText("PersonalBest", panelObject.transform, "", 14, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(1f, 0.8f, 0.35f), 36f);
        personalSkills = CreateText("PersonalSkills", panelObject.transform, "", 13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.68f, 0.85f, 0.8f), 24f);

        CreateSeparator(panelObject.transform);
        CreateText("RankingTitle", panelObject.transform, "TOP 10", 24, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(1f, 0.8f, 0.35f), 34f);
        leaderboardStatus = CreateText("RankingStatus", panelObject.transform, "Online leaderboard", 14, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white, 24f);
        for (int i = 0; i < 10; i++)
        {
            GameObject row = new GameObject("RankRow" + i, typeof(RectTransform));
            row.transform.SetParent(panelObject.transform, false);
            SetLayoutHeight(row, 28f);
            ranks[i] = CreateRowCell(row.transform, "Rank", 0f, 0.12f, TextAnchor.MiddleLeft);
            names[i] = CreateRowCell(row.transform, "Name", 0.12f, 0.75f, TextAnchor.MiddleLeft);
            scores[i] = CreateRowCell(row.transform, "Score", 0.75f, 1f, TextAnchor.MiddleRight);
            skillRecords[i] = CreateText("RankSkills" + i, panelObject.transform, "", 13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.68f, 0.78f, 0.8f), 24f);
            row.SetActive(false);
            skillRecords[i].gameObject.SetActive(false);
        }
        refreshButton = CreateButton(panelObject.transform, "RefreshRanking", "REFRESH RANKING", RefreshLeaderboard);
    }

    private void BuildProfile(Transform parent)
    {
        var card = CreateImage("Profile", parent, new Color(0.09f, 0.14f, 0.18f));
        SetLayoutHeight(card.gameObject, 96f);
        var icon = CreateImage("ProfileIcon", card.transform, new Color(0.11f, 0.33f, 0.37f));
        icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        icon.rectTransform.anchoredPosition = new Vector2(48f, 0f);
        icon.rectTransform.sizeDelta = new Vector2(64f, 64f);
        profileBadge = CreateText("Initial", icon.transform, "G", 28, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, 64f);
        Stretch(profileBadge.rectTransform);
        profileAvatar = new GameObject("ProfileAvatar", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        profileAvatar.transform.SetParent(icon.transform, false);
        Stretch(profileAvatar.rectTransform);
        profileAvatar.raycastTarget = false;
        profileSource = CreateText("ProfileSource", card.transform, "", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            new Color(0.4f, 0.88f, 0.8f), 22f);
        profileName = CombatHUDStyle.Text("ProfileName", card.transform, Vector2.zero, Vector2.zero, 24f);
        profileName.alignment = TextAlignmentOptions.MidlineLeft;
        profileName.richText = false;
        profileName.parseCtrlCharacters = false;
        profileName.overflowMode = TextOverflowModes.Ellipsis;
        profileHint = CreateText("ProfileHint", card.transform, "", 14, FontStyle.Normal, TextAnchor.MiddleLeft,
            new Color(0.73f, 0.8f, 0.86f), 22f);
        PlaceLine(profileSource.rectTransform, 27f, 20f);
        PlaceLine(profileName.rectTransform, 1f, 42f);
        PlaceLine(profileHint.rectTransform, -26f, 24f);

        void PlaceLine(RectTransform line, float y, float height)
        {
            line.anchorMin = new Vector2(0f, 0.5f);
            line.anchorMax = new Vector2(1f, 0.5f);
            line.offsetMin = new Vector2(96f, y - height / 2);
            line.offsetMax = new Vector2(-12f, y + height / 2);
        }

        retrySteamButton = CreateButton(parent, "RetrySteam", "RETRY STEAM", RetrySteam);
        retrySteamButton.image.color = new Color(0.16f, 0.25f, 0.3f);
    }

    private void RefreshProfile()
    {
        bool online = OnlineReady;
        bool steam = false, canRetry = false;
        string nickname = online ? session.AuthClient.CurrentUser.displayName : "Guest";
        Texture avatar = null;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
        var client = SteamClient.Instance;
        if (client != null)
        {
            steam = client.LoggedOn;
            canRetry = !steam && !client.DisabledByUser;
            if (steam)
            {
                nickname = client.DisplayName;
                avatar = client.Avatar;
            }
        }
#endif
        profileName.text = nickname;
        profileAvatar.texture = avatar;
        profileAvatar.gameObject.SetActive(avatar != null);
        profileBadge.text = online ? "P" : steam ? "S" : "G";
        profileSource.text = online ? "STEAM  /  ONLINE" : steam ? "STEAM  /  LOCAL PROFILE" : "OFFLINE GUEST";
        profileHint.text = online ? "Online saves enabled" : steam ? "Solo only. Scores are not saved." :
            canRetry ? "Sign in to Steam and retry, or play offline." : "Steam unavailable. Solo scores are not saved.";
        retrySteamButton.gameObject.SetActive(canRetry && !enteringGame);
    }

    private void RetrySteam()
    {
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
        SteamClient.Instance?.Retry();
        RefreshProfile();
        if (SteamClient.Instance != null && SteamClient.Instance.LoggedOn)
        {
            SetBusy(false, "");
            if (GameAuthClient.Configured) BeginSteamLogin(false);
        }
        else SetBusy(false, "Steam is unavailable. Start Steam and sign in, then retry.");
#endif
    }

    private void ToggleSettings()
    {
        bool show = !settingsPanel.activeSelf;
        settingsPanel.SetActive(show);
        if (!show) GameSettings.Save();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) GameSettings.Save();
    }

    private void OnApplicationQuit() => GameSettings.Save();

    private void BuildSettings(Transform parent)
    {
        settingsPanel = new GameObject("SettingsPanel", typeof(RectTransform), typeof(Image),
            typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        settingsPanel.transform.SetParent(parent, false);
        settingsPanel.GetComponent<Image>().color = new Color(0.09f, 0.13f, 0.17f, 1f);
        VerticalLayoutGroup layout = settingsPanel.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 12, 12);
        layout.spacing = 6f;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        settingsPanel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Text sensitivity = CreateText("SensitivityLabel", settingsPanel.transform,
            $"MOUSE SENSITIVITY   {GameSettings.MouseSensitivity:0.00}x", 15, FontStyle.Bold,
            TextAnchor.MiddleLeft, Color.white, 28f);
        CreateSettingsSlider("MouseSensitivity", GameSettings.MinSensitivity, GameSettings.MaxSensitivity,
            GameSettings.MouseSensitivity, value =>
            {
                GameSettings.SetMouseSensitivity(value);
                sensitivity.text = $"MOUSE SENSITIVITY   {GameSettings.MouseSensitivity:0.00}x";
            });
        Text volume = CreateText("VolumeLabel", settingsPanel.transform,
            $"MASTER VOLUME   {GameSettings.MasterVolume * 100f:0}%", 15, FontStyle.Bold,
            TextAnchor.MiddleLeft, Color.white, 28f);
        CreateSettingsSlider("MasterVolume", 0f, 1f, GameSettings.MasterVolume, value =>
        {
            GameSettings.SetMasterVolume(value);
            volume.text = $"MASTER VOLUME   {GameSettings.MasterVolume * 100f:0}%";
        });
        CreateText("SettingsHint", settingsPanel.transform, "Applies immediately. Saved when closed.", 12,
            FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.68f, 0.76f, 0.82f), 22f);
        CreateButton(settingsPanel.transform, "CloseSettings", "DONE", ToggleSettings);
        settingsPanel.SetActive(false);
    }

    private void CreateSettingsSlider(string objectName, float min, float max, float value,
        UnityEngine.Events.UnityAction<float> changed)
    {
        GameObject root = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Slider));
        root.transform.SetParent(settingsPanel.transform, false);
        SetLayoutHeight(root, 32f);
        root.GetComponent<Image>().color = new Color(0.13f, 0.19f, 0.24f);
        Slider slider = root.GetComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;

        Image track = CreateImage("Track", root.transform, new Color(0.25f, 0.33f, 0.39f));
        Inset(track.rectTransform, 12f, 12f);
        track.raycastTarget = false;
        Image fill = CreateImage("Fill", track.transform, new Color(0.12f, 0.7f, 0.76f));
        Stretch(fill.rectTransform);
        fill.raycastTarget = false;
        slider.fillRect = fill.rectTransform;

        GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(root.transform, false);
        Inset(handleArea.GetComponent<RectTransform>(), 12f, 0f);
        Image handle = CreateImage("Handle", handleArea.transform, Color.white);
        handle.rectTransform.sizeDelta = new Vector2(18f, 28f);
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.SetValueWithoutNotify(value);
        slider.onValueChanged.AddListener(changed);
    }

    private Text CreateRowCell(Transform parent, string name, float left, float right, TextAnchor alignment)
    {
        Text text = CreateText(name, parent, "", 16, FontStyle.Normal, alignment, Color.white, 28f);
        text.rectTransform.anchorMin = new Vector2(left, 0f);
        text.rectTransform.anchorMax = new Vector2(right, 1f);
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 11;
        text.resizeTextMaxSize = 16;
        return text;
    }

    private void RefreshLeaderboard()
    {
        if (!GameAuthClient.Configured)
        {
            leaderboardStatus.text = "Steam online services are not configured yet.";
            return;
        }
        if (session.ScoreClient.IsLoadingLeaderboard)
        {
            refreshAfterLoad = true;
            return;
        }
        refreshAfterLoad = false;
        leaderboardStatus.text = "Loading...";
        refreshButton.interactable = false;
        session.ScoreClient.LoadLeaderboard();
    }

    private void HandleLeaderboardLoaded(ScoreClient.LeaderboardEntry[] entries)
    {
        leaderboardStatus.text = entries.Length == 0 ? "No scores yet" : "Highest scores";
        refreshButton.interactable = true;
        for (int i = 0; i < ranks.Length; i++)
        {
            bool present = i < entries.Length;
            ranks[i].text = present ? entries[i].rank.ToString("00") : "";
            names[i].text = present ? entries[i].displayName : "";
            scores[i].text = present ? entries[i].bestScore.ToString("N0") : "";
            ranks[i].transform.parent.gameObject.SetActive(present);
            skillRecords[i].gameObject.SetActive(present);
            skillRecords[i].text = present ? ScoreSkillRecord.Format(entries[i].bestSkills) : "";
        }
        if (refreshAfterLoad) RefreshLeaderboard();
    }

    private void FitSkillText(Text label)
    {
        float height = Mathf.Max(22f, label.preferredHeight + 6f);
        if (!Mathf.Approximately(label.rectTransform.sizeDelta.y, height)) SetLayoutHeight(label.gameObject, height);
    }

    private void HandleLeaderboardFailed(string error)
    {
        leaderboardStatus.text = error;
        refreshButton.interactable = true;
        if (refreshAfterLoad) RefreshLeaderboard();
    }

    private Canvas CreateCanvas()
    {
        GameObject canvasObject = new GameObject("LoginCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 1000f);
        scaler.matchWidthOrHeight = 0.5f;

        return canvas;
    }

    private InputField CreateInput(Transform parent, string objectName, string placeholder, bool password, string value)
    {
        GameObject inputObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        inputObject.transform.SetParent(parent, false);
        SetLayoutHeight(inputObject, 44f);

        Image image = inputObject.GetComponent<Image>();
        image.color = new Color(0.16f, 0.18f, 0.22f, 1f);

        InputField input = inputObject.GetComponent<InputField>();
        input.text = value;
        input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;

        Text text = CreateText("Text", inputObject.transform, "", 16, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white, 44f);
        Text placeholderText = CreateText("Placeholder", inputObject.transform, placeholder, 16, FontStyle.Italic, TextAnchor.MiddleLeft, new Color(0.55f, 0.6f, 0.65f, 1f), 44f);
        Inset(text.rectTransform, 14f, 8f);
        Inset(placeholderText.rectTransform, 14f, 8f);

        input.textComponent = text;
        // Initialize visibility before the first layout rebuild (Unity 6.6 UGUI).
        placeholderText.enabled = string.IsNullOrEmpty(value);
        input.placeholder = placeholderText;
        return input;
    }

    private Button CreateButton(Transform parent, string objectName, string label, UnityEngine.Events.UnityAction onClick)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        SetLayoutHeight(buttonObject, 46f);

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.1f, 0.55f, 0.62f, 1f);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        if (onClick != null) button.onClick.AddListener(onClick);

        Text buttonLabel = CreateText("Label", buttonObject.transform, label, 15, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, 46f);
        Stretch(buttonLabel.rectTransform);
        return button;
    }

    private Text CreateText(string objectName, Transform parent, string text, int fontSize, FontStyle style, TextAnchor alignment, Color color, float height)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        SetLayoutHeight(textObject, height);

        Text label = textObject.GetComponent<Text>();
        label.text = text;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.supportRichText = false;
        label.raycastTarget = false;
        label.fontSize = fontSize;
        label.fontStyle = style;
        label.alignment = alignment;
        label.color = color;

        return label;
    }

    private Image CreateImage(string objectName, Transform parent, Color color)
    {
        GameObject imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private void CreateSeparator(Transform parent)
    {
        Image separator = CreateImage("Separator", parent, new Color(1f, 1f, 1f, 0.12f));
        SetLayoutHeight(separator.gameObject, 1f);
    }

    private void BeginSteamLogin(bool multiplayer)
    {
        if (enteringGame) return;
        openMultiplayer = multiplayer;
        SetBusy(true, "Verifying Steam account...");
        session.AuthClient.LoginWithSteam();
    }

    private void HandleSignedIn(GameAuthClient.AuthUser user)
    {
        if (!enteringGame) return;
        SetBusy(true, "Loading Steam player data...");
        session.PlayerDataClient.LoadPlayerData();
    }

    private void HandlePlayerDataLoaded(PlayerDataClient.PlayerData data)
    {
        if (!enteringGame) return;
        if (!OnlineReady) { HandleFailed("Account mismatch"); return; }
        SetBusy(false, "");
        RefreshLeaderboard();
        if (openMultiplayer) CoopSessionController.Open();
    }

    private void CancelSignIn()
    {
        session.AuthClient.CancelLogin();
        session.PlayerDataClient.CancelLoad();
        session.AuthClient.ClearSession();
        SetBusy(false, "");
    }

    private void HandleFailed(string error)
    {
        session.PlayerDataClient.CancelLoad();
        session.AuthClient.ClearSession();
        SetBusy(false, error.StartsWith("Steam") || error.StartsWith("Sign in to Steam")
            ? error : "Steam player data unavailable. Please retry.");
    }

    private void SetBusy(bool busy, string message)
    {
        enteringGame = busy;
        soloButton.interactable = coopButton.interactable = !busy;
        cancelButton.gameObject.SetActive(busy);
        statusText.text = message;
        statusText.gameObject.SetActive(message.Length > 0);
    }

    private void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void Inset(RectTransform rect, float horizontal, float vertical)
    {
        Stretch(rect);
        rect.offsetMin = new Vector2(horizontal, vertical);
        rect.offsetMax = new Vector2(-horizontal, -vertical);
    }

    private void SetLayoutHeight(GameObject gameObject, float height)
    {
        LayoutElement element = gameObject.GetComponent<LayoutElement>();
        if (element == null)
            element = gameObject.AddComponent<LayoutElement>();

        element.preferredHeight = height;
        element.minHeight = height;
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
    }
}
