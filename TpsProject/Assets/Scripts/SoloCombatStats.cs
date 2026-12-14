using UnityEngine;

[DisallowMultipleComponent]
public class SoloCombatStats : MonoBehaviour, ICombatStatsOwner
{
    private CombatStatsSnapshot stats;
    private PlayerHealth health;
    public CombatStatsSnapshot CombatStats => stats;
    public void CreditKill()
    {
        stats.Kills++;
        if (health != null && !health.IsDead) GetComponent<PlayerSkills>()?.OnKill();
    }
    public void CreditAssist() { } // There is no second combatant in solo play.
    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        if (health != null) health.Died += OnDied;
    }
    private void Start()
    {
        if (Application.isPlaying && gameObject.scene.name == "MainScene") CombatRecordUI.Ensure(this);
    }
    private void OnDied() => stats.Deaths++;
    private void OnDestroy() { if (health != null) health.Died -= OnDied; }
}
