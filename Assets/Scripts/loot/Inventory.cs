using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// What the player owns for good: materials and unlocked blueprints. Saved as JSON in the persistent data folder.
// Loaded the first time it is used. With no save file yet, the starter blueprints from LootSettings are owned.
public static class Inventory
{
    [Serializable] class Entry { public string id; public int count; }
    // JsonUtility cannot save dictionaries or sets, so they go through lists.
    [Serializable] class Data { public List<Entry> materials = new List<Entry>(); public List<string> blueprints = new List<string>(); }

    static readonly Dictionary<string, int> materials = new Dictionary<string, int>();
    static readonly HashSet<string> blueprints = new HashSet<string>();
    static bool loaded;

    static string Path => System.IO.Path.Combine(Application.persistentDataPath, "inventory.json");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { materials.Clear(); blueprints.Clear(); loaded = false; }

    public static int Count(LootMaterial m)
    {
        Load();
        return materials.TryGetValue(m.id, out int n) ? n : 0;
    }

    public static bool Owns(Blueprint b)
    {
        Load();
        return blueprints.Contains(b.id);
    }

    public static void Add(LootMaterial m, int amount)
    {
        Load();
        materials[m.id] = Count(m) + amount;
    }

    public static void Unlock(Blueprint b)
    {
        Load();
        blueprints.Add(b.id);
    }

    public static void Save()
    {
        Load();
        var data = new Data();
        foreach (var kv in materials) data.materials.Add(new Entry { id = kv.Key, count = kv.Value });
        data.blueprints.AddRange(blueprints);
        try { File.WriteAllText(Path, JsonUtility.ToJson(data)); }
        catch (Exception e) { Debug.LogWarning("Could not save inventory: " + e.Message); }
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;

        bool fromFile = false;
        try
        {
            if (File.Exists(Path))
            {
                Data data = JsonUtility.FromJson<Data>(File.ReadAllText(Path));
                foreach (Entry e in data.materials) materials[e.id] = e.count;
                foreach (string id in data.blueprints) blueprints.Add(id);
                fromFile = true;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Inventory file is corrupt, starting fresh: " + e.Message);
            materials.Clear();
            blueprints.Clear();
        }

        if (fromFile) return;
        Blueprint[] starter = LootSettings.Instance.starterBlueprints;
        if (starter != null)
            foreach (Blueprint b in starter)
                if (b != null) blueprints.Add(b.id);
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Planetio/Reset Saved Progress")]
    static void ResetProgress()
    {
        if (File.Exists(Path)) File.Delete(Path);
        ResetStatics();
    }
#endif
}
