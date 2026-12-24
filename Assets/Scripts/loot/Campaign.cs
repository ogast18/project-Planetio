using System;
using System.Collections.Generic;

// Level order and the passive income of captured planets. No UI.
public static class Campaign
{
    const long TicksPerHour = TimeSpan.TicksPerHour;
    static readonly List<MaterialAmount> claimTemp = new List<MaterialAmount>();

    // The first level is always open; the others open when the one before is won.
    public static bool IsUnlocked(PlanetDef planet, int levelIndex) =>
        levelIndex == 0 || Inventory.IsCompleted(planet.levels[levelIndex - 1]);

    // The planet the player is on: the one they are playing, else the first one still to be captured, else the last one.
    public static PlanetDef CurrentPlanet()
    {
        if (GameSession.Planet != null) return GameSession.Planet;
        PlanetDef[] all = LootSettings.Instance != null ? LootSettings.Instance.planets : null;
        if (all == null || all.Length == 0) return null;
        foreach (PlanetDef p in all)
            if (p.levels != null && p.levels.Length > 0 && !Inventory.IsCaptured(p)) return p;
        return all[all.Length - 1];
    }

    // The level the player is at on a planet: the first one that is open and not won yet, else the last one.
    public static int CurrentLevel(PlanetDef planet)
    {
        for (int i = 0; i < planet.levels.Length; i++)
            if (IsUnlocked(planet, i) && !Inventory.IsCompleted(planet.levels[i])) return i;
        return planet.levels.Length - 1;
    }

    // The level a scene belongs to: the one launched from the menu, else (a scene opened straight in the editor)
    // the first one that uses the scene. Null for scenes that are no level.
    public static LevelDef LevelOfScene(string scene)
    {
        if (GameSession.Level != null && GameSession.Level.sceneName == scene) return GameSession.Level;
        PlanetDef[] all = LootSettings.Instance != null ? LootSettings.Instance.planets : null;
        if (all == null) return null;
        foreach (PlanetDef p in all)
            if (p.levels != null)
                foreach (LevelDef l in p.levels)
                    if (l.sceneName == scene) return l;
        return null;
    }

    // Whole hours since the last claim, not capped. shortcut: trusts the device clock (a player can move it forward), fine for the demo.
    static int ElapsedHours(PlanetDef p)
    {
        long ticks = DateTime.UtcNow.Ticks - Inventory.LastClaimTicks(p);
        return ticks < 0 ? 0 : (int)Math.Min(int.MaxValue, ticks / TicksPerHour);
    }

    // Fills "into" with what a claim would give now. Returns the hours paid (0 = nothing yet, or not captured).
    public static int PendingIncome(PlanetDef p, List<MaterialAmount> into)
    {
        into.Clear();
        if (!Inventory.IsCaptured(p)) return 0;
        int hours = Math.Min(ElapsedHours(p), (int)p.incomeCapHours);
        if (hours < 1 || p.incomePerHour == null) return 0;
        foreach (MaterialAmount m in p.incomePerHour)
            if (m.material != null) into.Add(new MaterialAmount { material = m.material, amount = m.amount * hours });
        return hours;
    }

    // Pays the pending hours. The leftover partial hour is kept so no time is lost; hours above the cap are lost.
    public static void Claim(PlanetDef p)
    {
        int whole = ElapsedHours(p);
        int hours = PendingIncome(p, claimTemp);
        if (hours < 1) return;
        foreach (MaterialAmount m in claimTemp) Inventory.Add(m.material, m.amount);
        Inventory.SetLastClaim(p, whole > hours ? DateTime.UtcNow.Ticks : Inventory.LastClaimTicks(p) + hours * TicksPerHour);
        Inventory.Save();
    }
}
