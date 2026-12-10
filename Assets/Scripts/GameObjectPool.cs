using System.Collections.Generic;
using UnityEngine;

// Reuses game objects (enemies, loot pickups) instead of creating and destroying them, which avoids stutter on phones.
// Use GameObjectPool.Get(...) where you used Instantiate; Health releases enemies back here when they die,
// and loot pickups release themselves.
// Same idea as ProjectilePool: it makes a "Game Object Pool" object by itself to keep the switched-off objects in,
// and it starts fresh whenever the scene is reloaded.
public static class GameObjectPool
{
    // Unused enemies, kept per prefab.
    static readonly Dictionary<GameObject, Stack<GameObject>> free = new Dictionary<GameObject, Stack<GameObject>>();

    // Which prefab each pooled enemy came from. Only enemies made by the pool are in here, so it never holds
    // more than the most enemies that were alive at once.
    static readonly Dictionary<GameObject, GameObject> prefabOf = new Dictionary<GameObject, GameObject>();
    static Transform root;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { free.Clear(); prefabOf.Clear(); root = null; }

    // The holder object. If the scene was reloaded it is gone, and so are the enemies that were in it.
    static Transform Root()
    {
        if (root == null)
        {
            free.Clear();
            prefabOf.Clear();
            root = new GameObject("Game Object Pool").transform;
        }
        return root;
    }

    // Takes an enemy from the pool (or makes a new one if the pool is empty), placed and switched on.
    public static GameObject Get(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        Transform parent = Root();

        GameObject go = null;
        if (free.TryGetValue(prefab, out Stack<GameObject> stack))
            while (go == null && stack.Count > 0) go = stack.Pop();   // skips any that no longer exist

        if (go == null)
        {
            go = Object.Instantiate(prefab, position, rotation, parent);
            prefabOf[go] = prefab;
        }
        else
        {
            // Placed while still switched off, so OnEnable already sees the new position.
            go.transform.SetPositionAndRotation(position, rotation);
            go.SetActive(true);
        }
        return go;
    }

    // Switches an enemy off and keeps it for reuse. False = not made by the pool (or the scene is going away),
    // so the caller should destroy it.
    public static bool Release(GameObject go)
    {
        if (root == null || !prefabOf.TryGetValue(go, out GameObject prefab)) return false;

        if (!free.TryGetValue(prefab, out Stack<GameObject> stack))
        {
            stack = new Stack<GameObject>();
            free[prefab] = stack;
        }

        go.SetActive(false);
        stack.Push(go);
        return true;
    }
}
