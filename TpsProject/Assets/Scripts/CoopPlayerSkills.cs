using Unity.Netcode;
using UnityEngine;

public class CoopPlayerSkills : NetworkBehaviour
{
    public readonly NetworkVariable<CoopSkillState> State = new(default, NetworkVariableReadPermission.Owner);
    public readonly NetworkVariable<CoopSkillOffer> Offer = new(default, NetworkVariableReadPermission.Owner);
    public readonly NetworkVariable<bool> Selected = new(true);
    private CoopPlayer player;
    private SkillSelectionUI selectionUI;
    private int pendingAmmo;
    public int Level(PlayerSkill skill) => State.Value.Level(skill);
    public bool Piercing => Level(PlayerSkill.PiercingRounds) > 0;
    public float HitHealing => Level(PlayerSkill.LifeSteal) == 0 ? 0 : 0.5f + 0.5f * Level(PlayerSkill.LifeSteal);
    public int ConsumeAmmoBonus() { int value = pendingAmmo; pendingAmmo = 0; return value; }
    private void Awake() => player = GetComponent<CoopPlayer>();

    public void BeginSelection(int round)
    {
        if (!IsServer) return;
        var choices = State.Value.RollOffers();
        Offer.Value = new CoopSkillOffer { Round = round, First = (int)choices[0], Second = (int)choices[1], Third = (int)choices[2] };
        Selected.Value = false;
        player.CancelCombatForReward();
    }
    public void RequestChoice(int index) { if (IsSpawned && IsOwner) ChooseRpc(Offer.Value.Round, index); }

    [Rpc(SendTo.Server, RequireOwnership = true)]
    private void ChooseRpc(int round, int index)
    {
        var match = CoopMatchController.Instance;
        if (match == null || NetworkManager.ServerTime.Time >= match.SelectionDeadline.Value) return;
        TryChoose(round, index);
    }
    public bool TryChoose(int round, int index)
    {
        var match = CoopMatchController.Instance;
        if (!IsServer || !IsSpawned || match == null || match.Phase.Value != CoopMatchPhase.SkillSelection ||
            round != match.Wave.Value || round != Offer.Value.Round || Selected.Value || index < 0 || index > 2) return false;
        var skill = Offer.Value.Choices[index];
        var state = State.Value;
        if (!state.Acquire(skill)) return false;
        State.Value = state;
        Selected.Value = true;
        switch (skill)
        {
            case PlayerSkill.Toughness: player.IncreaseMaxHealth(20); break;
            case PlayerSkill.Vitality: player.IncreaseMaxHealth(5); break;
            case PlayerSkill.FirstAid: player.Heal(40); break;
            case PlayerSkill.Supply: pendingAmmo += 15; break;
        }
        return true;
    }
    private void Update()
    {
        if (!IsSpawned || !IsOwner) return;
        var match = CoopMatchController.Instance;
        bool choosing = match != null && match.Phase.Value == CoopMatchPhase.SkillSelection && !Selected.Value &&
            Offer.Value.Round == match.Wave.Value && (player.View == null || !player.View.MenuOpen);
        if (choosing)
        {
            if (selectionUI == null) selectionUI = new GameObject("CoopSkillSelection", typeof(RectTransform)).AddComponent<SkillSelectionUI>();
            if (!selectionUI.IsOpen) selectionUI.ShowCoop(this);
        }
        else if (selectionUI != null && selectionUI.IsOpen) selectionUI.Cancel();
    }
    public override void OnNetworkDespawn()
    {
        if (selectionUI != null) Destroy(selectionUI.gameObject);
    }
}
