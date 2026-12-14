using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class SkillSelectionUI : MonoBehaviour
{
    private sealed class Card
    {
        public RectTransform Rect;
        public Button Button;
        public RectTransform Stripe;
        public SkillIcon Icon;
        public Text Category, Title, Description, Level, Action;
    }

    private Canvas canvas;
    private RectTransform surface, content;
    private Text heading, stageLabel, activeLabel;
    private Button reroll;
    private Text rerollLabel;
    private int stage;
    private CoopSkillOffer displayedOffer;
    private bool awaitingReroll;
    private readonly Card[] cards = new Card[3];
    private PlayerSkill[] offers;
    private PlayerSkills skills;
    private CoopPlayerSkills coopSkills;
    private bool coopMode;
    private PlayerHealth health;
    private ThirdPersonInput input;
    private ThirdPersonCamera cameraController;
    private Action completed;
    private float previousTimeScale, openedAt;
    private CursorLockMode previousCursor;
    private bool previousCursorVisible, previousCameraEnabled;
    private Vector2 lastSize;
    public bool IsOpen { get; private set; }
    public IReadOnlyList<PlayerSkill> Offers => offers;
    public void SetRecordCovered(bool covered) { if (canvas != null) canvas.enabled = !covered; }

    public bool Show(PlayerSkills owner, int completedStage, Action onSelected)
    {
        if (IsOpen || owner == null || Time.timeScale <= 0f) return false;
        health = owner.GetComponent<PlayerHealth>();
        if (health != null && health.IsDead) return false;
        skills = owner;
        coopSkills = null;
        coopMode = false;
        input = owner.GetComponent<ThirdPersonInput>();
        if (canvas == null) Build();
        canvas.sortingOrder = 90;
        GameUIInput.EnsureEventSystem(transform);
        stage = completedStage;
        offers = owner.OffersForStage(stage);
        completed = onSelected;
        previousTimeScale = Time.timeScale;
        previousCursor = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        cameraController = owner.GetComponent<ThirdPersonShooter>()?.ShooterCamera?.GetComponentInParent<ThirdPersonCamera>();
        if (cameraController == null) cameraController = FindFirstObjectByType<ThirdPersonCamera>();
        previousCameraEnabled = cameraController != null && cameraController.enabled;
        if (cameraController != null) cameraController.enabled = false;
        owner.GetComponent<PlayerMelee>()?.CancelAttack();
        owner.GetComponent<ThirdPersonShooter>()?.CancelReload();
        input?.SuppressCombatInput();
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        IsOpen = true;
        if (health != null) health.Died += HandleDeath;
        stageLabel.text = $"STAGE {completedStage:00} COMPLETE";
        ShowBuild(owner.SynergySummary);
        RenderOffers(owner.Level, owner.Rerolled);
        surface.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        Layout();
        EventSystem.current?.SetSelectedGameObject(cards[0].Button.gameObject);
        return true;
    }

    public bool ShowCoop(CoopPlayerSkills owner)
    {
        if (IsOpen || owner == null || !owner.IsOwner || owner.Selected.Value) return false;
        coopSkills = owner;
        coopMode = true;
        skills = null;
        if (canvas == null) Build();
        canvas.sortingOrder = 500;
        GameUIInput.EnsureEventSystem(transform);
        IsOpen = true;
        ShowBuild(owner.SynergySummary);
        RefreshCoopOffer();
        surface.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        Layout();
        EventSystem.current?.SetSelectedGameObject(cards[0].Button.gameObject);
        return true;
    }

    private void ShowBuild(string synergies)
    {
        activeLabel.text = "HOLD TAB  /  YOUR BUILD" + (synergies.Length == 0 ? "" : "\nACTIVE   " + synergies);
    }

    private void RefreshCoopOffer()
    {
        displayedOffer = coopSkills.Offer.Value;
        offers = displayedOffer.Choices;
        RenderOffers(coopSkills.Level, displayedOffer.Rerolled);
    }

    private void RenderOffers(Func<PlayerSkill, int> level, bool rerolled)
    {
        awaitingReroll = false;
        openedAt = Time.unscaledTime;
        reroll.interactable = !rerolled;
        rerollLabel.text = rerolled ? "REROLL  0/1" : "REROLL  1/1";
        for (int i = 0; i < cards.Length; i++)
        {
            PlayerSkill skill = offers[i];
            Card card = cards[i];
            Color accent = PlayerSkills.Accent(skill);
            card.Icon.Skill = skill;
            card.Icon.color = accent;
            card.Icon.SetVerticesDirty();
            string preview = SkillGrowth.Preview(skill, level);
            int tier = preview.Length > 0 ? 3 : PlayerSkills.IsWeaponUnlock(skill) ? 2 :
                PlayerSkills.IsPermanentUpgrade(skill) ? level(skill) + 1 : 1;
            string rarity = tier == 3 ? "EPIC" : tier == 2 ? "RARE" : "COMMON";
            Color tierColor = tier == 3 ? new Color(0.86f, 0.63f, 1f) :
                tier == 2 ? new Color(0.38f, 0.8f, 1f) : new Color(0.71f, 0.8f, 0.82f);
            card.Category.text = rarity + "   /   " + PlayerSkills.Category(skill);
            card.Category.color = tierColor;
            card.Stripe.GetComponent<Image>().color = tierColor;
            card.Title.text = PlayerSkills.Title(skill);
            card.Description.text = PlayerSkills.Description(skill) + (preview.Length > 0 ? "\n" + preview : "");
            card.Level.text = PlayerSkills.IsWeaponUnlock(skill) ? "WEAPON UNLOCK" :
                PlayerSkills.IsPermanentUpgrade(skill) ? $"LV {level(skill)} > {level(skill) + 1}   /   MAX {PlayerSkills.MaxLevel(skill)}" : "BONUS REWARD";
            card.Action.text = PlayerSkills.IsWeaponUnlock(skill) ? "UNLOCK  >" : "ACQUIRE  >";
            card.Action.color = accent;
            card.Button.interactable = true;
        }
    }

    private bool CanInteract => IsOpen && !awaitingReroll && !CombatRecordUI.Held &&
        (CombatRecordUI.Instance == null || !CombatRecordUI.Instance.IsOpen) && Time.unscaledTime - openedAt >= 0.2f;

    public bool TryReroll()
    {
        if (!CanInteract || !reroll.interactable) return false;
        if (coopMode)
        {
            if (coopSkills == null || coopSkills.Selected.Value || !displayedOffer.Equals(coopSkills.Offer.Value)) return false;
            awaitingReroll = true;
            reroll.interactable = false;
            rerollLabel.text = "ROLLING...";
            coopSkills.RequestReroll();
        }
        else
        {
            if (skills == null || !skills.TryReroll(stage)) return false;
            offers = skills.OffersForStage(stage);
            RenderOffers(skills.Level, true);
        }
        EventSystem.current?.SetSelectedGameObject(cards[0].Button.gameObject);
        return true;
    }

    public bool TryChoose(int index)
    {
        if (!CanInteract || index < 0 || index >= offers.Length) return false;
        if (coopMode)
        {
            if (coopSkills == null || coopSkills.Selected.Value || !displayedOffer.Equals(coopSkills.Offer.Value)) return false;
            coopSkills.RequestChoice(index);
            return true;
        }
        if (skills == null) return false;
        if (!skills.Acquire(offers[index])) return false;
        foreach (Card card in cards) card.Button.interactable = false;
        Action continuation = completed;
        Close(true);
        continuation?.Invoke();
        return true;
    }

    public void Cancel() => Close(true);
    private void HandleDeath() => Close(false);

    private void Close(bool restore)
    {
        if (!IsOpen) return;
        IsOpen = false;
        completed = null;
        if (health != null) health.Died -= HandleDeath;
        surface.gameObject.SetActive(false);
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected != null && selected.transform.IsChildOf(transform)) EventSystem.current.SetSelectedGameObject(null);
        input?.SuppressCombatInput();
        if (!coopMode && restore && (health == null || !health.IsDead))
        {
            Time.timeScale = previousTimeScale;
            Cursor.lockState = previousCursor;
            Cursor.visible = previousCursorVisible;
            if (cameraController != null) cameraController.enabled = previousCameraEnabled;
        }
    }

    private void OnDisable() => Cancel();
    private void LateUpdate()
    {
        if (!IsOpen) return;
        SetRecordCovered(CombatRecordUI.Instance != null && CombatRecordUI.Instance.IsOpen);
        if (coopMode)
        {
            var match = CoopMatchController.Instance;
            if (coopSkills == null || !coopSkills.IsSpawned || match == null) { Cancel(); return; }
            int seconds = Mathf.CeilToInt((float)System.Math.Max(0, match.SelectionDeadline.Value - coopSkills.NetworkManager.ServerTime.Time));
            if (!displayedOffer.Equals(coopSkills.Offer.Value)) RefreshCoopOffer();
            stageLabel.text = $"WAVE {match.Wave.Value:00} CLEAR  /  {seconds}s  /  AUTO PICK 1";
        }
        else if (skills == null || !skills.isActiveAndEnabled) { Cancel(); return; }
        Vector2 size = ((RectTransform)canvas.transform).rect.size;
        if (size != lastSize) Layout();
    }

    private void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 1f;
        gameObject.AddComponent<GraphicRaycaster>();
        surface = Rect("SkillSelection", transform);
        Stretch(surface);
        Image shade = surface.gameObject.AddComponent<Image>();
        shade.color = new Color(0.025f, 0.03f, 0.035f, 0.96f);
        content = Rect("Content", surface);
        heading = Label("Title", content, "FIELD UPGRADES", 34, Color.white);
        stageLabel = Label("Stage", content, "", 16, new Color(0.55f, 0.85f, 0.7f));
        activeLabel = Label("ActiveUpgrades", content, "", 14, new Color(0.65f, 0.68f, 0.7f));
        for (int i = 0; i < cards.Length; i++)
        {
            int choice = i;
            Card card = cards[i] = new Card();
            card.Rect = Rect("Choice" + i, content);
            Image background = card.Rect.gameObject.AddComponent<Image>();
            background.color = Color.white;
            card.Button = card.Rect.gameObject.AddComponent<Button>();
            card.Button.targetGraphic = background;
            ColorBlock colors = card.Button.colors;
            colors.normalColor = new Color(0.10f, 0.115f, 0.125f);
            colors.highlightedColor = new Color(0.18f, 0.2f, 0.21f);
            colors.selectedColor = new Color(0.15f, 0.17f, 0.18f);
            colors.pressedColor = new Color(0.24f, 0.27f, 0.28f);
            colors.fadeDuration = 0.08f;
            card.Button.colors = colors;
            card.Button.onClick.AddListener(() => TryChoose(choice));
            card.Stripe = Rect("Accent", card.Rect);
            card.Stripe.gameObject.AddComponent<Image>().raycastTarget = false;
            card.Icon = Rect("Icon", card.Rect).gameObject.AddComponent<SkillIcon>();
            card.Icon.raycastTarget = false;
            card.Category = Label("Category", card.Rect, "", 14, Color.white);
            card.Title = Label("Name", card.Rect, "", 24, Color.white);
            card.Description = Label("Effect", card.Rect, "", 18, new Color(0.79f, 0.82f, 0.83f));
            card.Level = Label("Level", card.Rect, "", 14, new Color(0.62f, 0.66f, 0.68f));
            card.Action = Label("Acquire", card.Rect, "ACQUIRE  >", 16, Color.white);
        }
        RectTransform button = Rect("Reroll", content);
        var backgroundImage = button.gameObject.AddComponent<Image>();
        backgroundImage.color = new Color(0.17f, 0.31f, 0.35f);
        reroll = button.gameObject.AddComponent<Button>();
        reroll.targetGraphic = backgroundImage;
        reroll.onClick.AddListener(() => TryReroll());
        rerollLabel = Label("Remaining", button, "", 14, Color.white);
        rerollLabel.alignment = TextAnchor.MiddleCenter;
        Stretch(rerollLabel.rectTransform);
        surface.gameObject.SetActive(false);
    }

    private void Layout()
    {
        lastSize = ((RectTransform)canvas.transform).rect.size;
        float width = Mathf.Min(1080f, lastSize.x - 40f);
        bool narrow = width < 940f;
        if (narrow) width = Mathf.Min(width, 560f);
        float cardHeight = narrow ? 156f : 360f;
        float height = narrow ? 668f : 558f;
        Place(content, (lastSize.x - width) * 0.5f, (lastSize.y - height) * 0.5f, width, height);
        Place(stageLabel.rectTransform, 0f, 0f, width, 24f);
        heading.fontSize = narrow ? 24 : 34;
        heading.text = narrow ? "UPGRADES" : "FIELD UPGRADES";
        float buttonWidth = narrow ? 110f : 152f;
        Place(heading.rectTransform, 0f, 30f, width - buttonWidth - 4f, 42f);
        Place((RectTransform)reroll.transform, width - buttonWidth, 29f, buttonWidth, 40f);
        float cardWidth = narrow ? width : (width - 32f) / 3f;
        for (int i = 0; i < cards.Length; i++)
        {
            Card card = cards[i];
            Place(card.Rect, narrow ? 0f : i * (cardWidth + 16f), 94f + (narrow ? i * (cardHeight + 12f) : 0f), cardWidth, cardHeight);
            Place(card.Stripe, 0f, 0f, cardWidth, 3f);
            if (narrow)
            {
                Place(card.Icon.rectTransform, 14f, 16f, 36f, 36f);
                Place(card.Category.rectTransform, 62f, 12f, cardWidth - 76f, 18f);
                Place(card.Title.rectTransform, 62f, 31f, cardWidth - 76f, 26f);
                card.Title.fontSize = 19;
                card.Description.fontSize = 14;
                Place(card.Description.rectTransform, 16f, 66f, cardWidth - 32f, 56f);
                Place(card.Level.rectTransform, 16f, 124f, cardWidth - 110f, 20f);
                Place(card.Action.rectTransform, cardWidth - 96f, 123f, 84f, 22f);
                card.Action.fontSize = 14;
            }
            else
            {
                Place(card.Category.rectTransform, 24f, 22f, cardWidth - 48f, 22f);
                Place(card.Icon.rectTransform, 24f, 63f, 68f, 68f);
                Place(card.Title.rectTransform, 24f, 153f, cardWidth - 48f, 32f);
                card.Title.fontSize = 24;
                card.Description.fontSize = 16;
                Place(card.Description.rectTransform, 24f, 201f, cardWidth - 48f, 72f);
                Place(card.Level.rectTransform, 24f, 279f, cardWidth - 48f, 22f);
                Place(card.Action.rectTransform, 24f, 320f, cardWidth - 48f, 24f);
                card.Action.fontSize = 16;
            }
        }
        Place(activeLabel.rectTransform, 0f, narrow ? 604f : 480f, width, narrow ? 64f : 78f);
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static Text Label(string name, Transform parent, string value, int size, Color color)
    {
        Text text = Rect(name, parent).gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.UpperLeft;
        text.raycastTarget = false;
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
