using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// What the player owns for good: materials, unlocked blueprints, item levels, the 5 loadouts, level progress and captured planets.
// Saved as JSON in the persistent data folder. Loaded the first time it is used.
// Each save goes to a temp file first and the previous save is kept as a backup, so a crash or a full disk loses nothing.
// With no save file yet (or an old one without item levels), the starter blueprints from LootSettings are owned
// and built at the first level of their tier, and all 5 loadouts use the first starter hull and turret.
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
        public List<LoadoutData> loadouts = new List<LoadoutData>();
        public int selectedLoadout;
        public List<string> completedLevels = new List<string>();
        public List<PlanetEntry> planets = new List<PlanetEntry>();
        public string selectedHull, selectedTurret;   // old saves only: read once to build the loadouts, never written
    }
    [Serializable] class PlanetEntry { public string id; public long lastClaim; }

    // A loadout: hull + turret (item ids = stats asset names) and the installed base attributes. Call Save after changing one.
    // In attributes, index = base slot; "" (or a missing index) is an empty slot, so removing one never moves the others.
    [Serializable] public class LoadoutData
    {
        public string hull, turret;
        public List<string> attributes = new List<string>();

        // Null when the slot is empty.
        public string AttributeAt(int slot) =>
            slot >= 0 && slot < attributes.Count && !string.IsNullOrEmpty(attributes[slot]) ? attributes[slot] : null;

        // A null or "" id empties the slot.
        public void SetAttribute(int slot, string id)
        {
            while (attributes.Count <= slot) attributes.Add("");
            attributes[slot] = id ?? "";
        }

        // How many of the first "slots" slots are filled.
        public int AttributeCount(int slots)
        {
            int n = 0;
            for (int i = 0; i < slots; i++)
                if (AttributeAt(i) != null) n++;
            return n;
        }
    }

    public const int LoadoutCount = 5;

    static readonly Dictionary<string, int> materials = new Dictionary<string, int>();
    static readonly HashSet<string> blueprints = new HashSet<string>();
    static readonly Dictionary<string, int> levels = new Dictionary<string, int>();
    static readonly List<LoadoutData> loadouts = new List<LoadoutData>();
    static readonly HashSet<string> completedLevels = new HashSet<string>();
    static readonly Dictionary<string, long> planets = new Dictionary<string, long>();   // captured planet id -> last claim (UTC ticks)
    static int selectedLoadout;
    static bool loaded;
    static bool mainGood;   // the file at Path is known to be readable (we loaded it or wrote it)

    public static LoadoutData Loadout(int i)
    {
        Load();
        return loadouts[Mathf.Clamp(i, 0, loadouts.Count - 1)];
    }

    // The loadout the player picked last. Call Save after changing it.
    public static int SelectedLoadout
    {
        get { Load(); return selectedLoadout; }
        set { Load(); selectedLoadout = Mathf.Clamp(value, 0, LoadoutCount - 1); }
    }

    public static bool IsCompleted(LevelDef l) { Load(); return completedLevels.Contains(l.id); }
    public static void Complete(LevelDef l) { Load(); completedLevels.Add(l.id); }

    // A planet is captured once its last level is won. The claim time is when income was last paid (UTC ticks).
    public static bool IsCaptured(PlanetDef p) { Load(); return planets.ContainsKey(p.id); }
    public static void Capture(PlanetDef p) { Load(); if (!planets.ContainsKey(p.id)) planets[p.id] = DateTime.UtcNow.Ticks; }
    public static long LastClaimTicks(PlanetDef p) { Load(); return planets.TryGetValue(p.id, out long t) ? t : 0; }
    public static void SetLastClaim(PlanetDef p, long ticks) { Load(); planets[p.id] = ticks; }

    static string Path => System.IO.Path.Combine(Application.persistentDataPath, "inventory.json");
    static string Backup => Path + ".bak";
    static string Temp => Path + ".tmp";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        materials.Clear(); blueprints.Clear(); levels.Clear(); loadouts.Clear(); completedLevels.Clear(); planets.Clear();
        selectedLoadout = 0; loaded = false; mainGood = false;
    }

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
        data.loadouts.AddRange(loadouts);
        data.selectedLoadout = selectedLoadout;
        data.completedLevels.AddRange(completedLevels);
        foreach (var kv in planets) data.planets.Add(new PlanetEntry { id = kv.Key, lastClaim = kv.Value });
        try
        {
            // Write the whole save next to the real one first: if this fails, the old save is still untouched.
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(data));
            using (var file = new FileStream(Temp, FileMode.Create))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);   // on the disk, not just in the OS cache, before it replaces anything
            }
            if (File.Exists(Path))
            {
                // Only a readable save may become the backup, so a broken one never replaces a good backup.
                if (mainGood)
                {
                    File.Delete(Backup);
                    File.Move(Path, Backup);
                }
                else File.Delete(Path);
            }
            // With no file at Path the backup is left alone: it may be the only copy after a crash between the moves.
            File.Move(Temp, Path);
            mainGood = true;
        }
        catch (Exception e) { Debug.LogWarning("Could not save inventory: " + e.Message); }
    }

    // False if the file is missing or cannot be read.
    static bool TryRead(string path, out Data data)
    {
        data = null;
        if (!File.Exists(path)) return false;
        try
        {
            data = JsonUtility.FromJson<Data>(File.ReadAllText(path));
            if (data == null) throw new InvalidDataException("the file is empty");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not read " + System.IO.Path.GetFileName(path) + ": " + e.Message);
            return false;
        }
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;

        bool hasLevels = false;
        string oldHull = null, oldTurret = null;
        if (TryRead(Path, out Data data)) mainGood = true;
        // The temp file is only left behind by a save that was cut short, and if it is whole it is the newest.
        else if (TryRead(Temp, out data) || TryRead(Backup, out data)) Debug.LogWarning("Inventory restored from the temp or backup save.");
        if (data != null)
        {
            foreach (Entry e in data.materials) materials[e.id] = e.count;
            foreach (string id in data.blueprints) blueprints.Add(id);
            foreach (Entry e in data.levels) levels[e.id] = e.count;
            loadouts.AddRange(data.loadouts);
            selectedLoadout = data.selectedLoadout;
            foreach (string id in data.completedLevels) completedLevels.Add(id);
            foreach (PlanetEntry e in data.planets) planets[e.id] = e.lastClaim;
            oldHull = data.selectedHull;
            oldTurret = data.selectedTurret;
            hasLevels = data.levels.Count > 0;
        }

        // No save, or a save from before item levels existed: the starters are owned and built.
        string starterHull = null, starterTurret = null;
        Blueprint[] starter = LootSettings.Instance.starterBlueprints;
        if (starter != null)
            foreach (Blueprint b in starter)
            {
                if (b == null) continue;
                if (!hasLevels) blueprints.Add(b.id);
                if (b.item == null) continue;
                if (!hasLevels) levels[b.item.name] = Progression.FirstLevel(b.item, b.tier);
                if (b.item is HullStats && string.IsNullOrEmpty(starterHull)) starterHull = b.item.name;
                if (b.item is TurretStats && string.IsNullOrEmpty(starterTurret)) starterTurret = b.item.name;
            }

        // No loadouts yet (new or old save): all 5 start as the old equipped hull and turret, or the starters, with no attributes.
        // shortcut: an old save without a saved hull falls back to the starter hull, not the first built one.
        if (loadouts.Count < LoadoutCount)
        {
            string hull = string.IsNullOrEmpty(oldHull) ? starterHull : oldHull;
            string turret = string.IsNullOrEmpty(oldTurret) ? starterTurret : oldTurret;
            while (loadouts.Count < LoadoutCount) loadouts.Add(new LoadoutData { hull = hull, turret = turret });
        }
        selectedLoadout = Mathf.Clamp(selectedLoadout, 0, LoadoutCount - 1);
    }

    // Deletes the save and starts over (the starters again). Also the editor menu item below.
    public static void ResetProgress()
    {
        // The backup and temp too, or the old progress would come back from them.
        File.Delete(Path);
        File.Delete(Backup);
        File.Delete(Temp);
        ResetStatics();
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Planetio/Reset Saved Progress")]
    static void ResetProgressMenu() => ResetProgress();
#endif
}
