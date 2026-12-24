using System.Collections.Generic;
using UnityEngine;

// The upgrade rules, no UI. Items are HullStats, TurretStats, BaseStats and BaseAttribute assets.
// Level 0 = not built. Hulls and turrets go 1..30 in tiers of 10 levels (T1 1-10, T2 11-20, T3 21-30).
// The base and its attributes have no levels, only tiers 1..3, so their "level" IS their tier (1 level per tier).
// Build (0 to 1) and tier up (10 to 11, 20 to 21, base or attribute 1 to 2 to 3) need the blueprint of the target tier plus
// its craft cost. A level up inside a tier costs common materials from LootSettings.
public static class Progression
{
    public enum Action { Build, LevelUp, TierUp, Max }

    public const int HullTurretLevelsPerTier = 10;

    // item -> its blueprints by tier (index 1..3), built once from LootSettings.allBlueprints.
    static Dictionary<ScriptableObject, Blueprint[]> blueprints;
    static Dictionary<string, ScriptableObject> byId;
    static readonly List<ScriptableObject> items = new List<ScriptableObject>();
    static readonly List<MaterialAmount> costTemp = new List<MaterialAmount>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { blueprints = null; byId = null; items.Clear(); costTemp.Clear(); }

    // ---- Registry ---------------------------------------------------------------

    // Every item that has a blueprint, ordered hulls, then turrets, then the base, then base attributes.
    public static List<ScriptableObject> Items
    {
        get { Build(); return items; }
    }

    static void Build()
    {
        if (blueprints != null) return;
        blueprints = new Dictionary<ScriptableObject, Blueprint[]>();
        byId = new Dictionary<string, ScriptableObject>();   // shortcut: the id is the asset name, so renaming an asset loses its saved level

        Blueprint[] all = LootSettings.Instance.allBlueprints;
        if (all == null) return;

        foreach (Blueprint b in all)
        {
            if (b == null || b.item == null) continue;
            if (!blueprints.TryGetValue(b.item, out Blueprint[] byTier))
            {
                byTier = new Blueprint[4];
                blueprints[b.item] = byTier;
                byId[b.item.name] = b.item;
            }
            byTier[Mathf.Clamp(b.tier, 1, 3)] = b;
        }

        // Hulls first, then turrets, then the base, then attributes; inside a kind the order of the blueprint list.
        for (int kind = 0; kind < 4; kind++)
            foreach (Blueprint b in all)
                if (b != null && b.item != null && Order(b.item) == kind && !items.Contains(b.item)) items.Add(b.item);
    }

    static int Order(ScriptableObject item) => item is HullStats ? 0 : item is TurretStats ? 1 : item is BaseStats ? 2 : 3;

    public static Blueprint BlueprintFor(ScriptableObject item, int tier)
    {
        Build();
        return tier >= 1 && tier <= 3 && blueprints.TryGetValue(item, out Blueprint[] byTier) ? byTier[tier] : null;
    }

    // The equipped item for a saved id, but only if it is registered and built. Otherwise null (the scene's own values stay).
    public static T Loadout<T>(string id, out int level) where T : ScriptableObject
    {
        level = 0;
        if (string.IsNullOrEmpty(id)) return null;
        Build();
        if (!byId.TryGetValue(id, out ScriptableObject item) || !(item is T typed)) return null;
        level = Level(item);
        return level >= 1 ? typed : null;
    }

    // ---- Levels -----------------------------------------------------------------

    public static int Level(ScriptableObject item) => Inventory.GetLevel(item.name);

    public static int LevelsPerTier(ScriptableObject item) => item is HullStats || item is TurretStats ? HullTurretLevelsPerTier : 1;

    public static int MaxLevel(ScriptableObject item) =>
        item is HullStats ? HullStats.MaxLevel : item is TurretStats ? TurretStats.MaxLevel : item is BaseStats ? BaseStats.MaxTier : item is BaseAttribute ? BaseAttribute.MaxTier : 1;

    // 0 = not built.
    public static int Tier(ScriptableObject item)
    {
        int level = Level(item);
        return level < 1 ? 0 : (level - 1) / LevelsPerTier(item) + 1;
    }

    // The level an item has right after building / reaching a tier.
    public static int FirstLevel(ScriptableObject item, int tier) => (tier - 1) * LevelsPerTier(item) + 1;

    // Attribute slots on the base = its tier (T1 = 1, T2 = 2, T3 = 3), at least 1.
    public static int BaseSlots()
    {
        foreach (ScriptableObject item in Items)
            if (item is BaseStats) return Mathf.Max(1, Tier(item));
        return 1;
    }

    // True if the game has any attribute blueprint. Without one the scene's own attribute list stays.
    public static bool HasAttributes()
    {
        foreach (ScriptableObject item in Items)
            if (item is BaseAttribute) return true;
        return false;
    }

    // Designer's rule: a tier n blueprint drops only once the item is at tier n - 1 (T1 only while not built).
    public static bool CanDrop(Blueprint b) => b.item != null && Tier(b.item) == b.tier - 1;

    // ---- Upgrading --------------------------------------------------------------

    public static Action NextAction(ScriptableObject item)
    {
        int level = Level(item);
        if (level < 1) return Action.Build;
        if (level >= MaxLevel(item)) return Action.Max;
        return level % LevelsPerTier(item) == 0 ? Action.TierUp : Action.LevelUp;
    }

    // The blueprint the next action needs (Build and TierUp only).
    public static Blueprint NextBlueprint(ScriptableObject item, Action a) =>
        a == Action.Build ? BlueprintFor(item, 1) : a == Action.TierUp ? BlueprintFor(item, Tier(item) + 1) : null;

    public static bool HasBlueprintForNext(ScriptableObject item)
    {
        Action a = NextAction(item);
        if (a == Action.Max) return false;
        if (a == Action.LevelUp) return true;
        Blueprint b = NextBlueprint(item, a);
        return b != null && Inventory.Owns(b);
    }

    // Fills "into" with the next action's cost. False if there is none (Max, or no such blueprint in the game).
    public static bool GetCost(ScriptableObject item, List<MaterialAmount> into)
    {
        into.Clear();
        Action a = NextAction(item);
        if (a == Action.Max) return false;

        if (a == Action.LevelUp)
        {
            LootSettings s = LootSettings.Instance;
            MaterialAmount[] baseCost = item is HullStats ? s.hullLevelCost : s.turretLevelCost;
            if (baseCost == null) return true;
            float growth = Mathf.Pow(s.levelCostGrowth, Level(item) - 1);
            foreach (MaterialAmount m in baseCost)
                if (m.material != null)
                    into.Add(new MaterialAmount { material = m.material, amount = Mathf.Max(1, Mathf.RoundToInt(m.amount * growth)) });
            return true;
        }

        Blueprint b = NextBlueprint(item, a);
        if (b == null) return false;
        if (b.craftCost != null)
            foreach (MaterialAmount m in b.craftCost)
                if (m.material != null) into.Add(m);
        return true;
    }

    public static bool CanAfford(List<MaterialAmount> cost)
    {
        foreach (MaterialAmount m in cost)
            if (Inventory.Count(m.material) < m.amount) return false;
        return true;
    }

    // True if the next action (build, level up, tier up) can be done right now: not at max, blueprint owned, cost in stock.
    public static bool CanUpgrade(ScriptableObject item) =>
        HasBlueprintForNext(item) && GetCost(item, costTemp) && CanAfford(costTemp);

    // Checks everything, takes the materials, raises the level by one and saves.
    public static bool TryUpgrade(ScriptableObject item)
    {
        if (!CanUpgrade(item)) return false;   // also leaves the cost in costTemp
        foreach (MaterialAmount m in costTemp) Inventory.Spend(m.material, m.amount);
        Inventory.SetLevel(item.name, Level(item) + 1);
        Inventory.Save();
        return true;
    }
}
