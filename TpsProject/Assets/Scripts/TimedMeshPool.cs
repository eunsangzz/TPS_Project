using System.Collections.Generic;
using UnityEngine;

// Scene-owned so a temporary effect can outlive its emitter, including during weapon swaps.
public sealed class TimedMeshPool : MonoBehaviour
{
    private const int Capacity = 64;
    private static TimedMeshPool instance;
    private readonly List<(GameObject prefab, GameObject mesh, float expires)> active = new(Capacity);
    private readonly Dictionary<GameObject, Stack<GameObject>> available = new();
    private int cached;

    // Only stateless single meshes can be restarted by toggling their active state.
    public static bool Supports(GameObject prefab)
    {
        return prefab.activeSelf && prefab.transform.childCount == 0 &&
            prefab.TryGetComponent<MeshFilter>(out _) && prefab.TryGetComponent<MeshRenderer>(out _) &&
            prefab.GetComponents<Component>().Length == 3;
    }

    public static void Show(GameObject prefab, Vector3 position, Quaternion rotation, float lifetime)
    {
        if (instance == null)
            instance = new GameObject(nameof(TimedMeshPool)).AddComponent<TimedMeshPool>();
        instance.Spawn(prefab, position, rotation, lifetime);
    }

    private void Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float lifetime)
    {
        if (!available.TryGetValue(prefab, out var stack))
            available.Add(prefab, stack = new Stack<GameObject>());
        GameObject mesh;
        if (stack.Count > 0)
        {
            mesh = stack.Pop();
            cached--;
            mesh.transform.SetPositionAndRotation(position, rotation);
            mesh.SetActive(true);
        }
        else mesh = Instantiate(prefab, position, rotation, transform);
        active.Add((prefab, mesh, Time.time + lifetime));
        enabled = true;
    }

    private void LateUpdate()
    {
        float now = Time.time;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var item = active[i];
            if (item.expires > now) continue;
            active[i] = active[active.Count - 1];
            active.RemoveAt(active.Count - 1);
            if (cached >= Capacity)
            {
                Destroy(item.mesh);
                continue;
            }
            item.mesh.SetActive(false);
            available[item.prefab].Push(item.mesh);
            cached++;
        }
        if (active.Count == 0) enabled = false;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
