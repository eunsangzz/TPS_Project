using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Play the actual attack selector. Stage HP and distance, never the selected move or its clock.
internal static class WardenPatternChecks
{
    internal static IEnumerator Run()
    {
        yield return null;
        while (WardenArrival.Playing) yield return null;
        var stage = Object.FindAnyObjectByType<StageManager>();
        var health = stage.Living.Single();
        var boss = health.GetComponent<SpecialEnemy>();
        var nav = health.GetComponent<NavMeshAgent>();
        var player = Object.FindAnyObjectByType<PlayerHealth>();
        var actor = player.transform;
        var controller = player.GetComponent<CharacterController>();
        void Place(float distance)
        {
            controller.enabled = false;
            actor.SetPositionAndRotation(boss.transform.position - Vector3.forward * distance + Vector3.up * 0.05f,
                Quaternion.identity);
            controller.enabled = true;
            Physics.SyncTransforms();
        }
        Place(10);
        var camera = Camera.main;
        Object.FindAnyObjectByType<ThirdPersonCamera>().enabled = false;
        camera.fieldOfView = 55;
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        camera.targetTexture = rt;
        Directory.CreateDirectory("Logs/Patterns");
        int frame = 0, hits = 0;
        float peak = 0, turned = 0;
        player.Damaged += damage => { hits++; Debug.Log($"[PatternHit] {damage} at {frame}"); };
        health.ApplyDamage(0.53f * health.maxHealth);
        foreach (var move in new[] { SpecialMove.Leap, SpecialMove.Spin, SpecialMove.Shockwave })
        {
            float timeout = Time.time + 6;
            while (boss.State.Move != move)
            {
                if (Time.time > timeout) throw new Exception($"No {move}, got {boss.State.Move} at {boss.transform.position}.");
                foreach (var add in stage.Living)
                    if (add != health && add.gameObject.activeSelf) add.gameObject.SetActive(false);
                yield return null;
            }
            var mark = boss.State.Origin;
            var facing = boss.transform.forward;
            bool rolled = false;
            Debug.Log($"[PatternPlay] {move} starts at frame {frame} from {boss.transform.position}, center {mark}.");
            while (boss.State.Move == move)
            {
                if (Time.time > timeout + 4) throw new Exception("Attack did not finish.");
                float progress = 1 - (float)(boss.State.EndsAt - Time.timeAsDouble) / boss.State.Duration;
                if (Vector3.Distance(mark, boss.State.Origin) > 0.02f) throw new Exception("Warning moved.");
                if (move == SpecialMove.Leap)
                {
                    peak = Mathf.Max(peak, boss.transform.position.y);
                    if (hits != 0) throw new Exception("Leap hit before touchdown.");
                }
                if (move == SpecialMove.Spin)
                {
                    turned += Vector3.Angle(facing, boss.transform.forward);
                    facing = boss.transform.forward;
                }
                if (move == SpecialMove.Shockwave && !rolled && progress >= 0.73f)
                {
                    if (!player.GetComponent<PlayerDodge>().TryDodge()) throw new Exception("Dodge failed.");
                    rolled = true;
                }
                Frame(camera, mark, move, progress);
                EncounterShowcase.Capture(camera, rt, image, frame++, "Patterns");
                yield return null;
            }
            if (move == SpecialMove.Leap && (peak < 3 || !nav.updatePosition || !nav.isOnNavMesh ||
                Vector3.Distance(mark, boss.transform.position) > 0.3f || hits != 1))
                throw new Exception($"Leap height {peak}, touchdown {boss.transform.position}, hits {hits}.");
            if (move == SpecialMove.Spin && (turned < 330 || hits != 2))
                throw new Exception($"Spin travelled {turned} degrees, hits {hits}.");
            if (move == SpecialMove.Shockwave && (!rolled || hits != 2 || boss.State.Move != SpecialMove.Stagger))
                throw new Exception($"Wave dodge or third attack failed, hits {hits}, move {boss.State.Move}.");
            for (int i = 0; i < 16; i++)
            {
                EncounterShowcase.Capture(camera, rt, image, frame++, "Patterns");
                yield return null;
            }
            if (move == SpecialMove.Spin)
            {
                Place(8);
                health.ApplyDamage(0.27f * health.maxHealth);
            }
        }
        camera.targetTexture = null;
        rt.Release();
        Object.Destroy(rt);
        Object.Destroy(image);
        Debug.Log($"[PatternPlay] PASS {frame} frames, max height {peak:F2}, spin {turned:F0}, hits {hits}, wave dodge, stagger.");
    }

    private static void Frame(Camera camera, Vector3 mark, SpecialMove move, float t)
    {
        Vector3 offset, target;
        if (move == SpecialMove.Leap)
        {
            float flight = Mathf.InverseLerp(0.5f, 1, t);
            offset = new Vector3(7.3f, 4.5f, -6.8f);
            target = mark + new Vector3(0, 1.62f + 1.7f * Mathf.Sin(flight * Mathf.PI),
                Mathf.Lerp(3.4f, 0, Mathf.SmoothStep(0, 1, flight)));
        }
        else if (move == SpecialMove.Spin)
        {
            offset = new Vector3(6.3f - t, 5.2f, -4.3f);
            target = mark + Vector3.up * 0.76f;
        }
        else
        {
            offset = new Vector3(4.5f, 5.8f, -12.4f);
            target = mark + new Vector3(0, 0.65f, -3.2f);
        }
        camera.transform.position = mark + offset;
        camera.transform.LookAt(target);
    }
}
