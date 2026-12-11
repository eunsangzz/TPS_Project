using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;
using Unity.Netcode.Components;
using Object = UnityEngine.Object;

public static class CoopSceneSetup
{
    private const string Folder = "Assets/Prefabs/Coop";

    [MenuItem("Tools/Coop/Build Scene And Prefabs")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        System.IO.Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity");
        var source = Object.FindFirstObjectByType<ThirdPersonShooter>();
        var stage = Object.FindFirstObjectByType<StageManager>();
        if (source == null || stage == null) throw new InvalidOperationException("MainScene player or stage is missing.");
        var serializedShooter = new SerializedObject(source);
        var rifle = (WeaponData)serializedShooter.FindProperty("weaponData").objectReferenceValue;
        int reserve = serializedShooter.FindProperty("ammoPerStage").intValue;
        var start = source.transform.position;
        var rotation = source.transform.rotation;
        var copy = Object.Instantiate(source.gameObject);
        copy.name = "CoopPlayer";
        if (PrefabUtility.IsPartOfPrefabInstance(copy)) PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true).Reverse())
            if (behaviour != null && behaviour is not WeaponVFX) Object.DestroyImmediate(behaviour);
        foreach (var camera in copy.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(camera.gameObject);
        foreach (var listener in copy.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(listener);
        foreach (Transform child in copy.GetComponentsInChildren<Transform>(true))
            if (child.name == "AssaultRifle") { child.gameObject.SetActive(true); foreach (var renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled = true; }
        copy.AddComponent<NetworkObject>();
        copy.AddComponent<CoopOwnerTransform>();
        copy.AddComponent<ThirdPersonInput>().enabled = false;
        var player = copy.AddComponent<CoopPlayer>();
        copy.AddComponent<CoopPlayerSkills>();
        player.rifle = rifle; player.stageReserveAmmo = reserve;
        GameObject playerPrefab = PrefabUtility.SaveAsPrefabAsset(copy, Folder + "/CoopPlayer.prefab");
        Object.DestroyImmediate(copy);

        var melee = EnemyPrefab("MeleeEnemy", EnemyType.Melee);
        var ranged = EnemyPrefab("RangedEnemy", EnemyType.Ranged);
        var assets = AssetDatabase.LoadAssetAtPath<CoopAssets>("Assets/Resources/CoopAssets.asset");
        if (assets == null) { assets = ScriptableObject.CreateInstance<CoopAssets>(); AssetDatabase.CreateAsset(assets, "Assets/Resources/CoopAssets.asset"); }
        assets.playerPrefab = playerPrefab; assets.meleePrefab = melee; assets.rangedPrefab = ranged;
        assets.rifle = rifle; assets.reserveAmmo = reserve;
        EditorUtility.SetDirty(assets);

        // Save a copy before editing the scene; the source scene is never saved here.
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/CoopScene.unity", true);
        scene = EditorSceneManager.OpenScene("Assets/Scenes/CoopScene.unity");
        foreach (var original in Object.FindObjectsByType<ThirdPersonShooter>(FindObjectsSortMode.None)) Object.DestroyImmediate(original.gameObject);
        foreach (var original in Object.FindObjectsByType<ThirdPersonCamera>(FindObjectsSortMode.None)) Object.DestroyImmediate(original.gameObject);
        foreach (var original in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Object.DestroyImmediate(original.gameObject);
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) Object.DestroyImmediate(canvas.gameObject);
        foreach (var enemy in Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) Object.DestroyImmediate(enemy.gameObject);
        foreach (var auth in Object.FindObjectsByType<GameAuthDebugUI>(FindObjectsSortMode.None)) Object.DestroyImmediate(auth.gameObject);
        stage = Object.FindFirstObjectByType<StageManager>();
        stage.enabled = false;
        var stageData = new SerializedObject(stage);
        stageData.FindProperty("startOnAwake").boolValue = false;
        stageData.FindProperty("statusUI").objectReferenceValue = null;
        stageData.FindProperty("player").objectReferenceValue = null;
        stageData.ApplyModifiedPropertiesWithoutUndo();
        var matchRoot = new GameObject("CoopMatch", typeof(NetworkObject), typeof(CoopMatchController));
        var match = matchRoot.GetComponent<CoopMatchController>();
        match.tuning = stage; match.firstSpawn = start; match.spawnRotation = rotation;
        EditorSceneManager.SaveScene(scene);
        var scenes = EditorBuildSettings.scenes.Where(s => s.path != "Assets/Scenes/CoopScene.unity").ToList();
        scenes.Add(new EditorBuildSettingsScene("Assets/Scenes/CoopScene.unity", true));
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("[CoopSetup] Scene, player/enemy network prefabs and resource configuration saved.");
    }

    private static GameObject EnemyPrefab(string name, EnemyType type)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/SciFiWarriorPBRHPPolyart/Prefabs/{name}.prefab");
        var copy = Object.Instantiate(source);
        copy.name = "Coop" + name;
        if (PrefabUtility.IsPartOfPrefabInstance(copy)) PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        T Ensure<T>() where T : Component
        {
            T component = copy.GetComponent<T>();
            return component != null ? component : copy.AddComponent<T>();
        }
        var health = Ensure<EnemyHealth>(); health.maxHealth = health.currentHealth = EnemyHealth.GetStartingHealth(type);
        var ai = Ensure<EnemyAI>(); ai.enemyType = type; ai.health = health;
        var combat = Ensure<EnemyCombat>(); combat.enemyType = type;
        Ensure<EnemyPerception>(); Ensure<EnemyTactics>();
        var capsule = Ensure<CapsuleCollider>(); capsule.height = 2; capsule.radius = 0.5f; capsule.center = Vector3.up;
        Ensure<NavMeshAgent>().enabled = false;
        ai.enabled = health.enabled = combat.enabled = false;
        Ensure<NetworkObject>(); Ensure<NetworkTransform>();
        Ensure<NetworkAnimator>().Animator = copy.GetComponentInChildren<Animator>();
        Ensure<CoopEnemy>();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(copy, Folder + "/Coop" + name + ".prefab");
        Object.DestroyImmediate(copy);
        return prefab;
    }

    [MenuItem("Tools/Coop/Build Windows")]
    public static void BuildWindows() => BuildPlayer(BuildTarget.StandaloneWindows64, "Builds/CoopWindows/TPSCoop.exe");

    [MenuItem("Tools/Coop/Build Mac")]
    public static void BuildMac() => BuildPlayer(BuildTarget.StandaloneOSX, "Builds/CoopMac/TPSCoop.app");

    private static void BuildPlayer(BuildTarget target, string output)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            throw new InvalidOperationException("Install " + target + " build support for this Unity version in Unity Hub.");
        // Switching platforms during a batch executeMethod can reload scripts midway through the build.
        if (Application.isBatchMode && EditorUserBuildSettings.activeBuildTarget != target)
            throw new InvalidOperationException("Start Unity with -buildTarget " + (target == BuildTarget.StandaloneOSX ? "OSXUniversal" : "Win64") + ".");
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        foreach (string required in new[] { "Assets/Scenes/Login.unity", "Assets/Scenes/MainScene.unity", "Assets/Scenes/CoopScene.unity" })
            if (!scenes.Contains(required)) throw new InvalidOperationException("Required build scene is disabled or missing: " + required);
        if (scenes[0] != "Assets/Scenes/Login.unity")
            throw new InvalidOperationException("Login must be the first enabled build scene.");
        foreach (string scene in scenes)
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) == null)
                throw new InvalidOperationException("Build scene does not exist: " + scene);
        var assets = AssetDatabase.LoadAssetAtPath<CoopAssets>("Assets/Resources/CoopAssets.asset");
        if (assets == null || assets.playerPrefab == null || assets.meleePrefab == null || assets.rangedPrefab == null || assets.rifle == null)
            throw new InvalidOperationException("CoopAssets or its player, enemy or rifle references are missing. Restore the existing cooperative assets before building.");

        PrepareWeaponMaterial();
        var standalone = UnityEditor.Build.NamedBuildTarget.Standalone;
        var backend = PlayerSettings.GetScriptingBackend(standalone);
        // The macOS editor API lives in the optional Mac Build Support assembly.
        // Resolve it only for Mac builds so Windows-only installations still compile.
        var macArchitecture = target == BuildTarget.StandaloneOSX
            ? Type.GetType("UnityEditor.OSXStandalone.UserBuildSettings, UnityEditor.OSXStandalone.Extensions")?.GetProperty("architecture")
            : null;
        if (target == BuildTarget.StandaloneOSX && (macArchitecture == null || !macArchitecture.CanRead || !macArchitecture.CanWrite))
            throw new InvalidOperationException("Mac architecture settings are unavailable. Install Mac Build Support for Unity " + Application.unityVersion + ".");
        object architecture = macArchitecture?.GetValue(null);
        try
        {
            if (target == BuildTarget.StandaloneOSX)
            {
                PlayerSettings.SetScriptingBackend(standalone, ScriptingImplementation.Mono2x);
                macArchitecture.SetValue(null, UnityEditor.Build.OSArchitecture.ARM64);
            }
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = BuildOptions.Development
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception(target + " build failed: " + report.summary.result + " (errors: " + report.summary.totalErrors + "). See the Editor log.");
            Debug.Log("[CoopBuild] " + target + " development build succeeded: " + output);
        }
        finally
        {
            if (target == BuildTarget.StandaloneOSX)
            {
                PlayerSettings.SetScriptingBackend(standalone, backend);
                macArchitecture.SetValue(null, architecture);
            }
        }
    }

    private static void PrepareWeaponMaterial()
    {
        // Runtime-created primitive weapons need an explicit URP material in builds.
        const string materialPath = "Assets/Resources/EnemyMeleeWeapon.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new Exception("URP Lit shader is missing.");
            var material = new Material(shader) { name = "EnemyMeleeWeapon" };
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_EmissionColor", Color.white);
            material.EnableKeyword("_EMISSION");
            AssetDatabase.CreateAsset(material, materialPath);
            AssetDatabase.SaveAssets();
        }
    }

    public static void UpgradePlayerPrefab()
    {
        string path = Folder + "/CoopPlayer.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (root.GetComponent<CoopPlayerSkills>() == null) root.AddComponent<CoopPlayerSkills>();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log("[CoopSetup] Player skill component installed; existing scene and prefab references preserved.");
    }
}
