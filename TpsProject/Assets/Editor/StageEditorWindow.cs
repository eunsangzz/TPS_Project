using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public sealed class StageEditorWindow : EditorWindow
{
    private const string PreviewKey = "TPS.StagePreview";
    private SerializedObject settings;
    private int wave = 1;
    private bool invincible = true;
    private bool preview;
    private Vector2 scroll;
    private EncounterRole role = EncounterRole.Charger;
    private NavMeshTriangulation mesh;

    [MenuItem("Tools/TPS/Stage Editor")]
    private static void Open() => GetWindow<StageEditorWindow>("TPS Stages");
    private void OnEnable() => SceneView.duringSceneGui += DrawPreview;
    private void OnDisable() => SceneView.duringSceneGui -= DrawPreview;

    private void OnGUI()
    {
        var catalog = EnemySpawnCatalog.Load();
        if (catalog == null) { EditorGUILayout.HelpBox("Missing EncounterCatalog.", MessageType.Error); return; }
        if (settings == null || settings.targetObject != catalog) settings = new SerializedObject(catalog);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("CHALLENGE  /  FIVE WAVES", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            settings.Update();
            EditorGUILayout.PropertyField(settings.FindProperty("enemies"), true);
            var challenge = settings.FindProperty("challenge");
            EditorGUILayout.PropertyField(challenge.FindPropertyRelative("coopHealthScale"));
            var waves = challenge.FindPropertyRelative("waves");
            wave = GUILayout.Toolbar(wave - 1, new[] { "01", "02", "03", "04", "BOSS" }) + 1;
            if (wave <= waves.arraySize)
                EditorGUILayout.PropertyField(waves.GetArrayElementAtIndex(wave - 1), new GUIContent($"Wave {wave}"), true);
            settings.ApplyModifiedProperties();
            string error = catalog.Validate();
            EditorGUILayout.HelpBox(error ?? "Validated: roster, network prefabs and boss wave.", error == null ? MessageType.Info : MessageType.Error);
            if (GUILayout.Button("Save catalog")) AssetDatabase.SaveAssetIfDirty(catalog);
            invincible = EditorGUILayout.Toggle("Invincible in preview", invincible);
            using (new EditorGUI.DisabledScope(error != null))
                if (GUILayout.Button("Play selected wave")) StartPreview(wave, 0, invincible);
            EditorGUILayout.LabelField("Survival stress test", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            foreach (int count in new[] { 30, 50, 100 })
                if (GUILayout.Button($"{count} enemies")) StartPreview(0, count, true);
            EditorGUILayout.EndHorizontal();
        }
        bool show = EditorGUILayout.Toggle("Show NavMesh & exclusion", preview);
        if (show != preview)
        {
            preview = show;
            if (preview) mesh = NavMesh.CalculateTriangulation();
            SceneView.RepaintAll();
        }
        if (Application.isPlaying)
        {
            var manager = FindAnyObjectByType<StageManager>();
            if (manager != null && manager.gameObject.scene.name == "MainScene")
            {
                role = (EncounterRole)EditorGUILayout.EnumPopup("Spawn role", role);
                if (GUILayout.Button("Spawn in solo") && !manager.SpawnRole(role)) Debug.LogWarning("Spawn unavailable.");
                foreach (var enemy in manager.Living)
                    if (enemy != null && enemy.TryGetComponent<SpecialEnemy>(out var special))
                        EditorGUILayout.LabelField($"{special.Role}  {special.State.Move}  HP {enemy.currentHealth:0}");
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private static void StartPreview(int wave, int stress, bool god)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity");
        SessionState.SetInt(PreviewKey, wave > 0 ? wave : -stress);
        SessionState.SetBool(PreviewKey + ".God", god);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyPreview()
    {
        int selection = SessionState.GetInt(PreviewKey, 0);
        SessionState.EraseInt(PreviewKey);
        if (selection == 0) return;
        RunSelection.Selected = selection > 0 ? RunMode.Challenge : RunMode.Survival;
        RunSelection.PreviewWave = Mathf.Max(selection, 0);
        RunSelection.StressCount = Mathf.Max(-selection, 0);
        RunSelection.Invincible = SessionState.GetBool(PreviewKey + ".God", false);
    }

    private void DrawPreview(SceneView view)
    {
        if (!preview || mesh.indices == null) return;
        using var scope = new Handles.DrawingScope(new Color(0.2f, 0.85f, 0.7f, 0.55f));
        for (int i = 0; i < mesh.indices.Length; i += 3)
        {
            Vector3 a = mesh.vertices[mesh.indices[i]], b = mesh.vertices[mesh.indices[i + 1]], c = mesh.vertices[mesh.indices[i + 2]];
            Handles.DrawLine(a, b); Handles.DrawLine(b, c); Handles.DrawLine(c, a);
        }
        var manager = FindAnyObjectByType<StageManager>();
        var player = GameObject.FindGameObjectWithTag("Player");
        if (manager == null || player == null) return;
        Handles.color = Color.red;
        Handles.DrawWireDisc(player.transform.position, Vector3.up, new SerializedObject(manager).FindProperty("minDistanceFromPlayer").floatValue);
    }
}
