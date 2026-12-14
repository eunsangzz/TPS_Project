using UnityEngine;
using System;

public class PlayerHealth : MonoBehaviour, IDamageable
{
    public event Action<float> Damaged;
    public event Action Died;

    [Header("Health")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private bool destroyOnDeath = false;

    [Header("Animator")]
    [SerializeField] private Animator animator;
    [SerializeField] private string hitTrigger = "Hit";
    [SerializeField] private string dieTrigger = "Die";
    [SerializeField] private string isDeadBool = "IsDead";

    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;
    public bool IsDead { get; private set; }
    public bool IsInvulnerable => Time.time < invulnerableUntil || (dodge != null && dodge.IsInvulnerable);
    private PlayerDodge dodge;
    private float invulnerableUntil = -1f;

    private void Awake()
    {
        CurrentHealth = maxHealth;
        dodge = GetComponent<PlayerDodge>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        PlayerDamageFlashUI.EnsureExists(this);
        ApplyAnimatorState();
        if (GetComponent<SoloCombatStats>() == null) gameObject.AddComponent<SoloCombatStats>();
    }

    public void TakeDamage(float amount)//, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (IsDead) return;
        if (!float.IsFinite(amount) || amount <= 0f) return;
        if (dodge == null) dodge = GetComponent<PlayerDodge>();
        if (IsInvulnerable) return;
        if (TryGetComponent<PlayerSkills>(out var skills)) amount = skills.AbsorbDamage(amount);
        if (amount <= 0f) return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        Damaged?.Invoke(amount);

        if (animator != null && !string.IsNullOrEmpty(hitTrigger))
            animator.SetTrigger(hitTrigger);

        if (CurrentHealth <= 0f) Die();
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        TakeDamage(amount);
    }

    private void Die()
    {
        if (IsDead) return;
        IsDead = true;
        GetComponent<PlayerSkills>()?.ClearEffects();
        dodge?.Cancel();
        Died?.Invoke();

        ApplyAnimatorState();

        if (animator != null && !string.IsNullOrEmpty(dieTrigger))
            animator.SetTrigger(dieTrigger);

        if (destroyOnDeath)
            Destroy(gameObject, 3f);
    }

    private void ApplyAnimatorState()
    {
        if (animator == null) return;
        if (!string.IsNullOrEmpty(isDeadBool))
            animator.SetBool(isDeadBool, IsDead);
    }

    public void Heal(float amount)
    {
        if (IsDead) return;
        if (amount <= 0f) return;
        CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
    }

    public void IncreaseMaxHealth(float amount)
    {
        if (IsDead || amount <= 0f) return;
        maxHealth += amount;
        Heal(amount);
    }

    public void GrantInvulnerability(float duration)
    {
        if (IsDead || duration <= 0f) return;
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + duration);
    }
}
