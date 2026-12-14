using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Run with EncounterShowcase.RunBatch -wardenTest. Only the attack selection is scripted.
// The game evaluates attack clocks, damage, animation, VFX and cleanup in Play mode.
internal static class WardenPlayChecks
{
    internal static IEnumerator Run()
    {
        for (int i = 0; i < 8; i++) yield return null;
        while (WardenArrival.Playing) yield return null;
        var manager = Object.FindAnyObjectByType<StageManager>();
        var health = manager.Living[0];
        var boss = health.GetComponent<SpecialEnemy>();
        var agent = health.GetComponent<NavMeshAgent>();
        var actor = Object.FindAnyObjectByType<PlayerHealth>();
        var animator = health.GetComponentInChildren<Animator>();
        var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        var head = animator.GetBoneTransform(HumanBodyBones.Head);
        var left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        var cam = Camera.main ?? Object.FindAnyObjectByType<Camera>();
        Object.FindAnyObjectByType<ThirdPersonCamera>().enabled = false;
        cam.enabled = false;
        cam.fieldOfView = 44;
        cam.nearClipPlane = 0.1f;
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        cam.targetTexture = rt;
        Directory.CreateDirectory("Logs/WardenTest");

        var p = actor.transform.position;
        Vector3 forward = Vector3.zero;
        for (int i = 0; i < 36; i++)
        {
            Vector3 trial = Quaternion.Euler(0, i * 10, 0) * Vector3.forward;
            if (NavMesh.Raycast(p, p + trial * 10f, out _, NavMesh.AllAreas) ||
                Physics.SphereCast(p + Vector3.up, 0.55f, trial, out _, 10f, ~0, QueryTriggerInteraction.Ignore)) continue;
            forward = trial;
            break;
        }
        if (forward == Vector3.zero) throw new Exception("No clear lane.");
        var right = Vector3.Cross(Vector3.up, forward);
        void Place(float distance)
        {
            if (!NavMesh.SamplePosition(p + forward * distance, out var hit, 1.5f, NavMesh.AllAreas) || !agent.Warp(hit.position))
                throw new Exception("Warden placement failed.");
            boss.transform.forward = -forward;
            actor.transform.forward = forward;
            Physics.SyncTransforms();
        }
        var begin = typeof(SpecialEnemy).GetMethod("Begin", BindingFlags.Instance | BindingFlags.NonPublic);
        void Move(SpecialMove move, float duration) => begin.Invoke(boss, new object[] { move, duration });
        void Strike(float amount, float side)
        {
            var prior = boss.State;
            float hp = health.currentHealth;
            health.TakeDamage(amount, boss.transform.position + Vector3.up * 1.85f - forward * 0.55f + right * side, forward);
            float expected = prior.Move == SpecialMove.Stagger ? 1.5f : 1f;
            if (!boss.State.Equals(prior) || Mathf.Abs(hp - health.currentHealth - amount * expected) > 0.01f)
                throw new Exception("Cosmetic recoil changed combat state or damage.");
        }

        Place(3f);
        float lowHip = 100, highHand = -100, leftReach = -100, rightReach = -100;
        for (int i = 0; i < 414; i++)
        {
            if (i == 0) Move(SpecialMove.Recover, 1.1f);
            if (i == 10 || i == 22) Strike(25, i == 10 ? 0.28f : -0.28f);
            if (i == 33) Move(SpecialMove.Sweep, 0.85f);
            if (i == 45) Strike(40, 0.28f);
            if (i == 91) Move(SpecialMove.Slam, 1.25f);
            if (i == 162) Strike(475, 0.2f);
            if (i == 222) Move(SpecialMove.Stagger, 2.5f);
            if (i == 242 || i == 259 || i == 273) Strike(40, 0.25f);
            if (i == 300) { Place(9f); Move(SpecialMove.Warning, SpecialEnemy.DashWarning); }
            if (i == 367) Move(SpecialMove.Stagger, 2.5f);
            yield return null;
            if (i == 11 || i == 243)
            {
                var sparks = boss.transform.Find("SpecialEffects/Warden sparks").GetComponent<ParticleSystem>();
                if (sparks.particleCount < 1) throw new Exception("Missing hit particles.");
            }
            if (i >= 33 && i < 74)
            {
                var local = boss.transform.InverseTransformPoint(hand.position);
                rightReach = Mathf.Max(rightReach, local.x);
                leftReach = Mathf.Max(leftReach, -local.x);
            }
            if (i >= 91 && i < 129) highHand = Mathf.Max(highHand, hand.position.y - head.position.y);
            if (i >= 235 && i < 270) lowHip = Mathf.Min(lowHip, hips.position.y - boss.transform.position.y);
            if (i % 10 == 0)
                Debug.Log($"[WardenFrame] {i} {boss.State.Move} R={boss.transform.InverseTransformPoint(hand.position):F2} L={boss.transform.InverseTransformPoint(left.position):F2} hip={hips.position.y - boss.transform.position.y:F2}");
            var anchor = boss.transform.position + Vector3.up * 1.45f;
            float angle = (i < 300 ? 34f + 7f * Mathf.Cos(i * 0.016f) : 57f) * Mathf.Deg2Rad;
            var offset = right * Mathf.Sin(angle) - forward * Mathf.Cos(angle);
            cam.transform.position = anchor + offset * (i >= 300 ? 7.8f : 7.6f) + Vector3.up * (i >= 300 ? 2.4f : 1.4f);
            cam.transform.LookAt(anchor + Vector3.up * 0.38f);
            EncounterShowcase.Capture(cam, rt, image, i, "WardenTest");
        }
        health.ApplyDamage(100000);
        for (int i = 414; i < 459; i++)
        {
            yield return null;
            EncounterShowcase.Capture(cam, rt, image, i, "WardenTest");
        }
        if (boss.transform.Find("SpecialEffects") != null || GameObject.Find("Warden sparks") != null)
            throw new Exception("Warden FX survived the paused result screen.");
        cam.targetTexture = null;
        rt.Release();
        Object.Destroy(rt);
        Object.Destroy(image);
        Debug.Log($"[WardenTest] sweep={rightReach:F2}/{leftReach:F2} overhead={highHand:F2} crouch={lowHip:F2}");
        if (rightReach < 0.6f || leftReach < 0.1f || highHand < 0.2f || lowHip > 1.3f)
            throw new Exception("Missing sweep, overhead or stagger pose.");
        if (!manager.Finished || !manager.AllCleared) throw new Exception("Boss cleanup failed.");
        Debug.Log("[WardenTest] PASS animation, reaction, combat timing and cleanup.");
    }
}
