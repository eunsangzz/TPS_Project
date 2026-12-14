using UnityEngine;
using UnityEngine.AI;
using System;

public class EnemyHealth : MonoBehaviour, IDamageable
{
    public const float MeleeStartingHealth = 120f;
    public const float RangedStartingHealth = 75f;

    public static event Action<EnemyHealth> Spawned;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetListeners() => Spawned = null;
    public event Action<EnemyHealth> Died;
    public event Action<EnemyHealth, Vector3, Vector3> Damaged;

    [Header("Health")]
    public float maxHealth = 100f;
    public float currentHealth = 100f;

    [Header("Regen")]
    public float regenPerSecond = 2f;
    public float regenDelayAfterHit = 2f;

    [Header("Death")]
    public float destroyDelay = 2f;
    [SerializeField] private Animator animator;
    [SerializeField] private string dieTrigger = "Die";
    [SerializeField] private string isDeadBool = "IsDead";

    private float lastHitTime;
    private bool isDead;
    private readonly System.Collections.Generic.HashSet<ICombatStatsOwner> contributors = new();
    private ICombatStatsOwner lastAttacker;
    private bool replica;
    internal SpecialEnemy Special { get; set; }
    public float LastDamageAmount { get; private set; }

    internal void ApplyReplica(float current, float maximum)
    {
        replica = true;
        currentHealth = current;
        maxHealth = maximum;
        HasTakenDamage |= current < maximum;
        if (current <= 0 && !isDead)
        {
            isDead = true;
            if (Special != null && Special.Role == EncounterRole.Boss) PlayDeathMotion();
            foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
        }
        enabled = true; // EnemyHealthBar observes the replica, never simulates it.
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection, ICombatStatsOwner attacker)
    {
        ApplyDamage(amount, hitPoint, hitDirection, attacker);
    }

    public bool IsDead => isDead || currentHealth <= 0f;
    public bool HasTakenDamage { get; private set; }
    public bool DespawnExternally { get; set; }

    public static float GetStartingHealth(EnemyType enemyType)
    {
        return enemyType == EnemyType.Ranged ? RangedStartingHealth : MeleeStartingHealth;
    }

    private void Awake()
    {
        Spawned?.Invoke(this);
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private void Start()
    {
        if (CoopLaunch.IsServer || (Special != null && Special.Role == EncounterRole.Boss)) return;
        EnemyHealthBar healthBar = GetComponent<EnemyHealthBar>();
        if (healthBar == null) healthBar = gameObject.AddComponent<EnemyHealthBar>();
        healthBar.Initialize(this);
    }

    private void Update()
    {
        if (replica || IsDead) return;

        if(Time.time >= lastHitTime + regenDelayAfterHit)
        {
            currentHealth = Mathf.Min(maxHealth, currentHealth + regenPerSecond * Time.deltaTime);
        }
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        ApplyDamage(amount, hitPoint, hitDirection);
    }

    public void ApplyDamage(float dmg)
    {
        ApplyDamage(dmg, transform.position, Vector3.zero);
    }

    private void ApplyDamage(float dmg, Vector3 hitPoint, Vector3 hitDirection, ICombatStatsOwner attacker = null)
    {
        if (replica || IsDead) return;
        if (!float.IsFinite(dmg) || dmg <= 0f) return;
        if (Special != null) dmg = Special.ModifyDamage(dmg, hitDirection);
        LastDamageAmount = dmg;
        if (dmg <= 0f) return;

        lastAttacker = attacker;
        if (attacker != null) contributors.Add(attacker);

        lastHitTime = Time.time;
        HasTakenDamage = true;
        if (attacker is CoopPlayer coop && Special != null && Special.Role == EncounterRole.Boss)
            coop.CreditBossDamage(Mathf.Min(currentHealth, dmg));
        currentHealth = Mathf.Max(0f, currentHealth - dmg);
        Damaged?.Invoke(this, hitPoint, hitDirection);

        if (currentHealth <= 0f) Die();
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;
        if (Special != null) Special.StopCombat();
        // Final attribution is fixed before any death subscriber can advance the wave.
        if (lastAttacker != null)
        {
            lastAttacker.CreditKill();
            foreach (var contributor in contributors)
                if (!ReferenceEquals(contributor, lastAttacker)) contributor.CreditAssist();
        }
        contributors.Clear();

        var agent = GetComponent<NavMeshAgent>();
        if (agent != null) agent.enabled = false;

        GetComponent<EnemyCombat>()?.CancelPendingAttack();
        GetComponentInChildren<DodgeRollAnimation>()?.Cancel();

        PlayDeathMotion();
        var cols = GetComponentsInChildren<Collider>();
        foreach (var c in cols) c.enabled = false;

        Died?.Invoke(this);
        if (!DespawnExternally) Destroy(gameObject, destroyDelay);
    }

    private void PlayDeathMotion()
    {
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            // Upper-body aim layers would otherwise cover the full-body death clip.
            for (int i = 1; i < animator.layerCount; i++) animator.SetLayerWeight(i, 0f);
            if (HasAnimatorParameter(isDeadBool, AnimatorControllerParameterType.Bool)) animator.SetBool(isDeadBool, true);
            if (HasAnimatorParameter(dieTrigger, AnimatorControllerParameterType.Trigger)) animator.SetTrigger(dieTrigger);
            else if (animator.HasState(0, Animator.StringToHash("Base Layer.Die"))) animator.Play("Base Layer.Die", 0, 0f);
        }
    }

    private bool HasAnimatorParameter(string parameter, AnimatorControllerParameterType type)
    {
        if (animator == null || string.IsNullOrEmpty(parameter)) return false;
        foreach (AnimatorControllerParameter candidate in animator.parameters)
            if (candidate.name == parameter && candidate.type == type) return true;
        return false;
    }
}
