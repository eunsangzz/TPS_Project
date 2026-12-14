using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Read-only presentation: no score persistence, damage tracking, or gameplay pause.
public class CombatRecordUI : MonoBehaviour
{
    public static CombatRecordUI Instance { get; private set; }
    public static bool Held => Keyboard.current != null && Keyboard.current.tabKey.isPressed;
    public bool IsOpen => surface != null && surface.activeSelf;
    private MonoBehaviour owner;
    private Canvas canvas;
    private GameObject surface;
    private TextMeshProUGUI[] rows;
    private TextMeshProUGUI header;
    private TextMeshProUGUI skillsTitle;
    private const string SoloHeader = "<pos=3%>PLAYER<pos=49%>KILLS<pos=67%>DEATHS<pos=87%>ASSISTS";
    private const string CoopHeader = "<pos=3%>PLAYER<pos=28%>KILLS<pos=38%>DEATHS<pos=50%>ASSISTS<pos=62%>DOWNS<pos=74%>REVIVES<pos=86%>BOSS DMG";
    private TextMeshProUGUI empty;
    private readonly GameObject[] cards = new GameObject[16];
    private readonly SkillIcon[] icons = new SkillIcon[16];
    private readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[16];
    private bool focused = true;

    public static CombatRecordUI Ensure(MonoBehaviour localOwner)
    {
        if (Instance == null) Instance = new GameObject("CombatRecordUI").AddComponent<CombatRecordUI>();
        Instance.owner = localOwner;
        return Instance;
    }
    private void Awake()
    {
        Instance = this;
        canvas = CombatHUDStyle.CreateCanvas("CombatRecordCanvas", out var safe);
        canvas.sortingOrder = 10020;
        canvas.gameObject.AddComponent<GraphicRaycaster>();
        var panel = CombatHUDStyle.Image("RecordPanel", safe, Vector2.one * 0.5f, Vector2.zero, new Vector2(1560, 900), CombatHUDStyle.Panel);
        panel.raycastTarget = true;
        surface = panel.gameObject;
        Label(panel.transform, "MATCH RECORD", new Vector2(0, 390), new Vector2(1300, 65), 40);
        header = Label(panel.transform, SoloHeader, new Vector2(0, 315), new Vector2(1400, 50), 26);
        header.color = CombatHUDStyle.Muted;
        header.alignment = TextAlignmentOptions.MidlineLeft;
        rows = new TextMeshProUGUI[2];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = Label(panel.transform, "", new Vector2(0, 250 - i * 60), new Vector2(1400, 55), 29);
            rows[i].alignment = TextAlignmentOptions.MidlineLeft;
        }
        skillsTitle = Label(panel.transform, "MY SKILLS", new Vector2(0, 115), new Vector2(1300, 55), 30);
        skillsTitle.color = CombatHUDStyle.Accent;
        empty = Label(panel.transform, "NO SKILLS SELECTED", new Vector2(0, -40), new Vector2(1300, 70), 27);
        for (int i = 0; i < cards.Length; i++)
        {
            var card = CombatHUDStyle.Image("Skill" + i, panel.transform, Vector2.one * 0.5f,
                new Vector2(-555 + i % 4 * 370, 35 - i / 4 * 106), new Vector2(352, 94), new Color(0.08f, 0.12f, 0.15f, 0.98f));
            cards[i] = card.gameObject;
            icons[i] = CombatHUDStyle.Rect("Icon", card.transform, Vector2.one * 0.5f, new Vector2(-139, 0), new Vector2(48, 48)).gameObject.AddComponent<SkillIcon>();
            icons[i].raycastTarget = false;
            labels[i] = Label(card.transform, "", new Vector2(28, 0), new Vector2(266, 80), 21);
            labels[i].enableAutoSizing = true;
            labels[i].fontSizeMin = 17;
            labels[i].fontSizeMax = 21;
        }
        Label(panel.transform, "HOLD TAB TO VIEW  /  RELEASE TO CLOSE", new Vector2(0, -408), new Vector2(1400, 40), 22).color = CombatHUDStyle.Muted;
        surface.SetActive(false);
    }
    private static TextMeshProUGUI Label(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
    {
        var label = CombatHUDStyle.Text("Label", parent, position, size, fontSize);
        label.text = value;
        return label;
    }
    private void LateUpdate() => Refresh(Held);
    public void Refresh(bool held)
    {
        bool show = held && focused && owner != null && !MenuOrInputFocused();
        SetOpen(show);
        if (!show) return;
        ScoreSkillRecord[] skills;
        if (owner is CoopPlayer coop)
        {
            var match = CoopMatchController.Instance;
            if (match == null || !coop.IsSpawned) { SetOpen(false); return; }
            header.text = CoopHeader;
            string synergy = coop.Skills.SynergySummary;
            skillsTitle.text = string.IsNullOrEmpty(synergy) ? "MY SKILLS" : $"MY SKILLS     |     {synergy}";
            var players = match.Players.OrderBy(p => p.OwnerClientId).ToArray();
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].gameObject.SetActive(i < players.Length);
                if (i < players.Length)
                {
                    string name = players[i].OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? "HOST" : $"PLAYER {i + 1}";
                    SetRow(i, name + (players[i].IsOwner ? "  (YOU)" : ""), players[i].CombatStats, players[i].IsOwner);
                }
            }
            skills = coop.Skills.State.Value.Snapshot();
        }
        else
        {
            var solo = owner as SoloCombatStats;
            if (solo == null) { SetOpen(false); return; }
            header.text = SoloHeader;
            var playerSkills = solo.GetComponent<PlayerSkills>();
            string synergy = playerSkills?.SynergySummary;
            skillsTitle.text = string.IsNullOrEmpty(synergy) ? "MY SKILLS" : $"MY SKILLS     |     {synergy}";
            SetRow(0, "YOU", solo.CombatStats, true);
            rows[1].gameObject.SetActive(false);
            skills = playerSkills?.CreateScoreSnapshot() ?? Array.Empty<ScoreSkillRecord>();
        }
        empty.gameObject.SetActive(skills.Length == 0);
        for (int i = 0; i < cards.Length; i++)
        {
            bool present = i < skills.Length && Enum.TryParse(skills[i].id, out PlayerSkill _);
            cards[i].SetActive(present);
            if (!present) continue;
            var skill = (PlayerSkill)Enum.Parse(typeof(PlayerSkill), skills[i].id);
            icons[i].Skill = skill;
            icons[i].color = PlayerSkills.Accent(skill);
            icons[i].SetVerticesDirty();
            string level = PlayerSkills.IsWeaponUnlock(skill) ? "UNLOCKED" : PlayerSkills.IsPermanentUpgrade(skill) ? "LV " + skills[i].level : "x" + skills[i].level;
            labels[i].text = PlayerSkills.Title(skill) + "\n" + level;
        }
    }
    private void SetRow(int index, string name, CombatStatsSnapshot value, bool local)
    {
        rows[index].gameObject.SetActive(true);
        rows[index].text = owner is CoopPlayer
            ? $"<pos=3%>{name}<pos=28%>{value.Kills}<pos=38%>{value.Deaths}<pos=50%>{value.Assists}<pos=62%>{value.Downs}<pos=74%>{value.Revives}<pos=86%>{value.BossDamage:0}"
            : $"<pos=3%>{name}<pos=49%>{value.Kills}<pos=67%>{value.Deaths}<pos=87%>{value.Assists}";
        rows[index].color = local ? CombatHUDStyle.Accent : Color.white;
    }
    private bool MenuOrInputFocused()
    {
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected != null && (selected.GetComponent<InputField>() != null || selected.GetComponent<TMP_InputField>() != null)) return true;
        if (owner is CoopPlayer coop) return coop.View != null && coop.View.MenuOpen;
        var health = owner != null ? owner.GetComponent<PlayerHealth>() : null;
        bool selection = FindObjectsByType<SkillSelectionUI>(FindObjectsSortMode.None).Any(ui => ui.IsOpen);
        var camera = owner != null ? owner.GetComponent<ThirdPersonShooter>()?.ShooterCamera?.GetComponentInParent<ThirdPersonCamera>() : null;
        return health != null && !health.IsDead && !selection && (Time.timeScale <= 0 || (camera != null && camera.IsCursorMenuOpen));
    }
    private void SetOpen(bool value)
    {
        if (surface == null || surface.activeSelf == value) return;
        surface.SetActive(value);
        foreach (var choice in FindObjectsByType<SkillSelectionUI>(FindObjectsSortMode.None))
            if (choice.IsOpen) choice.SetRecordCovered(value);
    }
    private void OnApplicationFocus(bool value) { focused = value; if (!value) SetOpen(false); }
    private void OnDisable() => SetOpen(false);
    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        CombatHUDStyle.DestroyCanvas(canvas);
    }
}
