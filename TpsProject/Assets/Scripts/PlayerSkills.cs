using System.Collections.Generic;
using UnityEngine;

public enum PlayerSkill
{
    PowerRounds, PiercingRounds, HeavyStrike, WideSwing, AmmoRecovery, Toughness,
    FirstAid, Vitality, Supply, RifleUnlock, ShotgunUnlock, SniperUnlock,
    LifeSteal, RifleUpgrade, ShotgunUpgrade, SniperUpgrade
}

[DisallowMultipleComponent]
public class PlayerSkills : MonoBehaviour
{
    [Header("Reward Odds")]
    [SerializeField, Min(1f)] private float weaponUpgradeOfferWeight = 1.5f;

    private readonly int[] levels = new int[(int)PlayerSkill.SniperUpgrade + 1];
    private readonly int[] bonusSelections = new int[3];
    private bool rifleUnlocked;
    private bool shotgunUnlocked;
    private bool sniperUnlocked;
    public string RunId { get; } = System.Guid.NewGuid().ToString("N");
    public int SelectionCount { get; private set; }
    private int nextStageAmmo;
    private OverhealShield shield;
    private PlayerBoosts boosts;
    public float Shield => shield.Remaining(Time.timeAsDouble);
    public float MovementScale => boosts.MovementScale(Time.timeAsDouble);
    public float HealingScale => boosts.HealingScale(Time.timeAsDouble);
    public SkillSynergy Synergies { get; private set; }
    public string SynergySummary { get; private set; } = string.Empty;
    public float LifeStealHealing => SkillGrowth.HealPerHit(Level(PlayerSkill.LifeSteal)) * HealingScale;
    public float MeleeDamageMultiplier => 1f + 0.25f * Level(PlayerSkill.HeavyStrike);
    public float MeleeReachMultiplier => 1f + 0.2f * Level(PlayerSkill.WideSwing);
    public bool HasPiercing => Level(PlayerSkill.PiercingRounds) > 0;
    public int RifleTargetLimit => SkillGrowth.RifleTargets(HasPiercing, Level(PlayerSkill.RifleUpgrade));
    public bool HasShockwave => (Synergies & SkillSynergy.Shockwave) != 0;
    public int AmmoPerMeleeKill => 3 * Level(PlayerSkill.AmmoRecovery);

    public int Level(PlayerSkill skill) => skill switch
    {
        PlayerSkill.RifleUnlock => rifleUnlocked ? 1 : 0,
        PlayerSkill.ShotgunUnlock => shotgunUnlocked ? 1 : 0,
        PlayerSkill.SniperUnlock => sniperUnlocked ? 1 : 0,
        _ => (int)skill >= 0 && (int)skill < levels.Length ? levels[(int)skill] : 0
    };
    public static int MaxLevel(PlayerSkill skill) =>
        skill == PlayerSkill.PiercingRounds || IsWeaponUnlock(skill) ? 1 : IsPermanentUpgrade(skill) ? 3 : int.MaxValue;
    public bool CanAcquire(PlayerSkill skill) => EnumIsDefined(skill) && skill != PlayerSkill.PowerRounds &&
        Level(skill) < MaxLevel(skill) && (skill switch
        {
            PlayerSkill.RifleUpgrade => rifleUnlocked,
            PlayerSkill.ShotgunUpgrade => shotgunUnlocked,
            PlayerSkill.SniperUpgrade => sniperUnlocked,
            _ => true
        });

    public bool Acquire(PlayerSkill skill)
    {
        PlayerHealth health = GetComponent<PlayerHealth>();
        if (!CanAcquire(skill) || (health != null && health.IsDead)) return false;
        if (IsPermanentUpgrade(skill)) levels[(int)skill]++;
        else if ((int)skill >= (int)PlayerSkill.FirstAid && (int)skill <= (int)PlayerSkill.Supply) bonusSelections[(int)skill - (int)PlayerSkill.FirstAid]++;
        else if (skill == PlayerSkill.RifleUnlock) rifleUnlocked = true;
        else if (skill == PlayerSkill.ShotgunUnlock) shotgunUnlocked = true;
        else if (skill == PlayerSkill.SniperUnlock) sniperUnlocked = true;
        SelectionCount++;
        Synergies = SkillGrowth.Synergies(Level);
        SynergySummary = SkillGrowth.Summary(Synergies);
        switch (skill)
        {
            case PlayerSkill.Toughness: health?.IncreaseMaxHealth(20f); break;
            case PlayerSkill.FirstAid: health?.Heal(40f); break;
            case PlayerSkill.Vitality: health?.IncreaseMaxHealth(5f); break;
            case PlayerSkill.Supply: nextStageAmmo += 15; break;
            case PlayerSkill.RifleUnlock: GetComponent<PlayerLoadout>()?.UnlockWeapon(2); break;
            case PlayerSkill.ShotgunUnlock: GetComponent<PlayerLoadout>()?.UnlockWeapon(3); break;
            case PlayerSkill.SniperUnlock: GetComponent<PlayerLoadout>()?.UnlockWeapon(4); break;
        }
        return true;
    }

    public PlayerSkill[] RollOffers() => SkillGrowth.RollOffers(CanAcquire, weaponUpgradeOfferWeight, null);

    private int offerStage = -1;
    private PlayerSkill[] stageOffers;
    public bool Rerolled { get; private set; }

    public PlayerSkill[] OffersForStage(int stage)
    {
        if (stageOffers == null || offerStage != stage)
        {
            offerStage = stage;
            stageOffers = RollOffers();
            Rerolled = false;
        }
        return stageOffers;
    }

    public bool TryReroll(int stage)
    {
        if (stage != offerStage || stageOffers == null || Rerolled) return false;
        stageOffers = SkillGrowth.RollOffers(CanAcquire, weaponUpgradeOfferWeight, stageOffers);
        Rerolled = true;
        return true;
    }

    public int ConsumeStageAmmoBonus()
    {
        int amount = nextStageAmmo;
        nextStageAmmo = 0;
        return amount;
    }

    public void OnMeleeKill() => GetComponent<ThirdPersonShooter>()?.RecoverAmmo(AmmoPerMeleeKill);

    public void OnKill() => boosts.OnKill(Time.timeAsDouble, Level(PlayerSkill.Toughness) > 0, Level(PlayerSkill.LifeSteal) > 0);

    public void ClearEffects()
    {
        shield = default;
        boosts = default;
    }

    public void OnAttackHit()
    {
        float amount = LifeStealHealing;
        if (amount <= 0f || !TryGetComponent<PlayerHealth>(out var health) || health.IsDead) return;
        if ((Synergies & SkillSynergy.Overheal) != 0)
            shield.Add(amount - (health.MaxHealth - health.CurrentHealth), Time.timeAsDouble);
        health.Heal(amount);
    }

    public float AbsorbDamage(float damage) => shield.Absorb(damage, Time.timeAsDouble);

    public ScoreSkillRecord[] CreateScoreSnapshot()
    {
        var snapshot = new List<ScoreSkillRecord>();
        for (int i = 0; i < levels.Length; i++)
        {
            int count = i >= (int)PlayerSkill.FirstAid && i <= (int)PlayerSkill.Supply
                ? bonusSelections[i - (int)PlayerSkill.FirstAid] : Level((PlayerSkill)i);
            if (count > 0) snapshot.Add(new ScoreSkillRecord { id = ((PlayerSkill)i).ToString(), level = count });
        }
        return snapshot.ToArray();
    }

    public string ActiveSummary()
    {
        var names = new List<string>();
        for (int i = 0; i < levels.Length; i++)
            if (levels[i] > 0) names.Add($"{Title((PlayerSkill)i)} {levels[i]}");
        if (rifleUnlocked) names.Add(Title(PlayerSkill.RifleUnlock));
        if (shotgunUnlocked) names.Add(Title(PlayerSkill.ShotgunUnlock));
        if (sniperUnlocked) names.Add(Title(PlayerSkill.SniperUnlock));
        return names.Count == 0 ? "NO UPGRADES YET" : string.Join("   /   ", names);
    }

    public static string Title(PlayerSkill skill) => skill switch
    {
        PlayerSkill.PowerRounds => "POWER ROUNDS",
        PlayerSkill.PiercingRounds => "PIERCING ROUNDS",
        PlayerSkill.HeavyStrike => "HEAVY STRIKE",
        PlayerSkill.WideSwing => "WIDE SWING",
        PlayerSkill.AmmoRecovery => "AMMO RECOVERY",
        PlayerSkill.Toughness => "TOUGHNESS",
        PlayerSkill.FirstAid => "FIRST AID",
        PlayerSkill.Vitality => "VITALITY",
        PlayerSkill.Supply => "SUPPLY DROP",
        PlayerSkill.RifleUnlock => "UNLOCK RIFLE",
        PlayerSkill.ShotgunUnlock => "UNLOCK SHOTGUN",
        PlayerSkill.SniperUnlock => "UNLOCK SNIPER",
        PlayerSkill.LifeSteal => "LIFE STEAL",
        PlayerSkill.RifleUpgrade => "RIFLE UPGRADE",
        PlayerSkill.ShotgunUpgrade => "SHOTGUN UPGRADE",
        PlayerSkill.SniperUpgrade => "SNIPER UPGRADE",
        _ => "UNKNOWN"
    };

    public static string Description(PlayerSkill skill) => skill switch
    {
        PlayerSkill.PowerRounds => "+20% rifle damage",
        PlayerSkill.PiercingRounds => "Extra target takes 50% damage\nSlow 15% for 2s (stacks twice)",
        PlayerSkill.HeavyStrike => "+25% melee damage\nStagger 0.3s (2s cooldown)",
        PlayerSkill.WideSwing => "+20% melee range\n+20% attack angle",
        PlayerSkill.AmmoRecovery => "+3 reserve rounds per melee kill\nLimited by ammo capacity",
        PlayerSkill.Toughness => "+20 max HP and restore 20 HP\nKill grants +10% speed for 4s",
        PlayerSkill.FirstAid => "Restore 40 health",
        PlayerSkill.Vitality => "+5 max health\nRestore 5 health",
        PlayerSkill.Supply => "+15 ammo for the next stage only",
        PlayerSkill.RifleUnlock => "12 damage / 6 shots per second\n15-round magazine / 90 rounds",
        PlayerSkill.ShotgunUnlock => "4 x 15 damage / close range\nWide spread / 3.6s reload / 32 shells",
        PlayerSkill.SniperUnlock => "Slot 4 / 6x scope / 10 rounds\n50 damage / 1-shot magazine / 4s reload",
        PlayerSkill.LifeSteal => "Heal 1 / 1.5 / 2 HP per attack hit\nKill boosts healing 25% for 4s",
        PlayerSkill.RifleUpgrade => "Damage, fire rate, magazine up\nLV 2 burn   /   LV 3 stagger",
        PlayerSkill.ShotgunUpgrade => "+1 pellet, tighter, faster reload\nLV 2 burn   /   LV 3 stagger",
        PlayerSkill.SniperUpgrade => "More damage / faster reload\nLV 2 burn   /   LV 3 stagger",
        _ => ""
    };

    public static string Category(PlayerSkill skill) => skill switch
    {
        PlayerSkill.PowerRounds or PlayerSkill.PiercingRounds or PlayerSkill.RifleUpgrade => "RIFLE",
        PlayerSkill.ShotgunUpgrade => "SHOTGUN",
        PlayerSkill.SniperUpgrade => "SNIPER",
        PlayerSkill.HeavyStrike or PlayerSkill.WideSwing => "MELEE",
        PlayerSkill.AmmoRecovery or PlayerSkill.Supply => "SUPPLY",
        PlayerSkill.RifleUnlock or PlayerSkill.ShotgunUnlock or PlayerSkill.SniperUnlock => "WEAPON",
        _ => "SURVIVAL"
    };

    public static Color Accent(PlayerSkill skill) => Category(skill) switch
    {
        "RIFLE" => new Color(0.24f, 0.83f, 0.88f),
        "SHOTGUN" => new Color(0.95f, 0.58f, 0.3f),
        "SNIPER" => new Color(0.6f, 0.65f, 1f),
        "MELEE" => new Color(1f, 0.72f, 0.28f),
        "SUPPLY" => new Color(0.95f, 0.48f, 0.42f),
        "WEAPON" => new Color(0.38f, 0.66f, 1f),
        _ => new Color(0.48f, 0.86f, 0.55f)
    };

    public static bool IsWeaponUnlock(PlayerSkill skill) =>
        skill == PlayerSkill.RifleUnlock || skill == PlayerSkill.ShotgunUnlock || skill == PlayerSkill.SniperUnlock;

    private static bool EnumIsDefined(PlayerSkill skill) =>
        (int)skill >= 0 && (int)skill <= (int)PlayerSkill.SniperUpgrade;

    public static bool IsPermanentUpgrade(PlayerSkill skill) =>
        ((int)skill >= 0 && (int)skill < (int)PlayerSkill.FirstAid) ||
        (skill >= PlayerSkill.LifeSteal && skill <= PlayerSkill.SniperUpgrade);
}
