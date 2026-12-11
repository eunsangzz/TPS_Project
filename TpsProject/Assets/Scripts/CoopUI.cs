using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CoopUI : MonoBehaviour
{
    private void OnEnable() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += EnsureInput;
    private void OnDisable() => UnityEngine.SceneManagement.SceneManager.sceneLoaded -= EnsureInput;
    private void EnsureInput(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => GameUIInput.EnsureEventSystem(transform);
    private GameObject menu;
    private GameObject hud;
    private TextMeshProUGUI status;
    private TextMeshProUGUI code;
    private TextMeshProUGUI health;
    private TextMeshProUGUI wave;
    private TextMeshProUGUI crosshair;
    private TMP_InputField input;
    private Button create;
    private Button join;
    private Button start;
    private Button leave;
    private Button back;
    private Button hudLeave;
    private TMP_FontAsset font;
    private TMP_InputField address;
    private TMP_InputField port;
    private Button mode;
    private bool directMode;

    private void Awake()
    {
        font = Resources.Load<TMP_FontAsset>("CombatHUDFont");
        var canvasObject = new GameObject("CoopUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        canvasObject.GetComponent<Canvas>().sortingOrder = 300;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        GameUIInput.EnsureEventSystem(transform);
        menu = Panel("RoomMenu", canvasObject.transform, new Color(0.035f, 0.055f, 0.075f, 1));
        Label(menu.transform, "2 PLAYER CO-OP", 34, new Vector2(0, 285), new Vector2(780, 55));
        directMode = CoopLaunch.ShowDirectMode && GameSession.Instance?.AuthClient?.IsSignedIn != true;
        mode = Button(menu.transform, "MODE: RELAY", new Vector2(0, 220), () => directMode = !directMode);
        mode.gameObject.SetActive(CoopLaunch.ShowDirectMode);
        status = Label(menu.transform, "", 19, new Vector2(0, 155), new Vector2(850, 85));
        code = Label(menu.transform, "", 20, new Vector2(0, 70), new Vector2(850, 75));
        var inputRoot = new GameObject("InvitationCode", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
        inputRoot.transform.SetParent(menu.transform, false);
        Place(inputRoot.GetComponent<RectTransform>(), new Vector2(0, 10), new Vector2(380, 48));
        inputRoot.GetComponent<Image>().color = new Color(0.14f, 0.2f, 0.25f);
        input = inputRoot.GetComponent<TMP_InputField>();
        var text = Label(inputRoot.transform, "", 24, Vector2.zero, new Vector2(350, 45));
        input.textViewport = text.rectTransform;
        input.textComponent = text;
        input.characterLimit = 16;
        input.contentType = TMP_InputField.ContentType.Alphanumeric;
        input.placeholder = Label(inputRoot.transform, "INVITATION CODE", 19, Vector2.zero, new Vector2(350, 45));
        create = Button(menu.transform, "CREATE ROOM", new Vector2(-200, -65), () => CoopSessionController.Instance.CreateRoom());
        address = Field("Server IPv4", new Vector2(-110, 10), new Vector2(400, 48), "127.0.0.1", 15);
        port = Field("UDP port", new Vector2(230, 10), new Vector2(180, 48), "7777", 5);
        port.contentType = TMP_InputField.ContentType.IntegerNumber;
        join = Button(menu.transform, "JOIN", new Vector2(200, -65), () =>
        {
            if (directMode) CoopSessionController.Instance.JoinDirect(address.text, port.text);
            else CoopSessionController.Instance.JoinRoom(input.text);
        });
        start = Button(menu.transform, "START MATCH", new Vector2(-200, -130), () =>
        {
            if (directMode) CoopSessionController.Instance.ToggleReady();
            else CoopSessionController.Instance.StartMatch();
        });
        leave = Button(menu.transform, "LEAVE / CANCEL", new Vector2(200, -130), () => CoopSessionController.Instance.Leave());
        back = Button(menu.transform, "BACK TO LOGIN", new Vector2(0, -215), () => CoopSessionController.Instance.CloseMenu());
        hud = Panel("MatchHUD", canvasObject.transform, Color.clear);
        hud.GetComponent<Image>().raycastTarget = false;
        wave = Label(hud.transform, "", 23, new Vector2(0, 295), new Vector2(1050, 75));
        health = Label(hud.transform, "", 23, new Vector2(0, -290), new Vector2(1100, 70));
        crosshair = Label(hud.transform, "+", 26, Vector2.zero, new Vector2(45, 45));
        hudLeave = Button(hud.transform, "LEAVE MATCH", new Vector2(0, -210), () => CoopSessionController.Instance.Leave());
    }

    private void Update()
    {
        var session = CoopSessionController.Instance;
        var match = CoopMatchController.Instance;
        bool playing = match != null && match.IsSpawned;
        menu.SetActive(session.Visible && !playing);
        hud.SetActive(session.Visible && playing);
        if (!session.Visible) return;
        if (!playing)
        {
            if (session.Listening || session.Busy) directMode = session.Direct;
            bool idle = !session.Busy && !session.Listening;
            mode.interactable = idle;
            mode.GetComponentInChildren<TextMeshProUGUI>().text = directMode ? "MODE: DIRECT IP (SWITCH)" : "MODE: RELAY (SWITCH)";
            input.gameObject.SetActive(!directMode);
            address.gameObject.SetActive(directMode);
            port.gameObject.SetActive(directMode);
            create.gameObject.SetActive(!directMode);
            address.interactable = port.interactable = idle;
            if (directMode && session.Listening)
            {
                string[] endpoint = session.Endpoint.Split(':');
                if (endpoint.Length == 2) { address.SetTextWithoutNotify(endpoint[0]); port.SetTextWithoutNotify(endpoint[1]); }
            }
            status.text = session.Status;
            int count = session.Connected && session.Network.IsHost ? session.Network.ConnectedClients.Count : session.Connected ? 2 : 0;
            code.text = string.IsNullOrEmpty(session.Code) ? "" : $"CODE: {session.Code}    {count}/2";
            if (directMode) code.text = session.Connected ? $"{session.Endpoint}    {session.LobbyCount}/2\n{session.LobbyStatus}" : "SERVER IPv4 / UDP PORT";
            create.interactable = join.interactable = input.interactable = idle;
            start.GetComponentInChildren<TextMeshProUGUI>().text = directMode ? (session.LocalReady ? "CANCEL READY" : "READY") : "START MATCH";
            start.interactable = directMode ? session.Connected && !session.Busy && !session.Started : session.CanStart;
            leave.interactable = session.Busy || session.Listening;
            back.interactable = idle;
            return;
        }
        var player = CoopPlayer.Local;
        bool ended = match.Phase.Value == CoopMatchPhase.GameOver;
        string phase = ended ? match.Result.Value.ToString() : match.Phase.Value == CoopMatchPhase.Intermission ? "WAVE CLEAR - NEXT WAVE" : match.Phase.Value == CoopMatchPhase.Loading ? "WAITING FOR PLAYERS" : "";
        wave.text = $"WAVE {match.Wave.Value}    ENEMIES {match.Enemies.Value}    TEAM SCORE {match.Score.Value}\n{phase}";
        if (match.Phase.Value == CoopMatchPhase.SkillSelection)
        {
            int ready = 0;
            foreach (var member in match.Players) if (member.Skills.Selected.Value) ready++;
            int seconds = Mathf.CeilToInt((float)System.Math.Max(0, match.SelectionDeadline.Value - match.NetworkManager.ServerTime.Time));
            wave.text = $"WAVE {match.Wave.Value} CLEAR    UPGRADES {ready}/2    {seconds}s\n{(player != null && player.Skills.Selected.Value ? "SELECTED - WAITING FOR TEAMMATE" : "CHOOSE YOUR UPGRADE")}";
        }
        if (player != null)
        {
            float teammateHp = 0;
            float teammateMax = 100;
            foreach (var other in match.Players) if (other != player) { teammateHp = other.Health.Value; teammateMax = other.MaxHealth.Value; }
            health.text = player.Health.Value <= 0 ? "SPECTATING - REVIVE NEXT WAVE    TAB: RECORD" : $"HP {player.Health.Value:0}/{player.MaxHealth.Value:0}    AMMO {player.DisplayAmmo}/{player.Reserve.Value}    TEAMMATE {teammateHp:0}/{teammateMax:0}    {(player.Reloading.Value ? "RELOADING" : "ESC: MENU / TAB: RECORD")}";
            health.color = Time.unscaledTime - player.LastHitTime < 0.3f ? new Color(1, 0.25f, 0.2f) : Color.white;
        }
        crosshair.gameObject.SetActive(player != null && player.CanAct && Cursor.lockState == CursorLockMode.Locked);
        hudLeave.gameObject.SetActive(ended || (player != null && player.View != null && player.View.MenuOpen));
    }

    private TMP_InputField Field(string name, Vector2 position, Vector2 size, string value, int limit)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
        root.transform.SetParent(menu.transform, false);
        Place(root.GetComponent<RectTransform>(), position, size);
        root.GetComponent<Image>().color = new Color(0.14f, 0.2f, 0.25f);
        var field = root.GetComponent<TMP_InputField>();
        var text = Label(root.transform, "", 24, Vector2.zero, size - new Vector2(20, 0));
        field.textViewport = text.rectTransform;
        field.textComponent = text;
        field.characterLimit = limit;
        field.text = value;
        return field;
    }

    private GameObject Panel(string name, Transform parent, Color color)
    {
        var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);
        var rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = color;
        return panel;
    }

    private TextMeshProUGUI Label(Transform parent, string value, int size, Vector2 position, Vector2 dimensions)
    {
        var root = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        root.transform.SetParent(parent, false);
        Place(root.GetComponent<RectTransform>(), position, dimensions);
        var text = root.GetComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = value; text.fontSize = size; text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white; text.raycastTarget = false;
        return text;
    }

    private Button Button(Transform parent, string label, Vector2 position, UnityEngine.Events.UnityAction action)
    {
        var root = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        root.transform.SetParent(parent, false);
        Place(root.GetComponent<RectTransform>(), position, new Vector2(360, 50));
        var image = root.GetComponent<Image>(); image.color = new Color(0.08f, 0.4f, 0.47f);
        var button = root.GetComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
        Label(root.transform, label, 20, Vector2.zero, new Vector2(345, 45));
        return button;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    { rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f); rect.anchoredPosition = position; rect.sizeDelta = size; }
}
