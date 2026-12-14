#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in survival benchmark. Start before LoginScreenUI.Start so no game login is requested.
[DefaultExecutionOrder(-10000)]
public sealed class StageBenchmark : MonoBehaviour
{
    private const int Seed = 41703;
    private const string Prefix = "[StageBenchmark] ";
    private readonly FrameTiming[] timings = new FrameTiming[1];
    private int enemies;
    private bool quick;
    private bool failed;
    private IEnumerator run;
    private double deadline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-stressEnemies");
        if (index < 0) return;
        if (index + 1 == args.Length || !int.TryParse(args[index + 1], out int count) ||
            (count != 30 && count != 50 && count != 100) || CoopLaunch.IsServer ||
            Array.IndexOf(args, "-coopConnect") >= 0)
        {
            Debug.LogError(Prefix + "Expected offline -stressEnemies 30, 50 or 100.");
            Application.Quit(1);
            return;
        }

        var driver = new GameObject(nameof(StageBenchmark)).AddComponent<StageBenchmark>();
        DontDestroyOnLoad(driver.gameObject);
        driver.enemies = count;
        driver.quick = Array.IndexOf(args, "-stressQuick") >= 0;
    }

    private void Start()
    {
        var login = FindAnyObjectByType<LoginScreenUI>();
        if (login != null) login.enabled = false;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        RunSelection.Selected = RunMode.Survival;
        RunSelection.StressCount = enemies;
        RunSelection.Invincible = true;
        Application.logMessageReceived += OnLog;
        SceneManager.sceneLoaded += PrepareStage;
        deadline = Time.realtimeSinceStartupAsDouble + (quick ? 120 : 600);
        run = Measure();
    }

    private static void PrepareStage(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "MainScene") return;
        UnityEngine.Random.InitState(Seed);
        var input = FindAnyObjectByType<ThirdPersonInput>();
        if (input != null) input.enabled = false;
    }

    private void OnLog(string message, string trace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Assert || type == LogType.Error) failed = true;
    }

    private void Update()
    {
        if (run == null) return;
        try
        {
            if (failed) throw new InvalidOperationException("Player reported an error.");
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException();
            if (run.MoveNext()) return;
            Debug.Log(Prefix + "COMPLETE");
        }
        catch (Exception error)
        {
            failed = true;
            Debug.LogError(Prefix + "FAILED " + error);
        }
        StopMeasurement();
        Application.Quit(failed ? 1 : 0);
    }

    private void OnDestroy() => StopMeasurement();

    private void StopMeasurement()
    {
        Application.logMessageReceived -= OnLog;
        SceneManager.sceneLoaded -= PrepareStage;
        (run as IDisposable)?.Dispose();
        run = null;
    }

    private IEnumerator Measure()
    {
        int warmup = quick ? 2 : 30;
        int duration = quick ? 5 : 60;
        int repeats = quick ? 1 : 3;
        var frameMs = new double[duration * 4096];
        bool timingEnabled = FrameTimingManager.IsFeatureEnabled();
        Debug.Log(Prefix + $"quick={quick} scene=MainScene stage=1 enemies={enemies} seed={Seed} warmupSec={warmup} sampleSec={duration} repeats={repeats} " +
            $"unity={Application.unityVersion} build={Application.buildGUID} os={SystemInfo.operatingSystem} cpu={SystemInfo.processorType} " +
            $"gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceType} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} " +
            $"vsync={QualitySettings.vSyncCount} targetFps={Application.targetFrameRate} timingEnabled={timingEnabled}");

        using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
        using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        for (int trial = 1; trial <= repeats; trial++)
        {
            var load = SceneManager.LoadSceneAsync("MainScene");
            while (!load.isDone) yield return null;
            yield return null; // StageManager.Start spawns the entire first wave.
            var stage = FindAnyObjectByType<StageManager>();
            var player = FindAnyObjectByType<PlayerHealth>();
            if (stage == null || player == null) throw new InvalidOperationException("MainScene is incomplete.");
            Debug.Log(Prefix + $"warmup trial={trial} spawned={stage.Living.Count}");
            double start = Time.unscaledTimeAsDouble;
            while (Time.unscaledTimeAsDouble - start < warmup) yield return null;

            int frames = 0, cpuSamples = 0, gpuSamples = 0, mainSamples = 0, gcSamples = 0;
            double cpuMs = 0, gpuMs = 0, mainNs = 0, gcBytes = 0;
            ulong lastTimestamp = 0;
            int collections = GC.CollectionCount(0);
            start = Time.unscaledTimeAsDouble;
            double previous = start;
            while (previous - start < duration)
            {
                if (timingEnabled) FrameTimingManager.CaptureFrameTimings();
                yield return null;
                if (stage.CurrentStage != 1 || stage.Living.Count != enemies || player.IsDead || Time.timeScale != 1f)
                    throw new InvalidOperationException($"Stage conditions changed, living={stage.Living.Count}, expected={enemies}.");
                if (frames >= frameMs.Length) throw new InvalidOperationException("Frame buffer exhausted.");
                double now = Time.unscaledTimeAsDouble;
                frameMs[frames++] = (now - previous) * 1000;
                previous = now;
                if (gc.Valid && gc.Count > 0) { gcBytes += gc.LastValue; gcSamples++; }
                if (main.Valid && main.Count > 0) { mainNs += main.LastValue; mainSamples++; }
                if (!timingEnabled || FrameTimingManager.GetLatestTimings(1, timings) == 0) continue;
                var timing = timings[0];
                if (timing.frameStartTimestamp <= lastTimestamp) continue;
                lastTimestamp = timing.frameStartTimestamp;
                if (timing.cpuFrameTime > 0) { cpuMs += timing.cpuFrameTime; cpuSamples++; }
                if (timing.gpuFrameTime > 0) { gpuMs += timing.gpuFrameTime; gpuSamples++; }
            }

            int collectionsDuringRun = GC.CollectionCount(0) - collections;
            double elapsed = previous - start;
            Array.Sort(frameMs, 0, frames);
            Debug.Log(Prefix + FormattableString.Invariant($"RESULT quick={quick} enemies={enemies} trial={trial} resolution={Screen.width}x{Screen.height} seconds={elapsed:F3} frames={frames} fps={frames / elapsed:F2} frameMs={elapsed * 1000 / frames:F3} p95Ms={frameMs[(int)Math.Ceiling(frames * .95) - 1]:F3} p99Ms={frameMs[(int)Math.Ceiling(frames * .99) - 1]:F3} maxMs={frameMs[frames - 1]:F3}") +
                $" cpuFrameMs={Mean(cpuMs, cpuSamples)} cpuSamples={cpuSamples} mainThreadMs={Mean(mainNs / 1e6, mainSamples)} gpuFrameMs={Mean(gpuMs, gpuSamples)} gpuSamples={gpuSamples}" +
                $" gcBytesPerFrame={Mean(gcBytes, gcSamples)} gcSamples={gcSamples} gen0Collections={collectionsDuringRun}");
        }
    }

    private static string Mean(double sum, int count) => count == 0 ? "NA" :
        (sum / count).ToString("F3", CultureInfo.InvariantCulture);
}
#endif
