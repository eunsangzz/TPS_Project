using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Staged in-engine footage only. Does not create an online session or post scores.
[InitializeOnLoad]
public static class EncounterShowcase
{
    private const string Key = "TPS.EncounterShowcase";
    private static bool PatternTest => Array.IndexOf(Environment.GetCommandLineArgs(), "-patternTest") >= 0;
    private static bool CourtTest => Array.IndexOf(Environment.GetCommandLineArgs(), "-courtTest") >= 0;
    private static bool RollTest => Array.IndexOf(Environment.GetCommandLineArgs(), "-rollTest") >= 0;
    private static bool ArenaTest => Array.IndexOf(Environment.GetCommandLineArgs(), "-arenaTest") >= 0;
    private static bool WardenTest => Array.IndexOf(Environment.GetCommandLineArgs(), "-wardenTest") >= 0;
    private static IEnumerator routine;
    private static int frame;
    private static double timeout;

    static EncounterShowcase()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            SessionState.SetBool(Key, false);
            EditorApplication.LockReloadAssemblies();
            timeout = EditorApplication.timeSinceStartup + 190;
            routine = PatternTest ? WardenPatternChecks.Run() : CourtTest ? RecordCourt() : RollTest ? RecordRoll() : ArenaTest ? RecordArrival() : WardenTest ? WardenPlayChecks.Run() : Record();
            EditorApplication.update += Tick;
        };
    }

    public static void RunBatch()
    {
        if (!Application.isBatchMode) throw new Exception("Run as an isolated batch Play session.");
        EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity");
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void SetUp()
    {
        if (!SessionState.GetBool(Key, false)) return;
        RunSelection.Selected = RunMode.Challenge;
        RunSelection.PreviewWave = PatternTest || CourtTest || RollTest || ArenaTest || WardenTest ? 5 : 3;
        RunSelection.Invincible = !PatternTest;
        Time.captureFramerate = PatternTest || CourtTest || RollTest || ArenaTest || WardenTest ? 30 : 24;
        UnityEngine.Random.InitState(217);
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > timeout) throw new TimeoutException("Capture timed out.");
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (routine.MoveNext()) return;
            Debug.Log("[Showcase] PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }

    private static IEnumerator RecordCourt()
    {
        yield return null;
        while (WardenArrival.Playing) yield return null;
        var actor = Object.FindAnyObjectByType<PlayerLoadout>();
        var shooter = actor.GetComponent<ThirdPersonShooter>();
        var boss = Object.FindAnyObjectByType<StageManager>().Living.Single();
        var court = Object.FindAnyObjectByType<WardenCourtEffects>();
        var camera = Camera.main;
        actor.UnlockWeapon(2);
        int ammo = shooter.AmmoInMag;
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        camera.targetTexture = rt;
        Directory.CreateDirectory("Logs/CourtFX");
        var follow = Object.FindAnyObjectByType<ThirdPersonCamera>();
        follow.enabled = false;
        for (int i = 0; i < 276; i++)
        {
            if (i < 44)
            {
                camera.transform.position = actor.transform.position + new Vector3(0.55f, 1.65f, -2.6f);
                camera.transform.LookAt(boss.transform.position + Vector3.up * 1.6f);
                if (i % 9 == 6) shooter.SendMessage("TryShoot");
                camera.transform.position = actor.transform.position + new Vector3(2.25f, 1.65f, 1.5f - i * 0.05f);
                camera.transform.LookAt(actor.transform.position + Vector3.forward * 0.7f + Vector3.up * 1.45f);
            }
            else if (i < 180)
            {
                camera.transform.position = WardenArena.Center + new Vector3(-5.7f + (i-44)*0.03f, 5.7f, -15);
                camera.transform.LookAt(WardenArena.Center + new Vector3(0, 2, 5));
                if (i == 58 || i == 120)
                {
                    float hp = boss.maxHealth * (i == 58 ? 0.47f : 0.23f);
                    boss.ApplyDamage(boss.currentHealth - hp);
                }
            }
            if (i == 180) { follow.enabled = true; follow.CancelAimForDodge(); boss.ApplyDamage(100000); }
            yield return null;
            if (i == 15 && (GameObject.Find("muzzle_05") == null ||
                GameObject.Find("muzzle_05").GetComponent<ParticleSystem>().particleCount == 0))
                throw new Exception("Missing muzzle flash.");
            if (i == 45 && shooter.AmmoInMag >= ammo)
                throw new Exception("Missing shot presentation.");
            if ((i == 114 && court.Phase != 2) || (i == 173 && court.Phase != 3))
                throw new Exception("Phase change not presented.");
            if (i == 201 && !WardenArrival.Playing) throw new Exception("Missing victory presentation.");
            Capture(camera, rt, image, i, "CourtFX");
        }
        if (WardenArrival.Playing || Object.FindAnyObjectByType<RunResultUI>() == null)
            throw new Exception("Missing results.");
        camera.targetTexture = null;
        rt.Release();
        Object.Destroy(image);
        Object.Destroy(rt);
        Debug.Log("[CourtFX] PASS shots, phases, victory and results.");
    }

    private static IEnumerator RecordRoll()
    {
        yield return null;
        while (WardenArrival.Playing) yield return null;
        var camera = Camera.main;
        Object.FindAnyObjectByType<ThirdPersonCamera>().enabled = false;
        var actor = Object.FindAnyObjectByType<PlayerDodge>();
        var anim = actor.GetComponentInChildren<Animator>();
        var rt = new RenderTexture(960, 540, 24);
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        camera.targetTexture = rt;
        camera.fieldOfView = 35;
        string folder = Array.IndexOf(Environment.GetCommandLineArgs(), "-baseline") >= 0 ? "RollBefore" : "RollAfter";
        Directory.CreateDirectory("Logs/" + folder);
        for (int i = 0; i < 27; i++)
        {
            if (i == 2 && !actor.TryDodge()) throw new Exception("Roll failed.");
            yield return null;
            Vector3 p = actor.transform.position;
            camera.transform.position = p + new Vector3(4.2f, 1.05f, -0.65f);
            camera.transform.LookAt(p + Vector3.up);
            float Y(HumanBodyBones b) => anim.GetBoneTransform(b).position.y;
            if (folder == "RollAfter" && i == 11 && Y(HumanBodyBones.Head) - p.y > 0.38f)
                throw new Exception("Roll lost ground contact at inversion.");
            if (i == 25 && (actor.IsDodging || Y(HumanBodyBones.Head) - p.y < 1.4f))
                throw new Exception("Roll did not recover.");
            Debug.Log($"[Roll] {i} {actor.NormalizedTime:F2} hip={Y(HumanBodyBones.Hips):F2} head={Y(HumanBodyBones.Head):F2} hand={Y(HumanBodyBones.RightHand):F2} foot={Y(HumanBodyBones.LeftFoot):F2}");
            Capture(camera, rt, image, i, folder);
        }
        camera.targetTexture = null;
        rt.Release();
        Object.Destroy(image);
        Object.Destroy(rt);
    }

    private static IEnumerator RecordArrival()
    {
        yield return null;
        var camera = Camera.main;
        var actor = Object.FindAnyObjectByType<PlayerHealth>();
        var boss = Object.FindAnyObjectByType<SpecialEnemy>();
        if (!WardenArrival.Playing || boss.State.Move != SpecialMove.Arrival) throw new Exception("Missing arrival.");
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        camera.targetTexture = rt;
        Directory.CreateDirectory("Logs/ArenaIntro");
        bool charged = false;
        for (int i = 0; i < 285; i++)
        {
            if (i % 15 == 0) Debug.Log($"[CourtFrame] {i} {camera.transform.position} {boss.State.Move} {boss.transform.position} {actor.transform.position}");
            if (!charged && boss.State.Move == SpecialMove.Dash)
            {
                charged = true;
                actor.transform.forward = Vector3.right;
                actor.GetComponent<PlayerDodge>().TryDodge();
            }
            Capture(camera, rt, image, i, "ArenaIntro");
            yield return null;
        }
        camera.targetTexture = null;
        rt.Release();
        Object.Destroy(image);
        Object.Destroy(rt);
        if (!charged || WardenArrival.Playing || Vector3.Distance(camera.transform.position, actor.transform.position) > 9)
            throw new Exception("Boss did not engage or camera did not return.");
    }

    private static IEnumerator Record()
    {
        for (int i = 0; i < 8; i++) yield return null;
        var actor = Object.FindAnyObjectByType<PlayerHealth>();
        var manager = Object.FindAnyObjectByType<StageManager>();
        var camera = Camera.main ?? Object.FindAnyObjectByType<Camera>();
        var follow = Object.FindAnyObjectByType<ThirdPersonCamera>();
        if (follow != null) follow.enabled = false;
        camera.enabled = false;
        camera.fieldOfView = 51;
        camera.nearClipPlane = 0.1f;
        var rt = new RenderTexture(1280, 720, 24);
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        camera.targetTexture = rt;
        Directory.CreateDirectory("Logs/ShowcaseFinal");
        int index = 0;
        var start = actor.transform.position;
        Vector3 direction = Vector3.forward;
        for (int i = 0; i < 24; i++)
        {
            var candidate = Quaternion.Euler(0, i * 15, 0) * Vector3.forward;
            if (NavMesh.Raycast(start, start + candidate * 11, out _, NavMesh.AllAreas)) continue;
            if (Physics.Raycast(start + Vector3.up, candidate, 11, ~0, QueryTriggerInteraction.Ignore)) continue;
            direction = candidate;
            break;
        }
        Vector3 right = Vector3.Cross(Vector3.up, direction);
        for (int stage = 3; stage <= 5; stage++)
        {
            while (manager.CurrentStage != stage || manager.Living.Count == 0) yield return null;
            if (stage == 5)
            {
                while (WardenArrival.Playing) yield return null;
                start = actor.transform.position;
                direction = Vector3.forward;
                right = Vector3.right;
            }
            var focus = manager.Living.First(h => h.TryGetComponent<SpecialEnemy>(out _));
            var special = focus.GetComponent<SpecialEnemy>();
            var agent = focus.GetComponent<NavMeshAgent>();
            if (!NavMesh.SamplePosition(start + direction * 9, out var target, 4, NavMesh.AllAreas)) throw new Exception("Preview spawn unavailable.");
            agent.Warp(target.position);
            focus.transform.forward = -direction;
            actor.transform.forward = direction;
            Physics.SyncTransforms();
            int frames = stage == 5 ? 336 : 96;
            for (int i = 0; i < frames; i++)
            {
                if (stage == 5 && (i == 86 || i == 191))
                {
                    float difference = focus.currentHealth - (i == 86 ? 510 : 225);
                    if (difference > 0) focus.ApplyDamage(special.State.Move == SpecialMove.Stagger ? difference / 1.5f : difference);
                }
                if (i == 26 && stage == 3) actor.GetComponent<PlayerDodge>()?.TryDodge();
                var offset = stage == 4 ? 2.9f : 1.5f + 0.6f * Mathf.Sin(i * 0.036f);
                var look = Vector3.Lerp(actor.transform.position, focus.transform.position, stage == 4 ? 0.55f : 0.72f);
                var anchor = actor.transform.position + Vector3.up * 1.7f;
                Vector3 desired = anchor + right * offset - direction * 3.5f + Vector3.up * (stage == 4 ? 2.6f : 0.95f);
                Vector3 delta = desired - anchor;
                if (Physics.SphereCast(anchor, 0.16f, delta.normalized, out var hit, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    desired = anchor + delta.normalized * Mathf.Max(0.5f, hit.distance - 0.1f);
                camera.transform.position = desired;
                camera.transform.LookAt(look + Vector3.up * 1.1f);
                if (stage == 5 && i % 8 == 0 && i >= 48 && i <= 160)
                    actor.GetComponent<ThirdPersonShooter>()?.SendMessage("TryShoot");
                if (i % 24 == 0) Debug.Log($"[DemoFrame] {index} {special.State.Move} phase={special.State.Phase}");
                Capture(camera, rt, tex, index++);
                yield return null;
            }
            foreach (var enemy in manager.Living.ToArray())
                for (int n = 0; n < 4 && enemy != null && !enemy.IsDead; n++) enemy.ApplyDamage(100000);
            if (stage == 5) break;
            while (!manager.IsChoosingSkill) yield return null;
            var ui = Object.FindAnyObjectByType<SkillSelectionUI>();
            for (int i = 0; i < 42; i++) { Capture(camera, rt, tex, index++); yield return null; }
            if (!ui.TryChoose(0)) throw new Exception("Unable to take reward.");
        }
        while (!manager.Finished || Object.FindAnyObjectByType<RunResultUI>() == null) yield return null;
        for (int i = 0; i < 48; i++) { Capture(camera, rt, tex, index++); yield return null; }
        camera.targetTexture = null;
        rt.Release();
        Object.Destroy(tex);
        Object.Destroy(rt);
    }

    internal static void Capture(Camera camera, RenderTexture target, Texture2D texture, int index, string folder = "ShowcaseFinal")
    {
        foreach (var canvas in Object.FindObjectsByType<Canvas>())
        {
            if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = Mathf.Max(0.25f, camera.nearClipPlane + 0.1f);
        }
        Canvas.ForceUpdateCanvases();
        camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        texture.Apply();
        RenderTexture.active = previous;
        File.WriteAllBytes($"Logs/{folder}/frame{index:0000}.jpg", texture.EncodeToJPG(92));
    }
}
