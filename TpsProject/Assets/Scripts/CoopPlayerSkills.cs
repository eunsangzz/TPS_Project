using Unity.Netcode;
using UnityEngine;

public class CoopPlayerSkills : NetworkBehaviour
{
    public readonly NetworkVariable<CoopSkillState> State = new(default, NetworkVariableReadPermission.Owner);
    public readonly NetworkVariable<CoopSkillOffer> Offer = new(default, NetworkVariableReadPermission.Owner);
    public readonly NetworkVariable<bool> Selected = new(true);
    private readonly NetworkVariable<OverhealShield> shield = new(default, NetworkVariableReadPermission.Owner);
    private readonly NetworkVariable<PlayerBoosts> boosts = new(default, NetworkVariableReadPermission.Owner);
    private CoopPlayer player;
    private SkillSelectionUI selectionUI;
    private int pendingAmmo;
    public int Level(PlayerSkill skill) => State.Value.Level(skill);
    public bool Piercing => Level(PlayerSkill.PiercingRounds) > 0;
    public int RifleTargetLimit => SkillGrowth.RifleTargets(Piercing, State.Value.Rifle);
    public float MovementScale => IsSpawned ? boosts.Value.MovementScale(NetworkManager.ServerTime.Time) : 1f;
    public float HealingScale => IsSpawned ? boosts.Value.HealingScale(NetworkManager.ServerTime.Time) : 1f;
    public float HitHealing => SkillGrowth.HealPerHit(State.Value.LifeSteal) * HealingScale;
    public string SynergySummary => SkillGrowth.Summary(SkillGrowth.Synergies(Level));
    public float Shield => IsSpawned ? shield.Value.Remaining(NetworkManager.ServerTime.Time) : 0f;
    public int ConsumeAmmoBonus() { int value = pendingAmmo; pendingAmmo = 0; return value; }
    private void Awake() => player = GetComponent<CoopPlayer>();

    public void ClearEffects()
    {
        if (!IsServer) return;
        boosts.Value = default;
        shield.Value = default;
    }

    public void OnKill()
    {
        if (!IsServer || player.Health.Value <= 0f) return;
        var current = boosts.Value;
        current.OnKill(NetworkManager.ServerTime.Time, State.Value.Toughness > 0, State.Value.LifeSteal > 0);
        boosts.Value = current;
    }

    public void ApplyHitEffects(EnemyHealth enemy)
    {
        if (IsServer)
            EnemyTimedEffects.Apply(enemy, player, Piercing, State.Value.Rifle >= 2, State.Value.Rifle >= 3);
    }

    public void OnAttackHit()
    {
        if (!IsServer || player.Health.Value <= 0 || HitHealing <= 0f) return;
        float excess = HitHealing - (player.MaxHealth.Value - player.Health.Value);
        if (excess > 0f && State.Value.Toughness > 0)
        {
            var current = shield.Value;
            current.Add(excess, NetworkManager.ServerTime.Time);
            shield.Value = current;
        }
        player.Heal(HitHealing);
    }

    public float AbsorbDamage(float damage)
    {
        if (!IsServer || Shield <= 0f) return damage;
        var current = shield.Value;
        float remaining = current.Absorb(damage, NetworkManager.ServerTime.Time);
        shield.Value = current;
        return remaining;
    }

    public void BeginSelection(int round)
    {
        if (!IsServer) return;
        Offer.Value = new CoopSkillOffer(round, State.Value.RollOffers(), false);
        Selected.Value = false;
        player.CancelCombatForReward();
    }
    public void RequestChoice(int index)
    {
        if (IsSpawned && IsOwner) ChooseRpc(Offer.Value.Round, index, Offer.Value.Rerolled);
    }

    public void RequestReroll()
    {
        if (IsSpawned && IsOwner && !Selected.Value && !Offer.Value.Rerolled) RerollRpc(Offer.Value.Round);
    }

    private bool IsPending(int round)
    {
        var match = CoopMatchController.Instance;
        return IsServer && IsSpawned && match != null && match.Phase.Value == CoopMatchPhase.SkillSelection &&
            round == match.Wave.Value && round == Offer.Value.Round && !Selected.Value;
    }

    [Rpc(SendTo.Server, RequireOwnership = true)]
    private void RerollRpc(int round)
    {
        if (!IsPending(round) || Offer.Value.Rerolled ||
            NetworkManager.ServerTime.Time >= CoopMatchController.Instance.SelectionDeadline.Value) return;
        Offer.Value = new CoopSkillOffer(round, State.Value.RollOffers(Offer.Value.Choices), true);
    }

    [Rpc(SendTo.Server, RequireOwnership = true)]
    private void ChooseRpc(int round, int index, bool rerolled)
    {
        var match = CoopMatchController.Instance;
        if (match == null || NetworkManager.ServerTime.Time >= match.SelectionDeadline.Value || rerolled != Offer.Value.Rerolled) return;
        TryChoose(round, index);
    }
    public bool TryChoose(int round, int index)
    {
        if (!IsPending(round) || index < 0 || index > 2) return false;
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
