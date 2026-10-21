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

    public static void BuildWindows()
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
        System.IO.Directory.CreateDirectory("Builds/CoopWindows");
        var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            "Builds/CoopWindows/TPSCoop.exe", BuildTarget.StandaloneWindows64, BuildOptions.Development);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("Windows build failed: " + report.summary.result);
        Debug.Log("[CoopBuild] Windows development build succeeded.");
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
