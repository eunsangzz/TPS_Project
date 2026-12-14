using System;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Only the prefab and its baked data are needed by the player. Nested instances
// retain the same meshes, material references and textures as MainScene.
public static class WardenArenaBuilder
{
    private const string Sources = "Assets/Colonial City LittlePack – Church Graveyard Environment/Prefabs/Graveyard/";
    private const string ArenaPath = "Assets/Resources/WardenArena.prefab";
    private const string DataPath = "Assets/Prefabs/WardenCourtNavMesh.asset";

    public static void Build()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use a separate Unity batch session.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("WardenArena");
        Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            return t;
        }
        var court = Group("Courtyard");
        var stone = Group("Cloister");
        var tombs = Group("Burial gardens");
        var paving = Group("Inlaid stone");
        var lamps = Group("Lanterns");
        foreach (var parent in new[] { stone, tombs, lamps })
        {
            var area = parent.gameObject.AddComponent<NavMeshModifier>();
            area.overrideArea = true;
            area.area = 1;
        }

        var ground = Place(court, "Graveyard_ground", -3.38f * 3.4f, 6.37f * 3.3f, 0, new Vector3(3.4f, 1f, 3.3f));
        var floor = ground.GetComponentInChildren<BoxCollider>();
        floor.center = floor.transform.InverseTransformPoint(Vector3.down * 0.06f);
        floor.size = new Vector3(40f / 3.4f, 0.2f, 40f / 3.3f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(floor);
        var church = Place(stone, "Church", 0, 22.1f, 180, Vector3.one * 4.2f);
        foreach (var mesh in church.GetComponentsInChildren<MeshCollider>())
        {
            mesh.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(mesh);
        }
        // Close the facade, including the archway. No walkable roof or invisible floor outside.
        var facade = stone.gameObject.AddComponent<BoxCollider>();
        facade.center = new Vector3(0, 5, 18.45f);
        facade.size = new Vector3(16.3f, 10, 4.8f);
        for (int i = -1; i <= 1; i++)
        {
            float c = i * 13.52f;
            Place(stone, "Graveyard_wall", c - 0.18f, -20, 0, new Vector3(3.5f, 4f, 4f));
            foreach (int side in new[] { -1, 1 })
            {
                Place(stone, "Graveyard_wall", side * 20, c + 0.18f, 90, new Vector3(3.5f, 4f, 4f));
                if (i != 0) Place(stone, "Graveyard_wall", c - 0.18f, 20, 0, new Vector3(3.5f, 4f, 4f));
            }
        }
        foreach (int side in new[] { -1, 1 })
        {
            int inward = -side * 90;
            // Pairs of mausoleums frame the sanctuary. The four obelisks
            // inside the court interrupt flanking charges but leave the nave open.
            Place(stone, "Grave3", side * 10.5f, 17.5f, 0, Vector3.one * 4.8f);
            Place(stone, "Grave", side * 17.55f, 17.55f, 0, Vector3.one * 5f);
            Place(stone, "Grave1", side * 17.15f, -17.2f, 180, Vector3.one * 3f);
            Place(stone, "Grave3", side * 17.8f, 0, side * 90, Vector3.one * 4.15f);
            Place(stone, "Grave4", side * 5.8f, 14.5f, 0, Vector3.one * 4.0f);
            Place(stone, "Grave6", side * 5.8f, -18.5f, 0, Vector3.one * 4.1f);
            foreach (int end in new[] { -1, 1 })
            {
                Place(stone, end == 1 ? "Grave5" : "Grave4", side * 8.7f, end * 5.9f,
                    0, Vector3.one * (end == 1 ? 3.6f : 3.25f));
                Place(stone, "Grave", side * 22f, end * 10f, inward, Vector3.one * 4.3f);
                Place(stone, "Grave4", side * 19.8f, end * 6.8f, 0, Vector3.one * 3.3f);
                Place(stone, "Grave5", side * 13.4f, end * 19.5f, 0, Vector3.one * 3.6f);
                for (int i = 0; i < 3; i++)
                {
                    float z = end * (6.5f + i * 2.45f);
                    Place(tombs, i == 1 ? "Grave7" : "Grave8", side * 17.85f, z, side * 90, Vector3.one * 3.1f);
                    Place(tombs, i == 1 ? "Grave10" : "Grave9", side * 16.55f, z, side * 90, Vector3.one * 3.4f);
                }
                Lamp(lamps, side * 13.7f, end * 13.7f, inward);
            }
            Lamp(lamps, side * 4.1f, 14.7f, 180);
            Lamp(lamps, side * 4.1f, -18.5f, 0);
            foreach (float z in new[] { -12f, 12f })
                Place(tombs, "Grave11", side * 10.8f, z, z > 0 ? 0 : 180, Vector3.one * 3.7f);
            for (int i = 0; i < 4; i++)
                Place(tombs, i % 2 == 0 ? "Grave8" : "Grave7", side * (7.65f + 1.7f * i), -18.7f, 180, Vector3.one * 2.8f);
        }

        // Recess the existing stone slabs so all traversal stays on one continuous collider.
        for (int i = 0; i < 24; i++)
        {
            float angle = 15f * i;
            Vector3 point = Quaternion.Euler(0, angle, 0) * Vector3.forward * 5.15f;
            Inlay(paving, point.x, point.z, angle + 90, 1.22f, i % 3 == 0);
        }
        for (int i = -9; i <= 8; i++)
            foreach (int side in new[] { -1, 1 })
                if (Mathf.Abs(i) != 3) Inlay(paving, side * 2.7f, i * 1.8f, 0, 1.74f, false);
        foreach (var arm in new[] { 0, 90, 180, 270 })
        {
            Vector3 point = Quaternion.Euler(0, arm, 0) * Vector3.forward * 1.55f;
            Inlay(paving, point.x, point.z, arm, 2.25f, true);
        }

        // A single 51.2 m tile keeps tile seams out of the straight charge lane.
        var navRoot = Group("Navigation");
        navRoot.localPosition = new Vector3(-25.6f, 0, -25.6f);
        foreach (var group in new[] { court, stone, tombs, paving, lamps }) group.SetParent(navRoot, true);
        var surface = navRoot.gameObject.AddComponent<NavMeshSurface>();
        surface.overrideTileSize = true;
        surface.tileSize = 512;
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.1f;
        Physics.SyncTransforms();
        surface.BuildNavMesh();
        var baked = surface.navMeshData;
        if (!baked) throw new Exception("The court NavMesh could not be baked.");
        surface.RemoveData();
        var stored = AssetDatabase.LoadAssetAtPath<NavMeshData>(DataPath);
        if (!stored) AssetDatabase.CreateAsset(baked, DataPath);
        else
        {
            EditorUtility.CopySerialized(baked, stored);
            EditorUtility.SetDirty(stored);
            surface.navMeshData = stored;
        }
        AssetDatabase.SaveAssets();
        if (!PrefabUtility.SaveAsPrefabAsset(root, ArenaPath)) throw new Exception("Court prefab save failed.");
        Object.DestroyImmediate(root);
        Validate();
    }

    public static void Validate()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var obj = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPath), new Vector3(3000, 0, 0), Quaternion.identity);
        Physics.SyncTransforms();
        var center = obj.transform.position;
        var path = new NavMeshPath();
        foreach (var pos in new[] { new Vector3(0,0,11), new Vector3(-1.6f,0,-10), new Vector3(1.6f,0,-10),
            new Vector3(12,0,0), new Vector3(-12,0,0), new Vector3(0,0,-16) })
        {
            if (!NavMesh.SamplePosition(center + pos, out var hit, 0.4f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(center, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                throw new Exception($"Disconnected arena marker {pos}");
        }
        Vector3 start = center - Vector3.forward * 10;
        Vector3 end = center + Vector3.forward * 11;
        if (NavMesh.Raycast(start, end, out var edge, NavMesh.AllAreas) ||
            NavMesh.Raycast(end, start, out edge, NavMesh.AllAreas) ||
            Physics.Linecast(start + Vector3.up, end + Vector3.up, ~0, QueryTriggerInteraction.Ignore))
            throw new Exception($"Central lane blocked at {edge.position} d={edge.distance}.");
        if (NavMesh.SamplePosition(center + new Vector3(8.7f,0,5.9f), out _, 0.25f, NavMesh.AllAreas) ||
            NavMesh.SamplePosition(center + Vector3.forward * 23, out _, 0.25f, NavMesh.AllAreas))
            throw new Exception("Walkable obstacle or area outside the walls.");
        Debug.Log($"[WardenCourt] PASS navigation, flanks and bounds. Renderers: {obj.GetComponentsInChildren<Renderer>().Length}");
    }

    private static GameObject Place(Transform parent, string name, float x, float z, float yaw, Vector3 scale, float y = 0)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Sources + name + ".prefab");
        if (!source) throw new Exception("Missing court prop " + name);
        var obj = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
        obj.transform.SetLocalPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(0, yaw, 0));
        obj.transform.localScale = scale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
        return obj;
    }

    private static void Inlay(Transform parent, float x, float z, float yaw, float length, bool accent)
    {
        var obj = Place(parent, accent ? "Grave10" : "Grave9", x, z, yaw,
            new Vector3(accent ? 1.95f : 1.25f, 0.45f, length / 0.59f), -0.021f);
        var col = obj.GetComponent<BoxCollider>();
        col.enabled = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(col);
    }

    private static void Lamp(Transform parent, float x, float z, float yaw)
    {
        var lantern = Place(parent, "StreetLamp1", x, z, yaw, Vector3.one * 4.6f, 2.32f);
        var light = new GameObject("Amber lamp").AddComponent<Light>();
        light.transform.SetParent(lantern.transform, false);
        light.transform.localPosition = new Vector3(0, 0.19f, 0.105f);
        light.type = LightType.Point;
        light.range = 6;
        light.intensity = 3.6f;
        light.color = new Color(1f, 0.56f, 0.24f);
    }
}
