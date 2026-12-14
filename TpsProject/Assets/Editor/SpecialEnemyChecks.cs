using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

public static class SpecialEnemyChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Vector3 Origin = new(8000f, 8200f, 8100f);

    [MenuItem("Tools/Tests/Special Enemy Checks")]
    public static void RunAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var root = new GameObject("SpecialEnemyChecks");
        root.transform.position = Origin;
        try
        {
            var first = Child(root, "First", Vector3.forward * 8).AddComponent<EnemyHealth>();
            var second = Child(root, "Second", Vector3.forward * 10).AddComponent<EnemyHealth>();
            var charger = Actor(root, EncounterRole.Charger, first.transform);
            Expect(SpecialEnemy.InDashRange(5f) && SpecialEnemy.InDashRange(SpecialEnemy.DashRange) &&
                !SpecialEnemy.InDashRange(4.9f) && !SpecialEnemy.InDashRange(SpecialEnemy.DashRange + 0.1f), "Charge range");
            Expect(charger.GetComponent<EnemyCombat>().GetAttackInterval() >= 1f, "Charger basic attack recovery");
            Invoke(charger, "Begin", SpecialMove.Warning, SpecialEnemy.DashWarning);
            Expect(charger.State.Duration == 1.2f, "Charge warning");
            first.transform.position = Origin + Vector3.right * 5;
            Invoke(charger, "Resolve");
            Expect(charger.State.Move == SpecialMove.Dash && charger.State.Forward == Vector3.forward, "Locked direction");
            Vector3 end = Origin + Vector3.forward * SpecialEnemy.DashRange;
            Invoke(charger, "TryHit", first.transform, Origin, end);
            Expect(first.currentHealth == 100f, "Sidestep");
            first.transform.position = Origin + Vector3.forward * 8;
            Invoke(charger, "TryHit", first.transform, Origin, end);
            Invoke(charger, "TryHit", first.transform, Origin, end);
            Invoke(charger, "TryHit", second.transform, Origin, end);
            Expect(first.currentHealth == 76f && second.currentHealth == 76f, "One hit per player per dash");
            var wall = Child(root, "Wall", Vector3.forward * 5f + Vector3.up).AddComponent<BoxCollider>();
            wall.size = new Vector3(6f, 4f, 0.15f);
            Physics.SyncTransforms();
            float clear = (float)Invoke(charger, "ClearDistance", Origin + Vector3.up, Vector3.forward, 12f, 0.5f);
            Expect(clear > 4f && clear < 4.5f, "Capsule sweep against thin wall");
            Invoke(charger, "Begin", SpecialMove.Dash, 1f);
            Invoke(charger, "FinishAttack", true);
            Expect(charger.State.Move == SpecialMove.Recover, "A blocked start cannot earn a full wall stagger");
            typeof(SpecialEnemy).GetField("travelled", Private).SetValue(charger, 6f);
            Invoke(charger, "Begin", SpecialMove.Dash, 1f);
            Invoke(charger, "FinishAttack", true);
            Expect(charger.State.Move == SpecialMove.Stagger && charger.State.Duration == 2.5f, "Wall recovery");

            var boss = Actor(root, EncounterRole.Boss, first.transform);
            var floor = Child(root, "Ground", Vector3.down * 0.1f).AddComponent<BoxCollider>();
            floor.size = new Vector3(30, 1, 30);
            Physics.SyncTransforms();
            float lane = (float)Invoke(boss, "ChargeClearance", Origin, Vector3.forward, 12f);
            Expect(lane > 4f && lane < 4.5f, "Boss must clear the floor and stop at the wall");
            floor.enabled = false;
            Physics.SyncTransforms();
            Expect(SpecialEnemy.PhaseAt(1) == 1 && SpecialEnemy.PhaseAt(0.5f) == 2 &&
                SpecialEnemy.PhaseAt(0.25f) == 3, "Boss gates");
            Invoke(boss, "FinishAttack", false);
            Invoke(boss, "FinishAttack", false);
            Invoke(boss, "FinishAttack", false);
            Expect(boss.State.Move == SpecialMove.Stagger && boss.State.Duration == 2.5f, "Boss recovery after three attacks");
            var bossHealth = boss.GetComponent<EnemyHealth>();
            bossHealth.ApplyDamage(10);
            Expect(bossHealth.currentHealth == 85f, "Stagger damage");
            typeof(SpecialEnemy).GetField("travelled", Private).SetValue(boss, 6f);
            Invoke(boss, "Begin", SpecialMove.Dash, 1f);
            Invoke(boss, "FinishAttack", true);
            Expect(boss.State.Move == SpecialMove.Stagger && boss.State.Duration == 4f, "Reward baiting a wall impact");
            CheckPatterns(boss, root, wall);
            boss.StopCombat();
            Expect(boss.State.Move == SpecialMove.Stopped, "End of combat");

            var defender = Actor(root, EncounterRole.Defender, first.transform);
            var shield = defender.GetComponent<EnemyHealth>();
            shield.TakeDamage(50f, Origin, Vector3.back);
            shield.TakeDamage(20f, Origin, Vector3.right);
            shield.TakeDamage(20f, Origin, Vector3.forward);
            Expect(shield.currentHealth == 50f && defender.State.Shield == 80f, "Directional shield");
            shield.TakeDamage(100f, Origin, Vector3.back);
            shield.TakeDamage(10f, Origin, Vector3.back);
            Expect(shield.currentHealth == 20f && defender.State.Move == SpecialMove.Stagger, "Shield break");

            var support = Actor(root, EncounterRole.Support, first.transform);
            typeof(SpecialEnemy).GetField("healTarget", Private).SetValue(support, first);
            Invoke(support, "Begin", SpecialMove.Heal, 1.5f);
            Invoke(support, "Resolve");
            Expect(first.currentHealth == 76f, "Wall blocks healing");
            wall.enabled = false;
            Physics.SyncTransforms();
            typeof(SpecialEnemy).GetField("healTarget", Private).SetValue(support, first);
            Invoke(support, "Begin", SpecialMove.Heal, 1.5f);
            Invoke(support, "Resolve");
            Expect(first.currentHealth == 100f, "Capped healing");
            Invoke(support, "Begin", SpecialMove.Heal, 1.5f);
            support.GetComponent<EnemyHealth>().ApplyDamage(10);
            Expect(support.State.Move == SpecialMove.Stagger, "Healing interrupted");
            Debug.Log("[SpecialEnemyChecks] PASS charge, sweep, two targets, boss, shield, healing and interruption.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void CheckPatterns(SpecialEnemy boss, GameObject root, BoxCollider wall)
    {
        var front = Child(root, "Front", Vector3.forward * 3).AddComponent<EnemyHealth>();
        var rear = Child(root, "Rear", Vector3.back * 3).AddComponent<EnemyHealth>();
        var distant = Child(root, "Distant", Vector3.forward * 8).AddComponent<EnemyHealth>();
        void Test(EnemyHealth target) => Invoke(boss, "TryHit", target.transform, Origin, Origin);
        void Advance(float from, float to)
        {
            typeof(SpecialEnemy).GetField("previousFront", Private).SetValue(boss, from);
            typeof(SpecialEnemy).GetField("attackFront", Private).SetValue(boss, to);
        }
        boss.GetComponent<EnemyAI>().player = front.transform;
        Invoke(boss, "Begin", SpecialMove.Leap, 1.65f);
        Test(front); Test(front); Test(distant);
        Expect(front.currentHealth == 77.5f && distant.currentHealth == 100, "Landing radius and one hit");
        Invoke(boss, "Begin", SpecialMove.Spin, 1.85f);
        Advance(0, 0.4f);
        Test(front); Test(rear);
        Expect(front.currentHealth == 59.5f && rear.currentHealth == 100, "Spin follows blade direction");
        Advance(0.4f, 1);
        Test(front); Test(rear); Test(distant);
        Expect(front.currentHealth == 59.5f && rear.currentHealth == 82 && distant.currentHealth == 100, "Spin covers rear once");
        Invoke(boss, "Begin", SpecialMove.Shockwave, 3f);
        Advance(0, 0.5f);
        Test(front); Test(rear); Test(distant);
        Advance(0.5f, 1);
        Test(front); Test(distant);
        Expect(front.currentHealth == 43 && rear.currentHealth == 65.5f && distant.currentHealth == 100,
            "Shockwave respects cover and coarse simulation steps");
        wall.enabled = false;
        Physics.SyncTransforms();
        Test(distant); Test(distant);
        Expect(distant.currentHealth == 83.5f, "Wave reaches both players only once");
        var late = Child(root, "Behind wave", Vector3.left * 3).AddComponent<EnemyHealth>();
        Test(late);
        Expect(late.currentHealth == 100, "Spent wave interior is safe");
        wall.enabled = true;
        Physics.SyncTransforms();
        Debug.Log("[WardenPatterns] PASS landing, spin, radial front and cover.");
    }

    private static GameObject Child(GameObject parent, string name, Vector3 offset)
    {
        var item = new GameObject(name);
        item.transform.SetParent(parent.transform, false);
        item.transform.localPosition = offset;
        return item;
    }

    private static SpecialEnemy Actor(GameObject parent, EncounterRole role, Transform player)
    {
        var item = Child(parent, role.ToString(), Vector3.zero);
        item.SetActive(false);
        item.AddComponent<EnemyHealth>();
        var ai = item.AddComponent<EnemyAI>();
        item.GetComponent<NavMeshAgent>().enabled = false;
        item.GetComponent<EnemyCombat>().meleeDamage = 15f;
        ai.player = player;
        return SpecialEnemy.Configure(ai, role, null);
    }

    private static object Invoke(SpecialEnemy enemy, string method, params object[] args) =>
        typeof(SpecialEnemy).GetMethod(method, Private).Invoke(enemy, args);

    private static void Expect(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException("[SpecialEnemyChecks] " + description);
    }
}
