using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// What the player owns for good: materials, unlocked blueprints, item levels and the chosen loadout.
// Saved as JSON in the persistent data folder. Loaded the first time it is used.
// With no save file yet (or an old one without item levels), the starter blueprints from LootSettings are owned
// and built at the first level of their tier, and the first starter hull and turret are equipped.
public static class Inventory
{
    [Serializable] class Entry { public string id; public int count; }
    // JsonUtility cannot save dictionaries or sets, so they go through lists.
    // For item levels, "count" is the level.
    [Serializable] class Data
    {
        public List<Entry> materials = new List<Entry>();
        public List<string> blueprints = new List<string>();
        public List<Entry> levels = new List<Entry>();
        public string selectedHull, selectedTurret;
    }

    static readonly Dictionary<string, int> materials = new Dictionary<string, int>();
    static readonly HashSet<string> blueprints = new HashSet<string>();
    static readonly Dictionary<string, int> levels = new Dictionary<string, int>();
    static bool loaded;

    // Item ids (the stats asset names) of the equipped hull and turret. Call Save after changing them.
    public static string SelectedHull { get { Load(); return selectedHull; } set { Load(); selectedHull = value; } }
    public static string SelectedTurret { get { Load(); return selectedTurret; } set { Load(); selectedTurret = value; } }
    static string selectedHull, selectedTurret;

    static string Path => System.IO.Path.Combine(Application.persistentDataPath, "inventory.json");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { materials.Clear(); blueprints.Clear(); levels.Clear(); selectedHull = selectedTurret = null; loaded = false; }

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

    // Takes the materials if there are enough. Returns false (and takes nothing) if not.
    public static bool Spend(LootMaterial m, int amount)
    {
        int have = Count(m);
        if (have < amount) return false;
        materials[m.id] = have - amount;
        return true;
    }

    public static int GetLevel(string id)
    {
        Load();
        return levels.TryGetValue(id, out int n) ? n : 0;
    }

    public static void SetLevel(string id, int level)
    {
        Load();
        levels[id] = level;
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
        foreach (var kv in levels) data.levels.Add(new Entry { id = kv.Key, count = kv.Value });
        data.selectedHull = selectedHull;
        data.selectedTurret = selectedTurret;
        try { File.WriteAllText(Path, JsonUtility.ToJson(data)); }
        catch (Exception e) { Debug.LogWarning("Could not save inventory: " + e.Message); }
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;

        bool hasLevels = false;
        try
        {
            if (File.Exists(Path))
            {
                Data data = JsonUtility.FromJson<Data>(File.ReadAllText(Path));
                foreach (Entry e in data.materials) materials[e.id] = e.count;
                foreach (string id in data.blueprints) blueprints.Add(id);
                foreach (Entry e in data.levels) levels[e.id] = e.count;
                selectedHull = data.selectedHull;
                selectedTurret = data.selectedTurret;
                hasLevels = data.levels.Count > 0;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Inventory file is corrupt, starting fresh: " + e.Message);
            materials.Clear();
            blueprints.Clear();
            levels.Clear();
            selectedHull = selectedTurret = null;
        }

        // No save, or a save from before item levels existed: the starters are owned and built.
        if (hasLevels) return;
        Blueprint[] starter = LootSettings.Instance.starterBlueprints;
        if (starter == null) return;
        foreach (Blueprint b in starter)
        {
            if (b == null) continue;
            blueprints.Add(b.id);
            if (b.item == null) continue;
            levels[b.item.name] = Progression.FirstLevel(b.item, b.tier);
            if (b.item is HullStats && string.IsNullOrEmpty(selectedHull)) selectedHull = b.item.name;
            if (b.item is TurretStats && string.IsNullOrEmpty(selectedTurret)) selectedTurret = b.item.name;
        }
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
